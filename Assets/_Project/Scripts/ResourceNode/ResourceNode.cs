// =====================================================================================
// ResourceNode.cs — 3D-объект сбора ресурса (Project C: The Clouds, ResourceNode)
// =====================================================================================
// Документация:
//   • docs/Mining/00_OVERVIEW.md
//   • docs/Mining/10_DESIGN.md §1.2, §1.3
//   • docs/Mining/ROADMAP.md T-G02
//
// Назначение: NetworkBehaviour-узел сбора. Содержит state machine
// (Idle / Occupied / Depleted / Cooldown) + ссылку на MetaRequirement для tool check.
// Спавнится scene-placed в WorldScene_X_Z. Сервер авторизует сбор, выдаёт предмет
// в инвентарь, переключает состояния. Клиент реплицирует состояние через NetworkVariable
// + запускает визуальную анимацию (фаза T-G06).
//
// Поток сбора (MVP):
//   1. Игрок подходит к узлу (trigger) → InteractableManager.RegisterResourceNode
//   2. Игрок нажимает F → NetworkPlayer.TryGatherNearestNode()
//      → MetaRequirementClientState.RequestCanUse(netId)
//   3. Сервер проверяет MetaRequirement.CanPlayerUse() → allow/deny (deny → toast)
//   4. OnAccessAllowed(netId) → ResourceNode.OnMetaAccessAllowed() (этот файл)
//      → GatheringClientState.RequestStartGather(netId) → RPC
//   5. Сервер: TryStartGather → _state = Occupied → register in GatheringServer
//   6. Tick (every 0.5s) → progress → SendGatherResult → клиент показывает ProgressBar
//   7. Tick на N сек → CompleteGather → AddItemDirect + Depleted/Idle
//   8. Depleted → Cooldown (n sec) → Idle
//
// MVP-граница (T-G02):
//   - Таймер идёт независимо от позиции игрока (Q2: "пусть бегает и рубит")
//   - Один игрок = один активный сбор (race protection на сервере)
//   - Анимация (T-G06) пока stub — на этом тикете не делаем
//   - Cooldown-переход и анимация — следующие тикеты
// =====================================================================================

using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using ProjectC.Core;
using ProjectC.Items;
// NOTE: `using ProjectC.MetaRequirement;` убран намеренно — внутри namespace
// ProjectC.ResourceNode компилятор C# считает `MetaRequirement` вложенным namespace
// (даже при разных именах) и путает с одноимённым type. Используем FQN ниже.
using MetaReq = ProjectC.MetaRequirement.MetaRequirement;
using MetaReqClientState = ProjectC.MetaRequirement.MetaRequirementClientState;

namespace ProjectC.ResourceNode
{
    /// <summary>
    /// Состояние узла. Реплицируется клиентам через NetworkVariable для UI-реакции.
    /// </summary>
    public enum ResourceNodeState : byte
    {
        Idle = 0,       // готов к сбору
        Occupied = 1,   // кто-то собирает (soft-lock)
        Depleted = 2,   // _currentHarvests == 0, ждёт cooldown
        Cooldown = 3,   // невидим/недоступен, таймер
    }

    [DisallowMultipleComponent]
    public class ResourceNode : NetworkBehaviour, IInteractable
    {
        // Статический реестр всех живых ResourceNode в сценах (защита от гонки порядка OnNetworkSpawn с GatheringServer)
        private static readonly Dictionary<ulong, ResourceNode> s_spawnedNodes = new Dictionary<ulong, ResourceNode>(32);
        public static IReadOnlyDictionary<ulong, ResourceNode> SpawnedNodes => s_spawnedNodes;

        public static bool TryGetSpawnedNode(ulong netId, out ResourceNode node)
            => s_spawnedNodes.TryGetValue(netId, out node) && node != null;

        [Header("Config")]
        [Tooltip("ScriptableObject с параметрами сбора. ОБЯЗАТЕЛЕН.")]
        [SerializeField] private ResourceNodeConfig _config;

