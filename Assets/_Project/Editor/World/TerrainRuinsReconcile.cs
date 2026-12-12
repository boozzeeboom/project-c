// TerrainRuinsReconcile.cs (T-WATER05) — сверка запечённых руин низин с новым террейном:
// пересадить (грунт просел, но суша), деактивировать (грунт ниже SEA+50), оставить.
// Меню: ProjectC/World/Water/Ruins Reconcile Preview | Apply. План: 05_RUINS_AND_LOW_LAND.md.
#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectC.World.VeilFactory;

namespace ProjectC.EditorTools.WorldWater
{
    public static class TerrainRuinsReconcile
    {
        private const string TerrainGuid = "196ca9d2684de5f4db5e95878bf42e80";
        private const string BackupScenePath = "Assets/_Project/Scenes/World/WorldScene_0_0_backup_TWATER02.unity";
        private const float SeaLevel = 450f;

        private struct Row { public Transform tr; public float ground, delta, slope; public int action; } // 0=ok 1=reseat 2=deactivate

        [MenuItem("ProjectC/World/Water/Ruins Reconcile Preview")]
        public static void Preview() => Run(false);

        [MenuItem("ProjectC/World/Water/Ruins Reconcile Apply")]
        public static void Apply() => Run(true);

        private static void Run(bool apply)
        {
            string path = AssetDatabase.GUIDToAssetPath(TerrainGuid);
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            var terrainGo = GameObject.Find("Terrain_0_0");
            var ruins = GameObject.Find("RuinsValleys");
            if (data == null || terrainGo == null || ruins == null)
            {
                Debug.LogError("[RuinsReconcile] Нужны загруженные WorldScene_0_0 с Terrain_0_0 и RuinsValleys.");
                return;
            }
            if (apply && AssetDatabase.LoadAssetAtPath<Object>(BackupScenePath) == null)
            {
                Debug.LogError("[RuinsReconcile] APPLY ЗАПРЕЩЁН: нет бэкапа сцены " + BackupScenePath + " (гейт T-WATER05).");
                return;
            }

            Vector3 origin = terrainGo.transform.position;
            var rows = new List<Row>();
            int nReseat = 0, nDeact = 0, nOk = 0;
            for (int i = 0; i < ruins.transform.childCount; i++)
            {
                Transform tr = ruins.transform.GetChild(i);
                Vector3 p = tr.position;
                float ground = VeilFactoryTerrainSampler.SampleWorld(data, origin, p.x, p.z);
                float s = 25f;
                float gx = VeilFactoryTerrainSampler.SampleWorld(data, origin, p.x + s, p.z) - VeilFactoryTerrainSampler.SampleWorld(data, origin, p.x - s, p.z);
                float gz = VeilFactoryTerrainSampler.SampleWorld(data, origin, p.x, p.z + s) - VeilFactoryTerrainSampler.SampleWorld(data, origin, p.x, p.z - s);
                float slope = Mathf.Sqrt(gx * gx + gz * gz) / (2f * s);

                var rends = tr.GetComponentsInChildren<Renderer>();
                float boundsMinY = p.y, boundsSizeY = 0f;
                if (rends.Length > 0)
                {
                    Bounds b = rends[0].bounds;
                    for (int k = 1; k < rends.Length; k++) { b.Encapsulate(rends[k].bounds.min); b.Encapsulate(rends[k].bounds.max); }
                    boundsMinY = b.min.y;
                    boundsSizeY = b.size.y;
                }
                float burial = 0.3f + 0.12f * boundsSizeY;
                float delta = ground - boundsMinY - burial;

                int action;
                if (!tr.gameObject.activeSelf) action = 0;
                else if (ground < SeaLevel + 50f) { action = 2; nDeact++; }
                else if (Mathf.Abs(delta) > 0.5f) { action = 1; nReseat++; }
                else { action = 0; nOk++; }
                rows.Add(new Row { tr = tr, ground = ground, delta = delta, slope = slope, action = action });
            }

            var sb = new StringBuilder();
            sb.AppendLine("name|ground|delta|slope|action");
            foreach (var r in rows)
                sb.AppendLine($"{r.tr.name}|{r.ground:F1}|{r.delta:F2}|{r.slope:F3}|{r.action}");
            string csv = Path.GetFullPath("Temp/ruins_reconcile_preview.csv");
            File.WriteAllText(csv, sb.ToString());
            Debug.Log($"[RuinsReconcile] apply={apply} всего={rows.Count} ok={nOk} пересадить={nReseat} деактивировать={nDeact} | CSV: {csv}");
            if (!apply) return;

            int changed = 0;
            foreach (var r in rows)
            {
                if (r.action == 2) { r.tr.gameObject.SetActive(false); changed++; }
                else if (r.action == 1)
                {
                    Vector3 p = r.tr.position;
                    p.y += r.delta;
                    r.tr.position = p;
                    changed++;
                }
            }
            if (changed == 0) { Debug.Log("[RuinsReconcile] Изменений не потребовалось, сцена не сохраняется."); return; }
            var scene = ruins.scene;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[RuinsReconcile] Применено изменений: {changed}. Сцена сохранена; нужен Bake каталога (layoutHash).");
        }
    }
}
#endif
