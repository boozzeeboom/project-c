#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using ProjectC.Factions;
using ProjectC.Quests;
using ProjectC.Quests.Editor;
using ProjectC.World.NpcPrimum;
using ProjectC.EditorTools.HimalayaEast;

namespace ProjectC.EditorTools.Npc
{
    /// <summary>
    /// T-HIMALAYA01 этап 3: жители генеративных ферм одной глобальной толпой
    /// GENERATED_FARM_CROWD (по типу ручной PRIMUM_FARM_NPC_CROWD).
    ///
    /// T-HIMALAYA01 (этап 3.1): определения каждой зоны дополнительно записываются в саму зону
    /// директора сцены (FarmCrowdZone.residentDefinitions) — житель фермы получает определение
    /// своей фермы (поиск по ферме для квестов). Пол имени считается по локальному кругу моделей
    /// зоны со смещением FarmZoneModelOffset — тому же, что использует рантайм.
    ///
    /// Зоны = фермы HimalayaEast_Generated из раскладки HimalayaEastBuilder; target —
    /// формула FarmGenerator.BuildCrowd (clamp(4 + 2*дома, 8, 24)). Свой конфиг и свои
    /// NpcDefinition (уникальные имена). Встроенные по-префабные директоры
    /// PRIMUM_FARM_NPC_CROWD на общем ручном конфиге отключаются в сценовых инстансах
    /// (иначе двойной спавн); префабы не трогаем. Якоря точек не хранятся: директор
    /// снимает их в рантайме с запечённого навмеша (PrimumCrowdAnchorSampler), аудит
    /// пункта 3 проверяет счётчики в редакторе через AddNavMeshData.
    /// </summary>
    public static class GeneratedFarmCrowdBuilder
    {
        private const string ConfigPath = "Assets/_Project/Data/NPC/GeneratedFarmCrowdConfig.asset";
        private const string NpcFolder = "Assets/_Project/Quests/Data/Npcs/GeneratedFarmCrowd";
        private const string WorldScenePath = "Assets/_Project/Scenes/World/WorldScene_0_0.unity";
        private const string WorldRootName = "WorldRoot_0_0";
        private const string FarmsContainerName = "HimalayaEast_Generated";
        private const string CrowdRootName = "GENERATED_FARM_CROWD";
        private const string EmbeddedCrowdName = "PRIMUM_FARM_NPC_CROWD";

        internal sealed class GeneratedFarmZoneSpec
        {
            public readonly string Id;       // namespaceId, напр. Himalaya_1_0
            public readonly string Code;     // код фермы, напр. 1-0
            public readonly int Target;

            public GeneratedFarmZoneSpec(string id, string code, int target)
            {
                Id = id;
                Code = code;
                Target = target;
            }
        }

        /// <summary>Зоны из раскладки: якоря (ферма+target) заданы здесь, в скрипте.</summary>
        internal static List<GeneratedFarmZoneSpec> BuildSpecs()
        {
            var specs = new List<GeneratedFarmZoneSpec>();
            foreach (var site in HimalayaEastBuilder.BuildLayout().Sites)
            {
                int target = Mathf.Clamp(4 + 2 * site.Houses, 8, 24);
                specs.Add(new GeneratedFarmZoneSpec(site.NamespaceId, site.Code, target));
            }
            return specs;
        }

        internal static int TotalTargetOf(List<GeneratedFarmZoneSpec> specs)
        {
            int sum = 0;
            for (int i = 0; i < specs.Count; i++) sum += specs[i].Target;
            return sum;
        }

        [MenuItem("Tools/Project C/NPC/Generated Farm Crowd/1) Build (config + definitions)", priority = 320)]
        public static void BuildMenu() => Build(true);

