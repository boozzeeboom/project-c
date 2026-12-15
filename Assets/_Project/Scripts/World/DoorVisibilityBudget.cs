// Project C: бюджет видимости дверей (T-CULL01 / Stage 2, H3)
// Двери города и ферм вынесены на слой PRIMUM_DOORS (10) — здесь два независимых механизма:
//   1) Camera.layerCullDistances[10] — дистанция прорисовки дверей для геймплейных камер;
//      сцену не правит, камера runtime-рига создаётся после загрузки мира, поэтому камеры
//      пере-проверяются раз в секунду. AtmosphereCamera (far 10, слой PCMM_Atmosphere) не
//      попадает в выборку: она не рисует слой дверей и не должна задавать их дальность.
//   2) Бюджет теней: слой дистанции тени НЕ режет, поэтому shadowCastingMode гасится отдельно,
//      группами (корень двери = её Collider), с гистерезисом 50/60 м и обновлением ~3 Гц.
//   3) T-PERF47: бюджет коллайдеров. 13 131 коллайдер слоя дверей в WorldScene_0_0 платит
//      broadphase каждый physics-шаг, хотя нужен он только локальному игроку рядом с дверью:
//      корабли дверей не касаются (лидар исключает с T-PERF43), NPC сквозь двери не ходят,
//      взаимодействие — пешком в ~2 м. T-PERF51: дистанция считается от игрока (не от камеры —
//      камера в третьем лице отстаёт до 15 м и съедала запас), радиусы 15/25 м: при тике 3 Гц
//      и спринте ~12 м/с это ≥3 тика запаса до двери. На OnDisable — восстановление.
// Что НЕ делает: не трогает DoorController, материалы и SetActive.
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

        [Header("Бюджет коллайдеров дверей (T-PERF47)")]
        [SerializeField] private bool colliderBudgetEnabled = true;

        [Tooltip("Ближе этого расстояния от локального игрока коллайдеры дверей включаются обратно (гистерезис).")]
        [SerializeField] private float colliderOnDistance = 15f;

        [Tooltip("Дальше этого расстояния от игрока коллайдеры гасятся: broadphase их пропускает полностью.")]
        [SerializeField] private float colliderOffDistance = 25f;

        /// <summary>Группа двери: корень с коллайдером + его рендереры с исходными режимами теней.</summary>
        private class DoorGroup
        {
            public Transform root;
            public UnityEngine.SceneManagement.Scene scene;
            public ulong rootId;
            public Vector3 position;
            public readonly List<Renderer> renderers = new List<Renderer>();
            public readonly List<ShadowCastingMode> baseModes = new List<ShadowCastingMode>();
            public bool shadowsOn = true;
            // T-PERF47: коллайдеры слоя дверей под этим корнем (кэш с Build). null/пусто — нечего гасить.
            public Collider[] colliders;
            public bool collidersOn = true;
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
        // T-PERF64: инкрементальная регистрация по сценам (замена сигнатуры T-PERF59).
        private readonly HashSet<ulong> _registeredRootIds = new HashSet<ulong>();
        private readonly Dictionary<ulong, DoorGroup> _groupByRootId = new Dictionary<ulong, DoorGroup>();
        private bool _forceFullRebuild;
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
            SceneManager.sceneUnloaded += OnSceneUnloaded;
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
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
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
                RestoreGroup(_groups[g]);
        }

        // T-PERF64: восстановление одной группы (RestoreShadows + пурж при выгрузке сцены).
        private static void RestoreGroup(DoorGroup group)
        {
            if (group.root == null) return;
            for (int r = 0; r < group.renderers.Count; r++)
            {
                var renderer = group.renderers[r];
                if (renderer == null) continue;
                renderer.shadowCastingMode = group.baseModes[r];
            }
            group.shadowsOn = true;

            // T-PERF47: коллайдеры обратно во включённое состояние (Collider.enabled —
            // сериализованное поле, как shadowCastingMode: без восстановления утечёт в сейв).
            if (group.colliders != null)
            {
                for (int i = 0; i < group.colliders.Length; i++)
                {
                    var col = group.colliders[i];
                    if (col != null) col.enabled = true;
                }
                group.collidersOn = true;
            }
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode)
        {
            // T-PERF64: регистрируем только новую сцену сразу, без полного перескана всех сцен.
            if (Application.isPlaying) BuildScene(scene);
            _cameraTimer = cameraRescanInterval;
            GameplayCameraProvider.Invalidate();
        }

        private void OnSceneUnloaded(UnityEngine.SceneManagement.Scene scene)
        {
            PurgeScene(scene);
        }

        // T-PERF64: группы выгруженной сцены восстанавливаем и выкидываем; потеря якоря — полный перестрой.
        private void PurgeScene(UnityEngine.SceneManagement.Scene scene)
        {
            for (int g = _groups.Count - 1; g >= 0; g--)
            {
                if (_groups[g].scene != scene) continue;
                RestoreGroup(_groups[g]);
                _registeredRootIds.Remove(_groups[g].rootId);
                _groupByRootId.Remove(_groups[g].rootId);
                _groups.RemoveAt(g);
            }
            if (_worldAnchorValid && _worldAnchor != null && _worldAnchor.gameObject.scene == scene)
            {
                _worldAnchorValid = false;
                _cameraSnapshotValid = false;
                _forceFullRebuild = true; // кэш позиций групп привязан к якорю — пересобираем всё чисто
            }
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
            if ((_forceFullRebuild || _groups.Count == 0) && _rebuildTimer >= rebuildInterval)
            {
                _rebuildTimer = 0f;
                if (_forceFullRebuild)
                {
                    _forceFullRebuild = false;
                    RestoreShadows(); // T-PERF65: сначала вернуть режимы/коллайдеры, потом чистить списки
                    _groups.Clear();
                    _registeredRootIds.Clear();
                    _groupByRootId.Clear();
                    _worldAnchorValid = false;
                }
                Build(); // T-PERF64: догрузка идёт через OnSceneLoaded; здесь — только старт/фолбэк
            }

            // T-PERF47: тик нужен, если работает хотя бы один бюджет (теней или коллайдеров).
            if ((!shadowBudgetEnabled && !colliderBudgetEnabled) || _groups.Count == 0 || _cameras.Count == 0) return;

            _shadowTimer += Time.unscaledDeltaTime;
            if (_shadowTimer < shadowUpdateInterval) return;
            _shadowTimer = 0f;
            UpdateShadows();
        }

        // ---------------------------------------------------------------- группы

        private void Build()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.IsValid() && scene.isLoaded) BuildScene(scene);
            }

            // T-CONSOLE01: в BootstrapScene мир ещё не загружен — дверей там нет
            // физически, варнинг был ложной тревогой на каждый старт. Предупреждаем
            // только когда загружена хотя бы одна WorldScene_*.
            if (_groups.Count == 0 && !_warnedMissingLayer && IsAnyWorldSceneLoaded())
            {
                _warnedMissingLayer = true;
                Debug.LogWarning("[DoorBudget] На слое " + DoorLayer + " (" + DoorLayerName + ") нет ни одного рендерера " +
                                 "двери: дистанция прорисовки и бюджет теней не работают. " +
                                 "Назначьте слой дверным префабам (Project C → Culling → Door Layer).");
            }
        }

        // T-PERF64: группы только из указанной сцены (инкрементально по sceneLoaded).
        private void BuildScene(UnityEngine.SceneManagement.Scene scene)
        {
            int before = _groups.Count;
            var map = new Dictionary<Transform, DoorGroup>();
            var roots = scene.GetRootGameObjects();
            for (int ri = 0; ri < roots.Length; ri++)
            {
                var renderers = roots[ri].GetComponentsInChildren<Renderer>(false);
                for (int i = 0; i < renderers.Length; i++)
                {
                    var r = renderers[i];
                    if (r == null || r.gameObject.layer != DoorLayer) continue;

                    Transform root = ResolveDoorRoot(r.transform);
                    if (root == null) continue;

                    DoorGroup group;
                    if (!map.TryGetValue(root, out group))
                    {
                        ulong rootId = EntityId.ToULong(root.GetEntityId());
                        if (_groupByRootId.TryGetValue(rootId, out group))
                        {
                            map[root] = group; // уже зарегистрирован (повторный Build) — добираем рендереры ниже
                        }
                        else
                        {
                            Vector3 pos = root.position;
                            if (!_worldAnchorValid)
                            {
                                _worldAnchor = root;
                                _worldAnchorPos = pos;
                                _worldAnchorValid = true;
                            }
                            group = new DoorGroup { root = root, scene = scene, rootId = rootId, position = pos, shadowsOn = true };
                            group.colliders = CollectDoorColliders(root);
                            map[root] = group;
                            _groups.Add(group);
                            _groupByRootId.Add(rootId, group);
                            _registeredRootIds.Add(rootId);
                        }
                    }

                    group.renderers.Add(r);
                    group.baseModes.Add(r.shadowCastingMode);
                }
            }

            if (_groups.Count > before)
            {
                _warnedMissingLayer = false;
                Debug.Log("[DoorBudget] Групп дверей: " + _groups.Count + ", рендереров: " + CountRenderers() +
                          ", коллайдеров: " + CountColliders() +
                          ", дистанция: " + doorCullDistance.ToString("F0") + " м, тени off дальше " +
                          shadowOffDistance.ToString("F0") + " м.");
            }

            // T-PERF50: начальное состояние коллайдеров сразу при сборке — ДО первого
            // Physics.SyncTransforms после активации мира (в захвате 16:58 WriteColliderPoses
            // стоил 2,4 с на два кадра; выключенным дальним дверям позы писать не нужно).
            // Камер может ещё не быть (меню) — тогда всё остаётся включённым, как раньше.
            // T-PERF64: применяем только к новым группам этой сцены.
            if (colliderBudgetEnabled && _groups.Count > before)
            {
                if (_cameras.Count == 0) RefreshCameras(false);
                if (_cameras.Count > 0) ApplyInitialDoorColliders(before);
            }
        }

        private static bool IsAnyWorldSceneLoaded()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.IsValid() && scene.isLoaded && scene.name.StartsWith("WorldScene_")) return true;
            }
            return false;
        }

        private int CountRenderers()
        {
            int n = 0;
            for (int i = 0; i < _groups.Count; i++) n += _groups[i].renderers.Count;
            return n;
        }

        private int CountColliders()
        {
            int n = 0;
            for (int i = 0; i < _groups.Count; i++)
                if (_groups[i].colliders != null) n += _groups[i].colliders.Length;
            return n;
        }

        /// <summary>T-PERF47: коллайдеры слоя дверей под корнем двери. Чужие слои не трогаем.</summary>
        private static Collider[] CollectDoorColliders(Transform root)
        {
            var all = root.GetComponentsInChildren<Collider>(true);
            int count = 0;
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].gameObject.layer == DoorLayer) count++;
            if (count == 0) return System.Array.Empty<Collider>();
            var result = new Collider[count];
            int at = 0;
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].gameObject.layer == DoorLayer) result[at++] = all[i];
            return result;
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
            // T-PERF64: единый провайдер камер вместо собственного FindObjectsByType<Camera>.
            var all = GameplayCameraProvider.GameCameras;
            for (int i = 0; i < all.Count; i++)
            {
                var cam = all[i];
                if (cam == null) continue;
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
            // T-PERF47: бюджет теней выключен — цикл пропускаем, тик всё равно нужен коллайдерам ниже.
            for (int g = _groups.Count - 1; shadowBudgetEnabled && g >= 0; g--)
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
                    _registeredRootIds.Remove(group.rootId);
                    _groupByRootId.Remove(group.rootId);
                    _groups.RemoveAt(g); // T-PERF64: корень умер — группу выкидываем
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

            // T-PERF47: коллайдеры — в том же тике, позиции дверей уже сдвинуты якорём выше.
            if (colliderBudgetEnabled) UpdateDoorColliders();
        }

        /// <summary>
        /// T-PERF50: начальное гашение дальних дверей при сборке — до первого синка физики.
        /// Стартуем из включённого состояния (как прежний default): выключаем только то,
        /// что точно дальше off-дистанции от живых камер на момент сборки.
        /// </summary>
        private void ApplyInitialDoorColliders(int fromIndex = 0)
        {
            float offSqr = colliderOffDistance * colliderOffDistance;
            for (int g = fromIndex; g < _groups.Count; g++)
            {
                DoorGroup group = _groups[g];
                if (group.colliders == null || group.colliders.Length == 0) continue;

                float nearestSqr = float.MaxValue;
                Vector3 doorPos = group.position;
                for (int c = 0; c < _cameras.Count; c++)
                {
                    var cam = _cameras[c];
                    if (cam == null) continue;
                    float d = (doorPos - cam.transform.position).sqrMagnitude;
                    if (d < nearestSqr) nearestSqr = d;
                }
                if (nearestSqr == float.MaxValue) continue;

                bool want = nearestSqr <= offSqr;
                group.collidersOn = want;
                if (want) continue;
                Collider[] colliders = group.colliders;
                for (int i = 0; i < colliders.Length; i++)
                {
                    var col = colliders[i];
                    if (col != null) col.enabled = false;
                }
            }
        }

        /// <summary>
        /// T-PERF47: Collider.enabled дверей только рядом с потребителем. T-PERF51: фокус —
        /// локальный игрок (взаимодействие в ~2 м; корабли дверей не касаются, NPC сквозь них
        /// не ходят), камера — только фолбэк, пока игрока нет. Полный перемер каждый тик:
        /// ~2,6 тыс. групп на 3 Гц — дешевле особой Δ-логики, а FO-позиции уже сдвинуты выше
        /// в этом же тике. Выключенный коллайдер broadphase пропускает полностью.
        /// </summary>
        private void UpdateDoorColliders()
        {
            Vector3 playerPos = Vector3.zero;
            bool hasPlayer = ResolveLocalPlayerPosition(ref playerPos);

            float onSqr = colliderOnDistance * colliderOnDistance;
            float offSqr = colliderOffDistance * colliderOffDistance;
            for (int g = 0; g < _groups.Count; g++)
            {
                DoorGroup group = _groups[g];
                if (group.colliders == null || group.colliders.Length == 0) continue;

                Vector3 doorPos = group.position;
                float nearestSqr;
                if (hasPlayer)
                {
                    nearestSqr = (doorPos - playerPos).sqrMagnitude;
                }
                else
                {
                    nearestSqr = float.MaxValue;
                    for (int c = 0; c < _cameraPositions.Count; c++)
                    {
                        float d = (doorPos - _cameraPositions[c]).sqrMagnitude;
                        if (d < nearestSqr) nearestSqr = d;
                    }
                    if (nearestSqr == float.MaxValue) continue;
                }

                bool want = group.collidersOn
                    ? nearestSqr <= offSqr
                    : nearestSqr < onSqr;
                if (want == group.collidersOn) continue;

                group.collidersOn = want;
                Collider[] colliders = group.colliders;
                for (int i = 0; i < colliders.Length; i++)
                {
                    var col = colliders[i];
                    if (col != null) col.enabled = want;
                }
            }
        }

        // T-PERF51: локальный игрок O(1) через NetworkManager (паттерн T-PERF42);
        // игрок в корабле — его трансформ и есть позиция корабля.
        private static bool ResolveLocalPlayerPosition(ref Vector3 pos)
        {
            var manager = Unity.Netcode.NetworkManager.Singleton;
            var player = manager != null && manager.LocalClient != null ? manager.LocalClient.PlayerObject : null;
            if (player == null) return false;
            pos = player.transform.position;
            return true;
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
            if (colliderOffDistance < colliderOnDistance) colliderOffDistance = colliderOnDistance;
            if (shadowUpdateInterval < 0.1f) shadowUpdateInterval = 0.1f;
            if (cameraRescanInterval < 0.1f) cameraRescanInterval = 0.1f;
            if (rebuildInterval < 0.1f) rebuildInterval = 0.1f;
        }
    }
}
