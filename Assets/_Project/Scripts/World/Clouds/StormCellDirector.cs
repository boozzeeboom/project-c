// StormCellDirector.cs — T-CLOUD60 storm refactor
// Autonomous storm cells: spawn/lifetime/drift, settlement keep-out, lightning
// strikes, shader push and turbulence sampling for player ships.
// Cells live in current runtime world space; Y authored values go through WorldAltitude.

using System.Collections.Generic;
using UnityEngine;
using ProjectC.Core;
using ProjectC.Trade.Network;
using ProjectC.World.FloatingOrigin;
using Unity.Netcode;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace ProjectC.World.Clouds
{
    /// <summary>
    /// Один удар молнии. Позиции — уже в текущем runtime-пространстве (после FO rebase).
    /// </summary>
    public struct StormStrike
    {
        public Vector3 CellCenter;
        public Vector3 StrikeOrigin;
        public Vector3 StrikeEnd;
        public float Radius;
        public float BottomY;
        public float TopY;
        public float Intensity;
        public int CellIndex;
    }

    public class StormCellDirector : MonoBehaviour
    {
        public static StormCellDirector Instance { get; private set; }

        [Header("Cells")]
        [Range(1, 8)] public int MaxCells = 4;
        [Tooltip("Базовый радиус ячейки (м). Визуальный объём тянется до ~1.6 радиуса.")]
        [Range(500f, 50000f)] public float CellRadius = 1200f;
        [Tooltip("Разброс радиуса между ячейками (м).")]
        [Range(0f, 2000f)] public float CellRadiusJitter = 250f;
        [Tooltip("Нижняя граница столба в метрах от нуля исходной сцены.")]
        [Range(100f, 2000f)] public float CellBottomY = 800f;
        [Tooltip("Верхняя граница столба в метрах от нуля исходной сцены.")]
        [Range(2000f, 8000f)] public float CellTopY = 5000f;
        [Tooltip("Разброс высоты столба между ячейками (доля высоты). Делает шторма непохожими.")]
        [Range(0f, 0.6f)] public float CellHeightJitter = 0.25f;

        [Header("Spawning")]
        [Tooltip("Автономно создавать и поддерживать шторма вокруг игрока.")]
        public bool AutoSpawn = true;
        [Tooltip("Сколько ячеек создать при старте.")]
        [Range(0, 5)] public int InitialCells = 2;
        [Tooltip("Задержка перед первым штормом (сек).")]
        [Range(0f, 60f)] public float InitialSpawnDelay = 5f;
        [Tooltip("Разброс задержки между первыми штормами (сек), чтобы они не рождались одновременно.")]
        [Range(0f, 30f)] public float InitialSpawnStagger = 7f;
        [Tooltip("Доля размера ячейки в момент рождения (0.05 = маленький клуб, растёт до полного).")]
        [Range(0.01f, 0.5f)] public float SpawnStartScale = 0.07f;
        [Tooltip("Сколько секунд шторм растёт из клуба в полный размер.")]
        [Range(1f, 60f)] public float SpawnGrowTime = 16f;
        [Range(10f, 180f)] public float SpawnIntervalMin = 25f;
        [Range(10f, 180f)] public float SpawnIntervalMax = 45f;
        [Tooltip("Минимальная дистанция спавна от игрока (м).")]
        [Range(1000f, 30000f)] public float SpawnDistanceMin = 4000f;
        [Tooltip("Максимальная дистанция спавна от игрока (м).")]
        [Range(1000f, 30000f)] public float SpawnDistanceMax = 9000f;
        [Tooltip("Время жизни ячейки (сек).")]
        [Range(30f, 900f)] public float CellLifetimeMin = 120f;
        [Range(30f, 900f)] public float CellLifetimeMax = 220f;
        [Tooltip("Дальше этого расстояния от игрока ячейка удаляется (м).")]
        [Range(1000f, 60000f)] public float DespawnDistance = 20000f;
        [Tooltip("Резервный темп появления, если SpawnGrowTime = 0 (сек).")]
        [Range(0f, 60f)] public float FadeInTime = 8f;
        [Tooltip("Плавное растворение ячейки в конце жизни (сек).")]
        [Range(0f, 90f)] public float FadeOutTime = 14f;

        [Header("Settlements")]
        [Tooltip("Не спавнить шторма ближе этого радиуса к зоне рынка (ориентир поселения).")]
        [Range(0f, 10000f)] public float SettlementClearance = 2200f;
        [Tooltip("Мягко расталкивать дрейфующую ячейку от поселений.")]
        public bool AvoidSettlements = true;
        [Tooltip("Максимальная скорость расталкивания ячейки от поселения (м/с).")]
        [Range(0f, 30f)] public float SettlementAvoidanceSpeed = 8f;

        [Header("Lightning")]
        [Range(2f, 60f)] public float LightningIntervalMin = 8f;
        [Range(5f, 120f)] public float LightningIntervalMax = 22f;
        [Tooltip("Яркость вспышки внутри облака (множитель).")]
        [Range(0.1f, 3f)] public float FlashStrength = 1.15f;
        [Tooltip("Радиус подсветки облака вспышкой (м).")]
        [Range(200f, 6000f)] public float FlashRadius = 2200f;
        [Tooltip("Цвет вспышки внутри шторма.")]
        public Color FlashColor = new Color(0.62f, 0.72f, 1f, 1f);

        [Header("Turbulence")]
        [Tooltip("Тряска корабля игрока внутри шторма. NPC-корабли не затрагиваются.")]
        public bool AffectPlayerShips = true;
        [Tooltip("Максимальная сила тряски внутри ячейки (0..1).")]
        [Range(0f, 1f)] public float TurbulenceStrength = 0.7f;
        [Tooltip("Расширение зоны тряски относительно радиуса ячейки.")]
        [Range(0.5f, 2f)] public float TurbulenceRadiusScale = 1.05f;

        [Header("Wind")]
        [Tooltip("Множитель скорости ветра для дрейфа ячеек.")]
        [Range(0f, 5f)] public float WindSpeedMultiplier = 1f;
        [Tooltip("Минимальная скорость дрейфа, если ветер слабый (м/с).")]
        [Range(0f, 40f)] public float MinDriftSpeed = 4f;

        [Header("Debug Visuals")]
        public bool ShowDebugMarkers = false;
        public bool ShowDebugColumns = false;
        public bool ShowDebugGizmos = true;
        // T-PERF02: выключено по умолчанию (лог Shader push раз в секунду давал ~13 KB/вызов).
        [SerializeField] private bool _logDebug = false;

        [Header("Debug Markers")]
        [Range(50f, 5000f)] public float MarkerWidth = 500f;
        [Range(0f, 10000f)] public float MarkerHeight = 0f;
        [Range(0f, 0.5f)] public float MarkerSizeVariation = 0.1f;
        public Color MarkerColor = new Color(1f, 0f, 1f, 0.8f);

        [Header("Storm Cloud Shader")]
        [Tooltip("Множитель плотности штормовых облаков.")]
        [Range(0.1f, 10f)] public float StormDensityMultiplier = 2.0f;
        [Tooltip("Цвет ядра шторма (плотная область).")]
        public Color StormColorDark = new Color(0.035f, 0.03f, 0.055f, 1f);
        [Tooltip("Цвет края/верха шторма (разреженная область).")]
        public Color StormColorLight = new Color(0.32f, 0.31f, 0.44f, 1f);
        [Tooltip("Вертикальный fade (0.01=резкие границы, 0.5=размытые).")]
        [Range(0.01f, 0.5f)] public float StormEdgeSoftness = 0.12f;
        [Tooltip("Пик плотности по вертикали (0=дно, 0.5=центр, 1=верх).")]
        [Range(0.1f, 0.9f)] public float StormVerticalPeak = 0.5f;
        [Tooltip("Максимум ячеек передаваемых в шейдер.")]
        [Range(1, 8)] public int MaxStormCellsInShader = 4;
        [Tooltip("0=цилиндр, 1=широкая наковальня у вершины.")]
        [Range(0f, 1f)] public float StormAnvil = 0.45f;
        [Tooltip("Заворот кластеров по высоте (рад). Даёт вращение массы шторма.")]
        [Range(0f, 2.5f)] public float StormTwist = 0.8f;
        [Tooltip("Насколько тёмный низ ячейки (1=не темнить).")]
        [Range(0.2f, 1f)] public float StormBaseDarkness = 0.55f;

        [Header("Storm Noise (Organic Shape)")]
        [Tooltip("Масштаб кластеров (м). 200-800м хорошо для органики.")]
        [Range(50f, 5000f)] public float StormNoiseScale = 800f;
        [Tooltip("Сила warp-деформации (0=ровный круг, 1=рваные края).")]
        [Range(0f, 1f)] public float StormNoiseStrength = 0.6f;
        [Tooltip("Октавы шума формы. 1 = крупные доли, 2-3 = детальнее.")]
        [Range(1, 3)] public int StormNoiseOctaves = 2;
        [Tooltip("Скорость эволюции шума от ветра.")]
        [Range(0f, 0.5f)] public float StormNoiseSpeed = 0.05f;
        [Tooltip("Контраст кластеров (0.1=мыльно, 0.5=резкие дольки).")]
        [Range(0.1f, 0.5f)] public float StormClusterContrast = 0.25f;

        [Header("Storm Anti-Banding")]
        [Tooltip("Вертикальный шум против слоистости (0=плоский профиль, 1=макс).")]
        [Range(0f, 1f)] public float StormVerticalNoiseStr = 0.5f;
        [Tooltip("Добавка вертикального warp поверх изотропного (0=изотропно, 3=сильнее по Y).")]
        [Range(0f, 3f)] public float StormVerticalWarp = 1.5f;

        // Shader property IDs
        private static readonly int StormCellPosId      = Shader.PropertyToID("_StormCellPos");
        private static readonly int StormCellParamsId   = Shader.PropertyToID("_StormCellParams");
        private static readonly int StormCellCountId    = Shader.PropertyToID("_StormCellCount");
        private static readonly int StormDensityMultId  = Shader.PropertyToID("_StormDensityMult");
        private static readonly int StormColorDarkId    = Shader.PropertyToID("_StormColorDark");
        private static readonly int StormColorLightId   = Shader.PropertyToID("_StormColorLight");
        private static readonly int StormEdgeSoftnessId = Shader.PropertyToID("_StormEdgeSoftness");
        private static readonly int StormVerticalPeakId = Shader.PropertyToID("_StormVerticalPeak");
        private static readonly int StormNoiseScaleId    = Shader.PropertyToID("_StormNoiseScale");
        private static readonly int StormNoiseStrengthId = Shader.PropertyToID("_StormNoiseStrength");
        private static readonly int StormNoiseOctavesId  = Shader.PropertyToID("_StormNoiseOctaves");
        private static readonly int StormNoiseSpeedId    = Shader.PropertyToID("_StormNoiseSpeed");
        private static readonly int StormClusterContrastId = Shader.PropertyToID("_StormClusterContrast");
        private static readonly int StormVerticalNoiseStrId = Shader.PropertyToID("_StormVerticalNoiseStr");
        private static readonly int StormVerticalWarpId     = Shader.PropertyToID("_StormVerticalWarp");
        private static readonly int StormAnvilId            = Shader.PropertyToID("_StormAnvil");
        private static readonly int StormTwistId            = Shader.PropertyToID("_StormTwist");
        private static readonly int StormBaseDarknessId     = Shader.PropertyToID("_StormBaseDarkness");
        private static readonly int StormFlashPosId         = Shader.PropertyToID("_StormFlashPos");
        private static readonly int StormFlashRadiusId      = Shader.PropertyToID("_StormFlashRadius");
        private static readonly int StormFlashColorId       = Shader.PropertyToID("_StormFlashColor");

        private static readonly Vector4[] _stormPosCache    = new Vector4[8];
        private static readonly Vector4[] _stormParamsCache = new Vector4[8];

        private readonly List<GameObject> _debugMarkers = new();

        public event System.Action<StormStrike> OnLightningStruck;

        private readonly List<StormCell> _cells = new();
        private float _nextSpawnTime;
        private float _flashStrength;
        private bool _flashWasActive;
        private Vector3 _flashPosition;
        private float _flashRadius;
        private float _nextPushLogTime;
        private Transform _focusTransform;
        private float _focusRefreshAt;
        // T-PERF70: arrays/static globals и Broadcast шлём 10 Гц вместо каждого кадра;
        // статические настройки шейдера — один раз в Awake/при изменении инспектора.
        private const float VisualPushInterval = 0.1f;
        private float _nextVisualPushAt;
        private bool _staticGlobalsDirty = true;
        private float _nextIntensityBroadcastAt;
        private float _lastBroadcastIntensity = -1f;

        // T-FO09T: CellBottomY/CellTopY остаются authored-настройками. Все
        // runtime-потребители используют границы в текущем rebased world space.
        private float RuntimeCellBottomY => WorldAltitude.ToRuntimeY(CellBottomY);
        private float RuntimeCellTopY => WorldAltitude.ToRuntimeY(CellTopY);

        // ═══════════════════════════════════════════
        // Unity Lifecycle
        // ═══════════════════════════════════════════

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            // Шейдер получает не больше MaxStormCellsInShader ячеек; логическое
            // число ячеек не должно превышать этот лимит, иначе часть штормов
            // будет влиять на тряску, но не рисоваться.
            MaxCells = Mathf.Clamp(MaxCells, 1, Mathf.Clamp(MaxStormCellsInShader, 1, 8));

#if UNITY_EDITOR
            LoadFromEditorPrefs();
#endif
            PushStormCellsToShader();

            if (_logDebug)
                Debug.Log($"[StormCellDirector] Awake. AutoSpawn={AutoSpawn}, MaxCells={MaxCells}, noiseStr={StormNoiseStrength}, noiseScale={StormNoiseScale}");
        }

        private void Start()
        {
            if (AutoSpawn && InitialCells > 0)
                StartCoroutine(InitialSpawnRoutine());
            else
                _nextSpawnTime = Time.time + Random.Range(SpawnIntervalMin, SpawnIntervalMax);
        }

        private System.Collections.IEnumerator InitialSpawnRoutine()
        {
            if (InitialSpawnDelay > 0f)
                yield return new WaitForSeconds(InitialSpawnDelay);

            int spawned = 0;
            for (int i = 0; i < InitialCells; i++)
            {
                // T-CLOUD65: шторма рождаются по одному, а не пачкой друг на друге.
                if (i > 0 && InitialSpawnStagger > 0f)
                    yield return new WaitForSeconds(Random.Range(0.4f, 1f) * InitialSpawnStagger);
                if (TrySpawnCell()) spawned++;
            }

            if (_logDebug && spawned > 0)
                Debug.Log($"[StormCellDirector] ⛈ Initial storms spawned: {spawned}.");

            _nextSpawnTime = Time.time + Random.Range(SpawnIntervalMin, SpawnIntervalMax);
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            if (AutoSpawn && Time.time >= _nextSpawnTime)
            {
                if (_cells.Count < MaxCells) TrySpawnCell();
                _nextSpawnTime = Time.time + Random.Range(SpawnIntervalMin, SpawnIntervalMax);
            }

            UpdateCells(dt);
            UpdateFlash(dt);
            if (ShowDebugMarkers) SyncDebugMarkers();
            else if (_debugMarkers.Count > 0) ClearDebugMarkers();

            if (Time.time >= _nextVisualPushAt)
            {
                _nextVisualPushAt = Time.time + VisualPushInterval;
                PushStormCellsToShader();
                if (Time.time >= _nextIntensityBroadcastAt)
                {
                    _nextIntensityBroadcastAt = Time.time + VisualPushInterval;
                    float intensity = GetAverageIntensity();
                    if (Mathf.Abs(intensity - _lastBroadcastIntensity) > 0.001f)
                    {
                        _lastBroadcastIntensity = intensity;
                        GlobalStormEvents.BroadcastStormIntensity(intensity);
                    }
                }
            }

            if (ShowDebugColumns && _cells.Count > 0)
                DrawDebugColumns();
        }

        private void UpdateCells(float dt)
        {
            if (_cells.Count == 0) return;

            Vector3 windDir = Vector3.right;
            float windSpeed = 0f;
            if (WindManager.Instance != null)
            {
                windDir = WindManager.Instance.CurrentWindDirection;
                windDir.y = 0f;
                if (windDir.sqrMagnitude > 0.0001f) windDir.Normalize();
                else windDir = Vector3.right;
                windSpeed = WindManager.Instance.CurrentWindSpeed;
            }

            float driftSpeed = Mathf.Max(windSpeed * WindSpeedMultiplier, MinDriftSpeed);
            bool hasFocus = TryGetFocusPosition(out Vector3 focus);

            for (int i = _cells.Count - 1; i >= 0; i--)
            {
                var cell = _cells[i];
                cell.Age += dt;
                cell.TimeSinceLightning += dt;

                if (cell.Age >= cell.Lifetime)
                {
                    if (_logDebug) Debug.Log($"[StormCellDirector] Cell {i} dissolved after {cell.Lifetime:F0}s.");
                    _cells.RemoveAt(i);
                    continue;
                }

                cell.WorldPosition += windDir * (driftSpeed * dt);

                if (AvoidSettlements)
                    ApplySettlementAvoidance(ref cell, dt);

                float fadeOut = FadeOutTime > 0.01f
                    ? Mathf.Clamp01((cell.Lifetime - cell.Age) / FadeOutTime)
                    : 1f;
                // T-CLOUD65: видимость шторма задаёт РАЗМЕР, а не плотность.
                // Прозрачность в шейдере ~ exp(-density·path·absorption), поэтому
                // уже при intensity ≈ 0.03 столб непрозрачен и любой фейд по
                // интенсивности виден доли секунды («тык и появился»).
                // Рост геометрии от SpawnStartScale до полного размера читается
                // как формирование облака; на закате жизни — обратное сжатие.
                // У каждой ячейки свой темп роста (±20%) — шторма не растут синхронно.
                float growSpeed = 0.8f + 0.4f * Mathf.Repeat(cell.Seed * 0.137f, 1f);
                float growTime = SpawnGrowTime > 0.1f ? SpawnGrowTime : FadeInTime;
                float growIn = Mathf.SmoothStep(0f, 1f,
                    Mathf.Clamp01(cell.Age / Mathf.Max(0.01f, growTime / growSpeed)));
                float growOut = Mathf.SmoothStep(0f, 1f, fadeOut);
                ApplyGrowth(ref cell, Mathf.Min(growIn, growOut));
                // Плотность набирается вместе с размером: пока шторм маленький,
                // он ещё полупрозрачный, а не плотный тёмный комок.
                cell.Intensity = cell.TargetIntensity * growIn * Mathf.SmoothStep(0f, 1f, fadeOut);

                if (hasFocus && HorizontalDistance(cell.WorldPosition, focus) > DespawnDistance)
                {
                    if (_logDebug) Debug.Log($"[StormCellDirector] Cell {i} despawned: too far from player.");
                    _cells.RemoveAt(i);
                    continue;
                }

                if (cell.Intensity > 0.12f && cell.TimeSinceLightning >= cell.NextLightningTime)
                {
                    // T-CLOUD65: молнии не бьют из ещё не сформировавшегося шторма.
                    if (cell.Growth01 > 0.6f) TriggerLightning(i, ref cell);
                    else cell.NextLightningTime = cell.TimeSinceLightning + 1f;
                }

                _cells[i] = cell;
            }

        }

        private void UpdateFlash(float dt)
        {
            if (_flashStrength <= 0f)
            {
                // T-PERF70: PushStormCells теперь 10 Гц, поэтому гасим flash-вектор сразу
                // в кадр окончания, а не ждём следующего расписания.
                if (_flashWasActive)
                {
                    _flashWasActive = false;
                    Shader.SetGlobalVector(StormFlashPosId, Vector4.zero);
                }
                return;
            }

            // Быстрый спад + мерцание: вспышка живёт ~0.3 с.
            _flashWasActive = true;
            _flashStrength = Mathf.MoveTowards(_flashStrength, 0f, dt * 4.5f);
            float flicker = 0.55f + 0.45f * Mathf.PerlinNoise(Time.time * 26f, 3.7f);
            float shown = _flashStrength * flicker;
            Shader.SetGlobalVector(StormFlashPosId, new Vector4(_flashPosition.x, _flashPosition.y, _flashPosition.z, shown));
        }

        // ═══════════════════════════════════════════
        // Spawn / Lightning
        // ═══════════════════════════════════════════

        // T-CLOUD65: геометрия растёт/сжимается от целевых размеров ячейки.
        // Радиус и высота столба — единственное, что реально читается на
        // дистанции: плотность уходит в насыщение почти сразу.
        private void ApplyGrowth(ref StormCell cell, float growth01)
        {
            float g = Mathf.Clamp01(growth01);
            cell.Growth01 = g;

            float size = Mathf.Lerp(SpawnStartScale, 1f, g);
            cell.Radius = Mathf.Max(60f, cell.TargetRadius * size);

            // Столб растёт вверх от основания: сначала небольшой клуб
            // у нижней границы, затем башня до полной высоты.
            float fullHeight = Mathf.Max(cell.TargetTopY - cell.TargetBottomY, 1f);
            cell.BottomY = cell.TargetBottomY;
            cell.TopY = cell.TargetBottomY + Mathf.Max(120f, fullHeight * size);
        }

        /// <summary>
        /// Пытается создать шторм вокруг игрока, вне поселений и подальше от других ячеек.
        /// Возвращает false, если игрок ещё не появился или все попытки попали в keep-out.
        /// </summary>
        public bool TrySpawnCell()
        {
            if (_cells.Count >= MaxCells) return false;
            if (!TryGetFocusPosition(out Vector3 focus)) return false;

            float bottom = RuntimeCellBottomY;
            float top = RuntimeCellTopY;
            float midY = (bottom + top) * 0.5f;

            for (int attempt = 0; attempt < 18; attempt++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float distance = Random.Range(
                    Mathf.Min(SpawnDistanceMin, SpawnDistanceMax),
                    Mathf.Max(SpawnDistanceMin, SpawnDistanceMax));

                Vector3 pos = focus + new Vector3(
                    Mathf.Cos(angle) * distance,
                    midY - focus.y + Random.Range(-0.22f, 0.22f) * (top - bottom),
                    Mathf.Sin(angle) * distance);

                float radius = Mathf.Max(400f, CellRadius + Random.Range(-CellRadiusJitter, CellRadiusJitter));

                // T-CLOUD62: у каждой ячейки своя высота столба — иначе все
                // шторма получают одинаковый вертикальный профиль и выглядят
                // копиями (визуал и тряска считаются от cell.BottomY/TopY).
                float height = Mathf.Max(top - bottom, 1f);
                float cellBottom = Mathf.Max(
                    bottom + Random.Range(-1f, 1f) * height * CellHeightJitter * 0.35f, 100f);
                float cellTop = Mathf.Max(cellBottom + height * 0.55f,
                    top + Random.Range(-1f, 1f) * height * CellHeightJitter * 0.5f);

                if (IsNearSettlement(pos, radius)) continue;
                if (IsTooCloseToExistingCell(pos, radius)) continue;

                var cell = new StormCell
                {
                    WorldPosition = pos,
                    // T-CLOUD65: рендерятся текущие (растущие) размеры,
                    // целевые лежат отдельно и включаются через ApplyGrowth.
                    TargetRadius = radius,
                    TargetBottomY = cellBottom,
                    TargetTopY = cellTop,
                    Radius = radius * SpawnStartScale,
                    BottomY = cellBottom,
                    TopY = cellBottom + (cellTop - cellBottom) * SpawnStartScale,
                    TargetIntensity = Random.Range(0.65f, 1f),
                    Intensity = 0f,
                    TimeSinceLightning = 0f,
                    NextLightningTime = Random.Range(LightningIntervalMin, LightningIntervalMax),
                    Age = 0f,
                    Lifetime = Random.Range(CellLifetimeMin, CellLifetimeMax),
                    Seed = Random.Range(0f, 1000f)
                };

                _cells.Add(cell);

                if (_logDebug)
                    Debug.Log($"[StormCellDirector] ⛈ Cell spawned at {pos} r={radius:F0} lifetime={cell.Lifetime:F0}s. Total={_cells.Count}");
                return true;
            }

            if (_logDebug) Debug.Log("[StormCellDirector] Cell spawn rejected: settlements / spacing.");
            return false;
        }

        private void TriggerLightning(int index, ref StormCell cell)
        {
            float bottom = cell.BottomY;
            float top = cell.TopY;
            float height = Mathf.Max(top - bottom, 1f);

            // Смещение внутри ячейки, чтобы молния не всегда била в центр.
            Vector2 offset2D = Random.insideUnitCircle * (cell.Radius * 0.38f);
            Vector3 offset = new Vector3(offset2D.x, 0f, offset2D.y);
            Vector3 center = cell.WorldPosition + offset;

            float originY = top - height * Random.Range(0.12f, 0.32f);
            float endY = bottom - height * 0.55f;

            var strike = new StormStrike
            {
                CellCenter = cell.WorldPosition,
                StrikeOrigin = new Vector3(center.x, originY, center.z),
                StrikeEnd = new Vector3(center.x, endY, center.z),
                Radius = cell.Radius,
                BottomY = bottom,
                TopY = top,
                Intensity = cell.Intensity,
                CellIndex = index
            };

            _flashPosition = new Vector3(center.x, bottom + height * 0.28f, center.z);
            _flashRadius = FlashRadius;
            _flashStrength = FlashStrength * Mathf.Clamp01(cell.Intensity);
            Shader.SetGlobalFloat(StormFlashRadiusId, _flashRadius);
            Shader.SetGlobalVector(StormFlashColorId, FlashColor);

            OnLightningStruck?.Invoke(strike);

            float interval = Random.Range(LightningIntervalMin, LightningIntervalMax)
                             / Mathf.Max(cell.Intensity, 0.2f);
            cell.NextLightningTime = Mathf.Max(3f, interval);
            cell.TimeSinceLightning = 0f;

            if (_logDebug)
                Debug.Log($"[StormCellDirector] ⚡ Lightning cell {index} at {strike.StrikeOrigin} → {strike.StrikeEnd}, nextIn={cell.NextLightningTime:F1}s");
        }

        private bool IsNearSettlement(Vector3 pos, float radius)
        {
            float keep = SettlementClearance + radius * 1.15f;
            foreach (var pair in MarketZoneRegistry.All)
            {
                var zone = pair.Value;
                if (zone == null) continue;
                if (HorizontalDistance(pos, zone.transform.position) < keep) return true;
            }
            return false;
        }

        private bool IsTooCloseToExistingCell(Vector3 pos, float radius)
        {
            for (int i = 0; i < _cells.Count; i++)
            {
                // T-CLOUD65: во время роста Radius маленький — сравниваем цели.
                float otherRadius = Mathf.Max(_cells[i].TargetRadius, _cells[i].Radius);
                float minSeparation = (radius + otherRadius) * 0.85f;
                if (HorizontalDistance(pos, _cells[i].WorldPosition) < minSeparation) return true;
            }
            return false;
        }

        private void ApplySettlementAvoidance(ref StormCell cell, float dt)
        {
            foreach (var pair in MarketZoneRegistry.All)
            {
                var zone = pair.Value;
                if (zone == null) continue;

                Vector3 delta = cell.WorldPosition - zone.transform.position;
                delta.y = 0f;
                float dist = delta.magnitude;
                float keep = SettlementClearance + cell.Radius * 1.15f;
                if (dist >= keep) continue;

                Vector3 away = dist > 0.01f
                    ? delta / dist
                    : new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)).normalized;
                float push = Mathf.Min(keep - dist, SettlementAvoidanceSpeed * dt);
                cell.WorldPosition += away * push;
            }
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // ═══════════════════════════════════════════
        // Turbulence
        // ═══════════════════════════════════════════

        /// <summary>
        /// Тряска внутри штормового столба: 0 снаружи, до 1 в плотном ядре.
        /// Вызывается ShipController только для корабля игрока.
        /// </summary>
        public float SampleTurbulence01(Vector3 worldPos)
        {
            if (!AffectPlayerShips || _cells.Count == 0) return 0f;

            float result = 0f;
            for (int i = 0; i < _cells.Count; i++)
            {
                var cell = _cells[i];
                if (cell.Intensity <= 0.01f) continue;
                if (worldPos.y < cell.BottomY || worldPos.y > cell.TopY) continue;

                // T-CLOUD62: вертикальный профиль тряски повторяет высоту ячейки.
                float height01 = Mathf.Clamp01((worldPos.y - cell.BottomY)
                                               / Mathf.Max(cell.TopY - cell.BottomY, 1f));
                float vertical = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(height01 / 0.14f))
                                 * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((height01 - 0.72f) / 0.28f)));

                float r = Mathf.Max(cell.Radius, 1f) * Mathf.Max(0.5f, TurbulenceRadiusScale);
                float d = HorizontalDistance(worldPos, cell.WorldPosition);
                float horizontal = 1f - Mathf.SmoothStep(r * 0.35f, r * 1.15f, d);
                if (horizontal <= 0.001f) continue;

                float gust = 0.75f + 0.25f * Mathf.PerlinNoise(
                    Time.time * 0.85f,
                    (cell.WorldPosition.x + cell.WorldPosition.z) * 0.0007f + cell.Seed);

                float severity = horizontal * vertical * cell.Intensity * gust;
                if (severity > result) result = severity;
            }

            return Mathf.Clamp01(result);
        }

        // ═══════════════════════════════════════════
        // Public API
        // ═══════════════════════════════════════════

        public void AddCell(Vector3 worldPos, float radius, float intensity)
        {
            if (_cells.Count >= MaxCells)
            {
                Debug.LogWarning("[StormCellDirector] Max cells reached, removing oldest.");
                _cells.RemoveAt(0);
            }
            var cell = new StormCell
            {
                WorldPosition = worldPos,
                TargetRadius = Mathf.Max(radius, 100f),
                TargetBottomY = RuntimeCellBottomY,
                TargetTopY = RuntimeCellTopY,
                Radius = Mathf.Max(radius, 100f) * SpawnStartScale,
                BottomY = RuntimeCellBottomY,
                TopY = RuntimeCellBottomY + (RuntimeCellTopY - RuntimeCellBottomY) * SpawnStartScale,
                TargetIntensity = Mathf.Clamp01(intensity),
                Intensity = 0f,
                TimeSinceLightning = 0f,
                NextLightningTime = Random.Range(LightningIntervalMin, LightningIntervalMax),
                Age = 0f,
                Lifetime = Random.Range(CellLifetimeMin, CellLifetimeMax),
                Seed = Random.Range(0f, 1000f)
            };
            _cells.Add(cell);
            if (_logDebug)
                Debug.Log($"[StormCellDirector] Cell added at {worldPos} r={radius} intensity={intensity:F2}. Total={_cells.Count}");
        }

        /// <summary>
        /// T-FO07F: сдвиг штормовых ячеек вместе с миром при controlled rebase.
        /// Возвращает число сдвинутых ячеек.
        /// </summary>
        public int ApplyRebaseTranslation(Vector3 translation)
        {
            for (int i = 0; i < _cells.Count; i++)
            {
                var cell = _cells[i];
                cell.WorldPosition += translation;
                // T-CLOUD65: цели высоты тоже едут с миром, иначе после rebase
                // ApplyGrowth вернёт столб на старую высоту.
                cell.TargetBottomY += translation.y;
                cell.TargetTopY += translation.y;
                cell.BottomY += translation.y;
                cell.TopY += translation.y;
                _cells[i] = cell;
            }
            _flashPosition += translation;
            if (_cells.Count > 0) PushStormCellsToShader();
            return _cells.Count;
        }

        public void RemoveCell(int index)
        {
            if (index < 0 || index >= _cells.Count) return;
            _cells.RemoveAt(index);
        }

        public IReadOnlyList<StormCell> GetCells() => _cells;

        public float GetAverageIntensity()
        {
            if (_cells.Count == 0) return 0f;
            float sum = 0f;
            for (int i = 0; i < _cells.Count; i++) sum += _cells[i].Intensity;
            return sum / _cells.Count;
        }

        [ContextMenu("Force Regenerate Storm")]
        public void ForceRegenerateStorm()
        {
            PushStormCellsToShader();
            if (Application.isPlaying && _cells.Count == 0 && AutoSpawn)
                StartCoroutine(InitialSpawnRoutine());
            if (_logDebug)
                Debug.Log($"[StormCellDirector] 🔄 Force regenerate: {_cells.Count} cells.");
        }

        public int RespawnStormCells()
        {
            _cells.Clear();
            int target = Mathf.Clamp(InitialCells, 0, MaxCells);
            int spawned = 0;
            for (int i = 0; i < target; i++)
                if (TrySpawnCell()) spawned++;
            PushStormCellsToShader();
            return spawned;
        }

        // ═══════════════════════════════════════════
        // Shader push
        // ═══════════════════════════════════════════

        private void PushStaticStormGlobals()
        {
            Shader.SetGlobalFloat(StormDensityMultId, StormDensityMultiplier);
            Shader.SetGlobalVector(StormColorDarkId, StormColorDark);
            Shader.SetGlobalVector(StormColorLightId, StormColorLight);
            Shader.SetGlobalFloat(StormEdgeSoftnessId, StormEdgeSoftness);
            Shader.SetGlobalFloat(StormVerticalPeakId, StormVerticalPeak);
            Shader.SetGlobalFloat(StormNoiseScaleId, StormNoiseScale);
            Shader.SetGlobalFloat(StormNoiseStrengthId, StormNoiseStrength);
            Shader.SetGlobalInt(StormNoiseOctavesId, StormNoiseOctaves);
            Shader.SetGlobalFloat(StormNoiseSpeedId, StormNoiseSpeed);
            Shader.SetGlobalFloat(StormClusterContrastId, StormClusterContrast);
            Shader.SetGlobalFloat(StormVerticalNoiseStrId, StormVerticalNoiseStr);
            Shader.SetGlobalFloat(StormVerticalWarpId, StormVerticalWarp);
            Shader.SetGlobalFloat(StormAnvilId, StormAnvil);
            Shader.SetGlobalFloat(StormTwistId, StormTwist);
            Shader.SetGlobalFloat(StormBaseDarknessId, StormBaseDarkness);
            Shader.SetGlobalFloat(StormFlashRadiusId, FlashRadius);
            Shader.SetGlobalVector(StormFlashColorId, FlashColor);
            _staticGlobalsDirty = false;
        }

        private void OnValidate()
        {
            _staticGlobalsDirty = true;
        }

        private void PushStormCellsToShader()
        {
            int count = Mathf.Min(_cells.Count, MaxStormCellsInShader);

            for (int i = 0; i < 8; i++)
            {
                if (i < count)
                {
                    var c = _cells[i];
                    _stormPosCache[i]    = new Vector4(c.WorldPosition.x, c.WorldPosition.y, c.WorldPosition.z, c.Intensity);
                    // T-CLOUD62: w = per-cell seed — шейдер по нему разводит
                    // форму, профиль, наковальню и twist соседних штормов.
                    _stormParamsCache[i] = new Vector4(c.Radius, c.BottomY, c.TopY, c.Seed);
                }
                else
                {
                    _stormPosCache[i]    = Vector4.zero;
                    _stormParamsCache[i] = Vector4.zero;
                }
            }

            Shader.SetGlobalVectorArray(StormCellPosId, _stormPosCache);
            Shader.SetGlobalVectorArray(StormCellParamsId, _stormParamsCache);
            Shader.SetGlobalInt(StormCellCountId, count);
            if (_staticGlobalsDirty) PushStaticStormGlobals();
            // Flash позицию пишет UpdateFlash при активной вспышке; при завершении — один раз ноль.
            if (_flashStrength <= 0f)
                Shader.SetGlobalVector(StormFlashPosId, Vector4.zero);

            if (_logDebug && Time.time > _nextPushLogTime)
            {
                _nextPushLogTime = Time.time + 1.0f;
                Debug.Log($"[StormCellDirector] Shader push: cells={count} densMult={StormDensityMultiplier} anvil={StormAnvil} twist={StormTwist}");
            }
        }

        // ═══════════════════════════════════════════
        // Helpers
        // ═══════════════════════════════════════════

        private bool TryGetFocusPosition(out Vector3 position)
        {
            // Кэш на 2 секунды: UpdateCells спрашивает фокус каждый кадр.
            if (Time.time >= _focusRefreshAt || _focusTransform == null)
            {
                _focusRefreshAt = Time.time + 2f;
                // T-PERF70: O(1) локальный игрок из NGO вместо FindGameObjectWithTag("Player")
                // (полный обход сцены раз в 2 с); fallback — Camera.main.
                _focusTransform = null;
                var nm = NetworkManager.Singleton;
                NetworkObject playerObject = nm != null
                    ? (nm.SpawnManager != null ? nm.SpawnManager.GetLocalPlayerObject()
                        : (nm.LocalClient != null ? nm.LocalClient.PlayerObject : null))
                    : null;
                if (playerObject != null)
                    _focusTransform = playerObject.transform;
                else
                {
                    var camera = Camera.main;
                    if (camera != null) _focusTransform = camera.transform;
                }
            }

            if (_focusTransform != null)
            {
                position = _focusTransform.position;
                return true;
            }
            position = Vector3.zero;
            return false;
        }

        // ═══════════════════════════════════════════
        // Debug markers
        // ═══════════════════════════════════════════

        private void SyncDebugMarkers()
        {
            if (!ShowDebugMarkers) { ClearDebugMarkers(); return; }
            float baseW = MarkerWidth;
            float baseH = MarkerHeight > 0f ? MarkerHeight : (RuntimeCellTopY - RuntimeCellBottomY);

            while (_debugMarkers.Count < _cells.Count)
            {
                float variation = 1f + Random.Range(-MarkerSizeVariation, MarkerSizeVariation);
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = $"StormCellMarker_{_debugMarkers.Count}";
                cube.transform.localScale = new Vector3(baseW * variation, baseH * variation, baseW * variation);
                cube.hideFlags = HideFlags.DontSave;
                Destroy(cube.GetComponent<Collider>());
                var mr = cube.GetComponent<MeshRenderer>();
                mr.material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                mr.material.color = MarkerColor;
                _debugMarkers.Add(cube);
            }

            while (_debugMarkers.Count > _cells.Count)
            {
                Destroy(_debugMarkers[_debugMarkers.Count - 1]);
                _debugMarkers.RemoveAt(_debugMarkers.Count - 1);
            }

            for (int i = 0; i < _cells.Count; i++)
            {
                Vector3 pos = _cells[i].WorldPosition;
                float cellH = MarkerHeight > 0f ? MarkerHeight : (_cells[i].TopY - _cells[i].BottomY);
                float cellMidY = (_cells[i].BottomY + _cells[i].TopY) * 0.5f;
                var t = _debugMarkers[i].transform;
                t.position = new Vector3(pos.x, cellMidY, pos.z);
                t.localScale = new Vector3(baseW, cellH, baseW);
            }
        }

        private void ClearDebugMarkers()
        {
            foreach (var m in _debugMarkers) if (m != null) Destroy(m);
            _debugMarkers.Clear();
        }

        private void DrawDebugColumns()
        {
            TryGetFocusPosition(out Vector3 playerPos);
            for (int i = 0; i < _cells.Count; i++)
            {
                var c = _cells[i];
                float r = c.Radius;
                Vector3 center = c.WorldPosition;
                Vector3 bot = new Vector3(center.x, c.BottomY, center.z);
                Vector3 top = new Vector3(center.x, c.TopY, center.z);

                for (float y = c.BottomY; y <= c.TopY; y += 500f)
                    DrawDebugRing(new Vector3(center.x, y, center.z), r, Color.magenta);

                for (int seg = 0; seg < 8; seg++)
                {
                    float a = seg * Mathf.PI * 2f / 8f;
                    float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                    Debug.DrawLine(bot + new Vector3(x, 0, z), top + new Vector3(x, 0, z), Color.magenta, 0f, false);
                }

                Vector3 mid = new Vector3(center.x, (c.BottomY + c.TopY) * 0.5f, center.z);
                Debug.DrawLine(mid + Vector3.left * 300f, mid + Vector3.right * 300f, Color.yellow, 0f, false);
                Debug.DrawLine(mid + Vector3.forward * 300f, mid + Vector3.back * 300f, Color.yellow, 0f, false);
                Debug.DrawLine(playerPos, mid, new Color(1f, 0.5f, 0f, 0.8f), 0f, false);
            }
        }

        private static void DrawDebugRing(Vector3 center, float radius, Color color)
        {
            const int segments = 24;
            float step = Mathf.PI * 2f / segments;
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * step, a1 = (i + 1) * step;
                Vector3 p0 = center + new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                Vector3 p1 = center + new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
                Debug.DrawLine(p0, p1, color, 0f, false);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ClearDebugMarkers();
        }

        // ═══════════════════════════════════════════
        // EditorPrefs Save/Load (форма и цвет)
        // ═══════════════════════════════════════════

