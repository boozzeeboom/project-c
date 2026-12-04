#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectC.Factions;
using ProjectC.Quests;
using ProjectC.Quests.Editor;
using ProjectC.World.NpcPrimum;

namespace ProjectC.EditorTools.Npc
{
    /// <summary>
    /// T-FARM-NPC01: фермерская толпа пяти ферм PRIMUM (станция 0_0 + фермы 0_1…0_4).
    ///
    /// Движок тот же, что у города (PrimumNpcCrowdDirector + PrimumCrowdNpc + общий шаблон),
    /// но якоря — точки на навмеше каждой фермы (PrimumCrowdAnchorSampler), а каталог моделей —
    /// только фермерские жители из Assets/Generated_Models_Rigged_NPC/05_Residents_EarlyOct.
    ///
    /// Сцену не пересоздаёт: корень ставится/обновляется только в WorldScene_0_0 и сохраняется она же.
    /// </summary>
    public static class PrimumFarmCrowdBuilder
    {
        private const string ConfigPath = "Assets/_Project/Data/NPC/PrimumFarmCrowdConfig.asset";
        private const string NpcFolder = "Assets/_Project/Quests/Data/Npcs/PrimumFarmCrowd";
        private const string WorldScenePath = "Assets/_Project/Scenes/World/WorldScene_0_0.unity";
        private const string WorldRootName = "WorldRoot_0_0";
        private const string FarmsRootName = "Primum_farms";
        private const string CrowdRootName = "PRIMUM_FARM_NPC_CROWD";

        internal readonly struct FarmZoneSpec
        {
            public readonly string Id;
            public readonly string RootName;
            public readonly int Target;

            public FarmZoneSpec(string id, string rootName, int target)
            {
                Id = id;
                RootName = rootName;
                Target = target;
            }
        }

        /// <summary>Зоны = именованные корни под Primum_farms (0_2 — внутри import-враппера).</summary>
        internal static readonly FarmZoneSpec[] Zones =
        {
            new FarmZoneSpec("farm_0_0", "00_Средняя 0_0", 24),
            new FarmZoneSpec("farm_0_1", "01_Ферма Примума 0_1", 10),
            new FarmZoneSpec("farm_0_2", "02_Ферма Примума 0_2", 16),
            new FarmZoneSpec("farm_0_3", "03_Ферма Примума 0_3", 14),
            new FarmZoneSpec("farm_0_4", "04_Ферма Примума 0_4", 12)
        };

        internal static Transform FindFarm(Transform farmsRoot, string name)
        {
            var direct = farmsRoot.Find(name);
            if (direct != null) return direct;
            foreach (var child in farmsRoot.GetComponentsInChildren<Transform>(true))
                if (child.name == name) return child;
            return null;
        }

