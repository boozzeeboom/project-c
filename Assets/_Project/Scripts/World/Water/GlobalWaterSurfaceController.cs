// GlobalWaterSurfaceController.cs (T-WATER03) — глобальная поверхность моря:
// один runtime-плейн 200 км за игроком по XZ, высота — authored SEA через WorldAltitude.
// Паттерн VeilRaymarchMeshController 1-в-1, кроме: гард дубля Destroy(this) (компонент
// висит на том же VeilController), фокус — локальный NetworkPlayer (AltitudeReferencePosition),
// не тег-кэш. Плоскость без NetworkObject/коллайдеров — гейт FO-каталога не затрагивает (09S SS3.1).
using UnityEngine;
using UnityEngine.Rendering;
using ProjectC.Player;
using ProjectC.World.FloatingOrigin;
using ProjectC.World.FloatingOrigin.Network;

namespace ProjectC.World.Water
{
    [DisallowMultipleComponent]
    public sealed class GlobalWaterSurfaceController : MonoBehaviour
    {
        public static GlobalWaterSurfaceController Instance { get; private set; }

        [Header("Море")]
        [Tooltip("Уровень моря, метры authored (от нуля исходной сцены). T-WATER01: принят 450.")]
        public float BaseSeaLevel = 450f;
        public float PlaneSize = 200000f;

        [Header("Материал")]
        public Material WaterMaterial;

        [Header("Цвет и шум")]
        public Color DeepColor = new Color(0.05f, 0.16f, 0.20f, 1f);
        public float NoiseScale = 0.004f;
        public float FlowSpeed = 0.015f;

        private GameObject _plane;
        private Mesh _mesh;
        private MeshRenderer _renderer;
        private Material _instanceMaterial;
        private NetworkPlayer _player;
        private Camera _camera;
        private bool _initialized;
        // T-PERF65: переспавн игрока (шахта) обнуляет _player — ре-резолв не чаще 1 Гц,
        // иначе FindObjectsByType<NetworkPlayer> по всей сцене каждый кадр (~10 мс в замере 10:02).
        private float _nextResolveAt;

        private static readonly int Property_DeepColor = Shader.PropertyToID("_DeepColor");
        private static readonly int Property_NoiseScale = Shader.PropertyToID("_NoiseScale");
        private static readonly int Property_FlowSpeed = Shader.PropertyToID("_FlowSpeed");
        private static readonly int Property_FogColor = Shader.PropertyToID("_FogColor");
        private static readonly int Property_FogDensity = Shader.PropertyToID("_FogDensity");
        private static readonly int Property_RebaseOffset = Shader.PropertyToID("_RebaseOffset");

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        private void Start() => Initialize();

        public void Initialize()
        {
            if (_initialized) return;
            CreatePlane();
            SetupMaterial();
            _initialized = _instanceMaterial != null;
        }

        /// <summary>T-WATER03: вызвать после публикации кумулятива (аналогично VeilRaymarchMeshController).</summary>
        public int RefreshRuntimeHeight()
        {
            if (!_initialized) return 0;
            PushUniforms();
            if (_plane != null)
            {
                Vector3 p = _plane.transform.position;
                p.y = GetWaterY();
                _plane.transform.position = p;
            }
            return 1;
        }

        private float GetWaterY() => WorldAltitude.ToRuntimeY(BaseSeaLevel);

        private void CreatePlane()
        {
            _mesh = new Mesh();
            _mesh.name = "GlobalWaterPlane";
            float halfSize = PlaneSize * 0.5f;
            _mesh.vertices = new[]
            {
                new Vector3(-halfSize, 0f, -halfSize),
                new Vector3( halfSize, 0f, -halfSize),
                new Vector3( halfSize, 0f,  halfSize),
                new Vector3(-halfSize, 0f,  halfSize)
            };
            _mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            _mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 }; // winding завесы: видна сверху
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();

            _plane = new GameObject("GlobalWaterPlane");
            _plane.transform.SetParent(transform);
            _plane.transform.localPosition = Vector3.zero;
            _plane.transform.localRotation = Quaternion.identity;
            _plane.transform.localScale = Vector3.one;

            var filter = _plane.AddComponent<MeshFilter>();
            filter.sharedMesh = _mesh;
            _renderer = _plane.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
        }

        private void SetupMaterial()
        {
            Shader shader = WaterMaterial != null ? WaterMaterial.shader : Shader.Find("ProjectC/GlobalWaterUnlit");
            if (shader == null) { Debug.LogError("[GlobalWater] шейдер ProjectC/GlobalWaterUnlit не найден"); return; }
            _instanceMaterial = WaterMaterial != null ? new Material(WaterMaterial) : new Material(shader);
            _instanceMaterial.SetColor(Property_DeepColor, DeepColor);
            _instanceMaterial.SetFloat(Property_NoiseScale, NoiseScale);
            _instanceMaterial.SetFloat(Property_FlowSpeed, FlowSpeed);
            if (_renderer != null) _renderer.sharedMaterial = _instanceMaterial;
            PushUniforms();
        }

        private void PushUniforms()
        {
            if (_instanceMaterial == null) return;
            _instanceMaterial.SetColor(Property_FogColor, RenderSettings.fogColor);
            _instanceMaterial.SetFloat(Property_FogDensity, RenderSettings.fog ? RenderSettings.fogDensity : 0f);
            _instanceMaterial.SetVector(Property_RebaseOffset, GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset);
        }

        private void ResolvePlayer()
        {
            var players = FindObjectsByType<NetworkPlayer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            NetworkPlayer first = null;
            foreach (var p in players)
            {
                if (p == null) continue;
                if (p.IsOwner) { _player = p; return; }
                if (first == null) first = p;
            }
            _player = first;
        }

        private Vector3 FocusPosition()
        {
            if (_player == null && Time.unscaledTime >= _nextResolveAt)
            {
                _nextResolveAt = Time.unscaledTime + 1f;
                ResolvePlayer();
            }
            if (_player != null) return _player.AltitudeReferencePosition;
            if (_camera == null) _camera = Camera.main;
            return _camera != null ? _camera.transform.position : Vector3.zero;
        }

        private void Update()
        {
            if (!_initialized) { Initialize(); return; }
            if (_plane == null) return;
            Vector3 focus = FocusPosition();
            _plane.transform.position = new Vector3(focus.x, GetWaterY(), focus.z);
            PushUniforms();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_instanceMaterial != null) Destroy(_instanceMaterial);
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