        [Header("MetaRequirement (tool check)")]
        [Tooltip("MetaRequirement компонент на этом же GameObject, задающий инструменты сборщика. " +
                 "Пустой _requiredItems + RequirementLogic.All = нет требований. " +
                 "Если null — узел всегда доступен по инструментам.")]
        [SerializeField] private MetaReq _metaRequirement;

        // ==========================================================
        // Replicated state
        // ==========================================================

        // Реплицируется клиентам. Сервер пишет, клиенты читают (для UI/анимации).
        private readonly NetworkVariable<ResourceNodeState> _replicatedState = new NetworkVariable<ResourceNodeState>(
            ResourceNodeState.Idle,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        // Реплицируется остаток сборов до истощения (для 3D-подписи и UI).
        private readonly NetworkVariable<int> _replicatedRemainingHarvests = new NetworkVariable<int>(
            1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public ResourceNodeConfig Config => _config;
        public ResourceNodeState CurrentState => _replicatedState.Value;
        public int RemainingHarvests => _replicatedRemainingHarvests.Value;
        public MetaReq MetaRequirementRef => _metaRequirement;

        // IInteractable
        public string InstanceId => NetworkObjectId.ToString();
        public string DisplayName => _config != null ? _config.NodeDisplayName : "Ресурс";
        public float InteractionRadius => _config != null ? _config.GatherRange : 3f;
        public Vector3 Position => transform.position;

        /// <summary>Есть ли на узле активный MetaRequirement с непустыми требованиями.</summary>
        public bool RequiresMetaCheck()
        {
            if (_metaRequirement == null) return false;
            if (_metaRequirement.RequiredItems != null && _metaRequirement.RequiredItems.Length > 0)
                return true;
            return _metaRequirement.Logic != ProjectC.MetaRequirement.RequirementLogic.All;
        }

        // ==========================================================
        // Server-only state
        // ==========================================================

        private int _currentHarvests;              // сколько раз уже собрали с последнего восстановления
        private ulong _currentGathererClientId;    // кто сейчас собирает (0 = nobody)
        private float _gatherStartServerTime;      // server-time начала сбора
        private float _effectiveGatherSeconds;     // длительность сбора с учётом STR игрока
        private float _cooldownEndServerTime;      // server-time окончания cooldown

        // Кэш сколько собрано всего (для ID в UI "Собрано N").
        private int _totalHarvestedThisLife;

        // ==========================================================
        // Client-side: lazy-subscribe
        // ==========================================================

        private bool _subscribedToMetaReq = false;

        // T-PERF02: гонка старта спамит варнингом N раз — достаточно 1 раза за домен.
        private static bool s_warnedServerNull;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticWarnings()
        {
            s_warnedServerNull = false;
            s_spawnedNodes.Clear();
        }

        // ==========================================================
        // Client-side: animation (T-G06)
        // ==========================================================

        private Renderer _renderer;
        private readonly List<Renderer> _visualRenderers = new List<Renderer>(4);
        private readonly List<Collider> _solidColliders = new List<Collider>(2);
        private TextMeshPro _signTmp;
        private MaterialPropertyBlock _mpb;
        private Vector3 _baseScale;
        private static readonly int _emissionColorId = Shader.PropertyToID("_EmissionColor");
        private Coroutine _gatherAnimCoroutine;
        private bool _onValueChangedSubscribed = false;

        // ==========================================================
        // Unity lifecycle
        // ==========================================================

        private void Awake()
        {
            // Попытаемся автоматически найти MetaRequirement на этом же GameObject,
            // если поле не задано в инспекторе.
            if (_metaRequirement == null)
            {
                _metaRequirement = GetComponent<MetaReq>();
            }

            CacheVisualsAndColliders();

            // T-G06: инициализация материала для анимации (как LockBox)
            _renderer = GetComponent<Renderer>();
            if (_renderer == null && _visualRenderers.Count > 0)
                _renderer = _visualRenderers[0];

            if (_visualRenderers.Count > 0)
            {
                _mpb = new MaterialPropertyBlock();
                ApplyEmission(_config != null ? _config.AnimIdleEmission : Color.black);
            }
            _baseScale = transform.localScale;
            UpdateSignText(ResourceNodeState.Idle, _config != null ? _config.MaxHarvests : 1);
        }

        private void CacheVisualsAndColliders()
        {
            _visualRenderers.Clear();
            _solidColliders.Clear();
            _signTmp = null;

            Transform signTr = transform.Find("NodeSignTMP");
            if (signTr != null)
                _signTmp = signTr.GetComponent<TextMeshPro>();
            if (_signTmp == null)
                _signTmp = GetComponentInChildren<TextMeshPro>(true);

            var renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                if (_signTmp != null && r.gameObject == _signTmp.gameObject) continue;
                _visualRenderers.Add(r);
            }

            var colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                var c = colliders[i];
                if (c == null || c.isTrigger) continue;
                _solidColliders.Add(c);
            }
        }

