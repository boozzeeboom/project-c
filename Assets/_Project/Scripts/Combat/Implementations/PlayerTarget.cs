// Project C: Real-Time Combat Engine — T-RTC02 + T-HP01
// PlayerTarget: реализация IDamageTarget для NetworkPlayer (server-side authoritative).
// Design: docs/Character/Skills/real-time-combat/10_DESIGN.md §3.2.
//
// HP реплицируется через NetworkVariable<int>. ApplyDamage — server-only.
// T-HP01: HP = base + STR_flat * multiplier (HealthConfig). Death → respawn + 30% HP.
// armorDefense = 0 в MVP (T-CB06 ещё не сделан, поле armorDefense в ClothingItemData отсутствует).
//
// TODO (post T-CB06): заменить GetArmorDefense() на реальный подсчёт суммы armorDefense
// из экипированной ClothingItemData (Head+Chest+Legs+Feet+Back).

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using ProjectC.Combat.Core;
using ProjectC.Equipment;
using ProjectC.Items;

namespace ProjectC.Combat
{
    public class PlayerTarget : NetworkBehaviour, IDamageTarget
    {
        [Header("HP (server-authoritative, replicated via NetworkVariable)")]
        [SerializeField] private NetworkVariable<int> _currentHp = new NetworkVariable<int>(0);
        [SerializeField] private NetworkVariable<int> _maxHp = new NetworkVariable<int>(0);

        [Header("Death Respawn")]
        [Tooltip("Задержка в секундах перед респавном после смерти.")]
        [SerializeField] private float _deathRespawnDelay = 1.5f;

        [Header("Debug")]
        [SerializeField] private bool _debugLog = false;

        /// <summary>
        /// T-ADM-05: god-mode админ-панели. Статика (per-process): в host-сессии
        /// клиент и сервер делят процесс — работает; в чистом клиенте урон
        /// считается на сервере и флаг не подействует (см. L1_DESIGN §6).
        /// </summary>
        public static readonly HashSet<ulong> GodModeClientIds = new HashSet<ulong>();

        /// <summary>T-ADM-03: сеттер для AdminLogBus (мастер-mute). Поле и if'ы не трогаем.</summary>
        public void SetDebugLog(bool v) => _debugLog = v;

        private ulong _clientId;
        private bool _hasClientId;
        private bool _hpInitialized;
        private bool _hpFallbackUsed;        // R3: true если HP был инициализирован fallback=100
        private Coroutine _hpInitCoroutine;
        private float _deathRespawnTimer = -1f;
        private bool _hpEventHooked;

        /// <summary>
        /// T-SOUND14: репликация HP → клиентские звуки (получение удара/смерть/респавн).
        /// Событие срабатывает на каждом пире, где существует NetworkVariable.
        /// </summary>
        public event System.Action<int, int> HpChanged;

        public ulong GetTargetId() => ResolvedClientId;
        public ulong ClientId => _clientId;

