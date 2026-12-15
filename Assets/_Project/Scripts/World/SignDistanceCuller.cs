// Project C: T-PERF64 — дистанционный куллинг вывесок (5065 TMP-текстов + пластины, без него — всегда).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectC.World
{
    /// <summary>
    /// Вывеска = корень HouseSign_* (рендерер доски) + Plate + Text (TMP).
    /// Дальше 400 м от ближайшей геймплейной камеры сборка гасится целиком (renderer.enabled=false,
    /// с гистерезисом включения на 320 м); ближе — возвращается. Текст на 400 м уже субпиксельный,
    /// поппинг не читается. Сборки регистрируются инкрементально по sceneLoaded, тик — курсорным
    /// срезом по 512 сборок за 0.1 с. Floating Origin безопасен: позиции читаются живьём из трансформов.
    /// Хостер — общий ViewDistanceRuntime (как у бюджетов), авто-запуск как у ShadowBudget.
    /// </summary>
    [DisallowMultipleComponent]
    public class SignDistanceCuller : MonoBehaviour
    {
        [Tooltip("Дальше этой дистанции (м) вывеска гаснет.")]
        [SerializeField] private float hideDistance = 400f;

        [Tooltip("Ближе этой дистанции (м) вывеска включается обратно (гистерезис).")]
        [SerializeField] private float showDistance = 320f;

        private sealed class Entry
        {
            public Transform root;
            public UnityEngine.SceneManagement.Scene scene;
            public Renderer[] renderers;
            public bool[] baseEnabled;
            public bool visible = true;
            // T-PERF68: кэш позиции через дельту якоря (WorldRoot) — без чтения transform.position на каждую вывеску.
            public Transform anchor;
            public Vector3 anchorPos;
            public Vector3 storePos;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly Dictionary<Transform, Vector3> _deltaCache = new Dictionary<Transform, Vector3>();
        private int _cursor;
        private float _timer;

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            if (!Application.isPlaying) return;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.IsValid() && scene.isLoaded) BuildScene(scene);
            }
            // T-PERF64: разнесение фазы первого свипа между директорами.
            _timer = (int)(EntityId.ToULong(GetEntityId()) & 3) * 0.03f;
            Debug.Log("[SignCuller] Вывесок собрано: " + _entries.Count);
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            RestoreAll();
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode)
        {
            if (Application.isPlaying) BuildScene(scene);
        }

        private void OnSceneUnloaded(UnityEngine.SceneManagement.Scene scene)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
                if (_entries[i].scene == scene) _entries.RemoveAt(i);
        }

        private void BuildScene(UnityEngine.SceneManagement.Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            for (int ri = 0; ri < roots.Length; ri++)
            {
                var transforms = roots[ri].GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < transforms.Length; i++)
                {
                    var t = transforms[i];
                    if (t == null || !t.name.StartsWith("HouseSign")) continue;
                    if (t.childCount == 0 && t.GetComponent<Renderer>() == null) continue;

                    var renderers = t.GetComponentsInChildren<Renderer>(true);
                    if (renderers == null || renderers.Length == 0) continue;
                    var baseEnabled = new bool[renderers.Length];
                    for (int r = 0; r < renderers.Length; r++)
                        baseEnabled[r] = renderers[r] != null && renderers[r].enabled;

                    Transform anchor = null;
                    for (var p = t.parent; p != null; p = p.parent)
                    {
                        if (p.name.StartsWith("WorldRoot")) { anchor = p; break; }
                    }

                    _entries.Add(new Entry
                    {
                        root = t, scene = scene, renderers = renderers, baseEnabled = baseEnabled, visible = true,
                        anchor = anchor,
                        anchorPos = anchor != null ? anchor.position : Vector3.zero,
                        storePos = t.position,
                    });
                }
            }
        }

        private void Update()
        {
            if (!Application.isPlaying || _entries.Count == 0) return;
            _timer -= Time.unscaledDeltaTime;
            if (_timer > 0f) return;
            _timer = 0.1f;

            var cams = GameplayCameraProvider.GameCameras;
            if (cams.Count == 0) return;

            float hideSqr = hideDistance * hideDistance;
            float showSqr = showDistance * showDistance;
            _deltaCache.Clear();
            int n = System.Math.Min(512, _entries.Count);
            for (int k = 0; k < n; k++)
            {
                if (_cursor >= _entries.Count) _cursor = 0;
                var entry = _entries[_cursor++];
                if (entry.root == null)
                {
                    _entries.Remove(entry);
                    _cursor--;
                    continue;
                }

                Vector3 p;
                if (entry.anchor != null)
                {
                    if (!_deltaCache.TryGetValue(entry.anchor, out var delta))
                    {
                        delta = entry.anchor.position - entry.anchorPos;
                        _deltaCache[entry.anchor] = delta;
                    }
                    p = entry.storePos + delta;
                }
                else
                {
                    p = entry.root.position;
                }
                float best = float.MaxValue;
                for (int c = 0; c < cams.Count; c++)
                {
                    if (cams[c] == null) continue;
                    float d = (cams[c].transform.position - p).sqrMagnitude;
                    if (d < best) best = d;
                }
                if (best == float.MaxValue) continue;

                bool want = entry.visible ? best <= hideSqr : best <= showSqr;
                if (want == entry.visible) continue;
                entry.visible = want;
                for (int r = 0; r < entry.renderers.Length; r++)
                {
                    var renderer = entry.renderers[r];
                    if (renderer != null) renderer.enabled = want && entry.baseEnabled[r];
                }
            }
        }

        private void RestoreAll()
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                var entry = _entries[i];
                if (entry.root == null) continue;
                for (int r = 0; r < entry.renderers.Length; r++)
                {
                    var renderer = entry.renderers[r];
                    if (renderer != null) renderer.enabled = entry.baseEnabled[r];
                }
                entry.visible = true;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindAnyObjectByType<SignDistanceCuller>() != null) return;

            var host = GameObject.Find(DoorVisibilityBudget.HostName);
            if (host == null)
            {
                host = new GameObject(DoorVisibilityBudget.HostName);
                DontDestroyOnLoad(host);
            }
            if (host.GetComponent<SignDistanceCuller>() == null)
                host.AddComponent<SignDistanceCuller>();
        }
    }
}
