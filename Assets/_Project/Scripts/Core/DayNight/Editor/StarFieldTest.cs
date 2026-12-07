using UnityEngine;
using UnityEditor;

namespace ProjectC.Core.Editor
{
    /// <summary>
    /// Editor-only legacy helper. Купол теперь строится в play mode и следует за камерой,
    /// поэтому кнопка просто пересобирает его через публичный API.
    /// </summary>
    [ExecuteInEditMode]
    public class StarFieldTest : MonoBehaviour
    {
        [ContextMenu("Initialize Star Field")]
        public void InitializeStarField()
        {
            var cc = GetComponent<ProjectC.Core.ConstellationController>();
            if (cc != null)
            {
                Debug.Log("[StarFieldTest] Rebuilding star field...");
                cc.RebuildSkyDome();
                Debug.Log("[StarFieldTest] RebuildSkyDome called successfully!");
            }
            else
            {
                Debug.LogError("[StarFieldTest] ConstellationController not found on this GameObject!");
            }
        }

        [ContextMenu("Force Star Visibility")]
        public void ForceVisibility()
        {
            var cc = GetComponent<ProjectC.Core.ConstellationController>();
            if (cc != null)
            {
                var method = cc.GetType().GetMethod("SetStarVisibility", 
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if (method != null)
                {
                    method.Invoke(cc, new object[] { 1f });
                    Debug.Log("[StarFieldTest] SetStarVisibility(1f) called!");
                }
            }
        }
    }
}
