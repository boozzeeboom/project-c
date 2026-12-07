// StormLightningVfx.cs — T-CLOUD60 procedural storm lightning
// Subscribes to StormCellDirector.OnLightningStruck and draws jagged bolts with
// LineRenderers (core + glow + branches) plus a short point-light flash.
// The old VFX Graph asset (LightningBolt.vfx) is a generic burst template and is
// disabled at runtime; this path needs no authored graph and works in builds.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.VFX;

namespace ProjectC.World.Clouds
{
    /// <summary>
    /// Слой 2 архитектуры штормов: событие «молния» → процедурные болты, ветки и
    /// вспышка света. Визуал облака подсвечивается самим StormCellDirector через
    /// глобальные параметры шейдера, поэтому здесь только геометрия и свет.
    /// </summary>
    public class StormLightningVfx : MonoBehaviour
    {
        [Header("Director")]
        [Tooltip("Источник событий. Если null — берётся StormCellDirector.Instance.")]
        public StormCellDirector Director;

        [Header("Bolt")]
        [Tooltip("Ширина яркого ядра (м).")]
        [Range(0.5f, 120f)] public float CoreWidth = 35f;
        [Tooltip("Ширина свечения вокруг болта (м).")]
        [Range(2f, 600f)] public float GlowWidth = 190f;
        [Tooltip("Дополнительные ветки от главного канала (макс. 4).")]
        [Range(0, 4)] public int MaxBranches = 3;
        [Tooltip("Глубина дробления канала. 5 ≈ 33 точки.")]
        [Range(2, 7)] public int PathLevels = 5;
        [Tooltip("Хаотичность канала (0.03=почти ровный, 0.2=сильно рваный).")]
        [Range(0.02f, 0.25f)] public float PathRoughness = 0.075f;
        [Tooltip("Время жизни болта (сек).")]
        [Range(0.08f, 0.8f)] public float BoltLifetime = 0.3f;

        [Header("Flash Light")]
        [Tooltip("Создавать точечный свет в точке удара.")]
        public bool SpawnFlashLight = true;
        [Range(0f, 60f)] public float FlashLightIntensity = 16f;
        [Range(100f, 8000f)] public float FlashLightRange = 3200f;
        public Color FlashLightColor = new Color(0.72f, 0.8f, 1f, 1f);

        [Header("Materials (optional)")]
        [Tooltip("Если пусто — runtime-материал из Resources/Clouds/StormLightning.shader.")]
        public Material CoreMaterial;
        [Tooltip("Если пусто — runtime-материал из Resources/Clouds/StormLightning.shader.")]
        public Material GlowMaterial;

        private bool _subscribed;

        private void Awake()
        {
            DisableLegacyVfxGraph();

            if (CoreMaterial == null || GlowMaterial == null)
                CreateFallbackMaterials();
        }

        private void OnEnable()
        {
            DisableLegacyVfxGraph();
            TrySubscribe();
        }

        private void Start()
        {
            DisableLegacyVfxGraph();
            TrySubscribe();
        }

        private void OnDisable()
        {
            if (Director != null && _subscribed)
                Director.OnLightningStruck -= HandleLightning;
            _subscribed = false;
        }

        private void TrySubscribe()
        {
            if (_subscribed) return;
            if (Director == null) Director = StormCellDirector.Instance;
            if (Director == null) return;

            Director.OnLightningStruck += HandleLightning;
            _subscribed = true;
        }

        private void DisableLegacyVfxGraph()
        {
            // В BootstrapScene на StormDirector висит VisualEffect с шаблоном
            // Simple Burst: он не нужен и без Stop() может проиграть случайные квады.
            var effects = GetComponents<VisualEffect>();
            for (int i = 0; i < effects.Length; i++)
            {
                if (effects[i] == null) continue;
                effects[i].Stop();
                effects[i].enabled = false;
            }
        }

