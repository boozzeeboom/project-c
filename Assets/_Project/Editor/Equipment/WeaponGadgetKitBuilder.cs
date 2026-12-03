// T-WPN04: оружие и гаджеты из decimated-арта (T-WPN03a).
// На каждый FBX — материал URP/Lit из *_Dec_BaseColor, visual-префаб пикапа,
// ItemData (WeaponItemData для оружия, ItemData для гаджетов/деталей),
// иконка-Sprite из Assets/Generated_Images (CL_F_*), запись в ItemRegistry.
// Идемпотентно: повторный запуск обновляет существующие ассеты.
// Сцены не трогает, Play Mode не запускает.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectC.Combat.Core;
using ProjectC.Equipment;
using ProjectC.Items;
using UnityEditor;
using UnityEngine;

namespace ProjectC.Editor.Equipment
{
    public static class WeaponGadgetKitBuilder
    {
        private const string WeaponSourceRoot = "Assets/Generated_Models_Rebaked_Decimated/03_Weapons";
        private const string GadgetSourceRoot = "Assets/Generated_Models_Rebaked_Decimated/04_Gadgets";
        private const string IconSourceRoot = "Assets/Generated_Images";
        private const string WeaponMaterialDir = "Assets/_Project/Materials/Weapons";
        private const string GadgetMaterialDir = "Assets/_Project/Materials/Gadgets";
        private const string WeaponPrefabDir = "Assets/_Project/Prefabs/Items/Weapons";
        private const string GadgetPrefabDir = "Assets/_Project/Prefabs/Items/Gadgets";
        private const string WeaponItemDir = "Assets/_Project/Resources/Equipment/Weapons";
        private const string WeaponComponentDir = "Assets/_Project/Resources/Equipment/Weapons/Components";
        private const string GadgetItemDir = "Assets/_Project/Resources/Equipment/Gadgets";
        private const string ItemRegistryPath = "Assets/_Project/Resources/Items/Data/ItemRegistry.asset";
        private const string ReportDir = "Tools/Blender/CharacterRetopo/_reports/weapon_gadget_items";

        private enum KitKind { Weapon, Gadget, Component, ViewOnly }

        private sealed class KitSpec
        {
            public string sourceRoot;
            public string modelName;
            public KitKind kind;
            public string displayName;
            public string description;
            public WeaponClass weaponClass;
            public WeaponHandling handling = WeaponHandling.Melee;
            public DamageDice dice = DamageDice.d6;
            public int baseDamage = 1;
            public int critModifier;
            public float range = 2f;
            public DamageType damageType = DamageType.Physical;
            public int tier = 1;
            public float weightKg = 1f;
            public int basePrice = 100;
            public float targetMaxDim = 1f;
            public string iconFile;
            public string assetStem;
        }

