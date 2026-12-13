// HimalayaEastStructure.cs (T-HIMALAYA01 этап 3) — структура сцены: все якоря станций
// Station_* под одним родителем HimalayaEast_Stations. Меню: ProjectC/World/Himalaya East/9.

using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectC.EditorTools.HimalayaEast
{
    public static partial class HimalayaEastBuilder
    {
        internal const string StationsContainerName = "HimalayaEast_Stations";

        /// <summary>Родитель станций под WorldRoot_0_0 (создаётся при create=true).</summary>
        internal static Transform StationsParent(Transform worldRoot, bool create)
        {
            var existing = worldRoot.Find(StationsContainerName);
            if (existing != null) return existing;
            if (!create) return null;
            var go = new GameObject(StationsContainerName);
            go.transform.SetParent(worldRoot, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            return go.transform;
        }

        /// <summary>Найти якорь станции по коду фермы ("1-0") под родителем станций
        /// (фолбэк — прямой ребёнок WorldRoot, до репарента/частичных состояний).</summary>
        internal static Transform FindStationAnchor(Transform worldRoot, string code)
        {
            string name = "Station_" + code.Replace("-", "_");
            var parent = StationsParent(worldRoot, false);
            if (parent != null)
            {
                var under = parent.Find(name);
                if (under != null) return under;
            }
            return worldRoot.Find(name);
        }

        [MenuItem("ProjectC/World/Himalaya East/9. Structure Stations (one parent)", false, 9)]
        public static void StructureStationsMenu()
        {
            Debug.Log(StructureStations());
        }

        /// <summary>Пересадить все прямые Station_* под HimalayaEast_Stations (мировые позы
        /// не меняются). Ссылки маршрутов на трансформы якорей репарент не ломает.</summary>
        public static string StructureStations()
        {
            var worldRoot = GameObject.Find("WorldRoot_0_0");
            if (worldRoot == null) return "[HimalayaEast] ERROR: WorldRoot_0_0 не найден";
            var parent = StationsParent(worldRoot.transform, true);
            var toMove = new List<Transform>();
            foreach (Transform t in worldRoot.transform)
                if (t.name.StartsWith("Station_")) toMove.Add(t);
            foreach (var t in toMove) t.SetParent(parent, true);

            int underParent = 0;
            foreach (Transform t in parent)
                if (t.name.StartsWith("Station_")) underParent++;
            int directLeft = 0;
            foreach (Transform t in worldRoot.transform)
                if (t.name.StartsWith("Station_")) directLeft++;

            EditorSceneManager.MarkSceneDirty(worldRoot.scene);
            EditorSceneManager.SaveScene(worldRoot.scene);
            return $"[HimalayaEast] StructureStations: перенесено={toMove.Count}, под {StationsContainerName}={underParent}, прямых под WorldRoot осталось={directLeft}";
        }
    }
}
