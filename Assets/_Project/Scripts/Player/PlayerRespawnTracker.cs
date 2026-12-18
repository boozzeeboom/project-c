using Unity.Netcode;
using UnityEngine;
using ProjectC.World;
using ProjectC.World.FloatingOrigin.Network;

namespace ProjectC.Player
{
    /// <summary>
    /// Отслеживает состояние игрока для респавна.
    /// Должен быть на том же GameObject что и NetworkPlayer/CharacterController.
    ///
    /// Server-authoritative: проверка Y < 0 и телепорт на сервере.
    /// Клиент получает позицию через ClientRpc.
    ///
    /// OnTriggerEnter: смена активной точки респавна при входе в триггер-зону.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerRespawnTracker : NetworkBehaviour
    {
        [Header("Fall Threshold")]
        [Tooltip("Y-координата, ниже которой считается что игрок упал и нужен респавн.")]
        [SerializeField] private float _deathY = 0f;

        [Tooltip("Задержка в секундах перед респавном после обнаружения падения.")]
        [SerializeField] private float _respawnDelay = 0.5f;

        [Header("Ship Respawn Proximity")]
        [Tooltip("Максимальная дистанция до owned корабля для респавна на нём.")]
        [SerializeField] private float _ownedShipRespawnRadius = 200f; // T-PLAYER-PERSIST D5

        [Header("Platform Rescue (T-PAROM-22)")]
        [Tooltip("Кабинка должна быть выше игрока минимум на столько (м). Меньше — хопы/прыжки, не трогаем.")]
        [SerializeField] private float _rescueDropMin = 4f;
        [Tooltip("Кабинка выше игрока максимум на столько (м). Дальше — обычный death-путь.")]
        [SerializeField] private float _rescueDropMax = 60f;
        [Tooltip("Горизонтальный радиус от кабинки (м).")]
        [SerializeField] private float _rescueRadius = 12f;
        [Tooltip("Минимальная скорость падения для спасения (м/с). Стоит/идёт — не трогаем.")]
        [SerializeField] private float _rescueFallSpeed = 2.5f;
        [Tooltip("Кулдаун спасения (с).")]
        [SerializeField] private float _rescueCooldownSec = 20f;

        [Header("Debug")]
        [Tooltip("Логировать события респавна.")]
        [SerializeField] private bool _debugLog = false;

        // Состояние
        private CharacterController _controller;
        private RespawnManager _respawnManager;
        private int _currentRespawnIndex = -1;
        private float _fallStartTime = float.MaxValue;
        private bool _isRespawning;
        // T-PAROM-22: история высоты для скорости падения (server-side, работает
        // и для remote-клиентов: позиции реплицированы, счётчики owner-side нет).
        private float _rescuePrevY;
        private float _rescuePrevTime;
        private bool _rescueHasPrev;
        private float _lastRescueTime = float.NegativeInfinity;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
        }

        private void Start()
        {
            // Находим RespawnManager (должен быть в BootstrapScene)
            _respawnManager = FindAnyObjectByType<RespawnManager>();
            if (_respawnManager == null)
            {
                Debug.LogWarning("[PlayerRespawnTracker] RespawnManager not found in scene. Respawn will not work.");
            }
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            _currentRespawnIndex = -1;
            _fallStartTime = float.MaxValue;
            _isRespawning = false;
        }

        private void Update()
        {
            // R1 (ARCHITECTURE_AUDIT): унифицированный IsServer guard — NM.Singleton.IsServer
            // вместо NB.IsServer (тот же баг NGO 2.x, что был в PlayerTarget).
            bool isServer = Unity.Netcode.NetworkManager.Singleton != null
                         && Unity.Netcode.NetworkManager.Singleton.IsServer;
            if (!isServer) return;
            if (_isRespawning) return;

            // T-PAROM-22: подхват с парома раньше всего (менеджер не нужен).
            if (TryPlatformRescue(transform.position.y))
                return;

            if (_respawnManager == null) return;

            float y = transform.position.y;
            // T-PERF06: payload-строка строится только при включённом пробнике — иначе это
            // одна промежуточная строка на игрока каждый кадр (RecordEvent и так no-op).
            if (GlobalMotionRuntimeEvidenceProbe.IsActive)
                GlobalMotionRuntimeEvidenceProbe.RecordEvent("respawn", "Update.begin", $"owner={OwnerClientId} y={y:F3} deathY={_deathY:F3} respawning={_isRespawning} fallStart={_fallStartTime:F3}");

            if (y <= _deathY)
            {
                if (_fallStartTime > Time.time)
                {
                    _fallStartTime = Time.time;
                }

                if (Time.time - _fallStartTime >= _respawnDelay)
                {
                    GlobalMotionRuntimeEvidenceProbe.RecordEvent("respawn", "FallThresholdReached", $"owner={OwnerClientId} y={y:F3} elapsed={(Time.time - _fallStartTime):F3} delay={_respawnDelay:F3}");
                    PerformRespawn();
                }
            }
            else
            {
                // Сброс таймера если игрок выше порога
                _fallStartTime = float.MaxValue;
            }
        }

