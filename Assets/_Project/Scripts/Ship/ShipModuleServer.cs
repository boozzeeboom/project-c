using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using ProjectC.Ship.Key;

namespace ProjectC.Ship
{
    /// <summary>
    /// ShipModuleServer — NetworkBehaviour на корне корабля.
    /// Обрабатывает серверные RPC для установки/снятия модулей в рантайме.
    ///
    /// Валидация на сервере:
    ///   1. Владение ключом (KeyRodInstanceWorld.IsOwnerOfInstance)
    ///   2. Корабль пристыкован (ShipController.IsDocked)
    ///   3. Совместимость + энергия (ShipModuleManager)
    ///
    /// Цены — сервер-авторитетны (T-SHIP-FIX03): клиентские sellCredits/cost
    /// игнорируются, сервер считает по своим данным (каталог / поля ниже).
    ///
    /// После установки/снятия — ClientRpc синхронизирует изменение всем клиентам.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class ShipModuleServer : NetworkBehaviour
    {
        // Ссылки на компоненты корабля
        private ProjectC.Player.ShipController _shipController;
        private ShipModuleManager _moduleManager;
        private NetworkObject _netObj;

        [Header("Серверные цены (авторитет, T-SHIP-FIX03)")]
        [Tooltip("Стоимость покраски. Клиентский cost из RPC игнорируется.")]
        [SerializeField] private int _serverRepaintCost = 500;

        [Tooltip("Стоимость ремонта корпуса. Клиентский cost из RPC игнорируется.")]
        [SerializeField] private int _serverHullRepairCost = 300;

        // Событие для UI (вызывается на клиенте после синхронизации)
        public static event Action<ulong /*shipNetId*/> OnModuleChanged;

        // T-MODQ01: клиентский кэш квестовых прав СВОЕГО игрока (moduleId -> активных прав).
        // Только подсказка для рендера RepairManagerWindow; авторитет — серверный
        // ShipModuleOwnershipWorld, клиентский кэш никогда не влияет на цену/доступ на сервере.
        private static readonly Dictionary<string, int> _clientOwnedModuleCounts = new Dictionary<string, int>();
        public static event Action OnOwnedModulesUpdated;

        public static bool ClientHasOwnedModule(string moduleId)
            => !string.IsNullOrEmpty(moduleId)
               && _clientOwnedModuleCounts.TryGetValue(moduleId, out int c) && c > 0;

        private void Awake()
        {
            _shipController = GetComponent<ProjectC.Player.ShipController>();
            _moduleManager = GetComponent<ShipModuleManager>();
            _netObj = GetComponent<NetworkObject>();
        }

        // ============================================================
        // Public API (для RepairManagerWindow)
        // ============================================================

        /// <summary>Клиент отправляет запрос на установку модуля.</summary>
        public void RequestInstallModule(int keyInstanceId, string slotName, string moduleId)
        {
            if (!IsClient) return;
            RequestInstallModuleRpc(keyInstanceId, slotName, moduleId);
        }

        /// <summary>Клиент отправляет запрос на снятие модуля.</summary>
        public void RequestRemoveModule(int keyInstanceId, string slotName)
        {
            if (!IsClient) return;
            RequestRemoveModuleRpc(keyInstanceId, slotName);
        }

        /// <summary>T-MODQ01: клиент запрашивает свои активные квестовые права (для бейджей/цены в окне дока).</summary>
        public void RequestOwnedModules()
        {
            if (!IsClient) return;
            RequestOwnedModulesRpc(default);
        }

        // ============================================================
        // Server RPC
        // ============================================================

        [Rpc(SendTo.Server)]
        private void RequestInstallModuleRpc(int keyInstanceId, string slotName, string moduleId,
            RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            ulong clientId = rpcParams.Receive.SenderClientId;

            Debug.Log($"[ShipModuleServer] Install request: client={clientId}, keyInstance={keyInstanceId}, " +
                      $"slot='{slotName}', module='{moduleId}'");

            // --- Валидация 1: владение ключом ---
            if (!KeyRodInstanceWorld.IsInitialized ||
                !KeyRodInstanceWorld.IsOwnerOfInstance(clientId, keyInstanceId))
            {
                NotifyClientError(clientId, "У вас нет ключа от этого корабля.");
                return;
            }

            // Проверка: ключ привязан к ЭТОМУ кораблю
            var instance = KeyRodInstanceWorld.GetInstance(keyInstanceId);
            if (instance == null || instance.registeredShipId != _netObj.NetworkObjectId)
            {
                NotifyClientError(clientId, "Ключ не подходит к этому кораблю.");
                return;
            }

            // --- Валидация 2: корабль пристыкован ---
            if (_shipController != null && !_shipController.IsDocked)
            {
                NotifyClientError(clientId, "Корабль не в доке. Установка модулей возможна только в доке.");
                return;
            }

            // --- Валидация 3: найти слот ---
            if (_moduleManager == null)
            {
                NotifyClientError(clientId, "Менеджер модулей не найден на корабле.");
                return;
            }

            ModuleSlot targetSlot = null;
            foreach (var slot in _moduleManager.slots)
            {
                if (slot != null && slot.gameObject.name == slotName)
                {
                    targetSlot = slot;
                    break;
                }
            }
            if (targetSlot == null)
            {
                NotifyClientError(clientId, $"Слот '{slotName}' не найден на корабле.");
                return;
            }

            // --- Валидация 4: найти модуль ---
            ShipModule module = FindModuleById(moduleId);
            if (module == null)
            {
                NotifyClientError(clientId, $"Модуль '{moduleId}' не найден в каталоге.");
                return;
            }

            // --- Валидация 5: совместимость + энергия + требования ---
            if (!_moduleManager.CanInstallModule(targetSlot, module, out string compatReason))
            {
                NotifyClientError(clientId, $"Не удалось установить '{module.displayName}': {compatReason}.");
                return;
            }

            // --- Валидация 5b (T-MODQ01): тот же модуль уже стоит в этом слоте — отказ ДО peek гранта и оплаты,
            // иначе повторный forged-запрос сжёг бы право/кредиты на переустановку того же модуля.
            if (targetSlot.installedModuleId == module.moduleId)
            {
                NotifyClientError(clientId, $"Модуль '{module.displayName}' уже установлен в этом слоте.");
                return;
            }

            // --- Валидация 6: владение ИЛИ платёж (T-MODQ01) ---
            // Право ищется только по серверному SenderClientId; клиентских флагов «бесплатно» в RPC нет.
            // Право покрывает и кредиты, и ресурсы (requiredResources сегодня нигде не списываются —
            // бесплатный путь пропускает оплату целиком, waiver заложен на будущее).
            ShipModule oldModule = targetSlot.installedModule;
            ModuleProvenance oldProvenance = targetSlot.installedProvenance;
            var grant = ShipModuleOwnershipWorld.PeekActiveGrant(clientId, module.moduleId);
            bool useGrant = grant != null;

            // Trade-in старого модуля: quest-модуль зачёта не даёт (иначе бесплатный модуль = скидка/кредиты).
            int tradeInRefund = (oldModule != null && oldProvenance != ModuleProvenance.QuestReward)
                ? ComputeServerSellPrice(oldModule, oldModule.moduleId, oldProvenance) : 0;
            int netCost = useGrant ? 0 : Mathf.Max(0, module.costCredits - tradeInRefund);

            int paidAmount = 0;
            if (!useGrant && netCost > 0)
            {
                var trade = ProjectC.Trade.Core.TradeWorld.Instance;
                if (trade?.Repository == null)
                {
                    // T-MODQ01 fail-closed: раньше Repository==null молча делал установку бесплатной всем.
                    NotifyClientError(clientId, "Торговый сервер временно недоступен — оплата не может быть проведена.");
                    return;
                }
                if (!trade.Repository.TryModifyCredits(clientId, -netCost, out float newCredits, out string failReason))
                {
                    NotifyClientError(clientId, $"Недостаточно кредитов (нужно {netCost} CR): {failReason}");
                    return;
                }
                paidAmount = netCost;
                Debug.Log($"[ShipModuleServer] Player {clientId} paid {netCost} CR for module '{moduleId}' " +
                          $"(cost={module.costCredits}, tradeIn={tradeInRefund}, newCredits={newCredits:F0})");
            }

            bool installOk = _moduleManager.ReplaceModule(targetSlot, module,
                useGrant ? ModuleProvenance.QuestReward : ModuleProvenance.Paid,
                useGrant ? grant.sourceQuestId : string.Empty);
            if (!installOk)
            {
                // Грант НЕ списан (установка не состоялась) — зеркально возврату кредитов.
                if (paidAmount > 0)
                {
                    var trade = ProjectC.Trade.Core.TradeWorld.Instance;
                    trade?.Repository?.TryModifyCredits(clientId, paidAmount, out _, out _);
                }
                NotifyClientError(clientId, $"Не удалось установить модуль '{module.displayName}'. " +
                    "Проверьте совместимость, энергию и требования.");
                return;
            }

            // T-MODQ01: установка успешна — только теперь списываем право (атомарно на main thread сервера).
            byte installedProvenance = (byte)(useGrant ? ModuleProvenance.QuestReward : ModuleProvenance.Paid);
            if (useGrant)
            {
                ShipModuleOwnershipWorld.ConsumeGrant(clientId, grant.grantId);
                Debug.Log($"[ShipModuleServer] Player {clientId} used quest grant '{grant.grantId}' for module '{moduleId}'");
            }

            // --- Успех: синхронизировать клиентов ---
            Debug.Log($"[ShipModuleServer] Module '{moduleId}' installed in slot '{slotName}' " +
                      $"on ship {_netObj.NetworkObjectId}");

            // T-SHIP-FIX09: мезий-состояния пережить рантайм-установку
            if (_shipController != null) _shipController.RefreshMeziyModules();

            NotifyClientSuccess(clientId, slotName, moduleId, isInstall: true);
            OnModuleChangedClientRpc(slotName, moduleId, isInstall: true, installedProvenance);
        }

        [Rpc(SendTo.Server)]
        private void RequestRemoveModuleRpc(int keyInstanceId, string slotName,
            RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            ulong clientId = rpcParams.Receive.SenderClientId;

            Debug.Log($"[ShipModuleServer] Remove request: client={clientId}, keyInstance={keyInstanceId}, " +
                      $"slot='{slotName}'");

            // --- Валидация 1: владение ключом ---
            if (!KeyRodInstanceWorld.IsInitialized ||
                !KeyRodInstanceWorld.IsOwnerOfInstance(clientId, keyInstanceId))
            {
                NotifyClientError(clientId, "У вас нет ключа от этого корабля.");
                return;
            }

            var instance = KeyRodInstanceWorld.GetInstance(keyInstanceId);
            if (instance == null || instance.registeredShipId != _netObj.NetworkObjectId)
            {
                NotifyClientError(clientId, "Ключ не подходит к этому кораблю.");
                return;
            }

            // --- Валидация 2: корабль пристыкован ---
            if (_shipController != null && !_shipController.IsDocked)
            {
                NotifyClientError(clientId, "Корабль не в доке.");
                return;
            }

            // --- Валидация 3: найти слот ---
            if (_moduleManager == null)
            {
                NotifyClientError(clientId, "Менеджер модулей не найден.");
                return;
            }

            ModuleSlot targetSlot = null;
            foreach (var slot in _moduleManager.slots)
            {
                if (slot != null && slot.gameObject.name == slotName)
                {
                    targetSlot = slot;
                    break;
                }
            }
            if (targetSlot == null)
            {
                NotifyClientError(clientId, $"Слот '{slotName}' не найден.");
                return;
            }

            if (!targetSlot.isOccupied)
            {
                NotifyClientError(clientId, $"Слот '{slotName}' уже пуст.");
                return;
            }

            string removedModuleId = targetSlot.installedModuleId;
            _moduleManager.RemoveModule(targetSlot);

            Debug.Log($"[ShipModuleServer] Module removed from slot '{slotName}' on ship {_netObj.NetworkObjectId}");

            // T-SHIP-FIX09: мезий-состояния пережить рантайм-снятие
            if (_shipController != null) _shipController.RefreshMeziyModules();

            NotifyClientSuccess(clientId, slotName, removedModuleId, isInstall: false);
            OnModuleChangedClientRpc(slotName, string.Empty, isInstall: false, (byte)ModuleProvenance.Paid);
        }

        /// <summary>Клиент отправляет запрос на продажу модуля (снятие + кредиты).
        /// T-SHIP-FIX03: sellCredits — display-hint для UI, сервер начисляет свою цену.</summary>
        public void RequestSellModule(int keyInstanceId, string slotName, int sellCredits)
        {
            if (!IsClient) return;
            RequestSellModuleRpc(keyInstanceId, slotName, sellCredits);
        }

        [Rpc(SendTo.Server)]
        private void RequestSellModuleRpc(int keyInstanceId, string slotName, int sellCredits,
            RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            ulong clientId = rpcParams.Receive.SenderClientId;

            // --- Validation (same as remove) ---
            if (!KeyRodInstanceWorld.IsInitialized ||
                !KeyRodInstanceWorld.IsOwnerOfInstance(clientId, keyInstanceId))
            {
                NotifyClientError(clientId, "У вас нет ключа от этого корабля.");
                return;
            }

            var instance = KeyRodInstanceWorld.GetInstance(keyInstanceId);
            if (instance == null || instance.registeredShipId != _netObj.NetworkObjectId)
            {
                NotifyClientError(clientId, "Ключ не подходит к этому кораблю.");
                return;
            }

            if (_shipController != null && !_shipController.IsDocked)
            {
                NotifyClientError(clientId, "Корабль не в доке.");
                return;
            }

            if (_moduleManager == null)
            {
                NotifyClientError(clientId, "Менеджер модулей не найден.");
                return;
            }

            ModuleSlot targetSlot = null;
            foreach (var slot in _moduleManager.slots)
            {
                if (slot != null && slot.gameObject.name == slotName)
                {
                    targetSlot = slot;
                    break;
                }
            }
            if (targetSlot == null)
            {
                NotifyClientError(clientId, $"Слот '{slotName}' не найден.");
                return;
            }

            if (!targetSlot.isOccupied)
            {
                NotifyClientError(clientId, $"Слот '{slotName}' уже пуст.");
                return;
            }

            // T-MODQ01: quest-модуль не продаётся никогда (sell=0 решением владельца) —
            // отказ ДО снятия, чтобы бесплатный модуль не превращался в кредиты.
            if (targetSlot.installedProvenance == ModuleProvenance.QuestReward)
            {
                NotifyClientError(clientId, "Квестовый модуль продать нельзя — он получен по праву на бесплатную установку.");
                return;
            }

            string removedModuleId = targetSlot.installedModuleId;
            ShipModule removedModule = FindModuleById(removedModuleId);
            _moduleManager.RemoveModule(targetSlot);

            // T-SHIP-FIX09: мезий-состояния пережить рантайм-продажу
            if (_shipController != null) _shipController.RefreshMeziyModules();

            // --- T-SHIP-FIX03: цена продажи — серверная, клиентский sellCredits игнорируется ---
            int serverSellPrice = ComputeServerSellPrice(removedModule, removedModuleId);
            if (sellCredits != serverSellPrice)
            {
                Debug.LogWarning($"[ShipModuleServer] Sell price mismatch: client={sellCredits}, " +
                    $"server={serverSellPrice} (client value ignored, ship={_netObj.NetworkObjectId})");
            }

            // --- Give credits ---
            if (serverSellPrice > 0)
            {
                var trade = ProjectC.Trade.Core.TradeWorld.Instance;
                if (trade?.Repository != null)
                {
                    if (trade.Repository.TryModifyCredits(clientId, serverSellPrice, out float newCredits, out _))
                    {
                        Debug.Log($"[ShipModuleServer] Player {clientId} sold '{removedModuleId}' for {serverSellPrice} CR (new={newCredits:F0})");
                    }
                }
            }

            NotifyClientSuccess(clientId, slotName, removedModuleId, isInstall: false);
            OnModuleChangedClientRpc(slotName, string.Empty, isInstall: false, (byte)ModuleProvenance.Paid);
        }

        // ============================================================
        // Client RPC (синхронизация всем клиентам)
        // T-SHIP-FIX08: сервер уже применил изменение авторитетно — здесь только клиенты,
        // через ShipModuleManager (валидация + пересчёт энергии, как на сервере).
        // ============================================================

        [Rpc(SendTo.Everyone)]
        private void OnModuleChangedClientRpc(string slotName, string moduleId, bool isInstall, byte provenance = (byte)ModuleProvenance.Paid)
        {
            // Сервер уже применил (Install/Remove через Manager) — пропуск убивает двойную
            // работу на хосте + двойной OnModuleChanged + спавн визуалов на сервере
            // (единственный подписчик события — клиентский ShipModuleVisualApplier).
            if (IsServer)
            {
                // На Host (IsServer && IsClient) уведомляем клиентские подписчики (VisualApplier, MyShipsTab)
                if (IsClient)
                    OnModuleChanged?.Invoke(_netObj != null ? _netObj.NetworkObjectId : 0);
                return;
            }

            Debug.Log($"[ShipModuleServer] ClientRpc: slot='{slotName}', module='{moduleId}', install={isInstall}");

            if (_moduleManager == null) return;

            ModuleSlot targetSlot = null;
            foreach (var slot in _moduleManager.slots)
            {
                if (slot != null && slot.gameObject.name == slotName)
                {
                    targetSlot = slot;
                    break;
                }
            }
            if (targetSlot == null) return;

            if (isInstall)
            {
                ShipModule module = FindModuleById(moduleId);
                if (module == null)
                {
                    Debug.LogWarning($"[ShipModuleServer] ClientRpc: module '{moduleId}' not in client catalog — skipped " +
                        $"(ship={_netObj.NetworkObjectId}, slot='{slotName}')");
                    return;
                }
                // Атомарная замена через Manager (валидация + rollback + пересчёт энергии).
                // T-MODQ01: provenance ставит сервер; неизвестные значения трактуем как Paid.
                var prov = provenance == (byte)ModuleProvenance.QuestReward
                    ? ModuleProvenance.QuestReward : ModuleProvenance.Paid;
                if (!_moduleManager.ReplaceModule(targetSlot, module, prov))
                {
                    Debug.LogWarning($"[ShipModuleServer] ClientRpc: ReplaceModule rejected on client " +
                        $"(ship={_netObj.NetworkObjectId}, slot='{slotName}', module='{moduleId}') — desync signal");
                }
                // T-SHIP-FIX09: мезий-состояния пережить рантайм-установку (клиент)
                if (_shipController != null) _shipController.RefreshMeziyModules();
            }
            else
            {
                _moduleManager.RemoveModule(targetSlot);
                // T-SHIP-FIX09: мезий-состояния пережить рантайм-снятие (клиент)
                if (_shipController != null) _shipController.RefreshMeziyModules();
            }

            OnModuleChanged?.Invoke(_netObj != null ? _netObj.NetworkObjectId : 0);
        }

        // ============================================================
        // Notifications (TargetRpc, T-SHIP-FIX08)
        // ============================================================

        private void NotifyClientError(ulong targetClientId, string message)
        {
            Debug.LogWarning($"[ShipModuleServer] Denied client {targetClientId}: {message}");
            var rpcParams = new RpcParams { Send = new RpcSendParams { Target = RpcTarget.Single(targetClientId, RpcTargetUse.Temp) } };
            NotifyErrorClientRpc(targetClientId, message, rpcParams);
        }

        private void NotifyClientSuccess(ulong targetClientId, string slotName, string moduleId, bool isInstall)
        {
            var rpcParams = new RpcParams { Send = new RpcSendParams { Target = RpcTarget.Single(targetClientId, RpcTargetUse.Temp) } };
            NotifySuccessClientRpc(targetClientId, slotName, moduleId, isInstall, rpcParams);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void NotifyErrorClientRpc(ulong targetClientId, string message, RpcParams rpcParams = default)
        {
            Debug.LogWarning($"[ShipModuleServer] ERROR: {message}");
            // UI toast будет добавлен в RepairManagerWindow
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void NotifySuccessClientRpc(ulong targetClientId, string slotName, string moduleId, bool isInstall, RpcParams rpcParams = default)
        {
            // T-SHIP-FIX08: подтверждение для запросившего (точка расширения под toast).
            Debug.Log($"[ShipModuleServer] SUCCESS: slot='{slotName}', module='{moduleId}', install={isInstall}");
        }

        // ============================================================
        // T-MODQ01: снапшот квестовых прав игрока (только для рендера окна дока)
        // ============================================================

        [Rpc(SendTo.Server)]
        private void RequestOwnedModulesRpc(RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            ulong clientId = rpcParams.Receive.SenderClientId;
            var ids = ShipModuleOwnershipWorld.GetActiveGrantModuleIds(clientId);
            string joined = string.Join("|", ids);
            var notifyParams = new RpcParams { Send = new RpcSendParams { Target = RpcTarget.Single(clientId, RpcTargetUse.Temp) } };
            NotifyOwnedModulesClientRpc(clientId, joined, notifyParams);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void NotifyOwnedModulesClientRpc(ulong targetClientId, string moduleIdsJoined, RpcParams rpcParams = default)
        {
            if (!IsClient) return;
            _clientOwnedModuleCounts.Clear();
            if (!string.IsNullOrEmpty(moduleIdsJoined))
            {
                var parts = moduleIdsJoined.Split('|');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (string.IsNullOrEmpty(parts[i])) continue;
                    _clientOwnedModuleCounts.TryGetValue(parts[i], out int c);
                    _clientOwnedModuleCounts[parts[i]] = c + 1;
                }
            }
            OnOwnedModulesUpdated?.Invoke();
        }

        // ============================================================
        // Ship Repainting
        // ============================================================

        public void RequestRepaintShip(int keyInstanceId, Color color, int cost)
        {
            // T-SHIP-FIX03: cost — display-hint для UI, сервер списывает _serverRepaintCost.
            if (!IsClient) return;
            RequestRepaintShipRpc(keyInstanceId, (byte)(color.r * 255), (byte)(color.g * 255), (byte)(color.b * 255), cost);
        }

        [Rpc(SendTo.Server)]
        private void RequestRepaintShipRpc(int keyInstanceId, byte r, byte g, byte b, int cost,
            RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            ulong clientId = rpcParams.Receive.SenderClientId;

            Debug.Log($"[ShipModuleServer] Repaint request: client={clientId}, keyInstance={keyInstanceId}, " +
                      $"color=({r},{g},{b}), cost={cost}");

            // --- Валидация 1: владение ключом ---
            if (!KeyRodInstanceWorld.IsInitialized ||
                !KeyRodInstanceWorld.IsOwnerOfInstance(clientId, keyInstanceId))
            {
                NotifyClientError(clientId, "У вас нет ключа от этого корабля.");
                return;
            }

            var instance = KeyRodInstanceWorld.GetInstance(keyInstanceId);
            if (instance == null || instance.registeredShipId != _netObj.NetworkObjectId)
            {
                NotifyClientError(clientId, "Ключ не подходит к этому кораблю.");
                return;
            }

            // --- Валидация 2: корабль пристыкован ---
            if (_shipController != null && !_shipController.IsDocked)
            {
                NotifyClientError(clientId, "Корабль не в доке. Покраска возможна только в доке.");
                return;
            }

            // --- Списание кредитов (T-SHIP-FIX03: серверная цена, клиентский cost игнорируется) ---
            int serverRepaintCost = Mathf.Max(0, _serverRepaintCost);
            if (cost != serverRepaintCost)
            {
                Debug.LogWarning($"[ShipModuleServer] Repaint cost mismatch: client={cost}, " +
                    $"server={serverRepaintCost} (client value ignored, ship={_netObj.NetworkObjectId})");
            }
            if (serverRepaintCost > 0)
            {
                var trade = ProjectC.Trade.Core.TradeWorld.Instance;
                if (trade?.Repository != null)
                {
                    if (!trade.Repository.TryModifyCredits(clientId, -serverRepaintCost, out float newCredits, out string failReason))
                    {
                        NotifyClientError(clientId, $"Недостаточно кредитов: {failReason}");
                        return;
                    }
                    Debug.Log($"[ShipModuleServer] Player {clientId} paid {serverRepaintCost} CR for repaint (new={newCredits:F0})");
                }
            }

            // --- Применить цвет ---
            Color shipColor = new Color32(r, g, b, 255);
            _shipController.SetShipColor(shipColor);
            _shipController.ApplyShipColor(shipColor);

            // Синхронизировать всем клиентам
            ApplyPaintClientRpc(r, g, b);

            NotifyClientSuccess(clientId, string.Empty, $"color({r},{g},{b})", isInstall: true);
        }

        [Rpc(SendTo.Everyone)]
        private void ApplyPaintClientRpc(byte r, byte g, byte b)
        {
            if (_shipController != null)
                _shipController.ApplyShipColor(new Color32(r, g, b, 255));
        }

        // ============================================================
        // Hull Repair (T-HULL)
        // ============================================================

        /// <summary>Клиент отправляет запрос на ремонт корпуса.
        /// T-SHIP-FIX03: cost — display-hint для UI, сервер списывает _serverHullRepairCost.</summary>
        public void RequestRepairHull(int keyInstanceId, int cost)
        {
            if (!IsClient) return;
            RequestRepairHullRpc(keyInstanceId, cost);
        }

        [Rpc(SendTo.Server)]
        private void RequestRepairHullRpc(int keyInstanceId, int cost,
            RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            ulong clientId = rpcParams.Receive.SenderClientId;

            Debug.Log($"[ShipModuleServer] RepairHull request: client={clientId}, keyInstance={keyInstanceId}");

            // --- Валидация 1: владение ключом ---
            if (!KeyRodInstanceWorld.IsInitialized ||
                !KeyRodInstanceWorld.IsOwnerOfInstance(clientId, keyInstanceId))
            {
                NotifyClientError(clientId, "У вас нет ключа от этого корабля.");
                return;
            }

            var instance = KeyRodInstanceWorld.GetInstance(keyInstanceId);
            if (instance == null || instance.registeredShipId != _netObj.NetworkObjectId)
            {
                NotifyClientError(clientId, "Ключ не подходит к этому кораблю.");
                return;
            }

            // --- Валидация 2: корабль пристыкован ---
            if (_shipController != null && !_shipController.IsDocked)
            {
                NotifyClientError(clientId, "Корабль не в доке. Ремонт возможен только в доке.");
                return;
            }

            // --- Валидация 3: ShipHull компонент ---
            var hull = _shipController != null ? _shipController.Hull : null;
            if (hull == null)
            {
                NotifyClientError(clientId, "Корпус корабля не найден (ShipHull не установлен).");
                return;
            }

            // --- Проверка: нужен ли ремонт ---
            if (hull.CurrentHull >= hull.MaxHull)
            {
                NotifyClientError(clientId, "Корпус не нуждается в ремонте.");
                return;
            }

            // --- Списание кредитов (T-SHIP-FIX03: серверная цена, клиентский cost игнорируется) ---
            // T-SOC-50: «Полевой ремонт» снижает стоимость ремонта корпуса.
            float repairMult = ProjectC.Skills.SocialSkillService.GetProfile(clientId).RepairCostMult;
            int serverRepairCost = Mathf.Max(0, Mathf.RoundToInt(_serverHullRepairCost * repairMult));
            if (cost != serverRepairCost)
            {
                Debug.LogWarning($"[ShipModuleServer] Hull repair cost mismatch: client={cost}, " +
                    $"server={serverRepairCost} (client value ignored, ship={_netObj.NetworkObjectId})");
            }
            if (serverRepairCost > 0)
            {
                var trade = ProjectC.Trade.Core.TradeWorld.Instance;
                if (trade?.Repository != null)
                {
                    if (!trade.Repository.TryModifyCredits(clientId, -serverRepairCost, out float newCredits, out string failReason))
                    {
                        NotifyClientError(clientId, $"Недостаточно кредитов: {failReason}");
                        return;
                    }
                    Debug.Log($"[ShipModuleServer] Player {clientId} paid {serverRepairCost} CR for hull repair (new={newCredits:F0})");
                }
            }

            // --- Ремонт ---
            hull.RepairFull();
            if (_shipController != null)
            {
                _shipController.ClearHullBroken();
            }

            Debug.Log($"[ShipModuleServer] Hull repaired on ship {_netObj.NetworkObjectId} (HP → {hull.MaxHull})");

            NotifyClientSuccess(clientId, string.Empty, "hull_repair", isInstall: true);
        }

        // ============================================================
        // Helpers
        // ============================================================

        /// <summary>Поиск ShipModule по moduleId через статический реестр ShipModuleCatalog.</summary>
        private ShipModule FindModuleById(string moduleId)
        {
            return ShipModuleCatalog.Find(moduleId);
        }

        /// <summary>
        /// T-SHIP-FIX03: серверная цена продажи модуля.
        /// Формула побайтово равна клиентской (RepairManagerWindow.ComputeSellPrice),
        /// но источник — серверный каталог. Неизвестный модуль → 0 (без начислений).
        /// </summary>
        private int ComputeServerSellPrice(ShipModule module, string moduleId)
            => ComputeServerSellPrice(module, moduleId, ModuleProvenance.Paid);

        /// <summary>T-MODQ01: цена с provenance. QuestReward → 0 всегда (покрывает sell и trade-in одним местом).</summary>
        private int ComputeServerSellPrice(ShipModule module, string moduleId, ModuleProvenance provenance)
        {
            if (provenance == ModuleProvenance.QuestReward) return 0;
            if (module == null)
            {
                Debug.LogWarning($"[ShipModuleServer] Sell: module '{moduleId}' not in server catalog — credit 0 " +
                    $"(ship={_netObj.NetworkObjectId})");
                return 0;
            }
            return Mathf.Max(1, module.costCredits / 2);
        }
    }
}
