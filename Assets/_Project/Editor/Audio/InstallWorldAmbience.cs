using ProjectC.Audio;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectC.Editor.Audio
{
    /// <summary>
    /// T-SOUND02: ставит объект WorldAmbience с <see cref="WorldAmbienceDirector"/>
    /// в BootstrapScene. Повторный запуск не создаёт дубль.
    /// </summary>
    public static class InstallWorldAmbience
    {
        private const string BootstrapScenePath = "Assets/_Project/Scenes/BootstrapScene.unity";
        private const string RootObjectName = "WorldAmbience";

        [MenuItem("Tools/Project C/Audio/Install World Ambience (Bootstrap)")]
        public static void Execute()
        {
            Scene scene = EditorSceneManager.GetActiveScene();
            if (scene.path != BootstrapScenePath)
            {
                Debug.LogError("[WorldAmbience] Открой BootstrapScene. Активная сцена: " + scene.path);
                return;
            }

            WorldAmbienceDirector existing = Object.FindAnyObjectByType<WorldAmbienceDirector>();
            if (existing != null)
            {
                Debug.Log("[WorldAmbience] Уже установлен на " + existing.gameObject.name);
                return;
            }

            var root = new GameObject(RootObjectName);
            root.AddComponent<WorldAmbienceDirector>();
            Undo.RegisterCreatedObjectUndo(root, "Install World Ambience");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[WorldAmbience] Установлен в " + scene.path);
        }
    }
}
