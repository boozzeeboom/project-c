// WindTurbineLightningVfx.cs (T-WINDMILL01) — короткие электрические разряды
// на корпусе ветряка. Самый дешёвый вариант: пул LineRenderer (ядро + свечение),
// процедурная ломаная и одна общая вспышка Light без теней. Никакого VFX Graph
// и никаких аллокаций в Update.

using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectC.World.WindTurbine
{
    [DisallowMultipleComponent]
    public sealed class WindTurbineLightningVfx : MonoBehaviour
    {
        [Serializable]
        public struct ArcPair
        {
            public Vector3 from;
            public Vector3 to;
        }

        private const int MaxPathPoints = 65;

        [Header("Материалы (ProjectC/StormLightning)")]
        [SerializeField] private Material _coreMaterial;
        [SerializeField] private Material _glowMaterial;

        [Header("Дуги")]
        [Tooltip("Точки в локальном пространстве префаба. Пусто — используется набор по умолчанию.")]
        [SerializeField] private ArcPair[] _pairs = new ArcPair[0];
        [Range(1, 4)] [SerializeField] private int _maxArcs = 3;
        [Tooltip("Интервал между сериями разрядов, секунды.")]
        [SerializeField] private Vector2 _interval = new Vector2(4f, 11f);
        [Tooltip("Длительность одной серии, секунды.")]
        [SerializeField] private Vector2 _lifetime = new Vector2(0.10f, 0.22f);
        [Range(2, 6)] [SerializeField] private int _pathLevels = 4;
        [Range(0.02f, 0.30f)] [SerializeField] private float _roughness = 0.14f;
        [Range(0.01f, 0.20f)] [SerializeField] private float _coreWidth = 0.055f;
        [Range(0.05f, 0.80f)] [SerializeField] private float _glowWidth = 0.34f;

        [Header("Вспышка")]
        [SerializeField] private bool _flashLight = true;
        [Range(0f, 30f)] [SerializeField] private float _flashIntensity = 7f;
        [Range(2f, 40f)] [SerializeField] private float _flashRange = 16f;
        [SerializeField] private Color _flashColor = new Color(0.55f, 0.72f, 1f, 1f);

        private sealed class ArcVisual
        {
            public GameObject root;
            public LineRenderer core;
            public LineRenderer glow;
            public Vector3[] points;
        }

        private ArcVisual[] _arcs;
        private Light _flash;
        private float _nextBurst;
        private float _burstStart;
        private float _burstLife;
        private bool _active;
        private int _lastPair = -1;

        private void Awake()
        {
            if (_pairs == null || _pairs.Length == 0)
                _pairs = DefaultPairs();

            EnsureMaterials();
            BuildPool();

            _nextBurst = Time.time + UnityEngine.Random.Range(_interval.x, _interval.y);
        }

        private void OnEnable()
        {
            _nextBurst = Time.time + UnityEngine.Random.Range(_interval.x, _interval.y);
        }

        private void Update()
        {
            if (_active)
            {
                float t = (Time.time - _burstStart) / Mathf.Max(_burstLife, 0.01f);
                if (t >= 1f)
                {
                    StopBurst();
                }
                else
                {
                    float alpha = Flicker(t);
                    SetAlpha(alpha);
                    if (_flash != null)
                        _flash.intensity = _flashIntensity * alpha;
                }
            }

            if (!_active && Time.time >= _nextBurst)
                StartBurst();
        }

        private void StartBurst()
        {
            if (_arcs == null || _arcs.Length == 0) return;

            int count = Mathf.Clamp(UnityEngine.Random.Range(1, _maxArcs + 1), 1, _arcs.Length);
            _burstLife = UnityEngine.Random.Range(_lifetime.x, _lifetime.y);
            _burstStart = Time.time;
            _active = true;

            Vector3 flashPoint = Vector3.zero;
            for (int i = 0; i < _arcs.Length; i++)
            {
                ArcVisual arc = _arcs[i];
                bool on = i < count;
                arc.root.SetActive(on);
                if (!on) continue;

                ArcPair pair = PickPair();
                int pointCount = BuildPath(arc.points, pair.from, pair.to);
                arc.core.positionCount = pointCount;
                arc.glow.positionCount = pointCount;
                arc.core.SetPositions(arc.points);
                arc.glow.SetPositions(arc.points);
                flashPoint += (pair.from + pair.to) * 0.5f;
            }

            if (_flash != null)
            {
                _flash.transform.localPosition = flashPoint / Mathf.Max(1, count);
                _flash.enabled = _flashLight;
                _flash.intensity = _flashIntensity;
            }

            SetAlpha(1f);
            _nextBurst = Time.time + UnityEngine.Random.Range(_interval.x, _interval.y);
        }

        private void StopBurst()
        {
            _active = false;
            SetAlpha(0f);
            if (_flash != null)
            {
                _flash.intensity = 0f;
                _flash.enabled = false;
            }
            if (_arcs != null)
            {
                for (int i = 0; i < _arcs.Length; i++)
                    _arcs[i].root.SetActive(false);
            }
        }

        private ArcPair PickPair()
        {
            int index = UnityEngine.Random.Range(0, _pairs.Length);
            if (_pairs.Length > 1 && index == _lastPair)
                index = (index + 1) % _pairs.Length;
            _lastPair = index;
            return _pairs[index];
        }

        /// <summary>Ломаная с серединным смещением: 17–33 точки, без аллокаций.</summary>
        private int BuildPath(Vector3[] points, Vector3 from, Vector3 to)
        {
            int segments = 1 << Mathf.Clamp(_pathLevels, 2, 6);
            points[0] = from;
            points[segments] = to;

            int step = segments;
            while (step > 1)
            {
                int half = step >> 1;
                for (int i = half; i < segments; i += step)
                {
                    Vector3 a = points[i - half];
                    Vector3 b = points[i + half];
                    Vector3 delta = b - a;
                    float length = delta.magnitude;
                    Vector3 normal = length > 0.0001f ? delta / length : Vector3.up;
                    Vector3 jitter = UnityEngine.Random.onUnitSphere;
                    Vector3 perp = Vector3.Cross(normal, jitter);
                    if (perp.sqrMagnitude < 0.0001f)
                        perp = Vector3.Cross(normal, Vector3.up);
                    perp.Normalize();

                    float offset = length * _roughness *
                                   UnityEngine.Random.Range(0.35f, 1.0f);
                    points[i] = (a + b) * 0.5f + perp * offset;
                }
                step = half;
            }

            return segments + 1;
        }

        private static float Flicker(float t)
        {
            // Короткий двойной разряд: вспышка, провал, второй импульс, затухание.
            if (t < 0.10f) return 1f;
            if (t < 0.16f) return 0.10f;
            if (t < 0.26f) return 0.90f;
            return Mathf.Lerp(0.85f, 0f, (t - 0.26f) / 0.74f);
        }

        private void SetAlpha(float alpha)
        {
            if (_arcs == null) return;
            for (int i = 0; i < _arcs.Length; i++)
            {
                SetLineAlpha(_arcs[i].core, alpha);
                SetLineAlpha(_arcs[i].glow, alpha);
            }
        }

        private static void SetLineAlpha(LineRenderer line, float alpha)
        {
            if (line == null) return;
            Color color = line.startColor;
            color.a = alpha;
            line.startColor = color;
            line.endColor = color;
        }

        private void BuildPool()
        {
            int count = Mathf.Clamp(_maxArcs, 1, 4);
            _arcs = new ArcVisual[count];
            for (int i = 0; i < count; i++)
            {
                var arcGo = new GameObject("Arc_" + i);
                arcGo.transform.SetParent(transform, false);
                arcGo.layer = gameObject.layer;

                var visual = new ArcVisual
                {
                    root = arcGo,
                    points = new Vector3[MaxPathPoints]
                };
                visual.core = CreateLine("Core", arcGo.transform, _coreMaterial, _coreWidth);
                visual.glow = CreateLine("Glow", arcGo.transform, _glowMaterial, _glowWidth);
                _arcs[i] = visual;
                arcGo.SetActive(false);
            }

            if (_flashLight)
            {
                var lightGo = new GameObject("Flash");
                lightGo.transform.SetParent(transform, false);
                _flash = lightGo.AddComponent<Light>();
                _flash.type = LightType.Point;
                _flash.color = _flashColor;
                _flash.range = _flashRange;
                _flash.intensity = 0f;
                _flash.shadows = LightShadows.None;
                _flash.renderMode = LightRenderMode.Auto;
                _flash.enabled = false;
            }
        }

        private static LineRenderer CreateLine(string name, Transform parent, Material material, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;

            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.sharedMaterial = material;
            line.widthMultiplier = width;
            line.numCapVertices = 0;
            line.numCornerVertices = 2;
            line.alignment = LineAlignment.View;
            line.textureMode = LineTextureMode.Stretch;
            line.generateLightingData = false;
            line.receiveShadows = false;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.startColor = Color.white;
            line.endColor = Color.white;
            return line;
        }

        private void EnsureMaterials()
        {
            if (_coreMaterial != null && _glowMaterial != null) return;

            Shader shader = Shader.Find("ProjectC/StormLightning");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                Debug.LogWarning("[WindTurbineLightningVfx] Не найден шейдер разрядов.");
                return;
            }

            if (_coreMaterial == null)
            {
                _coreMaterial = new Material(shader) { name = "WindLightningCore_RT", hideFlags = HideFlags.DontSave };
                if (_coreMaterial.HasProperty("_Tint"))
                    _coreMaterial.SetColor("_Tint", new Color(4.0f, 5.2f, 8.0f, 1f));
                if (_coreMaterial.HasProperty("_Intensity"))
                    _coreMaterial.SetFloat("_Intensity", 1.2f);
            }

            if (_glowMaterial == null)
            {
                _glowMaterial = new Material(shader) { name = "WindLightningGlow_RT", hideFlags = HideFlags.DontSave };
                if (_glowMaterial.HasProperty("_Tint"))
                    _glowMaterial.SetColor("_Tint", new Color(0.45f, 0.75f, 2.0f, 1f));
                if (_glowMaterial.HasProperty("_Intensity"))
                    _glowMaterial.SetFloat("_Intensity", 0.9f);
            }
        }

        [ContextMenu("Заполнить точки разрядов")]
        public void ApplyDefaultAnchors()
        {
            _pairs = DefaultPairs();
        }

        public int AnchorCount => _pairs != null ? _pairs.Length : 0;

        /// <summary>Сборщик префаба наполняет материалы явно.</summary>
        public void Bind(Material core, Material glow)
        {
            _coreMaterial = core;
            _glowMaterial = glow;
        }

        private static ArcPair[] DefaultPairs()
        {
            return new[]
            {
                // Трансформатор: разряды между изоляторами.
                Pair(6.25f, 4.65f, -3.95f, 7.75f, 4.65f, -3.95f),
                Pair(6.25f, 4.65f, -4.85f, 7.75f, 4.65f, -4.85f),
                Pair(6.25f, 4.65f, -3.95f, 6.25f, 4.65f, -4.85f),
                Pair(7.75f, 4.65f, -3.95f, 7.75f, 4.65f, -4.85f),
                // Поворотное кольцо: короткие дуги над зубьями.
                Pair(3.25f, 24.78f, 3.25f, 0f, 24.78f, 4.60f),
                Pair(0f, 24.78f, 4.60f, -3.25f, 24.78f, 3.25f),
                Pair(-3.25f, 24.78f, 3.25f, -4.60f, 24.78f, 0f),
                Pair(-4.60f, 24.78f, 0f, -3.25f, 24.78f, -3.25f),
                Pair(3.25f, 24.78f, -3.25f, 4.60f, 24.78f, 0f),
                // Подшипник: дуги перед фланцем, чтобы не уходить внутрь.
                Pair(0f, 28.15f, 6.15f, 0f, 25.05f, 6.15f),
                Pair(1.55f, 26.60f, 6.15f, -1.55f, 26.60f, 6.15f),
                // Генераторный барабан: дуги по передней боковой поверхности.
                Pair(4.45f, 3.40f, -6.15f, 6.85f, 3.40f, -6.15f),
                Pair(4.95f, 4.35f, -6.15f, 5.65f, 2.45f, -6.15f),
                // Кабельный канал к трансформатору.
                Pair(4.30f, 0.90f, -4.40f, 6.90f, 0.90f, -4.40f),
                // Выхлопные трубы на капоте.
                Pair(1.35f, 29.20f, -1.60f, -1.35f, 29.20f, -1.60f),
                Pair(1.35f, 30.35f, -1.30f, 1.35f, 28.20f, -1.30f)
            };
        }

        private static ArcPair Pair(float ax, float ay, float az, float bx, float by, float bz)
        {
            return new ArcPair
            {
                from = new Vector3(ax, ay, az),
                to = new Vector3(bx, by, bz)
            };
        }
    }
}

