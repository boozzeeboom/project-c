#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.Ship;
using ProjectC.World.Mining;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectC.EditorTools.MiningParts
{
    /// <summary>
    /// T-MINE-GEN01: генератор случайных майнинг-шахт из подпрефабов.
    ///
    /// Собирает префаб MINE_SITE_&lt;seed&gt; во временной preview-сцене (рабочие сцены
    /// не трогаются), поэтому префаб детерминирован по сиду и пересобирается поверх
    /// старого. Стыковка модулей жёсткая:
    ///   • тоннель: портал в x=0 (занимает [-1,0]), сегменты 4i, тупик в x=длина;
    ///   • рельсы: путь [1.3, длина−1.8], вагонетка стартует в 1.3;
    ///   • шахта: секции/площадки шагом 4 м, кабина на первом этаже;
    ///   • дом: дверь смотрит во двор.
    ///
    /// Меню: ProjectC/World/Mining Parts/3. Random Mining Site Generator
    ///       ProjectC/World/Mining Parts/4. Validate Generated Sites
    /// </summary>
    public static class MiningSiteGenerator
    {
        public const string PrefabDir = "Assets/_Project/Prefabs/Mining_parts";
        public const string OutputDir = PrefabDir + "/Generated";

        private const int StructureLayer = 8; // PRIMUM

        private const float SegmentLength = 4f;
        private const float YardRadius = 9f;
        private const float HouseRadius = 11.5f;
        private const float RailStart = 1.3f;
        private const float RailEndMargin = 1.8f;
        private const float PropSideOffset = 1.35f;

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

            [Range(2, 6)] public int MinFloors = 2;
            [Range(2, 6)] public int MaxFloors = 5;

            [Tooltip("Пропсов на тоннель (у стен, вне колеи).")]
            [Range(0, 3)] public int PropsPerTunnel = 1;

            [Tooltip("Пропсов во дворе.")]
            [Range(0, 14)] public int YardProps = 6;

            public bool BuildHouse = true;
            public bool BuildShaft = true;

            public void Sanitize()
            {
                TunnelCount = Mathf.Clamp(TunnelCount, 1, 3);
                // 1 сегмент (4 м) короче вагонетки с ходом — минимум два.
                MinSegments = Mathf.Clamp(MinSegments, 2, 8);
                MaxSegments = Mathf.Clamp(MaxSegments, MinSegments, 8);
                MinFloors = Mathf.Clamp(MinFloors, 2, 6);
                MaxFloors = Mathf.Clamp(MaxFloors, MinFloors, 6);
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

        [MenuItem("ProjectC/World/Mining Parts/4. Validate Generated Sites", false, 434)]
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

            // Слоты по сторонам света: шахта и тоннели не делят сторону.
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

            try
            {
                var yard = new GameObject("Yard");
                yard.layer = StructureLayer;
                yard.transform.SetParent(root.transform, false);

                var tunnelsGroup = CreateGroup("Tunnels", root.transform);
                var propsGroup = CreateGroup("YardProps", root.transform);

                // --- Тоннели -------------------------------------------------
                foreach (int slot in tunnelSlots)
                {
                    BuildTunnel(slot, settings, rng, tunnelsGroup, rails, mouths, tunnelInfos,
                        keepOut, modules, problems);
                }

                // --- Шахта лифта ---------------------------------------------
                MiningElevatorShaft shaftComponent = null;
                int floorCount = 0;
                if (settings.BuildShaft)
                {
                    floorCount = settings.MinFloors + rng.Next(0, settings.MaxFloors - settings.MinFloors + 1);
                    string shaftPrefab = MiningPartsPrefabBuilder.EnsureShaftVariant(floorCount);
                    Vector3 dir = CardinalDirs[shaftSlot];
                    var shaftGroup = CreateGroup("Shaft", root.transform);
                    var shaftGo = InstantiatePart(shaftPrefab, shaftGroup, dir * YardRadius,
                        YawForForward(-dir), shaftPrefab, problems);
                    if (shaftGo != null)
                    {
                        shaftComponent = shaftGo.GetComponent<MiningElevatorShaft>();
                        modules.Add(new ModuleBox { Name = "Shaft", Bounds = ComputeBounds(shaftGo) });
                        keepOut.Add(new KeepOut { Center = dir * (YardRadius - 2.6f), Radius = 2.8f });
                    }
                }

                // --- Дом ------------------------------------------------------
                if (settings.BuildHouse)
                {
                    Vector3 dir = DiagonalDirs[rng.Next(0, DiagonalDirs.Length)];
                    var houseGo = InstantiatePart("PM_MINE_HOUSE_CNT_1F", root.transform,
                        dir * HouseRadius, YawForForward(-dir), "House", problems);
                    if (houseGo != null)
                    {
                        modules.Add(new ModuleBox { Name = "House", Bounds = ComputeBounds(houseGo) });
                        keepOut.Add(new KeepOut { Center = dir * HouseRadius, Radius = 5.6f });
                    }
                }

                // --- Пропсы во дворе -----------------------------------------
                int yardProps = PlaceYardProps(settings, rng, propsGroup, keepOut, yardPropPoints, problems);

                // --- Паспорт сайта -------------------------------------------
                int propCount = yardProps;
                foreach (Transform tunnel in tunnelsGroup)
                    foreach (Transform child in tunnel)
                        if (child.name.StartsWith("Prop_", StringComparison.Ordinal)) propCount++;
                var info = root.AddComponent<MiningSiteInfo>();
                WriteInfo(info, settings, floorCount, propCount, tunnelsGroup, yard, mouths, rails,
                    shaftComponent, tunnelInfos, ComputeBounds(root));

                // --- Сохранение ----------------------------------------------
                EnsureFolder(OutputDir);
                savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                if (savedPrefab == null)
                {
                    problems.Add("Не сохранился префаб: " + prefabPath);
                    return "Ошибка сохранения: " + prefabPath;
                }

                problems.Add("[ok] " + prefabPath + " (tunnels " + tunnelInfos.Count +
                             ", floors " + floorCount + ", props " + propCount + ")");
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
                    float radius = Mathf.Lerp(2.8f, 7.0f, (float)rng.NextDouble());
                    pos = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                    ok = true;

                    for (int k = 0; k < keepOut.Count && ok; k++)
                        if ((pos - keepOut[k].Center).sqrMagnitude < keepOut[k].Radius * keepOut[k].Radius)
                            ok = false;

                    for (int k = 0; k < placed.Count && ok; k++)
                        if ((pos - placed[k]).sqrMagnitude < 1.7f * 1.7f)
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

            // Рельсовый путь + вагонетка.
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

            // Пропсы у стен тоннеля (вне колеи вагонетки).
            for (int i = 0; i < settings.PropsPerTunnel; i++)
            {
                float maxX = Mathf.Max(2.2f, length - 2.2f);
                float x = Mathf.Lerp(2.2f, maxX, (float)rng.NextDouble());
                float z = rng.Next(0, 2) == 0 ? -PropSideOffset : PropSideOffset;
                float propYaw = rng.Next(0, 2) * 90f;
                InstantiatePart(PickProp(rng), tunnelGo.transform, new Vector3(x, 0f, z), propYaw,
                    "Prop_" + i, problems);
            }

            // Точка у входа — для навигации/спавна в будущем.
            var mouth = new GameObject("Mouth");
            mouth.layer = StructureLayer;
            mouth.transform.SetParent(tunnelGo.transform, false);
            mouth.transform.localPosition = new Vector3(-0.5f, 0f, 0f);
            mouths.Add(mouth.transform);

            keepOut.Add(new KeepOut { Center = dir * (YardRadius - 1.6f), Radius = 3.2f });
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

        private static void WriteInfo(MiningSiteInfo info, Settings settings, int floorCount, int propCount,
            Transform tunnelsGroup, GameObject yard, List<Transform> mouths, List<MiningRailPath> rails,
            MiningElevatorShaft shaft, List<MiningSiteInfo.TunnelInfo> tunnelInfos, Bounds bounds)
        {
            var so = new SerializedObject(info);
            so.FindProperty("seed").intValue = settings.Seed;
            so.FindProperty("generatedAt").stringValue = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            so.FindProperty("floorCount").intValue = floorCount;
            so.FindProperty("propCount").intValue = propCount;
            so.FindProperty("localBounds").boundsValue = bounds;
            so.FindProperty("yardCenter").objectReferenceValue = yard.transform;
            so.FindProperty("shaft").objectReferenceValue = shaft;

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
            {
                problems.Add(site.name + ": нет группы Tunnels");
            }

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
                    int landings = 0;
                    foreach (var t in shaft.GetComponentsInChildren<Transform>(true))
                        if (t.name.StartsWith("Landing_", StringComparison.Ordinal)) landings++;
                    if (landings != shaft.FloorCount)
                        problems.Add(site.name + ": площадок " + landings + ", этажей " + shaft.FloorCount);
                    if (shaft.Car == null)
                        problems.Add(site.name + ": у шахты нет кабины");
                    if (shaft.FloorCount != info.FloorCount)
                        problems.Add(site.name + ": FloorCount индекса " + info.FloorCount +
                                     " ≠ шахты " + shaft.FloorCount);
                }
            }

            var house = site.transform.Find("House");
            if (house != null && house.GetComponentInChildren<DoorController>(true) == null)
                problems.Add(site.name + ": у дома нет двери");

            // Пересечения модулей (AABB) — стыковка не должна «залезать» друг в друга.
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

            problems.Add("[ok] " + site.name + " (tunnels " + checkedTunnels + ", floors " +
                         info.FloorCount + ", props " + info.PropCount + ", overlaps " +
                         (boxes.Count > 1 ? "проверено" : "—") + ")");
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

            // Дом — сам объект модуля; шахта лежит внутри одноимённой группы.
            Transform house = site.transform.Find("House");
            if (house != null)
                boxes.Add(new ModuleBox { Name = "House", Bounds = ComputeBounds(house.gameObject) });

            Transform shaftGroup = site.transform.Find("Shaft");
            if (shaftGroup != null)
            {
                foreach (Transform child in shaftGroup)
                    boxes.Add(new ModuleBox { Name = "Shaft", Bounds = ComputeBounds(child.gameObject) });
            }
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

        private static GameObject InstantiatePart(string prefabName, Transform parent, Vector3 localPos,
            float yaw, string instanceName, List<string> problems)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + prefabName + ".prefab");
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
                ". Рабочие сцены не изменяются.", MessageType.Info);

            using (new EditorGUILayout.HorizontalScope())
            {
                _settings.Seed = EditorGUILayout.IntField("Seed", _settings.Seed);
                if (GUILayout.Button("Random", GUILayout.Width(70f)))
                    _settings.Seed = UnityEngine.Random.Range(100000, 999999);
            }

            _settings.TunnelCount = EditorGUILayout.IntSlider("Тоннелей", _settings.TunnelCount, 1, 3);
            _settings.MinSegments = EditorGUILayout.IntSlider("Сегментов, мин (4 м)", _settings.MinSegments, 2, 8);
            _settings.MaxSegments = EditorGUILayout.IntSlider("Сегментов, макс", _settings.MaxSegments,
                _settings.MinSegments, 8);
            _settings.MinFloors = EditorGUILayout.IntSlider("Этажей, мин", _settings.MinFloors, 2, 6);
            _settings.MaxFloors = EditorGUILayout.IntSlider("Этажей, макс", _settings.MaxFloors,
                _settings.MinFloors, 6);
            _settings.PropsPerTunnel = EditorGUILayout.IntSlider("Пропсов в тоннеле", _settings.PropsPerTunnel, 0, 3);
            _settings.YardProps = EditorGUILayout.IntSlider("Пропсов во дворе", _settings.YardProps, 0, 14);
            _settings.BuildHouse = EditorGUILayout.Toggle("Дом", _settings.BuildHouse);
            _settings.BuildShaft = EditorGUILayout.Toggle("Шахта лифта", _settings.BuildShaft);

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
