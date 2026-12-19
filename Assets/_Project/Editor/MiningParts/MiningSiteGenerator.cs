#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.Ship;
using ProjectC.World.Mining;
using ProjectC.World.VoxelMine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectC.EditorTools.MiningParts
{
    /// <summary>
    /// T-MINE-GEN01/T-MINE-GEN02: генератор случайных майнинг-шахт из подпрефабов.
    ///
    /// Собирает префаб MINE_SITE_&lt;seed&gt; во временной preview-сцене (рабочие сцены
    /// не трогаются), поэтому префаб детерминирован по сиду и пересобирается поверх
    /// старого. Новая шахта — вертикальный ствол «поверхность → грот»:
    ///   • верхняя площадка на уровне земли (y = 0), кабина стартует сверху;
    ///   • ствол вниз на произвольную глубину ShaftDepth (по умолчанию 150 м), без
    ///     промежуточных этажей — только две остановки: поверхность и грот;
    ///   • внизу — закрытая комната-грот с пропсами, светом и якорем портала;
    ///   • тоннели/дом/двор — как раньше, но с учётом масштаба моделей ×1.07.
    /// </summary>
    public static class MiningSiteGenerator
    {
        public const string PrefabDir = "Assets/_Project/Prefabs/Mining_parts";
        public const string OutputDir = PrefabDir + "/Generated";

        private const int StructureLayer = 8; // PRIMUM
        private const int DoorLayer = 10;     // PRIMUM_DOORS
        private const int SolidMask = (1 << StructureLayer) | (1 << DoorLayer);

        private const float Scale = MiningPartsPrefabBuilder.ModelScale;
        private const float SegmentLength = 4f * Scale;
        private const float ShaftStep = 4f * Scale;
        private const float YardRadius = 9f * Scale;
        private const float HouseRadius = 11.5f * Scale;
        private const float RailStart = 1.3f * Scale;
        private const float RailEndMargin = 1.8f * Scale;
        private const float PropSideOffset = 1.35f * Scale;
        private const float PropSpacing = 1.7f * Scale;
        private const float PlayerRadius = 0.30f;
        private const float PlayerHeight = 1.80f;
        private const float PlayerCenterY = 0.90f;
        private const float PlayerStepOffset = 0.30f;
        private const float PlayerSkinWidth = 0.08f;
        private const float WalkStep = 0.06f;
        private const float WalkDown = 0.05f;

        private static readonly Vector3[] CardinalDirs =
        {
            Vector3.right, Vector3.forward, Vector3.left, Vector3.back,
        };

        private static readonly string[] CardinalNames = { "E", "N", "W", "S" };

        private static readonly Vector3[] DiagonalDirs =
        {
            new Vector3(1f, 0f, 1f).normalized,
            new Vector3(-1f, 0f, 1f).normalized,
            new Vector3(-1f, 0f, -1f).normalized,
            new Vector3(1f, 0f, -1f).normalized,
        };

        private static readonly string[] PropPrefabs =
        {
            "PM_MINE_PROP_BARREL", "PM_MINE_PROP_CRATE", "PM_MINE_PROP_CHEST",
        };

        // ---------------------------------------------------------------- settings

        [Serializable]
        public sealed class Settings
        {
            [Tooltip("Сид: одинаковый сид даёт один и тот же сайт.")]
            public int Seed = 20261207;

            [Tooltip("Сколько тоннелей от двора (стороны света не повторяются).")]
            [Range(1, 3)] public int TunnelCount = 2;

            [Range(2, 8)] public int MinSegments = 2;
            [Range(2, 8)] public int MaxSegments = 4;

            [Tooltip("Глубина шахты от поверхности до грота, м. Промежуточных этажей нет.")]
            [Range(10f, 300f)] public float ShaftDepth = 150f;

            [Tooltip("Пропсов на тоннель (у стен, вне колеи).")]
            [Range(0, 3)] public int PropsPerTunnel = 1;

            [Tooltip("Пропсов во дворе.")]
            [Range(0, 14)] public int YardProps = 6;

            public bool BuildHouse = true;
            public bool BuildShaft = true;

            public void Sanitize()
            {
                TunnelCount = Mathf.Clamp(TunnelCount, 1, 3);
                MinSegments = Mathf.Clamp(MinSegments, 2, 8);
                MaxSegments = Mathf.Clamp(MaxSegments, MinSegments, 8);
                ShaftDepth = Mathf.Clamp(ShaftDepth, 10f, 300f);
                PropsPerTunnel = Mathf.Clamp(PropsPerTunnel, 0, 3);
                YardProps = Mathf.Clamp(YardProps, 0, 14);
            }
        }

        private struct KeepOut
        {
            public Vector3 Center;
            public float Radius;
        }

        private struct ModuleBox
        {
            public string Name;
            public Bounds Bounds;
        }

        private sealed class DeepShaftBuild
        {
            public GameObject Root;
            public MiningElevatorShaft Shaft;
            public MiningElevatorCar Car;
            public Transform SurfaceLanding;
            public Transform GrottoLanding;
            public Transform Grotto;
            public Transform PortalAnchor;
            public float Depth;
            public float Step;
        }

        // ---------------------------------------------------------------- menu

        [MenuItem("ProjectC/World/Mining Parts/3. Random Mining Site Generator", false, 432)]
        public static void OpenWindow()
        {
            MiningSiteGeneratorWindow.Open();
        }

        [MenuItem("ProjectC/World/Mining Parts/3a. Generate Site With Random Seed", false, 433)]
        public static void GenerateRandomSeed()
        {
            var settings = new Settings { Seed = UnityEngine.Random.Range(100000, 999999) };
            string report = Generate(settings, out GameObject prefab);
            if (prefab != null)
            {
                Selection.activeObject = prefab;
                EditorGUIUtility.PingObject(prefab);
            }

            Debug.Log("[MiningSite] " + report);
        }

        [MenuItem("ProjectC/World/Mining Parts/3b. Regenerate Existing Sites", false, 434)]
        public static void RegenerateExistingSites()
        {
            EnsureFolder(OutputDir);
            var problems = new List<string>();
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { OutputDir });
            int rebuilt = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string fileName = Path.GetFileNameWithoutExtension(path);
                if (!fileName.StartsWith("MINE_SITE_", StringComparison.Ordinal)) continue;
                if (!int.TryParse(fileName.Substring("MINE_SITE_".Length), out int seed))
                {
                    problems.Add("Пропущен (не число в имени): " + fileName);
                    continue;
                }

                var settings = new Settings { Seed = seed };
                string report = Generate(settings, out GameObject prefab);
                if (prefab != null)
                {
                    rebuilt++;
                    problems.Add("[ok] пересобран " + prefab.name);
                }
                else
                {
                    problems.Add("Не пересобран " + fileName + ": " + report);
                }
            }

            if (guids.Length == 0) problems.Add("нет сгенерированных сайтов в " + OutputDir);
            Report(problems, "Пересобрано существующих сайтов: " + rebuilt + "/" + guids.Length + ".");
        }

        [MenuItem("ProjectC/World/Mining Parts/4. Validate Generated Sites", false, 435)]
        public static void ValidateAllGenerated()
        {
            EnsureFolder(OutputDir);
            var problems = new List<string>();
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { OutputDir });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;
                ValidateSite(prefab, problems);
            }

            if (guids.Length == 0) problems.Add("нет сгенерированных сайтов в " + OutputDir);
            Report(problems, "Проверка сгенерированных сайтов завершена (" + guids.Length + ").");
        }

        // ---------------------------------------------------------------- generate

        public static string Generate(Settings settings, out GameObject savedPrefab)
        {
            savedPrefab = null;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[MiningSite] Остановите Play Mode перед генерацией сайта.");
                return "Play Mode: генерация отменена.";
            }

            settings.Sanitize();
            var rng = new System.Random(settings.Seed);
            var problems = new List<string>();

            int shaftSlot = settings.BuildShaft ? rng.Next(0, CardinalDirs.Length) : -1;
            var freeSlots = new List<int>(4);
            for (int i = 0; i < CardinalDirs.Length; i++)
                if (i != shaftSlot) freeSlots.Add(i);
            Shuffle(freeSlots, rng);

            int tunnelsWanted = Mathf.Min(settings.TunnelCount, freeSlots.Count);
            var tunnelSlots = new List<int>(tunnelsWanted);
            for (int i = 0; i < tunnelsWanted; i++) tunnelSlots.Add(freeSlots[i]);

            Scene preview = EditorSceneManager.NewPreviewScene();
            var root = new GameObject("MINE_SITE_" + settings.Seed);
            root.layer = StructureLayer;
            EditorSceneManager.MoveGameObjectToScene(root, preview);

            string prefabPath = OutputDir + "/" + root.name + ".prefab";
            var keepOut = new List<KeepOut>();
            var modules = new List<ModuleBox>();
            var rails = new List<MiningRailPath>();
            var mouths = new List<Transform>();
            var tunnelInfos = new List<MiningSiteInfo.TunnelInfo>();
            var yardPropPoints = new List<Vector3>();
            var shaftBuild = new DeepShaftBuild();

            try
            {
                var yard = new GameObject("Yard");
                yard.layer = StructureLayer;
                yard.transform.SetParent(root.transform, false);

                var tunnelsGroup = CreateGroup("Tunnels", root.transform);
                var propsGroup = CreateGroup("YardProps", root.transform);

                foreach (int slot in tunnelSlots)
                {
                    BuildTunnel(slot, settings, rng, tunnelsGroup, rails, mouths, tunnelInfos,
                        keepOut, modules, problems);
                }

                if (settings.BuildShaft)
                {
                    shaftBuild = BuildDeepShaft(shaftSlot, settings, root.transform, keepOut, modules, problems);
                }

                if (settings.BuildHouse)
                {
                    Vector3 dir = DiagonalDirs[rng.Next(0, DiagonalDirs.Length)];
                    var houseGo = InstantiatePart("PM_MINE_HOUSE_CNT_1F", root.transform,
                        dir * HouseRadius, YawForForward(-dir), "House", problems);
                    if (houseGo != null)
                    {
                        modules.Add(new ModuleBox { Name = "House", Bounds = ComputeBounds(houseGo) });
                        keepOut.Add(new KeepOut { Center = dir * HouseRadius, Radius = 5.6f * Scale });
                    }
                }

                int yardProps = PlaceYardProps(settings, rng, propsGroup, keepOut, yardPropPoints, problems);

                int propCount = yardProps;
                foreach (Transform tunnel in tunnelsGroup)
                    foreach (Transform child in tunnel)
                        if (child.name.StartsWith("Prop_", StringComparison.Ordinal)) propCount++;

                var info = root.AddComponent<MiningSiteInfo>();
                WriteInfo(info, settings, shaftBuild, propCount, tunnelsGroup, yard, mouths, rails,
                    tunnelInfos, ComputeBounds(root));

                EnsureFolder(OutputDir);
                savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                if (savedPrefab == null)
                {
                    problems.Add("Не сохранился префаб: " + prefabPath);
                    return "Ошибка сохранения: " + prefabPath;
                }

                problems.Add("[ok] " + prefabPath + " (tunnels " + tunnelInfos.Count +
                             (shaftBuild.Shaft != null
                                 ? ", depth " + shaftBuild.Depth.ToString("F1") + " м"
                                 : ", без шахты") +
                             ", props " + propCount + ")");
                ValidateSite(savedPrefab, problems, modules);
            }
            catch (Exception ex)
            {
                problems.Add("Ошибка генерации: " + ex.Message + "\n" + ex.StackTrace);
                return "Ошибка: " + ex.Message;
            }
            finally
            {
                Object.DestroyImmediate(root);
                EditorSceneManager.ClosePreviewScene(preview);
            }

            string headline = "MINE_SITE_" + settings.Seed + " собран из подпрефабов.";
            Report(problems, headline);
            return BuildReportText(problems, headline);
        }

        // ---------------------------------------------------------------- deep shaft

        private static DeepShaftBuild BuildDeepShaft(int slot, Settings settings, Transform parent,
            List<KeepOut> keepOut, List<ModuleBox> modules, List<string> problems)
        {
            var result = new DeepShaftBuild { Depth = settings.ShaftDepth, Step = ShaftStep };
            Vector3 dir = CardinalDirs[slot];
            var shaftGroup = CreateGroup("Shaft", parent);
            shaftGroup.localPosition = dir * YardRadius;
            shaftGroup.localRotation = Quaternion.Euler(0f, YawForForward(-dir), 0f);

            float depth = settings.ShaftDepth;
            float step = ShaftStep;
            float bottomY = -depth;

            InstantiatePart("PM_MINE_SHAFT_BASE", shaftGroup, new Vector3(0f, bottomY, 0f),
                "Base", problems);

            // Надземный оголовок: один сегмент над верхней площадкой + привод сверху.
            InstantiatePart("PM_MINE_SHAFT_SEGMENT_4M", shaftGroup, Vector3.zero,
                "Segment_Surface", problems);

            int belowCount = Mathf.Max(1, Mathf.CeilToInt(depth / step));
            for (int i = 1; i <= belowCount; i++)
            {
                InstantiatePart("PM_MINE_SHAFT_SEGMENT_4M", shaftGroup,
                    new Vector3(0f, -i * step, 0f), "Segment_" + i, problems);
            }

            // Остановки по возрастанию Y: 0 — дно (грот), 1 — поверхность.
            var bottomLanding = InstantiatePart("PM_MINE_ELEVATOR_LANDING", shaftGroup,
                new Vector3(0f, bottomY, 0f), "Landing_0_Grotto", problems);
            var topLanding = InstantiatePart("PM_MINE_ELEVATOR_LANDING", shaftGroup,
                Vector3.zero, "Landing_1_Surface", problems);

            var head = InstantiatePart("PM_MINE_SHAFT_HEAD", shaftGroup,
                new Vector3(0f, step, 0f), "Head", problems);
            var carGo = InstantiatePart("PM_MINE_ELEVATOR_CAR", shaftGroup,
                Vector3.zero, "Car", problems);
            var car = carGo != null ? carGo.GetComponent<MiningElevatorCar>() : null;

            float grottoZ = MiningPartsPrefabBuilder.LandingFrontZ +
                            MiningPartsPrefabBuilder.GrottoHalfOuterDepth;
            var grotto = InstantiatePart("PM_MINE_GROTTO_ROOM", shaftGroup,
                new Vector3(0f, bottomY, grottoZ), 0f, "Grotto", problems);

            var shaft = shaftGroup.gameObject.AddComponent<MiningElevatorShaft>();
            var so = new SerializedObject(shaft);
            so.FindProperty("floorHeight").floatValue = step;
            so.FindProperty("floorCount").intValue = 2;
            so.FindProperty("startFloor").intValue = 1;
            so.FindProperty("car").objectReferenceValue = car;
            SerializedProperty stops = so.FindProperty("stopHeights");
            stops.arraySize = 2;
            stops.GetArrayElementAtIndex(0).floatValue = bottomY;
            stops.GetArrayElementAtIndex(1).floatValue = 0f;

            Transform[] landings =
            {
                bottomLanding != null ? bottomLanding.transform : null,
                topLanding != null ? topLanding.transform : null,
            };
            SerializedProperty arr = so.FindProperty("landings");
            arr.arraySize = landings.Length;
            for (int i = 0; i < landings.Length; i++)
                arr.GetArrayElementAtIndex(i).objectReferenceValue = landings[i];

            so.FindProperty("floorRoot").objectReferenceValue = shaftGroup;
            so.FindProperty("headAnchor").objectReferenceValue = head != null ? head.transform : null;
            so.FindProperty("segmentPrefab").objectReferenceValue = LoadPart("PM_MINE_SHAFT_SEGMENT_4M");
            so.FindProperty("landingPrefab").objectReferenceValue = LoadPart("PM_MINE_ELEVATOR_LANDING");
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(shaft);

            if (car != null)
            {
                var carSo = new SerializedObject(car);
                carSo.FindProperty("shaft").objectReferenceValue = shaft;
                carSo.FindProperty("moveSpeed").floatValue = 8f;
                carSo.FindProperty("openStartFloorDoors").boolValue = true;
                carSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(car);
            }

            WireLandingPanel(bottomLanding, car, 0);
            WireLandingPanel(topLanding, car, 1);

            result.Root = shaftGroup.gameObject;
            result.Shaft = shaft;
            result.Car = car;
            result.SurfaceLanding = topLanding != null ? topLanding.transform : null;
            result.GrottoLanding = bottomLanding != null ? bottomLanding.transform : null;
            result.Grotto = grotto != null ? grotto.transform : null;
            var anchor = grotto != null ? grotto.GetComponentInChildren<MinePortalAnchor>(true) : null;
            result.PortalAnchor = anchor != null ? anchor.transform : null;

            modules.Add(new ModuleBox { Name = "Shaft", Bounds = ComputeShaftSurfaceBounds(shaftGroup.gameObject) });
            keepOut.Add(new KeepOut
            {
                Center = dir * (YardRadius - 2.6f * Scale),
                Radius = 2.7f * Scale,
            });
            return result;
        }

        private static void WireLandingPanel(GameObject landing, MiningElevatorCar car, int floorIndex)
        {
            if (landing == null) return;
            var panel = landing.GetComponentInChildren<MiningElevatorCallPanel>(true);
            if (panel == null) return;
            var so = new SerializedObject(panel);
            so.FindProperty("car").objectReferenceValue = car;
            so.FindProperty("floorIndex").intValue = floorIndex;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(panel);
        }

        // ---------------------------------------------------------------- yard

        private static int PlaceYardProps(Settings settings, System.Random rng, Transform parent,
            List<KeepOut> keepOut, List<Vector3> placed, List<string> problems)
        {
            int count = 0;
            for (int i = 0; i < settings.YardProps; i++)
            {
                bool ok = false;
                Vector3 pos = Vector3.zero;
                for (int tries = 0; tries < 48 && !ok; tries++)
                {
                    float angle = (float)(rng.NextDouble() * Math.PI * 2.0);
                    float radius = Mathf.Lerp(2.8f * Scale, 7.0f * Scale, (float)rng.NextDouble());
                    pos = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                    ok = true;

                    for (int k = 0; k < keepOut.Count && ok; k++)
                        if ((pos - keepOut[k].Center).sqrMagnitude < keepOut[k].Radius * keepOut[k].Radius)
                            ok = false;

                    for (int k = 0; k < placed.Count && ok; k++)
                        if ((pos - placed[k]).sqrMagnitude < PropSpacing * PropSpacing)
                            ok = false;
                }

                if (!ok) continue;
                placed.Add(pos);
                string prefab = PickProp(rng);
                float yaw = rng.Next(0, 4) * 90f;
                InstantiatePart(prefab, parent, pos, yaw, "YardProp_" + i, problems);
                count++;
            }

            return count;
        }

        private static void BuildTunnel(int slot, Settings settings, System.Random rng, Transform parent,
            List<MiningRailPath> rails, List<Transform> mouths,
            List<MiningSiteInfo.TunnelInfo> infos, List<KeepOut> keepOut,
            List<ModuleBox> modules, List<string> problems)
        {
            Vector3 dir = CardinalDirs[slot];
            float yaw = YawForRight(dir);
            float rootYaw = yaw;

            var tunnelGo = new GameObject("Tunnel_" + CardinalNames[slot]);
            tunnelGo.layer = StructureLayer;
            tunnelGo.transform.SetParent(parent, false);
            tunnelGo.transform.localPosition = dir * YardRadius;
            tunnelGo.transform.localRotation = Quaternion.Euler(0f, rootYaw, 0f);

            int segments = settings.MinSegments + rng.Next(0, settings.MaxSegments - settings.MinSegments + 1);
            float length = segments * SegmentLength;

            InstantiatePart("PM_MINE_TUNNEL_ENTRANCE", tunnelGo.transform, Vector3.zero, 0f,
                "Entrance", problems);
            for (int i = 0; i < segments; i++)
            {
                InstantiatePart("PM_MINE_TUNNEL_SEGMENT_4M", tunnelGo.transform,
                    new Vector3(i * SegmentLength, 0f, 0f), 0f, "Segment_" + i, problems);
            }

            InstantiatePart("PM_MINE_TUNNEL_END", tunnelGo.transform, new Vector3(length, 0f, 0f), 0f,
                "End", problems);

            var railGo = new GameObject("Rail");
            railGo.layer = StructureLayer;
            railGo.transform.SetParent(tunnelGo.transform, false);
            var path = railGo.AddComponent<MiningRailPath>();
            Transform a = CreateWaypoint("Waypoint_A", railGo.transform, RailStart);
            Transform b = CreateWaypoint("Waypoint_B", railGo.transform, length - RailEndMargin);
            var pathSo = new SerializedObject(path);
            var waypoints = pathSo.FindProperty("waypoints");
            waypoints.arraySize = 2;
            waypoints.GetArrayElementAtIndex(0).objectReferenceValue = a;
            waypoints.GetArrayElementAtIndex(1).objectReferenceValue = b;
            pathSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(path);
            rails.Add(path);

            var cart = InstantiatePart("PM_MINE_CART", tunnelGo.transform,
                new Vector3(RailStart, 0f, 0f), 0f, "Cart", problems);
            if (cart != null)
            {
                var mover = cart.GetComponent<MiningCartMover>();
                if (mover == null)
                {
                    problems.Add(tunnelGo.name + ": у вагонетки нет MiningCartMover");
                }
                else
                {
                    var moverSo = new SerializedObject(mover);
                    moverSo.FindProperty("path").objectReferenceValue = path;
                    moverSo.FindProperty("startOffset").floatValue = 0f;
                    moverSo.FindProperty("mode").enumValueIndex = (int)MiningCartMover.TravelMode.PingPong;
                    moverSo.FindProperty("speed").floatValue = 1.4f + (float)rng.NextDouble() * 0.6f;
                    moverSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(mover);
                }
            }

            for (int i = 0; i < settings.PropsPerTunnel; i++)
            {
                float maxX = Mathf.Max(2.2f * Scale, length - 2.2f * Scale);
                float x = Mathf.Lerp(2.2f * Scale, maxX, (float)rng.NextDouble());
                float z = rng.Next(0, 2) == 0 ? -PropSideOffset : PropSideOffset;
                float propYaw = rng.Next(0, 2) * 90f;
                InstantiatePart(PickProp(rng), tunnelGo.transform, new Vector3(x, 0f, z), propYaw,
                    "Prop_" + i, problems);
            }

            var mouth = new GameObject("Mouth");
            mouth.layer = StructureLayer;
            mouth.transform.SetParent(tunnelGo.transform, false);
            mouth.transform.localPosition = new Vector3(-0.5f * Scale, 0f, 0f);
            mouths.Add(mouth.transform);

            keepOut.Add(new KeepOut
            {
                Center = dir * (YardRadius - 1.6f * Scale),
                Radius = 3.2f * Scale,
            });
            modules.Add(new ModuleBox { Name = tunnelGo.name, Bounds = ComputeBounds(tunnelGo) });
            infos.Add(new MiningSiteInfo.TunnelInfo
            {
                Id = tunnelGo.name,
                Segments = segments,
                Length = length,
                RootLocalPosition = tunnelGo.transform.localPosition,
                Yaw = rootYaw,
            });
        }

        // ---------------------------------------------------------------- wiring

        private static void WriteInfo(MiningSiteInfo info, Settings settings, DeepShaftBuild shaftBuild,
            int propCount, Transform tunnelsGroup, GameObject yard, List<Transform> mouths,
            List<MiningRailPath> rails, List<MiningSiteInfo.TunnelInfo> tunnelInfos, Bounds bounds)
        {
            var so = new SerializedObject(info);
            so.FindProperty("seed").intValue = settings.Seed;
            so.FindProperty("generatedAt").stringValue = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            int floorCount = shaftBuild.Shaft != null ? shaftBuild.Shaft.FloorCount : 0;
            so.FindProperty("floorCount").intValue = floorCount;
            so.FindProperty("shaftDepth").floatValue = shaftBuild.Shaft != null ? shaftBuild.Depth : 0f;
            so.FindProperty("propCount").intValue = propCount;
            so.FindProperty("localBounds").boundsValue = bounds;
            so.FindProperty("yardCenter").objectReferenceValue = yard.transform;
            so.FindProperty("shaft").objectReferenceValue = shaftBuild.Shaft;
            so.FindProperty("surfaceLanding").objectReferenceValue = shaftBuild.SurfaceLanding;
            so.FindProperty("grottoLanding").objectReferenceValue = shaftBuild.GrottoLanding;
            so.FindProperty("grotto").objectReferenceValue = shaftBuild.Grotto;
            so.FindProperty("grottoPortalAnchor").objectReferenceValue = shaftBuild.PortalAnchor;

            SerializedProperty tunnelArray = so.FindProperty("tunnels");
            tunnelArray.arraySize = tunnelInfos.Count;
            for (int i = 0; i < tunnelInfos.Count; i++)
            {
                SerializedProperty e = tunnelArray.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("Id").stringValue = tunnelInfos[i].Id;
                e.FindPropertyRelative("Segments").intValue = tunnelInfos[i].Segments;
                e.FindPropertyRelative("Length").floatValue = tunnelInfos[i].Length;
                e.FindPropertyRelative("RootLocalPosition").vector3Value = tunnelInfos[i].RootLocalPosition;
                e.FindPropertyRelative("Yaw").floatValue = tunnelInfos[i].Yaw;
            }

            SerializedProperty mouthArray = so.FindProperty("tunnelMouths");
            mouthArray.arraySize = mouths.Count;
            for (int i = 0; i < mouths.Count; i++)
                mouthArray.GetArrayElementAtIndex(i).objectReferenceValue = mouths[i];

            SerializedProperty railArray = so.FindProperty("rails");
            railArray.arraySize = rails.Count;
            for (int i = 0; i < rails.Count; i++)
                railArray.GetArrayElementAtIndex(i).objectReferenceValue = rails[i];

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(info);
        }

        // ---------------------------------------------------------------- validate

        public static void ValidateSite(GameObject site, List<string> problems)
        {
            ValidateSite(site, problems, null);
        }

        private static void ValidateSite(GameObject site, List<string> problems, List<ModuleBox> moduleBoxes)
        {
            var info = site.GetComponent<MiningSiteInfo>();
            if (info == null)
            {
                problems.Add(site.name + ": нет MiningSiteInfo");
                return;
            }

            Transform tunnelsGroup = site.transform.Find("Tunnels");
            if (tunnelsGroup == null && info.TunnelCount > 0)
                problems.Add(site.name + ": нет группы Tunnels");

            int checkedTunnels = 0;
            if (tunnelsGroup != null)
            {
                foreach (Transform tunnel in tunnelsGroup)
                {
                    checkedTunnels++;
                    ValidateTunnel(tunnel, problems);
                }
            }

            var shaft = site.GetComponentInChildren<MiningElevatorShaft>(true);
            if (info.FloorCount > 0)
            {
                if (shaft == null)
                {
                    problems.Add(site.name + ": нет MiningElevatorShaft");
                }
                else
                {
                    ValidateShaft(site, info, shaft, problems);
                }
            }

            var house = site.transform.Find("House");
            if (house != null && house.GetComponentInChildren<DoorController>(true) == null)
                problems.Add(site.name + ": у дома нет двери");

            var boxes = new List<ModuleBox>(moduleBoxes ?? new List<ModuleBox>());
            if (moduleBoxes == null) CollectModuleBoxes(site, boxes);
            for (int i = 0; i < boxes.Count; i++)
            {
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    if (Overlaps(boxes[i].Bounds, boxes[j].Bounds))
                    {
                        problems.Add(site.name + ": модули пересекаются — " +
                                     boxes[i].Name + " и " + boxes[j].Name);
                    }
                }
            }

            if (info.ShaftDepth > 0f)
                ValidateSitePassability(site, info, problems);

            problems.Add("[ok] " + site.name + " (tunnels " + checkedTunnels + ", stops " +
                         info.FloorCount + ", depth " + info.ShaftDepth.ToString("F0") + " м, props " +
                         info.PropCount + ", overlaps " + (boxes.Count > 1 ? "проверено" : "—") + ")");
        }

        private static void ValidateShaft(GameObject site, MiningSiteInfo info, MiningElevatorShaft shaft,
            List<string> problems)
        {
            int landings = 0;
            foreach (var t in shaft.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Landing_", StringComparison.Ordinal)) landings++;
            if (landings != shaft.FloorCount)
                problems.Add(site.name + ": площадок " + landings + ", остановок " + shaft.FloorCount);
            if (shaft.Car == null)
                problems.Add(site.name + ": у шахты нет кабины");
            if (shaft.FloorCount != info.FloorCount)
                problems.Add(site.name + ": FloorCount индекса " + info.FloorCount +
                             " ≠ шахты " + shaft.FloorCount);

            if (info.ShaftDepth <= 0f)
                return;

            if (shaft.FloorCount != 2)
                problems.Add(site.name + ": глубокая шахта должна иметь ровно 2 остановки, а не " + shaft.FloorCount);
            if (shaft.StartFloor != shaft.TopFloor)
                problems.Add(site.name + ": кабина должна стартовать на верхней остановке");

            float depth = shaft.Depth;
            if (Mathf.Abs(depth - info.ShaftDepth) > 0.1f)
                problems.Add(site.name + ": глубина шахты " + depth.ToString("F2") +
                             " ≠ паспортной " + info.ShaftDepth.ToString("F2"));

            int top = shaft.TopFloor;
            int bottom = shaft.BottomFloor;
            Transform topLanding = shaft.GetLanding(top);
            Transform bottomLanding = shaft.GetLanding(bottom);
            if (topLanding == null || bottomLanding == null)
            {
                problems.Add(site.name + ": не найдены верхняя/нижняя площадки");
            }
            else
            {
                float topY = shaft.transform.InverseTransformPoint(topLanding.position).y;
                float bottomY = shaft.transform.InverseTransformPoint(bottomLanding.position).y;
                if (Mathf.Abs(topY) > 0.05f)
                    problems.Add(site.name + ": верхняя площадка не на поверхности (y=" + topY.ToString("F2") + ")");
                if (Mathf.Abs(bottomY + info.ShaftDepth) > 0.1f)
                    problems.Add(site.name + ": нижняя площадка не в гроте (y=" + bottomY.ToString("F2") + ")");
            }

            if (info.SurfaceLanding != topLanding || info.GrottoLanding != bottomLanding)
                problems.Add(site.name + ": паспорт не ссылается на верхнюю/нижнюю площадки");

            var car = shaft.Car;
            if (car != null && Mathf.Abs(car.transform.localPosition.y - shaft.GetFloorLocalY(shaft.StartFloor)) > 0.1f)
                problems.Add(site.name + ": кабина в префабе стоит не на стартовой остановке");

            for (int i = 0; i < shaft.FloorCount; i++)
            {
                Transform landing = shaft.GetLanding(i);
                if (landing == null)
                {
                    problems.Add(site.name + ": нет Landing_" + i);
                    continue;
                }
                if (shaft.GetLandingDoor(i) == null)
                    problems.Add(site.name + ": на остановке " + i + " нет ворот");
                var panel = landing.GetComponentInChildren<MiningElevatorCallPanel>(true);
                if (panel == null)
                    problems.Add(site.name + ": на остановке " + i + " нет панели вызова");
                else
                {
                    if (panel.Car != car)
                        problems.Add(site.name + ": панель остановки " + i + " не привязана к кабине");
                    if (panel.FloorIndex != i)
                        problems.Add(site.name + ": панель остановки " + i + " имеет FloorIndex=" + panel.FloorIndex);
                }
            }

            Transform head = shaft.transform.Find("Head");
            if (head == null)
                problems.Add(site.name + ": нет оголовка шахты (Head)");
            else if (head.localPosition.y < shaft.FloorHeight * 0.8f)
                problems.Add(site.name + ": оголовок стоит на уровне площадки и перекрывает вход");

            ValidateShaftSegments(site, shaft, info.ShaftDepth, problems);

            if (info.Grotto == null)
            {
                problems.Add(site.name + ": нет комнаты-грота");
            }
            else
            {
                float grottoLocalY = shaft.transform.InverseTransformPoint(info.Grotto.position).y;
                if (Mathf.Abs(grottoLocalY + info.ShaftDepth) > 0.25f)
                    problems.Add(site.name + ": грот стоит не на глубине шахты (y=" +
                                 grottoLocalY.ToString("F2") + ")");
                Transform grottoStatic = info.Grotto.Find("StaticCollider");
                if (grottoStatic == null || grottoStatic.GetComponent<MeshCollider>() == null)
                    problems.Add(site.name + ": у грота нет StaticCollider");

                int lights = info.Grotto.GetComponentsInChildren<Light>(true).Length;
                if (lights < 2)
                    problems.Add(site.name + ": в гроте светильников " + lights + ", ожидалось 2");

                if (info.GrottoPortalAnchor == null)
                {
                    problems.Add(site.name + ": не задан якорь портала в гроте");
                }
                else
                {
                    Vector3 local = info.Grotto.InverseTransformPoint(info.GrottoPortalAnchor.position);
                    float halfW = MiningPartsPrefabBuilder.GrottoRoomWidth * 0.5f * Scale;
                    float halfD = MiningPartsPrefabBuilder.GrottoRoomDepth * 0.5f * Scale;
                    float h = MiningPartsPrefabBuilder.GrottoRoomHeight * Scale;
                    if (Mathf.Abs(local.x) > halfW || Mathf.Abs(local.z) > halfD ||
                        local.y < -0.25f || local.y > h)
                    {
                        problems.Add(site.name + ": якорь портала вне грота — " + Fmt(local));
                    }
                }
            }
        }

        private static void ValidateShaftSegments(GameObject site, MiningElevatorShaft shaft,
            float depth, List<string> problems)
        {
            var segments = new List<float>();
            foreach (Transform child in shaft.transform)
            {
                if (child.name.StartsWith("Segment_", StringComparison.Ordinal))
                    segments.Add(child.localPosition.y);
            }
            segments.Sort();
            if (segments.Count == 0)
            {
                problems.Add(site.name + ": у шахты нет сегментов ствола");
                return;
            }

            float step = shaft.FloorHeight;
            float expectedLowest = -Mathf.Ceil(depth / step) * step;
            if (Mathf.Abs(segments[0] - expectedLowest) > 0.1f)
                problems.Add(site.name + ": нижний сегмент ствола на y=" + segments[0].ToString("F2") +
                             ", ожидался " + expectedLowest.ToString("F2"));
            if (Mathf.Abs(segments[segments.Count - 1]) > 0.1f)
                problems.Add(site.name + ": верхний сегмент ствола не на y=0");
            for (int i = 1; i < segments.Count; i++)
            {
                if (Mathf.Abs((segments[i] - segments[i - 1]) - step) > 0.1f)
                {
                    problems.Add(site.name + ": разрыв/наложение сегментов ствола на y=" +
                                 segments[i - 1].ToString("F2") + " и " + segments[i].ToString("F2"));
                    break;
                }
            }
            if (segments[0] > -depth + 0.05f || segments[0] + step < -depth - 0.05f)
                problems.Add(site.name + ": сегменты ствола не доходят до дна шахты");
        }

        // ---------------------------------------------------------------- passability

        private static void ValidateSitePassability(GameObject prefab, MiningSiteInfo info, List<string> problems)
        {
            GameObject instance = Object.Instantiate(prefab);
            instance.transform.position = new Vector3(200000f, 100000f, 200000f);
            instance.transform.rotation = Quaternion.identity;
            try
            {
                Physics.SyncTransforms();
                var shaft = instance.GetComponentInChildren<MiningElevatorShaft>(true);
                if (shaft == null || shaft.Car == null)
                {
                    problems.Add(prefab.name + ": проходимость — нет шахты/кабины");
                    return;
                }

                int top = shaft.TopFloor;
                int bottom = shaft.BottomFloor;
                Transform topLanding = shaft.GetLanding(top);
                Transform bottomLanding = shaft.GetLanding(bottom);
                if (topLanding == null || bottomLanding == null)
                {
                    problems.Add(prefab.name + ": проходимость — нет площадок");
                    return;
                }

                float topY = shaft.GetFloorLocalY(top);
                float bottomY = shaft.GetFloorLocalY(bottom);
                if (!ClosedGateBlocks(shaft, topY))
                    problems.Add(prefab.name + ": закрытые ворота верхней площадки не имеют коллайдера");
                if (!ClosedGateBlocks(shaft, bottomY))
                    problems.Add(prefab.name + ": закрытые ворота нижней площадки не имеют коллайдера");

                var disabled = new List<Collider>();
                DisableGateColliders(topLanding, disabled);
                DisableGateColliders(bottomLanding, disabled);
                Physics.SyncTransforms();

                // Верх: площадка -> ворота -> кабина. Идём настоящей капсулой
                // CharacterController (height/radius/stepOffset/skin как у игрока):
                // CheckCapsule не умел шаг на порог и пропускал низкую перекладину.
                Vector3 topLandingFeet = FloorPoint(shaft.transform, 0f, topY, 2.85f * Scale, out bool topHitA);
                Vector3 topCarFeet = FloorPoint(shaft.transform, 0f, topY, 0.15f * Scale, out bool topHitB);
                if (!topHitA || !topHitB)
                {
                    problems.Add(prefab.name + ": верхняя площадка/кабина без пола под ногами");
                }
                else
                {
                    if (Mathf.Abs(topLandingFeet.y - topCarFeet.y) > 0.35f)
                        problems.Add(prefab.name + ": ступенька между верхней площадкой и кабиной " +
                                     Mathf.Abs(topLandingFeet.y - topCarFeet.y).ToString("F2") + " м");
                }

                float[] lanes = { 0f, 0.35f, -0.35f };
                foreach (float laneX in lanes)
                {
                    Vector3 start = new Vector3(laneX, topY, 2.95f);
                    start.y = FloorYAt(shaft.transform, start, topY) + 0.03f;
                    Vector3 end = new Vector3(laneX, start.y, 0.25f);
                    if (!WalkThrough(shaft.transform, start, end, out Vector3 stopped))
                    {
                        problems.Add(prefab.name + ": проход с верхней площадки в кабину заблокирован (x=" +
                                     laneX.ToString("F2") + ", остановился z=" + stopped.z.ToString("F2") +
                                     ", y=" + stopped.y.ToString("F2") + ")");
                        break;
                    }
                }

                // Низ: кабина -> площадка -> дверной проём грота -> центр грота -> якорь портала.
                // В префабе кабина стоит на стартовом (верхнем) этаже; на время проверки
                // низа переставляем её на нижнюю остановку, как после спуска лифта.
                shaft.Car.transform.localPosition = new Vector3(0f, bottomY, 0f);
                Physics.SyncTransforms();
                Transform portalOnInstance = FindDescendant(instance.transform, "PortalAnchor");
                if (portalOnInstance != null)
                {
                    float portalZ = shaft.transform.InverseTransformPoint(portalOnInstance.position).z;
                    float grottoEntryZ = MiningPartsPrefabBuilder.LandingFrontZ + 0.55f * Scale;
                    float[] floorProbes =
                    {
                        1.85f * Scale, 2.6f * Scale, MiningPartsPrefabBuilder.LandingFrontZ + 0.10f * Scale,
                        grottoEntryZ, Mathf.Lerp(grottoEntryZ, portalZ, 0.5f), portalZ - 0.35f * Scale
                    };
                    float baseFloorY = float.NaN;
                    foreach (float z in floorProbes)
                    {
                        Vector3 feet = FloorPoint(shaft.transform, 0f, bottomY, z, out bool hit);
                        if (!hit)
                        {
                            problems.Add(prefab.name + ": нет пола на пути к гроту (z=" + z.ToString("F2") + ")");
                            continue;
                        }
                        if (float.IsNaN(baseFloorY)) baseFloorY = feet.y;
                        else if (Mathf.Abs(feet.y - baseFloorY) > 0.35f)
                            problems.Add(prefab.name + ": разрыв пола на пути к гроту (z=" + z.ToString("F2") +
                                         ", dy=" + Mathf.Abs(feet.y - baseFloorY).ToString("F2") + ")");
                    }

                    foreach (float laneX in lanes)
                    {
                        Vector3 start = new Vector3(laneX, bottomY, 0.20f);
                        start.y = FloorYAt(shaft.transform, start, bottomY) + 0.03f;
                        Vector3 end = new Vector3(laneX, start.y, portalZ - 0.35f * Scale);
                        if (!WalkThrough(shaft.transform, start, end, out Vector3 stopped))
                        {
                            problems.Add(prefab.name + ": проход из кабины через нижнюю площадку в грот " +
                                         "заблокирован (x=" + laneX.ToString("F2") + ", остановился z=" +
                                         stopped.z.ToString("F2") + ", y=" + stopped.y.ToString("F2") + ")");
                            break;
                        }
                    }
                }
                else
                {
                    problems.Add(prefab.name + ": проходимость грота не проверена — нет якоря портала");
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        private static bool ClosedGateBlocks(MiningElevatorShaft shaft, float floorLocalY)
        {
            Vector3 center = shaft.transform.TransformPoint(
                new Vector3(0f, floorLocalY + 1.10f, 1.64f * Scale));
            return Physics.CheckBox(center, new Vector3(0.5f, 0.8f, 0.08f), shaft.transform.rotation,
                SolidMask, QueryTriggerInteraction.Ignore);
        }

        private static float FloorYAt(Transform shaft, Vector3 localPos, float nearFloorY)
        {
            Vector3 origin = shaft.TransformPoint(new Vector3(localPos.x, nearFloorY + 1.0f, localPos.z));
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 3.0f, SolidMask,
                    QueryTriggerInteraction.Ignore))
            {
                return shaft.InverseTransformPoint(hit.point).y;
            }
            return nearFloorY;
        }

        private static bool WalkThrough(Transform shaft, Vector3 startLocal, Vector3 endLocal,
            out Vector3 stoppedLocal)
        {
            stoppedLocal = startLocal;
            Vector3 delta = endLocal - startLocal;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance < 0.01f)
                return true;

            Vector3 dirLocal = delta / distance;
            Vector3 worldDir = shaft.TransformDirection(dirLocal);
            var probe = new GameObject("MiningPassabilityProbe");
            probe.hideFlags = HideFlags.HideAndDontSave;
            probe.transform.position = shaft.TransformPoint(startLocal);
            probe.transform.rotation = shaft.rotation;
            var cc = probe.AddComponent<CharacterController>();
            cc.height = PlayerHeight;
            cc.radius = PlayerRadius;
            cc.center = new Vector3(0f, PlayerCenterY, 0f);
            cc.stepOffset = PlayerStepOffset;
            cc.skinWidth = PlayerSkinWidth;
            cc.slopeLimit = 50f;
            try
            {
                Physics.SyncTransforms();
                int steps = Mathf.CeilToInt(distance / WalkStep) + 4;
                Vector3 motion = worldDir * WalkStep + Vector3.down * WalkDown;
                for (int i = 0; i < steps; i++)
                    cc.Move(motion);
                stoppedLocal = shaft.InverseTransformPoint(probe.transform.position);
                float along = Vector3.Dot(stoppedLocal - startLocal, dirLocal);
                return along >= distance - 0.20f;
            }
            finally
            {
                Object.DestroyImmediate(probe);
            }
        }

        private static void DisableGateColliders(Transform landing, List<Collider> disabled)
        {
            if (landing == null) return;
            foreach (Transform t in landing.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("Pivot_GateLeaf_", StringComparison.Ordinal)) continue;
                var mc = t.GetComponent<MeshCollider>();
                if (mc != null && mc.enabled)
                {
                    mc.enabled = false;
                    disabled.Add(mc);
                }
            }
        }

        private static Vector3 FloorPoint(Transform shaft, float localX, float localFloorY, float localZ,
            out bool hit)
        {
            Vector3 worldXZ = shaft.TransformPoint(new Vector3(localX, localFloorY, localZ));
            Vector3 origin = worldXZ + Vector3.up * 2.0f;
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit info, 4.5f,
                    SolidMask, QueryTriggerInteraction.Ignore))
            {
                hit = true;
                return info.point + Vector3.up * 0.03f;
            }
            hit = false;
            Vector3 fallback = worldXZ;
            return fallback;
        }

        private static Transform FindDescendant(Transform root, string name)
        {
            if (root == null) return null;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        private static void ValidateTunnel(Transform tunnel, List<string> problems)
        {
            var segments = new List<Transform>();
            foreach (Transform child in tunnel)
                if (child.name.StartsWith("Segment_", StringComparison.Ordinal)) segments.Add(child);

            segments.Sort((a, b) => a.localPosition.x.CompareTo(b.localPosition.x));
            float length = segments.Count * SegmentLength;

            Transform entrance = tunnel.Find("Entrance");
            Transform end = tunnel.Find("End");
            if (entrance == null || Mathf.Abs(entrance.localPosition.x) > 0.01f)
                problems.Add(tunnel.name + ": портал не в x=0");
            if (end == null || Mathf.Abs(end.localPosition.x - length) > 0.01f)
                problems.Add(tunnel.name + ": тупик не в x=" + length.ToString("F1"));

            for (int i = 0; i < segments.Count; i++)
            {
                float expected = i * SegmentLength;
                if (Mathf.Abs(segments[i].localPosition.x - expected) > 0.01f ||
                    Mathf.Abs(segments[i].localPosition.z) > 0.01f)
                {
                    problems.Add(tunnel.name + ": сегмент " + i + " не встык (" +
                                 segments[i].localPosition.x.ToString("F2") + " вместо " +
                                 expected.ToString("F2") + ")");
                }
            }

            var railGo = tunnel.Find("Rail");
            var path = railGo != null ? railGo.GetComponent<MiningRailPath>() : null;
            if (path == null)
            {
                problems.Add(tunnel.name + ": нет MiningRailPath");
            }
            else
            {
                var points = path.Waypoints;
                if (points == null || points.Length < 2)
                    problems.Add(tunnel.name + ": у пути меньше 2 точек");
                else
                {
                    if (Mathf.Abs(points[0].localPosition.x - RailStart) > 0.01f)
                        problems.Add(tunnel.name + ": путь начинается не с " + RailStart);
                    if (Mathf.Abs(points[points.Length - 1].localPosition.x - (length - RailEndMargin)) > 0.01f)
                        problems.Add(tunnel.name + ": путь заканчивается не в " + (length - RailEndMargin));
                }
            }

            Transform cart = tunnel.Find("Cart");
            if (cart == null)
            {
                problems.Add(tunnel.name + ": нет вагонетки");
                return;
            }

            var mover = cart.GetComponent<MiningCartMover>();
            if (mover == null) problems.Add(tunnel.name + ": у вагонетки нет MiningCartMover");
            else if (mover.Path != path) problems.Add(tunnel.name + ": вагонетка не привязана к своему пути");
        }

        private static void CollectModuleBoxes(GameObject site, List<ModuleBox> boxes)
        {
            Transform tunnelsGroup = site.transform.Find("Tunnels");
            if (tunnelsGroup != null)
            {
                foreach (Transform tunnel in tunnelsGroup)
                    boxes.Add(new ModuleBox { Name = tunnel.name, Bounds = ComputeBounds(tunnel.gameObject) });
            }

            Transform house = site.transform.Find("House");
            if (house != null)
                boxes.Add(new ModuleBox { Name = "House", Bounds = ComputeBounds(house.gameObject) });

            Transform shaftGroup = site.transform.Find("Shaft");
            if (shaftGroup != null)
                boxes.Add(new ModuleBox { Name = "Shaft", Bounds = ComputeShaftSurfaceBounds(shaftGroup.gameObject) });
        }

        /// <summary>
        /// Габарит надземной части шахты для проверки пересечений с наземными
        /// модулями: грот, база и нижние сегменты ствола лежат глубоко под
        /// землёй и не должны давать ложное пересечение с домом/тоннелями.
        /// </summary>
        private static Bounds ComputeShaftSurfaceBounds(GameObject shaftGroup)
        {
            var renderers = shaftGroup.GetComponentsInChildren<Renderer>(true);
            bool has = false;
            Bounds bounds = default;
            foreach (Renderer r in renderers)
            {
                if (r.bounds.max.y < -1f) continue;
                if (!has)
                {
                    bounds = r.bounds;
                    has = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }
            return has ? bounds : ComputeBounds(shaftGroup);
        }

        private static bool Overlaps(Bounds a, Bounds b)
        {
            a.Expand(-0.05f);
            b.Expand(-0.05f);
            return a.Intersects(b);
        }

        // ---------------------------------------------------------------- util

        private static Transform CreateGroup(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.layer = StructureLayer;
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static Transform CreateWaypoint(string name, Transform parent, float x)
        {
            var go = new GameObject(name);
            go.layer = StructureLayer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(x, 0f, 0f);
            return go.transform;
        }

        private static GameObject LoadPart(string prefabName)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + prefabName + ".prefab");
        }

        private static GameObject InstantiatePart(string prefabName, Transform parent, Vector3 localPos,
            float yaw, string instanceName, List<string> problems)
        {
            var asset = LoadPart(prefabName);
            if (asset == null)
            {
                problems.Add("Нет префаба: " + prefabName + " (сначала соберите Mining_parts)");
                return null;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.name = instanceName;
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one;
            return go;
        }

        private static GameObject InstantiatePart(string prefabName, Transform parent, Vector3 localPos,
            string instanceName, List<string> problems)
        {
            return InstantiatePart(prefabName, parent, localPos, 0f, instanceName, problems);
        }

        private static string PickProp(System.Random rng)
        {
            return PropPrefabs[rng.Next(0, PropPrefabs.Length)];
        }

        private static void Shuffle<T>(List<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(0, i + 1);
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }

        /// <summary>Поворот, при котором локальный +Z смотрит в dir.</summary>
        private static float YawForForward(Vector3 dir)
        {
            return Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        }

        /// <summary>Поворот, при котором локальный +X смотрит в dir (тоннель).</summary>
        private static float YawForRight(Vector3 dir)
        {
            return Mathf.Atan2(-dir.z, dir.x) * Mathf.Rad2Deg;
        }

        private static Bounds ComputeBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private static string Fmt(Vector3 v)
        {
            return "(" + v.x.ToString("F2") + "," + v.y.ToString("F2") + "," + v.z.ToString("F2") + ")";
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string name = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        private static string BuildReportText(List<string> problems, string headline)
        {
            var oks = new List<string>();
            var errors = new List<string>();
            foreach (string p in problems)
            {
                if (p.StartsWith("[ok]") || p.StartsWith("[warn]")) oks.Add(p);
                else errors.Add(p);
            }

            return headline + "\n" + string.Join("\n", oks) +
                   (errors.Count > 0 ? "\n--- проблемы ---\n" + string.Join("\n", errors) : "");
        }

        private static void Report(List<string> problems, string headline)
        {
            string text = BuildReportText(problems, headline);
            if (text.Contains("--- проблемы ---")) Debug.LogError("[MiningSite] " + text);
            else Debug.Log("[MiningSite] " + text);
        }
    }

    /// <summary>T-MINE-GEN01: окно генератора майнинг-сайтов.</summary>
    public sealed class MiningSiteGeneratorWindow : EditorWindow
    {
        private MiningSiteGenerator.Settings _settings = new MiningSiteGenerator.Settings();
        private string _report = "";
        private Vector2 _scroll;

        public static void Open()
        {
            var window = GetWindow<MiningSiteGeneratorWindow>(false, "Mining Site", true);
            window.minSize = new Vector2(380f, 380f);
            window.Show();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Случайная майнинг-шахта из подпрефабов", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Сайт собирается в preview-сцене и сохраняется в " + MiningSiteGenerator.OutputDir +
                ". Шахта: поверхность (y=0) → грот на глубине ShaftDepth; промежуточных этажей нет.",
                MessageType.Info);

            using (new EditorGUILayout.HorizontalScope())
            {
                _settings.Seed = EditorGUILayout.IntField("Seed", _settings.Seed);
                if (GUILayout.Button("Random", GUILayout.Width(70f)))
                    _settings.Seed = UnityEngine.Random.Range(100000, 999999);
            }

            _settings.TunnelCount = EditorGUILayout.IntSlider("Тоннелей", _settings.TunnelCount, 1, 3);
            _settings.MinSegments = EditorGUILayout.IntSlider("Сегментов, мин", _settings.MinSegments, 2, 8);
            _settings.MaxSegments = EditorGUILayout.IntSlider("Сегментов, макс", _settings.MaxSegments,
                _settings.MinSegments, 8);
            _settings.ShaftDepth = EditorGUILayout.Slider("Глубина шахты, м", _settings.ShaftDepth, 10f, 300f);
            _settings.PropsPerTunnel = EditorGUILayout.IntSlider("Пропсов в тоннеле", _settings.PropsPerTunnel, 0, 3);
            _settings.YardProps = EditorGUILayout.IntSlider("Пропсов во дворе", _settings.YardProps, 0, 14);
            _settings.BuildHouse = EditorGUILayout.Toggle("Дом", _settings.BuildHouse);
            _settings.BuildShaft = EditorGUILayout.Toggle("Шахта + грот", _settings.BuildShaft);

            EditorGUILayout.Space();
            if (GUILayout.Button("Сгенерировать", GUILayout.Height(30f)))
            {
                _report = MiningSiteGenerator.Generate(_settings, out GameObject prefab);
                if (prefab != null)
                {
                    Selection.activeObject = prefab;
                    EditorGUIUtility.PingObject(prefab);
                }
            }

            if (GUILayout.Button("Проверить все сгенерированные"))
                MiningSiteGenerator.ValidateAllGenerated();

            if (!string.IsNullOrEmpty(_report))
            {
                EditorGUILayout.Space();
                _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.MaxHeight(180f));
                EditorGUILayout.TextArea(_report, GUILayout.ExpandHeight(true));
                EditorGUILayout.EndScrollView();
            }
        }
    }
}
#endif
