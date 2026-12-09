using System.Collections.Generic;
using ProjectC.World;
using Unity.Profiling;
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// T-SOUND08: быт города — посуда, чашки, кофемашины, редкое стекло и «офис» админздания.
    ///
    /// Дома берутся по <see cref="HouseMarker"/> (те же 362 маркера, что у толпы), поэтому звук
    /// привязан к реальным домам и аллеям. Одновременно живут только ближайшие N домов —
    /// эмиттеры переезжают по мере движения игрока. Роль дома (кафе/кухня/стекло/тихий)
    /// детерминирована хешем houseId, так что сцена звучит одинаково от захода к заходу.
    /// Ночью кафе закрываются, посуда громыхает реже и тише.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CityLifeAudio : MonoBehaviour
    {
        private const string HouseFolder = "Audio/Ambience/City/House";
        private const string AdminFolder = "Audio/Ambience/City/Admin";
        private const string AdminRootName = "PRIMUM_ADMIN_S0_ADM_P1_01H";
        private static readonly ProfilerMarker _playMarker = new("Audio.World.Play.CityLife");

        private enum Role
        {
            Cafe,
            Kitchen,
            Glass,
            Quiet,
            Admin,
        }

        private struct Site
        {
            public Vector3 local;
            public Role role;
            public int salt;
        }

        private struct Near
        {
            public int index;
            public float distanceSqr;
        }

        [SerializeField] private int _emitters = 12;
        [SerializeField] private float _maxDistance = 130f;
        [SerializeField, Range(0f, 2f)] private float _volume = 1f;
        [SerializeField, Range(0f, 1f)] private float _nightQuiet = 0.7f;
        [SerializeField] private float _reselectInterval = 1.25f;

        private Transform _worldRoot;
        private Transform _container;
        private float _master = 1f;

        private AudioClip[] _dishes = System.Array.Empty<AudioClip>();
        private AudioClip[] _cups = System.Array.Empty<AudioClip>();
        private AudioClip[] _glass = System.Array.Empty<AudioClip>();
        private AudioClip[] _paper = System.Array.Empty<AudioClip>();
        private AudioClip[] _stamp = System.Array.Empty<AudioClip>();
        private AudioClip _coffeeLoop;
        private AudioClip _indoorLoop;

        private Site[] _sites = System.Array.Empty<Site>();
        private readonly List<Near> _near = new List<Near>(64);
        private readonly HashSet<int> _used = new HashSet<int>();

        private GameObject[] _emitterObjects = System.Array.Empty<GameObject>();
        private AudioSource[] _oneshot = System.Array.Empty<AudioSource>();
        private AudioSource[] _loop = System.Array.Empty<AudioSource>();
        private int[] _siteOf = System.Array.Empty<int>();
        private float[] _nextEvent = System.Array.Empty<float>();

        private int _assigned;
        private int _builtEmitters;
        private float _night;
        private float _nightTarget;
        private float _nextReselect;

        public float Volume
        {
            get => _volume;
            set => _volume = Mathf.Max(0f, value);
        }

        public float Master
        {
            get => _master;
            set => _master = Mathf.Max(0f, value);
        }

        /// <summary>0 — день, 1 — глубокая ночь.</summary>
        public float NightFactor
        {
            get => _night;
            set => _nightTarget = Mathf.Clamp01(value);
        }

        public int SiteCount => _sites.Length;
        public int AssignedCount => _assigned;
        public int ClipCount => _dishes.Length + _cups.Length + _glass.Length;

        public void Initialize(Transform worldRoot, Transform container, float master, AudioClip[] clips)
        {
            Prepare(worldRoot, container, master, clips);
            BuildEmitterBatch(_emitterObjects.Length);
        }

        internal void Prepare(Transform worldRoot, Transform container, float master, AudioClip[] clips)
        {
            _worldRoot = worldRoot;
            _container = container;
            _master = Mathf.Max(0f, master);

            _dishes = SelectClips(clips, "Amb_House_Dishes_");
            _cups = SelectClips(clips, "Amb_House_Cups_");
            _glass = SelectClips(clips, "Amb_House_Glass_");
            _paper = SelectClips(clips, "Amb_Admin_Paper_");
            _stamp = SelectClips(clips, "Amb_Admin_Stamp_");
            _coffeeLoop = System.Array.Find(clips, clip => clip.name == "Amb_House_Coffee_Loop_01");
            _indoorLoop = System.Array.Find(clips, clip => clip.name == "Amb_House_Indoor_Loop_01");

            BuildSites();
            AllocateEmitters();
        }

        internal static IEnumerable<string> ClipPaths()
        {
            for (int number = 1; number <= 3; number++) yield return $"{HouseFolder}/Amb_House_Dishes_{number:D2}";
            for (int number = 1; number <= 2; number++)
            {
                yield return $"{HouseFolder}/Amb_House_Cups_{number:D2}";
                yield return $"{HouseFolder}/Amb_House_Glass_{number:D2}";
            }
            yield return HouseFolder + "/Amb_House_Coffee_Loop_01";
            yield return HouseFolder + "/Amb_House_Indoor_Loop_01";
            yield return AdminFolder + "/Amb_Admin_Paper_01";
            yield return AdminFolder + "/Amb_Admin_Stamp_01";
        }

        public void Tick(Vector3 listenerPosition, float cityWeight, float deltaTime)
        {
            if (_worldRoot == null || _emitterObjects.Length == 0 || _builtEmitters < _emitterObjects.Length) return;

            _night = Mathf.MoveTowards(_night, _nightTarget, deltaTime * 0.3f);

            if (Time.time >= _nextReselect)
            {
                _nextReselect = Time.time + Mathf.Max(0.25f, _reselectInterval);
                Reselect(listenerPosition);
            }

            float scale = _volume * _master * Mathf.Clamp01(cityWeight);
            UpdateLoops(deltaTime, scale);
            UpdateEvents(deltaTime, scale);
        }

        /// <summary>Дома из маркеров (центр по houseId), плюс админздание отдельным «домом».</summary>
        private void BuildSites()
        {
            var centers = new Dictionary<string, Vector3>(512);
            var counts = new Dictionary<string, int>(512);
            var order = new List<string>(512);

            HouseMarker[] markers = FindObjectsByType<HouseMarker>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < markers.Length; i++)
            {
                HouseMarker marker = markers[i];
                if (marker == null || string.IsNullOrEmpty(marker.houseId)) continue;
                Vector3 local = _worldRoot.InverseTransformPoint(marker.transform.position);
                if (centers.TryGetValue(marker.houseId, out Vector3 sum))
                {
                    centers[marker.houseId] = sum + local;
                    counts[marker.houseId] = counts[marker.houseId] + 1;
                }
                else
                {
                    centers[marker.houseId] = local;
                    counts[marker.houseId] = 1;
                    order.Add(marker.houseId);
                }
            }

            var sites = new List<Site>(order.Count + 1);
            for (int i = 0; i < order.Count; i++)
            {
                string id = order[i];
                int count = Mathf.Max(1, counts[id]);
                int hash = StableHash(id);
                sites.Add(new Site
                {
                    local = centers[id] / count,
                    role = RoleForHash(hash),
                    salt = hash,
                });
            }

            Transform adminTransform = FindAdminTransform(_worldRoot);
            if (adminTransform != null)
            {
                sites.Add(new Site
                {
                    local = _worldRoot.InverseTransformPoint(adminTransform.position),
                    role = Role.Admin,
                    salt = StableHash(AdminRootName),
                });
            }

            _sites = sites.ToArray();
        }

        private static Transform _cachedAdminTransform;

        private static Transform FindAdminTransform(Transform worldRoot)
        {
            // T-PERF41: GameObject.Find(AdminRootName) обходил все 150k активных объектов сцены (36.7 мс на f75).
            // Админ-корень лежит глубоко (PRIMUM_STW_FILL/STREETS/<аллея>/<коллайдер>/...),
            // поэтому ищем ограниченным обходом: сначала сам STREETS (мелко), затем его поддерево,
            // и только потом — весь мир с бюджетом, минуя генеративный жилой район.
            if (_cachedAdminTransform != null) return _cachedAdminTransform;
            if (worldRoot == null) return null;

            Transform direct = worldRoot.Find(AdminRootName);
            if (direct != null) return _cachedAdminTransform = direct;

            Transform streets = FindChildBreadthFirst(worldRoot, "STREETS", 4, 800);
            if (streets != null)
            {
                Transform found = FindChildBreadthFirst(streets, AdminRootName, 4, 20000);
                if (found != null) return _cachedAdminTransform = found;
            }

            Transform deep = FindChildBreadthFirst(worldRoot, AdminRootName, 8, 120000);
            return deep != null ? (_cachedAdminTransform = deep) : null;
        }

        private static Transform FindChildBreadthFirst(Transform root, string name, int maxDepth, int budget)
        {
            if (root == null) return null;
            var level = new System.Collections.Generic.List<Transform>(64) { root };
            var next = new System.Collections.Generic.List<Transform>(64);
            for (int depth = 0; depth <= maxDepth && level.Count > 0; depth++)
            {
                for (int i = 0; i < level.Count; i++)
                {
                    Transform t = level[i];
                    if (t != null && t.name == name) return t;
                }

                next.Clear();
                for (int i = 0; i < level.Count; i++)
                {
                    Transform t = level[i];
                    if (t == null) continue;
                    int count = t.childCount;
                    for (int c = 0; c < count; c++)
                    {
                        if (--budget <= 0) return null;
                        Transform child = t.GetChild(c);
                        if (child == null) continue;
                        string childName = child.name;
                        // Генеративный жилой район (105k узлов) и пул ламп не содержат админ-корень.
                        if (childName.StartsWith("Primum_тороговая", System.StringComparison.Ordinal) ||
                            childName == "PRIMUM_LIGHTS")
                            continue;
                        next.Add(child);
                    }
                }

                var swap = level;
                level = next;
                next = swap;
            }
            return null;
        }

        private void AllocateEmitters()
        {
            int count = Mathf.Max(1, _emitters) + 1; // последний — админздание
            _builtEmitters = 0;
            _emitterObjects = new GameObject[count];
            _oneshot = new AudioSource[count];
            _loop = new AudioSource[count];
            _siteOf = new int[count];
            _nextEvent = new float[count];
        }

        internal bool BuildEmitterBatch(int budget)
        {
            int count = _emitterObjects.Length;
            if (_builtEmitters == count) return true;
            int end = Mathf.Min(count, _builtEmitters + budget);
            for (int i = _builtEmitters; i < end; i++)
            {
                var go = new GameObject("House_" + i.ToString("00"));
                go.transform.SetParent(_container != null ? _container : transform, false);
                _emitterObjects[i] = go;
                _siteOf[i] = -1;

                _oneshot[i] = CreateSource(go, "OneShot");
                _loop[i] = CreateSource(go, "Loop");
                _loop[i].loop = true;
                _nextEvent[i] = Random.Range(1f, 6f);
            }
            _builtEmitters = end;
            if (end < count) return false;

            // Админздание — фиксированный эмиттер на своём месте.
            int adminIndex = count - 1;
            for (int i = 0; i < _sites.Length; i++)
            {
                if (_sites[i].role != Role.Admin) continue;
                Assign(adminIndex, i);
                break;
            }
            return true;
        }

        private AudioSource CreateSource(GameObject host, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(host.transform, false);
            var source = go.AddComponent<AudioSource>();
            AudioMixRouting.Apply(source, AudioChannel.Sfx);
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = 2.5f;
            source.maxDistance = _maxDistance * 1.2f;
            source.dopplerLevel = 0f;
            source.volume = 0f;
            return source;
        }

        private void Reselect(Vector3 listenerPosition)
        {
            Vector3 listenerLocal = _worldRoot.InverseTransformPoint(listenerPosition);
            float maxSqr = _maxDistance * _maxDistance;

            _near.Clear();
            for (int i = 0; i < _sites.Length; i++)
            {
                if (_sites[i].role == Role.Admin) continue;
                float sqr = (_sites[i].local - listenerLocal).sqrMagnitude;
                if (sqr > maxSqr) continue;
                _near.Add(new Near { index = i, distanceSqr = sqr });
            }
            _near.Sort((a, b) => a.distanceSqr.CompareTo(b.distanceSqr));

            int slots = Mathf.Max(0, _emitterObjects.Length - 1);
            _used.Clear();
            _assigned = 0;

            // Сначала те, у кого дом ещё в радиусе (гистерезис 1.3×), чтобы не дёргать звук на ходу.
            float keepSqr = maxSqr * 1.69f;
            for (int i = 0; i < slots; i++)
            {
                int site = _siteOf[i];
                if (site < 0) continue;
                if (_sites[site].role == Role.Admin) continue;
                if ((_sites[site].local - listenerLocal).sqrMagnitude > keepSqr)
                {
                    Release(i);
                    continue;
                }
                _used.Add(site);
                _assigned++;
            }

            int cursor = 0;
            for (int i = 0; i < slots; i++)
            {
                if (_siteOf[i] >= 0) continue;
                while (cursor < _near.Count && _used.Contains(_near[cursor].index)) cursor++;
                if (cursor >= _near.Count) break;
                int site = _near[cursor].index;
                _used.Add(site);
                Assign(i, site);
                _assigned++;
            }

            if (_siteOf[_emitterObjects.Length - 1] >= 0) _assigned++;
        }

        private void Assign(int emitter, int site)
        {
            Site s = _sites[site];
            _siteOf[emitter] = site;

            // Смещение к краю дома: звук не в центре геометрии, а «за стеной/у входа».
            float angle = (s.salt % 360) * Mathf.Deg2Rad;
            float radius = 2f + Mathf.Abs(s.salt % 300) * 0.01f;
            Vector3 offset = new Vector3(Mathf.Cos(angle) * radius, 1.6f, Mathf.Sin(angle) * radius);
            _emitterObjects[emitter].transform.localPosition = s.local + offset;
            _nextEvent[emitter] = Random.Range(0.5f, 4f);
        }

        private void Release(int emitter)
        {
            _siteOf[emitter] = -1;
            if (_oneshot[emitter] != null) _oneshot[emitter].Stop();
            if (_loop[emitter] != null)
            {
                _loop[emitter].Stop();
                _loop[emitter].volume = 0f;
            }
        }

        private void UpdateLoops(float deltaTime, float scale)
        {
            float day = 1f - _night;
            for (int i = 0; i < _emitterObjects.Length; i++)
            {
                if (_loop[i] == null || _siteOf[i] < 0) continue;

                Role role = _sites[_siteOf[i]].role;
                AudioClip want = null;
                float target = 0f;

                switch (role)
                {
                    case Role.Cafe:
                        want = _coffeeLoop;
                        target = 0.5f * day;
                        if (target < 0.02f) want = _indoorLoop;
                        if (want == _indoorLoop) target = 0.28f * (0.35f + 0.65f * day);
                        break;
                    case Role.Kitchen:
                        want = _indoorLoop;
                        target = 0.22f * (0.4f + 0.6f * day);
                        break;
                    case Role.Admin:
                        want = _indoorLoop;
                        target = 0.32f * (0.15f + 0.85f * day);
                        break;
                }

                if (want == null || target <= 0.001f)
                {
                    if (_loop[i].isPlaying) _loop[i].volume = Mathf.MoveTowards(_loop[i].volume, 0f, deltaTime * 0.4f);
                    if (_loop[i].volume <= 0.002f && _loop[i].isPlaying) _loop[i].Stop();
                    continue;
                }

                if (_loop[i].clip != want || !_loop[i].isPlaying)
                {
                    _loop[i].clip = want;
                    _loop[i].volume = 0f;
                    _loop[i].Play();
                }
                _loop[i].volume = Mathf.MoveTowards(_loop[i].volume, target * scale, deltaTime * 0.5f);
            }
        }

        private void UpdateEvents(float deltaTime, float scale)
        {
            float nightVolume = Mathf.Lerp(1f, 0.4f, _night);

            for (int i = 0; i < _emitterObjects.Length; i++)
            {
                if (_siteOf[i] < 0) continue;
                _nextEvent[i] -= deltaTime;
                if (_nextEvent[i] > 0f) continue;

                Role role = _sites[_siteOf[i]].role;
                AudioClip clip = Pick(role, out float gain);
                float volume = Mathf.Clamp01(gain * scale * nightVolume);
                if (volume > 0f && _oneshot[i] != null && WorldOneShotBudget.TryReserve(clip))
                {
                    _oneshot[i].pitch = Random.Range(0.94f, 1.06f);
                    _oneshot[i].volume = volume;
                    using (_playMarker.Auto()) _oneshot[i].PlayOneShot(clip, 1f);
                }
                _nextEvent[i] = Interval(role);
            }
        }

        private AudioClip Pick(Role role, out float gain)
        {
            gain = 1f;
            float night = _night;
            switch (role)
            {
                case Role.Cafe:
                    if (Random.value < 0.55f && _cups.Length > 0) { gain = 0.55f; return _cups[Random.Range(0, _cups.Length)]; }
                    if (_dishes.Length > 0) { gain = 0.6f; return _dishes[Random.Range(0, _dishes.Length)]; }
                    break;
                case Role.Kitchen:
                    if (Random.value < 0.8f && _dishes.Length > 0) { gain = 0.7f; return _dishes[Random.Range(0, _dishes.Length)]; }
                    if (_cups.Length > 0) { gain = 0.5f; return _cups[Random.Range(0, _cups.Length)]; }
                    break;
                case Role.Glass:
                    if (Random.value < Mathf.Lerp(0.25f, 0.12f, night) && _glass.Length > 0)
                    {
                        gain = 0.7f;
                        return _glass[Random.Range(0, _glass.Length)];
                    }
                    if (_dishes.Length > 0) { gain = 0.55f; return _dishes[Random.Range(0, _dishes.Length)]; }
                    break;
                case Role.Quiet:
                    if (_dishes.Length > 0) { gain = 0.4f; return _dishes[Random.Range(0, _dishes.Length)]; }
                    break;
                case Role.Admin:
                    if (Random.value < 0.7f && _paper.Length > 0) { gain = 0.6f; return _paper[Random.Range(0, _paper.Length)]; }
                    if (_stamp.Length > 0) { gain = 0.8f; return _stamp[Random.Range(0, _stamp.Length)]; }
                    break;
            }
            return null;
        }

        private float Interval(Role role)
        {
            float dayInterval;
            switch (role)
            {
                case Role.Cafe: dayInterval = Random.Range(8f, 20f); break;
                case Role.Kitchen: dayInterval = Random.Range(22f, 55f); break;
                case Role.Glass: dayInterval = Random.Range(160f, 380f); break;
                case Role.Admin: dayInterval = Random.Range(9f, 24f); break;
                default: dayInterval = Random.Range(80f, 170f); break;
            }
            float nightScale = role == Role.Admin ? Mathf.Lerp(1f, 5f, _night) : Mathf.Lerp(1f, 2.6f, _night);
            return dayInterval * nightScale;
        }

        private static Role RoleForHash(int hash)
        {
            int bucket = Mathf.Abs(hash % 100);
            if (bucket < 14) return Role.Cafe;
            if (bucket < 45) return Role.Kitchen;
            if (bucket < 50) return Role.Glass;
            return Role.Quiet;
        }

        /// <summary>FNV-1a по houseId: роль дома не зависит от запуска и платформы.</summary>
        private static int StableHash(string text)
        {
            unchecked
            {
                uint hash = 2166136261u;
                for (int i = 0; i < text.Length; i++)
                {
                    hash ^= text[i];
                    hash *= 16777619u;
                }
                return (int)(hash & 0x7FFFFFFF);
            }
        }

        private static AudioClip[] SelectClips(AudioClip[] clips, string prefix)
        {
            var list = new List<AudioClip>(clips.Length);
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null && clips[i].name.StartsWith(prefix)) list.Add(clips[i]);
            }
            return list.ToArray();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _emitterObjects.Length; i++)
            {
                if (_oneshot[i] != null) _oneshot[i].Stop();
                if (_loop[i] != null) _loop[i].Stop();
            }
        }
    }
}