        private void HandleLightning(StormStrike strike)
        {
            var boltObjects = new List<GameObject>(8);
            var boltLines = new List<LineRenderer>(8);

            Vector3 mainDir = strike.StrikeEnd - strike.StrikeOrigin;
            float mainLength = Mathf.Max(mainDir.magnitude, 1f);
            int seed = Random.Range(int.MinValue, int.MaxValue);
            var rng = new System.Random(seed);

            Vector3[] mainPath = BuildPath(strike.StrikeOrigin, strike.StrikeEnd,
                PathLevels, PathRoughness, rng, 0.45f);

            float intensity01 = Mathf.Clamp01(strike.Intensity);
            float coreScale = Mathf.Lerp(0.75f, 1.15f, intensity01);
            float glowScale = Mathf.Lerp(0.8f, 1.25f, intensity01);

            AddLine("StormBoltCore", mainPath, CoreMaterial, CoreWidth * coreScale, boltObjects, boltLines);
            AddLine("StormBoltGlow", mainPath, GlowMaterial, GlowWidth * glowScale, boltObjects, boltLines);

            Vector3 mainNormal = mainDir / mainLength;
            int branches = Mathf.Clamp(MaxBranches, 0, 4);
            for (int b = 0; b < branches; b++)
            {
                float startT = Mathf.Lerp(0.28f, 0.78f, (float)rng.NextDouble());
                Vector3 branchStart = SamplePath(mainPath, startT);

                Vector3 randPerp = new Vector3(
                    (float)rng.NextDouble() * 2f - 1f,
                    (float)rng.NextDouble() * 2f - 1f,
                    (float)rng.NextDouble() * 2f - 1f);
                randPerp = Vector3.Cross(mainNormal, randPerp);
                if (randPerp.sqrMagnitude < 1e-4f) randPerp = Vector3.Cross(mainNormal, Vector3.up);
                randPerp.Normalize();

                Vector3 branchDir = (mainNormal + randPerp * Mathf.Lerp(0.45f, 1.0f, (float)rng.NextDouble())).normalized;
                float branchLength = mainLength * Mathf.Lerp(0.16f, 0.34f, (float)rng.NextDouble());
                Vector3 branchEnd = branchStart + branchDir * branchLength;

                Vector3[] branchPath = BuildPath(branchStart, branchEnd,
                    Mathf.Max(2, PathLevels - 1), PathRoughness * 1.15f, rng, 0.2f);
                float branchWidth = Mathf.Lerp(0.35f, 0.6f, (float)rng.NextDouble());
                AddLine("StormBoltBranch", branchPath, GlowMaterial,
                    GlowWidth * 0.45f * branchWidth, boltObjects, boltLines);
                AddLine("StormBoltBranchCore", branchPath, CoreMaterial,
                    CoreWidth * 0.5f * branchWidth, boltObjects, boltLines);
            }

            StartCoroutine(AnimateBolt(boltObjects, boltLines));

            if (SpawnFlashLight)
                SpawnLight(strike.StrikeEnd);
        }

        private void AddLine(string name, Vector3[] points, Material material, float width,
            List<GameObject> objects, List<LineRenderer> lines)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.layer = gameObject.layer;

            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = points.Length;
            lr.SetPositions(points);
            lr.sharedMaterial = material;
            lr.widthMultiplier = width;
            lr.numCapVertices = 0;
            lr.numCornerVertices = 0;
            lr.alignment = LineAlignment.View;
            lr.textureMode = LineTextureMode.Stretch;
            lr.generateLightingData = false;
            lr.receiveShadows = false;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.startColor = Color.white;
            lr.endColor = Color.white;

            objects.Add(go);
            lines.Add(lr);
        }

        private IEnumerator AnimateBolt(List<GameObject> objects, List<LineRenderer> lines)
        {
            float t = 0f;
            float life = Mathf.Max(BoltLifetime, 0.08f);
            while (t < life)
            {
                float alpha;
                if (t < 0.045f) alpha = 1f;
                else if (t < 0.075f) alpha = 0.12f;
                else if (t < 0.115f) alpha = 0.95f;
                else alpha = Mathf.Lerp(0.9f, 0f, (t - 0.115f) / Mathf.Max(life - 0.115f, 0.01f));

                SetLineAlpha(lines, alpha);
                t += Time.deltaTime;
                yield return null;
            }

            for (int i = 0; i < objects.Count; i++)
                if (objects[i] != null) Destroy(objects[i]);
        }

