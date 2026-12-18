using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using ProjectC.AI;
using ProjectC.Combat;
using ProjectC.Crafting;
using ProjectC.Core;
using ProjectC.Core.ShipPosition;
using ProjectC.Items;
using ProjectC.Items.Client;
using ProjectC.Items.Network;
using ProjectC.Player;
using ProjectC.Stats;
using ProjectC.Trade.Client;
using ProjectC.Trade.Core;
using ProjectC.Trade.Network;
using ProjectC.UI;
using ProjectC.UI.MainMenu;
using ProjectC.World;
using ProjectC.World.Clouds;
using ProjectC.World.FloatingOrigin.Network;

namespace ProjectC.Admin
{
    /// <summary>
    /// T-ADM-02: единый фасад админ-панели (D5 — максимально полный).
    /// Только вызывает существующие public методы; новой игровой логики нет
    /// (кроме читов — они в AdminMoveCheats).
    /// Обычный MonoBehaviour (НЕ NetworkBehaviour): динамический спавн сетевых
    /// объектов сломан в проекте (NetworkPrefabsList), поэтому серверные вызовы —
    /// через существующие серверные синглтоны и только в host/single (см. L1_DESIGN §6).
    /// Мировых Vector3 между кадрами не хранит (FO-безопасно).
    /// </summary>
    public class AdminFacade : MonoBehaviour
    {
        public static AdminFacade Instance { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        /// <summary>Ленивое создание (образец: HUDManager.EnsureExists). BootstrapScene не трогаем.</summary>
        public static AdminFacade EnsureExists()
        {
            if (Instance != null) return Instance;
            var found = FindAnyObjectByType<AdminFacade>();
            if (found != null) return found;
            var go = new GameObject("AdminFacade");
            DontDestroyOnLoad(go);
            return go.AddComponent<AdminFacade>();
        }

        // ==================== Игрок ====================

        /// <summary>Локальный игрок (owner). Null если не заспавнен.</summary>
        public NetworkPlayer LocalPlayer()
        {
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.LocalClient != null && nm.LocalClient.PlayerObject != null)
            {
                var np = nm.LocalClient.PlayerObject.GetComponent<NetworkPlayer>();
                if (np != null) return np;
            }
            var all = FindObjectsByType<NetworkPlayer>();
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].IsOwner) return all[i];
            return null;
        }

        public AdminMoveCheats EnsureMoveCheats()
        {
            var p = LocalPlayer();
            if (p == null) { Debug.LogWarning("[AdminFacade] No local player for MoveCheats"); return null; }
            var cheats = p.GetComponent<AdminMoveCheats>();
            if (cheats == null) cheats = p.gameObject.AddComponent<AdminMoveCheats>();
            return cheats;
        }

        public void SetGod(bool enabled)
        {
            var cheats = EnsureMoveCheats();
            if (cheats != null) cheats.SetGod(enabled);
        }

        public void SetNoclip(bool enabled)
        {
            var cheats = EnsureMoveCheats();
            if (cheats != null) cheats.SetNoclip(enabled);
        }

        public void SetSpeedMult(float mult)
        {
            var cheats = EnsureMoveCheats();
            if (cheats != null) cheats.SetSpeedMult(mult);
            else
            {
                // Запасной путь без компонента: напрямую через PlayerController.
                var p = LocalPlayer();
                var pc = p != null ? p.GetComponent<PlayerController>() : null;
                if (pc != null) pc.SpeedMultiplier = Mathf.Max(0.1f, mult);
            }
        }

        /// <summary>Клиентский телепорт себя (CC-safe, тот же приём что PlayerPositionServer.TeleportPlayer).</summary>
        public bool TeleportLocalPlayer(Vector3 position)
        {
            var p = LocalPlayer();
            if (p == null) { Debug.LogWarning("[AdminFacade] TeleportLocalPlayer: no local player"); return false; }
            var controller = p.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            p.transform.position = position;
            if (controller != null) controller.enabled = true;
            Physics.SyncTransforms();
            Debug.Log($"[AdminFacade] Teleported local player to {position}");
            return true;
        }

        /// <summary>Телепорт по clientId: на сервере — через PlayerPositionServer, иначе fallback на себя.</summary>
        public bool AdminTeleportPlayer(ulong clientId, Vector3 position)
        {
            var server = PlayerPositionServer.Instance;
            if (server != null) return server.AdminTeleportPlayer(clientId, position);
            var p = LocalPlayer();
            if (p != null && p.OwnerClientId == clientId) return TeleportLocalPlayer(position);
            Debug.LogWarning("[AdminFacade] AdminTeleportPlayer: no server and not own id");
            return false;
        }

        // ==================== Камера/полёт ====================

        public void ToggleFly()
        {
            var cam = FindAnyObjectByType<WorldCamera>();
            if (cam != null) cam.ToggleFlyMode();
            else Debug.LogWarning("[AdminFacade] WorldCamera not found (её нет в рантайм-сценах — полёт игрока через Noclip)");
        }

        public void TeleportToPeak(int index)
        {
            var cam = FindAnyObjectByType<WorldCamera>();
            if (cam != null) cam.TeleportToPeak(index);
            else Debug.LogWarning("[AdminFacade] WorldCamera not found — используй TeleportPlayerToPeak");
        }

        /// <summary>Пики напрямую из WorldGenerator (WorldCamera в рантайме нет).</summary>
        public List<WorldGenerator.PeakInfo> GetPeaks()
        {
            var gen = FindAnyObjectByType<WorldGenerator>();
            if (gen == null) return new List<WorldGenerator.PeakInfo>();
            return gen.GetAllPeaks();
        }

        /// <summary>Телепорт ИГРОКА к пику (над вершиной +50м, CC-safe). Возвращает имя пика или null.</summary>
        public string TeleportPlayerToPeak(int index)
        {
            var peaks = GetPeaks();
            if (index < 0 || index >= peaks.Count)
            {
                Debug.LogWarning($"[AdminFacade] TeleportPlayerToPeak: bad index {index} (всего {peaks.Count})");
                return null;
            }
            var peak = peaks[index];
            Vector3 pos = peak.position + Vector3.up * (peak.height * 0.5f + 50f);
            if (!TeleportLocalPlayer(pos)) return null;
            Debug.Log($"[AdminFacade] Player teleported to peak '{peak.name}' at {pos}");
            return peak.name;
        }

        // ==================== Телепорт: фермы (T-ADM-11, T-ADM-14) ====================

        /// <summary>
        /// T-ADM-11: точка телепорта к ферме. ZoneName — имя зоны-маркера в WorldScene_0_0
        /// (уникально: Market_zone_farm_0_0 / Market_zone_Primium_farm_0_1…0_4 / mega),
        /// Label — подпись кнопки. Сами координаты не храним: трансформ ищется в момент
        /// нажатия, поэтому сдвиг Floating Origin подхватывается автоматически.
        /// </summary>
        public readonly struct FarmPoint
        {
            public readonly string Label;
            public readonly string ZoneName;

            public FarmPoint(string label, string zoneName)
            {
                Label = label;
                ZoneName = zoneName;
            }
        }

        private static readonly FarmPoint[] FarmPoints =
        {
            new FarmPoint("Средняя 0_0", "Market_zone_farm_0_0"),
            new FarmPoint("Ферма 0_1", "Market_zone_Primium_farm_0_1"),
            new FarmPoint("Ферма 0_2", "Market_zone_Primium_farm_0_2"),
            new FarmPoint("Ферма 0_3", "Market_zone_Primium_farm_0_3"),
            new FarmPoint("Ферма 0_4", "Market_zone_Primium_farm_0_4"),
            new FarmPoint("Мега-ферма", "Market_zone_Primium_farm_mega_1"),
        };

        /// <summary>Над уровнем зоны: CharacterController не застревает в полу/навесах.</summary>
        private const float FarmTeleportHeight = 3f;

        public IReadOnlyList<FarmPoint> GetFarmPoints() => FarmPoints;

        /// <summary>Телепорт игрока к ферме по индексу FarmPoints. Возвращает подпись или null.</summary>
        public string TeleportPlayerToFarm(int index)
        {
            if (index < 0 || index >= FarmPoints.Length)
            {
                Debug.LogWarning($"[AdminFacade] TeleportPlayerToFarm: bad index {index} (всего {FarmPoints.Length})");
                return null;
            }

            FarmPoint farm = FarmPoints[index];
            Transform anchor = FindSceneTransform(farm.ZoneName);
            if (anchor == null)
            {
                Debug.LogWarning($"[AdminFacade] TeleportPlayerToFarm: '{farm.ZoneName}' не найдена (WorldScene_0_0 не загружена?)");
                return null;
            }

            return TeleportPlayerToAnchor(anchor, farm.Label) ? farm.Label : null;
        }

        /// <summary>Общий телепорт игрока к якорю фермы: +FarmTeleportHeight над зоной,
        /// на host — через PlayerPositionServer, иначе локально (CC-safe).</summary>
        private bool TeleportPlayerToAnchor(Transform anchor, string label)
        {
            Vector3 pos = anchor.position + Vector3.up * FarmTeleportHeight;
            var p = LocalPlayer();
            bool ok = p != null ? AdminTeleportPlayer(p.OwnerClientId, pos) : TeleportLocalPlayer(pos);
            if (!ok) return false;
            Debug.Log($"[AdminFacade] Player teleported to '{label}' at {pos} (anchor={anchor.name})");
            return true;
        }

        // ---- T-ADM-14: генеративные фермы HimalayaEast (центральные 1-0…10-0 + ветки) ----

        private const string WorldRootName = "WorldRoot_0_0";
        private const string GeneratedFarmsContainerName = "HimalayaEast_Generated";

        /// <summary>
        /// T-ADM-14: точка телепорта к генеративной ферме Гималайя. Code — «k-i»
        /// (центральный узел k-0 и фермы его ветки), Central/Branch — для сортировки
        /// и группировки в UI. Мировых координат не храним: список собирается из сцены
        /// при открытии вкладки, трансформ якоря резолвится в момент нажатия (FO-безопасно).
        /// </summary>
        public readonly struct GeneratedFarmPoint
        {
            public readonly string Code;
            public readonly int Central;
            public readonly int Branch;

            public GeneratedFarmPoint(string code, int central, int branch)
            {
                Code = code;
                Central = central;
                Branch = branch;
            }
        }

        /// <summary>
        /// T-ADM-14: все генеративные фермы из WorldRoot_0_0/HimalayaEast_Generated
        /// (дети Farm_{k}_{i}; группы опор *_SupportsV2 пропускаются), по порядку
        /// ветка→индекс. Пустой список, если фермы не загружены.
        /// </summary>
        public List<GeneratedFarmPoint> GetGeneratedFarmPoints()
        {
            var result = new List<GeneratedFarmPoint>();
            var container = FindGeneratedFarmsContainer();
            if (container == null) return result;

            foreach (Transform child in container)
            {
                if (TryParseGeneratedFarmName(child.name, out int central, out int branch, out string code))
                    result.Add(new GeneratedFarmPoint(code, central, branch));
            }

            result.Sort((a, b) => a.Central != b.Central
                ? a.Central.CompareTo(b.Central)
                : a.Branch.CompareTo(b.Branch));
            return result;
        }

        /// <summary>Телепорт игрока к генеративной ферме по коду «k-i». Возвращает подпись или null.</summary>
        public string TeleportPlayerToGeneratedFarm(string code)
        {
            if (string.IsNullOrEmpty(code)) return null;
            var anchor = ResolveGeneratedFarmAnchor(code);
            if (anchor == null)
            {
                Debug.LogWarning($"[AdminFacade] TeleportPlayerToGeneratedFarm: якорь '{code}' не найден (WorldScene_0_0 не загружена?)");
                return null;
            }
            string label = "Гималайя " + code;
            return TeleportPlayerToAnchor(anchor, label) ? label : null;
        }

        private static Transform FindGeneratedFarmsContainer()
        {
            var worldRoot = GameObject.Find(WorldRootName);
            if (worldRoot == null) return null;
            return worldRoot.transform.Find(GeneratedFarmsContainerName);
        }

        /// <summary>Якорь генеративной фермы: Market-зона фермы (уровень палубы),
        /// иначе корень фермы; fallback — поиск зоны по сцене.</summary>
        private static Transform ResolveGeneratedFarmAnchor(string code)
        {
            string suffix = code.Replace("-", "_");
            var container = FindGeneratedFarmsContainer();
            if (container != null)
            {
                var farm = container.Find("Farm_" + suffix);
                if (farm != null)
                {
                    var zone = farm.Find("Market_zone_Himalaya_" + suffix);
                    return zone != null ? zone : farm;
                }
            }
            return FindSceneTransform("Market_zone_Himalaya_" + suffix);
        }

        /// <summary>Имя инстанса Farm_{k}_{i} → код «k-i» + индексы; прочие дети контейнера — мимо.</summary>
        private static bool TryParseGeneratedFarmName(string childName, out int central, out int branch, out string code)
        {
            central = 0; branch = 0; code = null;
            if (string.IsNullOrEmpty(childName) || !childName.StartsWith("Farm_")) return false;
            if (childName.EndsWith("_SupportsV2")) return false; // группы опор — не фермы

            string suffix = childName.Substring("Farm_".Length);
            int sep = suffix.IndexOf('_');
            if (sep <= 0 || sep >= suffix.Length - 1) return false;
            if (!int.TryParse(suffix.Substring(0, sep), out central)) return false;
            if (!int.TryParse(suffix.Substring(sep + 1), out branch)) return false;
            code = central + "-" + branch;
            return true;
        }

        /// <summary>
        /// Поиск объекта сцены по имени: сначала GameObject.Find (активные), затем
        /// полный обход загруженных сцен (включая неактивные поддеревья ферм).
        /// Дорогой обход — только как fallback, на нажатие кнопки, не каждый кадр.
        /// </summary>
        private static Transform FindSceneTransform(string objectName)
        {
            var direct = GameObject.Find(objectName);
            if (direct != null) return direct.transform;

            var all = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].name == objectName) return all[i];
            return null;
        }

        // ==================== Респавн ====================

        public List<Vector3> GetRespawnPositions()
        {
            var result = new List<Vector3>();
            var rm = FindAnyObjectByType<RespawnManager>();
            if (rm == null) return result;
            for (int i = 0; i < rm.Count; i++) result.Add(rm.GetEffectivePosition(i));
            return result;
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // ==================== HUD ====================

        /// <summary>PerfHUD: найти или создать (в сценах его нет — см. шапку класса).</summary>
        public ProjectCPerfHUD EnsurePerfHud()
        {
            var hud = FindAnyObjectByType<ProjectCPerfHUD>();
            if (hud != null) return hud;
            var go = new GameObject("ProjectCPerfHUD (Admin)");
            DontDestroyOnLoad(go);
            Debug.Log("[AdminFacade] ProjectCPerfHUD auto-created (в сценах отсутствует)");
            return go.AddComponent<ProjectCPerfHUD>();
        }

        public void SetPerfHud(bool visible)
        {
            EnsurePerfHud().SetVisible(visible);
        }
#endif

        public void SetSceneHud(bool visible)
        {
            // T-ADM-08 заменит на SceneDebugHUD.SetVisible; пока — активностью объекта.
            var hud = FindAnyObjectByType<SceneDebugHUD>();
            if (hud != null) hud.gameObject.SetActive(visible);
            else Debug.LogWarning("[AdminFacade] SceneDebugHUD not found");
        }

        public void SetDayNightOverlay(bool visible)
        {
            var c = FindAnyObjectByType<DayNightController>();
            if (c == null) { Debug.LogWarning("[AdminFacade] DayNightController not found"); return; }
            c.showDebugOverlay = visible;
            if (c.profile != null) c.profile.showDebugInfo = visible;
        }

        public string GetNgoSummary()
        {
            var m = NgoMetricsCollector.Instance;
            if (m == null)
            {
                // В сценах коллектора нет — создаём (чистый счётчик, безопасно).
                var go = new GameObject("NgoMetricsCollector (Admin)");
                DontDestroyOnLoad(go);
                m = go.AddComponent<NgoMetricsCollector>();
            }
            return m.GetSummary();
        }

        // ==================== NPC-корабли (вкладка «Маршрут», T-ADM-08) ====================

        /// <summary>
        /// Телепорт игрока к NPC-кораблю: над кораблём +20м и вбок, чтобы видеть его дела с маршрутом.
        /// Мировых Vector3 между кадрами не хранит (FO-безопасно).
        /// </summary>
        public bool TeleportPlayerToNpcShip(Vector3 shipPos, string shipName = null)
        {
            // Точка обзора: выше и в стороне — корабль в поле зрения, не внутри коллайдера.
            Vector3 viewPos = shipPos + Vector3.up * 20f + new Vector3(10f, 0f, 10f);
            if (!TeleportLocalPlayer(viewPos)) return false;
            Debug.Log($"[AdminFacade] Player teleported to NPC ship '{shipName ?? "?"}' (ship={shipPos}, view={viewPos})");
            return true;
        }

        // ==================== Сдвиг мира / стриминг ====================

        public void RequestRebase(bool withRollback)
        {
            var slice = FindAnyObjectByType<GlobalMotionControlledRebaseSlice>();
            if (slice != null) slice.RequestControlledRebase(withRollback);
            else Debug.LogWarning("[AdminFacade] GlobalMotionControlledRebaseSlice not found");
        }

        public void LoadChunksHere()
        {
            var p = LocalPlayer();
            var sm = WorldStreamingManager.Instance;
            if (sm == null) { Debug.LogWarning("[AdminFacade] WorldStreamingManager not found"); return; }
            Vector3 pos = p != null ? p.transform.position
                : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);
            sm.LoadChunksAroundPlayer(pos);
        }

        // ==================== Логи (D4) ====================

        /// <summary>Мастер-mute: шина + прямое выставление известных флагов (сами поля не удаляем).</summary>
        public void SetLogsMuted(bool muted)
        {
            AdminLogBus.SetMuted(muted);

            var spawners = FindObjectsByType<NpcSpawner>();
            for (int i = 0; i < spawners.Length; i++)
                if (spawners[i] != null) spawners[i].SetDebugLogs(!muted);

            if (PlayerPositionServer.Instance != null)
                PlayerPositionServer.Instance.SetDebugMode(!muted);
            if (ShipPositionServer.Instance != null)
                ShipPositionServer.Instance.SetDebugMode(!muted);

            var trackers = FindObjectsByType<PlayerRespawnTracker>();
            for (int i = 0; i < trackers.Length; i++)
                if (trackers[i] != null) trackers[i].SetDebugLog(!muted);

            var targets = FindObjectsByType<PlayerTarget>();
            for (int i = 0; i < targets.Length; i++)
                if (targets[i] != null) targets[i].SetDebugLog(!muted);

            var buffers = FindObjectsByType<LocalDensityBuffer>();
            for (int i = 0; i < buffers.Length; i++)
                if (buffers[i] != null) buffers[i].SetVerboseLogging(!muted);

            var dayNight = FindAnyObjectByType<DayNightController>();
            if (dayNight != null)
            {
                dayNight.logInitialization = !muted;
                dayNight.logVolumeBlend = !muted;
                dayNight.logWarnings = !muted;
            }
            var constellation = FindAnyObjectByType<ConstellationController>();
            if (constellation != null) constellation.showDebugGizmos = !muted;
        }

        // ==================== Сейвы (1-в-1 из PersistenceDebugTools) ====================

        public string WipeAllSaves() => PersistenceDebugTools.DeleteAllSaves();
        public string WipePositions() => PersistenceDebugTools.DeleteCharacterPositionSaves();
        public string WipeInventory() => PersistenceDebugTools.DeleteCharacterInventory();
        public string WipeProgression() => PersistenceDebugTools.DeleteCharacterProgression();
        public string WipeCustomisation() => PersistenceDebugTools.DeleteCharacterCustomisation();
        public string WipeQuests() => PersistenceDebugTools.DeleteQuestSaves();
        public string WipeSkillBindings() => PersistenceDebugTools.DeleteSkillBindingSaves();
        public string WipeKeyInstances() => PersistenceDebugTools.DeleteKeyInstanceSaves();
        public string WipeWorldTime() => PersistenceDebugTools.DeleteWorldTimeSaves();
        public string WipeTrade() => PersistenceDebugTools.DeleteTradeSaves();
        public string WipeVoxelMine() => PersistenceDebugTools.DeleteVoxelMineSaves();

        // ==================== T-ADM-10: выдача предметов ====================

        /// <summary>Максимум за одно нажатие «Дать» (защита от случайного 999999).</summary>
        public const int AdminGrantMaxCount = 500;

        /// <summary>Каталог всех предметов (ItemRegistry + Resources/Items, включая экипировку).</summary>
        public IReadOnlyList<AdminItemEntry> GetItemCatalog() => AdminItemCatalog.All;

        /// <summary>
        /// Выдать предмет локальному игроку. На сервере — сразу, на клиенте — RPC.
        /// id &lt;= 0 → сервер резолвит предмет по имени ассета (экипировка вне ItemRegistry).
        /// </summary>
        public string AdminGiveItem(int itemId, string assetName, int count)
        {
            var p = LocalPlayer();
            if (p == null) return "Нет локального игрока";
            var inv = InventoryServer.Instance;
            if (inv == null) return "InventoryServer не найден";

            count = Mathf.Clamp(count, 1, AdminGrantMaxCount);
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsServer)
                return inv.AdminGiveItem(p.OwnerClientId, itemId, assetName, count);

            inv.RequestAdminGiveItemRpc(itemId, assetName ?? string.Empty, count);
            return $"Запрос серверу: ×{count} (id={itemId})";
        }

        // ==================== T-ADM-10: деньги ====================

        private bool _infiniteCreditsOn;

        public bool InfiniteCreditsEnabled => _infiniteCreditsOn;

        /// <summary>Текущий баланс: сервер — из репозитория, клиент — из последнего snapshot.</summary>
        public bool TryGetLocalCredits(out float credits)
        {
            var p = LocalPlayer();
            var world = TradeWorld.Instance;
            if (p != null && world != null && world.Repository != null)
            {
                credits = world.Repository.GetCredits(p.OwnerClientId);
                return true;
            }

            var market = MarketClientState.Instance;
            if (market != null && market.CurrentSnapshot.HasValue)
            {
                credits = market.CurrentSnapshot.Value.credits;
                return true;
            }

            var inv = InventoryClientState.Instance;
            if (inv != null && inv.CurrentSnapshot.HasValue)
            {
                credits = inv.CurrentSnapshot.Value.credits;
                return true;
            }

            credits = 0f;
            return false;
        }

        public string GetLocalCreditsText()
            => TryGetLocalCredits(out float credits) ? $"{credits:N0} CR" : "н/д";

        /// <summary>Установить точную сумму кредитов. На клиенте — RPC в MarketServer.</summary>
        public string AdminSetCredits(float amount)
        {
            var p = LocalPlayer();
            if (p == null) return "Нет локального игрока";
            var market = MarketServer.Instance;
            if (market == null) return "MarketServer не найден";

            amount = Mathf.Max(0f, amount);
            var nm = NetworkManager.Singleton;
            // Явная сумма отменяет бесконечный режим, иначе рефилл перезапишет её через секунду.
            if (_infiniteCreditsOn)
            {
                _infiniteCreditsOn = false;
                if (nm != null && nm.IsServer) market.AdminSetInfiniteCredits(p.OwnerClientId, false);
                else market.RequestAdminInfiniteCreditsRpc(false);
            }
            if (nm != null && nm.IsServer)
                return market.AdminSetCredits(p.OwnerClientId, amount)
                    ? $"Кредиты = {amount:N0} CR"
                    : "Сервер: не удалось записать кредиты";

            market.RequestAdminSetCreditsRpc(amount);
            return $"Запрос серверу: {amount:N0} CR";
        }

        /// <summary>Бесконечные деньги: сервер держит баланс на потолке после каждой покупки.</summary>
        public string SetInfiniteCredits(bool enabled)
        {
            var p = LocalPlayer();
            if (p == null) return "Нет локального игрока";
            var market = MarketServer.Instance;
            if (market == null) return "MarketServer не найден";

            _infiniteCreditsOn = enabled;
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsServer)
                market.AdminSetInfiniteCredits(p.OwnerClientId, enabled);
            else
                market.RequestAdminInfiniteCreditsRpc(enabled);

            return enabled ? "Бесконечные деньги: ВКЛ" : "Бесконечные деньги: выкл";
        }

        // ==================== T-ADM-13: характеристики (STR/DEX/INT) ====================

        /// <summary>Короткая метка стата для отчётов панели.</summary>
        public static string StatLabel(StatType stat) => stat switch
        {
            StatType.Strength     => "STR",
            StatType.Dexterity    => "DEX",
            StatType.Intelligence => "INT",
            _                     => stat.ToString(),
        };

        /// <summary>
        /// Текущие тиры локального персонажа: на сервере (host/single) — из StatsWorld,
        /// на клиенте — из последнего снапшота StatsClientState.
        /// </summary>
        public bool TryGetLocalStatTiers(out int strengthTier, out int dexterityTier, out int intelligenceTier)
        {
            strengthTier = dexterityTier = intelligenceTier = 0;

            var server = StatsServer.Instance;
            var player = LocalPlayer();
            if (server != null && player != null)
            {
                var stats = server.GetPlayerStats(player.OwnerClientId);
                strengthTier     = stats.strength.tier;
                dexterityTier    = stats.dexterity.tier;
                intelligenceTier = stats.intelligence.tier;
                return true;
            }

            var client = StatsClientState.Instance;
            if (client != null && client.CurrentStats.HasValue)
            {
                var snap = client.CurrentStats.Value;
                strengthTier     = snap.strengthTier;
                dexterityTier    = snap.dexterityTier;
                intelligenceTier = snap.intelligenceTier;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Выставить тир характеристики локальному персонажу. На сервере — сразу,
        /// на клиенте — RPC в StatsServer (тот же паттерн, что выдача предметов).
        /// </summary>
        public string AdminSetStatTier(StatType stat, int tier)
        {
            var player = LocalPlayer();
            if (player == null) return "Нет локального игрока";

            tier = Mathf.Clamp(tier, 0, StatsServer.AdminStatTierMax);
            string label = $"{StatLabel(stat)} T{tier} ({PlayerStats.StatsToFlat(tier)})";

            var server = StatsServer.Instance;
            var nm = NetworkManager.Singleton;
            if (server != null && nm != null && nm.IsServer)
            {
                return server.AdminSetStatTier(player.OwnerClientId, stat, tier)
                    ? label
                    : "Сервер: не удалось записать характеристику";
            }

            var remote = FindAnyObjectByType<StatsServer>();
            if (remote == null) return "StatsServer не найден";

            remote.AdminSetStatTierRpc((int)stat, tier);
            return $"Запрос серверу: {label}";
        }

        /// <summary>
        /// T-GT01: F12 «Открыть все рецепты крафта» — серверный unlock всех рецептов
        /// локального игрока (true) или lock только GT-рецептов (false).
        /// </summary>
        public string AdminSetAllRecipesKnown(bool unlockAll)
        {
            var player = LocalPlayer();
            if (player == null) return "Нет локального игрока";

            var server = CraftingServer.Instance;
            var nm = NetworkManager.Singleton;
            if (server != null && nm != null && nm.IsServer)
            {
                server.AdminSetAllRecipesKnown(player.OwnerClientId, unlockAll);
                return unlockAll ? "Все рецепты открыты на эту сессию (админ)" : "Админ-открытие рецептов выключено";
            }

            var remote = FindAnyObjectByType<CraftingServer>();
            if (remote == null) return "CraftingServer не найден";

            remote.AdminSetAllRecipesKnownRpc(unlockAll);
            return unlockAll ? "Запрос серверу: открыть все рецепты" : "Запрос серверу: закрыть сложные рецепты";
        }
    }
}
