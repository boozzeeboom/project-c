// T-DOCK-06: DockingPadTriggerBox — триггерная зона одного docking pad'а.
// Scene-placed как child DockStation. Детектит вход ShipController.
// На клиенте (владельце корабля): отправляет NotifyTouchedDownRpc на DockingServer.
//
// Q4 (принято 2026-06-19): padId и compatibleShipClasses — дизайнер задаёт в Inspector.

using System.Collections;
using System.Collections.Generic;
using ProjectC.Docking.Network; // DockStationController, DockingServer
using ProjectC.Network;          // NetworkPlayerSpawner
using ProjectC.Player;           // ShipController, NetworkPlayer
using Unity.Netcode;
using UnityEngine;

namespace ProjectC.Docking.Stations
{
    [RequireComponent(typeof(BoxCollider))]
    public class DockingPadTriggerBox : MonoBehaviour
    {
        [Header("Identity")]
        [Tooltip("Должен совпадать с padId из DockPadLayout.PadDefinition.padId")]
        [SerializeField] private string padId = "PAD-001";

        [Header("Compatibility override (если задан — перекрывает PadLayout)")]
        [SerializeField] private ShipFlightClass[] compatibleShipClasses;

        // T-DOCKPAD03: конфигурация платформы/снапа. Ставит префаб класса (T-DOCKPAD05);
        // на старых сценах значения по умолчанию дают безопасную геометрию.
        [Header("T-DOCKPAD03: платформа и снап")]
        [Tooltip("Класс, под который спроектирован пад (размеры зоны/платформы, высоты снапа).")]
        [SerializeField] private ShipFlightClass padShipClass = ShipFlightClass.Medium;
        [Tooltip("Время выезда платформы к днищу, сек (серверный таймер фазы Approaching).")]
        [SerializeField] private float platformApproachSeconds = 4f;
        [Tooltip("Время увода платформы в парк, сек (борт освобождается ПОСЛЕ — решение пользователя).")]
        [SerializeField] private float platformDepartSeconds = 4f;
        [Tooltip("Высота плоскости днища борта над началом пада в стыковке, м. Ставит префаб класса.")]
        [SerializeField] private float contactHeightAbovePad = 5.7f;
        [Tooltip("Доворот борта при снапе относительно курса пада, град. 180 = нос к забору (префаб класса, тюнинг в Play).")]
        [SerializeField] private float snapYawOffsetDegrees = 180f;
        [Tooltip("Локальное смещение точки снапа в системе пада (XZ — центр зависания).")]
        [SerializeField] private Vector3 snapLocalOffset = Vector3.zero;

        public string PadId => padId;
        public ShipFlightClass PadShipClass => padShipClass;
        public float PlatformApproachSeconds => platformApproachSeconds;
        public float PlatformDepartSeconds => platformDepartSeconds;
        public float ContactHeightAbovePad => contactHeightAbovePad;
        public float SnapYawOffsetDegrees => snapYawOffsetDegrees;
        public Vector3 SnapLocalOffset => snapLocalOffset;

        /// <summary>T-DOCK-SRV-5: публичный геттер для override совместимости (используется в DockingWorld.AssignPad).</summary>
        public ShipFlightClass[] CompatibleShipClasses => compatibleShipClasses;

        // T-DOCKPAD02 (P1-15): множество кораблей вместо bool — выход одного борта из бокса
        // с двумя кораблями раньше рисовал «пусто» и recall/repair считали пад свободным.
        private readonly HashSet<ShipController> _shipsInside = new HashSet<ShipController>();

        /// <summary>T-DOCK-13 v2.2: true если внутри trigger-бокса есть ShipController (любой).</summary>
        public bool IsShipInside => _shipsInside.Count > 0;

        private BoxCollider _box;
        private DockStationController _stationController;