        public void Initialize(ulong clientId)
        {
            _clientId = clientId;
            _hasClientId = true;
            if (IsServer && !_hpInitialized)
            {
                TryInitializeHp();
                if (!_hpInitialized && _hpInitCoroutine == null)
                    _hpInitCoroutine = StartCoroutine(InitHpRetryLoop());
            }
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (!_hpEventHooked)
            {
                _currentHp.OnValueChanged += HandleHpValueChanged;
                _hpEventHooked = true;
            }
            if (!IsServer) return;

            if (!_hasClientId && NetworkObject != null)
            {
                _clientId = NetworkObject.OwnerClientId;
                _hasClientId = true;
            }

            if (_hasClientId && CombatServer.Instance != null)
            {
                CombatServer.Instance.RegisterTarget(_clientId, this);
            }
            if (!_hpInitialized && _hasClientId && _hpInitCoroutine == null)
            {
                TryInitializeHp();
                if (!_hpInitialized)
                    _hpInitCoroutine = StartCoroutine(InitHpRetryLoop());
            }

            // T-COMP03: серверные эффекты активных компаньонов (регенерация HP).
            if (GetComponent<ProjectC.Companions.CompanionPlayerEffects>() == null)
            {
                var effects = gameObject.AddComponent<ProjectC.Companions.CompanionPlayerEffects>();
                effects.Initialize(_clientId, this);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (_hpEventHooked)
            {
                _currentHp.OnValueChanged -= HandleHpValueChanged;
                _hpEventHooked = false;
            }
            base.OnNetworkDespawn();
            if (!IsServer) return;
            if (_hpInitCoroutine != null)
            {
                StopCoroutine(_hpInitCoroutine);
                _hpInitCoroutine = null;
            }
            _deathRespawnTimer = -1f;
            if (CombatServer.Instance != null && _hasClientId)
            {
                CombatServer.Instance.UnregisterTarget(_clientId);
            }
        }

        private void HandleHpValueChanged(int previous, int current)
        {
            HpChanged?.Invoke(previous, current);
        }

        private IEnumerator InitHpRetryLoop()
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                yield return new WaitForSeconds(0.1f);
                TryInitializeHp();
                // R3: если был fallback — продолжаем пытаться пока StatsServer не загрузится
                if (_hpInitialized && !_hpFallbackUsed)
                {
                    _hpInitCoroutine = null;
                    yield break;
                }
            }
            _hpInitCoroutine = null;
            if (_hpFallbackUsed)
            {
                if (_debugLog) Debug.LogWarning($"[PlayerTarget] HP still on fallback=100 after 20 retries for client={_clientId} (StatsServer never loaded?)");
            }
            else
            {
                Debug.LogWarning($"[PlayerTarget] HP init FAILED after 20 retries for client={_clientId}");
            }
        }

        private void TryInitializeHp()
        {
            // R3: разрешаем пересчёт если был fallback (StatsServer мог загрузиться позже)
            if (_hpInitialized && !_hpFallbackUsed) return;
            if (!_hasClientId && NetworkObject != null)
            {
                _clientId = NetworkObject.OwnerClientId;
                _hasClientId = true;
            }
            if (!_hasClientId) return;

            var statsServer = ProjectC.Stats.StatsServer.Instance;
            if (statsServer == null) return;

            int maxHp = statsServer.ComputeMaxHp(_clientId);
            if (maxHp <= 0) return;

            // R3: если был fallback и игрок получил урон — не перезаписываем currentHp на max
            if (_hpFallbackUsed)
                _currentHp.Value = Mathf.Min(_currentHp.Value, maxHp);

            _maxHp.Value = maxHp;
            if (!_hpFallbackUsed)
                _currentHp.Value = maxHp;

            _hpInitialized = true;
            _hpFallbackUsed = false;

            if (_debugLog)
                Debug.Log($"[PlayerTarget] HP initialized: {_currentHp.Value}/{maxHp} for client={_clientId}");
        }

        /// <summary>
        /// Обновляет максимальное HP персонажа при росте Силы (STR), смене экипировки или изучении навыков.
        /// </summary>
        public void RefreshMaxHpFromStats(int newMaxHp)
        {
            bool isServer = Unity.Netcode.NetworkManager.Singleton != null
                         && Unity.Netcode.NetworkManager.Singleton.IsServer;
            if (!isServer || newMaxHp <= 0) return;

            if (!_hpInitialized || _hpFallbackUsed)
            {
                _maxHp.Value = newMaxHp;
                _currentHp.Value = _hpFallbackUsed ? Mathf.Min(_currentHp.Value, newMaxHp) : newMaxHp;
                _hpInitialized = true;
                _hpFallbackUsed = false;
                return;
            }

            int oldMax = _maxHp.Value;
            if (oldMax == newMaxHp) return;

            _maxHp.Value = newMaxHp;
            if (_currentHp.Value > 0)
            {
                int delta = newMaxHp - oldMax;
                if (delta > 0)
                    _currentHp.Value = Mathf.Clamp(_currentHp.Value + delta, 1, newMaxHp);
                else
                    _currentHp.Value = Mathf.Clamp(_currentHp.Value, 1, newMaxHp);
            }
        }

