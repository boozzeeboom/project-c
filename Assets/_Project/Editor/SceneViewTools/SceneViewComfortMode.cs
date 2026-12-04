using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectC.EditorTools.SceneViewTools
{
    /// <summary>
    /// Editor-only комфорт-режим окна Scene для больших миров (WorldScene_0_0).
    /// Выключает в Scene view рендер volumetric clouds, skybox, постобработки (bloom),
    /// flare, тумана и освещения сцены. Данные сцены, материалы, Renderer Feature
    /// и билд не меняются — только настройки отрисовки конкретного Scene view.
    /// T-EDITOR-SCENEVIEW-COMFORT.
    /// </summary>
    [InitializeOnLoad]
    internal static class SceneViewComfortMode
    {
        private const string MenuPath = "ProjectC/Scene View/Comfort Mode (no clouds, sky, lights)";
        private const string ApplyMenuPath = "ProjectC/Scene View/Apply Comfort Mode Now";
        private const string PrefKey = "ProjectC.SceneView.ComfortMode";

        private static bool Enabled => EditorPrefs.GetBool(PrefKey, false);

        static SceneViewComfortMode()
        {
            EditorApplication.delayCall += ApplyIfEnabled;
            EditorSceneManager.sceneOpened += OnSceneOpened;
            SceneView.duringSceneGui += OnSceneGui;
        }

        [MenuItem(MenuPath, false, 1)]
        private static void ToggleComfortMode()
        {
            EditorPrefs.SetBool(PrefKey, !Enabled);
            ApplyAll();
        }

        [MenuItem(MenuPath, true)]
        private static bool ToggleComfortModeValidate()
        {
            Menu.SetChecked(MenuPath, Enabled);
            return true;
        }

        [MenuItem(ApplyMenuPath, false, 20)]
        private static void ApplyComfortModeNow()
        {
            ApplyAll();
        }

        private static void OnSceneOpened(UnityEngine.SceneManagement.Scene scene, OpenSceneMode mode)
        {
            if (Enabled) ApplyAll();
        }

        private static void OnSceneGui(SceneView view)
        {
            if (Enabled) ApplyTo(view, true);
        }

        private static void ApplyIfEnabled()
        {
            if (Enabled) ApplyAll();
        }

        private static void ApplyAll()
        {
            bool enabled = Enabled;
            ProjectC.Rendering.VolumetricCloudsRenderFeature.SceneViewCloudsEnabled = !enabled;
            foreach (SceneView view in SceneView.sceneViews)
            {
                if (view != null) ApplyTo(view, enabled);
            }
            SceneView.RepaintAll();
        }

        private static void ApplyTo(SceneView view, bool enabled)
        {
            // В комфорт-режиме всё выключено; при выключении возвращаем стандартную отрисовку.
            bool show = !enabled;
            ProjectC.Rendering.VolumetricCloudsRenderFeature.SceneViewCloudsEnabled = show;
            SceneView.SceneViewState state = view.sceneViewState;
            bool changed = false;

            if (state.showClouds != show) { state.showClouds = show; changed = true; }
            if (state.showSkybox != show) { state.showSkybox = show; changed = true; }
            if (state.showImageEffects != show) { state.showImageEffects = show; changed = true; }
            if (state.showFlares != show) { state.showFlares = show; changed = true; }
            if (state.showFog != show) { state.showFog = show; changed = true; }
            if (view.sceneLighting != show) { view.sceneLighting = show; changed = true; }

            if (changed) view.Repaint();
        }
    }
}
