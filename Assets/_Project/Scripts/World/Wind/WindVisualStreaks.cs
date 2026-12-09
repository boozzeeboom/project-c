// WindVisualStreaks.cs (T-WIND04) — дешёвый визуал глобального ветра.
//
// Штрихи-ленты (и редкие пылинки) летят по направлению WindManager внутри
// объёма вокруг камеры и заворачиваются на другой край — получается
// непрерывный поток воздуха, видимый и пешком, и с корабля.
//
// Стоимость: один меш, один draw call, ноль аллокаций в LateUpdate
// (массивы вершин/цветов созданы один раз, индексный буфер тоже).
// Объём строится в мировых координатах и каждый кадр перецентровывается
// на камеру, поэтому Floating Origin не требует хуков — поле просто
// само переезжает вслед за камерой после ребаза.
//
// Хостер создаётся сам (RuntimeInitializeOnLoadMethod) и живёт в
// DontDestroyOnLoad: сценам ничего добавлять не нужно.

using ProjectC.Core;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectC.World.Wind
{
    [DisallowMultipleComponent]
    [AddComponentMenu("ProjectC/World/Wind Visual Streaks")]
    [DefaultExecutionOrder(1000)]
    public sealed class WindVisualStreaks : MonoBehaviour
    {
        private const string ShaderName = "ProjectC/VFX/WindStreak";

        private static readonly ProfilerMarker s_PerfUpdate = new("Wind.Visual.Update");
        private static WindVisualStreaks _instance;

        [Header("Включение")]
        [Tooltip("Главный выключатель визуала ветра.")]
        [SerializeField] private bool _visualsEnabled = true;
        [Tooltip("Сколько штрихов летает вокруг камеры. 0 = визуала нет.")]
        [Min(0)] [SerializeField] private int _streakCount = 220;
        [Tooltip("Сколько штрихов остаётся при включённом режиме «меньше движения» (Reduce Motion).")]
        [Min(0)] [SerializeField] private int _reducedMotionCount = 70;

        [Header("Объём вокруг камеры")]
        [Tooltip("Ширина поля поперёк ветра, метры.")]
        [Min(1f)] [SerializeField] private float _boxWidth = 44f;
        [Tooltip("Глубина поля вдоль ветра, метры.")]
        [Min(1f)] [SerializeField] private float _boxDepth = 90f;
        [Tooltip("Высота поля, метры.")]
        [Min(1f)] [SerializeField] private float _boxHeight = 26f;
        [Tooltip("Насколько центр поля поднят над камерой, метры.")]
        [SerializeField] private float _verticalOffset = 2f;

        [Header("Штрихи")]
        [Tooltip("Длина штриха на 1 м/с ветра, метры.")]
        [Min(0f)] [SerializeField] private float _lengthPerSpeed = 0.15f;
        [Tooltip("Пределы длины штриха, метры.")]
        [SerializeField] private Vector2 _lengthRange = new Vector2(1f, 6.5f);
        [Tooltip("Толщина штриха, метры.")]
        [Min(0.001f)] [SerializeField] private float _width = 0.16f;
        [Tooltip("Доля коротких «пылинок» среди штрихов.")]
        [Range(0f, 1f)] [SerializeField] private float _moteFraction = 0.3f;
        [Tooltip("Длина пылинки, метры.")]
        [Min(0.01f)] [SerializeField] private float _moteLength = 0.8f;
        [Tooltip("Во сколько раз пылинка толще штриха.")]
        [Min(1f)] [SerializeField] private float _moteWidthScale = 2.2f;
        [Tooltip("Амплитуда бокового покачивания штриха, метры.")]
        [Min(0f)] [SerializeField] private float _swayAmplitude = 1.2f;
        [Tooltip("Частота покачивания, Гц.")]
        [Min(0f)] [SerializeField] private float _swayRate = 0.9f;
        [Tooltip("Цвет штриха.")]
        [SerializeField] private Color _tint = new Color(0.82f, 0.9f, 1f, 1f);
        [Tooltip("Максимальная непрозрачность штриха.")]
        [Range(0f, 1f)] [SerializeField] private float _opacity = 0.55f;

        [Header("Ветер")]
        [Tooltip("Доля вертикальной составляющей направления ветра в визуале (0 = только горизонт).")]
        [Range(0f, 1f)] [SerializeField] private float _verticalFactor = 0.25f;
        [Tooltip("Насколько быстро визуал летит относительно фактической скорости ветра.")]
        [Min(0f)] [SerializeField] private float _motionScale = 0.4f;
        [Tooltip("С какой скорости ветра (м/с) штрихи начинают проступать.")]
        [Min(0f)] [SerializeField] private float _speedFadeIn = 6f;
        [Tooltip("С какой скорости ветра (м/с) штрихи видны полностью (50 = ураган сцены).")]
        [Min(0f)] [SerializeField] private float _speedFull = 45f;

        [Header("Город (плотная застройка)")]
        [Tooltip("Рядом с домами (HouseMarker) штрихов меньше: улица закрыта застройкой.")]
        [SerializeField] private bool _urbanDampingEnabled = true;
        [Tooltip("Радиус поиска домов вокруг камеры, метры.")]
        [Min(1f)] [SerializeField] private float _urbanRadius = 70f;
        [Tooltip("Во сколько раз вертикальное расстояние до дома считается сильнее. Больше = над крышами город не гасит ветер.")]
        [Min(0.01f)] [SerializeField] private float _urbanVerticalWeight = 2.5f;
        [Tooltip("Суммарный вес близких домов, при котором застройка считается плотной (полный демпфинг).")]
        [Min(0.01f)] [SerializeField] private float _urbanFullWeight = 8f;
        [Tooltip("Остаток плотности штрихов в плотной застройке (0.25 = четверть).")]
        [Range(0.05f, 1f)] [SerializeField] private float _urbanMinDensity = 0.25f;
        [Tooltip("Как часто перемерять близость домов, секунды.")]
        [Min(0.1f)] [SerializeField] private float _urbanSampleInterval = 0.5f;

        [Header("Затухание у камеры")]
        [Tooltip("Ближе этого расстояния штрихи полностью гаснут, метры.")]
        [Min(0f)] [SerializeField] private float _nearFadeStart = 1.5f;
        [Tooltip("На этом расстоянии штрихи видны полностью, метры.")]
        [Min(0f)] [SerializeField] private float _nearFadeEnd = 5f;
        [Tooltip("С этого расстояния штрихи начинают гаснуть, метры.")]
        [Min(0f)] [SerializeField] private float _farFadeStart = 32f;
        [Tooltip("На этом расстоянии штрихи полностью гаснут, метры.")]
        [Min(0f)] [SerializeField] private float _farFadeEnd = 52f;

        [Header("Прочее")]
        [Tooltip("Зерно раскладки штрихов. Одинаковое зерно = одинаковая картина при старте.")]
        [SerializeField] private int _seed = 1337;
        [Tooltip("Показывать габарит поля ветра в Scene View.")]
        [SerializeField] private bool _showGizmo = true;

        private struct Streak
        {
            public Vector3 Position;   // мировая точка, без покачивания
            public float SpeedMul;     // разброс скорости 0.75..1.35
            public float LengthMul;    // разброс длины 0.6..1.4
            public float WidthMul;     // разброс толщины 0.7..1.3
            public float Phase;        // фаза покачивания
            public float Sway;         // амплитуда покачивания, метры
            public float Alpha;        // 0.55..1
            public bool Mote;          // пылинка: короче и толще
        }

        private Streak[] _streaks = System.Array.Empty<Streak>();
        private Vector3[] _verts = System.Array.Empty<Vector3>();
        private Color32[] _colors = System.Array.Empty<Color32>();
        private Vector2[] _uvs = System.Array.Empty<Vector2>();
        private int[] _tris = System.Array.Empty<int>();

        private Mesh _mesh;
        private Transform _meshRoot;
        private MeshRenderer _renderer;
        private Material _material;

        private Camera _camera;
        private Camera _layerCamera;
        private float _nextCameraRetry;
        private int _activeCount;
        private int _drawCount;
        private bool _indicesDirty;
        private float _time;

        private HouseMarker[] _houseMarkers = System.Array.Empty<HouseMarker>();
        private Vector3[] _housePositions = System.Array.Empty<Vector3>();
        private Vector3 _houseAnchorRefPos;
        private bool _houseAnchorValid;
        private float _nextUrbanSample;
        private float _nextHouseRefresh;
        private float _urbanDensity = 1f;
        private float _urbanTarget = 1f;

        /// <summary>Создаёт хостер, если в загруженной сцене его нет.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (_instance != null) return;

            WindVisualStreaks existing = FindAnyObjectByType<WindVisualStreaks>(FindObjectsInactive.Include);
            if (existing != null)
            {
                _instance = existing;
                return;
            }

            var go = new GameObject("[WindVisualStreaks]");
            DontDestroyOnLoad(go);
            go.AddComponent<WindVisualStreaks>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                enabled = false;
                return;
            }
            _instance = this;

            BuildMaterial();
            BuildMesh();
            AllocateStreaks();
            SeedStreaks();
            _activeCount = ComputeActiveCount();
            _drawCount = _activeCount;
            ApplyIndices();
            SetRendering(false);
        }

        private void OnEnable()
        {
            SettingsManager.OnReduceMotionChanged += OnSettingsChanged;
            SettingsManager.OnQualityLevelChanged += OnSettingsChanged;
        }

        private void OnDisable()
        {
            SettingsManager.OnReduceMotionChanged -= OnSettingsChanged;
            SettingsManager.OnQualityLevelChanged -= OnSettingsChanged;
            SetRendering(false);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
            if (_meshRoot != null) Destroy(_meshRoot.gameObject);
        }

        private void OnValidate()
        {
            _streakCount = Mathf.Max(0, _streakCount);
            _reducedMotionCount = Mathf.Max(0, _reducedMotionCount);
            _boxWidth = Mathf.Max(1f, _boxWidth);
            _boxDepth = Mathf.Max(1f, _boxDepth);
            _boxHeight = Mathf.Max(1f, _boxHeight);
            _lengthRange.x = Mathf.Max(0.01f, _lengthRange.x);
            _lengthRange.y = Mathf.Max(_lengthRange.x, _lengthRange.y);
            _nearFadeEnd = Mathf.Max(_nearFadeStart, _nearFadeEnd);
            _farFadeEnd = Mathf.Max(_farFadeStart, _farFadeEnd);
            _speedFull = Mathf.Max(_speedFadeIn + 0.01f, _speedFull);
        }

        private void OnSettingsChanged(int _) => RefreshActiveCount();
        private void OnSettingsChanged(bool _) => RefreshActiveCount();

        private void RefreshActiveCount()
        {
            int count = ComputeActiveCount();
            if (count == _activeCount) return;
            _activeCount = count;
            _drawCount = count;
            _indicesDirty = true;
            ApplyIndices();
        }

        private void LateUpdate()
        {
            if (!_visualsEnabled || _activeCount <= 0)
            {
                SetRendering(false);
                return;
            }

            Camera cam = ResolveCamera();
            if (cam == null)
            {
                SetRendering(false);
                return;
            }

            using var _ = s_PerfUpdate.Auto();

            EnsureRendererLayer(cam);

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            _time += dt;

            Vector3 windDir = ResolveWindDirection();
            float windSpeed = ResolveWindSpeed();
            BuildBasis(windDir, out Vector3 right, out Vector3 up);

            Vector3 camPos = cam.transform.position;
            Vector3 center = camPos + Vector3.up * _verticalOffset;

            UpdateUrbanDensity(camPos, dt);

            float halfDepth = _boxDepth * 0.5f;
            float halfWidth = _boxWidth * 0.5f;
            float halfHeight = _boxHeight * 0.5f;

            float speedAlpha = Smooth01(Mathf.InverseLerp(_speedFadeIn, Mathf.Max(_speedFadeIn + 0.01f, _speedFull), windSpeed));
            if (speedAlpha <= 0.002f)
            {
                SetRendering(false);
                return;
            }

            float advance = windSpeed * _motionScale;
            float baseLength = Mathf.Clamp(windSpeed * _lengthPerSpeed, _lengthRange.x, _lengthRange.y);

            // Плотность: слабый ветер — редкие штрихи, сильный — полное поле; в городе режем.
            float windDensity = Mathf.Lerp(0.25f, 1f, speedAlpha);
            int drawCount = Mathf.Clamp(Mathf.RoundToInt(_activeCount * windDensity * _urbanDensity), 0, _activeCount);
            if (drawCount != _drawCount)
            {
                _drawCount = drawCount;
                _indicesDirty = true;
            }
            if (_drawCount <= 0)
            {
                SetRendering(false);
                return;
            }

            float opacity = _opacity
                            * (SettingsManager.ReduceMotion ? 0.55f : 1f)
                            * speedAlpha
                            * Mathf.Lerp(0.65f, 1f, _urbanDensity);

            _meshRoot.SetPositionAndRotation(center, Quaternion.identity);

            int v = 0;
            for (int i = 0; i < _activeCount; i++)
            {
                ref Streak streak = ref _streaks[i];

                // Адвекция по ветру + заворот на гранях объёма вокруг камеры.
                streak.Position += windDir * (advance * streak.SpeedMul * dt);

                Vector3 rel = streak.Position - center;
                float along = WrapSigned(Vector3.Dot(rel, windDir), halfDepth);
                float side = WrapSigned(Vector3.Dot(rel, right), halfWidth);
                float vert = WrapSigned(Vector3.Dot(rel, up), halfHeight);
                streak.Position = center + windDir * along + right * side + up * vert;

                // Лёгкое покачивание, чтобы поток не выглядел линейкой.
                float swayA = Mathf.Sin(_time * _swayRate + streak.Phase) * streak.Sway;
                float swayB = Mathf.Cos(_time * _swayRate * 0.73f + streak.Phase * 1.7f) * streak.Sway * 0.45f;
                Vector3 head = streak.Position + right * swayA + up * swayB;

                float length = (streak.Mote ? _moteLength : baseLength) * streak.LengthMul;
                Vector3 tail = head - windDir * length;

                // Разворот ленты к камере вокруг оси ветра.
                Vector3 view = head - camPos;
                Vector3 sideAxis = Vector3.Cross(windDir, view);
                if (sideAxis.sqrMagnitude < 1e-6f)
                    sideAxis = right;
                else
                    sideAxis.Normalize();

                float width = _width * streak.WidthMul * (streak.Mote ? _moteWidthScale : 1f);
                Vector3 offset = sideAxis * (width * 0.5f);

                float distance = view.magnitude;
                float near = Smooth01((distance - _nearFadeStart) / Mathf.Max(0.01f, _nearFadeEnd - _nearFadeStart));
                float far = 1f - Smooth01((distance - _farFadeStart) / Mathf.Max(0.01f, _farFadeEnd - _farFadeStart));
                float alpha = i < _drawCount ? streak.Alpha * opacity * near * far : 0f;
                var color = new Color32(255, 255, 255, (byte)Mathf.Clamp(alpha * 255f, 0f, 255f));

                Vector3 localOffset = offset;
                Vector3 localHead = head - center;
                Vector3 localTail = tail - center;

                _verts[v + 0] = localTail - localOffset;
                _verts[v + 1] = localTail + localOffset;
                _verts[v + 2] = localHead + localOffset;
                _verts[v + 3] = localHead - localOffset;
                _colors[v + 0] = color;
                _colors[v + 1] = color;
                _colors[v + 2] = color;
                _colors[v + 3] = color;
                v += 4;
            }

            _mesh.SetVertices(_verts, 0, v);
            _mesh.SetColors(_colors, 0, v);

            if (_indicesDirty)
            {
                ApplyIndices();
                _indicesDirty = false;
            }

            // Шар по диагонали поля: коробка повёрнута по ветру, поэтому
            // осевой AABB меньше — иначе меш моргает на углах обзора.
            float radius = Mathf.Sqrt(halfWidth * halfWidth + halfHeight * halfHeight + halfDepth * halfDepth)
                           + _lengthRange.y + 2f;
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (radius * 2f));

            SetRendering(true);
        }

        // ============================================================
        // Построение
        // ============================================================

        private void BuildMaterial()
        {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                Debug.LogWarning("[WindVisualStreaks] Не найден шейдер визуала ветра — визуал выключен.");
                enabled = false;
                return;
            }

            _material = new Material(shader)
            {
                name = "WindStreaks (Runtime)",
                hideFlags = HideFlags.DontSave
            };

            if (_material.HasProperty("_Tint")) _material.SetColor("_Tint", _tint);
            if (_material.HasProperty("_Color")) _material.SetColor("_Color", _tint);
            if (_material.HasProperty("_Opacity")) _material.SetFloat("_Opacity", 1f);
        }

        private void BuildMesh()
        {
            _mesh = new Mesh
            {
                name = "WindStreaks",
                hideFlags = HideFlags.DontSave
            };
            _mesh.MarkDynamic();

            var go = new GameObject("Streaks");
            go.hideFlags = HideFlags.DontSave;
            go.layer = gameObject.layer;
            _meshRoot = go.transform;
            if (Application.isPlaying) DontDestroyOnLoad(go);

            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = _mesh;

            _renderer = go.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            _renderer.allowOcclusionWhenDynamic = false;
            _renderer.enabled = false;
        }

        private void AllocateStreaks()
        {
            int count = Mathf.Max(0, _streakCount);
            _streaks = count > 0 ? new Streak[count] : System.Array.Empty<Streak>();
            _verts = count > 0 ? new Vector3[count * 4] : System.Array.Empty<Vector3>();
            _colors = count > 0 ? new Color32[count * 4] : System.Array.Empty<Color32>();
            _uvs = count > 0 ? new Vector2[count * 4] : System.Array.Empty<Vector2>();
            _tris = count > 0 ? new int[count * 6] : System.Array.Empty<int>();

            for (int i = 0; i < count; i++)
            {
                int v = i * 4;
                _uvs[v + 0] = new Vector2(0f, 0f);
                _uvs[v + 1] = new Vector2(0f, 1f);
                _uvs[v + 2] = new Vector2(1f, 1f);
                _uvs[v + 3] = new Vector2(1f, 0f);

                int t = i * 6;
                _tris[t + 0] = v + 0;
                _tris[t + 1] = v + 1;
                _tris[t + 2] = v + 2;
                _tris[t + 3] = v + 0;
                _tris[t + 4] = v + 2;
                _tris[t + 5] = v + 3;
            }

            if (count > 0)
            {
                _mesh.SetVertices(_verts);
                _mesh.SetColors(_colors);
                _mesh.SetUVs(0, _uvs);
                _mesh.SetTriangles(_tris, 0, false);
            }
        }

        private void SeedStreaks()
        {
            if (_streaks.Length == 0) return;

            var rng = new System.Random(_seed);
            Vector3 dir = ResolveWindDirection();
            BuildBasis(dir, out Vector3 right, out Vector3 up);

            float halfDepth = _boxDepth * 0.5f;
            float halfWidth = _boxWidth * 0.5f;
            float halfHeight = _boxHeight * 0.5f;

            for (int i = 0; i < _streaks.Length; i++)
            {
                _streaks[i] = new Streak
                {
                    Position = dir * Rand(rng, -halfDepth, halfDepth)
                             + right * Rand(rng, -halfWidth, halfWidth)
                             + up * Rand(rng, -halfHeight, halfHeight),
                    SpeedMul = Rand(rng, 0.75f, 1.35f),
                    LengthMul = Rand(rng, 0.6f, 1.4f),
                    WidthMul = Rand(rng, 0.7f, 1.3f),
                    Phase = Rand(rng, 0f, 6.283185f),
                    Sway = Rand(rng, 0.25f, 1f) * _swayAmplitude,
                    Alpha = Rand(rng, 0.55f, 1f),
                    Mote = rng.NextDouble() < _moteFraction
                };
            }
        }

        private void ApplyIndices()
        {
            if (_mesh == null || _tris.Length == 0) return;
            int count = Mathf.Clamp(_drawCount, 0, _streaks.Length);
            if (count > 0)
                _mesh.SetTriangles(_tris, 0, count * 6, 0, false);
            else
                _mesh.SetTriangles(System.Array.Empty<int>(), 0);
        }

        private int ComputeActiveCount()
        {
            int count = Mathf.Clamp(_streakCount, 0, _streaks.Length);
            if (count == 0) return 0;
            if (SettingsManager.ReduceMotion) count = Mathf.Min(count, _reducedMotionCount);
            count = Mathf.RoundToInt(count * QualityScale());
            return Mathf.Clamp(count, 0, _streaks.Length);
        }

        private static float QualityScale()
        {
            int levels = Mathf.Max(1, QualitySettings.names.Length);
            if (levels <= 1) return 1f;
            int level = Mathf.Clamp(SettingsManager.QualityLevel, 0, levels - 1);
            return Mathf.Lerp(0.45f, 1f, level / (float)(levels - 1));
        }

        // ============================================================
        // Городская зона
        // ============================================================

        private void UpdateUrbanDensity(Vector3 camPos, float dt)
        {
            if (!_urbanDampingEnabled)
            {
                _urbanDensity = 1f;
                _urbanTarget = 1f;
                return;
            }

            if (Time.unscaledTime >= _nextUrbanSample)
            {
                _nextUrbanSample = Time.unscaledTime + Mathf.Max(0.1f, _urbanSampleInterval);
                EnsureHouseMarkers();
                SyncHousePositionsIfRebased();

                float radius = Mathf.Max(1f, _urbanRadius);
                float radiusSqr = radius * radius;
                float vertical = Mathf.Max(0.01f, _urbanVerticalWeight);
                float fullWeight = Mathf.Max(0.01f, _urbanFullWeight);
                float weight = 0f;

                int count = _housePositions.Length;
                for (int i = 0; i < count; i++)
                {
                    Vector3 delta = _housePositions[i] - camPos;
                    delta.y *= vertical;
                    float sqr = delta.sqrMagnitude;
                    if (sqr >= radiusSqr) continue;

                    weight += 1f - Mathf.Sqrt(sqr) / radius;
                    if (weight >= fullWeight) break;
                }

                float urban = Smooth01(weight / fullWeight);
                _urbanTarget = Mathf.Lerp(1f, _urbanMinDensity, urban);
            }

            float blend = 1f - Mathf.Exp(-3f * Mathf.Max(0f, dt));
            _urbanDensity = Mathf.Lerp(_urbanDensity, _urbanTarget, blend);
        }

        private void EnsureHouseMarkers()
        {
            bool missing = _houseMarkers.Length == 0 || _houseMarkers[0] == null;
            if (!missing) return;
            if (Time.unscaledTime < _nextHouseRefresh) return;

            _nextHouseRefresh = Time.unscaledTime + 5f;
            _houseMarkers = FindObjectsByType<HouseMarker>(FindObjectsInactive.Exclude);
            _housePositions = new Vector3[_houseMarkers.Length];
            _houseAnchorValid = false;
            for (int i = 0; i < _houseMarkers.Length; i++)
            {
                var m = _houseMarkers[i];
                if (m != null)
                {
                    Vector3 p = m.transform.position;
                    _housePositions[i] = p;
                    if (!_houseAnchorValid)
                    {
                        _houseAnchorRefPos = p;
                        _houseAnchorValid = true;
                    }
                }
            }
        }

        private void SyncHousePositionsIfRebased()
        {
            if (!_houseAnchorValid || _houseMarkers.Length == 0 || _houseMarkers[0] == null) return;
            Vector3 currentAnchor = _houseMarkers[0].transform.position;
            Vector3 delta = currentAnchor - _houseAnchorRefPos;
            if (delta.sqrMagnitude > 0.01f)
            {
                for (int i = 0; i < _housePositions.Length; i++)
                    _housePositions[i] += delta;
                _houseAnchorRefPos = currentAnchor;
            }
        }

        // ============================================================
        // Помощники
        // ============================================================

        private static float Rand(System.Random rng, float min, float max)
            => min + (float)rng.NextDouble() * (max - min);

        private static float Smooth01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private static float WrapSigned(float value, float half)
        {
            if (half <= 0.0001f) return 0f;
            float size = half * 2f;
            return value - size * Mathf.Floor((value + half) / size);
        }

        private static void BuildBasis(Vector3 dir, out Vector3 right, out Vector3 up)
        {
            right = Vector3.Cross(Vector3.up, dir);
            if (right.sqrMagnitude < 1e-6f) right = Vector3.right;
            right.Normalize();
            up = Vector3.Cross(dir, right).normalized;
        }

        private Vector3 ResolveWindDirection()
        {
            WindManager manager = WindManager.Instance;
            if (manager == null) return Vector3.right;

            Vector3 dir = manager.CurrentWindDirection;
            dir.y *= _verticalFactor;
            if (dir.sqrMagnitude < 1e-4f) dir = Vector3.right;
            return dir.normalized;
        }

        private float ResolveWindSpeed()
        {
            WindManager manager = WindManager.Instance;
            return manager != null ? Mathf.Max(0f, manager.CurrentWindSpeed) : 0f;
        }

        private void EnsureRendererLayer(Camera cam)
        {
            if (_renderer == null) return;
            if (ReferenceEquals(_layerCamera, cam)) return;
            _layerCamera = cam;

            int mask = cam.cullingMask;
            int layer = 0;
            if ((mask & 1) == 0)
            {
                layer = -1;
                for (int i = 0; i < 32; i++)
                {
                    if ((mask & (1 << i)) != 0) { layer = i; break; }
                }
                if (layer < 0) layer = 0;
            }

            _renderer.gameObject.layer = layer;
        }

        private Camera ResolveCamera()
        {
            if (_camera != null && _camera.isActiveAndEnabled) return _camera;
            if (Time.unscaledTime < _nextCameraRetry) return null;
            _nextCameraRetry = Time.unscaledTime + 1f;

            // SpringArmCamera выставляет Billboard.ActiveCamera — это камера игрока,
            // в отличие от статичной MainCamera BootstrapScene в сотнях км.
            Transform active = ProjectC.UI.Billboard.ActiveCamera;
            if (active != null)
            {
                Camera cam = active.GetComponent<Camera>();
                if (cam == null) cam = active.GetComponentInChildren<Camera>();
                if (cam != null && cam.isActiveAndEnabled)
                {
                    _camera = cam;
                    return _camera;
                }
            }

            Camera[] cameras = Camera.allCameras;
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera cam = cameras[i];
                if (cam == null || !cam.isActiveAndEnabled || cam.cameraType != CameraType.Game) continue;
                if (cam.targetTexture != null) continue;
                if ((cam.cullingMask & 1) == 0) continue; // поле рисуется на Default-слое
                _camera = cam;
                return _camera;
            }

            _camera = Camera.main;
            return _camera;
        }

        private void SetRendering(bool on)
        {
            if (_renderer == null || _renderer.enabled == on) return;
            _renderer.enabled = on;
        }

        private void OnDrawGizmosSelected()
        {
            if (!_showGizmo) return;

            Vector3 dir = ResolveWindDirection();
            BuildBasis(dir, out _, out Vector3 up);
            Vector3 center = transform.position + up * _verticalOffset;

            Matrix4x4 previous = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(center, Quaternion.LookRotation(dir), Vector3.one);
            Gizmos.color = new Color(0.55f, 0.8f, 1f, 0.6f);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(_boxWidth, _boxHeight, _boxDepth));
            Gizmos.matrix = previous;
        }
    }
}