        private void OnEnable()
        {
            // Lazy-subscribe: если MetaRequirementClientState уже создан — подпишемся.
            TrySubscribeToMetaRequirement();
            // Регистрируем сразу в InteractableManager (FindNearestResourceNode фильтрует по дистанции и IsSpawned),
            // чтобы не зависеть от физического OnTriggerEnter при выключенном CharacterController в GlobalCoordinates.
            InteractableManager.RegisterResourceNode(this);
        }

        private void OnDisable()
        {
            UnsubscribeFromMetaRequirement();
            InteractableManager.UnregisterResourceNode(this);
        }

        // ==========================================================
        // NetworkBehaviour lifecycle
        // ==========================================================

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            TrySubscribeToMetaRequirement();
            s_spawnedNodes[NetworkObjectId] = this;
            InteractableManager.RegisterResourceNode(this);

            if (IsServer)
            {
                // Резолвим item ids (InventoryWorld должен быть уже жив)
                if (_config != null)
                {
                    _config.ResolveItemIds();
                }

                // Регистрация в GatheringServer (registry для RPC dispatch).
                // Если GatheringServer.OnNetworkSpawn ещё не сработал (BootstrapScene спавнится после WorldScene_0_0),
                // GatheringServer сам подхватит нас из ResourceNode.SpawnedNodes в своём OnNetworkSpawn!
                if (GatheringServer.Instance != null)
                {
                    GatheringServer.Instance.RegisterNode(NetworkObjectId, this);
                }

                // Инициализируем счётчик на максимум (1-й сбор сразу доступен)
                _currentHarvests = 0;  // начнём с 0 — инкрементируемся после CompleteGather
                _replicatedRemainingHarvests.Value = _config != null ? _config.MaxHarvests : 1;
            }

            // T-G06: подписка на смену состояния для анимации (все клиенты, не сервер).
            if (!_onValueChangedSubscribed)
            {
                _replicatedState.OnValueChanged += OnReplicatedStateChanged;
                _replicatedRemainingHarvests.OnValueChanged += OnRemainingHarvestsChanged;
                // Если нод уже не Idle (spawned как Occupied/Depleted) — сразу применить
                OnReplicatedStateChanged(ResourceNodeState.Idle, _replicatedState.Value);
                _onValueChangedSubscribed = true;
            }
        }

        public override void OnNetworkDespawn()
        {
            // T-G06: отписка от анимации
            if (_onValueChangedSubscribed)
            {
                _replicatedState.OnValueChanged -= OnReplicatedStateChanged;
                _replicatedRemainingHarvests.OnValueChanged -= OnRemainingHarvestsChanged;
                _onValueChangedSubscribed = false;
            }

            s_spawnedNodes.Remove(NetworkObjectId);

            if (IsServer)
            {
                if (GatheringServer.Instance != null)
                {
                    GatheringServer.Instance.UnregisterNode(NetworkObjectId);
                }
            }

            InteractableManager.UnregisterResourceNode(this);
            base.OnNetworkDespawn();
        }

        // ==========================================================
        // Trigger регистрация (по аналогии с PickupItem)
        // ==========================================================

