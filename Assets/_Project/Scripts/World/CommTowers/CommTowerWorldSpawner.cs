// CommTowerWorldSpawner.cs (T-COMMT10)
// Генеративная постановка башен связи на возвышенностях WorldScene_0_0.
//
// Раскладка детерминирована сидом: один и тот же список площадок у всех
// клиентов. Башни ставятся один раз при загрузке мира и остаются в памяти —
// это наземные ориентиры, которые должны быть видны с большого расстояния.
// Нагрузку снимают LODGroup в префабах (LOD0/LOD1/LOD2 + cull) и скрипты,
// которые перестают крутить узлы и обновлять лампы вдали.
//
// Floating Origin: контейнер — ребёнок WorldRoot_0_0, поэтому едет со сдвигом
// бесплатно. Позиции хранятся в локальных координатах контейнера, мировые
// Vector3 между кадрами не кэшируются.
//
// Сеть: контент без NetworkObject (ветка §3.1 пайплайна FO) — маркеры, каталог
// и digest пилота не нужны.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UScene = UnityEngine.SceneManagement.Scene;

namespace ProjectC.World.CommTowers
{
    [DisallowMultipleComponent]
    public sealed class CommTowerWorldSpawner : MonoBehaviour
    {
        private const string WorldSceneName = "WorldScene_0_0";
        private const string WorldRootName = "WorldRoot_0_0";
        private const string ContainerName = "RuntimeCommTowers";
        private const string ConfigResourcePath = "World/CommTowers/CommTowerWorldConfig";
        private const string ContactsResourcePath = "World/CommTowers/CommTowerContacts";

        private struct SiteLocal
        {
            public Vector3 localPos;
            public float yaw;
            public int variant;
            public float relief;
            public float prominence;
        }

        public static CommTowerWorldSpawner Instance { get; private set; }

        public int SiteCount => _sites.Count;
        public int SpawnedCount { get; private set; }
        public bool ScanFinished => _scanFinished;

        private CommTowerWorldConfig _config;
        private CommTowerContactsConfig _contacts;
        private Terrain _terrain;
        private Transform _root;

        private readonly List<SiteLocal> _sites = new List<SiteLocal>();
        private readonly List<GameObject> _instances = new List<GameObject>();
        private readonly Dictionary<string, GameObject> _prefabs =
            new Dictionary<string, GameObject>();
        private readonly Dictionary<string, Material> _padMaterials =
            new Dictionary<string, Material>();
        private readonly HashSet<string> _missingPrefabs = new HashSet<string>();
        private readonly Collider[] _overlapBuffer = new Collider[64];

        private bool _scanFinished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            // В редакторе BootstrapScene и WorldScene_0_0 могут быть открыты
            // аддитивно: к моменту AfterSceneLoad sceneLoaded уже отгремел.
            for (int i = 0; i < SceneManager.sceneCount; i++)
                TryAttach(SceneManager.GetSceneAt(i));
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
            container.AddComponent<CommTowerWorldSpawner>();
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

        private void Awake()
        {
            Instance = this;
            _config = Resources.Load<CommTowerWorldConfig>(ConfigResourcePath);
            _contacts = Resources.Load<CommTowerContactsConfig>(ContactsResourcePath);
            _root = transform.parent;
            if (_config == null)
            {
                _config = ScriptableObject.CreateInstance<CommTowerWorldConfig>();
                _config.name = "CommTowerWorldConfig (defaults)";
            }
            _config.EnsureVersion();
            if (_contacts != null) _contacts.EnsureDefaults();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            StartCoroutine(RunRoutine());
        }

        private IEnumerator RunRoutine()
        {
            float waited = 0f;
            while (_terrain == null)
            {
                _terrain = _root != null ? _root.GetComponentInChildren<Terrain>(true)
                                         : Terrain.activeTerrain;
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
                Debug.LogError("[CommTowers] У Terrain нет TerrainData — раскладка отменена.");
                yield break;
            }
            if (_config.prefabNames == null || _config.prefabNames.Length == 0)
            {
                Debug.LogError("[CommTowers] В конфиге нет имён префабов — раскладка отменена.");
                yield break;
            }

            // Один кадр, чтобы коллайдеры authored-контента успели появиться.
            yield return null;

            TerrainData terrainData = data;
            Vector3 origin = _terrain.transform.position;
            Vector3 size = data.size;

            List<CommTowerSiteScanner.Site> found = CommTowerSiteScanner.Scan(
                origin, size, _config,
                (x, z) => CommTowerTerrainSampler.SampleWorld(terrainData, origin, x, z),
                HasBlockingColliders,
                out CommTowerSiteScanner.Stats stats);

            found.Sort((a, b) => b.prominence.CompareTo(a.prominence));

            _sites.Clear();
            List<CommTowerSiteScanner.Site> selected =
                CommTowerSiteScanner.SelectByElevationBands(found, _config.maxTowers);
            for (int i = 0; i < selected.Count; i++)
            {
                _sites.Add(new SiteLocal
                {
                    localPos = transform.InverseTransformPoint(selected[i].worldPos),
                    yaw = selected[i].yaw,
                    variant = selected[i].variant,
                    relief = selected[i].relief,
                    prominence = selected[i].prominence,
                });
            }
            _scanFinished = true;

            Debug.Log($"[CommTowers] Скан {size.x:0}×{size.z:0} м: семплов {stats.heightSamples}, " +
                      $"пиков-кандидатов {stats.candidates}, площадок {found.Count}, " +
                      $"ставлю {_sites.Count} (уклон {stats.rejectedSlope}, занято " +
                      $"{stats.rejectedOccupied}, интервал {stats.rejectedSpacing}, шанс " +
                      $"{stats.rejectedChance}; " +
                      CommTowerSiteScanner.DescribeElevation(selected) + ").");

            for (int i = 0; i < _sites.Count; i++)
            {
                Spawn(i);
                if ((i & 1) == 1) yield return null;
            }

            Debug.Log($"[CommTowers] Поставлено {SpawnedCount} башен связи.");
        }