        public void SetHp(int hp)
        {
            // T-HP01-fix: NetworkManager.IsServer вместо NB.IsServer (тот же баг NGO 2.x)
            bool isServer = Unity.Netcode.NetworkManager.Singleton != null
                         && Unity.Netcode.NetworkManager.Singleton.IsServer;
            if (!isServer) return;
            _currentHp.Value = Mathf.Clamp(hp, 0, _maxHp.Value);
        }

        /// <summary>T-COMP03: лечение от авторегенерации компаньона (server-only).</summary>
        public void Heal(int amount)
        {
            bool isServer = Unity.Netcode.NetworkManager.Singleton != null
                         && Unity.Netcode.NetworkManager.Singleton.IsServer;
            if (!isServer || amount <= 0 || !_hpInitialized) return;
            if (_currentHp.Value <= 0) return;
            _currentHp.Value = Mathf.Min(_maxHp.Value, _currentHp.Value + amount);
        }

        public Vector3 GetPosition() => transform.position;
        public int GetCurrentHp() => _currentHp.Value;
        public int GetMaxHp() => _maxHp.Value;

        public int GetArmorDefense()
        {
            if (EquipmentWorld.Instance == null || InventoryWorld.Instance == null) return 0;
            var equip = EquipmentWorld.Instance.GetEquipment(_clientId);
            int total = 0;
            var armorSlots = new[] {
                ProjectC.Equipment.EquipSlot.Head,
                ProjectC.Equipment.EquipSlot.Chest,
                ProjectC.Equipment.EquipSlot.Hands,
                ProjectC.Equipment.EquipSlot.Accessory1,
                ProjectC.Equipment.EquipSlot.Accessory2,
                ProjectC.Equipment.EquipSlot.Legs,
                ProjectC.Equipment.EquipSlot.Feet,
                ProjectC.Equipment.EquipSlot.Back,
            };
            foreach (var slot in armorSlots)
            {
                if (equip.TryGetItemId(slot, out int itemId) && itemId > 0)
                {
                    var data = InventoryWorld.Instance.GetItemDefinition(itemId);
                    int baseArmor = (data is ProjectC.Equipment.ClothingItemData c) ? c.armorDefense : 0;
                    if (ProjectC.Quests.QuestWorld.Instance != null &&
                        ProjectC.Quests.QuestWorld.Instance.TryGetPlayerUpgradedItem(_clientId, itemId, out var upg) &&
                        upg != null)
                    {
                        baseArmor = Mathf.Max(baseArmor, upg.finalStats.armor);
                    }
                    total += baseArmor;
                }
            }

            int skillFlatArmor = 0;
            float skillArmorMult = 0f;
            ProjectC.Skills.SkillsWorld.Instance?.GetDefenseSkillBonuses(_clientId, out skillFlatArmor, out skillArmorMult);
            total = Mathf.RoundToInt((total + skillFlatArmor) * (1f + skillArmorMult));
            // T-COMP03: броня от активных компаньонов.
            total += ProjectC.Companions.CompanionBonusService.GetPlayerBonuses(_clientId).armor;
            return total;
        }

        public bool IsAlive() => !_hpInitialized || _currentHp.Value > 0;
        public bool IsPlayer() => true;
        public string GetDisplayName() => $"Player {ResolvedClientId}";

        /// <summary>
        /// T-HP01-fix: Timer-based death respawn (вместо Coroutine — таймер в Update надёжнее,
        /// т.к. корутина на NetworkBehaviour теряет контекст IsServer).
        /// </summary>
        private void Update()
        {
            if (_deathRespawnTimer < 0f) return;
            if (Time.time < _deathRespawnTimer) return;

            _deathRespawnTimer = -1f;
            if (_debugLog) Debug.Log($"[PlayerTarget] Death timer elapsed at t={Time.time:F1}, calling TriggerDeathRespawn. client={_clientId}");
            TriggerDeathRespawn();
        }