        private void OnTriggerEnter(Collider other)
        {
            InteractableManager.RegisterResourceNode(this);
        }

        private void OnTriggerExit(Collider other)
        {
            // Не удаляем из InteractableManager в OnTriggerExit: в мире мало ResourceNode,
            // а FindNearestResourceNode проверяет точную дистанцию sqrMagnitude.
            // Это защищает от ложного OnTriggerExit при переключении CharacterController.enabled в GlobalCoordinates.
        }

        // ==========================================================
        // Public Server-side API (вызывается из GatheringServer)
        // ==========================================================

        /// <summary>Сервер-only: можно ли начать сбор?</summary>
        public bool CanStartGather(ulong clientId, out string reason)
        {
            reason = "";

            if (_config == null)
            {
                reason = "ResourceNode: _config == null";
                return false;
            }

            if (_replicatedState.Value != ResourceNodeState.Idle)
            {
                reason = _replicatedState.Value == ResourceNodeState.Occupied
                    ? $"{_config.NodeDisplayName}: уже добывается"
                    : $"{_config.NodeDisplayName}: истощено (восстанавливается)";
                return false;
            }

            // MetaRequirement tool check (если компонент есть).
            if (_metaRequirement != null && RequiresMetaCheck())
            {
                if (!_metaRequirement.CanPlayerUse(clientId, out reason))
                {
                    return false;
                }
            }

            // Проверка профильного инструмента из ResourceNodeConfig (если включён строгий режим)
            if (_config.RequiredTool != null && _config.RequireToolStrictly)
            {
                if (!HasMatchingTool(clientId))
                {
                    string toolTitle = _config.RequiredToolDisplayName;
                    reason = $"Нельзя добывать «{_config.NodeDisplayName}»: нужен инструмент «{toolTitle}» (возьмите на стойке рядом с жилами!)";
                    return false;
                }
            }

            return true;
        }

        /// <summary>Есть ли у игрока в инвентаре профильный инструмент узла (_config.RequiredTool).</summary>
        public bool HasMatchingTool(ulong clientId)
        {
            if (_config == null || _config.RequiredTool == null) return false;
            var inv = InventoryWorld.Instance;
            if (inv == null) return false;
            if (_config.RequiredToolId <= 0)
                _config.ResolveItemIds();
            if (_config.RequiredToolId <= 0)
            {
                // T-MINE-REV01: инструмент есть в конфиге, но id не резолвится (битый ItemRegistry /
                // пустой InventoryWorld на старте). Не блокируем добычу навсегда — fail-open.
                Debug.LogWarning($"[ResourceNode] {name}: RequiredToolId не резолвится для " +
                                 $"'{_config.RequiredTool.name}' — проверка инструмента пропущена (fail-open).");
                return true;
            }
            return inv.CountOf(clientId, _config.RequiredToolId) > 0;
        }

        /// <summary>Сервер-only: начать сбор. Возвращает true если успешно.</summary>
        public bool TryStartGather(ulong clientId, float serverTime)
        {
            string reason;
            if (!CanStartGather(clientId, out reason))
            {
                return false;
            }

            _currentGathererClientId = clientId;
            _gatherStartServerTime = serverTime;

            // Сила (STR) ускоряет физическую добычу ресурсов: +4% скорости за каждый тир STR сверх базовых 10
            float effStr = ProjectC.Stats.StatsServer.Instance != null
                ? ProjectC.Stats.StatsServer.Instance.GetEffectiveStat(clientId, ProjectC.Stats.StatType.Strength)
                : 10f;
            float strSpeedMult = 1f + Mathf.Clamp((effStr - 10f) * 0.008f, 0f, 1.0f);
            float toolSpeedMult = HasMatchingTool(clientId) ? _config.ToolSpeedMultiplier : 1f;
            // T-SOC-50: «Быстрая добыча» ускоряет сбор.
            float skillSpeedMult = ProjectC.Skills.SocialSkillService.GetProfile(clientId).MiningSpeedMult;
            _effectiveGatherSeconds = Mathf.Max(0.35f, _config.GatherSeconds / (strSpeedMult * toolSpeedMult * skillSpeedMult));

            _replicatedState.Value = ResourceNodeState.Occupied;

            return true;
        }