#if UNITY_EDITOR
        private const string PrefsKeyPrefix = "StormCellDirector.";

        [ContextMenu("Save Current as Defaults")]
        public void SaveToEditorPrefs()
        {
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormDensityMultiplier", StormDensityMultiplier);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormEdgeSoftness", StormEdgeSoftness);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormVerticalPeak", StormVerticalPeak);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormNoiseScale", StormNoiseScale);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormNoiseStrength", StormNoiseStrength);
            EditorPrefs.SetInt(PrefsKeyPrefix + "StormNoiseOctaves", StormNoiseOctaves);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormNoiseSpeed", StormNoiseSpeed);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormClusterContrast", StormClusterContrast);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormVerticalNoiseStr", StormVerticalNoiseStr);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormVerticalWarp", StormVerticalWarp);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormAnvil", StormAnvil);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormTwist", StormTwist);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormBaseDarkness", StormBaseDarkness);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "CellRadius", CellRadius);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "CellBottomY", CellBottomY);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "CellTopY", CellTopY);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "CellHeightJitter", CellHeightJitter);

            var dark = StormColorDark; var light = StormColorLight;
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormColorDark.r", dark.r);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormColorDark.g", dark.g);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormColorDark.b", dark.b);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormColorLight.r", light.r);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormColorLight.g", light.g);
            EditorPrefs.SetFloat(PrefsKeyPrefix + "StormColorLight.b", light.b);

            Debug.Log("[StormCellDirector] 💾 Saved current values as defaults.");
        }

        public bool LoadFromEditorPrefs()
        {
            if (!EditorPrefs.HasKey(PrefsKeyPrefix + "StormDensityMultiplier"))
                return false;

            StormDensityMultiplier = EditorPrefs.GetFloat(PrefsKeyPrefix + "StormDensityMultiplier");
            StormEdgeSoftness     = EditorPrefs.GetFloat(PrefsKeyPrefix + "StormEdgeSoftness");
            StormVerticalPeak     = EditorPrefs.GetFloat(PrefsKeyPrefix + "StormVerticalPeak");
            StormNoiseScale       = EditorPrefs.GetFloat(PrefsKeyPrefix + "StormNoiseScale");
            StormNoiseStrength    = EditorPrefs.GetFloat(PrefsKeyPrefix + "StormNoiseStrength");
            StormNoiseOctaves     = EditorPrefs.GetInt(PrefsKeyPrefix + "StormNoiseOctaves");
            StormNoiseSpeed       = EditorPrefs.GetFloat(PrefsKeyPrefix + "StormNoiseSpeed");
            StormClusterContrast  = EditorPrefs.GetFloat(PrefsKeyPrefix + "StormClusterContrast");
            StormVerticalNoiseStr = EditorPrefs.GetFloat(PrefsKeyPrefix + "StormVerticalNoiseStr", StormVerticalNoiseStr);
            StormVerticalWarp     = EditorPrefs.GetFloat(PrefsKeyPrefix + "StormVerticalWarp", StormVerticalWarp);
            StormAnvil            = EditorPrefs.GetFloat(PrefsKeyPrefix + "StormAnvil", StormAnvil);
            StormTwist            = EditorPrefs.GetFloat(PrefsKeyPrefix + "StormTwist", StormTwist);
            StormBaseDarkness     = EditorPrefs.GetFloat(PrefsKeyPrefix + "StormBaseDarkness", StormBaseDarkness);
            CellRadius            = EditorPrefs.GetFloat(PrefsKeyPrefix + "CellRadius", CellRadius);
            CellBottomY           = EditorPrefs.GetFloat(PrefsKeyPrefix + "CellBottomY", CellBottomY);
            CellTopY              = EditorPrefs.GetFloat(PrefsKeyPrefix + "CellTopY", CellTopY);
            CellHeightJitter      = EditorPrefs.GetFloat(PrefsKeyPrefix + "CellHeightJitter", CellHeightJitter);

            StormColorDark = new Color(
                EditorPrefs.GetFloat(PrefsKeyPrefix + "StormColorDark.r", StormColorDark.r),
                EditorPrefs.GetFloat(PrefsKeyPrefix + "StormColorDark.g", StormColorDark.g),
                EditorPrefs.GetFloat(PrefsKeyPrefix + "StormColorDark.b", StormColorDark.b), 1f);
            StormColorLight = new Color(
                EditorPrefs.GetFloat(PrefsKeyPrefix + "StormColorLight.r", StormColorLight.r),
                EditorPrefs.GetFloat(PrefsKeyPrefix + "StormColorLight.g", StormColorLight.g),
                EditorPrefs.GetFloat(PrefsKeyPrefix + "StormColorLight.b", StormColorLight.b), 1f);

            _staticGlobalsDirty = true;
            Debug.Log("[StormCellDirector] 📂 Loaded saved defaults.");
            return true;
        }
