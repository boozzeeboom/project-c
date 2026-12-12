// VeilFactoryWorldSpawner.cs (T-VEIL01)
// Процедурная раскладка заводов VEIL на террейне WorldScene_0_0.
//
// Главное правило: пока игрок далеко — в памяти нет НИЧЕГО, кроме списка сайтов
// (позиция + вариант + поворот). Префаб грузится из Resources только при подходе
// на activationDistance и выгружается на deactivationDistance. Это отличается от
// RuinsValleys: там 496 обломков запечены в сцену, и даже после T-LOD01b
// (чанки + SetActive) объекты сцены остаются в памяти — просто не рендерятся.
// Заводы в сцене не лежат вовсе: до подхода есть только список площадок.
//
// Floating Origin: контейнер и все инстансы — дети WorldRoot_0_0, поэтому едут
// со сдвигом бесплатно. Позиции сайтов хранятся в ЛОКАЛЬНЫХ координатах
// контейнера, мировые Vector3 между кадрами не кэшируются.
//
// Сеть: контент без NetworkObject (ветка §3.1 пайплайна FO) — маркеры, каталог
// и digest пилота не нужны. Раскладка детерминирована сидом, у всех клиентов
// одинаковая.

using System;
using System.Collections;
using System.Collections.Generic;
using ProjectC.Player;
using ProjectC.World.FloatingOrigin.Network; // T-KNFACT01: CumulativeRebaseOffset для authored-позиции
using UnityEngine;
using UnityEngine.SceneManagement;
using UScene = UnityEngine.SceneManagement.Scene;

namespace ProjectC.World.VeilFactory
{
    /// <summary>
    /// T-KNFACT01: публичный неизменяемый снимок одного сайта завода для системы знаний.
    /// Позиции: LocalPosition — локально контейнеру (FO-безопасно, едет со сдвигом сам),
    /// AuthoredPosition — в authored-кадре (runtime минус кумулятив на момент скана) для сейвов.
    /// </summary>
    public readonly struct VeilFactoryInfo
    {
        public string FactoryId { get; }
        public int Index { get; }        // порядок скана (имя GO VeilFactory_NNN)
        public int Variant { get; }      // индекс в prefabNames: 0=Mega, 1=B, 2=C, 3=D
        public string PrefabName { get; }
        public string DisplayName { get; } // «Завод Вейл-B №2» (порядковый внутри варианта)
        public float Yaw { get; }
        public Vector3 LocalPosition { get; }
        public Vector3 AuthoredPosition { get; }

        public VeilFactoryInfo(string factoryId, int index, int variant, string prefabName,
            string displayName, float yaw, Vector3 localPosition, Vector3 authoredPosition)
        {
            FactoryId = factoryId;
            Index = index;
            Variant = variant;
            PrefabName = prefabName;
            DisplayName = displayName;
            Yaw = yaw;
            LocalPosition = localPosition;
            AuthoredPosition = authoredPosition;
        }
    }

    [DisallowMultipleComponent]
    public sealed class VeilFactoryWorldSpawner : MonoBehaviour
    {
        private const string WorldSceneName = "WorldScene_0_0";
        private const string WorldRootName = "WorldRoot_0_0";
        private const string ContainerName = "RuntimeVeilFactories";
        private const string ConfigResourcePath = "World/VeilFactories/VeilFactoryWorldConfig";

        private struct Site
        {
            public Vector3 localPos;   // локально контейнеру (= WorldRoot_0_0)
            public float yaw;
            public int variant;
            public float relief;       // перепад рельефа под пятном, м
        }

        public static VeilFactoryWorldSpawner Instance { get; private set; }

        public int SiteCount => _sites.Count;
        public int ActiveCount { get; private set; }
        public bool ScanFinished => _scanFinished;

        // T-KNFACT01: реестр сайтов для системы знаний (заполняется один раз после скана;
        // Knowledge перечитывает только его — повторный Scan запрещён, он синхронный и дорогой).
        private readonly List<VeilFactoryInfo> _factoryInfos = new List<VeilFactoryInfo>();
        private readonly Dictionary<string, VeilFactoryInfo> _factoryById = new Dictionary<string, VeilFactoryInfo>();

        /// <summary>Все сайты после скана (пуст до ScanFinished).</summary>
        public IReadOnlyList<VeilFactoryInfo> Factories => _factoryInfos;

        /// <summary>Скан завершён, реестр готов (клиентские вотчеры знаний подписываются здесь).</summary>
        public event Action SitesReady;

