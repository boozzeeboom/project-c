using System;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace ProjectC.EditorTools
{
    [InitializeOnLoad]
    internal static class NetworkPlayModeReloadGuard
    {
        private static bool _exitRequestedForCompilation;

        static NetworkPlayModeReloadGuard()
        {
            CompilationPipeline.compilationStarted += OnCompilationStarted;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        [MenuItem("ProjectC/Diagnostics/Network/Test Reload Guard (stops Play)")]
        private static void RequestCompilationForTest()
        {
            CompilationPipeline.RequestScriptCompilation();
        }

        [MenuItem("ProjectC/Diagnostics/Network/Test Reload Guard (stops Play)", true)]
        private static bool CanRequestCompilationForTest()
        {
            return EditorApplication.isPlaying && !EditorApplication.isCompiling;
        }

        private static void OnCompilationStarted(object context)
        {
            if (!EditorApplication.isPlaying || _exitRequestedForCompilation) return;
            RequestPlayModeExit();
        }

        private static void OnBeforeAssemblyReload()
        {
            if (!EditorApplication.isPlaying && !_exitRequestedForCompilation) return;
            if (EditorApplication.isPlaying && !_exitRequestedForCompilation) RequestPlayModeExit();

            var transports = UnityEngine.Object.FindObjectsByType<UnityTransport>(FindObjectsInactive.Include);
            foreach (var transport in transports)
            {
                try
                {
                    if (!transport.GetNetworkDriver().IsCreated) continue;
                }
                catch (Exception exception)
                {
                    Debug.LogError("[T-EDITOR-NET01] Не удалось проверить состояние UnityTransport.", transport);
                    Debug.LogException(exception, transport);
                    continue;
                }

                var manager = transport.GetComponent<NetworkManager>();
                try
                {
                    if (manager != null && !manager.ShutdownInProgress) manager.Shutdown(true);
                }
                catch (Exception exception)
                {
                    Debug.LogError("[T-EDITOR-NET01] Не удалось запросить остановку NetworkManager.", transport);
                    Debug.LogException(exception, transport);
                }

                try
                {
                    transport.Shutdown();
                    Debug.LogWarning("[T-EDITOR-NET01] UnityTransport закрыт перед перезагрузкой сборок.", transport);
                }
                catch (Exception exception)
                {
                    Debug.LogError("[T-EDITOR-NET01] Не удалось закрыть UnityTransport перед перезагрузкой сборок.", transport);
                    Debug.LogException(exception, transport);
                }
            }
        }

        private static void RequestPlayModeExit()
        {
            _exitRequestedForCompilation = true;
            Debug.LogWarning("[T-EDITOR-NET01] Компиляция во время Play Mode: игра останавливается до перезагрузки сборок. Финальный checkpoint не гарантирован.");
            EditorApplication.isPlaying = false;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode || state == PlayModeStateChange.EnteredEditMode)
                _exitRequestedForCompilation = false;
        }
    }
}
