using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectC.World.VoxelMine
{
    // T-VOX35b: локальные VFX разрушения блока шахты.
    // Набор: пыль (billboard), осколки (mesh-кубики), засасываемый в игрока
    // уменьшающийся куб-блок + искры вдоль траектории. Всё пулится и не аллоцирует
    // материалы на каждое разрушение; сеть/VFX не синхронизируются (локальная косметика).
    public sealed class VoxelMineBlockFx : MonoBehaviour
    {
        private const int MaxShrinkCubes = 24;
        private const int MaxBurstsPerFrame = 16;
        private const float MaxFxDistance = 28f;
        private const float ShrinkDuration = 0.28f;

        private sealed class ShrinkCube
        {
            public Transform Tr;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public bool Active;
            public Vector3 StartPos;
            public Transform Attractor;
            public float Elapsed;
            public float Duration;
            public float SpinSpeed;
            public Vector3 SpinAxis;
            public float NextSparkTime;
            public Color SparkColor;
        }

        private Func<VoxelBlockId, Material> _materialFor;
        private Func<VoxelBlockId, Color> _colorFor;

        private Mesh _cubeMesh;
        private Texture2D _softTexture;
        private Material _particleMaterial;
        private Material _debrisMaterial;
        private ParticleSystem _dust;
        private ParticleSystem _debris;
        private ParticleSystem _sparks;
        private readonly List<ShrinkCube> _pool = new List<ShrinkCube>();
        private readonly Dictionary<VoxelShape, Mesh> _shapeMeshes = new Dictionary<VoxelShape, Mesh>();
        private int _budgetFrame = -1;
        private int _burstsThisFrame;
        private bool _initialized;

        public void Init(Func<VoxelBlockId, Material> materialFor, Func<VoxelBlockId, Color> colorFor)
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;
            _materialFor = materialFor;
            _colorFor = colorFor;
            BuildSharedAssets();
        }

        private void BuildSharedAssets()
        {
            GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _cubeMesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temp);

            _softTexture = CreateSoftTexture(32);
            _particleMaterial = CreateParticleMaterial(_softTexture, false);
            _debrisMaterial = CreateParticleMaterial(null, false);

            _dust = CreateParticleSystem("Dust", _particleMaterial, false, true);
            _debris = CreateParticleSystem("Debris", _debrisMaterial, true, false);
            _sparks = CreateParticleSystem("Sparks", _particleMaterial, false, true);
            ParticleSystem.MainModule debrisMain = _debris.main;
            debrisMain.gravityModifier = 1.1f;
        }

        // Вызвать при разрушении блока (копка/обвал): куб сжимается и улетает в игрока,
        // плюс пыль и осколки в точке клетки.
        public void PlayBreak(Vector3 cellCenterWorld, VoxelBlockId block, Transform attractor, VoxelShape shape = VoxelShape.Full)
        {
            if (!_initialized)
            {
                return;
            }

            if (attractor != null && Vector3.Distance(attractor.position, cellCenterWorld) > MaxFxDistance)
            {
                return;
            }

            Color color = ResolveColor(block);
            if (_budgetFrame != Time.frameCount)
            {
                _budgetFrame = Time.frameCount;
                _burstsThisFrame = 0;
            }

            if (_burstsThisFrame < MaxBurstsPerFrame)
            {
                _burstsThisFrame++;
                EmitBreakParticles(cellCenterWorld, color, block);
            }

            SpawnShrinkCube(cellCenterWorld, block, color, attractor, shape);
        }

        // Мелкие щепки/пыль в точке удара при прохождении четвертей прогресса копки.
        public void PlayMineHit(Vector3 hitPointWorld, Vector3 hitNormalWorld, VoxelBlockId block)
        {
            if (!_initialized)
            {
                return;
            }

            Color color = ResolveColor(block);
            Color dust = MakeDustColor(color);
            Vector3 normal = hitNormalWorld.sqrMagnitude > 0.001f ? hitNormalWorld.normalized : Vector3.up;
            int dustCount = block == VoxelBlockId.SupportBeam ? 1 : 2;

            for (int i = 0; i < 3; i++)
            {
                Vector3 spread = UnityEngine.Random.onUnitSphere * 0.55f;
                Vector3 vel = (normal * 1.1f + spread) * UnityEngine.Random.Range(0.7f, 1.7f);
                EmitDebris(hitPointWorld + normal * 0.06f, vel, color, UnityEngine.Random.Range(0.035f, 0.075f), UnityEngine.Random.Range(0.25f, 0.4f));
            }

            for (int i = 0; i < dustCount; i++)
            {
                Vector3 vel = (normal * 0.35f + UnityEngine.Random.insideUnitSphere * 0.25f);
                EmitDust(hitPointWorld + normal * 0.08f, vel, dust, UnityEngine.Random.Range(0.10f, 0.18f), 0.3f);
            }

            // T-VOX32: руды дают искры по типу блока (кристалл/антигравий/золото — ярче).
            if (VoxelBlockRules.IsOre(block))
            {
                bool luminous = block == VoxelBlockId.CrystalOre
                    || block == VoxelBlockId.AntigravOre
                    || block == VoxelBlockId.GoldOre;
                int sparkCount = luminous ? 3 : 1;
                Color sparkColor = Color.Lerp(color, Color.white, 0.5f);
                sparkColor.a = 1f;
                for (int i = 0; i < sparkCount; i++)
                {
                    Vector3 sv = normal * 1.4f + UnityEngine.Random.onUnitSphere * 0.8f;
                    EmitSpark(hitPointWorld + normal * 0.06f, sv, sparkColor);
                }
            }
        }

        private void EmitBreakParticles(Vector3 center, Color blockColor, VoxelBlockId block)
        {
            Color dust = MakeDustColor(blockColor);
            // T-VOX32: профиль частиц по типу блока.
            int debrisCount = 10;
            int dustCount = 6;
            int sparkCount = 0;
            float debrisScale = 1f;
            if (block == VoxelBlockId.SupportBeam)
            {
                // Деревянная балка: лёгкие щепки, мало пыли, без искр.
                debrisCount = 6;
                dustCount = 2;
                debrisScale = 1.25f;
            }
            else if (block == VoxelBlockId.CrystalOre || block == VoxelBlockId.AntigravOre)
            {
                // Светящиеся руды: поток ярких искр.
                debrisCount = 8;
                dustCount = 2;
                sparkCount = 10;
            }
            else if (VoxelBlockRules.IsOre(block))
            {
                debrisCount = 9;
                dustCount = 4;
                sparkCount = 5;
            }

            for (int i = 0; i < debrisCount; i++)
            {
                Vector3 dir = UnityEngine.Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.6f + 0.15f;
                Vector3 pos = center + UnityEngine.Random.insideUnitSphere * 0.35f;
                Vector3 vel = dir.normalized * UnityEngine.Random.Range(0.8f, 2.3f);
                Color c = blockColor * UnityEngine.Random.Range(0.75f, 1.1f);
                c.a = 1f;
                EmitDebris(pos, vel, c, UnityEngine.Random.Range(0.045f, 0.11f) * debrisScale, UnityEngine.Random.Range(0.35f, 0.6f));
            }

            for (int i = 0; i < dustCount; i++)
            {
                Vector3 pos = center + UnityEngine.Random.insideUnitSphere * 0.32f;
                Vector3 vel = UnityEngine.Random.insideUnitSphere * 0.35f + Vector3.up * 0.18f;
                EmitDust(pos, vel, dust, UnityEngine.Random.Range(0.16f, 0.32f), UnityEngine.Random.Range(0.35f, 0.55f));
            }

            if (sparkCount > 0)
            {
                Color sparkColor = Color.Lerp(blockColor, Color.white, 0.5f);
                sparkColor.a = 1f;
                for (int i = 0; i < sparkCount; i++)
                {
                    Vector3 dir = UnityEngine.Random.onUnitSphere;
                    dir.y = Mathf.Abs(dir.y) * 0.5f + 0.2f;
                    EmitSpark(center + UnityEngine.Random.insideUnitSphere * 0.3f,
                        dir.normalized * UnityEngine.Random.Range(1.2f, 3.2f), sparkColor);
                }
            }
        }

        private void SpawnShrinkCube(Vector3 startPos, VoxelBlockId block, Color color, Transform attractor, VoxelShape shape)
        {
            ShrinkCube cube = null;
            for (int i = 0; i < _pool.Count; i++)
            {
                if (!_pool[i].Active)
                {
                    cube = _pool[i];
                    break;
                }
            }

            if (cube == null)
            {
                if (_pool.Count >= MaxShrinkCubes)
                {
                    return;
                }

                GameObject go = new GameObject("VoxelBreakCube_TMP");
                go.transform.SetParent(transform, false);
                MeshFilter filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = _cubeMesh;
                MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                cube = new ShrinkCube { Tr = go.transform, Filter = filter, Renderer = renderer };
                _pool.Add(cube);
            }

            cube.Active = true;
            cube.StartPos = startPos;
            cube.Attractor = attractor;
            cube.Elapsed = 0f;
            cube.Duration = ShrinkDuration;
            cube.SpinSpeed = UnityEngine.Random.Range(90f, 220f) * (UnityEngine.Random.value > 0.5f ? 1f : -1f);
            cube.SpinAxis = UnityEngine.Random.onUnitSphere;
            cube.NextSparkTime = 0f;
            cube.SparkColor = Color.Lerp(color, Color.white, 0.45f);
            cube.SparkColor.a = 0.9f;
            cube.Renderer.sharedMaterial = _materialFor != null ? _materialFor(block) : null;
            cube.Filter.sharedMesh = ResolveShapeMesh(shape);
            cube.Tr.gameObject.SetActive(true);
            cube.Tr.position = startPos;
            cube.Tr.rotation = Quaternion.identity;
            cube.Tr.localScale = Vector3.one * 0.98f;
        }

        private Mesh ResolveShapeMesh(VoxelShape shape)
        {
            if (shape == VoxelShape.Full)
            {
                return _cubeMesh;
            }

            Mesh mesh;
            if (!_shapeMeshes.TryGetValue(shape, out mesh) || mesh == null)
            {
                mesh = VoxelMesher.BuildShapeMesh(shape);
                _shapeMeshes[shape] = mesh;
            }

            return mesh;
        }

        private Color ResolveColor(VoxelBlockId block)
        {
            if (_colorFor != null)
            {
                return _colorFor(block);
            }

            return Color.gray;
        }

        private static Color MakeDustColor(Color blockColor)
        {
            Color dust = Color.Lerp(blockColor, new Color(0.62f, 0.60f, 0.56f, 1f), 0.55f);
            dust.a = 0.42f;
            return dust;
        }

        private void EmitDebris(Vector3 pos, Vector3 vel, Color color, float size, float life)
        {
            if (_debris == null)
            {
                return;
            }

            ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams
            {
                position = pos,
                velocity = vel,
                startLifetime = life,
                startSize = size,
                startColor = color,
                rotation = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
            };
            _debris.Emit(ep, 1);
        }

        private void EmitDust(Vector3 pos, Vector3 vel, Color color, float size, float life)
        {
            if (_dust == null)
            {
                return;
            }

            ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams
            {
                position = pos,
                velocity = vel,
                startLifetime = life,
                startSize = size,
                startColor = color,
                rotation = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
            };
            _dust.Emit(ep, 1);
        }

        private void EmitSpark(Vector3 pos, Vector3 vel, Color color)
        {
            if (_sparks == null)
            {
                return;
            }

            ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams
            {
                position = pos,
                velocity = vel,
                startLifetime = 0.2f,
                startSize = UnityEngine.Random.Range(0.035f, 0.07f),
                startColor = color,
            };
            _sparks.Emit(ep, 1);
        }

        private void Update()
        {
            if (!_initialized)
            {
                return;
            }

            float dt = Time.deltaTime;
            for (int i = 0; i < _pool.Count; i++)
            {
                ShrinkCube cube = _pool[i];
                if (!cube.Active)
                {
                    continue;
                }

                cube.Elapsed += dt;
                float t = Mathf.Clamp01(cube.Elapsed / cube.Duration);
                Vector3 target = cube.Attractor != null
                    ? cube.Attractor.position + Vector3.up * 1.15f
                    : cube.StartPos + Vector3.up * 0.8f;
                float eased = t * t;
                Vector3 pos = Vector3.Lerp(cube.StartPos, target, eased);
                cube.Tr.position = pos;
                float scale = Mathf.Lerp(0.98f, 0.06f, t);
                cube.Tr.localScale = new Vector3(scale, scale, scale);
                cube.Tr.Rotate(cube.SpinAxis, cube.SpinSpeed * dt, Space.World);

                if (cube.Attractor != null && Time.time >= cube.NextSparkTime && t < 0.95f)
                {
                    cube.NextSparkTime = Time.time + 0.035f;
                    Vector3 toTarget = (target - pos);
                    Vector3 dir = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : Vector3.up;
                    Vector3 vel = dir * Mathf.Lerp(1.5f, 4.5f, t) + UnityEngine.Random.insideUnitSphere * 0.35f;
                    EmitSpark(pos + UnityEngine.Random.insideUnitSphere * 0.12f, vel, cube.SparkColor);
                }

                if (t >= 1f)
                {
                    cube.Active = false;
                    cube.Tr.gameObject.SetActive(false);
                }
            }
        }

        private ParticleSystem CreateParticleSystem(string systemName, Material material, bool meshMode, bool grow)
        {
            GameObject go = new GameObject("Fx_" + systemName);
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 256;
            main.startSpeed = 0f;
            main.startLifetime = 0.4f;
            main.startSize = 0.08f;
            main.gravityModifier = 0f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (meshMode)
            {
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = _cubeMesh;
                renderer.alignment = ParticleSystemRenderSpace.World;
            }
            else
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.alignment = ParticleSystemRenderSpace.View;
            }

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.75f, 0.45f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

            if (grow)
            {
                ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
                sizeOverLifetime.enabled = true;
                sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                    1f, new AnimationCurve(new Keyframe(0f, 0.65f), new Keyframe(1f, 1.7f)));
            }

            ps.Play(true);
            return ps;
        }

        private static Material CreateParticleMaterial(Texture2D texture, bool additive)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            }

            if (shader == null)
            {
                return null;
            }

            Material mat = new Material(shader);
            if (texture != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", texture);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", texture);
            }

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            return mat;
        }

        private static Texture2D CreateSoftTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "VoxelMineFxSoftCircle_TMP";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    float a = d * d;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private void OnDestroy()
        {
            if (_particleMaterial != null)
            {
                Destroy(_particleMaterial);
            }

            if (_debrisMaterial != null)
            {
                Destroy(_debrisMaterial);
            }

            if (_softTexture != null)
            {
                Destroy(_softTexture);
            }

            foreach (Mesh mesh in _shapeMeshes.Values)
            {
                if (mesh != null)
                {
                    Destroy(mesh);
                }
            }

            _shapeMeshes.Clear();
        }
    }
}