        public bool TryGetFactory(string factoryId, out VeilFactoryInfo info)
        {
            info = default;
            return !string.IsNullOrEmpty(factoryId) && _factoryById.TryGetValue(factoryId, out info);
        }

        public bool TryGetFactory(int index, out VeilFactoryInfo info)
        {
            info = default;
            if (index < 0 || index >= _factoryInfos.Count) return false;
            info = _factoryInfos[index];
            return true;
        }

        /// <summary>Живая runtime-позиция сайта в текущем FO-кадре (TransformPoint контейнера).</summary>
        public Vector3 GetRuntimePosition(in VeilFactoryInfo info) => transform.TransformPoint(info.LocalPosition);

        /// <summary>Стабильный id завода: функция только (seed, ячейка) — не сдвигается отказами соседей.</summary>
        public static string MakeFactoryId(int seed, int cellI, int cellJ)
            => $"veilfactory-{seed}-{cellI:D2}-{cellJ:D2}";

        /// <summary>Человеческое имя варианта для UI/знаний.</summary>
        public static string VariantLabel(int variant)
        {
            switch (variant)
            {
                case 0: return "мега-завод «Вейл»";
                case 1: return "завод «Вейл-B»";
                case 2: return "завод «Вейл-C»";
                case 3: return "завод «Вейл-D»";
                default: return "завод «Вейл»";
            }
        }

        /// <summary>Глиф варианта для карты/списков (M/B/C/D).</summary>
        public static string VariantGlyph(int variant)
        {
            switch (variant)
            {
                case 0: return "M";
                case 1: return "B";
                case 2: return "C";
                case 3: return "D";
                default: return "?";
            }
        }

        /// <summary>Имя завода с порядковым номером внутри варианта (детерминировано порядком скана).</summary>
        public static string MakeDisplayName(int variant, int ordinalWithinVariant)
            => $"{VariantLabel(variant)} №{Mathf.Max(1, ordinalWithinVariant)}";

        private VeilFactoryWorldConfig _config;
        private Terrain _terrain;
        private Transform _root;

        private readonly List<Site> _sites = new List<Site>();
        private readonly List<GameObject> _active = new List<GameObject>();
        private readonly Dictionary<string, GameObject> _prefabs =
            new Dictionary<string, GameObject>();
        private readonly HashSet<string> _missingPrefabs = new HashSet<string>();
        private readonly HashSet<int> _queued = new HashSet<int>();
        private readonly Dictionary<string, Bounds> _prefabBounds =
            new Dictionary<string, Bounds>();
        private readonly Dictionary<string, Material> _padMaterials =
            new Dictionary<string, Material>();
        private readonly Collider[] _overlapBuffer = new Collider[64];

        private bool _scanFinished;
        private bool _loading;
        private float _timer;
        private float _idleTimer;
        private Camera _camera;