        internal static int TotalTarget
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < Zones.Length; i++) sum += Zones[i].Target;
                return sum;
            }
        }

        [MenuItem("Tools/Project C/NPC/Primum Farm Crowd/1) Build (config + definitions)", priority = 310)]
        public static void BuildMenu() => Build(true);

        public static bool Build(bool log)
        {
            EnsureFolder(NpcFolder);

            if (!PrimumCrowdBuilder.EnsureSharedAssets(false, out var template, out var female, out var male))
            {
                Debug.LogError("[PrimumFarmCrowdBuilder] Не удалось собрать общий шаблон/контроллеры толпы.");
                return false;
            }

            var models = PrimumCrowdBuilder.CollectFarmerModels();
            if (models.Count == 0)
            {
                Debug.LogError("[PrimumFarmCrowdBuilder] Не найдено фермерских моделей (Farmer*) в наборе 05_Residents.");
                return false;
            }

            int total = TotalTarget;
            var definitions = CreateDefinitions(total, models);

            var config = AssetDatabase.LoadAssetAtPath<PrimumCrowdConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<PrimumCrowdConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            config.targetCount = total;
            // Якорь фермы = 1 житель: рассев идёт точками навмеша, а не «дом на 4».
            config.maxResidentsPerHouse = 1;
            config.npcTemplate = template;
            config.animatorControllerFemale = female;
            config.animatorControllerMale = male;
            config.modelCatalog = models.ToArray();
            config.residentDefinitions = definitions.ToArray();
            config.childModelScale = 0.62f;

            // Прогулки короче городских: ферма — это палуба, а не район.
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
                Debug.Log($"[PrimumFarmCrowdBuilder] Готово: зон={Zones.Length} NPC={total} " +
                          $"моделей={models.Count} конфиг={ConfigPath}.");
            return true;
        }

        [MenuItem("Tools/Project C/NPC/Primum Farm Crowd/2) Place root in WorldScene_0_0", priority = 311)]
        public static void PlaceSceneRoot()
        {
            GameObject worldRoot = FindLoadedWorldRoot();
            if (worldRoot == null)
            {
                Debug.LogError($"[PrimumFarmCrowdBuilder] {WorldRootName} не найден — открой {WorldScenePath}.");
                return;
            }
            if (worldRoot.scene.path != WorldScenePath)
            {
                Debug.LogError($"[PrimumFarmCrowdBuilder] WorldRoot_0_0 найден в '{worldRoot.scene.path}', " +
                               $"а нужна только {WorldScenePath}. Сцена не тронута.");
                return;
            }

            var farms = worldRoot.transform.Find(FarmsRootName);
            if (farms == null)
            {
                Debug.LogError($"[PrimumFarmCrowdBuilder] В сцене нет {WorldRootName}/{FarmsRootName}.");
                return;
            }

            var config = AssetDatabase.LoadAssetAtPath<PrimumCrowdConfig>(ConfigPath);
            if (config == null)
            {
                Debug.LogError("[PrimumFarmCrowdBuilder] Нет конфига — сначала пункт 1) Build.");
                return;
            }

            var existing = worldRoot.transform.Find(CrowdRootName);
            var crowd = existing != null ? existing.gameObject : new GameObject(CrowdRootName);
            if (existing == null) crowd.transform.SetParent(worldRoot.transform, false);

            // Пивот корня — среднее пяти ферм: так его позиция осмысленна для gizmo и
            // запасной проверки достижимости камеры, пока NPC ещё не заспавнены.
            Vector3 farmMean = Vector3.zero;
            int farmCount = 0;
            for (int i = 0; i < Zones.Length; i++)
            {
                var farm = FindFarm(farms, Zones[i].RootName);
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
            zonesProperty.arraySize = Zones.Length;
            int missing = 0;
            for (int i = 0; i < Zones.Length; i++)
            {
                var farm = FindFarm(farms, Zones[i].RootName);
                if (farm == null) missing++;

                var element = zonesProperty.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("zoneId").stringValue = Zones[i].Id;
                element.FindPropertyRelative("farmRoot").objectReferenceValue = farm;
                element.FindPropertyRelative("targetCount").intValue = Zones[i].Target;
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(worldRoot.scene);
            EditorSceneManager.SaveScene(worldRoot.scene);

            Debug.Log($"[PrimumFarmCrowdBuilder] {CrowdRootName} под {WorldRootName} сохранён: " +
                      $"зон={Zones.Length}, не найдено корней={missing}, NPC={TotalTarget}.");
        }

        public static GameObject FindLoadedWorldRoot()
        {
            for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            {
                var scene = EditorSceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                var roots = scene.GetRootGameObjects();
                for (int r = 0; r < roots.Length; r++)
                    if (roots[r] != null && roots[r].name == WorldRootName) return roots[r];
            }
            return null;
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

        private static List<NpcDefinition> CreateDefinitions(int count, List<GameObject> models)
        {
            var result = new List<NpcDefinition>(count);
            var usedNames = new HashSet<string>();

            var existing = new Dictionary<string, NpcDefinition>();
            foreach (var guid in AssetDatabase.FindAssets("t:NpcDefinition", new[] { NpcFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var def = AssetDatabase.LoadAssetAtPath<NpcDefinition>(path);
                if (def != null && !string.IsNullOrEmpty(def.npcId)) existing[def.npcId] = def;
            }

            int index = 0;
            for (int z = 0; z < Zones.Length; z++)
            {
                var zone = Zones[z];
                for (int i = 0; i < zone.Target; i++, index++)
                {
                    string npcId = $"primum_{zone.Id}_{i + 1:D3}";
                    var model = models[index % models.Count];
                    var gender = PrimumCrowdBuilder.ResolveModelGender(model);
                    string fullName = PrimumCrowdBuilder.MakeUniqueName(index + 5000, usedNames, gender);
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

        /// <summary>
        /// Переписать имена существующих фермерских определений под модель каждого NPC.
        /// Количество определений и сцена не меняются; GUID ассетов сохраняются.
        /// </summary>
        internal static void RefreshNames()
        {
            var config = AssetDatabase.LoadAssetAtPath<PrimumCrowdConfig>(ConfigPath);
            if (config == null)
            {
                Debug.LogError("[PrimumFarmCrowdBuilder] Нет конфига " + ConfigPath + " — сначала пункт 1) Build.");
                return;
            }

            var models = config.modelCatalog;
            if (models == null || models.Length == 0)
            {
                Debug.LogError("[PrimumFarmCrowdBuilder] В конфиге нет каталога моделей — имена не обновлены.");
                return;
            }

            var used = new HashSet<string>();
            int changed = 0;
            int badGender = 0;
            var defs = config.residentDefinitions;
            for (int i = 0; i < defs.Length; i++)
            {
                var def = defs[i];
                if (def == null) continue;

                var gender = PrimumCrowdBuilder.ResolveModelGender(models[i % models.Length]);
                string fullName = PrimumCrowdBuilder.MakeUniqueName(i + 5000, used, gender);
                if (def.displayName != fullName)
                {
                    def.displayName = fullName;
                    changed++;
                }

                if (!PrimumCrowdBuilder.NameMatchesGender(def.displayName, gender)) badGender++;
                def.greetingText = BuildGreeting(i, def.displayName);
                EditorUtility.SetDirty(def);
            }

            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PrimumFarmCrowdBuilder] Имена ферм обновлены: {defs.Length} NPC, изменено={changed}, " +
                      $"несоответствий полу={badGender}.");
        }

        private static string BuildGreeting(int index, string fullName)
        {
            string hello = index % 3 == 0 ? "Доброго дня." : (index % 3 == 1 ? "Здравствуй, путник." : "О, живой человек.");
            string observation = FarmObservations[index % FarmObservations.Length];
            string personal = string.Format(FarmPersonalNotes[(index * 5) % FarmPersonalNotes.Length], fullName);
            return string.Format(FarmGreeting, hello, observation, personal);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
