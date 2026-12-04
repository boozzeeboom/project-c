#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using ProjectC.World.NpcPrimum;

namespace ProjectC.EditorTools.Npc
{
    /// <summary>
    /// T-FARM-NPC01: проверка фермерской толпы без Play Mode.
    /// Считает то же, что директор делает при спавне: якоря на навмеше каждой фермы,
    /// их разнос/высоты, каталог моделей/определений и корень в сцене.
    /// </summary>
    public static class PrimumFarmCrowdAudit
    {
        private const string ConfigPath = "Assets/_Project/Data/NPC/PrimumFarmCrowdConfig.asset";
        private const string CityConfigPath = "Assets/_Project/Data/NPC/PrimumCrowdConfig.asset";
        private const string WorldRootName = "WorldRoot_0_0";
        private const string FarmsRootName = "Primum_farms";
        private const string CrowdRootName = "PRIMUM_FARM_NPC_CROWD";

        [MenuItem("Tools/Project C/NPC/Primum Farm Crowd/0) Audit (no Play Mode)", priority = 309)]
        public static void Audit()
        {
            var sb = new StringBuilder();
            sb.AppendLine("═══ PRIMUM FARM CROWD AUDIT ═══");

            var config = AssetDatabase.LoadAssetAtPath<PrimumCrowdConfig>(ConfigPath);
            if (config == null)
            {
                Debug.LogError("[PrimumFarmCrowdAudit] Нет конфига " + ConfigPath + " — сначала пункт 1) Build.");
                return;
            }

            AuditConfig(sb, config);
            AuditNames(sb, config);
            AuditCityCatalog(sb);
            AuditScene(sb, config);
            Debug.Log(sb.ToString());
        }

        private static void AuditConfig(StringBuilder sb, PrimumCrowdConfig config)
        {
            int nullDefs = 0;
            for (int i = 0; i < config.residentDefinitions.Length; i++)
                if (config.residentDefinitions[i] == null) nullDefs++;

            int badAvatar = 0, noRenderer = 0;
            for (int i = 0; i < config.modelCatalog.Length; i++)
            {
                var model = config.modelCatalog[i];
                if (model == null) continue;
                var animator = model.GetComponentInChildren<Animator>(true);
                if (animator == null || animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman)
                    badAvatar++;
                if (model.GetComponentsInChildren<Renderer>(true).Length == 0) noRenderer++;
            }

            sb.AppendLine($"[config] targetCount={config.targetCount} (зоны={PrimumFarmCrowdBuilder.TotalTarget}) " +
                          $"моделей={config.modelCatalog.Length} определений={config.residentDefinitions.Length} пустых={nullDefs}");
            sb.AppendLine($"[models] плохой humanoid-аватар={badAvatar} без renderer={noRenderer} " +
                          $"childScale={config.childModelScale:F2}");
            sb.AppendLine($"[config] template={(config.npcTemplate != null ? config.npcTemplate.name : "NULL")} " +
                          $"female={(config.animatorControllerFemale != null ? config.animatorControllerFemale.name : "NULL")} " +
                          $"male={(config.animatorControllerMale != null ? config.animatorControllerMale.name : "NULL")}");
        }

        /// <summary>Сверка имени с моделью: М-модель → мужское имя, Ж-модель → женское, Child → нейтральное.</summary>
        private static void AuditNames(StringBuilder sb, PrimumCrowdConfig config)
        {
            var models = config.modelCatalog;
            var defs = config.residentDefinitions;
            if (models == null || models.Length == 0 || defs == null || defs.Length == 0)
            {
                sb.AppendLine("[names] нет моделей/определений — сверка имён пропущена.");
                return;
            }

            int male = 0, female = 0, neutral = 0, bad = 0, intl = 0, duplicates = 0;
            var seen = new HashSet<string>();
            string badSample = null, maleSample = null, femaleSample = null, neutralSample = null;

            for (int i = 0; i < defs.Length; i++)
            {
                var def = defs[i];
                if (def == null || string.IsNullOrEmpty(def.displayName)) continue;

                var gender = PrimumCrowdBuilder.ResolveModelGender(models[i % models.Length]);
                switch (gender)
                {
                    case PrimumCrowdBuilder.NpcModelGender.Male: male++; if (maleSample == null) maleSample = def.displayName; break;
                    case PrimumCrowdBuilder.NpcModelGender.Female: female++; if (femaleSample == null) femaleSample = def.displayName; break;
                    default: neutral++; if (neutralSample == null) neutralSample = def.displayName; break;
                }

                if (!PrimumCrowdBuilder.NameMatchesGender(def.displayName, gender))
                {
                    bad++;
                    if (badSample == null)
                        badSample = $"{models[i % models.Length].name} → {def.displayName} (ждём {gender})";
                }
                if (PrimumCrowdBuilder.IsInternationalName(def.displayName)) intl++;
                if (!seen.Add(def.displayName)) duplicates++;
            }

            sb.AppendLine($"[names] моделей: М={male} Ж={female} Child={neutral}; " +
                          $"несоответствий полу={bad}; международных имён={intl}/{seen.Count}; дублей={duplicates}");
            if (badSample != null) sb.AppendLine($"[names] ВНИМАНИЕ: {badSample}");
            sb.AppendLine($"[names] примеры: М='{maleSample}' Ж='{femaleSample}' Child='{neutralSample}'");
        }