        private static readonly Dictionary<string, string> FamilyNoun = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "AXE", "топор" },
            { "SWORD", "меч" },
            { "GSWORD", "двуручный меч" },
            { "RAPIER", "рапира" },
            { "KNIFE", "нож" },
            { "CANE", "трость" },
            { "BOW", "лук" },
            { "XBOW", "арбалет" },
            { "PISTOL", "пистолет" },
        };

        private static readonly Dictionary<string, (string line, int tier, string adjective)> LineInfo =
            new Dictionary<string, (string, int, string)>(StringComparer.OrdinalIgnoreCase)
        {
            { "STEEL", ("Сталь", 1, "Стальной") },
            { "COMPOSITE", ("Композит", 2, "Композитный") },
            { "BRONZE", ("Бронза", 3, "Бронзовый") },
            { "AGRAV", ("Антиграв", 4, "Антиграв-") },
        };

        // Род существительного для согласования прилагательного.
        private static readonly Dictionary<string, bool> FamilyFeminine = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            { "RAPIER", true },
            { "CANE", true },
        };

        [MenuItem("Tools/Project C/Weapons/Build Weapon & Gadget Kits (Idempotent)")]
        public static void BuildAll()
        {
            EnsureFolders();
            FixFbxScale();
            BuildRange(0, int.MaxValue);
        }

        /// <summary>Собирает срез спецификаций (для пошагового запуска из редактора).</summary>
        public static int BuildRange(int start, int count)
        {
            if (start == 0) EnsureFolders();

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                Debug.LogError("[WeaponGadgetKitBuilder] Не найден URP/Lit shader.");
                return 0;
            }

            var specs = BuildSpecs();
            var iconMap = BuildIconMap();
            var items = new List<ItemData>();
            var report = new StringBuilder();
            int end = count >= specs.Count - start ? specs.Count : start + Mathf.Max(0, count);
            if (start < 0 || start >= specs.Count)
            {
                Debug.Log($"[WeaponGadgetKitBuilder] BuildRange: start={start} вне диапазона (всего {specs.Count}).");
                return start;
            }

            for (int i = start; i < end; i++)
            {
                var spec = specs[i];
                string err = BuildOne(spec, urpLit, iconMap, out ItemData item, out string iconName, out _);
                if (err != null)
                {
                    Debug.LogError($"[WeaponGadgetKitBuilder] {spec.modelName}: {err}");
                    continue;
                }
                if (item != null) items.Add(item);
                report.AppendLine($"| {spec.modelName} | {spec.kind} | {spec.displayName} | {iconName} | {PrefabPath(spec)} | {MaterialPath(spec)} | {spec.targetMaxDim:F3} |");
            }

            UpdateItemRegistryAppendOnly(items);
            AssetDatabase.SaveAssets();

            Directory.CreateDirectory(ReportDir);
            string chunkReport = $"{ReportDir}/chunk_{start}_{end - 1}.md";
            File.WriteAllText(chunkReport,
                "| Модель | Вид | Имя | Иконка | Префаб | Материал | Габарит, м |\n|---|---|---|---|---|---|---:|\n" + report,
                Encoding.UTF8);
            Debug.Log($"[WeaponGadgetKitBuilder] BuildRange {start}..{end - 1}: моделей {end - start}, предметов {items.Count}, всего {specs.Count}.");
            return end;
        }

        /// <summary>
        /// Собирает первые N ещё не собранных спецификаций. Состояние определяется по ассетам,
        /// поэтому вызов можно повторять из разных сессий редактора (пошаговая сборка).
        /// </summary>
        public static int BuildNextChunk(int count)
        {
            EnsureFolders();
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                Debug.LogError("[WeaponGadgetKitBuilder] Не найден URP/Lit shader.");
                return 0;
            }

            var specs = BuildSpecs();
            var iconMap = BuildIconMap();
            var items = new List<ItemData>();
            var report = new StringBuilder();
            int built = 0;

            foreach (var spec in specs)
            {
                if (IsComplete(spec)) continue;

                string err = BuildOne(spec, urpLit, iconMap, out ItemData item, out string iconName, out _);
                if (err != null)
                {
                    Debug.LogError($"[WeaponGadgetKitBuilder] {spec.modelName}: {err}");
                    continue;
                }
                if (item != null) items.Add(item);
                report.AppendLine($"| {spec.modelName} | {spec.kind} | {spec.displayName} | {iconName} | {PrefabPath(spec)} | {MaterialPath(spec)} | {spec.targetMaxDim:F3} |");
                built++;
                if (built >= Mathf.Max(1, count)) break;
            }

            if (built > 0)
            {
                UpdateItemRegistryAppendOnly(items);
                AssetDatabase.SaveAssets();
                Directory.CreateDirectory(ReportDir);
                File.WriteAllText($"{ReportDir}/chunk_{DateTime.Now:HHmmss}.md",
                    "| Модель | Вид | Имя | Иконка | Префаб | Материал | Габарит, м |\n|---|---|---|---|---|---|---:|\n" + report,
                    Encoding.UTF8);
            }
            Debug.Log($"[WeaponGadgetKitBuilder] BuildNextChunk: собрано {built}.");
            return built;
        }

        private static bool IsComplete(KitSpec spec)
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(spec)) == null) return false;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(spec)) == null) return false;
            if (spec.kind == KitKind.ViewOnly) return true;
            var item = AssetDatabase.LoadAssetAtPath<ItemData>(ItemPath(spec));
            return item != null && item.icon != null && item.visualPrefab != null;
        }

        [MenuItem("Tools/Project C/Weapons/Verify Weapon & Gadget Kits")]
        public static void Verify() => VerifyInternal(writeReport: true);

        private static void VerifyInternal(bool writeReport)
        {
            var specs = BuildSpecs();
            var iconMap = BuildIconMap();
            var sb = new StringBuilder();
            int ok = 0, problems = 0;

            foreach (var spec in specs)
            {
                var p = PrefabPath(spec);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                var renderers = prefab != null ? prefab.GetComponentsInChildren<MeshRenderer>(true) : Array.Empty<MeshRenderer>();
                bool prefabOk = prefab != null && renderers.Length > 0 && renderers[0].sharedMaterial != null &&
                                renderers[0].sharedMaterial.GetTexture("_BaseMap") != null;

                bool itemOk = true;
                string itemInfo = "—";
                if (spec.kind != KitKind.ViewOnly)
                {
                    var item = AssetDatabase.LoadAssetAtPath<ItemData>(ItemPath(spec));
                    itemOk = item != null && item.icon != null && item.visualPrefab != null &&
                             !string.IsNullOrEmpty(item.itemName);
                    itemInfo = item != null
                        ? $"item='{item.itemName}' icon={(item.icon != null ? "ok" : "NULL")} visual={(item.visualPrefab != null ? "ok" : "NULL")}"
                        : "item=NULL";
                }

                float size = 0f;
                if (prefabOk)
                {
                    var b = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                    size = Mathf.Max(b.size.x, b.size.y, b.size.z);
                }

                if (prefabOk && itemOk) ok++;
                else problems++;
                sb.AppendLine($"{spec.modelName}: prefab={(prefabOk ? "ok" : "FAIL")} {itemInfo} size={size:F3}");
            }

            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(ItemRegistryPath);
            int registered = 0;
            if (registry != null)
            {
                var registeredItems = new HashSet<ItemData>(registry.GetEntries().Where(e => e.item != null).Select(e => e.item));
                foreach (var spec in specs)
                {
                    if (spec.kind == KitKind.ViewOnly) continue;
                    var item = AssetDatabase.LoadAssetAtPath<ItemData>(ItemPath(spec));
                    if (item != null && registeredItems.Contains(item)) registered++;
                }
            }

            sb.AppendLine();
            sb.AppendLine($"ok={ok}, problems={problems}, registered={registered}, registryEntries={(registry != null ? registry.Count : -1)}");
            Debug.Log($"[WeaponGadgetKitBuilder] Verify: ok={ok}, problems={problems}, registered={registered}\n{sb}");

            if (writeReport)
            {
                Directory.CreateDirectory(ReportDir);
                File.WriteAllText($"{ReportDir}/verify.txt", sb.ToString(), Encoding.UTF8);
            }
        }

        private static string BuildOne(KitSpec spec, Shader urpLit, Dictionary<string, string> iconMap,
            out ItemData item, out string iconName, out float maxDim)
        {
            item = null;
            iconName = "—";
            maxDim = 0f;

            string fbxPath = FbxPath(spec);
            Mesh mesh = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Mesh>().FirstOrDefault();
            if (mesh == null) return "нет Mesh в FBX";

            string texPath = TexturePath(spec);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null) return $"нет текстуры {texPath}";

            maxDim = Mathf.Max(mesh.bounds.size.x, mesh.bounds.size.y, mesh.bounds.size.z);
            if (maxDim <= 0.0001f) return "нулевой габарит меша";
            float scale = spec.targetMaxDim / maxDim;

            Material mat = CreateOrUpdateMaterial(spec, urpLit, tex);
            GameObject prefab = CreateOrUpdateVisualPrefab(spec, mesh, mat, scale);
            if (prefab == null) return "префаб не сохранён";

            if (spec.kind == KitKind.ViewOnly)
            {
                iconName = "view-only";
                return null;
            }

            Sprite icon = null;
            string iconPath = ResolveIcon(spec, iconMap);
            if (!string.IsNullOrEmpty(iconPath))
            {
                ImportIconAsSprite(iconPath);
                icon = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
                iconName = Path.GetFileName(iconPath);
            }
            if (icon == null) return $"не найдена иконка для {spec.modelName}";

            item = CreateOrUpdateItem(spec, prefab, icon);
            return null;
        }

        private static Material CreateOrUpdateMaterial(KitSpec spec, Shader urpLit, Texture2D baseMap)
        {
            string matPath = MaterialPath(spec);
            string matName = Path.GetFileNameWithoutExtension(matPath);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(urpLit) { name = matName };
                AssetDatabase.CreateAsset(mat, matPath);
            }

            mat.shader = urpLit;
            mat.SetTexture("_BaseMap", baseMap);
            mat.SetColor("_BaseColor", Color.white);
            mat.mainTexture = baseMap;
            mat.color = Color.white;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.32f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.12f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject CreateOrUpdateVisualPrefab(KitSpec spec, Mesh mesh, Material mat, float scale)
        {
            string prefabPath = PrefabPath(spec);
            string rootName = Path.GetFileNameWithoutExtension(prefabPath);

            var root = new GameObject(rootName);
            try
            {
                root.transform.localPosition = Vector3.zero;
                root.transform.localRotation = Quaternion.identity;
                root.transform.localScale = Vector3.one;

                var child = new GameObject("Mesh");
                child.transform.SetParent(root.transform, false);
                child.transform.localPosition = Vector3.zero;
                // Конвенция T-ITEM-VIS01: FBX-модель лежит вдоль Z, пикап стоит по Y.
                child.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                child.transform.localScale = Vector3.one * scale;

                var mf = child.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;
                var mr = child.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;

                return PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static ItemData CreateOrUpdateItem(KitSpec spec, GameObject prefab, Sprite icon)
        {
            string path = ItemPath(spec);
            ItemData existing = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            bool wantWeapon = spec.kind == KitKind.Weapon;

            if (existing != null && wantWeapon != (existing is WeaponItemData))
            {
                AssetDatabase.DeleteAsset(path);
                existing = null;
            }

            ItemData item = existing;
            if (item == null)
            {
                item = wantWeapon
                    ? ScriptableObject.CreateInstance<WeaponItemData>()
                    : ScriptableObject.CreateInstance<ItemData>();
                PopulateItem(spec, item, prefab, icon);
                AssetDatabase.CreateAsset(item, path);
            }
            else
            {
                PopulateItem(spec, item, prefab, icon);
                EditorUtility.SetDirty(item);
            }
            return item;
        }

        private static void PopulateItem(KitSpec spec, ItemData item, GameObject prefab, Sprite icon)
        {
            bool isWeapon = spec.kind == KitKind.Weapon;
            item.itemName = spec.displayName;
            item.itemType = spec.kind == KitKind.Component ? ItemType.Tech : ItemType.Equipment;
            item.description = spec.description;
            item.icon = icon;
            item.equipSlot = isWeapon ? EquipSlot.WeaponMain : EquipSlot.None;
            item.maxStack = 1;
            item.weightKg = spec.weightKg;
            item.basePrice = spec.basePrice;
            item.visualPrefab = prefab;
            item.equippedVisualPrefab = null;
            item.attachBoneOverride = HumanBodyBones.LastBone;
            item.attachPositionOffset = Vector3.zero;
            item.attachRotationOffset = Vector3.zero;
            item.attachScale = Vector3.one;

            if (item is WeaponItemData weapon)
            {
                weapon.weaponClass = spec.weaponClass;
                weapon.handling = spec.handling;
                weapon.damageDice = spec.dice;
                weapon.baseDamage = spec.baseDamage;
                weapon.critModifier = spec.critModifier;
                weapon.range = spec.range;
                weapon.damageType = spec.damageType;
                weapon.explosionRadius = 0f;
                weapon.throwRange = 25f;
                weapon.fuseTimeSec = 0f;
                weapon.requiredProficiency = null;
                weapon.minTier = 0;
            }
        }

        private static void UpdateItemRegistryAppendOnly(List<ItemData> items)
        {
            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(ItemRegistryPath);
            if (registry == null)
            {
                Debug.LogError($"[WeaponGadgetKitBuilder] ItemRegistry не найден: {ItemRegistryPath}");
                return;
            }

            int maxId = 0;
            var registered = new HashSet<ItemData>();
            foreach (var e in registry.GetEntries())
            {
                if (e.id > maxId) maxId = e.id;
                if (e.item != null) registered.Add(e.item);
            }

            int added = 0;
            foreach (var item in items)
            {
                if (item == null || registered.Contains(item)) continue;
                maxId++;
                registry.AddEntry(maxId, item);
                registered.Add(item);
                added++;
            }

            if (added > 0) EditorUtility.SetDirty(registry);
            Debug.Log($"[WeaponGadgetKitBuilder] ItemRegistry: добавлено {added}, всего {registry.Count}.");
        }

        private static void FixFbxScale() => FixFbxScaleRange(0, int.MaxValue);

        /// <summary>Ставит globalScale=100 у среза FBX (пошаговый запуск). Возвращает следующий индекс.</summary>
        public static int FixFbxScaleRange(int start, int count)
        {
            var toFix = new List<ModelImporter>();
            foreach (string root in new[] { WeaponSourceRoot, GadgetSourceRoot })
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { root }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    if (!p.EndsWith("_Dec.fbx", StringComparison.OrdinalIgnoreCase)) continue;
                    var imp = AssetImporter.GetAtPath(p) as ModelImporter;
                    if (imp != null && (!imp.useFileScale || Mathf.Abs(imp.globalScale - 100f) > 0.001f))
                        toFix.Add(imp);
                }
            }
            if (toFix.Count == 0)
            {
                Debug.Log("[WeaponGadgetKitBuilder] Все FBX уже с globalScale=100.");
                return 0;
            }

            int end = count >= toFix.Count - start ? toFix.Count : start + Mathf.Max(0, count);
            if (start < 0 || start >= toFix.Count)
            {
                Debug.Log($"[WeaponGadgetKitBuilder] FixFbxScaleRange: start={start} вне диапазона (нужно {toFix.Count}).");
                return start;
            }

            for (int i = start; i < end; i++)
            {
                var imp = toFix[i];
                imp.useFileScale = true;
                imp.globalScale = 100f;
                imp.SaveAndReimport();
            }
            Debug.Log($"[WeaponGadgetKitBuilder] globalScale=100: {start}..{end - 1} (всего к правке {toFix.Count}).");
            return end;
        }

        private static Dictionary<string, string> BuildIconMap()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!Directory.Exists(IconSourceRoot)) return map;
            foreach (string f in Directory.GetFiles(IconSourceRoot, "*.png", SearchOption.TopDirectoryOnly))
            {
                map[Path.GetFileNameWithoutExtension(f)] = f.Replace('\\', '/');
            }
            return map;
        }

        private static string ResolveIcon(KitSpec spec, Dictionary<string, string> iconMap)
        {
            if (!string.IsNullOrEmpty(spec.iconFile) && iconMap.TryGetValue(spec.iconFile, out string explicitPath))
                return explicitPath;
            if (iconMap.TryGetValue(spec.modelName, out string exact))
                return exact;
            if (iconMap.TryGetValue(spec.modelName + "_v1", out string v1))
                return v1;
            return null;
        }

        private static void ImportIconAsSprite(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            if (ti.textureType == TextureImporterType.Sprite && !ti.mipmapEnabled && ti.maxTextureSize <= 256)
                return;

            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.maxTextureSize = 256;
            ti.filterMode = FilterMode.Bilinear;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
        }

        private static List<KitSpec> BuildSpecs()
        {
            var list = new List<KitSpec>();

            foreach (string dir in Directory.GetDirectories(WeaponSourceRoot))
            {
                string model = Path.GetFileName(dir);
                if (!model.StartsWith("CL_F_WPN_", StringComparison.OrdinalIgnoreCase)) continue;
                var spec = MakeWeaponSpec(model);
                if (spec != null) list.Add(spec);
            }

            foreach (string dir in Directory.GetDirectories(GadgetSourceRoot))
            {
                string model = Path.GetFileName(dir);
                if (!model.StartsWith("CL_F_GADGET_", StringComparison.OrdinalIgnoreCase)) continue;
                var spec = MakeGadgetSpec(model);
                if (spec != null) list.Add(spec);
            }

            return list;
        }

        private static KitSpec MakeWeaponSpec(string model)
        {
            // Особые модели арбалета: два дополнительных вида (не предметы) и две детали.
            if (model.EndsWith("_2VIEW", StringComparison.OrdinalIgnoreCase) ||
                model.EndsWith("_SIDE", StringComparison.OrdinalIgnoreCase))
            {
                return new KitSpec
                {
                    sourceRoot = WeaponSourceRoot,
                    modelName = model,
                    kind = KitKind.ViewOnly,
                    displayName = model,
                    description = "",
                    targetMaxDim = 0.8f,
                    assetStem = model,
                };
            }

            if (model.Contains("XBOW_PROD", StringComparison.OrdinalIgnoreCase) ||
                model.Contains("XBOW_STOCK", StringComparison.OrdinalIgnoreCase))
            {
                bool prod = model.Contains("PROD", StringComparison.OrdinalIgnoreCase);
                return new KitSpec
                {
                    sourceRoot = WeaponSourceRoot,
                    modelName = model,
                    kind = KitKind.Component,
                    displayName = prod ? "Дуга стального арбалета" : "Ложе стального арбалета",
                    description = prod
                        ? "Сменная дуга стального арбалета. Деталь для ремонта и сборки."
                        : "Сменное ложе стального арбалета. Деталь для ремонта и сборки.",
                    tier = 1,
                    weightKg = prod ? 0.7f : 1.8f,
                    basePrice = prod ? 60 : 90,
                    targetMaxDim = prod ? 0.7f : 0.65f,
                    assetStem = "WPN_" + model.Substring("CL_F_WPN_".Length),
                };
            }

            string[] parts = model.Split('_'); // CL_F_WPN_AXE_01_STEEL
            if (parts.Length < 5) return null;
            string family = parts[3];
            string line = parts[parts.Length - 1];
            if (!FamilyNoun.TryGetValue(family, out string noun)) return null;
            if (!LineInfo.TryGetValue(line, out var li)) return null;

            bool feminine = FamilyFeminine.TryGetValue(family, out bool f) && f;
            string adjective = li.adjective;
            if (feminine && !adjective.EndsWith("-", StringComparison.Ordinal))
                adjective = adjective.Substring(0, adjective.Length - 2) + "ая";

            var spec = new KitSpec
            {
                sourceRoot = WeaponSourceRoot,
                modelName = model,
                kind = KitKind.Weapon,
                displayName = adjective.EndsWith("-", StringComparison.Ordinal) ? adjective + noun : adjective + " " + noun,
                description = $"Оружие линии «{li.line}». Модель {model}.",
                tier = li.tier,
                assetStem = "WPN_" + string.Join("_", parts.Skip(3)),
                targetMaxDim = TargetDim(family),
            };

            ConfigureWeaponStats(spec, family, line);
            return spec;
        }

        private static void ConfigureWeaponStats(KitSpec spec, string family, string line)
        {
            float tierK = 1f + 0.15f * (spec.tier - 1);
            spec.weightKg = 1f;
            spec.basePrice = Mathf.RoundToInt(90f * tierK);
            spec.damageType = DamageType.Physical;

            switch (family)
            {
                case "AXE":
                    spec.weaponClass = line == "AGRAV" ? WeaponClass.AntigravBlade : WeaponClass.Mace;
                    spec.dice = DamageDice.d8;
                    spec.baseDamage = 3 + (spec.tier - 1);
                    spec.range = 2f;
                    spec.weightKg = 2.2f;
                    break;
                case "SWORD":
                    spec.weaponClass = line == "AGRAV" ? WeaponClass.AntigravBlade : WeaponClass.Sword;
                    spec.dice = DamageDice.d8;
                    spec.baseDamage = 2 + (spec.tier - 1);
                    spec.range = 2f;
                    spec.weightKg = 1.4f;
                    break;
                case "GSWORD":
                    spec.weaponClass = line == "AGRAV" ? WeaponClass.AntigravBlade : WeaponClass.Sword;
                    spec.dice = DamageDice.d10;
                    spec.baseDamage = 4 + (spec.tier - 1);
                    spec.range = 2.2f;
                    spec.weightKg = 3.4f;
                    break;
                case "RAPIER":
                    spec.weaponClass = line == "AGRAV" ? WeaponClass.AntigravBlade : WeaponClass.Sword;
                    spec.dice = DamageDice.d8;
                    spec.baseDamage = 2 + (spec.tier - 1);
                    spec.critModifier = 5;
                    spec.range = 2f;
                    spec.weightKg = 1.0f;
                    break;
                case "KNIFE":
                    spec.weaponClass = line == "AGRAV" ? WeaponClass.AntigravBlade : WeaponClass.Dagger;
                    spec.dice = DamageDice.d4;
                    spec.baseDamage = 1 + (spec.tier - 1);
                    spec.range = 1.5f;
                    spec.weightKg = 0.3f;
                    break;
                case "CANE":
                    spec.weaponClass = line == "AGRAV" ? WeaponClass.AntigravBlade : WeaponClass.Dagger;
                    spec.dice = DamageDice.d4;
                    spec.baseDamage = 1 + (spec.tier - 1);
                    spec.range = 2f;
                    spec.weightKg = 0.9f;
                    break;
                case "BOW":
                    spec.weaponClass = WeaponClass.Crossbow;
                    spec.handling = WeaponHandling.Ranged;
                    spec.dice = DamageDice.d8;
                    spec.baseDamage = 3 + (spec.tier - 1);
                    spec.range = 25f;
                    spec.damageType = DamageType.Ballistic;
                    spec.weightKg = 0.9f;
                    break;
                case "XBOW":
                    spec.weaponClass = WeaponClass.Crossbow;
                    spec.handling = WeaponHandling.Ranged;
                    spec.dice = DamageDice.d10;
                    spec.baseDamage = 4 + (spec.tier - 1);
                    spec.range = 30f;
                    spec.damageType = DamageType.Ballistic;
                    spec.weightKg = 3.0f;
                    break;
                case "PISTOL":
                    spec.weaponClass = WeaponClass.Pneumatic;
                    spec.handling = WeaponHandling.Ranged;
                    spec.dice = DamageDice.d8;
                    spec.baseDamage = 3 + (spec.tier - 1);
                    spec.range = 50f;
                    spec.damageType = DamageType.Ballistic;
                    spec.weightKg = 1.1f;
                    break;
            }

            if (line == "AGRAV")
            {
                spec.critModifier += 10;
                if (spec.weaponClass == WeaponClass.AntigravBlade)
                    spec.damageType = DamageType.Antigrav;
            }
        }

        private static float TargetDim(string family) => family switch
        {
            "AXE" => 0.80f,
            "SWORD" => 0.95f,
            "GSWORD" => 1.40f,
            "RAPIER" => 1.10f,
            "KNIFE" => 0.30f,
            "CANE" => 1.00f,
            "BOW" => 1.20f,
            "XBOW" => 0.80f,
            "PISTOL" => 0.30f,
            _ => 1f,
        };

        private static KitSpec MakeGadgetSpec(string model)
        {
            var table = GadgetTable();
            if (!table.TryGetValue(model, out var g)) return null;
            return new KitSpec
            {
                sourceRoot = GadgetSourceRoot,
                modelName = model,
                kind = KitKind.Gadget,
                displayName = g.name,
                description = g.description,
                weightKg = g.weight,
                basePrice = g.price,
                targetMaxDim = g.size,
                assetStem = model.Substring("CL_F_".Length),
            };
        }

        private static Dictionary<string, (string name, string description, float size, float weight, int price)> GadgetTable()
            => new Dictionary<string, (string, string, float, float, int)>(StringComparer.OrdinalIgnoreCase)
            {
                { "CL_F_GADGET_ALTIMETER_01", ("Альтиметр", "Барометрический альтиметр с ручной подстройкой. Показывает высоту над уровнем моря.", 0.18f, 0.4f, 150) },
                { "CL_F_GADGET_FIELDTESTER_01", ("Полевой тестер", "Переносной тестер антиграва и мезиевых цепей.", 0.25f, 0.8f, 220) },
                { "CL_F_GADGET_GRADAR_01_v2", ("Гравирадар", "Гравирадар: показывает плотность антиграва и скрытые гравитационные аномалии.", 0.30f, 1.2f, 260) },
                { "CL_F_GADGET_GRAVHOOK_01", ("Гравитационный крюк", "Крюк с антиграв-компенсатором для быстрого подъёма и спуска.", 0.45f, 2.0f, 320) },
                { "CL_F_GADGET_GRAVSLED_01", ("Грависани", "Грависани для перевозки груза по палубе и сходням.", 0.90f, 6.0f, 420) },
                { "CL_F_GADGET_HEATER_01", ("Обогреватель", "Компактный обогреватель для кают и трюмов.", 0.55f, 3.0f, 280) },
                { "CL_F_GADGET_LANDPAD_01", ("Посадочная платформа", "Переносная посадочная площадка для мелких дронов и глайдеров.", 0.70f, 5.0f, 380) },
                { "CL_F_GADGET_LEAKLISTENER_01_v2", ("Прослушиватель утечек", "Ловит шипение газа и пара в обшивке и трубопроводах.", 0.22f, 0.5f, 160) },
                { "CL_F_GADGET_LOADBELT_01", ("Грузовой пояс", "Пояс с усиленными креплениями для инструмента и груза.", 0.70f, 1.5f, 200) },
                { "CL_F_GADGET_MAGPACK_01", ("Магнитный ранец", "Ранец с магнитными захватами для металлического инструмента.", 0.45f, 3.5f, 350) },
                { "CL_F_GADGET_MESCOLLECTOR_01", ("Сборщик мезиума", "Собирает капли и пары мезиума в герметичную капсулу.", 0.35f, 2.2f, 300) },
                { "CL_F_GADGET_MEZIMETER_01", ("Мезиметр", "Измеряет концентрацию мезиума в воздухе и воде.", 0.22f, 0.6f, 180) },
                { "CL_F_GADGET_SOLTOKEN_01", ("СОЛ-жетон", "СОЛ-жетон: платёжный знак и пропуск в терминалах СОЛ.", 0.10f, 0.05f, 50) },
                { "CL_F_GADGET_SPIRALKEY_01", ("Спиральный ключ", "Ключ для винтовых замков трюмов и технических люков.", 0.25f, 0.3f, 240) },
                { "CL_F_GADGET_STABILIZER_01", ("Стабилизатор", "Гасит качку и вибрацию инструмента на палубе.", 0.45f, 2.0f, 340) },
                { "CL_F_GADGET_WINCH_01", ("Лебёдка", "Ручная лебёдка на 500 кг для такелажных работ.", 0.55f, 4.5f, 400) },
            };

        private static string FbxPath(KitSpec s) => $"{s.sourceRoot}/{s.modelName}/{s.modelName}_Dec.fbx";
        private static string TexturePath(KitSpec s) => $"{s.sourceRoot}/{s.modelName}/{s.modelName}_Dec_BaseColor.png";
        private static string MaterialDir(KitSpec s) => s.kind == KitKind.Gadget ? GadgetMaterialDir : WeaponMaterialDir;
        private static string PrefabDir(KitSpec s) => s.kind == KitKind.Gadget ? GadgetPrefabDir : WeaponPrefabDir;
        private static string MaterialPath(KitSpec s) => $"{MaterialDir(s)}/M_{s.assetStem}.mat";
        private static string PrefabPath(KitSpec s) => $"{PrefabDir(s)}/PF_Item_{s.assetStem}.prefab";

        private static string ItemPath(KitSpec s)
        {
            switch (s.kind)
            {
                case KitKind.Gadget: return $"{GadgetItemDir}/Gadget_{s.assetStem.Substring("GADGET_".Length)}.asset";
                case KitKind.Component: return $"{WeaponComponentDir}/Item_{s.assetStem}.asset";
                default: return $"{WeaponItemDir}/Weapon_{s.assetStem.Substring("WPN_".Length)}.asset";
            }
        }

        private static void EnsureFolders()
        {
            foreach (string f in new[]
                     {
                         WeaponMaterialDir, GadgetMaterialDir, WeaponPrefabDir, GadgetPrefabDir,
                         WeaponItemDir, WeaponComponentDir, GadgetItemDir
                     })
            {
                if (!AssetDatabase.IsValidFolder(f)) CreateFolderRecursive(f);
            }
            Directory.CreateDirectory(ReportDir);
        }

        private static void CreateFolderRecursive(string path)
        {
            if (!path.StartsWith("Assets/", StringComparison.Ordinal)) return;
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;
            if (!AssetDatabase.IsValidFolder(parent)) CreateFolderRecursive(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