        private void Spawn(int index)
        {
            SiteLocal site = _sites[index];
            int variant = Mathf.Clamp(site.variant, 0, _config.prefabNames.Length - 1);
            string prefabName = _config.prefabNames[variant];
            GameObject prefab = LoadPrefab(prefabName);
            if (prefab == null) return;

            GameObject instance = Instantiate(prefab, transform);
            instance.name = "CommTower_" + index.ToString("000") + "_" + prefabName;
            instance.transform.localPosition = site.localPos;
            instance.transform.localRotation = Quaternion.Euler(0f, site.yaw, 0f);

            BuildFoundation(instance, prefabName, prefab, site.relief);
            AttachContact(instance, index, variant);

            _instances.Add(instance);
            SpawnedCount++;
            if (_config.verbose)
                Debug.Log($"[CommTowers] {instance.name} на {site.localPos}, " +
                          $"prominence {site.prominence:0} м, relief {site.relief:0.0} м.");
        }

        /// <summary>Позывной, частота и подвязки (NPC-диалог, переход) на инстанс.</summary>
        private void AttachContact(GameObject instance, int index, int variant)
        {
            CommTowerContactEntry contact = _contacts != null ? _contacts.Get(variant) : null;
            var tower = instance.AddComponent<CommTowerInstance>();
            tower.Configure(
                "CTW-" + (variant + 1).ToString("00") + "-" + index.ToString("000"),
                variant,
                contact != null ? contact.callsign : "CTW-" + (variant + 1).ToString("00"),
                contact != null ? contact.frequency : "148.2 МГц",
                contact != null ? contact.operatorName : "",
                contact != null ? contact.greeting : "",
                contact != null ? contact.statusLines : null,
                contact != null ? contact.npcDialogueId : "",
                contact != null ? contact.travelTargetId : "",
                contact != null ? contact.rangeMeters : 7000f);
        }

        private GameObject LoadPrefab(string prefabName)
        {
            if (_prefabs.TryGetValue(prefabName, out GameObject cached)) return cached;
            if (_missingPrefabs.Contains(prefabName)) return null;

            string path = _config.resourceFolder + "/" + prefabName;
            GameObject prefab = Resources.Load<GameObject>(path);
            if (prefab == null)
            {
                _missingPrefabs.Add(prefabName);
                Debug.LogError($"[CommTowers] Нет префаба в Resources: {path}. " +
                               "Запустите ProjectC/Stations/Comm Towers/3. Sync Resources.");
                return null;
            }

            _prefabs[prefabName] = prefab;
            return prefab;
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

        /// <summary>
        /// Цоколь под пятном: на склоне рельеф иначе прорезает нижний ярус базы.
        /// Материал берём у бетона самого префаба, поэтому шов не виден.
        /// </summary>
        private void BuildFoundation(GameObject instance, string prefabName,
            GameObject prefab, float relief)
        {
            if (!_config.foundationSkirt) return;

            var footprint = prefab.GetComponent<CommTowerFootprint>();
            float half;
            if (footprint != null)
            {
                half = footprint.Radius;
            }
            else
            {
                Bounds bounds = ComputeLocalBounds(prefab);
                half = Mathf.Min(Mathf.Min(bounds.size.x, bounds.size.z) * 0.45f, 30f);
            }

            float top = relief + _config.sink - 0.05f;
            const float bottom = -2.5f;
            if (top - bottom < 0.4f || half < 1f) return;

            if (!_padMaterials.TryGetValue(prefabName, out Material material))
            {
                material = FindPadMaterial(prefab);
                _padMaterials[prefabName] = material;
            }
            if (material == null) return;

            GameObject skirt = GameObject.CreatePrimitive(PrimitiveType.Cube);
            skirt.name = "FoundationSkirt";
            Destroy(skirt.GetComponent<Collider>());
            skirt.transform.SetParent(instance.transform, false);
            skirt.transform.localPosition =
                new Vector3(0f, (top + bottom) * 0.5f, 0f);
            skirt.transform.localScale = new Vector3(
                Mathf.Max(1f, half * 1.92f), top - bottom,
                Mathf.Max(1f, half * 1.92f));

            var renderer = skirt.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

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

        private static Material FindPadMaterial(GameObject prefab)
        {
            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            Material first = null;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] is ParticleSystemRenderer) continue;
                Material[] materials = renderers[i].sharedMaterials;
                for (int m = 0; m < materials.Length; m++)
                {
                    Material material = materials[m];
                    if (material == null) continue;
                    if (material.name.IndexOf("Concrete", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        return material;
                    if (material.name.IndexOf("Rust", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        return material;
                    if (first == null) first = material;
                }
            }
            return first;
        }
    }
}