        // T-DOCKPAD02 (P0-6/B-006): ретрай NotifyTouchedDown, пока борт внутри и сервер недоступен.
        private ShipController _retryShip;
        private Coroutine _retryRoutine;

        private void Awake()
        {
            _box = GetComponent<BoxCollider>();
            _box.isTrigger = true;

            _stationController = GetComponentInParent<DockStationController>();
            if (_stationController == null)
                Debug.LogError($"[DockingPadTriggerBox:{padId}] no DockStationController in parent", this);
        }

        private void OnTriggerEnter(Collider other)
        {
            // T-PERF08: статическая геометрия города не может быть кораблём.
            // T-PERF14: ShipController гарантирован на корне attachedRigidbody — не сканируем иерархию.
            Rigidbody body = other.attachedRigidbody;
            if (body == null) return;
            var ship = body.GetComponent<ShipController>();
            if (ship == null) return;

            // T-DOCK-13 v2.2: флаг для DockPadVisualMarker / T-DOCKPAD02: множество бортов
            bool firstInside = _shipsInside.Count == 0;
            _shipsInside.Add(ship);
            if (!firstInside) return;

            // Только владелец корабля отправляет RPC
            var localPlayer = FindLocalPlayer();
            if (localPlayer == null || !localPlayer.IsOwner) return;

            // Убеждаемся, что это корабль локального игрока
            if (!localPlayer.IsInShip) return;
            if (localPlayer.CurrentShip != ship) return;

            if (!TryNotifyTouchedDown(ship))
            {
                // T-DOCKPAD02 (P0-6): сервер ещё не заспавнился — раньше касание терялось
                // безвозвратно. Повторяем, пока борт внутри (до ~10 сек).
                if (_retryRoutine == null)
                {
                    _retryShip = ship;
                    _retryRoutine = StartCoroutine(RetryNotifyTouchedDown());
                }
            }
        }

        private bool TryNotifyTouchedDown(ShipController ship)
        {
            var server = DockingServer.Instance;
            if (server == null || !server.IsSpawned) return false;

            server.NotifyTouchedDownRpc(
                ship.NetworkObjectId,
                padId,
                _stationController != null ? _stationController.StationId : ""
            );

            // Debug-лог (важно для QA)
            Debug.Log(
                $"[DockingPadTriggerBox:{padId}] OnTriggerEnter — ship={ship.name} " +
                $"sent NotifyTouchedDownRpc");
            return true;
        }

        private IEnumerator RetryNotifyTouchedDown()
        {
            var ship = _retryShip;
            for (int i = 0; i < 20; i++)
            {
                yield return new WaitForSeconds(0.5f);
                if (ship == null || !_shipsInside.Contains(ship)) yield break;
                if (TryNotifyTouchedDown(ship)) yield break;
            }
            Debug.LogWarning($"[DockingPadTriggerBox:{padId}] touchdown retry exhausted — DockingServer unavailable for 10s");
        }

        private void OnTriggerExit(Collider other)
        {
            Rigidbody body = other.attachedRigidbody;
            if (body == null) return;
            var ship = body.GetComponent<ShipController>();
            if (ship != null)
            {
                _shipsInside.Remove(ship);
                if (_retryShip == ship && _retryRoutine != null)
                {
                    StopCoroutine(_retryRoutine);
                    _retryRoutine = null;
                    _retryShip = null;
                }
            }
        }

        private void OnDestroy()
        {
            if (_retryRoutine != null) StopCoroutine(_retryRoutine);
            _retryRoutine = null;
            _retryShip = null;
        }

        private static NetworkPlayer FindLocalPlayer()
        {
            // T-PERF14: локальный PlayerObject уже доступен в NGO, полный поиск по сцене не нужен.
            var manager = NetworkManager.Singleton;
            if (manager == null || manager.LocalClient == null) return null;
            var playerObject = manager.LocalClient.PlayerObject;
            return playerObject != null ? playerObject.GetComponent<NetworkPlayer>() : null;
        }
    }
}