        private ulong ResolvedClientId
        {
            get
            {
                if (_hasClientId) return _clientId;
                if (NetworkObject != null && NetworkObject.OwnerClientId != 0)
                    return NetworkObject.OwnerClientId;
                return 0;
            }
        }

        public void ApplyDamage(DamageResult result, ulong attackerClientId)
        {
            if (!_hasClientId && NetworkObject != null)
            {
                _clientId = NetworkObject.OwnerClientId;
                _hasClientId = true;
            }

            if (!result.isHit) return;

            // T-ADM-05: god-mode (AdminMoveCheats). До HP-инициализации — бессмертие полное.
            if (GodModeClientIds.Contains(_clientId)) return;

            if (!_hpInitialized)
            {
                TryInitializeHp();
                if (!_hpInitialized)
                {
                    _maxHp.Value = 100;
                    _currentHp.Value = 100;
                    _hpInitialized = true;
                    _hpFallbackUsed = true;  // R3: флаг — HP будет пересчитан когда StatsServer загрузится
                    if (_hpInitCoroutine != null) StopCoroutine(_hpInitCoroutine);
                    _hpInitCoroutine = StartCoroutine(InitHpRetryLoop());  // R3: продолжаем пытаться
                    if (_debugLog) Debug.LogWarning($"[PlayerTarget] HP fallback 100 used for client={_clientId} (StatsServer not ready, retrying...)");
                }
            }

            if (_currentHp.Value <= 0 && _hpInitialized) return;

            int newHp = Mathf.Max(0, _currentHp.Value - result.finalDamage);
            _currentHp.Value = newHp;

            var ss = ProjectC.Stats.StatsServer.Instance;
            if (ss != null)
            {
                ss.RecomputeAndSendSnapshot(_clientId);
                if (_debugLog) Debug.Log($"[PlayerTarget] Snapshot sent after damage: HP={newHp}/{_maxHp.Value}, client={_clientId}");
            }
            else
            {
                Debug.LogWarning($"[PlayerTarget] StatsServer.Instance is null — cannot send HP snapshot");
            }

            if (_debugLog)
                Debug.Log($"[PlayerTarget] client={_clientId} took {result.finalDamage} from attacker={attackerClientId} (HP {_currentHp.Value + result.finalDamage} → {newHp}, isCrit={result.isCrit}, type={result.damageType})");

            if (newHp <= 0)
            {
                // T-HP01: disable input/movement on death
                var np = GetComponent<ProjectC.Player.NetworkPlayer>();
                if (np != null) np.SetInputEnabled(false);

                // Trigger death animation + schedule respawn
                var anim = GetComponentInChildren<Animator>();
                if (anim != null && anim.runtimeAnimatorController != null)
                {
                    foreach (var p in anim.parameters)
                    {
                        if (p.type == AnimatorControllerParameterType.Trigger && p.name == "Death")
                        {
                            anim.SetTrigger("Death");
                            break;
                        }
                    }
                }

                if (_debugLog) Debug.Log($"[PlayerTarget] DEATH: HP=0, scheduling respawn in {_deathRespawnDelay}s via timer. client={_clientId}, IsServer={IsServer}");
                _deathRespawnTimer = Time.time + _deathRespawnDelay;
            }
        }