        /// <summary>
        /// T-PAROM-22: подхват падающего с кабинки парома. Чисто геометрический,
        /// server-side: работает и для remote-клиентов (позиции реплицированы,
        /// owner-состояние carry не нужно). Условия: cooldown истёк, падает
        /// (скорость по истории Y, не по _velocity), кабинка выше на
        /// [_rescueDropMin, _rescueDropMax] и в радиусе. Иначе false (дальше —
        /// обычный death-путь). Намеренный спрыг в радиусе вернёт (v1).
        /// </summary>
        private bool TryPlatformRescue(float y)
        {
            float now = Time.time;
            float dt = _rescueHasPrev ? Mathf.Max(now - _rescuePrevTime, 1e-4f) : 0f;
            float fallSpeed = (_rescueHasPrev && dt > 0f) ? (_rescuePrevY - y) / dt : 0f;
            _rescuePrevY = y;
            _rescuePrevTime = now;
            _rescueHasPrev = true;

            if (fallSpeed < _rescueFallSpeed) return false;
            if (now - _lastRescueTime < _rescueCooldownSec) return false;

            var routes = ProjectC.World.Parom.ParomRoute.Active;
            for (int i = 0; i < routes.Count; i++)
            {
                var route = routes[i];
                if (route == null || !route.IsSpawned || route.TrolleyTransform == null) continue;
                Vector3 tp = route.TrolleyTransform.position;
                float dy = tp.y - y;
                if (dy < _rescueDropMin || dy > _rescueDropMax) continue;
                float dx = transform.position.x - tp.x;
                float dz = transform.position.z - tp.z;
                if (dx * dx + dz * dz > _rescueRadius * _rescueRadius) continue;
                TeleportToClientRpc(route.GetBoardingPoint());
                _fallStartTime = float.MaxValue;
                _lastRescueTime = now;
                _rescueHasPrev = false;
                Debug.Log($"[PlayerRespawnTracker] T-PAROM-22: rescued client={OwnerClientId} onto '{route.RouteId}' (fell {dy:F1}m)");
                return true;
            }
            return false;
        }

        /// <summary>
        /// Выполнить телепорт на точку респавна.
        /// Возвращает true если телепорт был инициирован, false если пропущен
        /// (RespawnManager не найден, или уже в процессе респавна).
        /// </summary>
        private bool PerformRespawn()
        {
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("respawn", "PerformRespawn.begin", $"owner={OwnerClientId} position={transform.position} server={IsServer} client={IsClient}");
            if (_isRespawning)
            {
                if (_debugLog) Debug.LogWarning($"[PlayerRespawnTracker] PerformRespawn skipped: already respawning (client={OwnerClientId})");
                return false;
            }
            _isRespawning = true;
            _fallStartTime = float.MaxValue;

            // T-PLAYER-PERSIST + T-FO09C: ship-цепочка спасения
            // (текущий → последний → ближайший owned), единый источник.
            var autoPlayer = GetComponent<NetworkPlayer>();
            // T-VOX22: смерть в шахте — респавн у mine-якоря пары, не на поверхность/корабль.
            if (autoPlayer != null
                && ProjectC.World.VoxelMine.MinePortalService.TryGetMineRespawnPoint(autoPlayer, out Vector3 mineRespawnPos))
            {
                EnsureDeathBelow(mineRespawnPos.y);
                TeleportToClientRpc(mineRespawnPos);
                if (_debugLog)
                    Debug.Log($"[PlayerRespawnTracker] T-VOX22: mine respawn for client={OwnerClientId} at {mineRespawnPos}");
                if (IsServer && !IsClient)
                    Invoke(nameof(ResetRespawningFlag), 0.5f);
                return true;
            }

            if (TryResolveShipRescuePosition(autoPlayer, out Vector3 autoShipPos, out string autoSource))
            {
                TeleportToClientRpc(autoShipPos);
                if (_debugLog)
                    Debug.Log($"[PlayerRespawnTracker] Ship-proximity respawn ({autoSource}) for client={OwnerClientId} at ship exit {autoShipPos}");

                if (IsServer && !IsClient)
                    Invoke(nameof(ResetRespawningFlag), 0.5f);
                return true;
            }

            // T-HP01: защита от null если RespawnManager не найден в сцене
            if (_respawnManager == null)
            {
                _respawnManager = FindAnyObjectByType<RespawnManager>();
                if (_respawnManager == null)
                {
                    Debug.LogError($"[PlayerRespawnTracker] CRITICAL: RespawnManager not found in any loaded scene! Teleport skipped. client={OwnerClientId}");
                    _isRespawning = false;
                    return false;
                }
            }

            // Если точка не назначена — используем fallback (индекс 0)
            int index = _currentRespawnIndex >= 0 ? _currentRespawnIndex : 0;
            Vector3 targetPos = _respawnManager.GetEffectivePosition(index);

            if (_debugLog) Debug.Log($"[PlayerRespawnTracker] Respawning player {OwnerClientId} to index={index} pos={targetPos} (respawnPoints.Count={_respawnManager.Count})");

            TeleportToClientRpc(targetPos);

            // T-HP01: сброс флага на сервере (ClientRpc не доходит до dedicated server)
            if (IsServer && !IsClient)
                Invoke(nameof(ResetRespawningFlag), 0.5f);

            return true;
        }

