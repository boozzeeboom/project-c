// VeilFactoryWorldSetup.cs (T-VEIL01)
// Меню: ProjectC/Stations/Veil Factory/8. Sync World Resources
//
// Копирует префабы заводов в Resources/World/VeilFactories (ленивая загрузка
// из VeilFactoryWorldSpawner) и создаёт конфиг раскладки. Копии — генерируемые:
// канонические префабы остаются в Prefabs/Stations/VeilFactory/Factories.
// Тот же Sync вызывается перед билдом, чтобы копии не разъехались.

#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using ProjectC.World.VeilFactory;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ProjectC.EditorTools.Stations
{
    public static class VeilFactoryWorldSetup
    {
        /// <summary>Terrain_0_0 в WorldScene_0_0 (docs/world/terrain/README.md).</summary>
        private const string TerrainGuid = "196ca9d2684de5f4db5e95878bf42e80";
        private const float TerrainWorldY = 0f; // T-WATER02: origin Terrain_0_0 сдвинут 600->0 (size.y 4400->5000)

        private const string FactoriesDir = "Assets/_Project/Prefabs/Stations/VeilFactory/Factories";
        private const string ResourcesDir = "Assets/_Project/Resources/World/VeilFactories";
        private const string ConfigPath = ResourcesDir + "/VeilFactoryWorldConfig.asset";

        private static readonly string[] PrefabNames =
        {
            "VeilFactory_Mega_01",
            "VeilFactory_B_01",
            "VeilFactory_C_01",
            "VeilFactory_D_01",
        };

        [MenuItem("ProjectC/Stations/Veil Factory/8. Sync World Resources", false, 337)]
        public static void Sync()
        {
            EnsureFolder(ResourcesDir);

            int copied = 0;
            foreach (string prefabName in PrefabNames)
            {
                string source = FactoriesDir + "/" + prefabName + ".prefab";
                string target = ResourcesDir + "/" + prefabName + ".prefab";
                if (!File.Exists(Path.GetFullPath(source)))
                {
                    Debug.LogWarning("[VeilWorld] Нет префаба для Resources: " + source +
                                     " (соберите его меню 3/6)");
                    continue;
                }

                if (File.Exists(Path.GetFullPath(target)))
                    AssetDatabase.DeleteAsset(target);

                if (!AssetDatabase.CopyAsset(source, target))
                {
                    Debug.LogError("[VeilWorld] Не скопирован " + source + " -> " + target);
                    continue;
                }
                copied++;
            }

            var config = AssetDatabase.LoadAssetAtPath<VeilFactoryWorldConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<VeilFactoryWorldConfig>();
                config.configVersion = VeilFactoryWorldConfig.CurrentConfigVersion;
                AssetDatabase.CreateAsset(config, ConfigPath);
                Debug.Log("[VeilWorld] Создан конфиг раскладки: " + ConfigPath);
            }
            else if (config.configVersion != VeilFactoryWorldConfig.CurrentConfigVersion)
            {
                // Дефолты поменялись — перезаливаем, иначе в ассете останутся старые
                // пороги и превью/рантайм будут расходиться с кодом.
                var defaults = ScriptableObject.CreateInstance<VeilFactoryWorldConfig>();
                defaults.name = config.name;
                defaults.configVersion = VeilFactoryWorldConfig.CurrentConfigVersion;
                EditorUtility.CopySerialized(defaults, config);
                Object.DestroyImmediate(defaults);
                Debug.Log($"[VeilWorld] Конфиг обновлён до версии {VeilFactoryWorldConfig.CurrentConfigVersion}.");
            }
            else
            {
                EditorUtility.SetDirty(config);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[VeilWorld] Resources: {copied}/{PrefabNames.Length} префабов, конфиг {ConfigPath}");
        }

        /// <summary>
        /// Сухой прогон раскладки на настоящем TerrainData — без Play Mode и без
        /// открытия сцены. Пишет Temp/veil_sites_preview.csv и итог в консоль.
        /// Проверку занятости (коллайдеры города) пропускает: сцена не загружена.
        /// </summary>
        [MenuItem("ProjectC/Stations/Veil Factory/9. Preview World Sites (log)", false, 338)]
        public static void PreviewWorldSites()
        {
            var config = AssetDatabase.LoadAssetAtPath<VeilFactoryWorldConfig>(ConfigPath);
            if (config == null)
            {
                Debug.LogError("[VeilWorld] Нет конфига: сначала 8. Sync World Resources.");
                return;
            }

            string terrainPath = AssetDatabase.GUIDToAssetPath(TerrainGuid);
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(terrainPath);
            if (data == null)
            {
                Debug.LogError("[VeilWorld] Не найден TerrainData по GUID " + TerrainGuid);
                return;
            }

            var origin = new Vector3(0f, TerrainWorldY, 0f);
            Vector3 size = data.size;

            List<VeilFactorySiteScanner.Site> sites = VeilFactorySiteScanner.Scan(
                origin, size, config,
                (x, z) => VeilFactoryTerrainSampler.SampleWorld(data, origin, x, z),
                null,
                out VeilFactorySiteScanner.Stats stats);

            float minY = float.MaxValue;
            float maxY = float.MinValue;
            float sumBasin = 0f;
            float sumRelief = 0f;
            float maxSlope = 0f;
            float maxRelief = 0f;
            var perVariant = new int[Mathf.Max(1, config.prefabNames != null ? config.prefabNames.Length : 1)];
            var sb = new StringBuilder();
            sb.AppendLine("x|y|z|variant|yaw|basinDepth|slope");
            foreach (VeilFactorySiteScanner.Site site in sites)
            {
                minY = Mathf.Min(minY, site.worldPos.y);
                maxY = Mathf.Max(maxY, site.worldPos.y);
                sumBasin += site.basinDepth;
                sumRelief += site.relief;
                maxSlope = Mathf.Max(maxSlope, site.slope);
                maxRelief = Mathf.Max(maxRelief, site.relief);
                if (site.variant >= 0 && site.variant < perVariant.Length) perVariant[site.variant]++;
                sb.AppendLine(string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "{0:0.0}|{1:0.0}|{2:0.0}|{3}|{4:0.0}|{5:0.0}|{6:0.000}",
                    site.worldPos.x, site.worldPos.y, site.worldPos.z,
                    site.variant, site.yaw, site.basinDepth, site.slope));
            }

            string csv = Path.GetFullPath("Temp/veil_sites_preview.csv");
            File.WriteAllText(csv, sb.ToString());

            string variants = string.Empty;
            for (int i = 0; i < perVariant.Length; i++) variants += $" #{i}:{perVariant[i]}";

            if (sites.Count == 0)
            {
                Debug.LogWarning($"[VeilWorld] Превью: площадок 0. Семплов {stats.heightSamples}, " +
                                 $"низин {stats.basins} (берег {stats.basinsCoastal}), уклон {stats.rejectedSlope}, " +
                                 $"занято {stats.rejectedOccupied}, интервал {stats.rejectedSpacing}, " +
                                 $"шанс {stats.rejectedChance}, ниже650 {stats.rejectedHeightLow}, вышеМакс {stats.rejectedHeightHigh}, " +
                                 $"берегОтказ {stats.rejectedShore}, низПятна {stats.rejectedLowFootprint}. Ослабьте пороги в конфиге.");
                return;
            }

            Debug.Log($"[VeilWorld] Превью раскладки: площадок {sites.Count} | низин {stats.basins} (берег {stats.basinsCoastal}) " +
                      $"| уклон {stats.rejectedSlope} | интервал {stats.rejectedSpacing} " +
                      $"| шанс {stats.rejectedChance} | ниже650 {stats.rejectedHeightLow} | берегОтказ {stats.rejectedShore} | низПятна {stats.rejectedLowFootprint} " +
                      $"| Y {minY:0}…{maxY:0} | средняя глубина чаши {sumBasin / sites.Count:0} м " +
                      $"| средний перепад пятна {sumRelief / sites.Count:0} м (макс {maxRelief:0}) " +
                      $"| макс. уклон {maxSlope:0.000} | варианты{variants} | CSV: {csv}");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent)) return;
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }

    /// <summary>Перед билдом обновляем копии в Resources, иначе в сборку уйдёт старое.</summary>
    public sealed class VeilFactoryWorldPrebuild : IPreprocessBuildWithReport
    {
        public int callbackOrder => 60;

        public void OnPreprocessBuild(BuildReport report)
        {
            VeilFactoryWorldSetup.Sync();
        }
    }
}
#endif
