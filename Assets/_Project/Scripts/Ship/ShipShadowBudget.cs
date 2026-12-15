// Project C: бюджет теней корабля (T-CULL01 / Stage 3c — закрытие P2 для Ship_havyII_base)
//
// Зачем: на 200 м корабль целиком в кадре рисуется LOD0 (порог LOD0 у этого LODGroup не может
// быть меньше ~281.6 м: screenRelativeTransitionHeight ограничен 1.0 при worldSize 324.85 м),
// поэтому 557 статических рендереров LOD0 дают 1 538 DC. Слой дистанции тени не режет —
// значит дешевле всего убрать ТОЛЬКО теневой проход мелкой статики.
//
// Что делает: для каждого рендерера LODGroup корабля гасит Renderer.shadowCastingMode, когда
// его габаритный центр дальше shadowOffDistance от ближайшей геймплейной камеры, и возвращает
// авторский режим, когда ближе shadowOnDistance (гистерезис 10 м, тик 3 Гц).
// Правило поштучное (по дистанции каждой части) и по умолчанию покрывает ВЕСЬ LODGroup, а не только
// мелочь: замер Stage 3c от 2026-10-31 21:40 показал, что мелкие части (≤8 м) стоят всего
// ~1 draw на кастер и дают ~314 draw, а основной теневой проход — из крупных слитых батчей
// (корпус, палубы, башни: ~500–700 draw). Поэтому гейт P2 закрывается только при полном покрытии.
// Двери/створки, ModuleSlot, PilotSeat, CargoVisual, двигатели и VFX вынесены мержем (H2) ЗА пределы
// LODGroup — бюджет до них не достаёт by design.
//
// Что НЕ делает: не меняет SetActive, Renderer.enabled, коллайдеры, DoorController, материалы,
// LOD-пороги и сцену; не создаёт объектов; не кэширует мировые позиции (Floating Origin):
// дистанции считаются от текущих позиций каждый тик.
//
// Область действия — ровно этот корабль: компонент живёт на корне префаба и работает только
// с рендерерами своего LODGroup. Двери/створки, ModuleSlot, PilotSeat, CargoVisual, двигатели
// и VFX вынесены мержем (H2) ЗА пределы LODGroup, поэтому в выборку не попадают by design.
//
// Только Play Mode: OnEnable не строит список вне Application.isPlaying, иначе
// shadowCastingMode переписался бы в сериализуемый префаб/сцену (так в Stage 2 появились
// 5 346 override'ов m_CastShadows: 0). OnDisable возвращает исходные режимы.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectC.Ship
{
    [DisallowMultipleComponent]
    public class ShipShadowBudget : MonoBehaviour
    {
        [Header("Бюджет теней мелкой статики (Stage 3c / P2)")]
        [Tooltip("Выключить, чтобы вернуть авторские тени без снятия компонента.")]
        [SerializeField] private bool budgetEnabled = true;

        [Tooltip("Ближе этого расстояния (м) тень части включается обратно — гистерезис.")]
        [SerializeField] private float shadowOnDistance = 140f;

        [Tooltip("Дальше этого расстояния (м) тень части выключается.")]
        [SerializeField] private float shadowOffDistance = 150f;

        [Tooltip("Бюджет покрывает ВСЕ рендереры LODGroup корабля. Выключить — только мелкая статика ≤ smallPartMaxAxis (не закрывает гейт P2).")]
        [SerializeField] private bool coverWholeLodGroup = true;

        [Tooltip("Мелкая статика: максимальная ось мирового габарита, м. Корпус и палубы крупнее — не трогаются.")]
        [SerializeField] private float smallPartMaxAxis = 8f;

        [Tooltip("Частота обновления бюджета, с. 3 Гц достаточно: дистанции меняются плавно.")]
        [SerializeField] private float updateInterval = 0.33f;

        [Tooltip("Как часто пере-проверять набор геймплейных камер, с.")]
        [SerializeField] private float cameraRescanInterval = 1f;

        [SerializeField] private bool logOnBuild = true;

        /// <summary>Одна отслеживаемая часть: её авторский режим теней и текущее состояние.</summary>
        private sealed class Entry
        {
            public Renderer renderer;
            public ShadowCastingMode baseMode;
            public bool shadowsOn = true;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Camera> _cameras = new List<Camera>();
        private readonly List<Vector3> _cameraPositions = new List<Vector3>();
        // T-PERF12: все корабли используют один снапшот камер вместо поиска по сцене на каждый корабль.
        private static readonly List<Camera> SharedCameras = new List<Camera>();
        private static float _sharedCameraRefreshAt = float.NegativeInfinity;

        private LODGroup _lodGroup;
        private int _rendererLayerMask;
        private float _updateTimer;
        private float _cameraTimer;
        private bool _warnedNoLod;
        // T-PERF23: консервативная сфера всего LODGroup для fast-path дальних кораблей.
        private Bounds _localBounds;
        private float _localBoundsRadius;
        private bool _allShadowsOff;

        /// <summary>Сколько частей реально участвует в бюджете (диагностика/тул).</summary>
        public int TrackedRendererCount { get { return _entries.Count; } }

        public bool BudgetEnabled { get { return budgetEnabled; } }
        public bool CoverWholeLodGroup { get { return coverWholeLodGroup; } }
        public float ShadowOnDistance { get { return shadowOnDistance; } }
        public float ShadowOffDistance { get { return shadowOffDistance; } }
        public float SmallPartMaxAxis { get { return smallPartMaxAxis; } }

        private void OnEnable()
        {
            // Только Play Mode — см. шапку: в edit mode переписывание shadowCastingMode
            // попадает в сериализуемый префаб/сцену.
            if (!Application.isPlaying) return;
            // T-PERF64: фазовый сдвиг тиков по инстансу — корабли не тикают толпой в один кадр.
            _updateTimer = updateInterval * ((int)(EntityId.ToULong(GetEntityId()) & 3) * 0.25f);
            _cameraTimer = (EntityId.ToULong(GetEntityId()) & 7) * 0.125f;
            Build();
        }

        private void OnDisable()
        {
            RestoreShadows();
        }

        private void OnDestroy()
        {
            RestoreShadows();
        }

        private void Update()
        {
            if (!Application.isPlaying || !budgetEnabled) return;

            if (!_built())
            {
                _updateTimer += Time.unscaledDeltaTime;
                if (_updateTimer < 2f) return;
                _updateTimer = 0f;
                Build();
                return;
            }

            _cameraTimer += Time.unscaledDeltaTime;
            if (_cameraTimer >= cameraRescanInterval)
            {
                _cameraTimer = 0f;
                RefreshCameras();
            }

            if (_cameras.Count == 0) return;

            _updateTimer += Time.unscaledDeltaTime;
            if (_updateTimer < updateInterval) return;
            _updateTimer = 0f;
            UpdateShadows();
        }

        private bool _built()
        {
            return _entries.Count > 0 && _lodGroup != null;
        }

        // ------------------------------------------------------------------ сборка

        private void Build()
        {
            _entries.Clear();
            _lodGroup = GetComponentInChildren<LODGroup>(true);

            if (_lodGroup == null)
            {
                if (!_warnedNoLod && logOnBuild)
                {
                    _warnedNoLod = true;
                    Debug.LogWarning("[ShipShadowBudget] На " + name + " нет LODGroup — бюджет теней не работает.");
                }
                return;
            }

            var candidates = new List<MeshRenderer>(512);
            if (coverWholeLodGroup) CollectLodGroupRenderers(_lodGroup, candidates);
            else CollectCandidates(gameObject, _lodGroup, smallPartMaxAxis, candidates);

            int slots = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                var r = candidates[i];
                if (r == null) continue;
                if (r.shadowCastingMode == ShadowCastingMode.Off) continue; // уже не кастер
                _entries.Add(new Entry { renderer = r, baseMode = r.shadowCastingMode, shadowsOn = true });
                slots += r.sharedMaterials.Length;
            }

            _rendererLayerMask = 0;
            Transform boundsRoot = _lodGroup.transform;
            bool hasBounds = false;
            for (int i = 0; i < _entries.Count; i++)
            {
                var r = _entries[i].renderer;
                if (r == null) continue;
                _rendererLayerMask |= 1 << r.gameObject.layer;

                // Все углы мирового AABB переводятся в локальный базис корня. Сфера
                // консервативна и при повороте/масштабе, поэтому fast-path не меняет решения.
                Bounds b = r.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 worldCorner = b.center + Vector3.Scale(b.extents, new Vector3(
                        (corner & 1) == 0 ? -1f : 1f,
                        (corner & 2) == 0 ? -1f : 1f,
                        (corner & 4) == 0 ? -1f : 1f));
                    Vector3 localCorner = boundsRoot.InverseTransformPoint(worldCorner);
                    if (!hasBounds)
                    {
                        _localBounds = new Bounds(localCorner, Vector3.zero);
                        hasBounds = true;
                    }
                    else _localBounds.Encapsulate(localCorner);
                }
            }
            _localBoundsRadius = _localBounds.extents.magnitude;
            _allShadowsOff = false;

            RefreshCameras();

            if (logOnBuild)
                Debug.Log("[ShipShadowBudget] " + name + ": частей в бюджете " + _entries.Count + " (слотов " + slots +
                          "), покрытие=" + (coverWholeLodGroup ? "весь LODGroup" : "мелкая статика <= " + smallPartMaxAxis.ToString("F0") + " м") +
                          ", тени off дальше " + shadowOffDistance.ToString("F0") + " м, обратно ближе " +
                          shadowOnDistance.ToString("F0") + " м, камер " + _cameras.Count + ".");
        }

        /// <summary>
        /// Все рендереры LODGroup корабля (все уровни). Фильтр `mr.enabled` здесь СОЗНАТЕЛЬНО не применяется:
        /// в рантайме LODGroup гасит рендереры неактивных уровней, а список бюджета строится один раз
        /// в OnEnable — при фильтре по `enabled` в бюджет попал бы только тот уровень, который был активен
        /// в этот момент. Режим теней живёт на рендерере, поэтому он корректно сработает, когда уровень
        /// станет активным. Принадлежность к LODGroup — это и фильтр интерактива: мерж H2 оставил вне
        /// LODGroup двери/створки, ModuleSlot, PilotSeat, CargoVisual, двигатели и VFX.
        /// </summary>
        public static void CollectLodGroupRenderers(LODGroup lodGroup, List<MeshRenderer> result)
        {
            result.Clear();
            if (lodGroup == null) return;

            var levels = lodGroup.GetLODs();
            var seen = new HashSet<MeshRenderer>();
            for (int level = 0; level < levels.Length; level++)
            {
                var renderers = levels[level].renderers;
                for (int i = 0; i < renderers.Length; i++)
                {
                    var mr = renderers[i] as MeshRenderer;
                    if (mr == null || !mr.gameObject.activeInHierarchy) continue;
                    if (!seen.Add(mr)) continue;
                    result.Add(mr);
                }
            }
        }

        /// <summary>
        /// Мелкая статика корабля: рендерер входит в LODGroup корабля и его мировой габарит
        /// не больше <paramref name="maxAxis"/>. Принадлежность к LODGroup — это и есть
        /// фильтр интерактива: мерж H2 оставил вне LODGroup все двери/створки, ModuleSlot,
        /// PilotSeat, CargoVisual, двигатели и VFX.
        /// Используется и рантаймом, и editor-тулом (одинаковая классификация в отчёте).
        /// </summary>
        public static void CollectCandidates(GameObject shipRoot, LODGroup lodGroup, float maxAxis, List<MeshRenderer> result)
        {
            result.Clear();
            if (shipRoot == null || lodGroup == null) return;

            var levels = lodGroup.GetLODs();
            for (int level = 0; level < levels.Length; level++)
            {
                var renderers = levels[level].renderers;
                for (int i = 0; i < renderers.Length; i++)
                {
                    var mr = renderers[i] as MeshRenderer;
                    if (mr == null || !mr.enabled) continue;
                    if (!mr.gameObject.activeInHierarchy) continue;
                    var b = mr.bounds;
                    float axis = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                    if (axis > maxAxis) continue;
                    result.Add(mr);
                }
            }
        }

        // ------------------------------------------------------------------ камеры

        /// <summary>
        /// Геймплейные камеры: тип Game, включена, без RenderTexture, рабочий far и в маске
        /// есть слой хотя бы одной отслеживаемой части. Camera.main не используется;
        /// AtmosphereCamera (far 10) отсекается по far.
        /// </summary>
        private void RefreshCameras()
        {
            _cameras.Clear();
            if (Time.unscaledTime >= _sharedCameraRefreshAt)
            {
                SharedCameras.Clear();
                // T-PERF64: единый провайдер камер вместо собственного скана сцены.
                var all = ProjectC.World.GameplayCameraProvider.GameCameras;
                for (int i = 0; i < all.Count; i++)
                    if (all[i] != null) SharedCameras.Add(all[i]);
                _sharedCameraRefreshAt = Time.unscaledTime + cameraRescanInterval;
            }
            for (int i = 0; i < SharedCameras.Count; i++)
            {
                var cam = SharedCameras[i];
                if (cam != null && (cam.cullingMask & _rendererLayerMask) != 0) _cameras.Add(cam);
            }
        }

        // -------------------------------------------------------------------- тени

        /// <summary>
        /// Поштучное правило: у каждой части своя дистанция до камеры. Слияние H2 сделало корпус
        /// одним рендерером, поэтому крупные батчи переключаются целиком в момент пересечения порога,
        /// а мелочь — каждая сама; у камеры, снятой с 80–120 м, дальняя половина корпуса тени теряет,
        /// а ближняя сохраняет.
        /// </summary>
        private void UpdateShadows()
        {
            // T-PERF15: позиции камер читаются один раз за тик корабля, а не для каждого рендерера.
            // Кэш живёт только внутри тика, поэтому Floating Origin и движение камер учитываются.
            _cameraPositions.Clear();
            for (int c = 0; c < _cameras.Count; c++)
            {
                var cam = _cameras[c];
                if (cam != null) _cameraPositions.Add(cam.transform.position);
            }

            float shadowOnSqr = shadowOnDistance * shadowOnDistance;
            float shadowOffSqr = shadowOffDistance * shadowOffDistance;

            // T-PERF23: если вся консервативная сфера дальше off-порога, каждая часть
            // гарантированно дальше него. Дальним кораблям не нужны сотни bounds/distance.
            Vector3 lossyScale = _lodGroup.transform.lossyScale;
            float maxScale = Mathf.Max(Mathf.Abs(lossyScale.x),
                Mathf.Max(Mathf.Abs(lossyScale.y), Mathf.Abs(lossyScale.z)));
            float outsideDistance = shadowOffDistance + _localBoundsRadius * maxScale;
            Vector3 boundsCenter = _lodGroup.transform.TransformPoint(_localBounds.center);
            float shipNearestSqr = NearestCameraDistanceSqr(boundsCenter);
            if (shipNearestSqr >= 0f && shipNearestSqr > outsideDistance * outsideDistance)
            {
                if (_allShadowsOff) return;
                for (int i = 0; i < _entries.Count; i++)
                {
                    var entry = _entries[i];
                    if (entry.renderer == null || !entry.shadowsOn) continue;
                    entry.shadowsOn = false;
                    entry.renderer.shadowCastingMode = ShadowCastingMode.Off;
                }
                _allShadowsOff = true;
                return;
            }
            _allShadowsOff = false;

            for (int i = 0; i < _entries.Count; i++)
            {
                var entry = _entries[i];
                var renderer = entry.renderer;
                if (renderer == null) continue;

                float nearestSqr = NearestCameraDistanceSqr(renderer.bounds.center);
                if (nearestSqr < 0f) continue;

                bool want = entry.shadowsOn
                    ? nearestSqr <= shadowOffSqr
                    : nearestSqr < shadowOnSqr;
                if (want == entry.shadowsOn) continue;

                entry.shadowsOn = want;
                renderer.shadowCastingMode = want ? entry.baseMode : ShadowCastingMode.Off;
            }
        }

        /// <summary>Квадрат дистанции до ближайшей геймплейной камеры; -1, если камер нет.</summary>
        private float NearestCameraDistanceSqr(Vector3 point)
        {
            float best = float.MaxValue;
            for (int c = 0; c < _cameraPositions.Count; c++)
            {
                float d = (point - _cameraPositions[c]).sqrMagnitude;
                if (d < best) best = d;
            }
            return best == float.MaxValue ? -1f : best;
        }

        /// <summary>
        /// Возврат авторских режимов теней. Нужен потому, что сцена не перезагружается на выходе
        /// из Play Mode (EnterPlayModeOptions): runtime-значения shadowCastingMode остались бы
        /// в объектах и могли попасть в сейв.
        /// </summary>
        public void RestoreShadows()
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                var entry = _entries[i];
                if (entry.renderer == null) continue;
                entry.renderer.shadowCastingMode = entry.baseMode;
                entry.shadowsOn = true;
            }
            _allShadowsOff = false;
        }

        private void OnValidate()
        {
            if (shadowOffDistance < shadowOnDistance) shadowOffDistance = shadowOnDistance;
            if (smallPartMaxAxis < 0.1f) smallPartMaxAxis = 0.1f;
            if (updateInterval < 0.1f) updateInterval = 0.1f;
            if (cameraRescanInterval < 0.1f) cameraRescanInterval = 0.1f;
        }
    }
}