        /// <summary>Сервер-only: тик таймера сбора. Вызывается из GatheringServer.Update каждые 0.5s.
        /// Возвращает результат: InProgress(progress) | Completed(name, qty, depleted) | Interrupted(reason).
        /// НЕ прерывает сбор при удалении игрока (Q2: "пусть бегает и рубит").</summary>
        public GatherTickResult TickGather(float serverTime)
        {
            // Проверка таймера
            if (_config == null)
            {
                return GatherTickResult.Interrupted("ResourceNode: _config == null");
            }

            float requiredSeconds = _effectiveGatherSeconds > 0.1f ? _effectiveGatherSeconds : _config.GatherSeconds;
            float elapsed = serverTime - _gatherStartServerTime;
            if (elapsed < requiredSeconds)
            {
                // InProgress
                return GatherTickResult.InProgress(elapsed / requiredSeconds);
            }

            // Время вышло — завершаем сбор
            return CompleteGather();
        }

        private GatherTickResult CompleteGather()
        {
            if (_config == null)
            {
                return GatherTickResult.Interrupted("ResourceNode: _config == null");
            }

            var inv = InventoryWorld.Instance;
            if (inv == null)
            {
                // Не критично: инвентарь ещё не инициализирован. Оставим Idle.
                _currentGathererClientId = 0;
                _replicatedState.Value = ResourceNodeState.Idle;
                return GatherTickResult.Interrupted("Инвентарь не инициализирован");
            }

            // T-Gxx: BootstrapScene timing fix — если OnNetworkSpawn вызвался ДО
            // InventoryServer.OnNetworkSpawn, то _resultItemId мог остаться -1.
            // Пере-резолвим здесь, перед AddItemDirect.
            if (_config.ResultItemId <= 0 || inv.GetItemDefinition(_config.ResultItemId) == null)
            {
                _config.ResolveItemIds();
            }

            ulong gathererId = _currentGathererClientId;
            int targetYield = UnityEngine.Random.Range(_config.MinYield, _config.MaxYield + 1);

            // Бонусный выход (+1 шт.) от Силы (STR) и профильного инструмента
            float effStr = ProjectC.Stats.StatsServer.Instance != null
                ? ProjectC.Stats.StatsServer.Instance.GetEffectiveStat(gathererId, ProjectC.Stats.StatType.Strength)
                : 10f;
            float strBonusChance = Mathf.Clamp((effStr - 10f) * _config.StrBonusYieldChancePerPoint, 0f, 0.60f);
            float toolBonusChance = HasMatchingTool(gathererId) ? _config.ToolBonusYieldChance : 0f;
            float totalBonusChance = Mathf.Clamp01(strBonusChance + toolBonusChance);
            if (totalBonusChance > 0f && UnityEngine.Random.value < totalBonusChance)
            {
                targetYield += 1;
            }

            // T-SOC-50: «Старатель I–III» — шанс лишней единицы, «Редкие жилы» — отдельный шанс.
            var socialMining = ProjectC.Skills.SocialSkillService.GetProfile(gathererId);
            if (socialMining.MiningYieldChance > 0f && UnityEngine.Random.value < socialMining.MiningYieldChance)
            {
                targetYield += 1;
            }
            bool rareVein = socialMining.MiningRareChance > 0f && UnityEngine.Random.value < socialMining.MiningRareChance;
            if (rareVein)
            {
                targetYield += 1;
                Debug.Log($"[ResourceNode] Rare vein: client={gathererId} node={_config.NodeDisplayName} (+1)");
            }

            int grantedQty = 0;
            string lastErrorMessage = null;
            for (int i = 0; i < targetYield; i++)
            {
                var addResult = inv.AddItemDirect(
                    gathererId,
                    _config.ResultItemId,
                    _config.ResultItemType);
                if (!addResult.IsSuccess)
                {
                    lastErrorMessage = addResult.message;
                    if (grantedQty == 0)
                    {
                        Debug.LogWarning($"[ResourceNode] CompleteGather: AddItemDirect failed: " +
                            $"code={addResult.code} msg={addResult.message} itemId={_config.ResultItemId}");
                    }
                    break;
                }
                grantedQty++;
            }

            if (grantedQty <= 0)
            {
                string reason = !string.IsNullOrEmpty(lastErrorMessage) ? lastErrorMessage : "Инвентарь полон";
                _currentGathererClientId = 0;
                _replicatedState.Value = ResourceNodeState.Idle;
                return GatherTickResult.Interrupted(reason);
            }

            // T-MINE-REV01 CRITICAL FIX: отправляем обновлённый снапшот инвентаря клиенту,
            // чтобы добытый ресурс сразу отображался в UI инвентаря и крафт-столах!
            ProjectC.Items.Network.InventoryServer.Instance?.PushSnapshot(gathererId);

            _currentHarvests++;
            _totalHarvestedThisLife += grantedQty;
            int remaining = Mathf.Max(0, _config.MaxHarvests - _currentHarvests);
            _replicatedRemainingHarvests.Value = remaining;
            string itemName = _config.NodeDisplayName;

            // Узел истощён?
            if (_currentHarvests >= _config.MaxHarvests)
            {
                _currentGathererClientId = 0;
                _replicatedState.Value = ResourceNodeState.Depleted;
                _cooldownEndServerTime = serverTimeSafe() + _config.CooldownSeconds;

                // Через gathering state.tick — этот tick завершает, дальше cooldown-режим
                return GatherTickResult.Completed(itemName, grantedQty, _config.ResultItemId, remaining, _config.MaxHarvests, depleted: true);
            }

            // Ещё есть что собирать → возвращаем в Idle
            _currentGathererClientId = 0;
            _replicatedState.Value = ResourceNodeState.Idle;

            return GatherTickResult.Completed(itemName, grantedQty, _config.ResultItemId, remaining, _config.MaxHarvests, depleted: false);
        }

