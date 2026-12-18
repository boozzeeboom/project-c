using System.Collections.Generic;
using ProjectC.Core;
using ProjectC.Quests;
using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectC.World.NpcPrimum
{
    /// <summary>
    /// Один городской NPC пилотной толпы PRIMUM.
    ///
    /// Контракт:
    ///  • двигает только NavMeshAgent (никаких Rigidbody/CharacterController);
    ///  • дом хранится В ЛОКАЛЬНЫХ координатах WorldRoot_0_0 → Floating Origin не ломает якорь;
    ///  • тик вызывается директором с фазовым офсетом (NPC не имеют собственного Update);
    ///  • личность (имя/диалог) приходит из NpcDefinition через NpcController.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrimumCrowdNpc : MonoBehaviour
    {
        public enum State
        {
            Idle = 0,
            Moving = 1
        }

        private static readonly int SpeedParam = Animator.StringToHash("Speed");
        private static readonly int DamageParam = Animator.StringToHash("Damage");
        private static readonly int DeathParam = Animator.StringToHash("Death");
        private static readonly int AttackParam = Animator.StringToHash("Attack");

        // T-CROWD-PERF (10.12.2026, захват 06-21-04): какие параметры есть в контроллере —
        // кэш на контроллер (их всего два), а не скан animator.parameters на каждого спавна:
        // parameters аллоцирует массив, при 10000 спавнов это чистый GC-шум.
        // Флаги: 1=Speed, 2=Damage, 4=Death, 8=Attack. Контроллеры в репо под .gitignore (*.controller) —
        // на свежем клоне Damage/Death/Attack может не быть: код обязан деградировать без триггеров.
        private const int ParamFlagSpeed = 1;
        private const int ParamFlagDamage = 2;
        private const int ParamFlagDeath = 4;
        private const int ParamFlagAttack = 8;
        private static readonly Dictionary<RuntimeAnimatorController, int> ParamFlagsByController
            = new Dictionary<RuntimeAnimatorController, int>();

        // Буфер зонда земли под NPC (без аллокаций в Tick/спавне).
        private static readonly RaycastHit[] GroundHits = new RaycastHit[8];

        // Радиус поиска меша при ребейзе/восстановлении: высота агента ×2 (2 м → 4 м).
        private const float RebaseSampleRadius = 4f;

        // T-JITTER-NPC: контроллеры толпы — 2D BlendTree с m_BlendParameter = Speed,
        // поэтому любой шум velocity у стоящего агента (0.0–0.1 м/с) подмешивал Walk
        // и NPC «трясся» на месте (замер 28.11: корень 0 мм/кадр, поза головы
        // 3.9–5.6 мм каждый кадр). Мёртвая зона ниже минимальной ходьбы (0.7 м/с).
        private const float AnimSpeedDeadZone = 0.25f;
        private const float AnimSpeedSmoothing = 12f;   // 1/с: 63% за ~80 мс

        private PrimumNpcCrowdDirector _director;
        private PrimumCrowdConfig _config;
        private CrowdHitProxy _hitProxy;
        private NavMeshAgent _agent;
        private Animator _animator;
        private NpcController _npcController;
        private TextMeshPro _nameplate;
        private Transform _visual;
        private Renderer[] _renderers;
        private Renderer[] _visualRenderers;
        private static readonly ProfilerMarker ModelSpawnMarker = new("PRIMUM.Crowd.InstantiateVisual");
        private static readonly ProfilerMarker ShowModelMarker = new("PRIMUM.Crowd.EnableRenderers");
        private static readonly ProfilerMarker HideModelMarker = new("PRIMUM.Crowd.DisableRenderers");
        private bool _hasSpeedParam;
        private bool _hasDamageParam;
        private bool _hasDeathParam;
        private bool _hasAttackParam;

        // T-CROWD-HIT03: агро-лиз промоута в бойца (директор решает, кто бьётся, а кто бежит).
        // Активность — ОТДЕЛЬНЫЙ флаг, а не attackerId != 0: на хосте атакующий-игрок имеет id 0
        // (T-CROWD-HIT05: с гейтом по id TickAggro на хосте никогда не запускался — тело только
        // разворачивалось в PromoteToFight и застывало).
        private bool _aggroActive;
        private Vector3 _aggroOriginWorld;
        private ulong _aggroAttackerId;
        private float _aggroUntil;
        private float _nextAttackAt;
        private float _aggroRepathAt;
        // T-CROWD-HIT08: оценка скорости угрозы для предикта точки погони.
        private Vector3 _aggroPrevThreatPos;
        private float _aggroPrevThreatAt;
        private bool _aggroHasPrevThreat;
        private bool _groundAligned;
        private float _groundAlignAt;

        private Vector3 _homeLocal;
        private Vector3 _targetLocal;
        private float _speed;
        private float _animSpeed;
        private float _nextTick;
        private float _idleUntil;
        private float _movingSince;
        private State _state = State.Idle;

        private bool _visualActive = true;
        private bool _animatorActive = true;
        private bool _nameplateActive = true;
        private bool _initialized;

        // T-PERF69: тело из пула. Визуал/ссылки строятся один раз (_visualBuilt), а
        // Initialize при повторном подъёме только сбрасывает состояние и выдаёт новую запись.
        private bool _visualBuilt;
        private bool _hasEverInitialized;
        private Vector3 _visualRestLocalPos;
        private Quaternion _visualRestLocalRot = Quaternion.identity;

        // Агент запаркован (выключен) из-за отсутствия меша под телом; снимет Tick.
        private bool _parkedForRebase;
        // T-PERF65: капсулы тела (хит-детект шаблона) — гасятся при парковке, снимаются с broadphase.
        private CapsuleCollider[] _hitColliders;

        /// <summary>T-PERF69: индекс записи в PrimumCrowdLayout (-1 вне стриминга).</summary>
        public int LayoutIndex { get; set; } = -1;
        /// <summary>T-PERF69: ключ модели в пуле полных тел директора.</summary>
        internal int PoolModelIndex { get; set; } = -1;

        public string NpcId { get; private set; } = string.Empty;
        /// <summary>Базовый id определения (для репутации/квестов; NpcId — уникальный на тело).</summary>
        public string BaseNpcId => _npcController != null ? _npcController.BaseNpcId : NpcId;
        public string HouseId { get; private set; } = string.Empty;
        public string ChunkId { get; private set; } = string.Empty;
        public State CurrentState => _state;
        public bool IsInitialized => _initialized;
        public NavMeshAgent Agent => _agent;
        public CrowdHitProxy HitProxy => _hitProxy;
        /// <summary>T-CROWD-HIT03: тело сейчас в агро-лизе бойца (директор считает бюджет промоута).</summary>
        public bool IsAggroActive => _aggroActive && Time.time < _aggroUntil;
        public Vector3 HomeLocal => _homeLocal;

        /// <summary>
        /// T-PERF69: флаги параметров контроллера (кэш на контроллер). Общий для полного тела
        /// и кинематик-кольца (директор ставит Speed=1 ближайшим кинематикам).
        /// </summary>
        internal static int GetAnimatorParamFlags(Animator animator, RuntimeAnimatorController controller)
        {
            if (controller != null && ParamFlagsByController.TryGetValue(controller, out int cachedFlags))
                return cachedFlags;

            int flags = 0;
            if (animator != null)
            {
                var pars = animator.parameters;
                for (int i = 0; i < pars.Length; i++)
                {
                    if (pars[i].nameHash == SpeedParam) flags |= ParamFlagSpeed;
                    else if (pars[i].nameHash == DamageParam) flags |= ParamFlagDamage;
                    else if (pars[i].nameHash == DeathParam) flags |= ParamFlagDeath;
                    else if (pars[i].nameHash == AttackParam) flags |= ParamFlagAttack;
                }
            }
            if (controller != null) ParamFlagsByController[controller] = flags;
            return flags;
        }

        internal static bool HasSpeedParameter(Animator animator, RuntimeAnimatorController controller)
            => (GetAnimatorParamFlags(animator, controller) & ParamFlagSpeed) != 0;

        /// <summary>Строит визуал и кэширует ссылки один раз на объект пула.</summary>
        private void BuildVisual(PrimumCrowdConfig config, GameObject modelPrefab, RuntimeAnimatorController animatorController)
        {
            _agent = GetComponent<NavMeshAgent>();
            _npcController = GetComponent<NpcController>();
            // Префаб: Nameplate — прямой ребёнок корня. Transform.Find дешевле полного
            // GetComponentInChildren по костям визуала на каждом спавне; фолбэк — если структуру меняли.
            var plateTransform = transform.Find("Nameplate");
            _nameplate = plateTransform != null
                ? plateTransform.GetComponent<TextMeshPro>()
                : GetComponentInChildren<TextMeshPro>(true);

            // Визуал: инстанс FBX (в нём уже есть Animator с валидным humanoid-аватаром).
            if (modelPrefab != null)
            {
                using var spawnSample = ModelSpawnMarker.Auto();
                var model = Instantiate(modelPrefab, transform, false);
                bool childModel = modelPrefab.name.IndexOf("Child", System.StringComparison.OrdinalIgnoreCase) >= 0;
                model.name = "Visual";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                // T-FARM-NPC01: FarmerChildCloakScarf нормализован как взрослый (T-CHAR-RES01) —
                // уменьшаем только детские модели, чтобы ребёнок не был с взрослого роста.
                if (config.childModelScale > 0f && childModel)
                {
                    model.transform.localScale = Vector3.one * config.childModelScale;
                }
                _visual = model.transform;
                _visualRestLocalPos = _visual.localPosition;
                _visualRestLocalRot = _visual.localRotation;
                _animator = model.GetComponentInChildren<Animator>(true);
            }
            if (_animator == null) _animator = GetComponentInChildren<Animator>(true);
            if (_animator != null)
            {
                _animator.applyRootMotion = false;
                // T-JITTER-NPC (29.11): CullCompletely замораживал позу, пока рендерер не виден,
                // и отпускал её рывком (до 27 мм за кадр в зонде).
                // T-PERF65: CullUpdateTransforms вместо AlwaysAnimate — стейт-машина и параметры
                // обновляются всегда (поза при возврате в кадр актуальна), а кости вне кадра не пишутся.
                // Гранты директора и так держат аниматор только внутри animatorRadius.
                _animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                if (animatorController != null) _animator.runtimeAnimatorController = animatorController;
                int flags = GetAnimatorParamFlags(_animator, animatorController);
                _hasSpeedParam = (flags & ParamFlagSpeed) != 0;
                _hasDamageParam = (flags & ParamFlagDamage) != 0;
                _hasDeathParam = (flags & ParamFlagDeath) != 0;
                _hasAttackParam = (flags & ParamFlagAttack) != 0;
            }

            _visualRenderers = _visual != null
                ? _visual.GetComponentsInChildren<Renderer>(true)
                : GetComponentsInChildren<Renderer>(true);
            // Нейм-плейт в LOD-списке не участвует: у него своя видимость по nameplateRadius.
            _renderers = _visualRenderers;

            // T-CROWD-HIT01: цель урона на этом же теле (данные HP без NetworkObject).
            // Добавляется в рантайме, а не в префабе: префаб под .gitignore, код обязан работать сам.
            _hitProxy = GetComponent<CrowdHitProxy>();
            if (_hitProxy == null) _hitProxy = gameObject.AddComponent<CrowdHitProxy>();
            _hitColliders = GetComponentsInChildren<CapsuleCollider>(true);
            _visualBuilt = true;
        }

        /// <summary>Готовит NPC: визуал (один раз на объект), аниматор, личность, агент, дом.</summary>
        public void Initialize(
            PrimumNpcCrowdDirector director,
            PrimumCrowdConfig config,
            NpcDefinition definition,
            string crowdId,
            ulong hitTargetId,
            string houseId,
            string chunkId,
            Vector3 homeLocal,
            Vector3 spawnWorld,
            GameObject modelPrefab,
            RuntimeAnimatorController animatorController,
            float phaseOffsetSeconds)
        {
            if (_initialized) return;
            bool reuse = _hasEverInitialized;
            _hasEverInitialized = true;
            _initialized = true;

            _director = director;
            _config = config;
            HouseId = houseId ?? string.Empty;
            ChunkId = chunkId ?? string.Empty;
            _homeLocal = homeLocal;
            _aggroActive = false;
            _aggroAttackerId = 0UL;
            _aggroUntil = 0f;
            _nextAttackAt = 0f;
            _aggroRepathAt = 0f;
            _aggroHasPrevThreat = false;
            _parkedForRebase = false;
            _state = State.Idle;
            _animSpeed = 0f;
            _groundAligned = false;

            if (!_visualBuilt) BuildVisual(config, modelPrefab, animatorController);
            // Пивот rigged-моделей внутри голеней — без подъёма NPC уходят в мостовую.
            // При повторном подъёме из пула снимаем прошлый подъём до нового замера.
            if (_visual != null)
            {
                _visual.localPosition = _visualRestLocalPos;
                _visual.localRotation = _visualRestLocalRot;
            }
            if (_animator != null)
            {
                _animator.enabled = true;
                if (reuse)
                {
                    // Пуловое тело: сбросить залипшие триггеры/состояние прошлой жизни.
                    _animator.Rebind();
                }
                if (animatorController != null) _animator.runtimeAnimatorController = animatorController;
            }
            _visualActive = true;
            _animatorActive = _animator != null;
            _nameplateActive = false;
            if (_renderers != null)
                for (int i = 0; i < _renderers.Length; i++)
                    if (_renderers[i] != null) _renderers[i].enabled = true;
            if (_animator != null && _hasSpeedParam) _animator.SetFloat(SpeedParam, 0f);

            // Позиция и агент. Агент в шаблоне выключен — включаем только на навмеше.
            transform.position = spawnWorld;
            transform.rotation = Quaternion.identity;
            if (_agent != null)
            {
                _agent.acceleration = config.acceleration;
                _agent.angularSpeed = config.angularSpeed;
                _agent.stoppingDistance = config.stoppingDistance;
                _agent.autoBraking = true;
                _agent.autoRepath = true;
                _agent.radius = 0.5f;
                _agent.height = 2f;
                _agent.speed = config.walkSpeedMin;
                // Avoidance гасим на стресс-тирах (директор решает по размеру толпы):
                // с 300+ агентов локальный steering стоит дороже, чем приносит пользы.
                bool avoidanceOff = config.disableAvoidance || (director != null && director.AvoidanceDisabled);
                _agent.obstacleAvoidanceType = avoidanceOff
                    ? ObstacleAvoidanceType.NoObstacleAvoidance
                    : ObstacleAvoidanceType.LowQualityObstacleAvoidance;
                _agent.enabled = true;
                if (_agent.isOnNavMesh) _agent.Warp(spawnWorld);
            }
            SetHitCollidersEnabled(true);

            _speed = Random.Range(config.walkSpeedMin, config.walkSpeedMax);
            if (_agent != null) _agent.speed = _speed;

            _idleUntil = Time.time + Random.Range(config.idleMinSeconds, config.idleMaxSeconds) + phaseOffsetSeconds * 0.25f;
            _nextTick = Time.time + phaseOffsetSeconds;

            // Личность: NpcController регистрирует NPC в своём реестре → работает E-key пайплайн.
            // crowdId уникальный на тело (T-CROWD-ID): базовый definition делят много тел.
            if (_npcController != null)
            {
                _npcController.enabled = true;
                _npcController.ResetInteractionState();
                _npcController.SetDefinition(definition, _nameplate, crowdId);
                NpcId = _npcController.NpcId;
            }
            else if (definition != null)
            {
                NpcId = definition.npcId;
            }

            if (_nameplate != null)
            {
                _nameplate.text = definition != null ? definition.displayName : name;
                // T-CROWD-PERF: НЕ активируем нейм-плейт на спавне. В префабе Nameplate теперь
                // неактивен (иначе Instantiate платил TMP OnEnable/Layout на КАЖДОГО NPC —
                // замер 06-21-04: ~182 КиБ GC/кадр только на TMP OnEnable спавнов), а прежний
                // SetActive(true) здесь сразу же дёргал OnEnable обратно и тут же гасился LOD'ом.
                // Видимостью целиком управляет ApplyVisualLod по nameplateRadius.
                _nameplateActive = false;
                if (_nameplate.gameObject.activeSelf) _nameplate.gameObject.SetActive(false);
            }

            _hitProxy.Initialize(this, director, 30, hitTargetId);

            AlignVisualToGround();
            PlaceNameplateAboveHead();
            _groundAlignAt = Time.time + 1f;

            // T-PERF69: если камера уже известна — сразу считаем LOD по ней, а не по своей
            // позиции (иначе пуловое тело на 30–60 м на миг включало нейм-плейт «в упор»).
            Vector3 lodCameraPosition = transform.position;
            if (director != null && director.CameraLodValid && director.CameraTransform != null)
                lodCameraPosition = director.CameraTransform.position;
            ApplyVisualLod(lodCameraPosition, false);
        }

        /// <summary>
        /// T-PERF69: вернуть тело в пул. Снимаем прокси с боя/наведения, гасим агента,
        /// коллайдеры и регистрацию NpcController; сам GameObject выключает директор.
        /// </summary>
        public void DeactivateForPool()
        {
            if (_hitProxy != null) _hitProxy.Deactivate();
            if (_npcController != null) _npcController.ResetInteractionState();
            if (_agent != null)
            {
                if (_agent.isOnNavMesh) _agent.ResetPath();
                _agent.enabled = false;
            }
            SetHitCollidersEnabled(false);
            if (_nameplate != null && _nameplate.gameObject.activeSelf)
                _nameplate.gameObject.SetActive(false);
            _initialized = false;
            _aggroActive = false;
            _aggroAttackerId = 0UL;
            _aggroUntil = 0f;
            _aggroHasPrevThreat = false;
            _parkedForRebase = false;
            _state = State.Idle;
            _animSpeed = 0f;
            _groundAligned = false;
            _visualActive = false;
            _animatorActive = false;
            _nameplateActive = false;
        }

        /// <summary>Вызывается директором по фазовому расписанию.</summary>
        public void Tick(float now, Vector3 cameraPosition)
        {
            if (!_initialized || _agent == null) return;

            // Через секунду аниматор уже дал позу Idle — выравниваем по ней, а не по bind pose.
            if (!_groundAligned && now >= _groundAlignAt)
            {
                _groundAligned = true;
                AlignVisualToGround();
                PlaceNameplateAboveHead();
            }

            // T-PERF64 (A2 фаза B): дальние тела паркуем существующей ребейз-машиной (ParkAgent):
            // агент выключен, решений нет; пробуждение — веткой isOnNavMesh ниже (TryRestoreParkedAgent).
            bool cameraKnown = _director != null && _director.CameraLodValid;
            float visualSqr = _config != null ? _config.visualRadius * _config.visualRadius : 160000f;
            if (cameraKnown && (transform.position - cameraPosition).sqrMagnitude > visualSqr && !_aggroActive)
            {
                if (_agent.enabled) { ParkAgent(); SetHitCollidersEnabled(false); }
                else if (!_parkedForRebase) _parkedForRebase = true;
                ApplyVisualLod(cameraPosition, true);
                return;
            }
            SetHitCollidersEnabled(true); // T-PERF65: проснулись — капсулы обратно в broadphase

            if (!_agent.isOnNavMesh)
            {
                // Слетел с навмеша (сдвиг корня мира / пересборка навмеша): сам агент не вернётся,
                // без этого он навсегда замирает на месте и копит ошибки в консоль.
                // Запаркованного ребейзом агента будит отдельный путь: ReLandOnNavMesh на выключенном
                // агенте — no-op, Warp по нему даёт нативное "Failed to create agent".
                if (_parkedForRebase) TryRestoreParkedAgent();
                else ReLandOnNavMesh();
                ApplyVisualLod(cameraPosition, true);
                return;
            }

            if (_agent.isOnNavMesh)
            {
                // T-CROWD-HIT03: агро-лиз перехватывает обычную прогулку (TickAggro сам ведёт
                // тело: погоня/удары/демоушн по TTL и лишу дома).
                bool aggroHandled = _aggroActive && TickAggro(now);
                if (!aggroHandled && _state == State.Idle)
                {
                    if (now >= _idleUntil) ChooseTarget(now);
                }
                else if (!aggroHandled)
                {
                    bool arrived = !_agent.pathPending && _agent.remainingDistance <= _agent.stoppingDistance + 0.2f;
                    if (arrived)
                    {
                        EnterIdle(now);
                    }
                    else if (_agent.pathStatus == NavMeshPathStatus.PathInvalid)
                    {
                        EnterIdle(now);
                    }
                    else if (!_agent.pathPending && _agent.velocity.sqrMagnitude < 0.0025f)
                    {
                        // Стоим на месте слишком долго, хотя должны идти → пере-выбор цели.
                        if (now - _movingSince > 4f) EnterIdle(now);
                    }
                    else
                    {
                        _movingSince = now;
                    }
                }

                if (_animator != null && _animator.enabled && _hasSpeedParam)
                {
                    // Скорость берём только в движении: в Idle агент уже ResetPath, и его
                    // velocity — чистый шум вокруг нуля.
                    float v = _state == State.Moving ? _agent.velocity.magnitude : 0f;
                    if (v < AnimSpeedDeadZone) v = 0f;
                    _animSpeed = Mathf.Lerp(_animSpeed, v, 1f - Mathf.Exp(-AnimSpeedSmoothing * Time.deltaTime));
                    // Не клампим в 1: blendtree толпы теперь Idle@0 / Walk@1 / Run@4.3 (параметр = v/1.4:
                    // ходьба ≈1, погоня 6 м/с ≈ 4.3). Без Run в контроллере значение >1 экстраполирует Walk — как раньше.
                    _animator.SetFloat(SpeedParam, Mathf.Clamp(_animSpeed / Mathf.Max(0.1f, _config.walkAnimReferenceSpeed), 0f, 4.3f));
                }
            }

            ApplyVisualLod(cameraPosition, true);
        }

        private void ChooseTarget(float now)
        {
            if (_config == null || _director == null || _director.WorldRoot == null) return;
            if (!_agent.isOnNavMesh) return;

            Vector3 homeWorld = _director.WorldRoot.TransformPoint(_homeLocal);
            float radius = Random.value < _config.farWanderChance ? _config.wanderRadiusFar : _config.wanderRadiusNear;

            for (int attempt = 0; attempt < 4; attempt++)
            {
                Vector2 circle = Random.insideUnitCircle * radius;
                if (circle.sqrMagnitude < _config.minRadiusFromHome * _config.minRadiusFromHome)
                    circle = circle.normalized * _config.minRadiusFromHome;

                Vector3 candidate = homeWorld + new Vector3(circle.x, 0f, circle.y);
                if (!NavMesh.SamplePosition(candidate, out var hit, 6f, NavMesh.AllAreas)) continue;
                if ((hit.position - homeWorld).sqrMagnitude > (radius + 8f) * (radius + 8f)) continue;

                _targetLocal = _director.WorldRoot.InverseTransformPoint(hit.position);
                _agent.speed = _speed;
                if (_agent.SetDestination(hit.position))
                {
                    _state = State.Moving;
                    _movingSince = now;
                    return;
                }
            }

            // Не нашли точку — просто постоять ещё немного.
            EnterIdle(now);
        }

        private void EnterIdle(float now)
        {
            _state = State.Idle;
            // ResetPath на агенте вне навмеша — ошибка в консоль ("can only be called on an active agent
            // that has been placed on a NavMesh"): сразу после сдвига WorldRoot_0_0 агент на кадр-два
            // оказывается вне пере-запечённого навмеша. Сажаем его обратно отдельно (ReLandOnNavMesh).
            if (_agent != null && _agent.isOnNavMesh) _agent.ResetPath();
            if (_config != null) _idleUntil = now + Random.Range(_config.idleMinSeconds, _config.idleMaxSeconds);
        }

        /// <summary>
        /// Пивот rigged-моделей лежит внутри голеней (замерено: ступни на 0.075–0.313 м ниже пивота),
        /// поэтому после спавна модель садилась бы в мостовую. Поднимаем Visual так, чтобы
        /// низ меша совпал с землёй под NPC.
        /// </summary>
        private void AlignVisualToGround()
        {
            if (_visual == null) return;
            if (!TryGetVisualVerticalBounds(out float bottom, out _)) return;

            float lift = ResolveGroundY() - bottom;
            if (Mathf.Abs(lift) < 0.005f) return;

            float parentScaleY = Mathf.Max(0.0001f, transform.lossyScale.y);
            var lp = _visual.localPosition;
            _visual.localPosition = new Vector3(lp.x, lp.y + lift / parentScaleY, lp.z);
        }

        /// <summary>
        /// Земля берётся по реальной геометрии под NPC, а не по y агента: навмеш Recast квантован
        /// вокселями и висит над мостовой (замерено на 120 домах PRIMUM: медиана 0.24 м, до 0.3 м),
        /// поэтому выровненные по нему ступни визуально парят в воздухе. Свои коллайдеры (триггеры)
        /// пропускаем и берём самую верхнюю поверхность ниже пуза — то, на чём NPC реально стоит.
        /// </summary>
        private float ResolveGroundY()
        {
            Vector3 origin = transform.position + Vector3.up * 0.6f;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, GroundHits, 1.8f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                var hit = GroundHits[i];
                if (hit.collider == null) continue;
                if (hit.collider.transform.IsChildOf(transform)) continue;
                if (hit.collider is CharacterController) continue;   // игрок/живые актёры
                if (hit.collider.attachedRigidbody != null) continue; // динамика: корабли, грузы, бочки
                if (hit.point.y > best) best = hit.point.y;
            }
            return best == float.MinValue ? transform.position.y : best;
        }

        /// <summary>Нейм-плейт — над головой конкретной модели, а не на фиксированной высоте.</summary>
        private void PlaceNameplateAboveHead()
        {
            if (_nameplate == null) return;
            if (!TryGetVisualVerticalBounds(out _, out float top)) return;

            float parentScaleY = Mathf.Max(0.0001f, transform.lossyScale.y);
            float localTop = (top - transform.position.y) / parentScaleY;
            var lp = _nameplate.transform.localPosition;
            _nameplate.transform.localPosition = new Vector3(lp.x, localTop + 0.35f, lp.z);
        }

        private bool TryGetVisualVerticalBounds(out float bottom, out float top)
        {
            bottom = 0f;
            top = 0f;
            if (_visualRenderers == null || _visualRenderers.Length == 0) return false;

            bool has = false;
            for (int i = 0; i < _visualRenderers.Length; i++)
            {
                var r = _visualRenderers[i];
                if (r == null || !r.enabled) continue;

                var b = r.bounds;
                if (!has)
                {
                    bottom = b.min.y;
                    top = b.max.y;
                    has = true;
                }
                else
                {
                    if (b.min.y < bottom) bottom = b.min.y;
                    if (b.max.y > top) top = b.max.y;
                }
            }
            return has;
        }

        private void ApplyVisualLod(Vector3 cameraPosition, bool animate)
        {
            // T-PERF25: камера LOD может быть неизвестна — риг SpringArmCamera ещё не заспавнен,
            // а Camera.main отдаёт статичную MainCamera BootstrapScene в сотнях километров от
            // города. По такой позиции LOD гасит ВСЕХ NPC сразу («толпа пропала»), поэтому в этом
            // состоянии считаем всех видимыми: лучше лишний визуал, чем пустая улица.
            //
            // T-CROWD-PERF (10.12.2026): fail-open оставлен ТОЛЬКО визуалу. Аниматор и нейм-плейт
            // при неизвестной камере — fail-closed: при sqr=0 все заспавненные до рига NPC иначе
            // считаются «в радиусе» и платят полную анимацию + TMP Layout (замер 06-21-04: спавн
            // идёт до хоста, т.е. сотни NPC; толпа за меню не видна, поза оживёт с появлением рига).
            // Плюс гистерезис ×1.15 на включение/выключение: без него NPC на границе радиуса
            // дёргают renderer.enabled/animator.enabled/SetActive каждый свой тик
            // (в замере Deactivate нейм-плейтов — 1,34 мс/кадр внутри бюджета тиков директора).
            bool cameraKnown = _director == null || _director.CameraLodValid;
            float sqr = cameraKnown ? (cameraPosition - transform.position).sqrMagnitude : 0f;

            bool showVisual = !cameraKnown
                ? true
                : ResolveLodShown(_visualActive, sqr, _config.visualRadius);
            if (showVisual != _visualActive && _renderers != null)
            {
                using var visibilitySample = (showVisual ? ShowModelMarker : HideModelMarker).Auto();
                _visualActive = showVisual;
                for (int i = 0; i < _renderers.Length; i++)
                    if (_renderers[i] != null) _renderers[i].enabled = showVisual;
            }

            // На больших тирах директор сужает радиус аниматора (10000 → 60 м): анимация — самый дорогой LOD.
            // T-CROWD-PERF03: поверх радиуса — бюджет директора (анимируются только N ближайших тел).
            float animatorRadius = _director != null ? _director.AnimatorRadius : _config.animatorRadius;
            bool showAnimator = cameraKnown
                && ResolveLodShown(_animatorActive, sqr, animatorRadius)
                && (_director == null || _director.AnimatorGranted(this));
            if (showAnimator != _animatorActive && _animator != null)
            {
                _animatorActive = showAnimator;
                _animator.enabled = showAnimator;
            }

            bool showPlate = cameraKnown && ResolveLodShown(_nameplateActive, sqr, _config.nameplateRadius);
            if (_nameplate != null)
            {
                // Источник правды по плейту — фактическая активность объекта (префаб стартует
                // неактивным), а не кэш-флаг: иначе рассинхрон префаба тихо оставит плейты вкл.
                _nameplateActive = showPlate;
                if (_nameplate.gameObject.activeSelf != showPlate) _nameplate.gameObject.SetActive(showPlate);
            }

            if (animate && showPlate && _nameplate != null && _director != null && _director.CameraTransform != null)
            {
                // Писать поворот каждый тик — грязный трансформ в TransformChangeSystem даже
                // стоящей камеры; при неподвижной камере пропускаем.
                var targetRotation = _director.CameraTransform.rotation;
                if (_nameplate.transform.rotation != targetRotation)
                    _nameplate.transform.rotation = targetRotation;
            }
        }

        /// <summary>
        /// Гистерезис LOD: включённое состояние гаснет на 1.15× радиуса, выключенное зажигается
        /// точно на радиусе. Граничные NPC перестают дёргать enabled/SetActive на каждом тике.
        /// </summary>
        private static bool ResolveLodShown(bool currentlyShown, float sqrDistance, float radius)
        {
            float limit = currentlyShown ? radius * 1.15f : radius;
            return sqrDistance <= limit * limit;
        }

        /// <summary>
        /// T-CROWD-HIT03: промоут в бойца на лизу (директор решает по бюджету). Регистрация
        /// атакующим — на сервере; визуальный флинч Damage — как в ReactToHit.
        /// </summary>
        public void PromoteToFight(ulong attackerId, Vector3 threatWorldPos)
        {
            // attackerId==0 допустим: на хосте это локальный игрок (см. CrowdHitProxy.ResolveAttackerPosition).
            if (!_initialized) return;
            _aggroActive = true;
            _aggroOriginWorld = transform.position;
            _aggroAttackerId = attackerId;
            _aggroUntil = Time.time + AggroLeaseSeconds;
            _nextAttackAt = 0f;
            _aggroRepathAt = 0f;
            if (_hitProxy != null) _hitProxy.TryRegisterAttacker();

            // T-CROWD-HIT08: в агро диалог недоступен — выключенный NpcController снимается
            // из реестра (OnDisable), FindNearest/серверный Find его не видят.
            if (_npcController != null) _npcController.enabled = false;

            if (_hasDamageParam && _animator != null && _animator.enabled && _animatorActive)
                _animator.SetTrigger(DamageParam);
            FaceToward(threatWorldPos);
        }

        private const float AggroLeaseSeconds = 15f;
        private const float AggroAttackRange = 2.2f;
        private const float AggroLeashMeters = 50f;
        private const float AggroEngageRange = 25f;
        private const float AggroRepathInterval = 0.5f;

        // T-CROWD-HIT06: скорость погони. Игрок ходит 5 м/с, бежит 10 (NetworkPlayer.walkSpeed/runSpeed);
        // прежние _speed*1.6 ≈ 2.2 м/с физически не догоняли даже идущего пешком (репорт «не гонятся»,
        // при этом в радиусе били исправно). 6 м/с — между ходьбой и бегом: пешком не уйти, спринтом — можно.
        private const float AggroChaseSpeed = 6.0f;
        private const float AggroChaseAcceleration = 24f;

        /// <summary>Возвращает true, если агро активно и тик обработан здесь (погоня/стойка/удар).</summary>
        private bool TickAggro(float now)
        {
            if (now >= _aggroUntil) { Demote(now); return false; }

            Vector3 threatPos = ResolveThreatPosition();
            if (threatPos == Vector3.zero) { Demote(now); return false; }

            // Оценка скорости угрозы по прошлому тику — предикт точки погони на ~0,5 с вперёд.
            Vector3 threatVel = Vector3.zero;
            if (_aggroHasPrevThreat && now > _aggroPrevThreatAt)
            {
                threatVel = (threatPos - _aggroPrevThreatPos) / (now - _aggroPrevThreatAt);
                if (threatVel.sqrMagnitude > 144f) threatVel = threatVel.normalized * 12f;
            }
            _aggroPrevThreatPos = threatPos;
            _aggroPrevThreatAt = now;
            _aggroHasPrevThreat = true;

            // Лиш от ТОЧКИ БОЯ (позиция при промоуте): раньше мерился от дома-спавна — соседи
            // с разнесёнными домами отваливались раньше жертвы («следуют не все»).
            if ((threatPos - _aggroOriginWorld).sqrMagnitude > AggroLeashMeters * AggroLeashMeters)
            {
                Demote(now);
                return false;
            }

            float distSqr = (threatPos - transform.position).sqrMagnitude;

            // Цель рядом — бой идёт: лиза скользяще продлевается, агро не спадает посреди погони.
            if (distSqr < AggroEngageRange * AggroEngageRange)
                _aggroUntil = now + AggroLeaseSeconds;
            if (distSqr > AggroAttackRange * AggroAttackRange)
            {
                // Погоня: цель — предикт позиции игрока + снэп к навмешу (игрок может стоять вне меша).
                // Без предикта и с автоторможением у устаревшей точки агент тормозил-стартовал и
                // отставал от идущего игрока (репорт 10.12.2026 «отстают очень быстро»).
                bool arrivedAtStaleDest = !_agent.pathPending
                    && _agent.remainingDistance <= _agent.stoppingDistance + 0.5f;
                if (now >= _aggroRepathAt || _state != State.Moving || arrivedAtStaleDest)
                {
                    _aggroRepathAt = now + AggroRepathInterval;
                    Vector3 predicted = threatPos + threatVel * 0.5f;
                    Vector3 dest = NavMesh.SamplePosition(predicted, out var land, 4f, NavMesh.AllAreas)
                        ? land.position
                        : predicted;
                    if (_agent.SetDestination(dest))
                    {
                        _state = State.Moving;
                        _movingSince = now;
                    }
                }
                _agent.speed = AggroChaseSpeed;
                _agent.acceleration = AggroChaseAcceleration;
                _agent.autoBraking = false;
                return true;
            }

            // В радиусе: стоим, смотрим в угрозу, бьём по кулдауну источника (1,5 с в CombatServer).
            if (_state == State.Moving) EnterIdle(now);
            _agent.speed = _speed;
            _agent.autoBraking = true;
            if (_config != null) _agent.acceleration = _config.acceleration;
            FaceToward(threatPos);

            if (now >= _nextAttackAt)
            {
                _nextAttackAt = now + 1.5f;
                _aggroUntil = now + AggroLeaseSeconds; // удар продлевает лизу
                if (_hasAttackParam && _animator != null && _animator.enabled && _animatorActive)
                    _animator.SetTrigger(AttackParam);
                // Серверный тракт прежний: CombatServer сам проверит кулдаун/дистанцию/LOS.
                // Цель — реальный targetId игрока (при id==0 на хосте резолвится из PlayerTarget).
                if (ProjectC.Combat.CombatServer.Instance != null && _hitProxy != null)
                    ProjectC.Combat.CombatServer.Instance.ResolveAttack(
                        _hitProxy.GetAttackerId(),
                        CrowdHitProxy.ResolveAttackerTargetId(_aggroAttackerId),
                        0UL);
            }
            return true;
        }

        private void Demote(float now)
        {
            _aggroActive = false;
            _aggroAttackerId = 0UL;
            _aggroUntil = 0f;
            // Диалог снова доступен ПОСЛЕ снятия агро-флага (OnEnable вернёт тело в реестр).
            if (_npcController != null) _npcController.enabled = true;
            if (_hitProxy != null) _hitProxy.UnregisterAttacker();
            _aggroHasPrevThreat = false;
            _agent.speed = _speed;
            _agent.autoBraking = true;
            if (_config != null) _agent.acceleration = _config.acceleration;
            EnterIdle(now);
        }

        private Vector3 ResolveThreatPosition()
            => CrowdHitProxy.ResolveAttackerPosition(_aggroAttackerId);

        private void FaceToward(Vector3 worldPos)
        {
            Vector3 to = worldPos - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(to.normalized);
        }

        /// <summary>
        /// T-CROWD-HIT01: живой удар получен (серверная сторона прокси уже списала HP).
        /// Реакция: флинч-анимация Damage (если контроллер её умеет и аниматор включён LOD'ом —
        /// иначе триггер залипнет и сработает позже) + немедленное бегство от угрозы;
        /// штатный тик сам приведёт тело в Idle по прибытии.
        /// </summary>
        public void ReactToHit(Vector3 threatWorldPos)
        {
            if (!_initialized || _agent == null || !_agent.isOnNavMesh) return;

            if (_hasDamageParam && _animator != null && _animator.enabled && _animatorActive)
                _animator.SetTrigger(DamageParam);

            // Угроза не разрешилась (не игрок/окружение): флинч без бегства «от нуля мира».
            if (threatWorldPos == Vector3.zero) return;

            Vector3 away = transform.position - threatWorldPos;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = -transform.forward * 4f;
            else away = away.normalized * 18f;

            Vector3 candidate = transform.position + away;
            if (!NavMesh.SamplePosition(candidate, out var hit, 8f, NavMesh.AllAreas)) return;

            _targetLocal = _director != null && _director.WorldRoot != null
                ? _director.WorldRoot.InverseTransformPoint(hit.position)
                : hit.position;
            _agent.speed = _speed;
            if (_agent.SetDestination(hit.position))
            {
                _state = State.Moving;
                _movingSince = Time.time;
            }
        }

        /// <summary>
        /// T-CROWD-HIT01: HP прокси исчерпан — смерть тела. Если контроллер умеет Death —
        /// аниматор принудительно включается на время падения, агент останавливается,
        /// директор деспавнит тело с задержкой (труп). Без Death в контроллере — мгновенный деспавн.
        /// </summary>
        public void HandleKilled(ulong attackerId)
        {
            _aggroActive = false;
            _aggroAttackerId = 0UL;
            if (_hitProxy != null) _hitProxy.UnregisterAttacker();
            // Труп не должен попадать в диалог за 2,5 с лёжки.
            if (_npcController != null) _npcController.enabled = false;

            bool playDeath = _hasDeathParam && _animator != null;
            if (playDeath)
            {
                if (_agent != null && _agent.isOnNavMesh) _agent.ResetPath();
                _state = State.Idle;
                _animator.enabled = true;
                _animatorActive = true;
                _animator.SetTrigger(DeathParam);
            }
            if (_nameplate != null && _nameplate.gameObject.activeSelf)
                _nameplate.gameObject.SetActive(false);
            _nameplateActive = false;

            if (_director != null) _director.OnCrowdNpcKilled(this, playDeath);
            else Destroy(gameObject);
        }

        /// <summary>
        /// Floating Origin: корень мира сдвинулся. Дом и цель — в локальных координатах, поэтому
        /// достаточно сбросить внутренний путь агента и при необходимости выдать цель заново.
        /// </summary>
        public void ApplyWorldRebase()
        {
            if (!_initialized || _agent == null) return;

            // T-PERF06/4 закрыт замером J. Проба писала строку на каждый аномальный ребейз (84 строки
            // на один сдвиг — все на primum_crowd_*), и данные из неё уже ответили на вопрос:
            //   • парковка штатная: на кадре сдвига меша в 4 м ещё нет (sample4m=False в 84/84),
            //     навмеш переезжает вместе с WorldRoot_0_0 на кадр-два позже;
            //   • восстановление достижимо: сразу после ParkAgent (enabled=False) агент отдаёт
            //     isOnNavMesh = False (поле onAfter в тех же строках), значит Tick заходит в ветку
            //     !isOnNavMesh и зовёт TryRestoreParkedAgent до появления меша.
            // Поэтому проба удалена: строки больше не нужны, а в редакторе каждая стоит килобайты мусора.

            // Навмеш переезжает вместе с WorldRoot_0_0 НЕ в тот же кадр: сразу после сдвига под телом
            // агента меша может ещё не быть. Warp по «сырой» позиции в этом состоянии отцепляет агента
            // и даёт нативное "Failed to create agent" (замер 12-52-39: 38 из 38 ребейзов, меша в 4 м нет).
            // Поэтому Warp идёт только на найденный меш, иначе агент паркуется до восстановления в Tick.
            if (!TryRefreshAgentOnNavMesh())
            {
                return;
            }

            if (_state != State.Moving || _director == null || _director.WorldRoot == null) return;

            Vector3 world = _director.WorldRoot.TransformPoint(_targetLocal);
            if (NavMesh.SamplePosition(world, out var hit, RebaseSampleRadius, NavMesh.AllAreas))
                _agent.SetDestination(hit.position);
            else
                EnterIdle(Time.time);
        }

        /// <summary>
        /// Ставит агента на меш по текущей позиции. false — меша в радиусе зонда нет, агент запаркован
        /// (Tick вернёт его сам, когда меш окажется под телом).
        /// </summary>
        private bool TryRefreshAgentOnNavMesh()
        {
            if (_agent == null) return false;
            if (!_agent.enabled) { _parkedForRebase = true; return false; } // ждём Tick, второй раз не паркуем

            if (NavMesh.SamplePosition(transform.position, out var land, RebaseSampleRadius, NavMesh.AllAreas))
            {
                if (_agent.isOnNavMesh) _agent.ResetPath();
                _agent.Warp(land.position);
                if (_agent.isOnNavMesh) return true;
            }

            ParkAgent();
            return false;
        }

        // T-PERF65: капсулы тела вне broadphase, пока тело запарковано (игрок рядом не бывает).
        private void SetHitCollidersEnabled(bool enabled)
        {
            if (_hitColliders == null) return;
            for (int i = 0; i < _hitColliders.Length; i++)
                if (_hitColliders[i] != null) _hitColliders[i].enabled = enabled;
        }

        /// <summary>Гасит агента вне меша: включённый агент копит ошибки и не даёт себя вернуть.</summary>
        private void ParkAgent()
        {
            if (_agent == null) return;
            if (_agent.isOnNavMesh) _agent.ResetPath();
            _agent.enabled = false;
            _parkedForRebase = true;
        }

        /// <summary>Возвращает запаркованного агента на меш: тело садится на меш до включения агента.</summary>
        private void TryRestoreParkedAgent()
        {
            if (!_parkedForRebase || _agent == null) return;
            if (!NavMesh.SamplePosition(transform.position, out var land, RebaseSampleRadius, NavMesh.AllAreas)) return;
            transform.position = land.position;
            _agent.enabled = true;
            _parkedForRebase = !_agent.isOnNavMesh;
        }

        /// <summary>Возвращает агента на навмеш по текущей позиции (после сдвига Floating Origin).</summary>
        private void ReLandOnNavMesh()
        {
            if (_agent == null || !_agent.enabled) return;
            if (!NavMesh.SamplePosition(transform.position, out var land, RebaseSampleRadius, NavMesh.AllAreas)) return;
            _agent.Warp(land.position);
        }

        /// <summary>Проверка инварианта «≤4 на дом» для отчётности директора.</summary>
        public void SetNextTick(float nextTick) => _nextTick = nextTick;

        public bool ReadyForTick(float now) => now >= _nextTick;
    }
}
