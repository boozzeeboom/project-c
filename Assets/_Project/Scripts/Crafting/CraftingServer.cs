// CraftingServer.cs (T-C03) - server-side RPC hub. Pattern: GatheringServer T-G03 + MarketServer.
// Owns: CraftingWorld init/shutdown, CraftingTimeService subscription, recipe registry, rate limit.
// Scene-placed in BootstrapScene (T-C07). Singleton, server-only.
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using ProjectC.Core;
using ProjectC.Player;
using ProjectC.Items;
using ProjectC.Items.Dto;

namespace ProjectC.Crafting
{
    [RequireComponent(typeof(NetworkObject))]
    public class CraftingServer : NetworkBehaviour
    {
        public static CraftingServer Instance { get; private set; }

        [Header("Recipes")]
        [Tooltip("Базовые рецепты, зарегистрированные при OnNetworkSpawn. RecipeData -> компактный int id.")]
        [SerializeField] private List<RecipeData> baseRecipes = new List<RecipeData>();

        [Header("Rate Limit")]
        [Tooltip("Максимум крафт-операций от одного клиента в минуту. 0 = без лимита.")]
        [SerializeField] private int _maxOpsPerMinute = 30;

        [Header("Debug")]
        [SerializeField] private bool _debugMode = true;

        // server-only
        private CraftingTimeService _timeService;
        private Dictionary<ulong, List<float>> _opTimestamps = new Dictionary<ulong, List<float>>();

        // client subscriptions: clientId -> set of stationNetIds (множественные подписки — разные станции)
        private readonly Dictionary<ulong, System.Collections.Generic.HashSet<ulong>> _subscribers = new Dictionary<ulong, System.Collections.Generic.HashSet<ulong>>();

        // T-GT01: троттлинг тик-пуша снапшотов — не шлём неизменные состояния каждый тик (спам в консоль + ребилды UI)
        private readonly Dictionary<string, string> _lastPushedSnapshots = new Dictionary<string, string>();

        private static string SnapshotSignature(CraftingSnapshotDto snap)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(snap.stationNetId).Append('|').Append(snap.jobState).Append('|').Append(snap.ownerClientId)
              .Append('|').Append(snap.activeRecipeId ?? "").Append('|').Append(Mathf.RoundToInt(snap.progress * 100f))
              .Append('|').Append(snap.resultItemName ?? "").Append('|').Append(snap.craftedItemSummary ?? "");
            if (snap.buffer != null)
                foreach (var b in snap.buffer) sb.Append('|').Append(b.itemId).Append('x').Append(b.quantity).Append(':').Append(b.source);
            sb.Append('#');
            if (snap.committed != null)
                foreach (var c in snap.committed) sb.Append('|').Append(c.itemId).Append('x').Append(c.quantity);
            return sb.ToString();
        }

        // ==========================================================
        // NetworkBehaviour lifecycle
        // ==========================================================
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Debug.Log($"[CraftingServer] OnNetworkSpawn: Instance set={(Instance==null)}, IsServer={IsServer}");
            if (Instance == null) Instance = this;
            if (!IsServer) { enabled = false; return; }

            // 1. World init
            CraftingWorld.CreateAndInitialize();
            foreach (var r in baseRecipes)
            {
                if (r != null) CraftingWorld.RegisterRecipe(r);
            }