        private static float serverTimeSafe()
        {
            // Единые часы с GatheringServer.Update (Time.realtimeSinceStartup) — иначе
            // cooldown (запущенный на tick) использует ServerTime.Time, а
            // _cooldownEndServerTime считается от realtimeSinceStartup → рассогласование.
            return Time.realtimeSinceStartup;
        }

        /// <summary>Сервер-only: отменить активный сбор (disconnect / внешний cancel).
        /// НЕ вызывается при движении игрока (Q2).</summary>
        public void CancelGather()
        {
            if (_replicatedState.Value != ResourceNodeState.Occupied) return;
            _currentGathererClientId = 0;
            _replicatedState.Value = ResourceNodeState.Idle;
        }

        /// <summary>Сервер-only: вызывается из GatheringServer.Update каждый кадр —
        /// проверяет cooldown и возвращает узел из Depleted → Idle когда время вышло.</summary>
        public bool TickCooldown(float serverTime)
        {
            if (_replicatedState.Value != ResourceNodeState.Depleted
                && _replicatedState.Value != ResourceNodeState.Cooldown)
                return true;
            if (serverTime < _cooldownEndServerTime) return false;

            // Cooldown закончился — узел снова готов
            _currentHarvests = 0;
            _replicatedRemainingHarvests.Value = _config != null ? _config.MaxHarvests : 1;
            _replicatedState.Value = ResourceNodeState.Idle;
            return true;
        }

        // ==========================================================
        // Client-side: обработка MetaRequirementClientState.OnAccessAllowed
        // ==========================================================

        private void TrySubscribeToMetaRequirement()
        {
            if (_subscribedToMetaReq) return;
            if (MetaReqClientState.Instance == null) return;
            MetaReqClientState.Instance.OnAccessAllowed += OnMetaAccessAllowed;
            _subscribedToMetaReq = true;
        }

