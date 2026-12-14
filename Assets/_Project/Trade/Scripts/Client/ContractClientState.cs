using System;
using ProjectC.Player;
using ProjectC.Trade.Dto;
using Unity.Netcode;
using UnityEngine;

namespace ProjectC.Trade.Client
{
    /// <summary>
    /// Клиентская проекция серверного состояния контрактной подсистемы.
    /// Один инстанс на клиентский процесс (НЕ NetworkBehaviour).
    /// Получает snapshot'ы и результаты от <see cref="ProjectC.Trade.Network.ContractServer"/>,
    /// держит последний известный снепшот, дёргает события для UI.
    ///
    /// UI читает ИСКЛЮЧИТЕЛЬНО из этого класса (аналогично <see cref="MarketClientState"/>).
    /// Сервер — single source of truth, этот класс — projection layer.
    ///
    /// Создание: auto-spawn в <c>NetworkManagerController.Awake</c> (FIX C2 паттерн, см. docs/dev/CONTRACT_V2_MIGRATION.md §3.6).
    ///
    /// C2-этап миграции контрактов на v2-архитектуру.
    /// </summary>
    public class ContractClientState : MonoBehaviour
    {
        public static ContractClientState Instance { get; private set; }

        [Header("Lifecycle")]
        [Tooltip("Не уничтожать при загрузке сцены (клиент переживает стриминг)")]
        [SerializeField] private bool dontDestroyOnLoad = true;

        public ContractSnapshotDto? CurrentSnapshot { get; private set; }
        public string CurrentLocationId => CurrentSnapshot.HasValue ? CurrentSnapshot.Value.locationId : null;

        // T-CON02: момент получения последнего снапшота (realtime шкала). UI отсчитывает
        // таймеры контрактов от него между снапшот-событиями (сервер тикает раз в секунду).
        public float SnapshotReceivedAtRealtime { get; private set; }

        // Последний результат (для UI feedback)
        public ContractResultDto? LastResult { get; private set; }

        // Подписки
        public event Action<ContractSnapshotDto> OnSnapshotUpdated;
        public event Action<ContractResultDto> OnContractResult;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                if (dontDestroyOnLoad) DontDestroyOnLoad(gameObject);
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void OnSnapshotReceived(ContractSnapshotDto snapshot)
        {
            CurrentSnapshot = snapshot;
            SnapshotReceivedAtRealtime = Time.realtimeSinceStartup; // T-CON02
            OnSnapshotUpdated?.Invoke(snapshot);
        }

        /// <summary>T-CON02: остаток таймера активной позиции снапшота «на сейчас»:
        /// серверное timeRemaining минус время с момента получения снапшота.
        /// Pending не тикает на сервере — остаток как в DTO; 0 означает "истёк, ждём серверный снапшот".</summary>
        public float GetEffectiveTimeRemaining(ContractDto dto)
            => GetEffectiveTimeRemaining(dto, SnapshotReceivedAtRealtime);

        public static float GetEffectiveTimeRemaining(ContractDto dto, float receivedAtRealtime)
        {
            if (dto.state != (byte)ContractState.Active || dto.timeLimit <= 0f || receivedAtRealtime <= 0f)
                return dto.timeRemaining;

            float elapsed = Mathf.Max(0f, Time.realtimeSinceStartup - receivedAtRealtime);
            return Mathf.Max(0f, dto.timeRemaining - elapsed);
        }

        public void OnTradeResultReceived(ContractResultDto result)
        {
            LastResult = result;
            OnContractResult?.Invoke(result);
        }

        // ========================================================
        // CONVENIENCE API для UI и NetworkPlayer
        // ========================================================

        /// <summary>Попросить сервер прислать актуальный snapshot для locationId (вызывается из ContractInteractor при E).</summary>
        public void RequestList(string locationId)
        {
            if (string.IsNullOrEmpty(locationId))
            {
                Debug.LogWarning("[ContractClientState] RequestList: locationId is empty");
                return;
            }
            if (ProjectC.Trade.Network.ContractServer.Instance == null)
            {
                Debug.LogWarning("[ContractClientState] RequestList: ContractServer.Instance is NULL (network not started?)");
                return;
            }
            ProjectC.Trade.Network.ContractServer.Instance.RequestListRpc(locationId);
        }

        public void RequestAccept(string contractId)
        {
            if (ProjectC.Trade.Network.ContractServer.Instance == null) return;
            ProjectC.Trade.Network.ContractServer.Instance.RequestAcceptRpc(contractId);
        }

        public void RequestReceiveCargo(string contractId)
        {
            if (ProjectC.Trade.Network.ContractServer.Instance == null) return;

            ulong shipNetworkObjectId = GetCurrentShipNetworkObjectId();
            if (shipNetworkObjectId == 0)
            {
                Debug.LogWarning("[ContractClientState] RequestReceiveCargo: local player is not piloting a spawned ship");
                return;
            }

            ProjectC.Trade.Network.ContractServer.Instance.RequestReceiveCargoRpc(
                contractId,
                shipNetworkObjectId);
        }

        public void RequestComplete(string contractId)
        {
            if (ProjectC.Trade.Network.ContractServer.Instance == null) return;

            // Передаём только текущий корабль владельца. Сервер не доверяет этому
            // значению: проверяет zone + ownership и при необходимости использует
            // склад destination как второй источник груза.
            ProjectC.Trade.Network.ContractServer.Instance.RequestCompleteRpc(
                contractId,
                GetCurrentShipNetworkObjectId());
        }

        private static ulong GetCurrentShipNetworkObjectId()
        {
            var networkManager = NetworkManager.Singleton;
            var playerObject = networkManager != null && networkManager.LocalClient != null
                ? networkManager.LocalClient.PlayerObject
                : null;
            var player = playerObject != null ? playerObject.GetComponent<NetworkPlayer>() : null;
            if (player != null && player.IsInShip && player.CurrentShip != null && player.CurrentShip.IsSpawned)
                return player.CurrentShip.NetworkObjectId;
            return 0;
        }

        public void RequestFail(string contractId)
        {
            if (ProjectC.Trade.Network.ContractServer.Instance == null) return;
            ProjectC.Trade.Network.ContractServer.Instance.RequestFailRpc(contractId);
        }

        // ========================================================
        // LOCALIZATION
        // ========================================================

        /// <summary>Маппинг ContractResultCode → локализованная строка для UI. (LOC-03)</summary>
        public static string LocalizeResultCode(ContractResultCode code)
        {
            return ProjectC.Localization.Loc.Get($"sys.contract.{ProjectC.Localization.Loc.ToSnakeCase(code.ToString())}");
        }
    }
}
