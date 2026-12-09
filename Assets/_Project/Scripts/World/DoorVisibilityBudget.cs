// Project C: бюджет видимости дверей (T-CULL01 / Stage 2, H3)
// Двери города и ферм вынесены на слой PRIMUM_DOORS (10) — здесь два независимых механизма:
//   1) Camera.layerCullDistances[10] — дистанция прорисовки дверей для геймплейных камер;
//      сцену не правит, камера runtime-рига создаётся после загрузки мира, поэтому камеры
//      пере-проверяются раз в секунду. AtmosphereCamera (far 10, слой PCMM_Atmosphere) не
//      попадает в выборку: она не рисует слой дверей и не должна задавать их дальность.
//   2) Бюджет теней: слой дистанции тени НЕ режет, поэтому shadowCastingMode гасится отдельно,
//      группами (корень двери = её Collider), с гистерезисом 50/60 м и обновлением ~3 Гц.
// Что НЕ делает: не трогает DoorController, коллайдеры, материалы и SetActive.
// Floating Origin: мировые позиции не кэшируются — камеры и группы читаются живьём каждый тик.
// Хостер — скрытый DontDestroyOnLoad-объект ViewDistanceRuntime (тот же, что у T-LOD01),
// чтобы не появлялся второй служебный корень. Camera.main не используется.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using ProjectC.Ship;

namespace ProjectC.World
{
    [DisallowMultipleComponent]
    public class DoorVisibilityBudget : MonoBehaviour
    {
        public const string DoorLayerName = "PRIMUM_DOORS";
        public const int DoorLayer = 10;
        public const string HostName = "ViewDistanceRuntime";

        [Header("Дистанция прорисовки дверей (Camera.layerCullDistances)")]
        [Tooltip("Метры. 0 = не ограничивать. Тени слоем не режутся — для них бюджет ниже.")]
        [SerializeField] private float doorCullDistance = 150f;

        [Tooltip("Как часто пере-проверять геймплейные камеры (с): риг камеры создаётся после загрузки мира.")]
        [SerializeField] private float cameraRescanInterval = 1f;

        [Header("Бюджет теней дверей (Renderer.shadowCastingMode)")]
        [SerializeField] private bool shadowBudgetEnabled = true;

        [Tooltip("Ближе этого расстояния тени включаются обратно (гистерезис).")]
        [SerializeField] private float shadowOnDistance = 50f;

        [Tooltip("Дальше этого расстояния тени выключаются (гистерезис).")]
        [SerializeField] private float shadowOffDistance = 60f;

        [Tooltip("Частота обновления бюджета, с. 2–4 Гц: не переписываем рендереры каждый кадр.")]
        [SerializeField] private float shadowUpdateInterval = 0.33f;

        [Tooltip("Как часто пробовать собрать группы, если их ещё нет (сцена мира грузится позже).")]
        [SerializeField] private float rebuildInterval = 2f;

        /// <summary>Группа двери: корень с коллайдером + его рендереры с исходными режимами теней.</summary>
        private class DoorGroup
        {
            public Transform root;
            public Vector3 position;
            public readonly List<Renderer> renderers = new List<Renderer>();
            public readonly List<ShadowCastingMode> baseModes = new List<ShadowCastingMode>();
            public bool shadowsOn = true;
            // T-PERF24: дистанция до камер на момент последнего перемера.
            public float nearestDistance;
            public bool measured;
        }

        // T-PERF24: Δ-граница. Каждый тик перемеряются только группы, у которых вердикт может
        // перевернуться от сдвига камер; раз в FullSweepTicks тиков (~1.3 с при 3 Гц) — полный перемер.
        private const int FullSweepTicks = 4;

        private readonly List<DoorGroup> _groups = new List<DoorGroup>();
        private readonly List<Camera> _cameras = new List<Camera>();
        // T-PERF16: позиции живут только внутри тика — Floating Origin безопасен.
        private readonly List<Vector3> _cameraPositions = new List<Vector3>();
        // T-PERF24: позиции прошлого тика — только для оценки сдвига камер внутри тика.
        private readonly List<Vector3> _lastCameraPositions = new List<Vector3>();
        private bool _cameraSnapshotValid;
        private float _cameraTravelSinceSweep;
        private int _ticksSinceFullSweep;
        private Transform _worldAnchor;
        private Vector3 _worldAnchorPos;
        private bool _worldAnchorValid;

