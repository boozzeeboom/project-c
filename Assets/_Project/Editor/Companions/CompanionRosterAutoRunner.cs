// T-COMP02: поэтапный автораннер сборки ростера. Один компаньон за тик
// EditorApplication.update — устойчив к перезагрузкам домена и не блокирует
// редактор на минуты. Запуск: CompanionRosterAutoRunner.Arm().

#if UNITY_EDITOR
using ProjectC.Items;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Companions
{
    [InitializeOnLoad]
    public static class CompanionRosterAutoRunner
    {
        private const string ArmKey = "ProjectC.CompanionRoster.Armed";
        private static int _index;
        private static bool _started;
        private static float _nextTick;

        static CompanionRosterAutoRunner()
        {
            EditorApplication.update += Tick;
        }

        public static void Arm()
        {
            EditorPrefs.SetBool(ArmKey, true);
            _index = 0;
            _started = false;
            _nextTick = 0f;
            Debug.Log("[CompanionRoster] auto-run armed");
        }

        private static void Tick()
        {
            if (!EditorPrefs.GetBool(ArmKey, false)) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (Time.realtimeSinceStartup < _nextTick) return;

            if (!_started)
            {
                _started = true;
                _index = 0;
                Debug.Log("[CompanionRoster] auto-run start");
                CompanionRosterBuilder.PrepareShared();
            }

            if (_index >= CompanionRosterDefs.All.Length)
            {
                EditorPrefs.SetBool(ArmKey, false);
                AssetDatabase.SaveAssets();
                Debug.Log("[CompanionRoster] auto-run finished");
                return;
            }

            var e = CompanionRosterDefs.All[_index++];
            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(CompanionRosterDefs.RegistryPath);
            bool ok = false;
            if (registry != null)
            {
                try { ok = CompanionRosterBuilder.BuildOne(e, registry); }
                catch (System.Exception ex)
                {
                    CompanionRosterBuilder.LastError = e.ShortName + ": " + ex;
                    Debug.LogError("[CompanionRoster] auto-run " + e.ShortName + " EX " + ex);
                }
            }

            Debug.Log($"[CompanionRoster] auto-run {e.ShortName} ok={ok} " +
                      $"{(_index)}/{CompanionRosterDefs.All.Length} " +
                      $"err={CompanionRosterBuilder.LastError ?? "none"}");
            _nextTick = Time.realtimeSinceStartup + 0.2f;
        }
    }
}
#endif
