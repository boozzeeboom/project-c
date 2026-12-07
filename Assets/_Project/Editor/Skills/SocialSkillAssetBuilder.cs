// Project C: Social Skills — T-SOC-50
// Editor-генератор 50 SkillNodeConfig-ассетов социальных навыков из SocialSkillCatalog.
// Ассеты создаются/обновляются средствами Unity (GUID и .meta генерирует редактор),
// prerequisites связываются по object reference, а не по ручному YAML.

using System;
using System.Collections.Generic;
using System.Text;
using ProjectC.Skills;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Skills
{
    public static class SocialSkillAssetBuilder
    {
        private const string Folder = "Assets/_Project/Resources/Skills";
        private const string SocialIconPath = "Assets/_Project/UI/Icons/Skills/Categories/Icon_SkillCat_Social.png";
        [MenuItem("ProjectC/Skills/Rebuild Social Skill Assets (50)")]
        public static void Rebuild()
        {
            EnsureFolder();

            var byId = LoadExistingBySkillId();
            var icon = AssetDatabase.LoadAssetAtPath<Sprite>(SocialIconPath);
            if (icon == null)
                Debug.LogWarning($"[SocialSkillAssetBuilder] Иконка не найдена: {SocialIconPath}");

            var defs = SocialSkillCatalog.All;
            var created = 0;
            var updated = 0;

            // 1) Создать/обновить ассеты без prerequisites (ссылки разрешим после).
            foreach (var def in defs)
            {
                var cfg = GetOrCreate(def, byId, ref created, ref updated);
                if (cfg == null) continue;
                ApplyFields(cfg, def, icon);
            }

            // 2) Связать prerequisites по object reference.
            foreach (var def in defs)
            {
                if (!byId.TryGetValue(def.Id, out var cfg) || cfg == null) continue;
                var prereqs = new List<SkillNodeConfig>(def.Prereqs.Length);
                foreach (var prereqId in def.Prereqs)
                {
                    if (byId.TryGetValue(prereqId, out var prereq) && prereq != null)
                        prereqs.Add(prereq);
                    else
                        Debug.LogError($"[SocialSkillAssetBuilder] {def.Id}: prerequisite не найден — '{prereqId}'");
                }
                cfg.prerequisites = prereqs.ToArray();
                EditorUtility.SetDirty(cfg);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[SocialSkillAssetBuilder] Готово: создано {created}, обновлено {updated}, всего в каталоге {defs.Length}.");
            Validate();
        }

        [MenuItem("ProjectC/Skills/Validate Social Skill Assets (50)")]
        public static void ValidateMenu() => Validate();

        public static bool Validate()
        {
            var errors = new List<string>();
            var defs = SocialSkillCatalog.All;
            var byId = new Dictionary<string, SocialSkillCatalog.Def>(StringComparer.Ordinal);

            if (defs.Length != SocialSkillCatalog.ExpectedSkillCount)
                errors.Add($"В каталоге {defs.Length} навыков, ожидалось {SocialSkillCatalog.ExpectedSkillCount}.");

            foreach (var def in defs)
            {
                if (string.IsNullOrEmpty(def.Id)) { errors.Add("Пустой skillId в каталоге."); continue; }
                if (byId.ContainsKey(def.Id)) errors.Add($"Дублирующийся skillId: {def.Id}");
                else byId[def.Id] = def;

                foreach (var prereqId in def.Prereqs)
                    if (!Array.Exists(defs, d => d.Id == prereqId))
                        errors.Add($"{def.Id}: prerequisite '{prereqId}' отсутствует в каталоге.");

                foreach (var effect in def.Effects)
                {
                    if (SocialSkillService.DescribeEffect(effect.Id, effect.Value) == null &&
                        effect.Id != SocialSkillEffectId.ConstellationSight &&
                        effect.Id != SocialSkillEffectId.LegacyRecruitNpc)
                    {
                        errors.Add($"{def.Id}: неизвестный effect id '{effect.Id}'.");
                    }
                }
            }

            // Cycle detection (DFS).
            var state = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var def in defs)
                if (HasCycle(def.Id, byId, state, new List<string>(), errors)) break;

            // Assets on disk.
            var existing = LoadExistingBySkillId();
            foreach (var def in defs)
            {
                if (!existing.TryGetValue(def.Id, out var cfg) || cfg == null)
                {
                    errors.Add($"Нет ассета SkillNodeConfig для '{def.Id}' в {Folder}.");
                    continue;
                }

                if (cfg.socialGrade != def.Grade)
                    errors.Add($"{def.Id}: socialGrade={cfg.socialGrade}, ожидался {def.Grade}.");
                if (cfg.socialLine != LineId(def.Column))
                    errors.Add($"{def.Id}: socialLine='{cfg.socialLine}', ожидалась '{LineId(def.Column)}'.");

                if (cfg.effects == null || cfg.effects.Length != def.Effects.Length)
                {
                    errors.Add($"{def.Id}: effects={cfg.effects?.Length ?? 0}, ожидалось {def.Effects.Length}.");
                }
                else
                {
                    for (int i = 0; i < def.Effects.Length; i++)
                    {
                        if (cfg.effects[i].type != SkillEffect.Type.PassiveEffect ||
                            cfg.effects[i].stringParam != def.Effects[i].Id)
                        {
                            errors.Add($"{def.Id}: эффект #{i} не совпадает с каталогом.");
                        }
                    }
                }

                int actualPrereqs = cfg.prerequisites?.Length ?? 0;
                if (actualPrereqs != def.Prereqs.Length)
                    errors.Add($"{def.Id}: prerequisites={actualPrereqs}, ожидалось {def.Prereqs.Length}.");
            }

            if (errors.Count > 0)
            {
                var sb = new StringBuilder();
                sb.AppendLine($"[SocialSkillAssetBuilder] Валидация НЕ ПРОЙДЕНА ({errors.Count}):");
                foreach (var e in errors) sb.AppendLine(" • " + e);
                Debug.LogError(sb.ToString());
                return false;
            }

            Debug.Log($"[SocialSkillAssetBuilder] Валидация пройдена: {defs.Length} навыков, DAG без циклов, все ассеты на месте.");
            return true;
        }

        // ============================================================
        // Internals
        // ============================================================

        private static bool HasCycle(
            string id,
            Dictionary<string, SocialSkillCatalog.Def> byId,
            Dictionary<string, int> state,
            List<string> stack,
            List<string> errors)
        {
            if (!byId.TryGetValue(id, out var def)) return false;
            if (state.TryGetValue(id, out var s))
            {
                if (s == 1)
                {
                    errors.Add($"Цикл prerequisites: {string.Join(" → ", stack)} → {id}");
                    return true;
                }
                if (s == 2) return false;
            }

            state[id] = 1;
            stack.Add(id);
            foreach (var prereq in def.Prereqs)
                if (HasCycle(prereq, byId, state, stack, errors)) return true;
            stack.RemoveAt(stack.Count - 1);
            state[id] = 2;
            return false;
        }

        private static Dictionary<string, SkillNodeConfig> LoadExistingBySkillId()
        {
            var result = new Dictionary<string, SkillNodeConfig>(StringComparer.Ordinal);
            var guids = AssetDatabase.FindAssets("t:SkillNodeConfig", new[] { Folder });
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var cfg = AssetDatabase.LoadAssetAtPath<SkillNodeConfig>(path);
                if (cfg == null || string.IsNullOrEmpty(cfg.skillId)) continue;
                if (!result.ContainsKey(cfg.skillId)) result[cfg.skillId] = cfg;
            }
            return result;
        }

        private static SkillNodeConfig GetOrCreate(
            SocialSkillCatalog.Def def,
            Dictionary<string, SkillNodeConfig> byId,
            ref int created,
            ref int updated)
        {
            if (byId.TryGetValue(def.Id, out var existing) && existing != null)
            {
                updated++;
                return existing;
            }

            var fileName = "Skill_" + ToAssetName(def.Id) + ".asset";
            var path = AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{fileName}");
            var cfg = ScriptableObject.CreateInstance<SkillNodeConfig>();
            cfg.skillId = def.Id;
            AssetDatabase.CreateAsset(cfg, path);
            byId[def.Id] = cfg;
            created++;
            return cfg;
        }

        private static string ToAssetName(string skillId)
        {
            var parts = skillId.Split('_');
            var sb = new StringBuilder();
            foreach (var part in parts)
            {
                if (part.Length == 0) continue;
                sb.Append(char.ToUpperInvariant(part[0]));
                if (part.Length > 1) sb.Append(part, 1, part.Length - 1);
            }
            return sb.ToString();
        }

        private static void ApplyFields(SkillNodeConfig cfg, SocialSkillCatalog.Def def, Sprite icon)
        {
            cfg.skillId = def.Id;
            cfg.displayName = def.Name;
            cfg.description = def.Description;
            if (icon != null) cfg.icon = icon;

            cfg.category = SkillCategory.Social;
            cfg.discipline = CombatDiscipline.None;
            cfg.subtype = CombatSubtype.None;
            cfg.requiredWeaponMask = ProjectC.Equipment.WeaponClassMask.None;

            cfg.isActive = false;
            cfg.cooldownSeconds = 0.5f;
            cfg.knowledgeUnlockType = KnowledgeUnlockType.Hidden;
            cfg.knowledgeUnlockId = string.Empty;
            cfg.knowledgeUnlockDescription = BuildUnlockHint(def);

            cfg.treeX = def.Column * SocialSkillCatalog.TreeColumnStep;
            cfg.treeY = def.Row * SocialSkillCatalog.TreeRowStep;
            cfg.socialLine = LineId(def.Column);
            cfg.socialGrade = Mathf.Clamp(def.Grade, 1, 5);

            var effects = new SkillEffect[def.Effects.Length];
            for (int i = 0; i < def.Effects.Length; i++)
            {
                var e = def.Effects[i];
                effects[i] = SkillEffect.Passive(e.Id, e.Value);
            }
            cfg.effects = effects;

            var so = new SerializedObject(cfg);
            so.Update();
            so.FindProperty("_learnXpCost").floatValue = def.Xp;
            so.FindProperty("_requiredStrengthTier").intValue = 0;
            so.FindProperty("_requiredDexterityTier").intValue = 0;
            so.FindProperty("_requiredIntelligenceTier").intValue = def.IntTier;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(cfg);
        }

        private static string BuildUnlockHint(SocialSkillCatalog.Def def)
        {
            if (def.Prereqs == null || def.Prereqs.Length == 0) return string.Empty;
            var names = new List<string>(def.Prereqs.Length);
            foreach (var id in def.Prereqs)
            {
                var other = Array.Find(SocialSkillCatalog.All, d => d.Id == id);
                names.Add(other != null ? other.Name : id);
            }
            return "Открывается после изучения: " + string.Join(", ", names) + ".";
        }

        private static string LineId(int column)
        {
            switch (column)
            {
                case SocialSkillCatalog.ColumnRhetoric: return "rhetoric";
                case SocialSkillCatalog.ColumnCommerce: return "commerce";
                case SocialSkillCatalog.ColumnContacts: return "contacts";
                case SocialSkillCatalog.ColumnScholarship: return "scholarship";
                case SocialSkillCatalog.ColumnCartography: return "cartography";
                case SocialSkillCatalog.ColumnPiloting: return "piloting";
                case SocialSkillCatalog.ColumnComms: return "comms";
                case SocialSkillCatalog.ColumnCrafting: return "crafting";
                case SocialSkillCatalog.ColumnMining: return "mining";
                case SocialSkillCatalog.ColumnCompanions: return "companions";
                case SocialSkillCatalog.ColumnSurvival: return "survival";
                default: return string.Empty;
            }
        }

        private static void EnsureFolder()
        {
            if (AssetDatabase.IsValidFolder(Folder)) return;
            AssetDatabase.CreateFolder("Assets/_Project/Resources", "Skills");
        }
    }
}