        private int _doorMask;
        private float _cameraTimer;
        private float _shadowTimer;
        private float _rebuildTimer;
        private bool _needRebuild;
        private bool _warnedMissingLayer;

        private void Awake()
        {
            _doorMask = 1 << DoorLayer;
            // T-PERF41: сдвиг фазы на пол-интервала относительно CityShadowBudget,
            // чтобы оба бюджета теней никогда не стреляли в один и тот же кадр.
            _shadowTimer = shadowUpdateInterval * 0.5f;
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            // Только в Play Mode: Build()/UpdateShadows() переписывают СЕРИАЛИЗОВАННЫЙ
            // Renderer.shadowCastingMode. В edit mode это записывает runtime-состояние
            // в саму сцену (и попадает в сейв) — так в WorldScene_0_0 оказались
            // 5 346 override'ов m_CastShadows: 0 после edit-mode пробы Stage 2.
            if (!Application.isPlaying) return;
            Build();
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            RestoreCameras();
            RestoreShadows();
        }

        /// <summary>
        /// Возврат исходных режимов теней при выключении. Нужно потому, что сцена не
        /// перезагружается на выходе из Play Mode (EnterPlayModeOptions): runtime-значения
        /// shadowCastingMode остаются в объектах сцены и могут попасть в сейв.
        /// </summary>
        private void RestoreShadows()
        {
            for (int g = 0; g < _groups.Count; g++)
            {
                DoorGroup group = _groups[g];
                if (group.root == null) continue;
                for (int r = 0; r < group.renderers.Count; r++)
                {
                    var renderer = group.renderers[r];
                    if (renderer == null) continue;
                    renderer.shadowCastingMode = group.baseModes[r];
                }
                group.shadowsOn = true;
            }
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode)
        {
            _needRebuild = true;
            _cameraTimer = cameraRescanInterval;
        }

        private void Update()
        {
            _cameraTimer += Time.unscaledDeltaTime;
            if (_cameraTimer >= cameraRescanInterval)
            {
                _cameraTimer = 0f;
                RefreshCameras(true);
            }

            _rebuildTimer += Time.unscaledDeltaTime;
            if ((_needRebuild || _groups.Count == 0) && _rebuildTimer >= rebuildInterval)
            {
                _rebuildTimer = 0f;
                Build();
            }

            if (!shadowBudgetEnabled || _groups.Count == 0 || _cameras.Count == 0) return;

            _shadowTimer += Time.unscaledDeltaTime;
            if (_shadowTimer < shadowUpdateInterval) return;
            _shadowTimer = 0f;
            UpdateShadows();
        }

        // ---------------------------------------------------------------- группы

        private void Build()
        {
            _needRebuild = false;
            _rebuildTimer = 0f;
            _groups.Clear();
            _worldAnchor = null;
            _worldAnchorValid = false;

            var renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            var map = new Dictionary<Transform, DoorGroup>();

            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null || r.gameObject.layer != DoorLayer) continue;

                Transform root = ResolveDoorRoot(r.transform);
                if (root == null) continue;

                DoorGroup group;
                if (!map.TryGetValue(root, out group))
                {
                    Vector3 pos = root.position;
                    if (!_worldAnchorValid)
                    {
                        _worldAnchor = root;
                        _worldAnchorPos = pos;
                        _worldAnchorValid = true;
                    }
                    group = new DoorGroup { root = root, position = pos, shadowsOn = true };
                    map[root] = group;
                    _groups.Add(group);
                }

                group.renderers.Add(r);
                group.baseModes.Add(r.shadowCastingMode);
            }

