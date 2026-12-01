// Project C: Real-Time Combat Engine — T-HIGHLIGHT-01
// TargetHighlightService: client-side singleton for target outline highlighting.
// Applies/removes M_TargetOutline material on target's SkinnedMeshRenderer/MeshRenderer.
// Auto-expires highlights after configurable duration.
//
// Design: docs/Character/Skills/real-time-combat/100_TARGET_HIGHLIGHT_AND_SWITCHING.md §1.1

using System.Collections;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace ProjectC.Combat.Client
{
    /// <summary>
    /// Client-only singleton. Manages outline material on the current highlighted target.
    /// Created in NetworkManagerController alongside CombatClientState.
    /// </summary>
    public class TargetHighlightService : MonoBehaviour
    {
        private static readonly ProfilerMarker ApplyOutlineMarker = new("Combat.TargetHighlight.Apply");
        private static readonly ProfilerMarker RemoveOutlineMarker = new("Combat.TargetHighlight.Remove");

        public static TargetHighlightService Instance { get; private set; }

        [Header("Outline Settings")]
        [Tooltip("Outline material (M_TargetOutline.mat). Loaded from Resources if null.")]
        [SerializeField] private Material _outlineMaterial;

        [Tooltip("Default highlight duration in seconds. 0 = infinite (until Clear).")]
        [SerializeField] private float _defaultDuration = 1.5f;

        private GameObject _currentTarget;
        private Coroutine _expireRoutine;
        private readonly List<Renderer> _renderers = new();
        private readonly List<Material> _materials = new();

        // === Lifecycle ===

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[TargetHighlightService] Replacing existing Instance (duplicate).");
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            // Load outline material from Resources if not assigned.
            if (_outlineMaterial == null)
            {
                _outlineMaterial = Resources.Load<Material>("Materials/M_TargetOutline");
                if (_outlineMaterial == null)
                {
                    Debug.LogError("[TargetHighlightService] M_TargetOutline.mat not found in Resources/Materials/. Outline highlighting will not work.");
                }
            }
        }

        private void OnDestroy()
        {
            Clear();
            if (Instance == this) Instance = null;
        }

        // === Public API ===

        /// <summary>
        /// Highlight a target GameObject with outline for the specified duration.
        /// Pass duration=0 for infinite highlight (until Clear() is called).
        /// Pass target=null to clear immediately.
        /// </summary>
        public void Highlight(GameObject target, float duration = -1f)
        {
            if (duration < 0f) duration = _defaultDuration;

            // Same target — just refresh the timer.
            if (target == _currentTarget)
            {
                if (duration > 0f) RestartExpireTimer(duration);
                return;
            }

            // Switch target: clear old, apply new.
            Clear();

            if (target == null) return;

            _currentTarget = target;
            ApplyOutline(target);

            if (duration > 0f) RestartExpireTimer(duration);
        }

        /// <summary>
        /// Remove outline from the current target immediately.
        /// </summary>
        public void Clear()
        {
            if (_expireRoutine != null)
            {
                StopCoroutine(_expireRoutine);
                _expireRoutine = null;
            }

            if (_currentTarget != null)
            {
                RemoveOutline(_currentTarget);
                _currentTarget = null;
            }
        }

        /// <summary>
        /// Returns the currently highlighted GameObject, or null.
        /// </summary>
        public GameObject CurrentTarget => _currentTarget;

        // === Internal ===

        private void ApplyOutline(GameObject target)
        {
            if (_outlineMaterial == null) return;
            using var applyScope = ApplyOutlineMarker.Auto();

            target.GetComponentsInChildren(false, _renderers);
            foreach (var renderer in _renderers)
            {
                if (renderer == null) continue;
                if (renderer is SkinnedMeshRenderer ||
                    (renderer is MeshRenderer && !renderer.gameObject.name.Contains("VisualMarker")))
                {
                    AddOutlineToRenderer(renderer);
                }
            }
            _renderers.Clear();
            _materials.Clear();
        }

        private void AddOutlineToRenderer(Renderer renderer)
        {
            renderer.GetSharedMaterials(_materials);
            if (_materials.Contains(_outlineMaterial)) return;
            _materials.Add(_outlineMaterial);
            renderer.SetSharedMaterials(_materials);
        }

        private void RemoveOutline(GameObject target)
        {
            if (_outlineMaterial == null) return;
            using var removeScope = RemoveOutlineMarker.Auto();

            target.GetComponentsInChildren(false, _renderers);
            foreach (var renderer in _renderers)
            {
                if (renderer != null && (renderer is SkinnedMeshRenderer || renderer is MeshRenderer))
                {
                    RemoveOutlineFromRenderer(renderer);
                }
            }
            _renderers.Clear();
            _materials.Clear();
        }

        private void RemoveOutlineFromRenderer(Renderer renderer)
        {
            renderer.GetSharedMaterials(_materials);
            int previousCount = _materials.Count;
            for (int index = previousCount - 1; index >= 0; index--)
            {
                if (_materials[index] == _outlineMaterial) _materials.RemoveAt(index);
            }
            if (_materials.Count != previousCount) renderer.SetSharedMaterials(_materials);
        }

        private void RestartExpireTimer(float duration)
        {
            if (_expireRoutine != null)
            {
                StopCoroutine(_expireRoutine);
            }
            _expireRoutine = StartCoroutine(ExpireAfter(duration));
        }

        private IEnumerator ExpireAfter(float duration)
        {
            yield return new WaitForSeconds(duration);
            Clear();
        }
    }
}
