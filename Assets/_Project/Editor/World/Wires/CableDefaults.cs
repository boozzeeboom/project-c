using ProjectC.World.Wires;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Wires
{
    /// <summary>Фабрика профилей и материалов для тросов (T-WIRE01).</summary>
    public static class CableDefaults
    {
        public const string ProfileFolder = "Assets/_Project/Data/World/Wires";
        public const string MaterialFolder = "Assets/_Project/Materials/Wires";
        public const string ShaderName = "ProjectC/CableRibbon";
        public const string SparkShaderName = "ProjectC/StormLightning";
        public const string SparkCoreMaterialPath = MaterialFolder + "/M_WireSpark_Core.mat";
        public const string SparkGlowMaterialPath = MaterialFolder + "/M_WireSpark_Glow.mat";

        public static CableProfile[] EnsureProfiles()
        {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError($"[Wires] Не найден шейдер «{ShaderName}». " +
                               "Проверьте Assets/_Project/Shaders/Wires/CableRibbon.shader.");
                return null;
            }

            EnsureFolder(ProfileFolder);
            EnsureFolder(MaterialFolder);

            var result = new CableProfile[CableNetwork.KindCount];
            for (int i = 0; i < result.Length; i++)
                result[i] = EnsureKind((CableKind)i, shader);

            return result;
        }

        public static void AssignProfiles(CableNetwork network)
        {
            if (network == null) return;

            CableProfile[] profiles = EnsureProfiles();
            if (profiles == null) return;

            Undo.RecordObject(network, "Кабели: профили по умолчанию");
            network.EnsureProfileSlots();
            for (int i = 0; i < profiles.Length; i++)
                network.SetProfile((CableKind)i, profiles[i]);

            EditorUtility.SetDirty(network);
            CableGeometryBuilder.MarkDirty(network, 0.1f);
            CableGeometryBuilder.EnsureSparkEffects(network);
        }

        /// <summary>
        /// Общие материалы разрядов по проводам (тот же шейдер, что у грозы и ветряка).
        /// Создаются один раз и переиспользуются всеми сетями.
        /// </summary>
        public static void EnsureSparkMaterials(out Material core, out Material glow)
        {
            core = null;
            glow = null;

            Shader shader = Shader.Find(SparkShaderName);
            if (shader == null)
            {
                Debug.LogError($"[Wires] Не найден шейдер «{SparkShaderName}» " +
                               "(Assets/_Project/Resources/Clouds/StormLightning.shader).");
                return;
            }

            EnsureFolder(MaterialFolder);
            core = EnsureSparkMaterial(SparkCoreMaterialPath, shader,
                new Color(3.4f, 4.4f, 6.2f, 1f), 1.1f, 0.25f);
            glow = EnsureSparkMaterial(SparkGlowMaterialPath, shader,
                new Color(0.35f, 0.7f, 1.9f, 1f), 0.7f, 0.4f);
        }

        private static Material EnsureSparkMaterial(string path, Shader shader,
            Color tint, float intensity, float softness)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = material == null;

            if (isNew)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

            if (isNew)
            {
                material.SetColor("_Tint", tint);
                material.SetFloat("_Intensity", intensity);
                material.SetFloat("_Softness", softness);
            }

            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        private static CableProfile EnsureKind(CableKind kind, Shader shader)
        {
            string profilePath = ProfileFolder + "/CableProfile_" + kind + ".asset";
            string materialPath = MaterialFolder + "/M_" + kind + ".mat";

            CableProfile profile = AssetDatabase.LoadAssetAtPath<CableProfile>(profilePath);
            bool profileIsNew = profile == null;
            if (profileIsNew)
            {
                profile = ScriptableObject.CreateInstance<CableProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }

            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            bool materialIsNew = material == null;
            if (materialIsNew)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
                materialIsNew = true;
            }

            if (profileIsNew) ApplyProfileDefaults(kind, profile);
            if (materialIsNew) ApplyMaterialDefaults(kind, material);

            if (profile.BodyMaterial == null) profile.BodyMaterial = material;

            EditorUtility.SetDirty(profile);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(profile);
            AssetDatabase.SaveAssetIfDirty(material);
            return profile;
        }

        private static void ApplyProfileDefaults(CableKind kind, CableProfile profile)
        {
            switch (kind)
            {
                case CableKind.Rope:
                    profile.Thickness = 0.045f;
                    profile.SagRatio = 0.08f;
                    profile.SagJitter = 0.3f;
                    profile.SegmentsPerMeter = 0.55f;
                    profile.MinSegments = 6;
                    profile.MaxSegments = 64;
                    profile.BundleCount = 1;
                    profile.BundleSpread = 0.05f;
                    profile.Tint = new Color(0.62f, 0.50f, 0.33f);
                    profile.TintVariation = 0.20f;
                    profile.AnchorOffset = 0.02f;
                    profile.Sparks = false;
                    break;

                case CableKind.Cable:
                    profile.Thickness = 0.035f;
                    profile.SagRatio = 0.045f;
                    profile.SagJitter = 0.35f;
                    profile.SegmentsPerMeter = 0.40f;
                    profile.MinSegments = 4;
                    profile.MaxSegments = 48;
                    profile.BundleCount = 1;
                    profile.BundleSpread = 0.04f;
                    profile.Tint = new Color(0.14f, 0.14f, 0.15f);
                    profile.TintVariation = 0.25f;
                    profile.AnchorOffset = 0.03f;
                    profile.Sparks = true;
                    break;

                case CableKind.Wire:
                    profile.Thickness = 0.012f;
                    profile.SagRatio = 0.03f;
                    profile.SagJitter = 0.4f;
                    profile.SegmentsPerMeter = 0.35f;
                    profile.MinSegments = 4;
                    profile.MaxSegments = 48;
                    profile.BundleCount = 1;
                    profile.BundleSpread = 0.02f;
                    profile.Tint = new Color(0.55f, 0.55f, 0.58f);
                    profile.TintVariation = 0.20f;
                    profile.AnchorOffset = 0.02f;
                    profile.Sparks = true;
                    break;
            }
        }

        private static void ApplyMaterialDefaults(CableKind kind, Material material)
        {
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_MinPixelWidth", 1.6f);
            material.SetFloat("_AmbientBoost", 1f);
            material.SetVector("_WindDirection", new Vector4(1f, 0.15f, 0.35f, 0f));

            switch (kind)
            {
                case CableKind.Rope:
                    material.SetFloat("_Roughness", 0.90f);
                    material.SetFloat("_StrandStrength", 0.55f);
                    material.SetFloat("_StrandTiling", 22f);
                    material.SetFloat("_SwayAmplitude", 0.10f);
                    material.SetFloat("_WindSpeed", 0.90f);
                    break;

                case CableKind.Cable:
                    material.SetFloat("_Roughness", 0.60f);
                    material.SetFloat("_StrandStrength", 0.25f);
                    material.SetFloat("_StrandTiling", 8f);
                    material.SetFloat("_SwayAmplitude", 0.045f);
                    material.SetFloat("_WindSpeed", 1.10f);
                    break;

                case CableKind.Wire:
                    material.SetFloat("_Roughness", 0.35f);
                    material.SetFloat("_StrandStrength", 0.20f);
                    material.SetFloat("_StrandTiling", 6f);
                    material.SetFloat("_SwayAmplitude", 0.09f);
                    material.SetFloat("_WindSpeed", 1.40f);
                    break;
            }
        }

        private static void EnsureFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) return;

            string parent = System.IO.Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(parent)) return;
            parent = parent.Replace('\\', '/');

            if (!AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);

            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