        /// <summary>
        /// T-PLAYER-PERSIST (D5): поиск ближайшего owned корабля для респавна.
        /// </summary>
        private bool TryFindNearestOwnedShip(NetworkPlayer np, out Vector3 nearestPos)
        {
            nearestPos = Vector3.zero;

            if (np == null || Unity.Netcode.NetworkManager.Singleton == null) return false;

            ulong clientId = np.OwnerClientId;
            var allShips = FindObjectsByType<ShipController>();
            ShipController nearestShip = null;
            float nearestDistSq = float.MaxValue;
            float proximityThresholdSq = _ownedShipRespawnRadius * _ownedShipRespawnRadius;

            foreach (var ship in allShips)
            {
                if (!ship.IsSpawned) continue;

                // Проверка владения через MetaRequirementRegistry
                bool isOwned = ProjectC.MetaRequirement.MetaRequirementRegistry.Instance != null
                    && ProjectC.MetaRequirement.MetaRequirementRegistry.Instance.CanPlayerUse(clientId, ship.NetworkObjectId);

                if (!isOwned) continue;

                float distSq = (ship.transform.position - transform.position).sqrMagnitude;
                if (distSq < nearestDistSq && distSq <= proximityThresholdSq)
                {
                    nearestDistSq = distSq;
                    nearestShip = ship;
                }
            }

            if (nearestShip != null)
            {
                nearestPos = nearestShip.GetExitPosition();
                return true;
            }

            return false;
        }

        private void ResetRespawningFlag()
        {
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("respawn", "ResetRespawningFlag", $"owner={OwnerClientId} position={transform.position}");
            _isRespawning = false;
        }

        [ClientRpc]
        private void TeleportToClientRpc(Vector3 targetPosition)
        {
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("respawn", "TeleportRpc.begin", $"owner={OwnerClientId} target={targetPosition} position={transform.position} isOwner={IsOwner} isServer={IsServer} isClient={IsClient}");
            // Отключаем CharacterController чтобы избежать конфликта с ручной установкой позиции
            if (_controller != null)
            {
                _controller.enabled = false;
            }

            GlobalMotionRuntimeEvidenceProbe.RecordEvent("respawn", "TeleportRpc.beforePositionWrite", $"owner={OwnerClientId} target={targetPosition} controllerEnabled={_controller != null && _controller.enabled}");
            transform.position = targetPosition;
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("respawn", "TeleportRpc.afterPositionWrite", $"owner={OwnerClientId} position={transform.position}");

            if (_controller != null)
            {
                _controller.enabled = true;
            }

            // Сбрасываем скорость (чтобы не продолжить падение)
            var networkPlayer = GetComponent<NetworkPlayer>();
            if (networkPlayer != null)
            {
                networkPlayer.ResetVelocity();
            }

            Physics.SyncTransforms();
            GlobalMotionRuntimeEvidenceProbe.RecordEvent("respawn", "TeleportRpc.afterPhysicsSync", $"owner={OwnerClientId} position={transform.position} controllerEnabled={_controller != null && _controller.enabled}");

            _isRespawning = false;

            GlobalMotionRuntimeEvidenceProbe.RecordEvent("respawn", "TeleportRpc.end", $"owner={OwnerClientId} position={transform.position} target={targetPosition} controllerEnabled={_controller != null && _controller.enabled}");
            if (_debugLog && IsOwner)
            {
                Debug.Log($"[PlayerRespawnTracker] Client teleported to {targetPosition}");
            }
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            _isRespawning = false;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_respawnManager == null) return;

