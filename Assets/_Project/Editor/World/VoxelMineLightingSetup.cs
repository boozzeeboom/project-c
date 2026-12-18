#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectC.Equipment;
using ProjectC.Items;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectC.World.VoxelMine.EditorTools
{
    // T-VOX38: настройка тёмной шахты.
    //  1) Отдельный mine-рендерер (копия ProjectC_URP_Renderer + SSAO) в списке рендереров ProjectC_URP:
    //     основной рендерер мира не трогается, SSAO включается только камерой игрока в шахте.
    //  2) Профили света ItemLightProfile: фонарь-каска (HeadSpot) и поясной фонарь (BeltAoe).
    //  3) Предметы: «Каска с фонарём» (ClothingItemData, Head) и «Поясной фонарь» (ItemData, Accessory2),
    //     оба регистрируются в ItemRegistry (append-only).
    // Меню: Tools → Project C → World → Voxel Mine → Setup Mine Lighting & Lamp Items.
    public static class VoxelMineLightingSetup
    {
        private const string MainRendererPath = "Assets/_Project/Settings/ProjectC_URP_Renderer.asset";
        private const string MineRendererPath = "Assets/_Project/Settings/ProjectC_URP_Renderer_Mine.asset";
        private const string UrpAssetPath = "Assets/_Project/Settings/ProjectC_URP.asset";
        private const string ResourcesDir = "Assets/_Project/Resources/World/VoxelMine";
        private const string HelmetProfilePath = ResourcesDir + "/Light_HelmetLamp.asset";
        private const string BeltProfilePath = ResourcesDir + "/Light_BeltLamp.asset";
        private const string HelmetItemPath = "Assets/_Project/Resources/Equipment/Clothing/Clothing_LampHelmet.asset";
        private const string BeltItemPath = "Assets/_Project/Resources/Items/Item_Equipment_BeltLamp.asset";
        private const string RegistryPath = "Assets/_Project/Resources/Items/Data/ItemRegistry.asset";
        private const string ExistingHelmetPath = "Assets/_Project/Resources/Equipment/Clothing/Clothing_MiningHelmet.asset";
        private const string HelmetVisualPath = "Assets/_Project/Prefabs/Equipment/Armor/PF_ARM_02_COMPOSITE_HEAD.prefab";
        private const string HelmetEqVisualPath = "Assets/_Project/Prefabs/Equipment/Armor/PF_ARM_02_COMPOSITE_HEAD_Eq.prefab";
        private const string BeltVisualPath = "Assets/_Project/Prefabs/Items/PickableModels/PF_Item_Lantern.prefab";
        private const string SsaoFeatureName = "ScreenSpaceAmbientOcclusion";

        [MenuItem("Tools/Project C/World/Voxel Mine/Setup Mine Lighting & Lamp Items")]
        public static void Setup()
        {
            EnsureFolder(ResourcesDir);
            AssetDatabase.Refresh();

            bool rendererOk = SetupMineRenderer();
            ItemLightProfile helmetProfile = SetupProfile(HelmetProfilePath, ItemLightKind.HeadSpot,
                new Color(1f, 0.94f, 0.82f, 1f), 6.5f, 22f, 58f, 28f, true);
            ItemLightProfile beltProfile = SetupProfile(BeltProfilePath, ItemLightKind.BeltAoe,
                new Color(1f, 0.82f, 0.60f, 1f), 1.9f, 7.5f, 60f, 30f, false);

            ClothingItemData helmetItem = SetupHelmetItem(helmetProfile);
            ItemData beltItem = SetupBeltItem(beltProfile);
            int registered = RegisterItems(helmetItem, beltItem);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[VoxelMine] T-VOX38 Setup: renderer=" + (rendererOk ? "OK" : "FAIL")
                + ", helmetItem=" + (helmetItem != null ? helmetItem.itemName : "null")
                + ", beltItem=" + (beltItem != null ? beltItem.itemName : "null")
                + ", registryAdded=" + registered);
            Verify();
        }

        [MenuItem("Tools/Project C/World/Voxel Mine/Verify Mine Lighting & Lamp Items")]
        public static void Verify()
        {
            var errors = new List<string>();

            ScriptableRendererData main = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(MainRendererPath);
            ScriptableRendererData mine = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(MineRendererPath);
            if (main == null) errors.Add("нет основного рендерера " + MainRendererPath);
            if (mine == null) errors.Add("нет mine-рендерера " + MineRendererPath);
            if (mine != null)
            {
                bool hasSsao = false;
                if (mine.rendererFeatures != null)
                {
                    for (int i = 0; i < mine.rendererFeatures.Count; i++)
                    {
                        if (mine.rendererFeatures[i] is ScreenSpaceAmbientOcclusion) hasSsao = true;
                    }
                }
                if (!hasSsao) errors.Add("в mine-рендерере нет SSAO");
                if (main != null && mine.rendererFeatures != null && main.rendererFeatures != null
                    && mine.rendererFeatures.Count < main.rendererFeatures.Count)
                {
                    errors.Add("mine-рендерер потерял фичи основного (" + mine.rendererFeatures.Count
                        + " < " + main.rendererFeatures.Count + ")");
                }
            }

            UniversalRenderPipelineAsset urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
            if (urp == null)
            {
                errors.Add("нет URP-ассета " + UrpAssetPath);
            }
            else
            {
                bool listed = false;
                var renderers = urp.rendererDataList;
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] == mine) listed = true;
                }
                if (!listed) errors.Add("mine-рендерер не добавлен в m_RendererDataList ProjectC_URP");
                if (renderers.Length < 3) errors.Add("в m_RendererDataList меньше 3 рендереров: " + renderers.Length);
            }

            ItemLightProfile helmetProfile = AssetDatabase.LoadAssetAtPath<ItemLightProfile>(HelmetProfilePath);
            ItemLightProfile beltProfile = AssetDatabase.LoadAssetAtPath<ItemLightProfile>(BeltProfilePath);
            if (helmetProfile == null) errors.Add("нет профиля " + HelmetProfilePath);
            else if (helmetProfile.kind != ItemLightKind.HeadSpot) errors.Add("профиль каски не HeadSpot");
            if (beltProfile == null) errors.Add("нет профиля " + BeltProfilePath);
            else if (beltProfile.kind != ItemLightKind.BeltAoe) errors.Add("профиль пояса не BeltAoe");

            ClothingItemData helmetItem = AssetDatabase.LoadAssetAtPath<ClothingItemData>(HelmetItemPath);
            ItemData beltItem = AssetDatabase.LoadAssetAtPath<ItemData>(BeltItemPath);
            if (helmetItem == null) errors.Add("нет предмета " + HelmetItemPath);
            else
            {
                if (helmetItem.slot != EquipSlot.Head) errors.Add("каска: slot != Head");
                if (helmetItem.lightProfile != helmetProfile) errors.Add("каска: lightProfile не привязан");
            }
            if (beltItem == null) errors.Add("нет предмета " + BeltItemPath);
            else
            {
                if (beltItem.equipSlot != EquipSlot.Accessory2) errors.Add("поясной фонарь: equipSlot != Accessory2");
                if (beltItem.lightProfile != beltProfile) errors.Add("поясной фонарь: lightProfile не привязан");
            }

            ItemRegistry registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(RegistryPath);
            if (registry == null)
            {
                errors.Add("нет ItemRegistry " + RegistryPath);
            }
            else
            {
                if (helmetItem != null && !registry.TryGetId(helmetItem, out _)) errors.Add("каска не в ItemRegistry");
                if (beltItem != null && !registry.TryGetId(beltItem, out _)) errors.Add("поясной фонарь не в ItemRegistry");
            }

            if (errors.Count > 0)
            {
                Debug.LogError("[VoxelMine] T-VOX38 Verify FAIL: " + string.Join("; ", errors));
            }
            else
            {
                Debug.Log("[VoxelMine] T-VOX38 Verify: ALL PASS — mine-рендерер с SSAO в списке URP, "
                    + "профили и предметы света привязаны и зарегистрированы.");
            }
        }

        // === Рендерер ===

        private static bool SetupMineRenderer()
        {
            ScriptableRendererData mine = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(MineRendererPath);
            if (mine == null)
            {
                if (!AssetDatabase.CopyAsset(MainRendererPath, MineRendererPath))
                {
                    Debug.LogError("[VoxelMine] T-VOX38: не удалось скопировать " + MainRendererPath + " → " + MineRendererPath);
                    return false;
                }
                AssetDatabase.Refresh();
                mine = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(MineRendererPath);
            }
            if (mine == null)
            {
                Debug.LogError("[VoxelMine] T-VOX38: mine-рендерер не загрузился: " + MineRendererPath);
                return false;
            }

            ScreenSpaceAmbientOcclusion ssao = null;
            if (mine.rendererFeatures != null)
            {
                for (int i = 0; i < mine.rendererFeatures.Count; i++)
                {
                    if (mine.rendererFeatures[i] is ScreenSpaceAmbientOcclusion existing)
                    {
                        ssao = existing;
                        break;
                    }
                }
            }

            if (ssao == null)
            {
                ssao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                ssao.name = SsaoFeatureName;
                ssao.hideFlags = HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(ssao, MineRendererPath);

                var rso = new SerializedObject(mine);
                SerializedProperty features = rso.FindProperty("m_RendererFeatures");
                SerializedProperty map = rso.FindProperty("m_RendererFeatureMap");
                int index = features.arraySize;
                features.arraySize = index + 1;
                features.GetArrayElementAtIndex(index).objectReferenceValue = ssao;
                map.arraySize = index + 1;
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ssao, out _, out long localId);
                map.GetArrayElementAtIndex(index).longValue = localId;
                rso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(mine);
            }

            ConfigureSsao(ssao);
            AssetDatabase.SaveAssets();

            UniversalRenderPipelineAsset urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
            if (urp == null)
            {
                Debug.LogError("[VoxelMine] T-VOX38: не найден " + UrpAssetPath);
                return false;
            }

            var uso = new SerializedObject(urp);
            SerializedProperty list = uso.FindProperty("m_RendererDataList");
            bool found = false;
            for (int i = 0; i < list.arraySize; i++)
            {
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == mine)
                {
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                list.arraySize = list.arraySize + 1;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = mine;
                uso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(urp);
                AssetDatabase.SaveAssets();
            }
            return true;
        }

        // Тюнинг SSAO для 1-метровых вокселей в тёмной шахте (AfterOpaque — работает с любым материалом,
        // включая процедурный граф Cobble, без правки шейдеров). Размер/силу можно тюнить в этом ассете.
        private static void ConfigureSsao(ScreenSpaceAmbientOcclusion ssao)
        {
            var so = new SerializedObject(ssao);
            SerializedProperty s = so.FindProperty("m_Settings");
            if (s == null)
            {
                return;
            }
            SetProp(s, "AOMethod", 1);                // InterleavedGradient
            SetProp(s, "Downsample", true);
            SetProp(s, "AfterOpaque", true);
            SetProp(s, "Source", 1);                   // DepthNormals
            SetProp(s, "NormalSamples", 1);            // Medium
            SetProp(s, "Intensity", 2.4f);
            SetProp(s, "DirectLightingStrength", 0.25f);
            SetProp(s, "Radius", 0.55f);
            SetProp(s, "Samples", 1);                  // Medium (8 сэмплов)
            SetProp(s, "BlurQuality", 1);              // Gaussian
            SetProp(s, "Falloff", 30f);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(ssao);
        }

        private static void SetProp(SerializedProperty parent, string name, int enumValue)
        {
            SerializedProperty p = parent.FindPropertyRelative(name);
            if (p != null) p.enumValueIndex = enumValue;
        }

        private static void SetProp(SerializedProperty parent, string name, bool value)
        {
            SerializedProperty p = parent.FindPropertyRelative(name);
            if (p != null) p.boolValue = value;
        }

        private static void SetProp(SerializedProperty parent, string name, float value)
        {
            SerializedProperty p = parent.FindPropertyRelative(name);
            if (p != null) p.floatValue = value;
        }

        // === Профили и предметы ===

        private static ItemLightProfile SetupProfile(string path, ItemLightKind kind, Color color,
            float intensity, float range, float spotAngle, float innerSpotAngle, bool castShadows)
        {
            ItemLightProfile profile = AssetDatabase.LoadAssetAtPath<ItemLightProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<ItemLightProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }
            profile.kind = kind;
            profile.color = color;
            profile.intensity = intensity;
            profile.range = range;
            profile.spotAngle = spotAngle;
            profile.innerSpotAngle = innerSpotAngle;
            profile.castShadows = castShadows;
            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static ClothingItemData SetupHelmetItem(ItemLightProfile profile)
        {
            ClothingItemData existing = AssetDatabase.LoadAssetAtPath<ClothingItemData>(ExistingHelmetPath);
            ClothingItemData item = AssetDatabase.LoadAssetAtPath<ClothingItemData>(HelmetItemPath);
            if (item == null)
            {
                EnsureFolder("Assets/_Project/Resources/Equipment/Clothing");
                item = ScriptableObject.CreateInstance<ClothingItemData>();
                AssetDatabase.CreateAsset(item, HelmetItemPath);
            }
            item.itemName = "Каска с фонарём";
            item.itemType = ItemType.Equipment;
            item.description = "Горняцкая каска со встроенным налобным фонарём: направленный луч по взгляду в тёмной шахте.";
            if (item.icon == null && existing != null) item.icon = existing.icon;
            item.equipSlot = EquipSlot.None;
            item.slot = EquipSlot.Head;
            item.tier = 1;
            item.maxStack = 1;
            item.weightKg = 0.8f;
            item.basePrice = 80;
            item.armorDefense = 0;
            item.visualPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HelmetVisualPath);
            item.equippedVisualPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HelmetEqVisualPath);
            item.attachBoneOverride = HumanBodyBones.LastBone;
            item.attachPositionOffset = Vector3.zero;
            item.attachRotationOffset = Vector3.zero;
            item.attachScale = Vector3.one;
            item.lightProfile = profile;
            EditorUtility.SetDirty(item);
            return item;
        }

        private static ItemData SetupBeltItem(ItemLightProfile profile)
        {
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(BeltItemPath);
            if (item == null)
            {
                EnsureFolder("Assets/_Project/Resources/Items");
                item = ScriptableObject.CreateInstance<ItemData>();
                AssetDatabase.CreateAsset(item, BeltItemPath);
            }
            item.itemName = "Поясной фонарь";
            item.itemType = ItemType.Equipment;
            item.description = "Переносной поясной фонарь: даёт тёплый круговой свет вокруг пояса в тёмной шахте.";
            if (item.icon == null)
            {
                ItemData lamp = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/_Project/Resources/Items/Item_Tech_Hand_Lamp_Beacon-2.asset");
                if (lamp == null) lamp = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/_Project/Resources/Items/Item_Fuel_Kerosene_Lantern_Bat.asset");
                if (lamp != null) item.icon = lamp.icon;
            }
            item.equipSlot = EquipSlot.Accessory2;
            item.maxStack = 1;
            item.weightKg = 0.6f;
            item.basePrice = 70;
            item.visualPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BeltVisualPath);
            item.equippedVisualPrefab = null;
            item.attachBoneOverride = HumanBodyBones.LastBone;
            item.attachPositionOffset = Vector3.zero;
            item.attachRotationOffset = Vector3.zero;
            item.attachScale = Vector3.one;
            item.lightProfile = profile;
            EditorUtility.SetDirty(item);
            return item;
        }

        private static int RegisterItems(params ItemData[] items)
        {
            ItemRegistry registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(RegistryPath);
            if (registry == null)
            {
                Debug.LogError("[VoxelMine] T-VOX38: не найден ItemRegistry: " + RegistryPath);
                return 0;
            }

            int maxId = 0;
            var registered = new HashSet<ItemData>();
            foreach (var e in registry.GetEntries())
            {
                if (e.id > maxId) maxId = e.id;
                if (e.item != null) registered.Add(e.item);
            }

            int added = 0;
            for (int i = 0; i < items.Length; i++)
            {
                ItemData item = items[i];
                if (item == null || registered.Contains(item)) continue;
                maxId++;
                registry.AddEntry(maxId, item);
                registered.Add(item);
                added++;
            }

            if (added > 0) EditorUtility.SetDirty(registry);
            return added;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = System.IO.Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