        // ============================================================
        // Bootstrap: мир может грузиться и после BootstrapScene
        // ============================================================

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryAttach(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(UScene scene, LoadSceneMode mode)
        {
            TryAttach(scene);
        }

        private static void TryAttach(UScene scene)
        {
            if (Instance != null) return;
            if (scene.name != WorldSceneName) return;

            Transform root = FindDeep(scene, WorldRootName);
            if (root == null) return;
            if (root.Find(ContainerName) != null) return;

            var container = new GameObject(ContainerName);
            container.transform.SetParent(root, false);
            container.AddComponent<VeilFactoryWorldSpawner>();
        }

        private static Transform FindDeep(UScene scene, string name)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                if (go.name == name) return go.transform;
                Transform found = FindDeep(go.transform, name);
                if (found != null) return found;
            }
            return null;
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name == name) return child;
                Transform found = FindDeep(child, name);
                if (found != null) return found;
            }
            return null;
        }

        // ============================================================
        // Lifecycle
        // ============================================================

        private void Awake()
        {
            Instance = this;
            _config = Resources.Load<VeilFactoryWorldConfig>(ConfigResourcePath);
            _root = transform.parent;
            if (_config == null)
            {
                _config = ScriptableObject.CreateInstance<VeilFactoryWorldConfig>();
                _config.name = "VeilFactoryWorldConfig (defaults)";
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            StartCoroutine(ScanRoutine());
        }

        private void Update()
        {
            if (!_scanFinished) return;

            _timer += Time.deltaTime;
            if (_timer < _config.checkInterval) return;
            _timer = 0f;

            Transform focus = ResolveFocus();
            if (focus == null) return;

            Vector3 focusLocal = transform.InverseTransformPoint(focus.position);
            for (int i = 0; i < _sites.Count; i++)
            {
                float distance = Vector3.Distance(_sites[i].localPos, focusLocal);
                if (_active[i] == null)
                {
                    if (distance <= _config.activationDistance &&
                        ActiveCount < _config.maxActive)
                        Enqueue(i);
                }
                else if (distance > _config.deactivationDistance)
                {
                    Despawn(i);
                }
            }

            PumpQueue();
            TickUnload();
        }

        // ============================================================
        // Скан террейна: низины + уклон + свободное место
        // ============================================================

        private IEnumerator ScanRoutine()
        {
            float waited = 0f;
            while (_terrain == null)
            {
                // Мир стриминговый: у соседних WorldScene_* свои террейны. Берём
                // террейн именно под нашим WorldRoot_0_0, а не первый активный.
                _terrain = _root != null
                    ? _root.GetComponentInChildren<Terrain>(true)
                    : Terrain.activeTerrain;

                // Страховка: если под корнем террейна нет, через 5 с берём активный.
                if (_terrain == null && waited > 5f) _terrain = Terrain.activeTerrain;
                if (_terrain == null)
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }
            }

            TerrainData data = _terrain.terrainData;
            if (data == null)
            {
                Debug.LogError("[VeilWorld] У Terrain нет TerrainData — раскладка отменена.");
                yield break;
            }
            if (_config.prefabNames == null || _config.prefabNames.Length == 0)
            {
                Debug.LogError("[VeilWorld] В конфиге нет имён префабов — раскладка отменена.");
                yield break;
            }

            Vector3 origin = _terrain.transform.position;
            Vector3 size = data.size;

            List<VeilFactorySiteScanner.Site> found = VeilFactorySiteScanner.Scan(
                origin, size, _config,
                // GetInterpolatedHeight в этом TerrainData сломан — см. VeilFactoryTerrainSampler.
                (x, z) => VeilFactoryTerrainSampler.SampleWorld(data, origin, x, z),
                HasBlockingColliders,
                out VeilFactorySiteScanner.Stats stats);

            _sites.Clear();
            _active.Clear();
            // T-KNFACT01: реестр знаний тем же проходом (authored = runtime − кумулятив на момент скана).
            _factoryInfos.Clear();
            _factoryById.Clear();
            var variantOrdinals = new Dictionary<int, int>();
            Vector3 cumulativeAtScan = GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset;
            for (int i = 0; i < found.Count; i++)
            {
                _sites.Add(new Site
                {
                    localPos = transform.InverseTransformPoint(found[i].worldPos),
                    yaw = found[i].yaw,
                    variant = found[i].variant,
                    relief = found[i].relief,
                });
                _active.Add(null);

                int variant = Mathf.Clamp(found[i].variant, 0, _config.prefabNames.Length - 1);
                variantOrdinals.TryGetValue(variant, out int ordinal);
                ordinal++;
                variantOrdinals[variant] = ordinal;
                var info = new VeilFactoryInfo(
                    MakeFactoryId(_config.seed, found[i].cellI, found[i].cellJ),
                    i,
                    variant,
                    _config.prefabNames[variant],
                    MakeDisplayName(variant, ordinal),
                    found[i].yaw,
                    _sites[i].localPos,
                    found[i].worldPos - cumulativeAtScan);
                _factoryInfos.Add(info);
                _factoryById[info.FactoryId] = info;
            }

            _scanFinished = true;
            SitesReady?.Invoke(); // T-KNFACT01
            Debug.Log($"[VeilWorld] Скан {size.x:0}×{size.z:0} м: семплов {stats.heightSamples}, " +
                      $"низин {stats.basins} (берег {stats.basinsCoastal}), заводов {_sites.Count} (уклон {stats.rejectedSlope}, " +
                      $"занято {stats.rejectedOccupied}, интервал {stats.rejectedSpacing}, ниже650 {stats.rejectedHeightLow}, берегОтказ {stats.rejectedShore}); " +
                      $"активация {_config.activationDistance:0} м, " +
                      $"деактивация {_config.deactivationDistance:0} м.");
        }

        /// <summary>Терраин-коллайдер игнорируем, любой другой коллайдер — занято.</summary>
        private bool HasBlockingColliders(Vector3 worldPoint, float radius)
        {
            Vector3 probe = worldPoint + Vector3.up * radius;
            int count = Physics.OverlapSphereNonAlloc(probe, radius, _overlapBuffer,
                ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider collider = _overlapBuffer[i];
                if (collider == null) continue;
                if (collider is TerrainCollider) continue;
                return true;
            }
            return false;
        }

        // ============================================================
        // Загрузка / выгрузка (LOD)
        // ============================================================

        private void Enqueue(int index)
        {
            if (_queued.Add(index)) _pending.Add(index);
        }

        private readonly List<int> _pending = new List<int>();

        private void PumpQueue()
        {
            if (_loading || _pending.Count == 0) return;

            int index = _pending[0];
            _pending.RemoveAt(0);
            _queued.Remove(index);
            if (index < 0 || index >= _sites.Count) return;
            if (_active[index] != null) return;

            StartCoroutine(LoadAndPlace(index));
        }

        private IEnumerator LoadAndPlace(int index)
        {
            _loading = true;

            int variant = Mathf.Clamp(_sites[index].variant, 0,
                _config.prefabNames.Length - 1);
            string prefabName = _config.prefabNames[variant];
            string path = _config.resourceFolder + "/" + prefabName;

            GameObject prefab;
            if (!_prefabs.TryGetValue(prefabName, out prefab))
            {
                if (_missingPrefabs.Contains(prefabName))
                {
                    _loading = false;
                    yield break;
                }

                ResourceRequest request = Resources.LoadAsync<GameObject>(path);
                while (!request.isDone) yield return null;
                prefab = request.asset as GameObject;

                if (prefab == null)
                {
                    _missingPrefabs.Add(prefabName);
                    Debug.LogError($"[VeilWorld] Нет префаба в Resources: {path}. " +
                                   "Запустите ProjectC/Stations/Veil Factory/8. Sync World Resources.");
                    _loading = false;
                    yield break;
                }

                _prefabs[prefabName] = prefab;
                if (_config.verbose)
                    Debug.Log($"[VeilWorld] Загружен {prefabName} (~{Time.realtimeSinceStartup:0.0} с).");
            }

            // Пока грузили, игрок мог уехать — тогда просто оставляем префаб в кэше.
            Transform focus = ResolveFocus();
            if (focus != null)
            {
                Vector3 focusLocal = transform.InverseTransformPoint(focus.position);
                if (Vector3.Distance(_sites[index].localPos, focusLocal) >
                    _config.deactivationDistance)
                {
                    _loading = false;
                    yield break;
                }
            }

            if (_active[index] == null)
            {
                GameObject instance = Instantiate(prefab, transform);
                instance.name = "VeilFactory_" + index.ToString("000");
                instance.transform.localPosition = _sites[index].localPos;
                instance.transform.localRotation = Quaternion.Euler(0f, _sites[index].yaw, 0f);
                if (!_config.castShadows) StripShadows(instance);
                ApplySmokeLod(instance);
                BuildFoundation(instance, prefabName, prefab, _sites[index].relief);

                _active[index] = instance;
                ActiveCount++;
                if (_config.verbose)
                    Debug.Log($"[VeilWorld] Поставлен {instance.name} ({prefabName}) на " +
                              $"{_sites[index].localPos}.");
            }

            _loading = false;
        }

        private void Despawn(int index)
        {
            GameObject instance = _active[index];
            if (instance == null)
            {
                _active[index] = null;
                return;
            }

            _active[index] = null;
            ActiveCount = Mathf.Max(0, ActiveCount - 1);
            Destroy(instance);
        }

        private void TickUnload()
        {
            if (ActiveCount > 0)
            {
                _idleTimer = 0f;
                return;
            }
            if (_prefabs.Count == 0) return;

            _idleTimer += Time.deltaTime;
            if (_idleTimer < _config.unloadDelay) return;

            _idleTimer = 0f;
            _prefabs.Clear();
            _prefabBounds.Clear();
            _padMaterials.Clear();
            Resources.UnloadUnusedAssets();
            if (_config.verbose) Debug.Log("[VeilWorld] Префабы заводов выгружены из памяти.");
        }

        private static void StripShadows(GameObject instance)
        {
            var renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderers[i].receiveShadows = false;
            }
        }

        /// <summary>
        /// Дым в префабе рассчитан на 190 м; для мира поднимаем дальность из
        /// конфига, иначе на подходе к заводу дым уже выключен.
        /// </summary>
        private void ApplySmokeLod(GameObject instance)
        {
            var lod = instance.GetComponentInChildren<VeilFactorySmokeLod>(true);
            if (lod != null)
                lod.SetDistances(_config.smokeVisibleDistance, _config.smokeResumeDistance);
        }

        /// <summary>
        /// На дне низины пятно всё равно наклонено: без цоколя рельеф прорезает
        /// нижние этажи. Кубический плинт от -3 м до верхней точки рельефа под
        /// пятном, материал — BasePad самого префаба, поэтому шов не виден.
        /// </summary>
        private void BuildFoundation(GameObject instance, string prefabName,
            GameObject prefab, float relief)
        {
            if (!_config.foundationSkirt) return;

            if (!_prefabBounds.TryGetValue(prefabName, out Bounds bounds))
            {
                bounds = ComputeLocalBounds(prefab);
                _prefabBounds[prefabName] = bounds;
            }

            float top = relief + _config.sink - 0.05f;
            const float bottom = -3f;
            if (top - bottom < 0.3f || bounds.size.x < 1f || bounds.size.z < 1f) return;

            if (!_padMaterials.TryGetValue(prefabName, out Material material))
            {
                material = FindPadMaterial(prefab);
                _padMaterials[prefabName] = material;
            }
            if (material == null) return;

            GameObject skirt = GameObject.CreatePrimitive(PrimitiveType.Cube);
            skirt.name = "FoundationSkirt";
            UnityEngine.Object.Destroy(skirt.GetComponent<Collider>()); // T-KNFACT01: using System конфликтует с UnityEngine.Object
            skirt.transform.SetParent(instance.transform, false);
            skirt.transform.localPosition =
                new Vector3(bounds.center.x, (top + bottom) * 0.5f, bounds.center.z);
            skirt.transform.localScale = new Vector3(
                Mathf.Max(1f, bounds.size.x - 0.3f), top - bottom,
                Mathf.Max(1f, bounds.size.z - 0.3f));

            var renderer = skirt.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>Габарит префаба в его собственных координатах (root = identity).</summary>
        private static Bounds ComputeLocalBounds(GameObject prefab)
        {
            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            bool has = false;
            Bounds bounds = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
                    continue;
                if (!has)
                {
                    bounds = r.bounds;
                    has = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }
            return bounds;
        }

        /// <summary>
        /// Материал цоколя. Меши завода слиты в один объект, отдельного BasePad нет,
        /// поэтому берём самый тёмный базовый материал корпуса (Steel_Soot — есть у
        /// всех четырёх вариантов), иначе просто материал первого субмеча.
        /// </summary>
        private static Material FindPadMaterial(GameObject prefab)
        {
            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            Material first = null;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r is ParticleSystemRenderer) continue;
                Material[] materials = r.sharedMaterials;
                for (int m = 0; m < materials.Length; m++)
                {
                    Material material = materials[m];
                    if (material == null) continue;
                    if (material.name.IndexOf("Soot", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        return material;
                    if (material.name.IndexOf("Concrete", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        return material;
                    if (first == null) first = material;
                }
            }
            return first;
        }

        // ============================================================
        // Точка отсчёта
        // ============================================================

        private Transform ResolveFocus()
        {
            // NGO хранит авторитетную ссылку на локального игрока (как OuterCommZone).
            var manager = Unity.Netcode.NetworkManager.Singleton;
            if (manager != null && manager.LocalClient != null)
            {
                var playerObject = manager.LocalClient.PlayerObject;
                if (playerObject != null)
                {
                    var player = playerObject.GetComponent<NetworkPlayer>();
                    if (player != null && player.IsInShip && player.CurrentShip != null)
                        return player.CurrentShip.transform;
                    return playerObject.transform;
                }
            }

            if (_camera == null || !_camera.isActiveAndEnabled)
                _camera = PickGameplayCamera();
            return _camera != null ? _camera.transform : null;
        }

        /// <summary>
        /// Camera.main может вернуть статичную камеру BootstrapScene в 240 км от мира.
        /// Берём активную камеру внутри границ террейна, ближайшую к его центру.
        /// </summary>
        private Camera PickGameplayCamera()
        {
            Camera fallback = Camera.main;
            if (_terrain == null) return fallback;

            Vector3 origin = _terrain.transform.position;
            Vector3 size = _terrain.terrainData != null ? _terrain.terrainData.size : Vector3.one;
            Vector3 center = origin + size * 0.5f;

            Camera best = null;
            float bestDistance = float.MaxValue;
            Camera[] cameras = Camera.allCameras;
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera cam = cameras[i];
                if (cam == null || !cam.isActiveAndEnabled) continue;
                Vector3 p = cam.transform.position;
                if (p.x < origin.x || p.x > origin.x + size.x) continue;
                if (p.z < origin.z || p.z > origin.z + size.z) continue;

                float d = (p - center).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = cam;
                }
            }
            return best != null ? best : fallback;
        }
    }
}