            int index = _respawnManager.FindRespawnIndex(other);
            if (index >= 0)
            {
                _currentRespawnIndex = index;
                if (_debugLog && (IsOwner || IsServer))
                {
                    Debug.Log($"[PlayerRespawnTracker] Respawn point set to index={index} via trigger '{other.name}'");
                }
            }
        }

        /// <summary>T-ADM-03: сеттер для AdminLogBus (мастер-mute). Поле и if'ы не трогаем.</summary>
        public void SetDebugLog(bool v) => _debugLog = v;

        /// <summary>
        /// T-HP01: Сброс таймера падения. Вызывается после респавна чтобы не тригерился мгновенно.
        /// </summary>
        public void ResetFallTimer()
        {
            _fallStartTime = float.MaxValue;
        }

        /// <summary>
        /// T-FO06DB: сдвиг абсолютных Y-референсов вместе с миром при controlled rebase.
        /// Без этого после F8 легитимная земля оказывается ниже _deathY и игрок
        /// бесконечно ретелепортируется каждые _respawnDelay секунд (см. f8_3.txt:
        /// y=-56.9 при deathY=0 после сдвига -2560). Вызывается slice на сервере
        /// один раз за транзакцию (успех: +translation, rollback: -translation).
        /// </summary>
        public void ApplyRebaseTranslation(Vector3 translation)
        {
            _deathY += translation.y;
            _fallStartTime = float.MaxValue;
        }

        /// <summary>
        /// T-FO-PERSIST02: опустить порог падения под восстановленную точку.
        /// Свежий старт всегда начинает с _deathY = 0, а валидный сейв (пост-F8)
        /// может лежать ниже — без этого restore телепортирует в точку, которую
        /// Update через 0.5с сочтёт падением, и игрок улетает на спавн.
        /// Только опускает, никогда не поднимает; сбрасывает таймер падения.
        /// </summary>
        public void EnsureDeathBelow(float y, float margin = 50f)
        {
            float floor = y - Mathf.Max(0f, margin);
            if (floor < _deathY)
                _deathY = floor;
            _fallStartTime = float.MaxValue;
        }

        /// <summary>
        /// Публичный метод для принудительной установки индекса респавна из кода.
        /// </summary>
        public void SetRespawnIndex(RespawnManager manager, int index)
        {
            if (manager != null) _respawnManager = manager;
            _currentRespawnIndex = index;
        }

        /// <summary>
        /// Публичный ServerRpc для ручного запроса респавна.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestRespawnServerRpc()
        {
            PerformRespawn();
        }

        /// <summary>
        /// T-PLAYER-PERSIST: принудительный респавн на дефолтную точку (игнорирует корабли).
        /// Вызывается из EscMenu «СПАСЕНИЕ» когда игрок застрял.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void ForceDefaultRespawnServerRpc()
        {
            PerformDefaultRespawn();
        }

        /// <summary>
        /// T-FO09C: общая ship-цепочка спасения (текущий → последний → ближайший
        /// owned). Раньше жила только в PerformRespawn, а ручное «Спасение»
        /// (PerformDefaultRespawn) шло мимо неё сразу на дефолтную точку —
        /// после удаления граунда под спавном (06K) это возврат в пустоту.
        /// Позиции live (GetExitPosition/поиск), сдвиги мира переживают.
        /// </summary>
        private bool TryResolveShipRescuePosition(NetworkPlayer np, out Vector3 shipPos, out string source)
        {
            shipPos = Vector3.zero;
            source = null;
            if (np != null && np.IsInShip && np.CurrentShip != null && np.CurrentShip.IsSpawned)
            {
                shipPos = np.CurrentShip.GetExitPosition();
                source = "IsInShip";
                return true;
            }
            if (np != null && np.LastShip != null && np.LastShip.IsSpawned)
            {
                shipPos = np.LastShip.GetExitPosition();
                source = "LastShip";
                return true;
            }
            if (TryFindNearestOwnedShip(np, out Vector3 nearestShipPos))
            {
                shipPos = nearestShipPos;
                source = "NearestOwned";
                return true;
            }
            return false;
        }

        /// <summary>
        /// T-FO09M: ручное «Спасение» (Esc-меню) идёт СТРОГО на дефолтную точку
        /// в городе — это кнопка «застрял», способ вернуться на спавн даже
        /// с кораблём. Ship-цепочка здесь НЕ применяется (см. T-FO09C-revert):
        /// возврат на корабль — только автореспавн при падении (PerformRespawn)
        /// и посадка при перезаходе (WaitForShipAndBoard).
        /// </summary>
        private void PerformDefaultRespawn()
        {
            if (_isRespawning)
            {
                if (_debugLog) Debug.LogWarning($"[PlayerRespawnTracker] PerformDefaultRespawn skipped: already respawning (client={OwnerClientId})");
                return;
            }
            _isRespawning = true;
            _fallStartTime = float.MaxValue;

            if (_respawnManager == null)
            {
                _respawnManager = FindAnyObjectByType<RespawnManager>();
                if (_respawnManager == null)
                {
                    Debug.LogError($"[PlayerRespawnTracker] ForceDefaultRespawn: RespawnManager not found! client={OwnerClientId}");
                    _isRespawning = false;
                    return;
                }
            }

            int index = _currentRespawnIndex >= 0 ? _currentRespawnIndex : 0;
            Vector3 targetPos = _respawnManager.GetEffectivePosition(index);

            if (_debugLog) Debug.Log($"[PlayerRespawnTracker] ForceDefaultRespawn: client={OwnerClientId} to index={index} pos={targetPos}");

            TeleportToClientRpc(targetPos);

            if (IsServer && !IsClient)
                Invoke(nameof(ResetRespawningFlag), 0.5f);
        }

        /// <summary>
        /// T-HP01: Респавн с восстановлением HP до процента от максимума.
        /// Вызывается из PlayerTarget.ApplyDamage при смерти (серверный код).
        /// Выполняет стандартный телепорт + восстанавливает HP на PlayerTarget.
        /// </summary>
        public void RespawnWithHpRestore(float hpPercent)
        {
            bool isServer = Unity.Netcode.NetworkManager.Singleton != null
                         && Unity.Netcode.NetworkManager.Singleton.IsServer;

            if (!isServer)
            {
                Debug.LogError($"[PlayerRespawnTracker] RespawnWithHpRestore: not server. Aborting. client={OwnerClientId}");
                return;
            }

            if (_debugLog) Debug.Log($"[PlayerRespawnTracker] RespawnWithHpRestore START: hpPercent={hpPercent:F2}, client={OwnerClientId}");

            bool teleported = PerformRespawn();
            if (!teleported)
            {
                // Телепорт не удался — НЕ восстанавливаем HP и НЕ включаем ввод.
                // Иначе персонаж оживёт на месте смерти без перемещения.
                Debug.LogError($"[PlayerRespawnTracker] RespawnWithHpRestore ABORTED: PerformRespawn failed. HP and input NOT restored. client={OwnerClientId}");
                return;
            }

            // R2 (ARCHITECTURE_AUDIT): сброс таймера падения после успешного телепорта.
            // Если точка респавна ниже _deathY, без сброса игрок мгновенно упадёт снова.
            ResetFallTimer();

            // T-HP01-fix: сбросить Death-анимацию, иначе персонаж продолжит лежать трупом.
            var anim = GetComponentInChildren<Animator>();
            if (anim != null && anim.runtimeAnimatorController != null)
            {
                anim.ResetTrigger("Death");
                if (anim.HasState(0, Animator.StringToHash("Idle")))
                    anim.Play("Idle", 0, 0f);
                if (_debugLog) Debug.Log($"[PlayerRespawnTracker] Animator: Death reset, Idle played. client={OwnerClientId}");
            }

            var playerTarget = GetComponent<ProjectC.Combat.PlayerTarget>();
            if (playerTarget != null)
            {
                int restoreHp = Mathf.Max(1, Mathf.RoundToInt(playerTarget.GetMaxHp() * hpPercent));
                playerTarget.SetHp(restoreHp);
                if (_debugLog) Debug.Log($"[PlayerRespawnTracker] HP restored to {restoreHp}/{playerTarget.GetMaxHp()} ({hpPercent:P0}) for client={OwnerClientId}");
            }

            // T-HP01: перевключить управление после респавна
            var np = GetComponent<NetworkPlayer>();
            if (np != null)
            {
                np.SetInputEnabled(true);
                if (_debugLog) Debug.Log($"[PlayerRespawnTracker] Input ENABLED. client={OwnerClientId}");
            }

            if (_debugLog) Debug.Log($"[PlayerRespawnTracker] RespawnWithHpRestore COMPLETE. client={OwnerClientId}");
        }
    }
}