        private static void SetLineAlpha(List<LineRenderer> lines, float alpha)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                var lr = lines[i];
                if (lr == null) continue;
                var c = lr.startColor;
                c.a = alpha;
                lr.startColor = c;
                lr.endColor = c;
            }
        }

        private void SpawnLight(Vector3 position)
        {
            var go = new GameObject("StormFlashLight");
            go.transform.SetParent(null, false);
            go.transform.position = position + Vector3.up * 150f;

            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = FlashLightColor;
            light.intensity = FlashLightIntensity;
            light.range = FlashLightRange;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.Auto;

            StartCoroutine(AnimateLight(light, go));
        }

        private IEnumerator AnimateLight(Light light, GameObject go)
        {
            float baseIntensity = Mathf.Max(light.intensity, 0f);
            float t = 0f;
            const float life = 0.28f;
            while (t < life && light != null)
            {
                float k;
                if (t < 0.05f) k = 1f;
                else if (t < 0.08f) k = 0.1f;
                else if (t < 0.12f) k = 0.8f;
                else k = Mathf.Lerp(0.7f, 0f, (t - 0.12f) / 0.16f);
                light.intensity = baseIntensity * k;
                t += Time.deltaTime;
                yield return null;
            }
            if (go != null) Destroy(go);
        }

        private static Vector3[] BuildPath(Vector3 start, Vector3 end, int levels,
            float roughness, System.Random rng, float endTaper)
        {
            var points = new List<Vector3> { start, end };
            for (int level = 0; level < levels; level++)
            {
                var next = new List<Vector3>(points.Count * 2);
                for (int i = 0; i < points.Count - 1; i++)
                {
                    Vector3 p0 = points[i];
                    Vector3 p1 = points[i + 1];
                    next.Add(p0);

                    float t = (i + 0.5f) / Mathf.Max(points.Count - 1, 1);
                    float taper = Mathf.Lerp(endTaper, 1f, Mathf.Sin(t * Mathf.PI));

                    Vector3 delta = p1 - p0;
                    float len = delta.magnitude;
                    Vector3 normal = len > 1e-4f ? delta / len : Vector3.up;
                    Vector3 random = new Vector3(
                        (float)rng.NextDouble() * 2f - 1f,
                        (float)rng.NextDouble() * 2f - 1f,
                        (float)rng.NextDouble() * 2f - 1f);
                    Vector3 perp = Vector3.Cross(normal, random);
                    if (perp.sqrMagnitude < 1e-4f) perp = Vector3.Cross(normal, Vector3.up);
                    perp.Normalize();

                    float offset = ((float)rng.NextDouble() * 2f - 1f) * len * roughness * taper;
                    next.Add((p0 + p1) * 0.5f + perp * offset);
                }
                next.Add(points[points.Count - 1]);
                points = next;
            }
            return points.ToArray();
        }

        private static Vector3 SamplePath(Vector3[] points, float t)
        {
            if (points == null || points.Length == 0) return Vector3.zero;
            if (points.Length == 1) return points[0];
            float scaled = Mathf.Clamp01(t) * (points.Length - 1);
            int index = Mathf.Clamp(Mathf.FloorToInt(scaled), 0, points.Length - 2);
            return Vector3.Lerp(points[index], points[index + 1], scaled - index);
        }

        private void CreateFallbackMaterials()
        {
            var shader = Resources.Load<Shader>("Clouds/StormLightning");
            if (shader == null) shader = Shader.Find("ProjectC/StormLightning");
            if (shader == null)
            {
                Debug.LogWarning("[StormLightningVfx] Shader ProjectC/StormLightning not found. Lightning will use URP Unlit fallback.");
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            if (shader == null) return;

            if (CoreMaterial == null)
            {
                CoreMaterial = new Material(shader) { name = "StormLightningCore_RT", hideFlags = HideFlags.DontSave };
                if (CoreMaterial.HasProperty("_Tint")) CoreMaterial.SetColor("_Tint", new Color(4.5f, 5.8f, 10f, 1f));
                if (CoreMaterial.HasProperty("_Intensity")) CoreMaterial.SetFloat("_Intensity", 1f);
            }
            if (GlowMaterial == null)
            {
                GlowMaterial = new Material(shader) { name = "StormLightningGlow_RT", hideFlags = HideFlags.DontSave };
                if (GlowMaterial.HasProperty("_Tint")) GlowMaterial.SetColor("_Tint", new Color(0.55f, 0.75f, 2.2f, 1f));
                if (GlowMaterial.HasProperty("_Intensity")) GlowMaterial.SetFloat("_Intensity", 1f);
            }
        }
    }
}