        private static void AuditCityCatalog(StringBuilder sb)
        {
            var city = AssetDatabase.LoadAssetAtPath<PrimumCrowdConfig>(CityConfigPath);
            if (city == null) { sb.AppendLine("[city] конфиг города не найден."); return; }

            int farmers = 0;
            for (int i = 0; i < city.modelCatalog.Length; i++)
            {
                if (city.modelCatalog[i] == null) continue;
                if (PrimumCrowdBuilder.IsFarmerModel(AssetDatabase.GetAssetPath(city.modelCatalog[i]))) farmers++;
            }

            sb.AppendLine($"[city] моделей={city.modelCatalog.Length} фермерских в городе={farmers}" +
                          (farmers > 0 ? " (ВНИМАНИЕ: город должен быть без Farmer*)" : " (ок)"));
        }

        private static void AuditScene(StringBuilder sb, PrimumCrowdConfig config)
        {
            var worldRoot = PrimumFarmCrowdBuilder.FindLoadedWorldRoot();
            if (worldRoot == null)
            {
                sb.AppendLine($"[scene] {WorldRootName} не найден — открой WorldScene_0_0.");
                return;
            }

            var crowd = worldRoot.transform.Find(CrowdRootName);
            if (crowd == null)
            {
                sb.AppendLine($"[scene] {CrowdRootName} НЕ найден (пункт 2) Place root). Спавна ферм не будет.");
            }
            else
            {
                var director = crowd.GetComponent<PrimumNpcCrowdDirector>();
                sb.AppendLine($"[scene] {CrowdRootName}: director={(director != null ? "OK" : "НЕТ")} " +
                              $"zone={(director != null ? director.Zone.ToString() : "-")} " +
                              $"config={(director != null && director.Config != null ? director.Config.name : "NULL")} " +
                              $"target={(director != null ? director.TargetCount : 0)}");
            }

            var farms = worldRoot.transform.Find(FarmsRootName);
            if (farms == null) { sb.AppendLine($"[scene] нет {FarmsRootName}."); return; }

            var anchors = new List<Vector3>();
            int total = 0;
            for (int z = 0; z < PrimumFarmCrowdBuilder.Zones.Length; z++)
            {
                var spec = PrimumFarmCrowdBuilder.Zones[z];
                var farm = PrimumFarmCrowdBuilder.FindFarm(farms, spec.RootName);
                if (farm == null) { sb.AppendLine($"[{spec.Id}] корень '{spec.RootName}' НЕ найден."); continue; }

                int seed = StableHash(spec.Id) ^ 0x5F356495;
                int found = PrimumCrowdAnchorSampler.SampleFarmAnchors(farm, spec.Target, seed, anchors);
                total += found;

                float minY = float.MaxValue, maxY = float.MinValue, minPair = float.MaxValue;
                for (int i = 0; i < anchors.Count; i++)
                {
                    minY = Mathf.Min(minY, anchors[i].y);
                    maxY = Mathf.Max(maxY, anchors[i].y);
                    for (int j = i + 1; j < anchors.Count; j++)
                    {
                        float d = Vector3.Distance(anchors[i], anchors[j]);
                        if (d < minPair) minPair = d;
                    }
                }

                sb.AppendLine($"[{spec.Id}] anchors={found}/{spec.Target} " +
                              $"y=[{(anchors.Count > 0 ? minY.ToString("F1") : "-")}..{(anchors.Count > 0 ? maxY.ToString("F1") : "-")}] " +
                              $"minPair={(anchors.Count > 1 ? minPair.ToString("F1") : "-")} " +
                              $"farmPos={farm.position.ToString("F0")}");
            }

            sb.AppendLine($"[scene] anchors total={total}/{PrimumFarmCrowdBuilder.TotalTarget}");
        }

        private static int StableHash(string value)
        {
            unchecked
            {
                int hash = 17;
                for (int i = 0; i < value.Length; i++) hash = hash * 31 + value[i];
                return hash & 0x7FFFFFFF;
            }
        }
    }
}
#endif
