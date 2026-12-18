using System.Collections.Generic;
using ProjectC.World.FloatingOrigin.Network;
using Unity.Netcode;
using UnityEngine;

namespace ProjectC.World.Parom
{
    /// <summary>
    /// T-PAROM-01: паромная ветка — гражданский тросовый транспорт между фермами.
    /// Одна челночная кабинка идёт от начальной станции через промежуточные
    /// к конечной (остановка на каждой), затем назад. Веток может быть несколько —
    /// каждая ветка = свой объект ParomRoute со своей кабинкой.
    ///
    /// Дизайн: docs/world/parom_road/00_PAROM_DESIGN.md.
    /// Сервер считает (скаляр s вдоль полилинии), клиенты видят (3 NetworkVariable).
    /// Пассажир едет стоя на кабинке через стандартный moving-platform carry
    /// (NetworkPlayer.ApplyPlatformCarry / NpcBrain / PickupDeckRide).
    ///
    /// Floating Origin: объект целиком под корнем WorldScene_*, тросы и кабинка —
    /// дети в ЛОКАЛЬНЫХ координатах, мировые позиции якорей НЕ кэшируются
    /// (читаются с трансформов каждый кадр), кэшируются только длины сегментов.
    /// Поэтому ApplyRebaseTranslation НЕ нужен — сдвиг мира подхватывается сам.
    /// Все якоря одной ветки должны быть в пределах одного WorldScene_*.
    ///
    /// Спавн: scene-placed NetworkObject, подхватывается ScenePlacedObjectSpawner
    /// (как DockStation / NpcShipController). Второй NetworkManager не создавать.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public class ParomRoute : NetworkBehaviour, IGlobalSceneStartupPhysicsSource
    {
        [Header("Станции (якоря-пустышки в мире)")]
        [Tooltip("Начальная станция ветки (Transform-пустышка под корнем той же сцены).")]
        [SerializeField] private Transform _startAnchor;

        [Tooltip("Промежуточные станции по порядку от начальной к конечной.")]
        [SerializeField] private List<Transform> _intermediateAnchors = new List<Transform>();

        [Tooltip("Конечная станция ветки.")]
        [SerializeField] private Transform _endAnchor;

        [Header("Кабинка")]
        [Tooltip("Префаб кабинки (можно FBX). Должен иметь пол-коллайдер; Rigidbody докинет ParomTrolley. Пусто = fallback-примитив для прототипа.")]
        [SerializeField] private GameObject _trolleyPrefab;

        bool IGlobalSceneStartupPhysicsSource.CreatesRigidbodyBeforeScenePreparation
        {
            get
            {
                if (_trolleyPrefab != null)
                    return _trolleyPrefab.activeSelf || _trolleyPrefab.GetComponentInChildren<Rigidbody>(true) != null;
                var bakedTrolley = GetComponentInChildren<ParomTrolley>(true);
                return bakedTrolley == null || bakedTrolley.gameObject.activeInHierarchy;
            }
        }

        [Tooltip("Насколько кабинка висит ниже линии тросов (м).")]
        [Min(0f)] [SerializeField] private float _cabinHangDepth = 1.2f;

        [Header("Движение")]
        [Tooltip("Скорость кабинки (м/с). Лор-потолок паромов — 40 км/ч ≈ 11.1 м/с.")]
        [Range(0.5f, 11.5f)] [SerializeField] private float _speedMetersPerSecond = 9f;

        [Tooltip("Ожидание на каждой станции (с). Перекрывается массивом ниже.")]
        [Min(0f)] [SerializeField] private float _dwellSeconds = 6f;

        [Tooltip("По одному значению на станцию (порядок: старт, промежуточные, конец). -1 = взять Dwell Seconds. Пусто/другая длина = всё по дефолту.")]
        [SerializeField] private float[] _stationDwellOverrides = new float[0];

        [Header("Тросы (2 шт, LineRenderer + провис)")]
        [Tooltip("Материал тросов. Пусто = дефолтный материал линий.")]
        [SerializeField] private Material _cableMaterial;

        [Tooltip("Разнос тросов в стороны от оси маршрута (м, каждый).")]
        [Min(0f)] [SerializeField] private float _cableLateralOffset = 0.6f;

        [Tooltip("Провисание троса: доля от длины сегмента (0.05 = 5%).")]
        [Range(0f, 0.2f)] [SerializeField] private float _sagRatio = 0.05f;

        [Tooltip("T-PAROM-27: длина гашения провиса у станций, МЕТРЫ (не доля сегмента!). На сегментах в километры доля 15% гасила почти весь прогиб, и кабина летела по прямой над провисающим тросом.")]
        [Min(0f)] [SerializeField] private float _sagEaseEndMeters = 30f;

        [Tooltip("Точек LineRenderer на сегмент между станциями.")]
        [Range(2, 32)] [SerializeField] private int _pointsPerSegment = 12;

        [Tooltip("Толщина троса (ширина линии, м).")]
        [Min(0.01f)] [SerializeField] private float _cableWidth = 0.15f;

        [Header("Прочее")]
        [Tooltip("Без сети (IsSpawned=false) симулировать локально — для проверки маршрута без запуска NGO.")]
        [SerializeField] private bool _previewWhenOffline = true;

        [Tooltip("Подробные логи (прибытия/отправления).")]
        [SerializeField] private bool _debugLog = false;

        [Header("Персистенция (T-PAROM-20)")]
        [Tooltip("Стабильный ID ветки для сейвов/матчинга при restore. Пусто = авто (сцена/имя объекта). Переименование ломает старые сейвы (ветка стартует с начальной).")]
        [SerializeField] private string _routeId = "";

        [Header("Сеть: сглаживание на клиенте (T-PAROM-25)")]
        [Tooltip("Задержка интерполяции s на клиенте (с). Должна быть ≥ 1 тика сети (30 Гц ≈ 0.033). Кабинка, персонаж на ней и камера едут плавно, а не ступеньками NetworkVariable.")]
        [Min(0f)] [SerializeField] private float _clientInterpDelay = 0.07f;

        [Tooltip("Скачок s больше этого (м) — restore/телепорт: интерполяцию сбрасываем, без «поездки» через полмира.")]
        [Min(0f)] [SerializeField] private float _clientInterpSnapDistance = 25f;

        [Tooltip("Подробный лог клиентской интерполяции (раз в секунду).")]
        [SerializeField] private bool _debugClientInterp = false;

        [Tooltip("T-PAROM-26: синхронизировать физику сразу после переноса кабинки. Без этого кинематический Rigidbody отстаёт на шаг физики (при 9 м/с до 0.18 м): CharacterController прижимается/выталкивается по «старому» полу → микродрожь персонажа и камеры. Выкл = прежнее поведение.")]
        [SerializeField] private bool _syncPhysicsOnMove = true;

        // === Сеть (пишет только сервер) ===
        private readonly NetworkVariable<float> _netS = new NetworkVariable<float>(
            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<int> _netDir = new NetworkVariable<int>(
            1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<bool> _netDwelling = new NetworkVariable<bool>(
            true, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<int> _netStation = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // === Runtime ===
        // T-PERF12: активные ветки доступны без полного поиска по загруженным сценам.
        private static readonly List<ParomRoute> ActiveRoutes = new List<ParomRoute>();
        public static IReadOnlyList<ParomRoute> Active => ActiveRoutes;

        private readonly List<Transform> _stations = new List<Transform>();
        private readonly List<float> _cumLen = new List<float>(); // рубежи станций, метры от старта
        private float _totalLength;
        private LineRenderer _cableL;
        private LineRenderer _cableR;
        private Transform _trolley;
        private ParomTrolley _trolleyComp;

        // Симуляция сервера (или локального превью).
        private float _serverS;
        private int _serverDir = 1;
        private bool _serverDwelling = true;
        private int _serverStation;
        private float _serverDwellTimer;

        // Применение на кабинку (общее для сервера и клиентов).
        // T-PAROM-29: направление «рельса» (всегда старт → конец), а не движения.
        private Vector3 _railDir = Vector3.forward;
        private readonly List<Vector3> _lastAnchorPos = new List<Vector3>();
        private float _lastSag;
        private float _lastLateral;
        private int _lastPps;
        private bool _warnedInvalid;
        private string _cachedRouteId;

        // T-PAROM-25: клиентская интерполяция s (NetworkVariable меняется тиками сети,
        // между тиками кабинка стояла → ступенька 0.15–0.3 м на 9 м/с, её наследовали
        // и персонаж (carry по дельте трансформа), и камера).
        private struct ProgressSample
        {
            public float Time;
            public float S;
        }

        private readonly List<ProgressSample> _progressSamples = new List<ProgressSample>(32);
        private float _clientS;
        private bool _clientSInitialized;
        private float _interpNextLogTime;

        // === Публичное API (только чтение, для UI/дверей/квизов) ===

        /// <summary>Число станций ветки (старт + промежуточные + конец, без null).</summary>
        public int StationCount => _stations.Count;

        /// <summary>
        /// T-PAROM-20: стабильный ID ветки для персистенции. Явное поле,
        /// иначе сцена/имя (детерминировано, без работы в инспекторе).
        /// </summary>
        public string RouteId => string.IsNullOrEmpty(_routeId)
            ? (_cachedRouteId ??= $"{gameObject.scene.name}/{gameObject.name}")
            : _routeId;

        /// <summary>T-PAROM-20: снапшот симуляции сервера для сейва (s/dir/station/dwelling/остаток стоянки).</summary>
        public void GetServerState(out float s, out int dir, out int station, out bool dwelling, out float dwellRemaining)
        {
            s = _serverS; dir = _serverDir; station = _serverStation;
            dwelling = _serverDwelling; dwellRemaining = _serverDwellTimer;
        }

        /// <summary>Корень кабинки (может быть null до EnsureTrolley).</summary>
        public Transform TrolleyTransform => _trolley;

        /// <summary>
        /// T-PAROM-21: точка посадки на живую кабинку (верх + 0.3).
        /// Для телепорта при ресторре: кабинка уже на восстановленном s.
        /// T-PAROM-21c: считаем ТОЛЬКО через трансформ (BoxCollider.size/center),
        /// НИКОГДА через collider.bounds/rb.position — это состояние ФИЗИКИ,
        /// а оно у телепортируемой кинематики протухает (тело спит со стоянки:
        /// bounds показывал крышу C при кабинке в ложбине, +6.9 м — посадка
        /// в воздух и падение мимо уходящей кабинки, лог паром_персист_2-2).
        /// Кабинка yaw-only, поэтому Y от локального верха точен всегда.
        /// </summary>
        public Vector3 GetBoardingPoint()
        {
            if (_trolley == null) return transform.position;
            float topY = _trolley.position.y + 0.7f;
            var box = _trolley.GetComponentInChildren<BoxCollider>();
            if (box != null)
            {
                topY = _trolley.TransformPoint(box.center + new Vector3(0f, box.size.y * 0.5f, 0f)).y;
            }
            else
            {
                var rend = _trolley.GetComponentInChildren<Renderer>();
                if (rend != null) topY = rend.bounds.max.y; // renderer bounds следуют за трансформом
            }
            return new Vector3(_trolley.position.x, topY + 0.3f, _trolley.position.z);
        }

        /// <summary>
        /// T-PAROM-21: server-side определение ветки под ногами. Carry считается
        /// на owner-стороне, сервер про чужую опору не знает — probe сам.
        /// Только ParomTrolley (палубы кораблей не трогаем — у них inShip-путь).
        /// </summary>
        public static bool TryResolveRouteId(Vector3 feetPos, out string routeId)
        {
            routeId = "";
            if (!Physics.SphereCast(feetPos + Vector3.up * 1f, 0.35f, Vector3.down,
                    out RaycastHit hit, 2.5f, ~0, QueryTriggerInteraction.Ignore))
                return false;
            if (hit.collider == null || hit.collider.attachedRigidbody == null)
                return false;
            Transform t = hit.collider.attachedRigidbody.transform;
            var routes = ActiveRoutes;
            for (int i = 0; i < routes.Count; i++)
            {
                if (routes[i] != null && routes[i]._trolley == t)
                {
                    routeId = routes[i].RouteId;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// T-PAROM-20: применить restore сейва (только сервер, до первого тика
        /// симуляции). Клиенты подхватят через _netS. Невалидные значения
        /// зажимаются (s в [0, длина], station в диапазон).
        /// </summary>
        public void ApplyRestoredState(float s, int dir, int station, bool dwelling, float dwellRemaining)
        {
            RebuildStationList();
            RebuildLengthCache();
            _serverS = Mathf.Clamp(s, 0f, Mathf.Max(_totalLength, 0.001f));
            _serverDir = dir >= 0 ? 1 : -1;
            _serverStation = Mathf.Clamp(station, 0, Mathf.Max(_stations.Count - 1, 0));
            _serverDwelling = dwelling;
            _serverDwellTimer = Mathf.Max(dwellRemaining, 0f);
            PublishNet();
            if (_debugLog)
                Debug.Log($"[ParomRoute:{name}] restored: s={_serverS:F1} dir={_serverDir} station={_serverStation} dwelling={_serverDwelling}", this);
        }

        /// <summary>Индекс текущей/целевой станции (0 = старт). На клиенте — из сети.</summary>
        public int CurrentStationIndex => IsSpawned && !IsServer ? _netStation.Value : _serverStation;

        /// <summary>Кабинка стоит на станции (а не едет).</summary>
        public bool IsDwelling => IsSpawned && !IsServer ? _netDwelling.Value : _serverDwelling;

        /// <summary>Прогресс вдоль маршрута, метры от старта.</summary>
        public float ProgressMeters => IsSpawned && !IsServer ? _netS.Value : _serverS;

        /// <summary>Полная длина ветки, метры.</summary>
        public float TotalLength => _totalLength;

        /// <summary>Направление: +1 к концу, -1 к старту.</summary>
        public int Direction => IsSpawned && !IsServer ? _netDir.Value : _serverDir;

        /// <summary>Имя станции для табло (имя якоря или «Станция i»).</summary>
        public string GetStationName(int index)
        {
            if (index < 0 || index >= _stations.Count) return "—";
            Transform t = _stations[index];
            return t != null ? t.name : $"Станция {index}";
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            _clientSInitialized = false;
            _progressSamples.Clear();
            if (IsServer)
            {
                // Старт ветки: стоим на начальной.
                _serverS = 0f;
                _serverDir = 1;
                _serverDwelling = true;
                _serverStation = 0;
                _serverDwellTimer = DwellFor(0);
                PublishNet();
            }
        }

        private void Awake()
        {
            EnsureCableObjects();
            EnsureTrolley();
        }

        private void OnEnable()
        {
            if (!ActiveRoutes.Contains(this)) ActiveRoutes.Add(this);
        }

        private void OnDisable()
        {
            ActiveRoutes.Remove(this);
        }

        private void Update()
        {
            if (_stations.Count < 2)
                RebuildStationList();
            if (_stations.Count < 2)
            {
                if (!_warnedInvalid)
                {
                    Debug.LogWarning($"[ParomRoute:{name}] нужно минимум 2 станции (старт + конец). Кабинка и тросы скрыты.", this);
                    _warnedInvalid = true;
                }
                SetVisualsActive(false);
                return;
            }
            _warnedInvalid = false;
            SetVisualsActive(true);

            bool anchorsMoved = AnchorsMoved();
            if (_cumLen.Count != _stations.Count || anchorsMoved)
                RebuildLengthCache();

            bool simulate = IsSpawned ? IsServer : _previewWhenOffline;
            float s;
            int dir;
            if (simulate)
            {
                SimulateServer(Time.deltaTime);
                if (IsSpawned) PublishNet();
                s = _serverS;
                dir = _serverDir;
            }
            else
            {
                s = SampleClientProgress(Time.time);
                dir = _netDir.Value;
            }

            ApplyTrolley(s);
            MaybeRebuildCables(anchorsMoved);

            // T-DIAG-FERRY: лог пути раз в секунду (включается _debugLog).
            // Постоянный gated-диагностический лог: дважды пригождался
            // (ступенька сети, схлоп SmoothStep). Поведение не меняет.
            // T-DIAG-FERRY Фаза 1f: ловим ВНЕШНЕЕ движение — позицию корня сцены
            // (WorldRoot_0_0 двигают rebase/пилот) и residual = факт − расчёт:
            // ненулевой residual при гладком s = кабинку дёрнул кто-то снаружи
            // ( rebase-коррекции ), а не путь.
            if (_debugLog && ProjectC.Core.ProjectLog.Verbose && Time.frameCount % 60 == 0)
            {
                string rbInfo = "no-trolley";
                if (_trolley != null)
                {
                    Rigidbody trb = _trolley.GetComponent<Rigidbody>();
                    rbInfo = trb != null
                        ? $"sleep={trb.IsSleeping()} vel={trb.linearVelocity} rbPos={trb.position}"
                        : "no-rb";
                }
                Vector3 rootPos = transform.parent != null ? transform.parent.position : transform.position;
                Vector3 expectPos = EvaluatePath(s, out _) + Vector3.down * _cabinHangDepth;
                Vector3 resid = _trolley != null ? _trolley.position - expectPos : Vector3.zero;
                Debug.Log($"[ParomRoute:{name}] s={s:F1}/{_totalLength:F0} trolley={_trolley.position} yaw={_trolley.rotation.eulerAngles.y:F0} dir={dir} rb[{rbInfo}] root={rootPos} residY={resid.y * 1000f:F1}mm", this);
            }
        }

        // --- Симуляция (пинг-понг с остановками, только сервер/превью) ---

        private void SimulateServer(float dt)
        {
            if (_serverDwelling)
            {
                _serverDwellTimer -= dt;
                if (_serverDwellTimer <= 0f)
                {
                    _serverDwelling = false;
                    if (_debugLog)
                        Debug.Log($"[ParomRoute:{name}] отправление со станции {GetStationName(_serverStation)} (dir={_serverDir})", this);
                }
                return;
            }

            _serverS += _serverDir * _speedMetersPerSecond * dt;

            if (_serverDir > 0)
            {
                int next = Mathf.Min(_serverStation + 1, _stations.Count - 1);
                if (_serverS >= _cumLen[next])
                    Arrive(next);
            }
            else
            {
                int next = Mathf.Max(_serverStation - 1, 0);
                if (_serverS <= _cumLen[next])
                    Arrive(next);
            }
        }

        private void Arrive(int index)
        {
            _serverS = _cumLen[index];
            _serverStation = index;
            _serverDwelling = true;
            _serverDwellTimer = DwellFor(index);
            if (index >= _stations.Count - 1) _serverDir = -1;
            else if (index <= 0) _serverDir = 1;
            if (_debugLog)
                Debug.Log($"[ParomRoute:{name}] прибытие: {GetStationName(index)} (стоянка {_serverDwellTimer:0.#} с)", this);
        }

        private float DwellFor(int stationIndex)
        {
            if (_stationDwellOverrides != null
                && _stationDwellOverrides.Length == _stations.Count
                && _stationDwellOverrides[stationIndex] >= 0f)
                return _stationDwellOverrides[stationIndex];
            return _dwellSeconds;
        }

        private void PublishNet()
        {
            _netS.Value = _serverS;
            _netDir.Value = _serverDir;
            _netDwelling.Value = _serverDwelling;
            _netStation.Value = _serverStation;
        }

        // --- T-PAROM-25: клиентская интерполяция прогресса ---

        /// <summary>
        /// Клиент: отдать `s` для рендера кабинки, интерполированный по времени.
        /// `NetworkVariable` обновляется тиками (30 Гц), поэтому сырое значение — ступенька:
        /// кабинка стоит 33 мс и прыгает на 0.15–0.3 м (9 м/с). Персонаж наследует её через
        /// moving-platform carry, и камера честно пытается «догнать» эти ступеньки → «камера
        /// дёргается, персонаж ровный». Ступеньку надо убирать в источнике, а не фильтром
        /// в камере: фильтр может лишь выбирать между дрожью мира и сползанием персонажа.
        /// Решение — стандартный snapshot-интерполятор: история (time, s), рендер на
        /// `now − _clientInterpDelay` (≥ 1 тика).
        /// </summary>
        private float SampleClientProgress(float now)
        {
            float net = _netS.Value;

            if (_clientInterpDelay <= 0f)
            {
                _progressSamples.Clear();
                _clientS = net;
                _clientSInitialized = true;
                return net;
            }

            if (!_clientSInitialized)
            {
                _progressSamples.Clear();
                _progressSamples.Add(new ProgressSample { Time = now, S = net });
                _clientS = net;
                _clientSInitialized = true;
                return net;
            }

            if (_progressSamples.Count > 0)
            {
                float last = _progressSamples[_progressSamples.Count - 1].S;
                if (Mathf.Abs(net - last) > _clientInterpSnapDistance)
                {
                    // restore/новая ветка/телепорт сервера — едем сразу, без «пролёта».
                    _progressSamples.Clear();
                    _progressSamples.Add(new ProgressSample { Time = now, S = net });
                    _clientS = net;
                    if (_debugClientInterp)
                        Debug.Log($"[ParomRoute:{name}] interp reset: s {last:F1} -> {net:F1}", this);
                    return net;
                }

                if (!Mathf.Approximately(net, last))
                    _progressSamples.Add(new ProgressSample { Time = now, S = net });
            }

            float keepFrom = now - Mathf.Max(_clientInterpDelay * 2f, 0.2f);
            while (_progressSamples.Count > 2 && _progressSamples[0].Time < keepFrom)
                _progressSamples.RemoveAt(0);

            _clientS = EvaluateProgressSample(now - _clientInterpDelay);

            if (_debugClientInterp && Time.unscaledTime >= _interpNextLogTime)
            {
                _interpNextLogTime = Time.unscaledTime + 1f;
                Debug.Log($"[ParomRoute:{name}] interp: net={net:F2} render={_clientS:F2} samples={_progressSamples.Count}", this);
            }

            return _clientS;
        }

        private float EvaluateProgressSample(float time)
        {
            int count = _progressSamples.Count;
            if (count == 0) return _netS.Value;
            if (count == 1) return _progressSamples[0].S;
            if (time <= _progressSamples[0].Time) return _progressSamples[0].S;

            for (int i = count - 1; i >= 0; i--)
            {
                if (_progressSamples[i].Time > time) continue;
                if (i == count - 1) return _progressSamples[i].S;
                ProgressSample a = _progressSamples[i];
                ProgressSample b = _progressSamples[i + 1];
                float span = b.Time - a.Time;
                float u = span > 0.0001f ? (time - a.Time) / span : 1f;
                return Mathf.LerpUnclamped(a.S, b.S, u);
            }
            return _progressSamples[0].S;
        }

        // --- Путь: живые позиции якорей (FO-safe, без кэша Vector3) ---

        private void RebuildStationList()
        {
            _stations.Clear();
            if (_startAnchor != null) _stations.Add(_startAnchor);
            if (_intermediateAnchors != null)
                for (int i = 0; i < _intermediateAnchors.Count; i++)
                    if (_intermediateAnchors[i] != null) _stations.Add(_intermediateAnchors[i]);
            if (_endAnchor != null && _endAnchor != _startAnchor) _stations.Add(_endAnchor);
        }

        private void RebuildLengthCache()
        {
            _cumLen.Clear();
            _cumLen.Add(0f);
            float acc = 0f;
            for (int i = 1; i < _stations.Count; i++)
            {
                acc += Vector3.Distance(_stations[i - 1].position, _stations[i].position);
                _cumLen.Add(acc);
            }
            _totalLength = acc;
            _serverS = Mathf.Clamp(_serverS, 0f, Mathf.Max(_totalLength, 0.001f));
        }

        /// <summary>
        /// T-PAROM-02: точка провисшего троса между станциями (та же парабола,
        /// что рисует BuildCable, но без бокового разноса — кабинка идёт по центру).
        /// </summary>
        private Vector3 SaggedPoint(Vector3 aW, Vector3 bW, float t)
        {
            Vector3 p = Vector3.Lerp(aW, bW, t);
            float segLen = Vector3.Distance(aW, bW);
            p.y -= Mathf.Sin(Mathf.PI * t) * segLen * _sagRatio;
            return p;
        }

        /// <summary>
        /// T-PAROM-15 (redo 08): профиль кабинки — тот же провис, но наклон
        /// гаснет у станций. Чистый синус даёт излом вертикальной скорости
        /// на стыке (+1.4 м/с → −1.4 м/с в один кадр): рывок на каждой станции.
        /// Первая попытка (08) использовала Mathf.SmoothStep — в редакторе
        /// 6000.5.2f1 он не нормализует диапазон (T-PAROM-11) и схлопнул прогиб;
        /// здесь ручной Эрмит (EaseEnds). Тросы и гизмо — по чистому SaggedPoint.
        /// T-PAROM-27: гашение у станций меряется в МЕТРАХ (`_sagEaseEndMeters`),
        /// а не долей сегмента. Доля 15% на сегменте 9.4 км — это ~1.4 км: кабина
        /// шла почти по прямой (8 м прогиба вместо 32 м на 5% пути), а трос
        /// провисал по синусу — визуально «паром летит над тросами по прямой».
        /// </summary>
        private Vector3 EasedSaggedPoint(Vector3 aW, Vector3 bW, float t)
        {
            Vector3 p = Vector3.Lerp(aW, bW, t);
            float segLen = Vector3.Distance(aW, bW);
            p.y -= Mathf.Sin(Mathf.PI * t) * segLen * _sagRatio * EaseEnds(t, segLen);
            return p;
        }

        /// <summary>
        /// Ручной smoothstep на краях сегмента длиной `_sagEaseEndMeters` метров.
        /// Mathf.SmoothStep не используем (см. T-PAROM-11: движковый не нормализует
        /// диапазон в 6000.5.2f1). Внутри сегмента трос и кабина идут по одной кривой.
        /// </summary>
        private float EaseEnds(float t, float segLen)
        {
            float endMeters = Mathf.Clamp(_sagEaseEndMeters, 0f, Mathf.Max(segLen * 0.5f, 0f));
            if (endMeters <= 0.0001f) return 1f;
            float a = Mathf.Clamp01(t * segLen / endMeters);
            float b = Mathf.Clamp01((1f - t) * segLen / endMeters);
            a = a * a * (3f - 2f * a);
            b = b * b * (3f - 2f * b);
            return a * b;
        }

        /// <summary>
        /// Мировая точка пути на дистанции s метров от старта — НА сглаженном
        /// провисшем профиле (EasedSaggedPoint: без излома вертикальной скорости
        /// на станциях). Направление — касательная к кривой.
        /// </summary>
        private Vector3 EvaluatePath(float s, out Vector3 segmentDir)
        {
            s = Mathf.Clamp(s, 0f, Mathf.Max(_totalLength, 0.001f));
            int seg = 0;
            while (seg < _stations.Count - 2 && _cumLen[seg + 1] < s) seg++;
            float segLen = Mathf.Max(_cumLen[seg + 1] - _cumLen[seg], 0.0001f);
            float t = Mathf.Clamp01((s - _cumLen[seg]) / segLen);
            Vector3 a = _stations[seg].position;
            Vector3 b = _stations[seg + 1].position;
            const float eps = 0.02f;
            Vector3 p0 = EasedSaggedPoint(a, b, Mathf.Clamp01(t - eps));
            Vector3 p1 = EasedSaggedPoint(a, b, Mathf.Clamp01(t + eps));
            segmentDir = (p1 - p0).normalized;
            if (segmentDir.sqrMagnitude < 0.0001f) segmentDir = _railDir;
            return EasedSaggedPoint(a, b, t);
        }

        // --- Кабинка ---

        private void EnsureTrolley()
        {
            if (_trolley != null) return;
            // T-PAROM-23: Trolley Prefab из инспектора — приоритет. Раньше первой
            // подхватывалась ЛЮБАЯ «запечённая» в сцене кабинка (ребёнок с
            // ParomTrolley), и назначенный префаб молча игнорировался: в ветке
            // оставалась кубическая заглушка (Box_cargo_Parom, Cube + бетон),
            // и в Play вместо модели кабинки видно «просто куб».
            // Запечённая кабинка нужна только когда поле пусто (иначе после
            // перезагрузки сцены _trolley == null и каждый Play плодил дубли).
            // Если префаб назначен, лишняя сцена-кабинка отключается и удаляется,
            // чтобы не висела в мире рядом с префабом.
            ParomTrolley[] baked = GetComponentsInChildren<ParomTrolley>(true);
            for (int i = 0; i < baked.Length; i++)
            {
                ParomTrolley existing = baked[i];
                if (existing == null) continue;
                if (_trolleyPrefab == null)
                {
                    _trolley = existing.transform;
                    _trolleyComp = existing;
                    return;
                }
                Debug.LogWarning(
                    $"[ParomRoute:{name}] в сцене найдена готовая кабинка '{existing.name}', но назначен " +
                    $"Trolley Prefab '{_trolleyPrefab.name}' — используется префаб, лишняя кабинка удалена из рантайма. " +
                    "Удалите её из сцены, чтобы не было предупреждения.", existing);
                existing.gameObject.SetActive(false);
                Destroy(existing.gameObject);
            }
            GameObject go;
            if (_trolleyPrefab != null)
            {
                go = Instantiate(_trolleyPrefab, transform);
                go.name = _trolleyPrefab.name + "_Parom";
            }
            else
            {
                go = BuildFallbackTrolley();
            }
            _trolley = go.transform;
            _trolleyComp = go.GetComponent<ParomTrolley>();
            if (_trolleyComp == null) _trolleyComp = go.AddComponent<ParomTrolley>();
        }

        private GameObject BuildFallbackTrolley()
        {
            // Прототипная кабинка из примитивов: подвес + кузов + пол + 2 винта.
            var root = new GameObject("Trolley_Fallback");
            root.transform.SetParent(transform, false);

            var hanger = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hanger.name = "Hanger";
            hanger.transform.SetParent(root.transform, false);
            hanger.transform.localPosition = new Vector3(0f, -0.4f, 0f);
            hanger.transform.localScale = new Vector3(0.3f, 0.8f, 0.3f);

            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Cabin";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, -1.3f, 0f);
            body.transform.localScale = new Vector3(2.4f, 1.2f, 4f);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(root.transform, false);
            floor.transform.localPosition = new Vector3(0f, -0.75f, 0f);
            floor.transform.localScale = new Vector3(2.6f, 0.1f, 4.2f);

            for (int i = -1; i <= 1; i += 2)
            {
                var prop = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                prop.name = "Prop_" + (i < 0 ? "L" : "R");
                prop.transform.SetParent(root.transform, false);
                prop.transform.localPosition = new Vector3(i * 1.5f, -1.1f, -2.2f);
                prop.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                prop.transform.localScale = new Vector3(0.9f, 0.08f, 0.9f);
            }
            return root;
        }

        private void ApplyTrolley(float s)
        {
            if (_trolley == null) return;
            Vector3 pathPoint = EvaluatePath(s, out Vector3 segDir);
            // T-PAROM-29: кабинка — вагонетка на тросе. Ориентация всегда по
            // направлению «рельса» (старт → конец), независимо от направления
            // хода. На обратном пути она едет кормой вперёд и НЕ разворачивается
            // на терминале (раньше yaw = segDir * dir давал лишний разворот 180°).
            if (segDir.sqrMagnitude > 0.0001f) _railDir = segDir.normalized;
            Vector3 worldPos = pathPoint + Vector3.down * _cabinHangDepth;
            Quaternion currentRotation = _trolley.rotation;
            Quaternion worldRot = currentRotation;
            if (_railDir.sqrMagnitude > 0.0001f)
            {
                // T-PAROM-13 (replay T-PAROM-07): только yaw, БЕЗ тангажа.
                // T-PAROM-18: доворот 360°/с вместо скачка — на изломах маршрута
                // yaw плавно догоняет касательную, без рывка пассажира (carry-yaw).
                Vector3 flatDir = _railDir;
                flatDir.y = 0f;
                if (flatDir.sqrMagnitude > 0.0001f)
                {
                    Quaternion target = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
                    worldRot = Quaternion.RotateTowards(worldRot, target, 360f * Time.deltaTime);
                }
            }

            // T-PAROM-26: кабинка — кинематический Rigidbody, который мы двигаем ТРАНСФОРОМ.
            // PhysX синкается своим шагом (autoSyncTransforms выключен), поэтому коллайдеры
            // палубы отстают от видимого трансформа: при 9 м/с это до 0.18 м за шаг физики.
            // Персонаж при этом прижат carry к «свежему» трансформу, а CharacterController
            // резолвит столкновения по «старому» коллайдеру → прижим/выталкивание каждый
            // кадр = микродрожь персонажа (и камеры за ним). Синк здесь убирает расхождение.
            // T-PERF18: стоящая кабинка не грязнит transform и не запускает глобальный SyncTransforms.
            // При Floating Origin worldPos меняется, поэтому ребейз проходит обычным moved-путём.
            bool moved = (_trolley.position - worldPos).sqrMagnitude > 0.00000001f;
            bool rotated = Quaternion.Angle(currentRotation, worldRot) > 0.0001f;
            if (moved && rotated) _trolley.SetPositionAndRotation(worldPos, worldRot);
            else if (moved) _trolley.position = worldPos;
            else if (rotated) _trolley.rotation = worldRot;
            // T-PERF41: глобальный Physics.SyncTransforms() в Update стоил 0.453 мс/кадр (до 1.86 мс)
            // даже когда игрок в километрах от парома. Синхронизируем физику только когда рядом (< 60 м)
            // есть камера игрока (или когда на пароме может ехать персонаж).
            if (_syncPhysicsOnMove && (moved || rotated) && IsObserverNearTrolley(worldPos))
                ProjectC.Core.PhysicsSyncCoordinator.Request();
        }

        private static bool IsObserverNearTrolley(Vector3 trolleyPos)
        {
            const float SyncRadiusSqr = 60f * 60f;
            Transform cam = ProjectC.UI.Billboard.ActiveCamera;
            if (cam != null)
                return (cam.position - trolleyPos).sqrMagnitude <= SyncRadiusSqr;
            var nm = NetworkManager.Singleton;
            var localPlayer = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
            if (localPlayer != null)
                return (localPlayer.transform.position - trolleyPos).sqrMagnitude <= SyncRadiusSqr;
            return false;
        }

        private void SetVisualsActive(bool active)
        {
            if (_trolley != null && _trolley.gameObject.activeSelf != active)
                _trolley.gameObject.SetActive(active);
            if (_cableL != null && _cableL.gameObject.activeSelf != active)
                _cableL.gameObject.SetActive(active);
            if (_cableR != null && _cableR.gameObject.activeSelf != active)
                _cableR.gameObject.SetActive(active);
        }

        // --- Тросы ---

        private void EnsureCableObjects()
        {
            _cableL = EnsureOneCable("_CableL");
            _cableR = EnsureOneCable("_CableR");
        }

        private LineRenderer EnsureOneCable(string childName)
        {
            Transform child = transform.Find(childName);
            LineRenderer lr;
            if (child != null)
            {
                lr = child.GetComponent<LineRenderer>();
                if (lr == null) lr = child.gameObject.AddComponent<LineRenderer>();
            }
            else
            {
                var go = new GameObject(childName);
                go.transform.SetParent(transform, false);
                lr = go.AddComponent<LineRenderer>();
            }
            lr.useWorldSpace = false; // локальные точки → едут с миром бесплатно (FO 🟢)
            lr.loop = false;
            if (_cableMaterial != null) lr.sharedMaterial = _cableMaterial;
            lr.startWidth = _cableWidth;
            lr.endWidth = _cableWidth;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        /// <summary>Перестроить тросы вручную (кнопка в инспекторе / контекстное меню).</summary>
        [ContextMenu("Rebuild Cables")]
        public void RebuildCables()
        {
            RebuildStationList();
            if (_stations.Count < 2) return;
            EnsureCableObjects();
            BuildCable(_cableL, -1f);
            BuildCable(_cableR, +1f);
            SnapshotCableState();
        }

        private void MaybeRebuildCables(bool anchorsMoved)
        {
            if (_cableL == null || _cableR == null)
            {
                EnsureCableObjects();
                BuildCable(_cableL, -1f);
                BuildCable(_cableR, +1f);
                SnapshotCableState();
                return;
            }
            if (CableParamsChanged() || anchorsMoved)
            {
                BuildCable(_cableL, -1f);
                BuildCable(_cableR, +1f);
                SnapshotCableState();
                ApplyCableStyle();
            }
        }

        private void ApplyCableStyle()
        {
            for (int i = 0; i < 2; i++)
            {
                LineRenderer lr = i == 0 ? _cableL : _cableR;
                if (lr == null) continue;
                if (_cableMaterial != null) lr.sharedMaterial = _cableMaterial;
                lr.startWidth = _cableWidth;
                lr.endWidth = _cableWidth;
            }
        }

        private bool CableParamsChanged()
        {
            return !Mathf.Approximately(_lastSag, _sagRatio)
                || !Mathf.Approximately(_lastLateral, _cableLateralOffset)
                || _lastPps != _pointsPerSegment;
        }

        private bool AnchorsMoved()
        {
            if (_lastAnchorPos.Count != _stations.Count) return true;
            const float eps = 0.001f;
            for (int i = 0; i < _stations.Count; i++)
                if ((_stations[i].position - _lastAnchorPos[i]).sqrMagnitude > eps * eps)
                    return true;
            return false;
        }

        private void SnapshotCableState()
        {
            _lastAnchorPos.Clear();
            for (int i = 0; i < _stations.Count; i++)
                _lastAnchorPos.Add(_stations[i].position);
            _lastSag = _sagRatio;
            _lastLateral = _cableLateralOffset;
            _lastPps = _pointsPerSegment;
        }

        private void BuildCable(LineRenderer lr, float side)
        {
            int segs = _stations.Count - 1;
            int total = segs * _pointsPerSegment + 1;
            lr.positionCount = total;
            int idx = 0;
            for (int sgi = 0; sgi < segs; sgi++)
            {
                Vector3 aW = _stations[sgi].position;
                Vector3 bW = _stations[sgi + 1].position;
                Vector3 dirW = bW - aW;
                float segLen = dirW.magnitude;
                Vector3 dirN = segLen > 0.0001f ? dirW / segLen : Vector3.forward;
                // Боковой вектор в горизонтальной плоскости (тросы рядом, не друг над другом).
                Vector3 perp = Vector3.Cross(Vector3.up, dirN);
                if (perp.sqrMagnitude < 0.0001f) perp = Vector3.right;
                perp.Normalize();
                for (int j = 0; j < _pointsPerSegment; j++)
                {
                    float t = j / (float)_pointsPerSegment;
                    // T-PAROM-02: та же провисшая кривая, по которой едет кабинка.
                    Vector3 p = SaggedPoint(aW, bW, t);
                    p += perp * (side * _cableLateralOffset);
                    lr.SetPosition(idx++, transform.InverseTransformPoint(p));
                }
            }
            // Последняя точка — точно конечная станция.
            Vector3 endW = _stations[_stations.Count - 1].position;
            {
                Vector3 aW = _stations[_stations.Count - 2].position;
                Vector3 dirN = (endW - aW).normalized;
                if (dirN.sqrMagnitude < 0.0001f) dirN = Vector3.forward;
                Vector3 perp = Vector3.Cross(Vector3.up, dirN);
                if (perp.sqrMagnitude < 0.0001f) perp = Vector3.right;
                perp.Normalize();
                endW += perp * (side * _cableLateralOffset);
            }
            lr.SetPosition(idx, transform.InverseTransformPoint(endW));
        }

        private void OnValidate()
        {
            _speedMetersPerSecond = Mathf.Clamp(_speedMetersPerSecond, 0.5f, 11.5f);
            _dwellSeconds = Mathf.Max(_dwellSeconds, 0f);
            _cabinHangDepth = Mathf.Max(_cabinHangDepth, 0f);
            _cableLateralOffset = Mathf.Max(_cableLateralOffset, 0f);
            _sagRatio = Mathf.Clamp(_sagRatio, 0f, 0.2f);
            _sagEaseEndMeters = Mathf.Max(_sagEaseEndMeters, 0f);
            _pointsPerSegment = Mathf.Clamp(_pointsPerSegment, 2, 32);
            _cableWidth = Mathf.Max(_cableWidth, 0.01f);
            if (_stationDwellOverrides != null)
                for (int i = 0; i < _stationDwellOverrides.Length; i++)
                    _stationDwellOverrides[i] = Mathf.Max(_stationDwellOverrides[i], -1f);
        }

        private void OnDrawGizmosSelected()
        {
            // Превью ветки в редакторе: жёлтая полилиния + сферы станций.
            var pts = new List<Transform>();
            if (_startAnchor != null) pts.Add(_startAnchor);
            if (_intermediateAnchors != null)
                for (int i = 0; i < _intermediateAnchors.Count; i++)
                    if (_intermediateAnchors[i] != null) pts.Add(_intermediateAnchors[i]);
            if (_endAnchor != null && _endAnchor != _startAnchor) pts.Add(_endAnchor);
            if (pts.Count < 2) return;
            // T-PAROM-02: гизмо повторяет провисшую кривую (как тросы и кабинка).
            Gizmos.color = Color.yellow;
            const int gizmoSteps = 12;
            for (int i = 1; i < pts.Count; i++)
            {
                Vector3 a = pts[i - 1].position;
                Vector3 b = pts[i].position;
                Vector3 prev = SaggedPoint(a, b, 0f);
                for (int j = 1; j <= gizmoSteps; j++)
                {
                    Vector3 cur = SaggedPoint(a, b, j / (float)gizmoSteps);
                    Gizmos.DrawLine(prev, cur);
                    prev = cur;
                }
            }
            Gizmos.color = Color.green;
            Gizmos.DrawSphere(pts[0].position, 1f);
            Gizmos.color = Color.red;
            Gizmos.DrawSphere(pts[pts.Count - 1].position, 1f);
            Gizmos.color = Color.cyan;
            for (int i = 1; i < pts.Count - 1; i++)
                Gizmos.DrawSphere(pts[i].position, 0.7f);
        }
    }
}