        public static bool Build(bool log)
        {
            EnsureFolder(NpcFolder);

            if (!PrimumCrowdBuilder.EnsureSharedAssets(false, out var template, out var female, out var male))
            {
                Debug.LogError("[GeneratedFarmCrowdBuilder] Не удалось собрать общий шаблон/контроллеры толпы.");
                return false;
            }

            var models = PrimumCrowdBuilder.CollectFarmerModels();
            if (models.Count == 0)
            {
                Debug.LogError("[GeneratedFarmCrowdBuilder] Не найдено фермерских моделей (Farmer*) в наборе 05_Residents.");
                return false;
            }

            var specs = BuildSpecs();
            int total = TotalTargetOf(specs);
            var definitions = CreateDefinitions(specs, models);

            var config = AssetDatabase.LoadAssetAtPath<PrimumCrowdConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<PrimumCrowdConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            config.targetCount = total;
            config.maxResidentsPerHouse = 1;
            config.npcTemplate = template;
            config.animatorControllerFemale = female;
            config.animatorControllerMale = male;
            config.modelCatalog = models.ToArray();
            config.residentDefinitions = definitions.ToArray();
            config.childModelScale = 0.62f;

            // Значения — как у ручной фермерской толпы (PrimumFarmCrowdBuilder.Build).
            config.walkSpeedMin = 0.6f;
            config.walkSpeedMax = 1.2f;
            config.wanderRadiusNear = 18f;
            config.wanderRadiusFar = 35f;
            config.farWanderChance = 0.2f;
            config.minRadiusFromHome = 3f;
            config.idleMinSeconds = 1.5f;
            config.idleMaxSeconds = 6f;
            config.nameplateRadius = 26f;
            config.visualRadius = 350f;
            config.animatorRadius = 90f;
            config.disableAvoidance = false;

            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            QuestDatabaseAutoDiscover.Rescan();

            if (log)
                Debug.Log($"[GeneratedFarmCrowdBuilder] Готово: зон={specs.Count} NPC={total} " +
                          $"моделей={models.Count} конфиг={ConfigPath}.");
            return true;
        }