        private void UnsubscribeFromMetaRequirement()
        {
            if (!_subscribedToMetaReq) return;
            if (MetaReqClientState.Instance != null)
            {
                MetaReqClientState.Instance.OnAccessAllowed -= OnMetaAccessAllowed;
            }
            _subscribedToMetaReq = false;
        }

        private void OnMetaAccessAllowed(ulong netId)
        {
            if (netId != NetworkObjectId) return;

            // MetaReq tool check прошёл → стартуем сбор на сервере.
            GatheringClientState.Instance?.RequestStartGather(netId);
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            // Сфера = зона сбора
            if (_config != null)
            {
                Gizmos.color = new Color(0.5f, 1f, 0.5f, 0.3f);
                Gizmos.DrawWireSphere(transform.position, _config.GatherRange);
            }
        }

        private void OnValidate()
        {
            if (_config == null)
            {
                Debug.LogWarning($"[ResourceNode] '{gameObject.name}': _config не задан. " +
                                 "Сбор работать не будет.", this);
            }
        }
#endif

        // ==========================================================
        // T-G06: Client-side animation
        // ==========================================================

        private void OnRemainingHarvestsChanged(int previous, int current)
        {
            UpdateSignText(_replicatedState.Value, current);
        }

        private void OnReplicatedStateChanged(ResourceNodeState previous, ResourceNodeState current)
        {
            UpdateSignText(current, _replicatedRemainingHarvests.Value);

            if (!IsClient) return; // анимация только на клиентах (Host — тоже клиент, skip только для dedicated server)

            // Остановить текущую анимацию
            if (_gatherAnimCoroutine != null)
            {
                StopCoroutine(_gatherAnimCoroutine);
                _gatherAnimCoroutine = null;
            }

            switch (current)
            {
                case ResourceNodeState.Idle:
                    // Вернуть scale к базовому, emission к покою, включить меши и твёрдые коллайдеры
                    transform.localScale = _baseScale;
                    SetVisualsVisible(true);
                    ApplyEmission(_config != null ? _config.AnimIdleEmission : Color.black);
                    break;

                case ResourceNodeState.Occupied:
                    SetVisualsVisible(true);
                    // LOOP: scale-pulse + emissive flash
                    _gatherAnimCoroutine = StartCoroutine(GatherPulse());
                    break;

                case ResourceNodeState.Depleted:
                    // Плавное уменьшение визуала без деактивации корневого NetworkObject
                    _gatherAnimCoroutine = StartCoroutine(Disappear());
                    break;

                case ResourceNodeState.Cooldown:
                    SetVisualsVisible(false);
                    break;
            }
        }

        private System.Collections.IEnumerator GatherPulse()
        {
            if (_config == null) yield break;
            float amplitude = _config.AnimScaleAmplitude;
            float period = _config.AnimPulsePeriod;
            Color idleEm = _config.AnimIdleEmission;
            Color gatherEm = _config.AnimGatherEmission;

            while (true)
            {
                float t = Mathf.Sin(Time.time * (2f * Mathf.PI / Mathf.Max(0.01f, period)));
                // scale: 1.0 ± amplitude
                transform.localScale = _baseScale * (1.0f + amplitude * t);
                // emissive: плавно между idle и gather
                float emLerp = (t + 1f) * 0.5f; // 0..1
                ApplyEmission(Color.Lerp(idleEm, gatherEm, emLerp));
                yield return null;
            }
        }