        /// <summary>
        /// T-HP01-fix: Death → teleport + HP restore.
        /// Делегирует в PlayerRespawnTracker.RespawnWithHpRestore, который выполняет
        /// телепорт на точку респавна, восстанавливает HP, сбрасывает аниматор и включает управление.
        /// </summary>
        private void TriggerDeathRespawn()
        {
            // T-HP01-fix: NetworkManager.Singleton.IsServer вместо NetworkBehaviour.IsServer —
            // NB.IsServer может быть false в корутине/timer'е из-за бага NGO 2.x.
            bool isServer = Unity.Netcode.NetworkManager.Singleton != null
                         && Unity.Netcode.NetworkManager.Singleton.IsServer;

            if (_debugLog) Debug.Log($"[PlayerTarget] TriggerDeathRespawn CALLED. NM.IsServer={isServer}, NB.IsServer={IsServer}, IsSpawned={IsSpawned}, client={_clientId}");

            if (!isServer)
            {
                Debug.LogError($"[PlayerTarget] TriggerDeathRespawn: not server (NetworkManager). Aborting.");
                return;
            }

            float hpPercent = 0.3f;
            var statsServer = ProjectC.Stats.StatsServer.Instance;
            if (statsServer != null && statsServer.HealthConfig != null)
                hpPercent = statsServer.HealthConfig.RespawnHpPercent;

            // T-SOC-50: «Медик» — больше HP после смерти и меньше потери знаний.
            var socialProfile = ProjectC.Skills.SocialSkillService.GetProfile(_clientId);
            hpPercent = Mathf.Clamp01(hpPercent + socialProfile.RespawnHpBonus);

            if (_debugLog) Debug.Log($"[PlayerTarget] TriggerDeathRespawn: hpPercent={hpPercent:F2}, looking for PlayerRespawnTracker...");

            var tracker = GetComponent<ProjectC.Player.PlayerRespawnTracker>();
            if (tracker != null)
            {
                if (_debugLog) Debug.Log($"[PlayerTarget] TriggerDeathRespawn: tracker found, calling RespawnWithHpRestore. client={_clientId}");
                tracker.RespawnWithHpRestore(hpPercent);
            }
            else
            {
                Debug.LogError($"[PlayerTarget] TriggerDeathRespawn: PlayerRespawnTracker NOT FOUND! Using fallback. client={_clientId}");
                int restoreHp = Mathf.Max(1, Mathf.RoundToInt(_maxHp.Value * hpPercent));
                _currentHp.Value = restoreHp;
                var np = GetComponent<ProjectC.Player.NetworkPlayer>();
                if (np != null) np.SetInputEnabled(true);
                if (statsServer != null) statsServer.RecomputeAndSendSnapshot(_clientId);
            }

            // T-KNOWLEDGE-V2: apply death knowledge loss
            var questWorld = ProjectC.Quests.QuestWorld.Instance;
            if (questWorld != null)
            {
                // T-CB20/K11: сид из миллисекунд давал предсказуемые/повторяющиеся исходы смертей подряд —
                // энтропия Guid+TickCount на каждую смерть (редкий путь, аллокация допустима).
                var rng = new System.Random(System.Environment.TickCount ^ (int)_clientId ^ System.Guid.NewGuid().GetHashCode());
                // Высокий Интеллект защищает память персонажа и снижает шанс потери знаний при смерти
                float effInt = statsServer != null
                    ? statsServer.GetEffectiveStat(_clientId, ProjectC.Stats.StatType.Intelligence)
                    : 10f;
                float intProtection = 1f + Mathf.Max(0f, effInt - 10f) * 0.03f;
                float lossChance = Mathf.Clamp(0.25f / intProtection, 0.03f, 0.25f)
                    * (1f - socialProfile.KnowledgeLossProtection);
                lossChance = Mathf.Clamp(lossChance, 0.01f, 0.25f);
                int totalLost = questWorld.ApplyDeathKnowledgeLoss(_clientId, lossChance, rng);
                // T-CB20/K11: игрок узнаёт о потере сразу тостом с числом, а не постфактум на станции крафта.
                if (totalLost > 0)
                {
                    var nm = Unity.Netcode.NetworkManager.Singleton;
                    var playerObj = nm != null && nm.SpawnManager != null ? nm.SpawnManager.GetPlayerNetworkObject(_clientId) : null;
                    var networkPlayer = playerObj != null ? playerObj.GetComponent<ProjectC.Player.NetworkPlayer>() : null;
                    if (networkPlayer != null)
                    {
                        var rpcParams = new RpcParams
                        {
                            Send = new RpcSendParams { Target = RpcTarget.Single(_clientId, RpcTargetUse.Temp) }
                        };
                        networkPlayer.ReceiveDeathKnowledgeLossTargetRpc(totalLost, rpcParams);
                    }
                }
            }

            if (_debugLog) Debug.Log($"[PlayerTarget] TriggerDeathRespawn DONE. client={_clientId}");
        }
    }
}