        [MenuItem("Tools/Project C/NPC/Generated Farm Crowd/2) Place root + disable embedded", priority = 321)]
        public static void PlaceSceneRoot()
        {
            GameObject worldRoot = PrimumFarmCrowdBuilder.FindLoadedWorldRoot();
            if (worldRoot == null)
            {
                Debug.LogError($"[GeneratedFarmCrowdBuilder] {WorldRootName} не найден — открой {WorldScenePath}.");
                return;
            }
            if (worldRoot.scene.path != WorldScenePath)
            {
                Debug.LogError($"[GeneratedFarmCrowdBuilder] WorldRoot_0_0 найден в '{worldRoot.scene.path}', " +
                               $"а нужна только {WorldScenePath}. Сцена не тронута.");
                return;
            }

            var container = worldRoot.transform.Find(FarmsContainerName);
            if (container == null)
            {
                Debug.LogError($"[GeneratedFarmCrowdBuilder] В сцене нет {WorldRootName}/{FarmsContainerName}.");
                return;
            }

            var config = AssetDatabase.LoadAssetAtPath<PrimumCrowdConfig>(ConfigPath);
            if (config == null)
            {
                Debug.LogError("[GeneratedFarmCrowdBuilder] Нет конфига — сначала пункт 1) Build.");
                return;
            }

            var specs = BuildSpecs();

            var existing = worldRoot.transform.Find(CrowdRootName);
            var crowd = existing != null ? existing.gameObject : new GameObject(CrowdRootName);
            if (existing == null) crowd.transform.SetParent(worldRoot.transform, false);

            // Пивот корня — среднее ферм (как у ручной толпы).
            Vector3 farmMean = Vector3.zero;
            int farmCount = 0;
            for (int i = 0; i < specs.Count; i++)
            {
                var farm = container.Find("Farm_" + specs[i].Code.Replace("-", "_"));
                if (farm == null) continue;
                farmMean += worldRoot.transform.InverseTransformPoint(farm.position);
                farmCount++;
            }
            crowd.transform.localPosition = farmCount > 0 ? farmMean / farmCount : Vector3.zero;
            crowd.transform.localRotation = Quaternion.identity;
            crowd.transform.localScale = Vector3.one;

            var director = crowd.GetComponent<PrimumNpcCrowdDirector>();
            if (director == null) director = crowd.AddComponent<PrimumNpcCrowdDirector>();

            var so = new SerializedObject(director);
            so.FindProperty("config").objectReferenceValue = config;
            so.FindProperty("zoneKind").enumValueIndex = (int)PrimumNpcCrowdDirector.CrowdZoneKind.Farm;
            so.FindProperty("spawnOnStart").boolValue = true;
            so.FindProperty("logStats").boolValue = true;

            var zonesProperty = so.FindProperty("farmZones");
            zonesProperty.arraySize = specs.Count;
            int missing = 0;
            int zoneDefMismatch = 0;
            for (int i = 0; i < specs.Count; i++)
            {
                var farm = container.Find("Farm_" + specs[i].Code.Replace("-", "_"));
                if (farm == null) missing++;

                // T-HIMALAYA01 (этап 3.1): блок определений этой зоны из конфига (по префиксу npcId) —
                // рантайм раздаёт его только телам этой фермы.
                var block = ZoneDefinitionsOf(config, specs[i].Id);
                if (block.Count != specs[i].Target)
                {
                    zoneDefMismatch++;
                    Debug.LogWarning($"[GeneratedFarmCrowdBuilder] зона {specs[i].Code} ({specs[i].Id}): " +
                                     $"определений в конфиге {block.Count}, цель {specs[i].Target} — сначала пункт 1) Build.");
                }

                var element = zonesProperty.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("zoneId").stringValue = specs[i].Id;
                element.FindPropertyRelative("farmRoot").objectReferenceValue = farm;
                element.FindPropertyRelative("targetCount").intValue = specs[i].Target;
                var defsProperty = element.FindPropertyRelative("residentDefinitions");
                defsProperty.arraySize = block.Count;
                for (int j = 0; j < block.Count; j++)
                    defsProperty.GetArrayElementAtIndex(j).objectReferenceValue = block[j];
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            // Встроенные директоры префабов — выключить в инстансах сцены (иначе двойной спавн
            // на общем ручном конфиге). Срабатывает как override инстанса; префаб не трогаем.
            int disabledEmbedded = 0;
            for (int i = 0; i < specs.Count; i++)
            {
                var farm = container.Find("Farm_" + specs[i].Code.Replace("-", "_"));
                if (farm == null) continue;
                var embGo = farm.Find(EmbeddedCrowdName);
                var emb = embGo != null ? embGo.GetComponent<PrimumNpcCrowdDirector>() : null;
                if (emb != null && emb.enabled)
                {
                    emb.enabled = false;
                    disabledEmbedded++;
                }
            }

            EditorSceneManager.MarkSceneDirty(worldRoot.scene);
            EditorSceneManager.SaveScene(worldRoot.scene);

            Debug.Log($"[GeneratedFarmCrowdBuilder] {CrowdRootName} под {WorldRootName} сохранён: " +
                      $"зон={specs.Count}, не найдено корней={missing}, NPC={TotalTargetOf(specs)}, " +
                      $"зон с неполным набором определений={zoneDefMismatch}, " +
                      $"выключено встроенных директоров={disabledEmbedded}.");
        }

        /// <summary>Блок определений зоны из конфига по префиксу npcId (generated_&lt;zoneId&gt;_NNN), по порядку.</summary>
        private static List<NpcDefinition> ZoneDefinitionsOf(PrimumCrowdConfig config, string zoneId)
        {
            var result = new List<NpcDefinition>();
            if (config == null || config.residentDefinitions == null) return result;
            string prefix = "generated_" + zoneId.ToLowerInvariant() + "_";
            foreach (var def in config.residentDefinitions)
            {
                if (def != null && !string.IsNullOrEmpty(def.npcId) &&
                    def.npcId.StartsWith(prefix, System.StringComparison.Ordinal))
                    result.Add(def);
            }
            result.Sort((a, b) => string.CompareOrdinal(a.npcId, b.npcId));
            return result;
        }

        [MenuItem("Tools/Project C/NPC/Generated Farm Crowd/3) Audit anchors + zone definitions (no Play Mode)", priority = 322)]
        public static void AuditAnchorsMenu()
        {
            Debug.Log(AuditAnchors());
        }

        /// <summary>Проверка без Play Mode: регистрирует запечённый навмеш каждой фермы и считает
        /// якоря сэмплером директора (тот же сид от zoneId). Данные после проверки снимаются.
        /// Плюс аудит привязки определений к зонам (AuditZoneDefinitions).</summary>
        public static string AuditAnchors()
        {
            var sb = new StringBuilder();
            var worldRoot = PrimumFarmCrowdBuilder.FindLoadedWorldRoot();
            if (worldRoot == null) return "[GeneratedFarmCrowd] WorldRoot_0_0 не найден — открой WorldScene_0_0.";
            var container = worldRoot.transform.Find(FarmsContainerName);
            if (container == null) return "[GeneratedFarmCrowd] нет контейнера ферм.";

            var crowd = worldRoot.transform.Find(CrowdRootName);
            sb.AppendLine($"[GeneratedFarmCrowd] корень в сцене: {(crowd != null ? "OK" : "НЕТ (пункт 2)")}");
            PrimumNpcCrowdDirector director = null;
            if (crowd != null)
            {
                director = crowd.GetComponent<PrimumNpcCrowdDirector>();
                sb.AppendLine($"[scene] director={(director != null ? "OK" : "НЕТ")} zone={(director != null ? director.Zone.ToString() : "-")} " +
                              $"config={(director != null && director.Config != null ? director.Config.name : "NULL")} target={(director != null ? director.TargetCount.ToString() : "0")}");
            }

            var specs = BuildSpecs();
            var anchors = new List<Vector3>();
            int totalFound = 0, totalTarget = 0, problems = 0;
            var problemLines = new List<string>();
            foreach (var spec in specs)
            {
                var farm = container.Find("Farm_" + spec.Code.Replace("-", "_"));
                if (farm == null) { problemLines.Add($"  {spec.Code}: ферма НЕ НАЙДЕНА"); problems++; continue; }
                var frame = farm.Find("GeneratedFarmNavFrame_" + spec.Code.Replace("-", "_"));
                var surface = frame != null ? frame.GetComponent<Unity.AI.Navigation.NavMeshSurface>() : null;
                if (surface == null || surface.navMeshData == null)
                {
                    problemLines.Add($"  {spec.Code}: нет фрейма навмеша с данными");
                    problems++;
                    continue;
                }

                var inst = NavMesh.AddNavMeshData(surface.navMeshData, surface.transform.position, surface.transform.rotation);
                int seed = StableHash(spec.Id) ^ 0x5F356495;
                int found = PrimumCrowdAnchorSampler.SampleFarmAnchors(farm, spec.Target, seed, anchors);
                NavMesh.RemoveNavMeshData(inst);

                totalFound += found;
                totalTarget += spec.Target;
                if (found < spec.Target)
                {
                    problemLines.Add($"  {spec.Code} ({spec.Id}): якорей {found}/{spec.Target}");
                    problems++;
                }
            }
            sb.AppendLine($"[anchors] total={totalFound}/{totalTarget} (цель — по зонам в сцене; сумма зон конфига={TotalTargetOf(specs)})");
            sb.AppendLine(AuditZoneDefinitions(director, specs, problemLines, ref problems));
            if (problemLines.Count > 0)
            {
                sb.AppendLine($"[problems] ферм с недобором/без навмеша/без привязки определений: {problems}");
                foreach (var l in problemLines) sb.AppendLine(l);
            }
            else
            {
                sb.AppendLine("[problems] нет — все зоны дают полный target якорей.");
            }
            return sb.ToString();
        }

        /// <summary>
        /// T-HIMALAYA01 (этап 3.1): каждая зона сцены обязана нести ровно свой блок определений
        /// (префикс npcId, без дублей между зонами), а локальная раздача директора (та же пара
        /// NextModel/PickDefinition, что в SpawnRoutine) обязана отдать каждое определение зоны
        /// ровно один раз и совпадающим с моделью полом. Проблемы дописываются в общий список.
        /// </summary>
        private static string AuditZoneDefinitions(
            PrimumNpcCrowdDirector director, List<GeneratedFarmZoneSpec> specs,
            List<string> problemLines, ref int problems)
        {
            if (director == null)
            {
                problems++;
                return "[zone-defs] директор в сцене не найден — сначала пункт 2).";
            }

            var zones = director.FarmZones;
            if (zones == null || zones.Length == 0)
            {
                problems++;
                return "[zone-defs] farmZones пуст.";
            }

            var catalog = director.Config != null ? director.Config.modelCatalog : null;
            var specById = new Dictionary<string, GeneratedFarmZoneSpec>();
            foreach (var spec in specs) specById[spec.Id] = spec;

            var seenDefs = new HashSet<NpcDefinition>();
            var seenIds = new HashSet<string>();
            int boundZones = 0;
            int checkedDefs = 0;

            foreach (var zone in zones)
            {
                if (zone == null) continue;
                string zoneId = !string.IsNullOrEmpty(zone.zoneId)
                    ? zone.zoneId
                    : (zone.farmRoot != null ? zone.farmRoot.name : string.Empty);
                var defs = zone.residentDefinitions;
                if (defs == null || defs.Length == 0)
                {
                    problemLines.Add($"  {zoneId}: нет набора определений в зоне (глобальный пул) — пункт 2)");
                    problems++;
                    continue;
                }
                boundZones++;

                int expected = specById.TryGetValue(zoneId, out var spec) ? spec.Target : zone.targetCount;
                if (defs.Length != expected)
                {
                    problemLines.Add($"  {zoneId}: определений {defs.Length}, ожидалось {expected}");
                    problems++;
                }

                string prefix = "generated_" + zoneId.ToLowerInvariant() + "_";
                int prefixBad = 0;
                foreach (var def in defs)
                {
                    if (def == null)
                    {
                        problemLines.Add($"  {zoneId}: null в наборе определений");
                        problems++;
                        continue;
                    }
                    if (!seenDefs.Add(def))
                    {
                        problemLines.Add($"  {zoneId}: определение {def.npcId} встречается повторно (межзонный дубль)");
                        problems++;
                    }
                    if (!string.IsNullOrEmpty(def.npcId) && !seenIds.Add(def.npcId))
                    {
                        problemLines.Add($"  {zoneId}: npcId {def.npcId} дублируется");
                        problems++;
                    }
                    if (string.IsNullOrEmpty(def.npcId) ||
                        !def.npcId.StartsWith(prefix, System.StringComparison.Ordinal))
                        prefixBad++;
                }
                if (prefixBad > 0)
                {
                    problemLines.Add($"  {zoneId}: определений с чужим префиксом npcId: {prefixBad}");
                    problems++;
                }

                // Симуляция локальной раздачи директора на target тел зоны.
                var binding = PrimumNpcCrowdDirector.BuildFarmZoneBinding(defs, catalog, zoneId);
                var seenInZone = new HashSet<NpcDefinition>();
                int genderMismatch = 0;
                int bodies = Mathf.Max(1, zone.targetCount);
                for (int local = 0; local < bodies; local++)
                {
                    var model = binding.NextModel(catalog);
                    var def = binding.PickDefinition(model);
                    if (def == null)
                    {
                        problemLines.Add($"  {zoneId}: локальная раздача вернула null на теле {local}");
                        problems++;
                        break;
                    }
                    if (local >= defs.Length) continue;
                    if (!seenInZone.Add(def))
                    {
                        problemLines.Add($"  {zoneId}: тело {local} повторно получило {def.npcId}");
                        problems++;
                    }
                    int defIndex = System.Array.IndexOf(defs, def);
                    if (catalog != null && catalog.Length > 0 && defIndex >= 0)
                    {
                        var intended = catalog[(binding.ModelOffset + defIndex) % catalog.Length];
                        if (PrimumNpcModelGenderUtil.Resolve(model) !=
                            PrimumNpcModelGenderUtil.Resolve(intended))
                            genderMismatch++;
                    }
                }
                if (genderMismatch > 0)
                {
                    problemLines.Add($"  {zoneId}: полов модели/определения не совпало: {genderMismatch} — перегенерируй определения (пункт 1)");
                    problems++;
                }

                checkedDefs += defs.Length;
            }

            return $"[zone-defs] зон с набором: {boundZones}/{zones.Length}, " +
                   $"определений проверено: {checkedDefs}/{TotalTargetOf(specs)}";
        }

        // ---------------------------------------------------------------- личности

        private static readonly string[] FarmObservations =
        {
            "Поле не ждёт — то дождь, то ветер.",
            "Урожай считаем мешками, а мешки — спиной.",
            "Скот утром громче, чем рынок в полдень.",
            "Здесь каждый знает, чья это грядка.",
            "Если устал — сядь на бортик, только не на грядку.",
            "Ветер с плато сушит бельё быстрее печи.",
            "У нас тихо, пока не начнётся уборка.",
            "Вода в бочке дороже, чем кажется.",
            "Дорогу до станции знаю по каждому камню.",
            "Руки в мозолях — значит день был не зря."
        };

        private const string FarmGreeting = "{0} {1} {2}";

        private static readonly string[] FarmPersonalNotes =
        {
            "Я {0}, живу вон там, за складом.",
            "Меня зовут {0} — спроси любого у станции.",
            "Я {0}. Если ищешь работу, приходи на закате.",
            "{0}. Да, вся семья здесь, на этой ферме.",
            "Зови меня {0}. Я редко уезжаю со станции.",
            "Я {0}, и это моё поле — не топчи.",
            "Меня зовут {0}. Заходи, если что починить.",
            "{0}. Здесь все свои, чужих почти не бывает."
        };

        private static List<NpcDefinition> CreateDefinitions(List<GeneratedFarmZoneSpec> specs, List<GameObject> models)
        {
            var result = new List<NpcDefinition>();
            var usedNames = SeedUsedNames();

            var existing = new Dictionary<string, NpcDefinition>();
            foreach (var guid in AssetDatabase.FindAssets("t:NpcDefinition", new[] { NpcFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var def = AssetDatabase.LoadAssetAtPath<NpcDefinition>(path);
                if (def != null && !string.IsNullOrEmpty(def.npcId)) existing[def.npcId] = def;
            }

            int index = 0;
            for (int z = 0; z < specs.Count; z++)
            {
                var zone = specs[z];
                // Пол имени — по локальному кругу моделей зоны (не по глобальному индексу):
                // рантайм раздаёт модели зоны с тем же смещением от zoneId.
                int modelOffset = PrimumNpcCrowdDirector.FarmZoneModelOffset(zone.Id, models.Count);
                for (int i = 0; i < zone.Target; i++, index++)
                {
                    string npcId = $"generated_{zone.Id.ToLowerInvariant()}_{i + 1:D3}";
                    var model = models[(modelOffset + i) % models.Count];
                    var gender = PrimumCrowdBuilder.ResolveModelGender(model);
                    string fullName = PrimumCrowdBuilder.MakeUniqueName(index + 9000, usedNames, gender);
                    string greeting = BuildGreeting(index, fullName);

                    if (!existing.TryGetValue(npcId, out var def) || def == null)
                    {
                        def = ScriptableObject.CreateInstance<NpcDefinition>();
                        AssetDatabase.CreateAsset(def, $"{NpcFolder}/{npcId}.asset");
                    }

                    def.npcId = npcId;
                    def.displayName = fullName;
                    def.faction = FactionId.Neutral;
                    def.factionRef = null;
                    def.services = NpcService.None;
                    def.interactionRadius = 3f;
                    def.showGreeting = true;
                    def.greetingText = greeting;
                    def.animatorTriggerPrefix = string.Empty;
                    def.defaultDialogTree = null;
                    def.prefab = null;
                    EditorUtility.SetDirty(def);
                    result.Add(def);
                }
            }

            AssetDatabase.SaveAssets();
            return result;
        }

        /// <summary>Имена, уже занятые городским и ручным фермерским конфигами, — чтобы новые
        /// жители не дублировали тезок по миру (ассеты определений при этом свои).</summary>
        private static HashSet<string> SeedUsedNames()
        {
            var used = new HashSet<string>();
            foreach (string path in new[]
            {
                "Assets/_Project/Data/NPC/PrimumCrowdConfig.asset",
                "Assets/_Project/Data/NPC/PrimumFarmCrowdConfig.asset"
            })
            {
                var cfg = AssetDatabase.LoadAssetAtPath<PrimumCrowdConfig>(path);
                if (cfg == null || cfg.residentDefinitions == null) continue;
                for (int i = 0; i < cfg.residentDefinitions.Length; i++)
                {
                    var def = cfg.residentDefinitions[i];
                    if (def != null && !string.IsNullOrEmpty(def.displayName)) used.Add(def.displayName);
                }
            }
            return used;
        }

        private static string BuildGreeting(int index, string fullName)
        {
            string hello = index % 3 == 0 ? "Доброго дня." : (index % 3 == 1 ? "Здравствуй, путник." : "О, живой человек.");
            string observation = FarmObservations[index % FarmObservations.Length];
            string personal = string.Format(FarmPersonalNotes[(index * 5) % FarmPersonalNotes.Length], fullName);
            return string.Format(FarmGreeting, hello, observation, personal);
        }

        private static int StableHash(string value)
        {
            int hash = 17;
            for (int i = 0; i < value.Length; i++) hash = hash * 31 + value[i];
            return hash & 0x7FFFFFFF;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;
            EnsureFolder(parent);
            if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
