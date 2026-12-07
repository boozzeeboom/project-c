using ProjectC.Rendering;
using ProjectC.World.Snow;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ProjectC.EditorTools.Snow
{
    /// <summary>
    /// T-SNOW01: установка/починка снега в URP-рендерере.
    /// Ассеты создаются через Editor API, YAML руками не правится.
    /// </summary>
    public static class SnowSystemInstaller
    {
        private const string RendererPath = "Assets/_Project/Settings/ProjectC_URP_Renderer.asset";
        private const string ShaderPath = "Assets/_Project/Shaders/Snow/SnowOverlay.shader";
        private const string SettingsPath = "Assets/_Project/Resources/ProjectC/Snow/SnowSettings.asset";
        private const string SettingsFolder = "Assets/_Project/Resources/ProjectC/Snow";

        [MenuItem("ProjectC/Snow/Install or Repair Snow System")]
        public static void Install()
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null)
            {
                Debug.LogError($"[Snow] Shader not found at {ShaderPath}");
                return;
            }

            SnowSettings settings = EnsureSettings();
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (rendererData == null)
            {
                Debug.LogError($"[Snow] UniversalRendererData not found at {RendererPath}");
                return;
            }

            SnowOverlayRenderFeature feature = FindFeature(rendererData);
            if (feature == null)
            {
                feature = CreateFeature(rendererData, shader);
                Debug.Log("[Snow] Renderer feature added to ProjectC_URP_Renderer.");
            }
            else
            {
                feature.SnowShader = shader;
                EditorUtility.SetDirty(feature);
                Debug.Log("[Snow] Existing renderer feature repaired.");
            }

            if (settings != null)
                EditorUtility.SetDirty(settings);

            EditorUtility.SetDirty(rendererData);
            AssetDatabase.SaveAssets();
            Selection.activeObject = rendererData;
        }

        [MenuItem("ProjectC/Snow/Toggle Snow Feature Active")]
        public static void ToggleFeatureActive()
        {
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (rendererData == null)
            {
                Debug.LogError($"[Snow] UniversalRendererData not found at {RendererPath}");
                return;
            }

            SnowOverlayRenderFeature feature = FindFeature(rendererData);
            if (feature == null)
            {
                Install();
                rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
                feature = FindFeature(rendererData);
            }

            if (feature == null) return;

            feature.SetActive(!feature.isActive);
            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(rendererData);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Snow] Renderer feature Active = {feature.isActive}");
        }

        [MenuItem("ProjectC/Snow/Toggle Snow Runtime Enabled")]
        public static void ToggleRuntimeEnabled()
        {
            SnowSettings settings = AssetDatabase.LoadAssetAtPath<SnowSettings>(SettingsPath);
            if (settings == null) settings = EnsureSettings();
            if (settings == null) return;

            settings.enabled = !settings.enabled;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Snow] SnowSettings.enabled = {settings.enabled}");
        }

        [MenuItem("ProjectC/Snow/Verify Snow Shader")]
        public static void VerifyShader()
        {
            AssetDatabase.ImportAsset(ShaderPath, ImportAssetOptions.ForceUpdate);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null)
            {
                Debug.LogError($"[Snow] Shader not found at {ShaderPath}");
                return;
            }

            if (ShaderUtil.ShaderHasError(shader))
            {
                foreach (var message in ShaderUtil.GetShaderMessages(shader))
                {
                    if (message.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                        Debug.LogError($"[Snow] Shader error: {message.message}");
                }
                return;
            }

            Debug.Log("[Snow] Shader compiled without errors.");
        }

        /// <summary>Точка входа для execute_script.</summary>
        public static string Execute()
        {
            Install();
            return "Snow system installed.";
        }

        private static SnowSettings EnsureSettings()
        {
            SnowSettings settings = AssetDatabase.LoadAssetAtPath<SnowSettings>(SettingsPath);
            if (settings != null) return settings;

            EnsureFolder(SettingsFolder);
            settings = ScriptableObject.CreateInstance<SnowSettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
            Debug.Log($"[Snow] Created settings at {SettingsPath}");
            return settings;
        }

        private static SnowOverlayRenderFeature FindFeature(UniversalRendererData rendererData)
        {
            if (rendererData == null) return null;
            foreach (var candidate in rendererData.rendererFeatures)
            {
                if (candidate is SnowOverlayRenderFeature snow)
                    return snow;
            }
            return null;
        }

        private static SnowOverlayRenderFeature CreateFeature(UniversalRendererData rendererData, Shader shader)
        {
            var feature = ScriptableObject.CreateInstance<SnowOverlayRenderFeature>();
            feature.name = "Snow Overlay";
            feature.SetActive(true);
            feature.SnowShader = shader;
            feature.hideFlags = HideFlags.HideInHierarchy;

            AssetDatabase.AddObjectToAsset(feature, rendererData);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);

            var serialized = new SerializedObject(rendererData);
            SerializedProperty features = serialized.FindProperty("m_RendererFeatures");
            SerializedProperty map = serialized.FindProperty("m_RendererFeatureMap");
            if (features == null || map == null)
            {
                Debug.LogError("[Snow] Renderer feature serialization fields not found.");
                return null;
            }

            const int index = 0;
            features.InsertArrayElementAtIndex(index);
            features.GetArrayElementAtIndex(index).objectReferenceValue = feature;
            map.InsertArrayElementAtIndex(index);
            map.GetArrayElementAtIndex(index).longValue = localId;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            return feature;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;

            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent)) return;

            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
