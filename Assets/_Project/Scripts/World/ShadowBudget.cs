// Project C: бюджет теней для дальних корней геометрии (T-CULL01 / Stage 2b, H3)
// Слой дистанции тени не режет: дальняя геометрия продолжает попадать в shadow-culling.
// Здесь по именам корней (дефолт Primum_farms) гасится Renderer.shadowCastingMode — группами,
// по дистанции до ближайшей геймплейной камеры, с гистерезисом и обновлением ~3 Гц.
// Фермы стоят за несколько километров и в кадр теней не попадают; если игрок подлетит —
// тени включаются обратно по тому же гистерезису, поэтому визуал не ломается навсегда.
// Что НЕ делает: не трогает меши, материалы, коллайдеры, Light и SetActive.
// Floating Origin: мировые позиции не кэшируются, группы читаются живьём каждый тик.
// Хостер — тот же скрытый DontDestroyOnLoad-объект ViewDistanceRuntime. Camera.main не используется.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ProjectC.World
{
    [DisallowMultipleComponent]
    public class ShadowBudget : MonoBehaviour
    {
        [Header("Корни дальней геометрии")]
        [Tooltip("Имена корней в сцене мира. Группа = прямой ребёнок корня (ферма/чанк).")]
        [SerializeField] private string[] farRootNames = { "Primum_farms" };

        [Header("Порог теней")]
        [Tooltip("Ближе этого расстояния тени включаются обратно (гистерезис).")]
        [SerializeField] private float shadowOnDistance = 50f;

        [Tooltip("Дальше этого расстояния тени выключаются (гистерезис).")]
        [SerializeField] private float shadowOffDistance = 60f;

        [Tooltip("Частота обновления бюджета, с. 2–4 Гц.")]
        [SerializeField] private float updateInterval = 0.33f;

        [Tooltip("Как часто пробовать найти корни, если их ещё нет (сцена мира грузится позже).")]
        [SerializeField] private float rebuildInterval = 2f;

        [Tooltip("Слой дверей игнорируется здесь: его тени ведёт DoorVisibilityBudget.")]
        [SerializeField] private int skippedLayer = 10;

        private class ShadowGroup
        {
            public Transform root;
            public UnityEngine.SceneManagement.Scene scene;
            public ulong rootId;
            public readonly List<Renderer> renderers = new List<Renderer>();
            public readonly List<ShadowCastingMode> baseModes = new List<ShadowCastingMode>();
            public bool shadowsOn = true;
        }

        private readonly List<ShadowGroup> _groups = new List<ShadowGroup>();
        private readonly List<Camera> _cameras = new List<Camera>();
        // T-PERF64: инканменты по сценам вместо сигнатуры T-PERF59 (та не работала при аддитивной догрузке).
        private readonly HashSet<ulong> _registeredRootIds = new HashSet<ulong>();

        private float _cameraTimer;
        private float _updateTimer;
        private float _rebuildTimer;

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            // T-PERF64: разнесение фаз тиков/ре-сканов камер между директорами (не в один кадр).
            _cameraTimer = 0.13f;
            _updateTimer = updateInterval * 0.17f;
            Build();
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            Restore();
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode)
        {
            // T-PERF64: регистрируем только новую сцену, а не все заново.
            BuildScene(scene);
            GameplayCameraProvider.Invalidate();
        }

        private void OnSceneUnloaded(UnityEngine.SceneManagement.Scene scene)
        {
            PurgeScene(scene);
        }

        private void Update()
        {
            _cameraTimer += Time.unscaledDeltaTime;
            if (_cameraTimer >= 1f)
            {
                _cameraTimer = 0f;
                RefreshCameras();
            }

            _rebuildTimer += Time.unscaledDeltaTime;
            if (_groups.Count == 0 && _rebuildTimer >= rebuildInterval)
            {
                _rebuildTimer = 0f;
                Build(); // T-PERF64: мир ещё не загружен — повторный проход (дедуп по корням дешёв)
            }

            if (_groups.Count == 0 || _cameras.Count == 0) return;

            _updateTimer += Time.unscaledDeltaTime;
            if (_updateTimer < updateInterval) return;
            _updateTimer = 0f;
            UpdateShadows();
        }

        private void Build()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.IsValid() && scene.isLoaded) BuildScene(scene);
            }
        }

        // T-PERF64: группы только из указанной сцены (инкрементально, без полного перескана).
        private void BuildScene(UnityEngine.SceneManagement.Scene scene)
        {
            if (farRootNames == null || farRootNames.Length == 0) return;
            int before = _groups.Count;
            var roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
                RegisterFarRoots(roots[i].transform);

            if (_groups.Count > before)
                Debug.Log("[ShadowBudget] Групп дальней геометрии: " + _groups.Count + ", рендереров: " + CountRenderers() +
                          ", тени off дальше " + shadowOffDistance.ToString("F0") + " м.");
        }

        private void RegisterFarRoots(Transform t)
        {
            if (IsFarRoot(t.name))
            {
                if (t.childCount == 0) AddGroup(t);
                else for (int c = 0; c < t.childCount; c++) AddGroup(t.GetChild(c));
                return; // вложенные одноимённые корни не ищем — группа = прямой ребёнок, как раньше
            }
            for (int i = 0; i < t.childCount; i++) RegisterFarRoots(t.GetChild(i));
        }

        private void PurgeScene(UnityEngine.SceneManagement.Scene scene)
        {
            for (int g = _groups.Count - 1; g >= 0; g--)
            {
                if (_groups[g].scene != scene) continue;
                _registeredRootIds.Remove(_groups[g].rootId);
                _groups.RemoveAt(g);
            }
        }

        private bool IsFarRoot(string name)
        {
            for (int i = 0; i < farRootNames.Length; i++)
                if (!string.IsNullOrEmpty(farRootNames[i]) && farRootNames[i] == name) return true;
            return false;
        }

        private void AddGroup(Transform t)
        {
            if (t == null) return;
            if (_registeredRootIds.Contains(EntityId.ToULong(t.GetEntityId()))) return; // T-PERF64: уже зарегистрирован
            var renderers = t.GetComponentsInChildren<Renderer>(includeInactive: false);
            if (renderers == null || renderers.Length == 0) return;

            var group = new ShadowGroup { root = t, scene = t.gameObject.scene, rootId = EntityId.ToULong(t.GetEntityId()), shadowsOn = true };
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null || r.gameObject.layer == skippedLayer) continue;
                group.renderers.Add(r);
                group.baseModes.Add(r.shadowCastingMode);
            }
            if (group.renderers.Count > 0)
            {
                _groups.Add(group);
                _registeredRootIds.Add(EntityId.ToULong(t.GetEntityId()));
            }
        }

        private int CountRenderers()
        {
            int n = 0;
            for (int i = 0; i < _groups.Count; i++) n += _groups[i].renderers.Count;
            return n;
        }

        private void RefreshCameras()
        {
            _cameras.Clear();
            // T-PERF64: единый провайдер камер (один Camera.allCameras на всех, кэш 1 Гц)
            // вместо собственного FindObjectsByType<Camera> — тот давал синхронный спайк
            // одновременно у четырёх директоров раз в секунду.
            var all = GameplayCameraProvider.GameCameras;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null) _cameras.Add(all[i]);
        }

        private void UpdateShadows()
        {
            for (int g = _groups.Count - 1; g >= 0; g--)
            {
                ShadowGroup group = _groups[g];
                if (group.root == null || group.renderers.Count == 0)
                {
                    _registeredRootIds.Remove(group.rootId);
                    _groups.RemoveAt(g); // T-PERF64: корень умер — группу выкидываем (sceneUnloaded чистит свои)
                    continue;
                }

                float nearestSqr = float.MaxValue;
                Vector3 rootPos = group.root.position;
                for (int c = 0; c < _cameras.Count; c++)
                {
                    var cam = _cameras[c];
                    if (cam == null) continue;
                    float d = (rootPos - cam.transform.position).sqrMagnitude;
                    if (d < nearestSqr) nearestSqr = d;
                }
                if (nearestSqr == float.MaxValue) continue;

                float distance = Mathf.Sqrt(nearestSqr);
                bool want = group.shadowsOn ? distance <= shadowOffDistance : distance < shadowOnDistance;
                if (want == group.shadowsOn) continue;

                group.shadowsOn = want;
                for (int r = 0; r < group.renderers.Count; r++)
                {
                    var renderer = group.renderers[r];
                    if (renderer == null) continue;
                    renderer.shadowCastingMode = want ? group.baseModes[r] : ShadowCastingMode.Off;
                }
            }
        }

        private void Restore()
        {
            for (int g = 0; g < _groups.Count; g++)
            {
                var group = _groups[g];
                for (int r = 0; r < group.renderers.Count; r++)
                {
                    var renderer = group.renderers[r];
                    if (renderer == null) continue;
                    renderer.shadowCastingMode = group.baseModes[r];
                }
            }
            _groups.Clear();
            _cameras.Clear();
            _registeredRootIds.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindAnyObjectByType<ShadowBudget>() != null) return;

            var host = GameObject.Find(DoorVisibilityBudget.HostName);
            if (host == null)
            {
                host = new GameObject(DoorVisibilityBudget.HostName);
                DontDestroyOnLoad(host);
            }
            if (host.GetComponent<ShadowBudget>() == null)
                host.AddComponent<ShadowBudget>();
        }

        private void OnValidate()
        {
            if (shadowOffDistance < shadowOnDistance) shadowOffDistance = shadowOnDistance;
            if (updateInterval < 0.1f) updateInterval = 0.1f;
            if (rebuildInterval < 0.1f) rebuildInterval = 0.1f;
        }
    }
}