            // T-CRAFT-REV01: подхватываем все CraftingStation, которые могли заспавниться до старта CraftingServer
            var existingStations = FindObjectsByType<CraftingStation>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < existingStations.Length; i++)
            {
                var st = existingStations[i];
                if (st != null && st.IsSpawned)
                {
                    CraftingWorld.RegisterStation(st.NetworkObjectId, st);
                }
            }

            // 2. TimeService
            _timeService = CraftingTimeService.Instance;
            if (_timeService == null)
            {
                var go = new GameObject("[CraftingTimeService]");
                _timeService = go.AddComponent<CraftingTimeService>();
            }
            _timeService.OnServerStarted();
            _timeService.onCraftingTick.AddListener(OnCraftingTick);

            // T-GT01 review P3: чистка серверных словарей при дисконнекте клиента
            if (NetworkManager != null)
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;

            Debug.Log($"[CraftingServer] Server init done: recipes={baseRecipes?.Count ?? 0}, rateLimit={_maxOpsPerMinute}/min, timeService={(CraftingTimeService.Instance!=null)}");
        }

        // T-GT01 review P3: при отключении клиента чистим подписки/сигнатуры/рейтлимит/админ-флаг
        private void OnClientDisconnected(ulong clientId)
        {
            _subscribers.Remove(clientId);
            _opTimestamps.Remove(clientId);
            _adminOpenAllRecipeClients.Remove(clientId);
            string prefix = clientId + ":";
            var staleKeys = new List<string>();
            foreach (var k in _lastPushedSnapshots.Keys)
                if (k.StartsWith(prefix)) staleKeys.Add(k);
            foreach (var k in staleKeys) _lastPushedSnapshots.Remove(k);
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            if (IsServer)
            {
                if (NetworkManager != null)
                NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            if (_timeService != null) _timeService.onCraftingTick.RemoveListener(OnCraftingTick);
                CraftingWorld.Shutdown();
                _opTimestamps.Clear();
                _subscribers.Clear();
            }
            if (Instance == this) Instance = null;
        }

        // ==========================================================
        // Tick (CraftingTimeService -> CraftingWorld)
        // ==========================================================
        private void OnCraftingTick(float dt)
        {
            // Server-time = NM.ServerTime.Time, единые часы с CraftingJob.StartTime
            float serverTime = NetworkManager != null ? (float)NetworkManager.ServerTime.Time : Time.realtimeSinceStartup;
            CraftingWorld.OnTick(serverTime);

            // Push прогресс всем подписчикам (каждый 1Гц tick — как GatheringServer.TickActiveGathers)
            if (_subscribers.Count > 0)
            {
                var clientIds = new List<ulong>(_subscribers.Keys);
                for (int ci = 0; ci < clientIds.Count; ci++)
                {
                    ulong clientId = clientIds[ci];
                    if (!_subscribers.TryGetValue(clientId, out var stations)) continue;
                    // Push snapshot для КАЖДОЙ подписанной станции этого клиента
                    foreach (var sn in stations)
                    {
                        var snap = BuildSnapshot(sn);
                        // T-GT01: пропускаем неизменные снапшоты (иначе 1Гц спам в консоль и ребилды UI)
                        string sigKey = clientId + ":" + sn;
                        string sig = SnapshotSignature(snap);
                        if (_lastPushedSnapshots.TryGetValue(sigKey, out var prev) && prev == sig) continue;
                        // T-GT01 review P3: сигнатуру фиксируем только после успешной доставки
                        if (SendSnapshotToClient(clientId, snap))
                            _lastPushedSnapshots[sigKey] = sig;
                    }
                }
            }
        }

        // ==========================================================
        // RPCs (Client -> Server)
        // ==========================================================

        /// <summary>Клиент подписывается на snapshot станции. Сервер шлёт текущее состояние + далее deltas через TargetRPC.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void SubscribeStationRpc(ulong stationNetId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (_debugMode) Debug.Log($"[CraftingServer] SubscribeStationRpc: client={clientId} station={stationNetId}");
            if (!CheckRateLimit(clientId)) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.RateLimited, "Слишком частые операции")); return; }

            var station = CraftingWorld.GetStationRaw(stationNetId);
            if (station == null)
            {
                // Race fix: станция ещё не зарегистрирована (ScenePlacedObjectSpawner спавнит с задержкой).
                // Отправляем пустой snapshot (state=Empty) — клиент не зависнет в timeout, UI обновится.
                Debug.LogWarning($"[CraftingServer] Subscribe: station {stationNetId} not in CraftingWorld yet (race). Sending empty snapshot.");
                var emptySnap = new CraftingSnapshotDto { stationNetId = stationNetId, jobState = (byte)CraftingJobState.Empty, activeRecipeId = null };
                SendSnapshotToClient(clientId, emptySnap);
                return;
            }

            // Distance check
            if (!CheckDistance(clientId, station)) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotFound, "Слишком далеко от станции", stationNetId)); return; }

            // Record subscription (add to set — несколько станций на одного клиента)
            if (!_subscribers.TryGetValue(clientId, out var subSet))
            {
                subSet = new System.Collections.Generic.HashSet<ulong>();
                _subscribers[clientId] = subSet;
            }
            subSet.Add(stationNetId);

            // Шлём snapshot
            var snap = BuildSnapshot(stationNetId);
            SendSnapshotToClient(clientId, snap);
            if (_debugMode) Debug.Log($"[CraftingServer] Subscribe: client={clientId} station={stationNetId} state={snap.jobState}");
        }

        /// <summary>Клиент отписывается от snapshot'ов одной станции. Не удаляет клиента полностью — другие станции остаются.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void UnsubscribeStationRpc(ulong stationNetId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (_subscribers.TryGetValue(clientId, out var subSet))
            {
                subSet.Remove(stationNetId);
                if (subSet.Count == 0) _subscribers.Remove(clientId);
            }
            if (_debugMode) Debug.Log($"[CraftingServer] Unsubscribe: client={clientId} station={stationNetId}");
        }

        // Also remove subscriber when station despawns
        public void RemoveSubscriberForStation(ulong stationNetId)
        {
            // Clean up all subscribers for this station (iterates over all client sets)
            var clientsToRemove = new List<ulong>();
            foreach (var kv in _subscribers)
            {
                kv.Value.Remove(stationNetId);
                if (kv.Value.Count == 0) clientsToRemove.Add(kv.Key);
            }
            foreach (var clientId in clientsToRemove) _subscribers.Remove(clientId);
        }

        /// <summary>Положить ингредиент в buffer станции. Только владелец job'а (или претендент, если Empty).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void AddIngredientRpc(ulong stationNetId, int itemId, int quantity, byte source, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.RateLimited, "Слишком частые операции", stationNetId)); return; }
            if (quantity <= 0 || itemId < 0) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.InvalidArgs, "Некорректные аргументы", stationNetId)); return; }

            var job = CraftingWorld.GetJob(stationNetId);
            if (job == null) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotFound, "Станция не найдена", stationNetId)); return; }
            // T-GT01 review P10: дистанция проверяется на КАЖДОЕ действие, а не только при подписке
            var stationForDist = CraftingWorld.GetStationRaw(stationNetId);
            if (stationForDist == null) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotFound, "Станция не найдена", stationNetId)); return; }
            if (!CheckDistance(clientId, stationForDist)) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotFound, "Слишком далеко от станции", stationNetId)); return; }
            if (job.State == CraftingJobState.InProgress) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.AlreadyStarted, "Крафт уже запущен, нельзя добавлять", stationNetId)); return; }
            if (job.State == CraftingJobState.Completed) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.AlreadyCompleted, "Крафт уже завершён, заберите результат", stationNetId)); return; }

            // Owner: 0 = no owner, можно стать; иначе должен совпадать
            if (job.State != CraftingJobState.Empty && job.OwnerClientId != CraftingJob.NoOwner && job.OwnerClientId != clientId)
            {
                SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotOwner, "Станция занята другим игроком", stationNetId));
                return;
            }

            // T-C07b: списать предметы из инвентаря
            var itemData = InventoryWorld.Instance?.GetItemDefinition(itemId);
            if (itemData == null) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotFound, "Предмет не найден", stationNetId)); return; }

            var invWorld = InventoryWorld.Instance;
            if (invWorld == null)
            {
                Debug.LogWarning("[CraftingServer] InventoryWorld.Instance==null — отказ");
                SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.InternalError, "Inventory not ready", stationNetId));
                return;
            }
            else
            {
                int invItemId = invWorld.GetOrRegisterItemId(itemData);
                if (invItemId < 0) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.InternalError, "Ошибка ID предмета", stationNetId)); return; }

                var removeResult = invWorld.RemoveItems(clientId, invItemId, itemData.itemType, quantity);
                if (!removeResult.IsSuccess)
                {
                    SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotEnoughResources,
                        "Недостаточно предметов: " + (removeResult.message ?? ""), stationNetId));
                    return;
                }
                ProjectC.Items.Network.InventoryServer.Instance?.PushSnapshot(clientId);
            }

            if (job.OwnerClientId == CraftingJob.NoOwner || job.State == CraftingJobState.Empty)
                job.OwnerClientId = clientId;

            // T-CRAFT-REV01 fix: агрегируем одинаковые itemId в одной ячейке буфера,
            // чтобы нажатие +1 несколько раз не создавало дубликаты в job.Buffer!
            bool merged = false;
            for (int i = 0; i < job.Buffer.Count; i++)
            {
                if (job.Buffer[i].itemId == itemId && job.Buffer[i].source == source)
                {
                    var cur = job.Buffer[i];
                    cur.quantity += quantity;
                    job.Buffer[i] = cur;
                    merged = true;
                    break;
                }
            }
            if (!merged)
            {
                job.Buffer.Add(new BufferedIngredientDto { itemId = itemId, quantity = quantity, source = source, ownerClientId = clientId });
            }
            job.State = CraftingJobState.Buffered;

            SendResultToClient(clientId, CraftingResultDto.Ok(stationNetId));
            SendSnapshotToClient(clientId, BuildSnapshot(stationNetId));
            if (_debugMode) Debug.Log($"[CraftingServer] AddIngredient: client={clientId} station={stationNetId} itemId={itemId} qty={quantity} item={itemData.itemName}");
        }

        /// <summary>Запустить крафт: buffer -> committed, state -> InProgress. V3: string recipeId.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void StartCraftRpc(ulong stationNetId, string recipeId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.RateLimited, "Слишком частые операции", stationNetId)); return; }

            var job = CraftingWorld.GetJob(stationNetId);
            if (job == null) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotFound, "Станция не найдена", stationNetId)); return; }
            // T-GT01 review P10: дистанция на каждое действие крафта
            var station = CraftingWorld.GetStationRaw(stationNetId);
            if (station == null) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotFound, "Станция не найдена", stationNetId)); return; }
            if (!CheckDistance(clientId, station)) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotFound, "Слишком далеко от станции", stationNetId)); return; }
            if (job.State != CraftingJobState.Empty && job.OwnerClientId != CraftingJob.NoOwner && job.OwnerClientId != clientId)
            {
                SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotOwner, "Станция занята другим игроком", stationNetId));
                return;
            }
            if (job.State == CraftingJobState.InProgress) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.AlreadyStarted, "Крафт уже идёт", stationNetId)); return; }
            if (job.State == CraftingJobState.Completed) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.AlreadyCompleted, "Сначала заберите готовое изделие со стола", stationNetId)); return; }

            var recipe = CraftingWorld.GetRecipe(recipeId);
            if (recipe == null) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotFound, "Рецепт не найден", stationNetId)); return; }

            // T-KNOWLEDGE-V2: проверка знания рецепта (серверный гейт); T-GT01: админ-сессия F12 обходит только знание, не INT
            bool knownBefore = CraftingWorld.IsRecipeKnown(clientId, recipeId);
            if (!knownBefore && !_adminOpenAllRecipeClients.Contains(clientId))
            {
                SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.MetaReqDenied, "Рецепт неизвестен — сначала изучите знание этого чертежа", stationNetId));
                return;
            }

            // T-CRAFT-REV01: проверка минимального тира Интеллекта (INT) для сложного чертежа
            float effIntForGate = ProjectC.Stats.StatsServer.Instance != null
                ? ProjectC.Stats.StatsServer.Instance.GetEffectiveStat(clientId, ProjectC.Stats.StatType.Intelligence)
                : 10f;
            int playerIntTier = ProjectC.Stats.StatsWorld.Instance != null
                ? ProjectC.Stats.PlayerStats.GetTier(ProjectC.Stats.StatsWorld.Instance.GetOrCreateStats(clientId), ProjectC.Stats.StatType.Intelligence)
                : Mathf.Max(0, Mathf.FloorToInt((effIntForGate - 10f) / 5f));
            if (recipe.RequiredIntelligenceTier > 0 && playerIntTier < recipe.RequiredIntelligenceTier)
            {
                SendResultToClient(clientId, CraftingResultDto.Denied(
                    CraftingResultCode.MetaReqDenied,
                    $"Требуется Интеллект Тир {recipe.RequiredIntelligenceTier}+ (сейчас T{playerIntTier})",
                    stationNetId));
                return;
            }

            // T-CRAFT-REV01: если на столе не хватает компонентов, пытаемся автоматически добрать из рюкзака игрока,
            // а если предметов нет — возвращаем точный поимённый список недостающих ингредиентов.
            if (!TryEnsureRecipeIngredientsInBuffer(clientId, job, recipe, out string missingReason))
            {
                SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotEnoughResources, missingReason, stationNetId));
                return;
            }

            // B3: финальная сверка buffer → recipe
            if (!ValidateBufferMatchesRecipe(job, recipe, out string validationReason))
            {
                SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotEnoughResources, validationReason, stationNetId));
                return;
            }

            // FIX T-C07: вызываем станцию, а не мутируем job напрямую (станция и дистанция проверены выше)

            var csComponent = station.GetComponent<ProjectC.Crafting.CraftingStation>();

            // T-KNOWLEDGE-V2: проверка AllowedRecipes станции
            if (csComponent != null && csComponent.Config != null && csComponent.Config.AllowedRecipes != null)
            {
                bool allowed = false;
                foreach (var allowedRecipe in csComponent.Config.AllowedRecipes)
                {
                    if (allowedRecipe == recipe) { allowed = true; break; }
                }
                if (!allowed)
                {
                    SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.MetaReqDenied, "Рецепт недоступен на этой станции", stationNetId));
                    return;
                }
            }

            // B4: MetaRequirement tool check
            if (csComponent != null && !csComponent.CanStartCraft(clientId, out string metaReason))
            {
                SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.MetaReqDenied, metaReason ?? "Требования не выполнены", stationNetId));
                return;
            }

            // Подготовить committed из buffer (передаётся по значению через список)
            var committedItems = new System.Collections.Generic.List<ProjectC.Crafting.CommittedIngredientDto>();
            for (int i = 0; i < job.Buffer.Count; i++)
            {
                committedItems.Add(new ProjectC.Crafting.CommittedIngredientDto {
                    itemId = job.Buffer[i].itemId,
                    quantity = job.Buffer[i].quantity,
                    ownerClientId = clientId
                });
            }

            float startTime = NetworkManager != null ? (float)NetworkManager.ServerTime.Time : Time.realtimeSinceStartup;
            // B5: используем CraftSpeedMultiplier станции + бонус от Интеллекта (INT) и Processor-имплантов игрока
            float speedMult = Mathf.Max(0.1f, csComponent != null && csComponent.Config != null ? csComponent.Config.CraftSpeedMultiplier : 1f);
            float effInt = ProjectC.Stats.StatsServer.Instance != null
                ? ProjectC.Stats.StatsServer.Instance.GetEffectiveStat(clientId, ProjectC.Stats.StatType.Intelligence)
                : 10f;
            float intCraftBonus = Mathf.Clamp((effInt - 10f) * 0.01f, 0f, 1.0f); // +5% скорости за каждый тир INT
            float moduleCraftBonus = 0f;
            if (ProjectC.Equipment.EquipmentWorld.Instance != null)
            {
                ProjectC.Equipment.EquipmentWorld.Instance.GetModuleEffectBonuses(
                    clientId, out _, out moduleCraftBonus, out _);
            }
            speedMult *= (1f + intCraftBonus + Mathf.Max(0f, moduleCraftBonus));
            // T-SOC-50: «Поточная работа» ускоряет крафт.
            speedMult *= ProjectC.Skills.SocialSkillService.GetProfile(clientId).CraftSpeedMult;
            // T-COMP03: компаньоны ускоряют крафт (CraftSpeed).
            speedMult *= ProjectC.Companions.CompanionBonusService.GetPlayerBonuses(clientId).CraftSpeedMult;
            float duration = Mathf.Max(0.5f, recipe.CraftSeconds / speedMult);

            // B4+B3 done above via csComponent; reuse it (no double GetComponent)
            // T-GT01R1: новый крафт — очищаем summary прошлого изделия (иначе утекает в следующий снапшот)
            job.LastCraftedItemSummary = null;
            if (csComponent != null)
            {
                csComponent.ServerStartCraft(clientId, recipeId, startTime, duration, committedItems, recipe.DisplayName);
                job.Buffer.Clear(); // committed already set inside ServerStartCraft
            }
            else
            {
                // Fallback: manual mutation (shouldn't happen)
                job.Committed.Clear();
                for (int i = 0; i < job.Buffer.Count; i++)
                    job.Committed.Add(new CommittedIngredientDto { itemId = job.Buffer[i].itemId, quantity = job.Buffer[i].quantity, ownerClientId = clientId });
                job.Buffer.Clear();
                job.RecipeId = recipeId;
                job.StartTime = startTime;
                job.Duration = duration;
                job.State = CraftingJobState.InProgress;
                job.ResultItemName = recipe.DisplayName;
            }

            SendResultToClient(clientId, CraftingResultDto.Ok(stationNetId));
            SendSnapshotToClient(clientId, BuildSnapshot(stationNetId));

            // T-KNOWLEDGE-V2: auto-unlock recipe knowledge + broadcast.
            // T-GT01 review: старт только по админ-флагу НЕ персистим в сейв — F12 остаётся сессионным.
            if (knownBefore && CraftingWorld.UnlockRecipeKnowledge(clientId, recipeId))
                SendRecipeKnowledgeToClient(clientId);

            Debug.Log($"[CraftingServer] StartCraft: client={clientId} station={stationNetId} recipe={recipeId} duration={duration}s");
        }

        /// <summary>Отменить крафт: возврат committed -> buffer, state -> Buffered. Только владелец.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void CancelCraftRpc(ulong stationNetId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.RateLimited, "Слишком частые операции", stationNetId)); return; }

            var station = CraftingWorld.GetStationRaw(stationNetId);
            if (station == null) return;
            // T-GT01 review P10: дистанция на каждое действие крафта
            if (!CheckDistance(clientId, station)) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotFound, "Слишком далеко от станции", stationNetId)); return; }

            // B2: вернуть ВСЕ ресурсы (Buffer + Committed) в инвентарь один раз ДО ServerCancelCraft.
            // ServerCancelCraft больше не копирует Committed→Buffer (дубль был здесь).
            var job = CraftingWorld.GetJob(stationNetId);

            // T4: owner-guard — только владелец может отменить крафт
            if (job != null && job.OwnerClientId != clientId)
            {
                SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotOwner, "Только заказчик может отменить", stationNetId));
                return;
            }

            if (job != null && (job.State == CraftingJobState.InProgress || job.State == CraftingJobState.Buffered))
            {
                var invWorld = InventoryWorld.Instance;
                if (invWorld != null)
                {
                    // Сначала возвращаем Buffer (ингредиенты, которые ещё не committed)
                    foreach (var b in job.Buffer)
                    {
                        var itemData = InventoryWorld.Instance?.GetItemDefinition(b.itemId);
                        if (itemData == null) continue;
                        int invItemId = invWorld.GetOrRegisterItemId(itemData);
                        if (invItemId < 0) continue;
                        for (int n = 0; n < b.quantity; n++)
                            invWorld.AddItemDirect(clientId, invItemId, itemData.itemType);
                    }
                    // Затем возвращаем Committed
                    foreach (var c in job.Committed)
                    {
                        var itemData = InventoryWorld.Instance?.GetItemDefinition(c.itemId);
                        if (itemData == null) continue;
                        int invItemId = invWorld.GetOrRegisterItemId(itemData);
                        if (invItemId < 0) continue;
                        for (int n = 0; n < c.quantity; n++)
                            invWorld.AddItemDirect(clientId, invItemId, itemData.itemType);
                    }
                ProjectC.Items.Network.InventoryServer.Instance?.PushSnapshot(clientId);
                    Debug.Log($"[CraftingServer] CancelCraft return: client={clientId} station={stationNetId} buffer={job.Buffer.Count} committed={job.Committed.Count}");
                }
            }

            var cs = station.GetComponent<ProjectC.Crafting.CraftingStation>();
            if (cs != null)
            {
                cs.ServerCancelCraft();
            }

            SendResultToClient(clientId, CraftingResultDto.Ok(stationNetId));
            SendSnapshotToClient(clientId, BuildSnapshot(stationNetId));
            Debug.Log($"[CraftingServer] CancelCraft: client={clientId} station={stationNetId}");
        }

        /// <summary>Забрать готовый результат. Только владелец. State -> Empty.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void CollectRpc(ulong stationNetId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.RateLimited, "Слишком частые операции", stationNetId)); return; }

            var station = CraftingWorld.GetStationRaw(stationNetId);
            if (station == null) return;
            // T-GT01 review P10: дистанция на каждое действие крафта
            if (!CheckDistance(clientId, station)) { SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotFound, "Слишком далеко от станции", stationNetId)); return; }

            // T-C07b + T5: выдать результат с try-finally — ServerCollect сбрасывает state даже при ошибке выдачи
            var job = CraftingWorld.GetJob(stationNetId);

            // B1: owner-guard — только владелец может забрать результат
            if (job != null && job.OwnerClientId != clientId)
            {
                Debug.LogWarning($"[CraftingServer] CollectRpc denied for {clientId}: not owner (owner={job.OwnerClientId})");
                SendResultToClient(clientId, CraftingResultDto.Denied(CraftingResultCode.NotOwner, "Только заказчик может забрать результат", stationNetId));
                return;
            }

            if (job != null && job.State == CraftingJobState.Completed)
            {
                var recipe = CraftingWorld.GetRecipe(job.RecipeId);
                string craftedSummaryMessage = null;
                string craftedColorHex = "#52C48A";
                if (recipe != null)
                {
                    var invWorld = InventoryWorld.Instance;
                    if (invWorld != null)
                    {
                        try
                        {
                            float effInt = ProjectC.Stats.StatsServer.Instance != null
                                ? ProjectC.Stats.StatsServer.Instance.GetEffectiveStat(clientId, ProjectC.Stats.StatType.Intelligence)
                                : 10f;
                            // T-SOC-50: «Мастерство I–III» добавляет плоский INT к роллу качества.
                            effInt += ProjectC.Skills.SocialSkillService.GetProfile(clientId).CraftIntBonus;

                            foreach (var output in recipe.Outputs)
                            {
                                if (output.item == null) continue;
                                int invItemId = invWorld.GetOrRegisterItemId(output.item);
                                if (invItemId < 0) continue;
                                for (int n = 0; n < output.quantity; n++)
                                {
                                    long seed = ((long)clientId * 31337L)
                                                ^ ((long)invItemId * 10007L)
                                                ^ (long)(Time.realtimeSinceStartup * 1000f)
                                                ^ ((long)(n + 1) * 7919L)
                                                ^ System.DateTime.UtcNow.Ticks;

                                    // T-COMP03: компаньон — отдельный инстанс с уникальными статами и внешним видом.
                                    if (output.item is ProjectC.Companions.CompanionItemData companionItem)
                                    {
                                        var archetype = ProjectC.Companions.CompanionArchetypeCatalog
                                            .FindByCompanionItemData(companionItem);
                                        var instance = ProjectC.Companions.CompanionInstanceWorld.CreateCrafted(
                                            clientId, archetype, invItemId, seed, effInt);
                                        if (instance != null)
                                        {
                                            var addResult = invWorld.AddItemDirect(clientId, invItemId,
                                                instance.instanceId, output.item.itemType);
                                            if (addResult.IsSuccess)
                                            {
                                                string summary = instance.bonuses.BuildSummary(
                                                    includeShip: true, includeCompanionPower: true);
                                                craftedSummaryMessage = $"🤖 Создан: {instance.displayName} ({summary})";
                                                craftedColorHex = ProjectC.Companions.CompanionRarityInfo
                                                    .GetColorHex(instance.rarity);
                                            }
                                            else
                                            {
                                                Debug.LogWarning($"[CraftingServer] Companion add failed: {addResult.message}");
                                            }
                                        }
                                        else
                                        {
                                            Debug.LogWarning($"[CraftingServer] Companion archetype not found for {output.item.itemName}");
                                        }
                                    }
                                    else
                                    {
                                        invWorld.AddItemDirect(clientId, invItemId, output.item.itemType);

                                        // T-CRAFT-REV01: генерируем случайную редкость, качество и эффекты от INT игрока!
                                        if (output.item.itemType != ItemType.Key)
                                        {
                                        var varResult = CraftingQualityEngine.GenerateCraftedItemResult(output.item, invItemId, effInt, seed);
                                        string statsSummary = CraftingQualityEngine.BuildCraftStatsSummary(varResult);
                                        ProjectC.Quests.QuestWorld.Instance?.RegisterCraftedItemVariation(clientId, invItemId, varResult, statsSummary);
                                        craftedSummaryMessage = $"✨ Создано: {varResult.displayName} ({statsSummary})";
                                        craftedColorHex = varResult.tierColorHex ?? "#52C48A";
                                        }
                                    }
                                }
                                Debug.Log($"[CraftingServer] Collect grant: client={clientId} item={output.item.itemName} qty={output.quantity}");
                            }

                            // T-SOC-50: «Бережливый мастер» — шанс вернуть один ингредиент.
                            TryRefundCraftIngredient(clientId, recipe, invWorld);

                            if (recipe.CustomIntXpReward > 0f && ProjectC.Stats.StatsServer.Instance != null)
                            {
                                // T-GT01: был ApplyXpDirect — он отклоняет положительные дельты (только spend),
                                // награда за сложность никогда не начислялась. Позитивный путь = ApplyXp.
                                ProjectC.Stats.StatsServer.Instance.ApplyXp(clientId, ProjectC.Stats.StatType.Intelligence, recipe.CustomIntXpReward, "CustomIntXpReward");
                            }

                            ProjectC.Quests.QuestWorld.Instance?.SavePlayer(clientId);
                            ProjectC.Items.Network.InventoryServer.Instance?.PushSnapshot(clientId);
                            ProjectC.Stats.StatsServer.Instance?.RecomputeAndSendSnapshot(clientId);
                        }
                        finally
                        {
                            // T5: сбрасываем state ДАЖЕ если выдача упала — иначе job зависнет в Completed навсегда
                            var cs = station.GetComponent<ProjectC.Crafting.CraftingStation>();
                            if (cs != null) cs.ServerCollect();
                            if (job != null && !string.IsNullOrEmpty(craftedSummaryMessage))
                            {
                                job.LastCraftedItemSummary = craftedSummaryMessage;
                                job.LastCraftedRarityColorHex = craftedColorHex;
                            }
                        }
                    }
                    else
                    {
                        Debug.LogWarning("[CraftingServer] InventoryWorld.Instance==null — не выдаём предметы");
                        var csFallback = station.GetComponent<ProjectC.Crafting.CraftingStation>();
                        if (csFallback != null) csFallback.ServerCollect();
                    }
                }
                else
                {
                    var csNoRecipe = station.GetComponent<ProjectC.Crafting.CraftingStation>();
                    if (csNoRecipe != null) csNoRecipe.ServerCollect();
                }
            }
            else if (job == null || job.State != CraftingJobState.Completed)
            {
                var csNotCompleted = station.GetComponent<ProjectC.Crafting.CraftingStation>();
                // Не Completed — всё равно нужно ответить snapshot'ом (но не сбрасывать)
            }

            SendResultToClient(clientId, new CraftingResultDto
            {
                code = (byte)CraftingResultCode.Ok,
                stationNetId = stationNetId,
                message = job?.LastCraftedItemSummary ?? ""
            });
            SendSnapshotToClient(clientId, BuildSnapshot(stationNetId));
            Debug.Log($"[CraftingServer] Collect: client={clientId} station={stationNetId}");
        }

        // ==========================================================
        // Senders (Server -> Client TargetRPC)
        // ==========================================================
        private void SendResultToClient(ulong clientId, CraftingResultDto result)
        {
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null) { if (_debugMode) Debug.LogWarning($"[CraftingServer] no NetworkPlayer for client {clientId}"); return; }
            netPlayer.ReceiveCraftingResultTargetRpc(result);
        }

        // T-GT01 review P3: возвращает false, если игрок ещё не заспавнен (снапшот не доставлен —
        // вызывающий тик НЕ должен записывать сигнатуру, иначе сообщение потеряется до смены состояния)
        private bool SendSnapshotToClient(ulong clientId, CraftingSnapshotDto snap)
        {
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null)
            {
                // NetworkPlayer ещё не спавнен для clientId (race condition при свежем подключении).
                // Повторим через 1 кадр — к тому моменту NetworkPlayerSpawner уже заспавнит player object.
                Debug.LogWarning($"[CraftingServer] SendSnapshotToClient: NetworkPlayer for client {clientId} not spawned yet — scheduling retry in 1 frame");
                StartCoroutine(RetrySendSnapshotNextFrame(clientId, snap));
                return false;
            }
            if (_debugMode) Debug.Log($"[CraftingServer] SendSnapshotToClient: station={snap.stationNetId} state={snap.jobState} → client={clientId}");
            netPlayer.ReceiveCraftingSnapshotTargetRpc(snap);
            return true;
        }

        private System.Collections.IEnumerator RetrySendSnapshotNextFrame(ulong clientId, CraftingSnapshotDto snap)
        {
            yield return null; // 1 кадр
            for (int i = 0; i < 10; i++) // до 10 попыток (примерно 0.16 сек на 60fps)
            {
                var netPlayer = FindNetworkPlayer(clientId);
                if (netPlayer != null)
                {
                    Debug.Log($"[CraftingServer] RetrySendSnapshot: SUCCESS after {i+1} frames → client={clientId}");
                    netPlayer.ReceiveCraftingSnapshotTargetRpc(snap);
                    yield break;
                }
                yield return null;
            }
            Debug.LogError($"[CraftingServer] RetrySendSnapshot: GIVE UP after 10 frames — no NetworkPlayer for client {clientId}");
        }

        private NetworkPlayer FindNetworkPlayer(ulong clientId)
        {
            if (NetworkManager == null) return null;
            if (!NetworkManager.ConnectedClients.TryGetValue(clientId, out var cc)) return null;
            return cc.PlayerObject != null ? cc.PlayerObject.GetComponent<NetworkPlayer>() : null;
        }

        // ==========================================================
        // T-KNOWLEDGE-V2: Recipe knowledge broadcast
        // ==========================================================

        /// <summary>
        /// Server -> client: push актуальный список известных рецептов.
        /// Вызывается после UnlockRecipeKnowledge или ApplyDeathRecipeLoss.
        /// </summary>
        public void SendRecipeKnowledgeToClient(ulong clientId)
        {
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null)
            {
                if (_debugMode) Debug.LogWarning($"[CraftingServer] SendRecipeKnowledge: NetworkPlayer for client {clientId} not ready yet — scheduling retry");
                StartCoroutine(RetrySendRecipeKnowledgeNextFrame(clientId));
                return;
            }

            var knownIds = CraftingWorld.GetKnownRecipeIds(clientId);
            SendRecipeKnowledgeInChunks(netPlayer, knownIds);
            if (_debugMode) Debug.Log($"[CraftingServer] SendRecipeKnowledge: client={clientId} known={knownIds?.Count ?? 0}");
        }

        // T-CONSOLE01: размер страницы передачи знаний. Полный список из
        // нескольких тысяч id одним RPC давал OverflowException (захват 2026-12-12).
        private const int RecipeKnowledgeChunkSize = 64;

        /// <summary>Отправка знаний рецептов постранично (reliable RPC идут по порядку).</summary>
        private static void SendRecipeKnowledgeInChunks(ProjectC.Player.NetworkPlayer netPlayer, System.Collections.Generic.ICollection<string> knownIds)
        {
            var ids = knownIds != null ? new List<string>(knownIds).ToArray() : System.Array.Empty<string>();
            int chunkCount = System.Math.Max(1, (ids.Length + RecipeKnowledgeChunkSize - 1) / RecipeKnowledgeChunkSize);
            for (int chunk = 0; chunk < chunkCount; chunk++)
            {
                int start = chunk * RecipeKnowledgeChunkSize;
                int len = System.Math.Min(RecipeKnowledgeChunkSize, ids.Length - start);
                var part = new string[len];
                if (len > 0) System.Array.Copy(ids, start, part, 0, len);
                netPlayer.ReceiveRecipeKnowledgeTargetRpc(new Dto.RecipeKnowledgeDto
                {
                    knownRecipeIds = part,
                    chunkIndex = chunk,
                    chunkCount = chunkCount,
                });
            }
        }

        /// <summary>
        /// T-GT01: F12 «Открыть все рецепты» — сессионный серверный флаг обхода гейта знаний.
        /// Без записи в сейв и без DTO на 3000+ id: клиентский флаг OpenAllRecipes рисует UI,
        /// сервер пропускает проверку знания только для этих clientId. INT-гейт не обходится.
        /// </summary>
        private static readonly System.Collections.Generic.HashSet<ulong> _adminOpenAllRecipeClients = new System.Collections.Generic.HashSet<ulong>();

        public void AdminSetAllRecipesKnown(ulong clientId, bool unlockAll)
        {
            if (!IsServer) return;
            if (unlockAll) _adminOpenAllRecipeClients.Add(clientId);
            else _adminOpenAllRecipeClients.Remove(clientId);
            Debug.Log($"[CraftingServer] ADMIN setAllRecipesKnown={unlockAll} client={clientId}");
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void AdminSetAllRecipesKnownRpc(bool unlockAll, RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            ulong sender = rpcParams.Receive.SenderClientId;
            // T-GT01 review P1: байпас знания — только хост/локальный клиент (F12 — локальная админка хоста)
            if (NetworkManager != null && sender != NetworkManager.LocalClientId)
            {
                Debug.LogWarning($"[CraftingServer] AdminSetAllRecipesKnown denied for non-host client={sender}");
                return;
            }
            AdminSetAllRecipesKnown(sender, unlockAll);
        }

        private System.Collections.IEnumerator RetrySendRecipeKnowledgeNextFrame(ulong clientId)
        {
            yield return null;
            for (int i = 0; i < 15; i++)
            {
                var netPlayer = FindNetworkPlayer(clientId);
                if (netPlayer != null)
                {
                    var knownIds = CraftingWorld.GetKnownRecipeIds(clientId);
                    // T-CONSOLE01: тот же постраничный путь, что и в SendRecipeKnowledgeToClient.
                    SendRecipeKnowledgeInChunks(netPlayer, knownIds);
                    yield break;
                }
                yield return null;
            }
        }

        // ==========================================================
        // Helpers
        // ==========================================================

        /// <summary>
        /// T-SOC-50: «Бережливый мастер» — с шансом CraftRefundChance возвращает
        /// один любой ингредиент рецепта обратно в инвентарь игрока.
        /// </summary>
        private static void TryRefundCraftIngredient(ulong clientId, RecipeData recipe, InventoryWorld invWorld)
        {
            if (recipe == null || invWorld == null) return;
            float chance = ProjectC.Skills.SocialSkillService.GetProfile(clientId).CraftRefundChance;
            if (chance <= 0f || recipe.Ingredients == null || recipe.Ingredients.Length == 0) return;
            if (UnityEngine.Random.value >= chance) return;

            for (int i = 0; i < recipe.Ingredients.Length; i++)
            {
                var ingredient = recipe.Ingredients[i];
                if (ingredient.item == null || ingredient.quantity <= 0) continue;
                int itemId = invWorld.GetOrRegisterItemId(ingredient.item);
                if (itemId < 0) continue;
                var result = invWorld.AddItemDirect(clientId, itemId, ingredient.item.itemType);
                if (result.IsSuccess)
                {
                    ProjectC.Items.Network.InventoryServer.Instance?.PushSnapshot(clientId);
                    Debug.Log($"[CraftingServer] Skill refund: client={clientId} item={ingredient.item.itemName} (+1)");
                    return;
                }
            }
        }

        /// <summary>
        /// Проверяет наличие ингредиентов рецепта на столе (в job.Buffer) и при необходимости
        /// автоматически добирает недостающие из инвентаря игрока. Если ресурсов не хватает —
        /// возвращает false и подробный список недостающих предметов.
        /// </summary>
        // T-GT01 (§9): принятые предметы ИЛИ-слота = primary + alternatives (без дублей и null)
        private static List<ItemData> AcceptedItemsOf(RecipeIngredient ing)
        {
            var list = new List<ItemData>();
            if (ing.item != null) list.Add(ing.item);
            if (ing.alternatives != null)
                foreach (var a in ing.alternatives)
                    if (a != null && !list.Contains(a)) list.Add(a);
            return list;
        }

        private static string AltHintOf(RecipeIngredient ing)
        {
            if (ing.alternatives == null || ing.alternatives.Length == 0) return "";
            var names = new List<string>();
            foreach (var a in ing.alternatives)
                if (a != null) names.Add(!string.IsNullOrEmpty(a.itemName) ? a.itemName : a.name);
            return names.Count > 0 ? $" (или: {string.Join(", ", names)})" : "";
        }

        private bool TryEnsureRecipeIngredientsInBuffer(ulong clientId, CraftingJob job, RecipeData recipe, out string reason)
        {
            reason = null;
            if (recipe == null || recipe.Ingredients == null || recipe.Ingredients.Length == 0)
            {
                reason = "Рецепт не содержит ингредиентов";
                return false;
            }

            var invWorld = InventoryWorld.Instance;
            if (invWorld == null)
            {
                reason = "Инвентарь ещё не инициализирован";
                return false;
            }

            var bufferLookup = new Dictionary<int, int>();
            for (int i = 0; i < job.Buffer.Count; i++)
            {
                var b = job.Buffer[i];
                bufferLookup.TryGetValue(b.itemId, out int cur);
                bufferLookup[b.itemId] = cur + b.quantity;
            }

            // T-GT01: слоты с ИЛИ-альтернативами
            var slots = new List<(List<ItemData> items, List<int> ids, int qty, RecipeIngredient ing)>();
            var unionIds = new HashSet<int>();
            for (int i = 0; i < recipe.Ingredients.Length; i++)
            {
                var ing = recipe.Ingredients[i];
                if (ing.item == null || ing.quantity <= 0) continue;
                var items = AcceptedItemsOf(ing);
                var ids = new List<int>();
                foreach (var itemDef in items)
                {
                    int itemId = invWorld.GetOrRegisterItemId(itemDef);
                    if (itemId <= 0)
                    {
                        reason = $"Предмет «{itemDef.itemName ?? itemDef.name}» не зарегистрирован в базе предметов";
                        return false;
                    }
                    ids.Add(itemId);
                    unionIds.Add(itemId);
                }
                slots.Add((items, ids, ing.quantity, ing));
            }

            // Проверяем, нет ли в буфере посторонних предметов (не входят ни в один слот)
            foreach (var kv in bufferLookup)
            {
                if (!unionIds.Contains(kv.Key))
                {
                    var extraDef = invWorld.GetItemDefinition(kv.Key);
                    string extraName = extraDef != null ? (extraDef.itemName ?? extraDef.name) : $"ID {kv.Key}";
                    reason = $"На столе лежит лишний компонент «{extraName}» (не входит в рецепт) — нажмите «Вернуть в рюкзак»";
                    return false;
                }
            }

            // T-GT01: резервирование буфера по слотам (primary-first), проверка избытка по остатку
            var remaining = new Dictionary<int, int>(bufferLookup);
            var slotFromBuffer = new int[slots.Count];
            for (int s = 0; s < slots.Count; s++)
            {
                int need = slots[s].qty;
                foreach (int id in slots[s].ids)
                {
                    if (need <= 0) break;
                    if (!remaining.TryGetValue(id, out int avail) || avail <= 0) continue;
                    int take = Mathf.Min(avail, need);
                    remaining[id] = avail - take;
                    need -= take;
                }
                slotFromBuffer[s] = slots[s].qty - need;
            }
            foreach (var kv in remaining)
            {
                if (kv.Value <= 0) continue;
                var extraDef = invWorld.GetItemDefinition(kv.Key);
                string extraName = extraDef != null ? (extraDef.itemName ?? extraDef.name) : $"ID {kv.Key}";
                reason = $"На столе избыток «{extraName}» — нажмите «Вернуть в рюкзак»";
                return false;
            }

            // Проверяем, хватает ли суммарно (на столе + в рюкзаке) каждого компонента
            var missingList = new List<string>();
            var toPullFromBag = new List<(int itemId, ItemData item, int pullQty)>();

            // T-GT01: нехватку по слотам добираем из рюкзака любым принятым вариантом
            var bagRemaining = new Dictionary<int, int>();
            int BagLeft(int id)
            {
                if (!bagRemaining.TryGetValue(id, out int left))
                {
                    left = invWorld.CountOf(clientId, id);
                    bagRemaining[id] = left;
                }
                return left;
            }

            for (int s = 0; s < slots.Count; s++)
            {
                int deficit = slots[s].qty - slotFromBuffer[s];
                if (deficit <= 0) continue;

                int haveBag = 0;
                foreach (int id in slots[s].ids) haveBag += BagLeft(id);

                if (haveBag < deficit)
                {
                    var ing = slots[s].ing;
                    string itemName = !string.IsNullOrEmpty(ing.item.itemName) ? ing.item.itemName : ing.item.name;
                    missingList.Add($"{itemName}{AltHintOf(ing)} ({slotFromBuffer[s] + haveBag}/{slots[s].qty})");
                }
                else
                {
                    int need = deficit;
                    for (int k = 0; k < slots[s].ids.Count && need > 0; k++)
                    {
                        int take = Mathf.Min(BagLeft(slots[s].ids[k]), need);
                        if (take <= 0) continue;
                        toPullFromBag.Add((slots[s].ids[k], slots[s].items[k], take));
                        bagRemaining[slots[s].ids[k]] -= take;
                        need -= take;
                    }
                }
            }

            if (missingList.Count > 0)
            {
                reason = "Не хватает ингредиентов: " + string.Join(", ", missingList);
                return false;
            }

            // Если недостающие компоненты есть в рюкзаке — списываем их на стол автоматически
            if (toPullFromBag.Count > 0)
            {
                for (int i = 0; i < toPullFromBag.Count; i++)
                {
                    var pull = toPullFromBag[i];
                    var rem = invWorld.RemoveItems(clientId, pull.itemId, pull.item.itemType, pull.pullQty);
                    if (!rem.IsSuccess)
                    {
                        string itemName = !string.IsNullOrEmpty(pull.item.itemName) ? pull.item.itemName : pull.item.name;
                        reason = $"Не удалось списать «{itemName}» ×{pull.pullQty} из инвентаря";
                        return false;
                    }

                    bool merged = false;
                    for (int b = 0; b < job.Buffer.Count; b++)
                    {
                        if (job.Buffer[b].itemId == pull.itemId && job.Buffer[b].source == (byte)CraftingSourceType.Inventory)
                        {
                            var cur = job.Buffer[b];
                            cur.quantity += pull.pullQty;
                            job.Buffer[b] = cur;
                            merged = true;
                            break;
                        }
                    }
                    if (!merged)
                    {
                        job.Buffer.Add(new BufferedIngredientDto
                        {
                            itemId = pull.itemId,
                            quantity = pull.pullQty,
                            source = (byte)CraftingSourceType.Inventory,
                            ownerClientId = clientId
                        });
                    }
                }

                if (job.OwnerClientId == CraftingJob.NoOwner || job.State == CraftingJobState.Empty)
                    job.OwnerClientId = clientId;
                job.State = CraftingJobState.Buffered;
                ProjectC.Items.Network.InventoryServer.Instance?.PushSnapshot(clientId);
            }

            return true;
        }

        /// <summary>B3: проверяет что содержимое буфера соответствует рецепту (itemId + quantity).</summary>
        private bool ValidateBufferMatchesRecipe(CraftingJob job, RecipeData recipe, out string reason)
        {
            reason = null;
            if (recipe.Ingredients == null || recipe.Ingredients.Length == 0)
            {
                reason = "Рецепт не содержит ингредиентов";
                return false;
            }

            // Строим lookup buffer'а: itemId → total quantity
            var bufferLookup = new Dictionary<int, int>();
            foreach (var b in job.Buffer)
            {
                bufferLookup.TryGetValue(b.itemId, out var cur);
                bufferLookup[b.itemId] = cur + b.quantity;
            }

            // T-GT01: проверка по ИЛИ-слотам с резервированием (primary-first)
            if (InventoryWorld.Instance == null)
            {
                reason = "Инвентарь ещё не инициализирован";
                return false;
            }
            var remaining = new Dictionary<int, int>(bufferLookup);
            var missing = new List<string>();
            foreach (var ing in recipe.Ingredients)
            {
                if (ing.item == null)
                {
                    reason = "Рецепт содержит пустой ингредиент";
                    return false;
                }
                var items = AcceptedItemsOf(ing);
                var ids = new List<int>();
                foreach (var itemDef in items)
                {
                    int itemId = InventoryWorld.Instance.GetOrRegisterItemId(itemDef);
                    if (itemId <= 0)
                    {
                        reason = $"Предмет '{itemDef.itemName}' не зарегистрирован в CraftingWorld";
                        return false;
                    }
                    ids.Add(itemId);
                }

                int avail = 0;
                foreach (int id in ids)
                    if (remaining.TryGetValue(id, out var q)) avail += q;

                if (avail < ing.quantity)
                {
                    string itemName = !string.IsNullOrEmpty(ing.item.itemName) ? ing.item.itemName : ing.item.name;
                    missing.Add($"{itemName}{AltHintOf(ing)} ({avail}/{ing.quantity})");
                }
                else
                {
                    int need = ing.quantity;
                    foreach (int id in ids)
                    {
                        if (need <= 0) break;
                        if (!remaining.TryGetValue(id, out var q) || q <= 0) continue;
                        int take = Mathf.Min(q, need);
                        remaining[id] = q - take;
                        need -= take;
                    }
                }
            }

            if (missing.Count > 0)
            {
                reason = "Не хватает ингредиентов на столе: " + string.Join(", ", missing);
                return false;
            }

            foreach (var kv in remaining)
            {
                if (kv.Value > 0)
                {
                    reason = "На столе лежат лишние компоненты — нажмите «Вернуть в рюкзак»";
                    return false;
                }
            }

            return true;
        }

        private bool CheckDistance(ulong clientId, MonoBehaviour station)
        {
            var netPlayer = FindNetworkPlayer(clientId);
            if (netPlayer == null) return false;
            // T6: прямой доступ через IInteractable вместо reflection
            float radius = (station as IInteractable)?.InteractionRadius ?? 4f;
            float dist = Vector3.Distance(netPlayer.transform.position, station.transform.position);
            return dist <= radius + 0.5f;
        }

        private CraftingSnapshotDto BuildSnapshot(ulong stationNetId)
        {
            var job = CraftingWorld.GetJob(stationNetId);
            if (job == null) return new CraftingSnapshotDto { stationNetId = stationNetId, jobState = (byte)CraftingJobState.Empty, activeRecipeId = null };

            // Server-computed progress (fixes clock drift between ServerTime.Time and Time.realtimeSinceStartup)
            float progress = 0f;
            if (job.State == CraftingJobState.InProgress && job.Duration > 0f)
            {
                float serverTime = NetworkManager != null ? (float)NetworkManager.ServerTime.Time : Time.realtimeSinceStartup;
                progress = Mathf.Clamp01((serverTime - job.StartTime) / job.Duration);
            }
            else if (job.State == CraftingJobState.Completed)
            {
                progress = 1f;
            }

            return new CraftingSnapshotDto
            {
                stationNetId = stationNetId,
                jobState = (byte)job.State,
                ownerClientId = job.OwnerClientId,
                activeRecipeId = job.RecipeId,
                startTime = job.StartTime,
                duration = job.Duration,
                progress = progress,
                buffer = job.Buffer.ToArray(),
                committed = job.Committed.ToArray(),
                resultItemName = job.ResultItemName ?? "",
                craftedItemSummary = job.LastCraftedItemSummary ?? "",
                craftedRarityColorHex = job.LastCraftedRarityColorHex ?? "",
            };
        }

        private bool CheckRateLimit(ulong clientId)
        {
            if (_maxOpsPerMinute <= 0) return true;
            if (!_opTimestamps.TryGetValue(clientId, out var list))
            {
                list = new List<float>(8);
                _opTimestamps[clientId] = list;
            }
            float now = Time.realtimeSinceStartup;
            for (int i = list.Count - 1; i >= 0; i--) if (now - list[i] > 60f) list.RemoveAt(i);
            if (list.Count >= _maxOpsPerMinute)
            {
                if (_debugMode) Debug.LogWarning($"[CraftingServer] Rate limit hit for client {clientId} ({list.Count} ops/min)");
                return false;
            }
            list.Add(now);
            return true;
        }
    }
}
