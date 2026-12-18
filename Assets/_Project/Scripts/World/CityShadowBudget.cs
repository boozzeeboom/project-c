// Project C: городской бюджет теней (T-CULL01 / Stage 4b, H5b)
//
// Зачем: после включения GPU Resident Drawer (Stage 4) DC на площади держали 3 031 при гейте 2 500.
// Замер Stage 4b показал, что теневой проход — это ~1 254 draw call из 3 047, и каждый снятый кастер
// снимает ровно один вызов. Городская геометрия дальше 200 м рисует тень в каскад 3, где тексель ~92 см,
// то есть тень на такой дистанции не читается, но оплачивается.
//
// Что делает: гасит Renderer.shadowCastingMode для городской геометрии по дистанции до ближайшей
// геймплейной камеры, поштучно (у каждого слитого батча чанка свои габариты), с гистерезисом и ~3 Гц.
// Набор кандидатов повторяет A/B-полигон бенча Stage4bGapBench ровно: все Renderer активной сцены,
// кроме кораблей (см. ShipRootReference), слоя дверей (10) и тех, у кого тени уже выключены.
// Замер Stage 4b (Play Mode, Host, Midday, корабли выключены): P1 3 047 → 2 423 DC при пороге 200 м.
//
// T-CULL01 / Stage 4c: в union камер попадали не-геймплейные камеры. AtmosphereCamera живёт в
// (0,0,0) с far 120 000 и маской только PCMM_Atmosphere, то есть внутри города, но город не рисует;
// из-за неё 100+ рендереров в 200 м от начала координат оставались кастерами (P1 2 811 вместо 2 423).
// Теперь в union идут только камеры, которые рисуют слой мира (та же конвенция, что в
// DoorVisibilityBudget) и дотягиваются до города; при пустом наборе — прежний union (страховка).
//
// Чего НЕ делает: не трогает меши, материалы, коллайдеры, Light, SetActive, слой дверей (10) и корабли
// (у них ShipShadowBudget). Не меняет URP shadowDistance/каскады. Не кэширует мировые позиции — FO-safe.
// Хостер — тот же скрытый DontDestroyOnLoad-объект ViewDistanceRuntime. Camera.main не используется.
using System.Collections.Generic;
using ProjectC.Ship;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ProjectC.World
{
    [DisallowMultipleComponent]
    public class CityShadowBudget : MonoBehaviour
    {
        [Header("Порог теней города")]
        [Tooltip("Ближе этого расстояния тени включаются обратно (гистерезис).")]
        [SerializeField] private float shadowOnDistance = 180f;

        [Tooltip("Дальше этого расстояния тени выключаются. Замер Stage 4b: 200 м даёт P1 3 047 → 2 423 DC.")]
        [SerializeField] private float shadowOffDistance = 200f;

        [Tooltip("Частота обновления бюджета, с. 2–4 Гц.")]
        [SerializeField] private float updateInterval = 0.33f;

        [Tooltip("Как часто пробовать пересобрать список, если он ещё пуст.")]
        [SerializeField] private float rebuildInterval = 2f;

        [Tooltip("Слой дверей игнорируется: его тени ведёт DoorVisibilityBudget.")]
        [SerializeField] private int skippedLayer = 10;

        [Tooltip("Слой-маркер мира: камера участвует в union, только если рисует этот слой " +
                 "(та же конвенция «геймплейной камеры», что в DoorVisibilityBudget).")]
        [SerializeField] private int worldCameraLayer = DoorVisibilityBudget.DoorLayer;

        // Мир — это не корабль, даже если маркер корабля случайно окажется внутри.
        private const string WorldRootName = "WorldRoot_0_0";

        // ВЫКЛЮЧАТЕЛЬ АВТО-ЗАПУСКА.
        // Компонент включается сам при первом входе в Play Mode (RuntimeInitializeOnLoadMethod ниже),
        // потому что гейт Stage 4b (P1 ≤ 2 500 DC) держится именно на нём и без него игра снова
        // уходит в 3 047 DC. Состояние измерено бенчем Stage4bGapBench, но визуальная приёмка
        // дальних силуэтов теней за 200 м ещё не сделана — если бюджет окажется лишним,
        // достаточно поставить здесь false, и авто-запуск прекратится без правки остального кода.
        private const bool AutoBootstrap = true;

        // T-PERF24: Δ-граница. Каждый тик перемеряются только те записи, у которых вердикт может
        // перевернуться от сдвига камер (см. UpdateShadows). Раз в FullSweepTicks тиков (~1.3 с при 3 Гц)
        // идёт полный перемер — он же ловит подвижные рендереры, у которых поменялись габариты.
        private const int FullSweepTicks = 4;

        private class Entry
        {
            public Renderer renderer;
            public UnityEngine.SceneManagement.Scene scene;
            public ulong rendererId;
            public ShadowCastingMode baseMode;
            public bool shadowsOn = true;
            // T-PERF40: центр габарита кэшируется при сборке. Renderer.bounds читался у всех
            // 50+ тыс. рендереров на каждом тике (7.1 мс кадра в среднем, ~28 мс на тик
            // с полным перемером). Дома/декор не двигаются (FO сдвигает камеру и мир вместе),
            // а у створок и движимых частей смещение — доли метра при пороге 180/200 м.
            public Vector3 center;
            // Дистанция на момент последнего перемера и признак, что она есть.
            public float nearestDistance;
            public bool measured;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Camera> _cameras = new List<Camera>();
        private readonly List<Camera> _allGameCameras = new List<Camera>();
        // T-PERF16: позиции живут только внутри тика — Floating Origin безопасен.
        private readonly List<Vector3> _cameraPositions = new List<Vector3>();
        private readonly HashSet<Renderer> _shipRenderers = new HashSet<Renderer>();
        // T-PERF24: позиции прошлого тика — только для оценки сдвига камер внутри тика.
        private readonly List<Vector3> _lastCameraPositions = new List<Vector3>();
        private bool _cameraSnapshotValid;
        private float _cameraTravelSinceSweep;
        private int _ticksSinceFullSweep;
        private Transform _worldAnchor;
        private Vector3 _worldAnchorPos;
        private bool _worldAnchorValid;
        private int _sweepCursor;

        private float _cameraTimer;
        private float _updateTimer;
        private float _rebuildTimer;
        // T-PERF64: инкрементальная регистрация по сценам + AABB города для O(1) ReachesCity.
        private readonly HashSet<ulong> _registeredRendererIds = new HashSet<ulong>();
        private Bounds _cityBounds;
        private bool _cityBoundsValid;
        private bool _forceFullRebuild;

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            // Как и у DoorVisibilityBudget: Renderer.shadowCastingMode — СЕРИАЛИЗОВАННОЕ поле,
            // и в edit mode его запись попадает в сцену (см. 5 346 override'ов m_CastShadows: 0
            // от edit-mode пробы Stage 2). Поэтому собираем и трогаем только в Play Mode.
            if (!Application.isPlaying) return;
            // T-PERF64: разнесение фаз тиков/ре-сканов камер между директорами (не в один кадр).
            _cameraTimer = 0.37f;
            _updateTimer = updateInterval * 0.37f;
            Build();
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            Restore();
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode)
        {
            // T-PERF64: только новая сцена (раньше — полная перестройка всех 53k записей на каждую догрузку).
            if (Application.isPlaying) BuildScene(scene);
            _cameraTimer = 1f;
            GameplayCameraProvider.Invalidate();
        }

        private void OnSceneUnloaded(UnityEngine.SceneManagement.Scene scene)
        {
            PurgeScene(scene);
        }

        // T-PERF64: записи выгруженной сцены восстанавливаем и выкидываем; потеря якоря — полный перестрой.
        private void PurgeScene(UnityEngine.SceneManagement.Scene scene)
        {
            bool purged = false;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (e.scene != scene) continue;
                if (e.renderer != null) e.renderer.shadowCastingMode = e.baseMode;
                _registeredRendererIds.Remove(e.rendererId);
                _entries.RemoveAt(i);
                purged = true;
            }
            if (purged) _cityBoundsValid = false;
            _shipRenderers.RemoveWhere(r => r == null || r.gameObject.scene == scene);
            if (_worldAnchorValid && _worldAnchor != null && _worldAnchor.gameObject.scene == scene)
            {
                _worldAnchorValid = false;
                _forceFullRebuild = true; // кэш центров привязан к якорю — пересобираем всё чисто
            }
        }

        private void Update()
        {
            if (!Application.isPlaying) return;

            _cameraTimer += Time.unscaledDeltaTime;
            if (_cameraTimer >= 1f)
            {
                _cameraTimer = 0f;
                RefreshCameras();
            }

            _rebuildTimer += Time.unscaledDeltaTime;
            if ((_forceFullRebuild || _entries.Count == 0) && _rebuildTimer >= rebuildInterval)
            {
                _rebuildTimer = 0f;
                if (_forceFullRebuild)
                {
                    Restore(); // T-PERF65: возвращает shadowCastingMode всем записям ДО чистки списков
                    _worldAnchorValid = false;
                    _sweepCursor = 0;
                }
                Build(); // T-PERF64: догрузка идёт через OnSceneLoaded; здесь — старт/фолбэк
            }

            if (_entries.Count == 0 || _cameras.Count == 0) return;

            _updateTimer += Time.unscaledDeltaTime;
            if (_updateTimer < updateInterval) return;
            _updateTimer = 0f;
            UpdateShadows();
        }

        private void Build()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.IsValid() && scene.isLoaded) BuildScene(scene);
            }
        }

        // T-PERF64: записи только из указанной сцены (инкрементально по sceneLoaded).
        private void BuildScene(UnityEngine.SceneManagement.Scene scene)
        {
            int before = _entries.Count;
            CollectShipRenderers(scene);

            var roots = scene.GetRootGameObjects();
            for (int ri = 0; ri < roots.Length; ri++)
            {
                var renderers = roots[ri].GetComponentsInChildren<Renderer>(false);
                for (int i = 0; i < renderers.Length; i++)
                {
                    var r = renderers[i];
                    if (r == null || !r.enabled) continue;
                    if (r.gameObject.layer == skippedLayer) continue;
                    if (r.shadowCastingMode == ShadowCastingMode.Off) continue;
                    if (_shipRenderers.Contains(r)) continue;
                    ulong rid = EntityId.ToULong(r.GetEntityId());
                    if (!_registeredRendererIds.Add(rid)) continue;
                    if (!_worldAnchorValid)
                    {
                        _worldAnchor = r.transform;
                        _worldAnchorPos = _worldAnchor.position;
                        _worldAnchorValid = true;
                    }
                    var center = r.bounds.center;
                    _entries.Add(new Entry { renderer = r, scene = scene, rendererId = rid, baseMode = r.shadowCastingMode, center = center });
                    if (!_cityBoundsValid) { _cityBounds = new Bounds(center, Vector3.zero); _cityBoundsValid = true; }
                    else _cityBounds.Encapsulate(center);
                }
            }

            if (_entries.Count > before)
            {
                // Камеры сразу после сборки — иначе первые ~секунду бюджет не работает (таймер 1 Гц).
                RefreshCameras();

                Debug.Log("[CityShadowBudget] Рендереров города: " + _entries.Count +
                          ", корабельных исключено: " + _shipRenderers.Count +
                          ", камер в union: " + _cameras.Count +
                          ", тени off дальше " + shadowOffDistance.ToString("F0") + " м, on ближе " +
                          shadowOnDistance.ToString("F0") + " м.");
            }
        }

        /// <summary>
        /// Корабли не входят в городской бюджет: их тени ведёт ShipShadowBudget, и бенч Stage 4b
        /// их из кандидатов исключал. Маркер может стоять на любой части корабля, поэтому берётся
        /// верхний трансформ и все рендереры под ним.
        /// </summary>
        // T-PERF64: маркеры кораблей только указанной сцены (раньше — глобальный скан на каждую перестройку).
        private void CollectShipRenderers(UnityEngine.SceneManagement.Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            for (int ri = 0; ri < roots.Length; ri++)
            {
                var markers = roots[ri].GetComponentsInChildren<ShipRootReference>(false);
                for (int i = 0; i < markers.Length; i++)
                {
                    var marker = markers[i];
                    if (marker == null) continue;

                    Transform root = marker.transform;
                    while (root.parent != null) root = root.parent;
                    if (root.name == WorldRootName) continue;

                    var rs = root.GetComponentsInChildren<Renderer>(true);
                    for (int r = 0; r < rs.Length; r++)
                    {
                        if (rs[r] != null) _shipRenderers.Add(rs[r]);
                    }
                }
            }
        }

        private void RefreshCameras()
        {
            _cameras.Clear();
            _allGameCameras.Clear();

            int worldMask = 1 << worldCameraLayer;
            // T-PERF64: единый провайдер камер вместо собственного FindObjectsByType<Camera>.
            var all = GameplayCameraProvider.GameCameras;
            for (int i = 0; i < all.Count; i++)
            {
                var cam = all[i];
                if (cam == null) continue;

                _allGameCameras.Add(cam);

                // Камера, которая не рисует мир (меню/атмосфера: только PCMM_Atmosphere),
                // не должна диктовать дальность теней города.
                if ((cam.cullingMask & worldMask) == 0) continue;

                // Парковочная камера из загрузочной сцены стоит в 240 км от города:
                // до города она не дотягивается и в union участвовать не может.
                if (!ReachesCity(cam)) continue;

                _cameras.Add(cam);
            }

            // Страховка: если мир не попал в маску ни одной камеры, остаёмся на прежнем
            // поведении (union по всем геймплейным камерам), а не выключаем бюджет целиком.
            if (_cameras.Count == 0) _cameras.AddRange(_allGameCameras);

            // T-PERF24: состав камер мог смениться — прошлые позиции больше не сопоставимы.
            _cameraSnapshotValid = false;
        }

        /// <summary>Есть ли хоть один городской кандидат ближе far-плоскости камеры.
        /// T-PERF64: через AABB города за O(1) вместо прохода по всем записям (парковочная
        /// камера Bootstrap раньше оплачивала полный проход 53k раз в секунду).</summary>
        private bool ReachesCity(Camera cam)
        {
            if (_entries.Count == 0) return true;
            if (!_cityBoundsValid) RecomputeCityBounds();
            if (!_cityBoundsValid) return true;

            Vector3 p = cam.transform.position;
            Vector3 closest = _cityBounds.ClosestPoint(p);
            float far = cam.farClipPlane;
            return (closest - p).sqrMagnitude <= far * far;
        }

        private void RecomputeCityBounds()
        {
            _cityBoundsValid = false;
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e == null || e.renderer == null) continue;
                if (!_cityBoundsValid) { _cityBounds = new Bounds(e.center, Vector3.zero); _cityBoundsValid = true; }
                else _cityBounds.Encapsulate(e.center);
            }
        }

        private void UpdateShadows()
        {
            // T-PERF41: если мир сдвинулся (Floating Origin rebase), сдвигаем кэш центров и
            // прошлые позиции камер на ту же дельту — центры остаются точными без полного перемера.
            if (_worldAnchorValid && _worldAnchor != null)
            {
                Vector3 curAnchor = _worldAnchor.position;
                Vector3 worldDelta = curAnchor - _worldAnchorPos;
                if (worldDelta.sqrMagnitude > 0.01f)
                {
                    for (int i = 0; i < _entries.Count; i++)
                        _entries[i].center += worldDelta;
                    if (_cityBoundsValid) _cityBounds.center += worldDelta; // T-PERF64: AABB едет с миром
                    for (int c = 0; c < _lastCameraPositions.Count; c++)
                        _lastCameraPositions[c] += worldDelta;
                    _worldAnchorPos = curAnchor;
                }
            }

            _cameraPositions.Clear();
            for (int c = 0; c < _cameras.Count; c++)
            {
                var cam = _cameras[c];
                if (cam != null) _cameraPositions.Add(cam.transform.position);
            }
            if (_cameraPositions.Count == 0) return;

            bool resetSnapshot = !_cameraSnapshotValid || _lastCameraPositions.Count != _cameraPositions.Count;
            float frameDelta = 0f;
            if (!resetSnapshot)
            {
                for (int c = 0; c < _cameraPositions.Count; c++)
                {
                    float delta = (_cameraPositions[c] - _lastCameraPositions[c]).magnitude;
                    if (delta > frameDelta) frameDelta = delta;
                }
            }

            // T-PERF41: вместо единовременного перемера всех 53k записей раз в 4 тика (пик 4.2 мс),
            // обновляем фоновым срезом по 4 096 записей за тик + точная Δ-граница по frameDelta.
            int count = _entries.Count;
            int sliceCount = resetSnapshot ? count : Mathf.Min(4096, count);
            int sliceStart = _sweepCursor;
            int sliceEnd = sliceStart + sliceCount;
            _sweepCursor = count > 0 ? (sliceStart + sliceCount) % count : 0;

            float shadowOnDistanceSqr = shadowOnDistance * shadowOnDistance;
            float shadowOffDistanceSqr = shadowOffDistance * shadowOffDistance;
            int camCount = _cameraPositions.Count;
            Vector3 cam0 = _cameraPositions[0];

            void EvaluateExact(int index)
            {
                var e = _entries[index];
                // Union по камерам: shadowCastingMode глобален, поэтому тени нужны, пока
                // геометрия близка хотя бы к одной геймплейной камере.
                Vector3 p = e.center;
                float dx = p.x - cam0.x, dy = p.y - cam0.y, dz = p.z - cam0.z;
                float nearestSqr = dx * dx + dy * dy + dz * dz;
                for (int c = 1; c < camCount; c++)
                {
                    float d = (p - _cameraPositions[c]).sqrMagnitude;
                    if (d < nearestSqr) nearestSqr = d;
                }

                bool want = e.shadowsOn
                    ? nearestSqr <= shadowOffDistanceSqr
                    : nearestSqr < shadowOnDistanceSqr;
                e.measured = true;
                e.nearestDistance = Mathf.Sqrt(nearestSqr);
                if (want == e.shadowsOn) { _entries[index] = e; return; }

                var r = e.renderer;
                if (r == null)
                {
                    _forceFullRebuild = true; // T-PERF64: запись-сирота — чистый перестрой по таймеру
                    _entries[index] = e;
                    return;
                }

                e.shadowsOn = want;
                r.shadowCastingMode = want ? e.baseMode : ShadowCastingMode.Off;
                _entries[index] = e;
            }

            // T-PERF70: полный проход по 53k нужен только для пакетного вычитания накопленного
            // сдвига камер у вне-срез записей. При стоячей/медленной камере (сдвиг < 1 м)
            // обновляем только срез 4096 — O(N) проход по всем записям пропускается.
            if (resetSnapshot) _cameraTravelSinceSweep = 0f;
            else _cameraTravelSinceSweep += frameDelta;
            bool decayAll = resetSnapshot || _cameraTravelSinceSweep >= 1f;
            if (!decayAll)
            {
                for (int k = 0; k < sliceCount; k++)
                {
                    int idx = (sliceStart + k) % count;
                    EvaluateExact(idx);
                }
            }
            else
            {
                float travelToApply = _cameraTravelSinceSweep;
                for (int i = 0; i < count; i++)
                {
                    var e = _entries[i];
                    bool inSlice = resetSnapshot || (sliceEnd <= count
                        ? (i >= sliceStart && i < sliceEnd)
                        : (i >= sliceStart || i < (sliceEnd - count)));

                    if (!inSlice && e.measured)
                    {
                        float updatedMinDist = e.nearestDistance - travelToApply;
                        e.nearestDistance = updatedMinDist;
                        _entries[i] = e;
                        if (updatedMinDist > (e.shadowsOn ? shadowOffDistance : shadowOnDistance))
                            continue;
                    }
                    EvaluateExact(i);
                }
                _cameraTravelSinceSweep = 0f;
            }

            _lastCameraPositions.Clear();
            for (int c = 0; c < _cameraPositions.Count; c++) _lastCameraPositions.Add(_cameraPositions[c]);
            _cameraSnapshotValid = true;
        }

        private void Restore()
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e.renderer == null) continue;
                e.renderer.shadowCastingMode = e.baseMode;
                e.shadowsOn = true;
            }
            _entries.Clear();
            _cameras.Clear();
            _allGameCameras.Clear();
            _shipRenderers.Clear();
            _registeredRendererIds.Clear();
            _cityBoundsValid = false;
            _forceFullRebuild = false;
            _lastCameraPositions.Clear();
            _cameraSnapshotValid = false;
            _cameraTravelSinceSweep = 0f;
            _ticksSinceFullSweep = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (!AutoBootstrap) return;
            if (FindAnyObjectByType<CityShadowBudget>() != null) return;

            var host = GameObject.Find(DoorVisibilityBudget.HostName);
            if (host == null)
            {
                host = new GameObject(DoorVisibilityBudget.HostName);
                DontDestroyOnLoad(host);
            }
            if (host.GetComponent<CityShadowBudget>() == null)
                host.AddComponent<CityShadowBudget>();
        }

        private void OnValidate()
        {
            if (shadowOffDistance < shadowOnDistance) shadowOffDistance = shadowOnDistance;
            if (updateInterval < 0.1f) updateInterval = 0.1f;
            if (rebuildInterval < 0.1f) rebuildInterval = 0.1f;
        }
    }
}
