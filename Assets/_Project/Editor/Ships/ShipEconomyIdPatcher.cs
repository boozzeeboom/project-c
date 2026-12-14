using System;
using System.Collections.Generic;
using ProjectC.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectC.EditorTools.Ships
{
    /// <summary>
    /// T-ECON06: стабильный economy-GUID кораблей. GUID ставится ОДИН РАЗ на инстанс сцены
    /// (ShipController._economyShipId); на префабах поле обязано оставаться пустым — префаб
    /// переиспользуется несколькими инстансами, и общий GUID = общий груз/бюджет.
    /// Меню: ProjectC/Trade/Ship Economy GUID/Validate — read-only отчёт (пустые/дубли/непустые префабы);
    /// Assign Missing GUIDs — назначает недостающие и помечает сцены dirty (сохранение — за пользователем/вызывающим).
    /// Гейт пайплайна: Validate обязан быть чистым перед коммитом правок сцены с кораблями.
    /// </summary>
    public static class ShipEconomyIdPatcher
    {
        private const string EconomyIdProperty = "_economyShipId";

        [MenuItem("ProjectC/Trade/Ship Economy GUID/Validate")]
        public static void ValidateMenu()
        {
            Debug.Log(ValidateReport());
        }

        [MenuItem("ProjectC/Trade/Ship Economy GUID/Assign Missing GUIDs")]
        public static void AssignMenu()
        {
            int assigned = AssignMissingGuids();
            Debug.Log($"[ShipEconomyIdPatcher] assigned={assigned}. Сцены помечены dirty — сохраните их (Ctrl+S / File>Save).");
        }

        /// <summary>Read-only отчёт: всего кораблей в загруженных сценах, пустых GUID, дублей, непустых префабов.</summary>
        public static string ValidateReport()
        {
            var ships = CollectLoadedShips(out var scenes);
            var errors = new List<string>();
            var byKey = new Dictionary<string, List<string>>();
            int empty = 0;

            foreach (var sc in ships)
            {
                string id = GetEconomyId(sc);
                string label = Describe(sc);
                if (string.IsNullOrWhiteSpace(id))
                {
                    empty++;
                    errors.Add($"EMPTY {label}");
                    continue;
                }
                if (!byKey.TryGetValue(id, out var list)) { list = new List<string>(); byKey[id] = list; }
                list.Add(label);
            }

            foreach (var kv in byKey)
            {
                if (kv.Value.Count > 1)
                    errors.Add($"DUPLICATE '{kv.Key}': {string.Join(", ", kv.Value)}");
            }

            var checkedPrefabs = new HashSet<string>();
            foreach (var sc in ships)
            {
                string prefabPath = GetSourcePrefabPath(sc);
                if (string.IsNullOrEmpty(prefabPath) || !checkedPrefabs.Add(prefabPath)) continue;
                if (PrefabHasEconomyId(prefabPath, out string prefabId))
                    errors.Add($"PREFAB-NONEMPTY '{prefabPath}' already has '{prefabId}' — GUID живёт только на инстансах сцены");
            }

            string summary = $"[ShipEconomyIdPatcher] validate: scenes={scenes.Count} ships={ships.Count} empty={empty} duplicates={CountDuplicates(byKey)} errors={errors.Count}";
            foreach (var e in errors)
                Debug.LogError($"[ShipEconomyIdPatcher] {e}");
            return summary;
        }

        /// <summary>Назначает GUID инстансам без него (идемпотентно), сцены помечает dirty, НЕ сохраняет.</summary>
        public static int AssignMissingGuids()
        {
            var ships = CollectLoadedShips(out _);
            var used = new HashSet<string>();
            foreach (var sc in ships)
            {
                string id = GetEconomyId(sc);
                if (!string.IsNullOrWhiteSpace(id)) used.Add(id.Trim());
            }

            int assigned = 0;
            var dirtyScenes = new HashSet<Scene>();
            foreach (var sc in ships)
            {
                if (!string.IsNullOrWhiteSpace(GetEconomyId(sc))) continue;

                string guid;
                do { guid = Guid.NewGuid().ToString("D"); } while (used.Contains(guid));
                used.Add(guid);

                var so = new SerializedObject(sc);
                var prop = so.FindProperty(EconomyIdProperty);
                if (prop == null)
                {
                    Debug.LogError($"[ShipEconomyIdPatcher] property '{EconomyIdProperty}' not found on {Describe(sc)}");
                    continue;
                }
                prop.stringValue = guid;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(sc);
                dirtyScenes.Add(sc.gameObject.scene);
                assigned++;
                Debug.Log($"[ShipEconomyIdPatcher] assigned {guid} -> {Describe(sc)}");
            }

            foreach (var scene in dirtyScenes)
                EditorSceneManager.MarkSceneDirty(scene);

            return assigned;
        }

        private static int CountDuplicates(Dictionary<string, List<string>> byKey)
        {
            int n = 0;
            foreach (var kv in byKey)
                if (kv.Value.Count > 1) n++;
            return n;
        }

        private static List<ShipController> CollectLoadedShips(out List<Scene> scenes)
        {
            scenes = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded) scenes.Add(scene);
            }

            var result = new List<ShipController>();
            var all = UnityEngine.Object.FindObjectsByType<ShipController>(FindObjectsInactive.Include);
            foreach (var sc in all)
            {
                if (sc == null) continue;
                if (scenes.Contains(sc.gameObject.scene))
                    result.Add(sc);
            }
            result.Sort((a, b) => string.Compare(Describe(a), Describe(b), StringComparison.Ordinal));
            return result;
        }

        private static string GetEconomyId(ShipController sc)
        {
            var so = new SerializedObject(sc);
            var prop = so.FindProperty(EconomyIdProperty);
            return prop != null ? prop.stringValue : null;
        }

        private static string GetSourcePrefabPath(ShipController sc)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromSource(sc.gameObject);
            if (source == null) return null;
            return AssetDatabase.GetAssetPath(source);
        }

        private static bool PrefabHasEconomyId(string prefabPath, out string economyId)
        {
            economyId = null;
            GameObject root = null;
            try
            {
                root = PrefabUtility.LoadPrefabContents(prefabPath);
                var psc = root != null ? root.GetComponentInChildren<ShipController>(true) : null;
                if (psc == null) return false;
                economyId = GetEconomyId(psc);
                return !string.IsNullOrWhiteSpace(economyId);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ShipEconomyIdPatcher] prefab check failed for {prefabPath}: {e.Message}");
                return false;
            }
            finally
            {
                if (root != null) PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static string Describe(ShipController sc)
        {
            if (sc == null) return "<null>";
            return $"{sc.gameObject.scene.name}:{sc.name}";
        }
    }
}
