// CableWireSparks.cs (T-WIRE01) — простые электрические разряды по проводам
// и тихий треск искр. Компонент добавляется к CableNetwork автоматически:
// RequireComponent, пересборка в Cable Studio и Awake для старых сцен.
// Всё строится в ЛОКАЛЬНОМ пространстве сети, поэтому Floating Origin двигает
// корень вместе с искрами, без хуков. Пул LineRenderer'ов, никаких аллокаций в Update.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectC.World.Wires
{
    [DisallowMultipleComponent]
    [AddComponentMenu("ProjectC/Wires/Cable Wire Sparks")]
    public sealed class CableWireSparks : MonoBehaviour
    {
        private const int MaxPathPoints = 65;
        private const int SampleRate = 44100;

        private static Material _runtimeCore;
        private static Material _runtimeGlow;
        private static AudioClip _sharedSparkClip;

        [Header("Разряды")]
        [Tooltip("Молнии идут только по пролётам, у профиля которых включено «Sparks».")]
        [SerializeField] private bool _sparksEnabled = true;
        [Tooltip("Материалы шейдера ProjectC/StormLightning. Пусто — создаются в рантайме.")]
        [SerializeField] private Material _coreMaterial;
        [SerializeField] private Material _glowMaterial;
        [Range(1, 4)] [SerializeField] private int _maxArcs = 2;
        [Tooltip("Пауза между сериями разрядов, секунды.")]
        [SerializeField] private Vector2 _interval = new Vector2(2.5f, 7f);
        [Tooltip("Длительность одной серии, секунды.")]
        [SerializeField] private Vector2 _lifetime = new Vector2(0.12f, 0.28f);
        [Tooltip("Длина разряда вдоль провода, метры.")]
        [SerializeField] private Vector2 _arcLength = new Vector2(1.5f, 4.5f);
        [Tooltip("Насколько разряд проползает вдоль провода за серию, метры.")]
        [Min(0f)] [SerializeField] private float _travel = 1.2f;
        [Range(2, 6)] [SerializeField] private int _pathLevels = 4;
        [Tooltip("Разброс ломаной от провода, метры.")]
        [Range(0.005f, 0.2f)] [SerializeField] private float _roughness = 0.05f;
        [Range(0.005f, 0.2f)] [SerializeField] private float _coreWidth = 0.025f;
        [Range(0.02f, 0.6f)] [SerializeField] private float _glowWidth = 0.11f;

        [Header("Звук искр")]
        [SerializeField] private bool _soundEnabled = true;
        [Tooltip("Клип по умолчанию синтезируется в рантайме. Можно подменить своим.")]
        [SerializeField] private AudioClip _sparkClip;
        [Range(0f, 0.5f)] [SerializeField] private float _volume = 0.15f;
        [SerializeField] private float _minDistance = 2f;
        [SerializeField] private float _maxDistance = 18f;

        private CableNetwork _network;
        private readonly List<SparkRun> _runs = new List<SparkRun>();

        private ArcVisual[] _arcs;
        private AudioSource _audio;
        private float _nextBurst;
        private float _burstStart;
        private float _burstLife;
        private int _activeArcs;
        private bool _burstActive;

        private struct SparkRun
        {
            public Vector3 From;
            public Vector3 To;
            public Vector3 Control;
            public float Length;
        }

        private sealed class ArcVisual
        {
            public GameObject Root;
            public LineRenderer Core;
            public LineRenderer Glow;
            public Vector3[] Points;
            public int Run;
            public float StartT;
            public float Window;
            public float Slide;
        }

        /// <summary>Сколько пролётов участвует в разрядах (нужно редактору для статистики).</summary>
        public int SparkRunCount => _runs.Count;

        /// <summary>Сборщик назначает общие материалы ассетов.</summary>
        public void Bind(Material core, Material glow)
        {
            if (core != null) _coreMaterial = core;
            if (glow != null) _glowMaterial = glow;
        }

        private void Awake()
        {
            _network = GetComponent<CableNetwork>();
            if (_network == null)
            {
                enabled = false;
                return;
            }

            RebuildRuns();
            if (_runs.Count == 0 || !_sparksEnabled) return;

            EnsureMaterials();
            BuildPool();
            ResetTimer();
        }

        private void OnEnable()
        {
            ResetTimer();
        }

        private void ResetTimer()
        {
            _nextBurst = Time.time + Mathf.Max(0.2f, RandomBetween(_interval));
        }

        private void Update()
        {
            if (!_sparksEnabled || _runs.Count == 0 || _arcs == null || _arcs.Length == 0)
                return;

            if (!_burstActive)
            {
                if (Time.time >= _nextBurst)
                    StartBurst();
                return;
            }

            float progress = (Time.time - _burstStart) / Mathf.Max(_burstLife, 0.01f);
            if (progress >= 1f)
            {
                StopBurst();
                return;
            }

            float alpha = Flicker(progress);
            for (int i = 0; i < _activeArcs; i++)
            {
                ArcVisual arc = _arcs[i];
                RebuildArc(arc, progress);
                SetLineAlpha(arc.Core, alpha);
                SetLineAlpha(arc.Glow, alpha);
            }
        }

        // ============================================================
        // Данные пролётов
        // ============================================================

        private void RebuildRuns()
        {
            _runs.Clear();
            if (_network == null) return;

            Transform root = _network.transform;
            Vector3 down = root.InverseTransformDirection(Vector3.down);
            if (down.sqrMagnitude < 1e-6f) down = Vector3.down;
            down.Normalize();

            for (int i = 0; i < _network.RunCount; i++)
            {
                CableRun run = _network.Runs[i];
                if (run.From < 0 || run.To < 0 ||
                    run.From >= _network.AnchorCount || run.To >= _network.AnchorCount)
                    continue;

                CableProfile profile = _network.GetProfile(run.Kind);
                if (profile == null || !profile.Sparks)
                    continue;

                CableAnchor a = _network.GetAnchor(run.From);
                CableAnchor b = _network.GetAnchor(run.To);
                Vector3 na = a.Normal.sqrMagnitude > 1e-6f ? a.Normal.normalized : Vector3.up;
                Vector3 nb = b.Normal.sqrMagnitude > 1e-6f ? b.Normal.normalized : Vector3.up;

                Vector3 from = a.Position + na * profile.AnchorOffset;
                Vector3 to = b.Position + nb * profile.AnchorOffset;
                float length = Vector3.Distance(from, to);
                if (length < 0.4f) continue;

                float sag = run.Sag > 0f ? run.Sag : length * profile.SagRatio;
                _runs.Add(new SparkRun
                {
                    From = from,
                    To = to,
                    Control = CableCurve.Control(from, to, down, sag),
                    Length = length
                });
            }
        }

        // ============================================================
        // Серия разрядов
        // ============================================================

        private void StartBurst()
        {
            _burstStart = Time.time;
            _burstLife = Mathf.Max(0.05f, RandomBetween(_lifetime));
            _burstActive = true;
            _activeArcs = Random.Range(1, Mathf.Clamp(_maxArcs, 1, _arcs.Length) + 1);

            for (int i = 0; i < _activeArcs; i++)
            {
                ArcVisual arc = _arcs[i];
                int runIndex = Random.Range(0, _runs.Count);
                SparkRun run = _runs[runIndex];

                float arcMeters = Mathf.Max(0.2f, RandomBetween(_arcLength));
                float window = Mathf.Clamp(arcMeters / Mathf.Max(run.Length, 0.1f), 0.02f, 0.9f);

                arc.Run = runIndex;
                arc.Window = window;
                arc.StartT = Random.Range(0.12f, 0.88f);
                float slideMeters = Mathf.Min(_travel, Mathf.Max(0f, run.Length * (1f - window)));
                arc.Slide = (Random.value < 0.5f ? -1f : 1f) * slideMeters / Mathf.Max(run.Length, 0.1f);

                int pointCount = (1 << Mathf.Clamp(_pathLevels, 2, 6)) + 1;
                arc.Core.positionCount = pointCount;
                arc.Glow.positionCount = pointCount;
                arc.Root.SetActive(true);
                RebuildArc(arc, 0f);
            }

            SetAlpha(1f);
            PlaySparkSound(_arcs[0]);
            ResetTimer();
        }

        private static float RandomBetween(Vector2 range)
        {
            float min = Mathf.Min(range.x, range.y);
            float max = Mathf.Max(range.x, range.y);
            return max > min ? Random.Range(min, max) : min;
        }

        private void StopBurst()
        {
            _burstActive = false;
            _activeArcs = 0;
            if (_arcs == null) return;

            for (int i = 0; i < _arcs.Length; i++)
            {
                SetLineAlpha(_arcs[i].Core, 0f);
                SetLineAlpha(_arcs[i].Glow, 0f);
                _arcs[i].Root.SetActive(false);
            }
        }

        private void RebuildArc(ArcVisual arc, float progress)
        {
            SparkRun run = _runs[arc.Run];
            float start = Mathf.Clamp(arc.StartT - arc.Window * 0.5f + arc.Slide * progress,
                0f, Mathf.Max(0f, 1f - arc.Window));
            float end = Mathf.Min(1f, start + arc.Window);

            Vector3 from = CableCurve.Evaluate(run.From, run.Control, run.To, start);
            Vector3 to = CableCurve.Evaluate(run.From, run.Control, run.To, end);
            BuildPath(arc.Points, from, to);
            arc.Core.SetPositions(arc.Points);
            arc.Glow.SetPositions(arc.Points);
        }

        /// <summary>Ломаная с серединным смещением: разряд «дрожит» вокруг провода.</summary>
        private void BuildPath(Vector3[] points, Vector3 from, Vector3 to)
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
                    Vector3 dir = length > 1e-5f ? delta / length : Vector3.forward;

                    Vector3 jitter = Random.onUnitSphere;
                    Vector3 perp = Vector3.Cross(dir, jitter);
                    if (perp.sqrMagnitude < 1e-6f)
                        perp = Vector3.Cross(dir, Vector3.up);
                    perp.Normalize();

                    float offset = Mathf.Min(_roughness, length * 0.35f) * Random.Range(0.35f, 1f);
                    points[i] = (a + b) * 0.5f + perp * offset;
                }

                step = half;
            }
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
                SetLineAlpha(_arcs[i].Core, alpha);
                SetLineAlpha(_arcs[i].Glow, alpha);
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

        // ============================================================
        // Пул линий
        // ============================================================

        private void BuildPool()
        {
            int count = Mathf.Clamp(_maxArcs, 1, 4);
            _arcs = new ArcVisual[count];

            for (int i = 0; i < count; i++)
            {
                var arcGo = new GameObject("SPARK_ARC_" + i);
                arcGo.transform.SetParent(transform, false);
                arcGo.layer = gameObject.layer;

                var visual = new ArcVisual
                {
                    Root = arcGo,
                    Points = new Vector3[MaxPathPoints]
                };
                visual.Core = CreateLine("Core", arcGo.transform, _coreMaterial, _coreWidth);
                visual.Glow = CreateLine("Glow", arcGo.transform, _glowMaterial, _glowWidth);
                _arcs[i] = visual;
                arcGo.SetActive(false);
            }
        }

        private static LineRenderer CreateLine(string lineName, Transform parent, Material material, float width)
        {
            var go = new GameObject(lineName);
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

        // ============================================================
        // Звук
        // ============================================================

        private void PlaySparkSound(ArcVisual arc)
        {
            if (!_soundEnabled) return;

            AudioClip clip = _sparkClip != null ? _sparkClip : GetSharedSparkClip();
            if (clip == null) return;

            if (_audio == null)
                CreateAudioSource();
            if (_audio == null) return;

            SparkRun run = _runs[arc.Run];
            float midT = Mathf.Clamp(arc.StartT, 0f, 1f);
            _audio.transform.localPosition = CableCurve.Evaluate(run.From, run.Control, run.To, midT);
            _audio.pitch = Random.Range(0.9f, 1.15f);
            _audio.PlayOneShot(clip, Random.Range(0.7f, 1f));
        }

        private void CreateAudioSource()
        {
            var go = new GameObject("SPARK_AUDIO");
            go.transform.SetParent(transform, false);
            go.layer = gameObject.layer;

            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = Mathf.Max(0.1f, _minDistance);
            source.maxDistance = Mathf.Max(source.minDistance + 0.1f, _maxDistance);
            source.dopplerLevel = 0f;
            source.spatialize = false;
            source.volume = Mathf.Clamp01(_volume);
            _audio = source;
        }

        private static AudioClip GetSharedSparkClip()
        {
            if (_sharedSparkClip != null) return _sharedSparkClip;
            _sharedSparkClip = SynthesizeSparkClip();
            return _sharedSparkClip;
        }

        /// <summary>Тихий треск: несколько высокочастотных щелчков и короткое шипение.</summary>
        private static AudioClip SynthesizeSparkClip()
        {
            const float seconds = 0.55f;
            int length = Mathf.RoundToInt(SampleRate * seconds);
            var data = new float[length];
            var rng = new System.Random(90210);

            // Основа — едва слышное шипение под щелчками.
            float previous = 0f;
            for (int i = 0; i < length; i++)
            {
                float noise = (float)rng.NextDouble() * 2f - 1f;
                previous = noise - previous * 0.92f;
                data[i] += previous * 0.03f;
            }

            int bursts = 5;
            for (int b = 0; b < bursts; b++)
            {
                int start = rng.Next(SampleRate / 40, Mathf.Max(SampleRate / 40 + 1, length - SampleRate / 12));
                int burstLength = rng.Next(SampleRate / 200, SampleRate / 45);
                float amp = Mathf.Lerp(0.35f, 0.9f, (float)rng.NextDouble());

                float hp = 0f;
                for (int i = 0; i < burstLength && start + i < length; i++)
                {
                    float env = 1f - i / (float)burstLength;
                    env *= env;
                    float noise = (float)rng.NextDouble() * 2f - 1f;
                    hp = noise - hp * 0.85f;
                    data[start + i] += hp * env * amp * 0.5f;
                }

                // Звонкий «тик» после щелчка.
                float frequency = Mathf.Lerp(3200f, 7200f, (float)rng.NextDouble());
                int ringLength = rng.Next(SampleRate / 60, SampleRate / 25);
                for (int i = 0; i < ringLength && start + i < length; i++)
                {
                    float env = Mathf.Exp(-i / (SampleRate * 0.012f));
                    data[start + i] += Mathf.Sin(2f * Mathf.PI * frequency * i / SampleRate) * env * amp * 0.08f;
                }
            }

            float peak = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)length;
                float fade = Mathf.Clamp01(t / 0.02f) * Mathf.Clamp01((1f - t) / 0.22f);
                data[i] *= fade;
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }

            float gain = peak > 1e-5f ? 0.6f / peak : 0f;
            for (int i = 0; i < length; i++)
                data[i] *= gain;

            AudioClip clip = AudioClip.Create("WireSparks_RT", length, 1, SampleRate, false);
            if (clip == null) return null;

            clip.SetData(data, 0);
            return clip;
        }

        // ============================================================
        // Материалы
        // ============================================================

        private void EnsureMaterials()
        {
            if (_coreMaterial != null && _glowMaterial != null) return;
            if (_runtimeCore == null || _runtimeGlow == null)
                CreateRuntimeMaterials();

            if (_coreMaterial == null) _coreMaterial = _runtimeCore;
            if (_glowMaterial == null) _glowMaterial = _runtimeGlow;
        }

        private static void CreateRuntimeMaterials()
        {
            Shader shader = Shader.Find("ProjectC/StormLightning");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                return;

            _runtimeCore = new Material(shader)
            {
                name = "WireSparkCore_RT",
                hideFlags = HideFlags.DontSave
            };
            if (_runtimeCore.HasProperty("_Tint"))
                _runtimeCore.SetColor("_Tint", new Color(3.4f, 4.4f, 6.2f, 1f));
            if (_runtimeCore.HasProperty("_Intensity"))
                _runtimeCore.SetFloat("_Intensity", 1.1f);
            if (_runtimeCore.HasProperty("_Softness"))
                _runtimeCore.SetFloat("_Softness", 0.25f);

            _runtimeGlow = new Material(shader)
            {
                name = "WireSparkGlow_RT",
                hideFlags = HideFlags.DontSave
            };
            if (_runtimeGlow.HasProperty("_Tint"))
                _runtimeGlow.SetColor("_Tint", new Color(0.35f, 0.7f, 1.9f, 1f));
            if (_runtimeGlow.HasProperty("_Intensity"))
                _runtimeGlow.SetFloat("_Intensity", 0.7f);
            if (_runtimeGlow.HasProperty("_Softness"))
                _runtimeGlow.SetFloat("_Softness", 0.4f);
        }
    }
}