            if (_groups.Count == 0 && !_warnedMissingLayer)
            {
                _warnedMissingLayer = true;
                Debug.LogWarning("[DoorBudget] На слое " + DoorLayer + " (" + DoorLayerName + ") нет ни одного рендерера " +
                                 "двери: дистанция прорисовки и бюджет теней не работают. " +
                                 "Назначьте слой дверным префабам (Project C → Culling → Door Layer).");
            }
            else if (_groups.Count > 0)
            {
                _warnedMissingLayer = false;
                Debug.Log("[DoorBudget] Групп дверей: " + _groups.Count + ", рендереров: " + CountRenderers() +
                          ", дистанция: " + doorCullDistance.ToString("F0") + " м, тени off дальше " +
                          shadowOffDistance.ToString("F0") + " м.");
            }
        }

        private int CountRenderers()
        {
            int n = 0;
            for (int i = 0; i < _groups.Count; i++) n += _groups[i].renderers.Count;
            return n;
        }

        /// <summary>
        /// Корень двери = ближайший предок с DoorController (авторитетная единица двери: на нём
        /// и коллайдер, и створки), иначе ближайший предок с коллайдером. Без этого деления
        /// группами становились бы меши с собственными коллайдерами (5488 вместо 2598).
        /// </summary>
        private static Transform ResolveDoorRoot(Transform t)
        {
            Transform colliderRoot = null;
            var node = t;
            for (int depth = 0; depth < 8 && node != null; depth++)
            {
                if (node.GetComponent<DoorController>() != null) return node;
                if (colliderRoot == null && node.GetComponent<Collider>() != null) colliderRoot = node;
                node = node.parent;
            }
            if (colliderRoot != null) return colliderRoot;
            return t.parent != null ? t.parent : t;
        }

        // --------------------------------------------------------------- камеры

        /// <summary>
        /// Геймплейные камеры: тип Game, без RenderTexture, рисуют слой дверей и имеют
        /// рабочий far (AtmosphereCamera меню имеет far 10 и слой PCMM_Atmosphere — отсекается).
        /// </summary>
        private void RefreshCameras(bool applyDistance)
        {
            _cameras.Clear();
            // Camera.allCameras заполняется только во время рендера (в edit mode он пуст),
            // поэтому перебираем объекты так же, как ViewDistanceApplier.
            var all = FindObjectsByType<Camera>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                var cam = all[i];
                if (cam == null || !cam.isActiveAndEnabled) continue;
                if (cam.cameraType != CameraType.Game) continue;
                if (cam.targetTexture != null) continue;
                if (cam.farClipPlane < 50f) continue;
                if ((cam.cullingMask & _doorMask) == 0) continue;

                _cameras.Add(cam);
                if (applyDistance) ApplyLayerDistance(cam);
            }

            // T-PERF24: состав камер мог смениться — прошлые позиции больше не сопоставимы.
            _cameraSnapshotValid = false;
        }

        private void ApplyLayerDistance(Camera cam)
        {
            float want = doorCullDistance > 0f ? doorCullDistance : 0f;
            float[] current = cam.layerCullDistances;
            if (current != null && current.Length > DoorLayer && Mathf.Approximately(current[DoorLayer], want)) return;

            var arr = new float[32];
            if (current != null)
            {
                int copy = Mathf.Min(current.Length, 32);
                for (int i = 0; i < copy; i++) arr[i] = current[i];
            }
            arr[DoorLayer] = want;
            cam.layerCullDistances = arr;
            // T-PERF25: в SRP (URP) layerCullSpherical не поддерживается — установка даёт варнинг рунтайма
            // «You can use Camera.layerCullSpherical only with the built-in renderer» на каждую камеру,
            // а сами layerCullDistances в URP игнорируются. Флаг чиним только на встроенном рендере.
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null) cam.layerCullSpherical = false;
        }

        private void RestoreCameras()
        {
            for (int i = 0; i < _cameras.Count; i++)
            {
                var cam = _cameras[i];
                if (cam == null) continue;
                float[] current = cam.layerCullDistances;
                if (current == null || current.Length <= DoorLayer || current[DoorLayer] <= 0f) continue;
                current[DoorLayer] = 0f;
                cam.layerCullDistances = current;
            }
            _cameras.Clear();
            _cameraSnapshotValid = false;
            _lastCameraPositions.Clear();
        }

        // ---------------------------------------------------------------- тени

        private void UpdateShadows()
        {
            // T-PERF41: сдвиг кэша позиций дверей при Floating Origin rebase по дельте якоря.
            if (_worldAnchorValid && _worldAnchor != null)
            {
                Vector3 curAnchor = _worldAnchor.position;
                Vector3 worldDelta = curAnchor - _worldAnchorPos;
                if (worldDelta.sqrMagnitude > 0.01f)
                {
                    for (int i = 0; i < _groups.Count; i++)
                        _groups[i].position += worldDelta;
                    for (int c = 0; c < _lastCameraPositions.Count; c++)
                        _lastCameraPositions[c] += worldDelta;
                    _worldAnchorPos = curAnchor;
                }
            }

            _cameraPositions.Clear();
            for (int c = 0; c < _cameras.Count; c++)
            {
                var cam = _cameras[c];
                if (cam != null) _cameraPositions.Add(cam.transform.position);
            }
            if (_cameraPositions.Count == 0) return;

            bool resetSnapshot = !_cameraSnapshotValid || _lastCameraPositions.Count != _cameraPositions.Count;
            float frameDelta = 0f;
            if (!resetSnapshot)
            {
                for (int c = 0; c < _cameraPositions.Count; c++)
                {
                    float delta = (_cameraPositions[c] - _lastCameraPositions[c]).magnitude;
                    if (delta > frameDelta) frameDelta = delta;
                }
            }

            float shadowOnDistanceSqr = shadowOnDistance * shadowOnDistance;
            float shadowOffDistanceSqr = shadowOffDistance * shadowOffDistance;
            for (int g = _groups.Count - 1; g >= 0; g--)
            {
                DoorGroup group = _groups[g];
                // Δ-граница: тени снимаются только при дистанции ≤ off, включаются только при < on.
                if (!resetSnapshot && group.measured)
                {
                    float updatedMinDist = group.nearestDistance - frameDelta;
                    group.nearestDistance = updatedMinDist;
                    if (updatedMinDist > (group.shadowsOn ? shadowOffDistance : shadowOnDistance))
                        continue;
                }

                // Union по камерам: Renderer.enabled/shadowCastingMode глобальны, поэтому
                // тени нужны, пока дверь близка хотя бы к одной геймплейной камере.
                float nearestSqr = float.MaxValue;
                Vector3 doorPos = group.position;
                for (int c = 0; c < _cameraPositions.Count; c++)
                {
                    float d = (doorPos - _cameraPositions[c]).sqrMagnitude;
                    if (d < nearestSqr) nearestSqr = d;
                }

                bool want = group.shadowsOn
                    ? nearestSqr <= shadowOffDistanceSqr
                    : nearestSqr < shadowOnDistanceSqr;
                group.measured = true;
                group.nearestDistance = Mathf.Sqrt(nearestSqr);
                if (want == group.shadowsOn) continue;

                if (group.root == null || group.renderers.Count == 0)
                {
                    _groups.RemoveAt(g);
                    _needRebuild = true;
                    continue;
                }

                group.shadowsOn = want;
                for (int r = 0; r < group.renderers.Count; r++)
                {
                    var renderer = group.renderers[r];
                    if (renderer == null) continue;
                    renderer.shadowCastingMode = want ? group.baseModes[r] : ShadowCastingMode.Off;
                }
            }

            _lastCameraPositions.Clear();
            for (int c = 0; c < _cameraPositions.Count; c++) _lastCameraPositions.Add(_cameraPositions[c]);
            _cameraSnapshotValid = true;
        }

        // ------------------------------------------------------------ хостинг

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindAnyObjectByType<DoorVisibilityBudget>() != null) return;

            var host = GameObject.Find(HostName);
            if (host == null)
            {
                host = new GameObject(HostName);
                DontDestroyOnLoad(host);
            }
            if (host.GetComponent<DoorVisibilityBudget>() == null)
                host.AddComponent<DoorVisibilityBudget>();
        }

        private void OnValidate()
        {
            if (shadowOffDistance < shadowOnDistance) shadowOffDistance = shadowOnDistance;
            if (shadowUpdateInterval < 0.1f) shadowUpdateInterval = 0.1f;
            if (cameraRescanInterval < 0.1f) cameraRescanInterval = 0.1f;
            if (rebuildInterval < 0.1f) rebuildInterval = 0.1f;
        }
    }
}