#endif

#if UNITY_EDITOR
        // T-PERF13: сотни сфер, колец и Labels рисуем только для выбранного директора.
        private void OnDrawGizmosSelected()
        {
            if (!ShowDebugGizmos || _cells == null) return;
            for (int i = 0; i < _cells.Count; i++)
            {
                var c = _cells[i];
                float r = c.Radius;
                Vector3 center = c.WorldPosition;
                Vector3 bot = new Vector3(center.x, c.BottomY, center.z);
                Vector3 top = new Vector3(center.x, c.TopY, center.z);
                Vector3 mid = new Vector3(center.x, (c.BottomY + c.TopY) * 0.5f, center.z);

                Gizmos.color = new Color(1f, 0.15f, 0.7f, 0.06f);
                for (float y = c.BottomY + 200f; y < c.TopY; y += 400f)
                    Gizmos.DrawSphere(new Vector3(center.x, y, center.z), r * 0.4f);

                Gizmos.color = new Color(1f, 0.3f, 0.9f, 0.3f);
                for (float y = c.BottomY; y <= c.TopY; y += 500f)
                    DrawGizmoRing(new Vector3(center.x, y, center.z), r);

                for (int seg = 0; seg < 4; seg++)
                {
                    float a = seg * Mathf.PI * 2f / 4f;
                    float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                    Gizmos.DrawLine(bot + new Vector3(x, 0, z), top + new Vector3(x, 0, z));
                }

                Gizmos.color = Color.yellow;
                Gizmos.DrawLine(mid + Vector3.left * 200f, mid + Vector3.right * 200f);
                Gizmos.DrawLine(mid + Vector3.forward * 200f, mid + Vector3.back * 200f);
                UnityEditor.Handles.Label(mid + Vector3.up * 50f,
                    $"CELL[{i}] R={r:F0} I={c.Intensity:F2} ⚡{c.NextLightningTime - c.TimeSinceLightning:F1}s");
            }
        }

        private static void DrawGizmoRing(Vector3 center, float radius)
        {
            const int seg = 32;
            float step = Mathf.PI * 2f / seg;
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * step, a1 = (i + 1) * step;
                Vector3 p0 = center + new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                Vector3 p1 = center + new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
                Gizmos.DrawLine(p0, p1);
            }
        }
#endif

        [System.Serializable]
        public struct StormCell
        {
            public Vector3 WorldPosition;
            public float Radius;
            // T-CLOUD62: у каждой ячейки своя высота столба (визуал + тряска).
            public float BottomY;
            public float TopY;
            // T-CLOUD65: целевые размеры и текущая фаза роста (0..1).
            public float TargetRadius;
            public float TargetBottomY;
            public float TargetTopY;
            public float Growth01;
            public float Intensity;
            public float TargetIntensity;
            public float TimeSinceLightning;
            public float NextLightningTime;
            public float Age;
            public float Lifetime;
            public float Seed;
        }
    }
}
