using UnityEditor;
using UnityEditor.SceneManagement;

namespace ProjectC.EditorTools
{
    internal static class StartupPlayModeMenu
    {
        private const string MenuPath = "Tools/ProjectC/MainMenu/Play From Bootstrap Only";
        private const string BootstrapPath = "Assets/_Project/Scenes/BootstrapScene.unity";

        [MenuItem(MenuPath)]
        private static void ToggleBootstrapStart()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            var current = EditorSceneManager.playModeStartScene;
            if (current != null)
            {
                if (IsBootstrap(current)) EditorSceneManager.playModeStartScene = null;
                return;
            }

            var bootstrap = AssetDatabase.LoadAssetAtPath<SceneAsset>(BootstrapPath);
            if (bootstrap == null)
            {
                UnityEngine.Debug.LogError($"[T-LOAD02] Не найдена стартовая сцена: {BootstrapPath}");
                return;
            }

            EditorSceneManager.playModeStartScene = bootstrap;
        }

        [MenuItem(MenuPath, true)]
        private static bool ValidateBootstrapStart()
        {
            var current = EditorSceneManager.playModeStartScene;
            bool bootOnly = IsBootstrap(current);
            Menu.SetChecked(MenuPath, bootOnly);
            return !EditorApplication.isPlayingOrWillChangePlaymode && (current == null || bootOnly);
        }

        private static bool IsBootstrap(SceneAsset scene) =>
            scene != null && AssetDatabase.GetAssetPath(scene) == BootstrapPath;
    }
}