        private System.Collections.IEnumerator Disappear()
        {
            if (_config == null) yield break;
            float duration = _config.AnimHiddenDuration;
            float elapsed = 0f;
            Vector3 startScale = transform.localScale;
            Vector3 depletedScale = _baseScale * 0.35f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float k = Mathf.Clamp01(elapsed / duration);
                transform.localScale = Vector3.Lerp(startScale, depletedScale, k);
                if (_config != null) ApplyEmission(Color.Lerp(_config.AnimGatherEmission, _config.AnimIdleEmission, k));
                yield return null;
            }
            transform.localScale = _baseScale;
            SetVisualsVisible(false);
        }

        private void SetVisualsVisible(bool visible)
        {
            for (int i = 0; i < _visualRenderers.Count; i++)
            {
                if (_visualRenderers[i] != null)
                    _visualRenderers[i].enabled = visible;
            }
            for (int i = 0; i < _solidColliders.Count; i++)
            {
                if (_solidColliders[i] != null)
                    _solidColliders[i].enabled = visible;
            }
        }

        private void ApplyEmission(Color color)
        {
            if (_mpb == null || _visualRenderers.Count == 0) return;
            for (int i = 0; i < _visualRenderers.Count; i++)
            {
                var r = _visualRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(_emissionColorId, color);
                r.SetPropertyBlock(_mpb);
            }
        }

        public void UpdateSignText(ResourceNodeState state, int remainingHarvests)
        {
            if (_signTmp == null || _config == null) return;
            string title = _config.NodeDisplayName;
            int maxH = Mathf.Max(1, _config.MaxHarvests);
            int rem = Mathf.Clamp(remainingHarvests, 0, maxH);
            string actionVerb = _config.GatherType switch
            {
                GatherType.Mining => "Добывать руду",
                GatherType.Lambering => "Рубить древесину",
                GatherType.Gathering => "Собирать ресурс",
                _ => "Добывать"
            };
            string toolLine = "";
            if (_config.RequiredTool != null)
            {
                string toolName = _config.RequiredToolDisplayName;
                toolLine = _config.RequireToolStrictly
                    ? $"\n<size=58%><color=#FFD166>Нужен инструмент: {toolName}</color></size>"
                    : $"\n<size=58%><color=#B2C2D8>Бонус от: {toolName}</color></size>";
            }

            switch (state)
            {
                case ResourceNodeState.Idle:
                    _signTmp.text = $"{title}\n<size=68%><color=#A8E6BE>[F] {actionVerb} ({rem}/{maxH})</color></size>{toolLine}";
                    break;
                case ResourceNodeState.Occupied:
                    _signTmp.text = $"{title}\n<size=68%><color=#FFD166>⛏ Идёт добыча… ({rem}/{maxH})</color></size>";
                    break;
                case ResourceNodeState.Depleted:
                case ResourceNodeState.Cooldown:
                    _signTmp.text = $"{title}\n<size=68%><color=#8892A0>[Истощено — восстановление]</color></size>";
                    break;
            }
        }
    }

    /// <summary>
    /// Результат одного тика сбора. Сериализуется в RPC.
    /// </summary>
    public struct GatherTickResult
    {
        public enum ResultType : byte
        {
            InProgress = 0,
            Completed = 1,
            Interrupted = 2,
        }

        public ResultType Type;
        public float Progress;        // 0..1 для клиента (ProgressBar)
        public string Message;        // для toast'а при Interrupted
        public string ItemName;       // имя предмета при Completed
        public int Quantity;          // сколько реально добавлено в инвентарь за этот сбор (при Completed)
        public int ItemId;            // ID предмета в InventoryWorld
        public int RemainingHarvests; // сколько сборов осталось на узле до истощения
        public int MaxHarvests;       // максимум сборов на узле
        public bool IsDepleted;       // узел ушёл в Depleted? (при Completed)

        public static GatherTickResult InProgress(float progress, string itemName = "")
            => new GatherTickResult { Type = ResultType.InProgress, Progress = Mathf.Clamp01(progress), ItemName = itemName };

        public static GatherTickResult Completed(string itemName, int quantity, int itemId, int remainingHarvests, int maxHarvests, bool depleted)
            => new GatherTickResult
            {
                Type = ResultType.Completed,
                ItemName = itemName,
                Quantity = quantity,
                ItemId = itemId,
                RemainingHarvests = remainingHarvests,
                MaxHarvests = maxHarvests,
                IsDepleted = depleted,
            };

        public static GatherTickResult Interrupted(string message)
            => new GatherTickResult
            {
                Type = ResultType.Interrupted,
                Message = message,
            };
    }
}
