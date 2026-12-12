// Project C: Skills/Battle — T-INP-01
// SkillInputService: единая точка "нажата кнопка → выполнить навык".
// Owner-only локальный сервис (НЕ NetworkBehaviour). Живёт на NetworkPlayer.
//
// Что делает:
//   - TryActivate(slot) — единая точка входа для ЛКМ/ПКМ/1-4/Q-E-R.
//   - _slotToSkillId[slot] = skillId (настраивается в CharacterWindow или SO).
//   - Cooldown per-slot per-client (локальный, для отзывчивости UI; сервер имеет свой в CombatServer).
//   - Триггерит Animator с правильным animationTrigger (по умолчанию "Attack").
//   - Отправляет server-RPC через CombatServer.RequestAttackRpc.
//
// Backward-compat:
//   - TryActivate возвращает false если slot пуст, нет NetworkPlayer, нет CombatServer.
//   - Не ломает существующий K-attack код в NetworkPlayer.Update — вызывающий решает, что делать.
//
// Design: docs/Character/Skills/AUDIT_2026-06-26_CURRENT_STATE_AND_NEXT_STEPS.md §3.O-7 + §4.

using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;
using ProjectC.Audio;  // T-SOUND14: PlayerVocalAudio
using ProjectC.Combat;
using ProjectC.Combat.Client;  // T-HIGHLIGHT-01: TargetHighlightService
using ProjectC.Combat.Core;
using ProjectC.Equipment;  // T-INP-09: EquipmentClientState для GetActiveWeapon()
using ProjectC.Player;  // NetworkPlayer
using ProjectC.Input;  // InputBindingsRuntime
using ProjectC.Items;  // ItemType, InventoryWorld
using ProjectC.Items.Client;  // InventoryClientState
using ProjectC.Skills.Vfx;  // T-VFX01: SkillVfxService
using ProjectLog = ProjectC.Core.ProjectLog;

namespace ProjectC.Skills
{
    /// <summary>
    /// Слот для skill activation. Mapping хранится в <see cref="SkillInputService"/>._slotToSkillId.
    /// Primary/Secondary = ЛКМ/ПКМ (или K-fallback). Slot1..Slot4 = клавиши 1..4 (или Q/E/R/F — настраивается).
    /// </summary>
    public enum SkillInputSlot : byte
    {
        None = 0,
        Primary = 1,      // ЛКМ (или K-fallback)
        Secondary = 2,    // ПКМ (блок/парирование)
        Slot1 = 10,
        Slot2 = 11,
        Slot3 = 12,
        Slot4 = 13,
    }

    /// <summary>
    /// Локальный (owner-only) сервис: ввод → RPC + локальная анимация.
    /// НЕ NetworkBehaviour. НЕ scene-placed. Создаётся на NetworkPlayer.IsOwner.
    /// </summary>
    public class SkillInputService : MonoBehaviour
    {
        public static SkillInputService Instance { get; private set; }

        [Header("Animation")]
        [Tooltip("Default animator trigger для атаки. SkillNodeConfig.attackAnimationTrigger перекрывает, если задан.")]
        [SerializeField] private string _defaultAttackTrigger = "Attack";

        // slot → skillId. Настраивается через CharacterWindow (drag-and-drop) или SO.
        private readonly System.Collections.Generic.Dictionary<SkillInputSlot, string> _slotToSkillId
            = new System.Collections.Generic.Dictionary<SkillInputSlot, string>();

        // Per-slot cooldown (локальный, для UI responsiveness). Серверный cooldown — в CombatServer.
        private readonly System.Collections.Generic.Dictionary<SkillInputSlot, float> _slotCooldownUntil
            = new System.Collections.Generic.Dictionary<SkillInputSlot, float>();

        // T-CB20 S3: монотонный seq исполнения каста (группирует точки броска одного каста, задел под реконсиляцию).
        private ulong _nextCastSeq;

        // T-CB20/UX-14: подписка на серверные отказы боя (CombatClientState.OnAttackError) с дебаунсом тостов.
        private bool _attackErrorSubscribed;
        private float _lastAttackErrorToastTime = -10f;

        // Текущий target finder. NetworkPlayer задаёт свой (например "nearest NpcTarget в 15м").
        // Signature: returns ulong targetId (0 = no target).
        // Используем System.Func<ulong> вместо custom delegate — упрощает lambda conversion.
        public System.Func<ulong> TargetFinder;

        // Animator cache (lazy resolve).
        private Animator _animator;
        private NetworkPlayer _ownerPlayer;

        // === Lifecycle ===

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                // T-CONSOLE01: на хосте Instance сначала ставит scene-placed ghost
                // игрока (PlayerSpawner), реальный клон его legitimately заменяет —
                // не варнинг. Настоящий дубль на одном GO ловится GetComponent-or-Add
                // в NetworkPlayer.InitializeSkillInputService.
                Debug.Log("[SkillInputService] Replacing existing Instance (ghost -> clone handoff).");
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (_ownerPlayer != null)
            {
                var applier = _ownerPlayer.GetComponent<CharacterCustomisationApplier>();
                if (applier != null)
                    applier.BodySwapped -= OnBodySwapped;
            }
            // T-CB20/UX-14: отписка от долгоживущего CombatClientState.
            if (_attackErrorSubscribed)
            {
                var combatState = ProjectC.Combat.Client.CombatClientState.Instance;
                if (combatState != null) combatState.OnAttackError -= HandleAttackErrorToast;
                _attackErrorSubscribed = false;
            }
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// Инициализация от NetworkPlayer.OnNetworkSpawn (IsOwner). Задаёт animator + target finder.
        /// </summary>
        public void Initialize(NetworkPlayer owner, System.Func<ulong> targetFinder)
        {
            _ownerPlayer = owner;
            TargetFinder = targetFinder;
            // T-INP-08 fix: используем уже-resolved _animator из NetworkPlayer (который знает про пустой Animator на root).
            if (owner != null)
            {
                var ownerAnim = typeof(NetworkPlayer).GetField("_animator", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                _animator = ownerAnim != null ? ownerAnim.GetValue(owner) as Animator : owner.GetComponentInChildren<Animator>();
                if (_animator == null) _animator = owner.GetComponentInChildren<Animator>();

                // Whole-model swap (T-CUS-03): подписываемся на BodySwapped, чтобы при смене
                // M↔Ж перерезолвить _animator на НОВЫЙ Animator. Без этого legacy SetTrigger("Attack")
                // попадает в протухший (destroyed) Animator старого тела и анимация скилла не играется.
                var applier = owner.GetComponent<CharacterCustomisationApplier>();
                if (applier != null)
                {
                    applier.BodySwapped -= OnBodySwapped; // идемпотентно (re-Initialize при reconnect)
                    applier.BodySwapped += OnBodySwapped;
                }
            }
            LoadSlotBindings();
        }

        private void OnBodySwapped(Animator newAnimator)
        {
            // Берём новый Animator напрямую из события (старый body жив до конца кадра из-за deferred Destroy).
            _animator = newAnimator;
        }

        // ==================== INPUT POLLING (Phase 1) ====================
        //
        // Update() опрашивает InputBindingsRuntime.Config.combatSkills и триггерит TryActivate.
        // Это ЗАМЕНЯЕТ прямые ЛКМ/K хендлеры в NetworkPlayer.Update (см. docs/Character/input-system/40_MIGRATION_PLAN.md).
        //
        // Приоритет: самый СПЕЦИФИЧНЫЙ матч в кадре (modifier+button > button alone > fallback key).
        // Например, Ctrl+ЛКМ должен попасть в Slot1 (modifier=LeftCtrl), а НЕ в Primary (modifier=None),
        // даже если Primary идёт раньше в списке.

        private static readonly Unity.Profiling.ProfilerMarker SkillActivateMarker = new("SkillInput.Activate");
        private static readonly Unity.Profiling.ProfilerMarker SkillCycleTargetMarker = new("SkillInput.CycleTarget");

        private void Update()
        {
            TrySubscribeAttackErrors();

            // 1) Owner-only guard.
            if (_ownerPlayer == null || !_ownerPlayer.IsSpawned) return;
            if (!_ownerPlayer.CanSimulateInCurrentCoordinates) return;

            // UI modal gate: не пропускаем ЛКМ/ПКМ и fallback-атаки поверх
            // диалогов, рынка, ремонта, персонажа, меню и прочих окон.
            if (ProjectC.UI.UIManager.IsGameplayInputBlocked()) return;

            // T-ADM-12: пока идёт набор в текстовом поле F12-панели, буквы/цифры
            // принадлежат полю, а не боевым навыкам и циклированию цели.
            if (ProjectC.Admin.AdminRuntimeWindow.IsTypingText) return;

            // T-HP01-fix: defence-in-depth — не обрабатываем ввод если игрок мёртв.
            // Основной блок — SetInputEnabled(false) отключает весь компонент,
            // но эта проверка страхует от edge-cases (например, ручное включение).
            if (_ownerPlayer.TryGetComponent<ProjectC.Combat.PlayerTarget>(out var pt) && !pt.IsAlive())
                return;

            // 2) Получить binding config (может быть null если InputBindingsRuntime ещё не загрузился).
            var runtime = InputBindingsRuntime.Instance;
            if (runtime == null || runtime.Config == null) return;
            var cfg = runtime.Config;

            // 3) Найти самый специфичный матч. Specificity score:
            //    modifier+button = 100, button only = 50, fallback key = 10.
            //    Если несколько биндингов матчатся с одинаковым score — берём первый.
            SkillInputSlot bestSlot = SkillInputSlot.None;
            int bestScore = 0;
            for (int i = 0; i < cfg.combatSkills.Count; i++)
            {
                var b = cfg.combatSkills[i];
                if (!IsBindingPressed(b)) continue;
                int score = ScoreBinding(b);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestSlot = b.slot;
                }
            }
            if (bestSlot != SkillInputSlot.None)
            {
                using var marker = SkillActivateMarker.Auto();
                TryActivate(bestSlot);
            }

            // 4) T-LOCK-01: Target cycling (Q/E, only on foot — не мешает кораблю).
            if (!_ownerPlayer.IsInShip && TargetLockService.Instance != null)
            {
                var kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb[cfg.targetPrevKey].wasPressedThisFrame)
                        using (SkillCycleTargetMarker.Auto())
                            TargetLockService.Instance.CyclePrev();
                    if (kb[cfg.targetNextKey].wasPressedThisFrame)
                        using (SkillCycleTargetMarker.Auto())
                            TargetLockService.Instance.CycleNext();
                }
            }
        }

        /// <summary>
        /// Specificity score: modifier+button = 100, button only = 50, fallback key = 10.
        /// Гарантирует, что Ctrl+ЛКМ (100) перебивает просто ЛКМ (50).
        /// </summary>
        private int ScoreBinding(InputBindingsConfig.SkillKeyBinding b)
        {
            int score = 0;
            if (b.mouseButtonRaw != 0) score += 50;
            if (b.modifier != Key.None) score += 50; // поверх mouse-button = 100
            else if (b.fallbackKey != Key.None) score += 10;
            return score;
        }

        /// <summary>
        /// Проверить, нажата ли комбинация в этом кадре.
        /// mouseButtonRaw: 0=None, 1=LeftMouse, 2=RightMouse, 3=MiddleMouse.
        /// Если модификатор задан — он должен быть зажат (isPressed, не wasPressed).
        /// </summary>
        private bool IsBindingPressed(InputBindingsConfig.SkillKeyBinding b)
        {
            // onlyOnFoot: если в корабле — игнорируем (для Q/R, см. Q-INP-11).
            if (b.onlyOnFoot && _ownerPlayer != null && _ownerPlayer.IsInShip) return false;

            var mouse = Mouse.current;
            var kb = Keyboard.current;

            // Модификатор (если задан — должен быть зажат прямо сейчас).
            if (b.modifier != Key.None)
            {
                if (kb == null || !kb[b.modifier].isPressed) return false;
            }

            // Кнопка мыши (wasPressedThisFrame — только момент клика).
            if (b.mouseButtonRaw != 0 && mouse != null)
            {
                bool mousePressed = false;
                switch (b.mouseButtonRaw)
                {
                    case 1: mousePressed = mouse.leftButton.wasPressedThisFrame; break;
                    case 2: mousePressed = mouse.rightButton.wasPressedThisFrame; break;
                    case 3: mousePressed = mouse.middleButton.wasPressedThisFrame; break;
                }
                if (mousePressed) return true;
            }

            // Fallback клавиша (wasPressedThisFrame).
            if (b.fallbackKey != Key.None && kb != null)
            {
                if (kb[b.fallbackKey].wasPressedThisFrame) return true;
            }

            return false;
        }

        // ==================== END INPUT POLLING ====================

        // === Public API ===

        /// <summary>
        /// Попробовать активировать навык в данном слоте.
        /// Returns true если RPC отправлен (или skill не привязан — false без side-effects).
        /// Returns false если slot пуст, нет owner, на cooldown, нет target, нет server.
        /// </summary>
        /// <param name="slot">Skill slot для активации</param>
        /// <param name="skipAnimation">true если вызов из OnAttackImpact event — не дёргать SkillAnimationPlayer.Play() заново.</param>
        public bool TryActivate(SkillInputSlot slot, bool skipAnimation = false)
        {
            if (slot == SkillInputSlot.None) return false;
            if (_ownerPlayer != null && !_ownerPlayer.CanSimulateInCurrentCoordinates) return false;

            // 0) Any modal UI open — block all combat attacks.
            // Проверка дублируется здесь, чтобы защитить вызовы TryActivate()
            // не только из polling Update(), но и из внешних обработчиков.
            if (ProjectC.UI.UIManager.IsGameplayInputBlocked())
                return false;

            // 1) Slot привязан к skill? Для Primary/Secondary разрешаем unarmed attack без бинда.
            string skillId = GetSkillForSlot(slot);
            bool hasBind = !string.IsNullOrEmpty(skillId);
            if (!hasBind && slot != SkillInputSlot.Primary && slot != SkillInputSlot.Secondary)
            {
                // Slot1..Slot4 без бинда — молча skip.
                return false;
            }
            if (!hasBind)
            {
                // Primary/Secondary без бинда — используем skillId="" как маркер "unarmed".
                skillId = "";
            }

            // 2) Cooldown (локальный, для отзывчивости).
            //    Пропускаем если skipAnimation=true — это повторный вызов из FireImpactRpc,
            //    cooldown уже учтён в первом вызове TryActivate.
            if (!skipAnimation && IsOnCooldown(slot))
            {
                if (ProjectLog.Verbose && Debug.isDebugBuild)
                {
                    Debug.Log($"[SkillInputService] slot={slot} skill='{skillId}' — on cooldown, skip");
                }
                return false;
            }

            // 3) Owner есть?
            if (_ownerPlayer == null || !_ownerPlayer.IsSpawned)
            {
                if (Debug.isDebugBuild)
                {
                    Debug.LogWarning($"[SkillInputService] slot={slot} — no owner / not spawned");
                }
                return false;
            }

            // 4) Server доступен?
            var server = CombatServer.Instance;
            if (server == null)
            {
                if (Debug.isDebugBuild)
                {
                    Debug.LogWarning($"[SkillInputService] slot={slot} — CombatServer.Instance==null");
                }
                return false;
            }

            // 5) T-LOCK-01: Найти target.
            //    Приоритет 1: Locked target (Q/E) — для ВСЕХ скиллов (Primary/Secondary/Slot1-4).
            //    Приоритет 2: TargetFinder (raycast + fallback) — только если нет лока.
            ulong targetId = 0UL;

            if (TargetLockService.Instance != null && TargetLockService.Instance.LockedTargetId != 0UL)
            {
                var lockedObj = TargetLockService.Instance.LockedTargetObject;
                if (lockedObj != null)
                {
                    var lockedDt = lockedObj.GetComponentInParent<IDamageTarget>();
                    if (lockedDt != null && lockedDt.IsAlive())
                    {
                        targetId = TargetLockService.Instance.LockedTargetId;
                    }
                    else
                    {
                        // Цель умерла — снимаем лок.
                        TargetLockService.Instance.Unlock();
                    }
                }
            }

            if (targetId == 0UL && TargetFinder != null)
            {
                try { targetId = TargetFinder(); }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[SkillInputService] TargetFinder threw: {ex.Message}");
                }
            }

            // 6) Получить SkillNodeConfig из клиентского кэша (R4: SkillsClientState.TryGetSkillConfig)
            SkillNodeConfig skillConfig = null;
            if (hasBind && !string.IsNullOrEmpty(skillId))
            {
                var skillsCache = SkillsClientState.Instance;
                if (skillsCache != null && skillsCache.TryGetSkillConfig(skillId, out var cached))
                {
                    skillConfig = cached;
                }
                else
                {
                    // Fallback: Resources.LoadAll (если SkillsClientState ещё не инициализирован)
                    try
                    {
                        var allSkills = Resources.LoadAll<SkillNodeConfig>("Skills");
                        foreach (var s in allSkills)
                        {
                            if (s != null && s.skillId == skillId) { skillConfig = s; break; }
                        }
                    }
                    catch (System.Exception ex)
                    {
                        Debug.LogWarning($"[SkillInputService] Resources.LoadAll<SkillNodeConfig> failed: {ex.Message}");
                    }
                }
            }

            // 6.5) Animation trigger (T-INP-08): hardcoded default "Attack" (AnyState → Attack1H).
            //    T-INP-02 attackAnimationTrigger field REMOVED — data-driven через attackClip.
            string trigger = _defaultAttackTrigger;

            // 6.6) Active guard (T-INP-02): пассивные навыки нельзя активировать через TryActivate.
            // Они применяются автоматически через SkillsServer.ApplySkillEffects на learn.
            if (skillConfig != null && !skillConfig.isActive)
            {
                if (Debug.isDebugBuild)
                {
                    Debug.LogWarning($"[SkillInputService] slot={slot} skill='{skillId}' is passive — can't activate (auto-applied on learn)");
                }
                return false;
            }

            // 6.7) T-INP-09: weapon-mask gate. Если навык требует конкретный WeaponClass —
            // проверяем EquipmentClientState.GetActiveWeapon() против requiredWeaponMask.
            // requiredWeaponMask == None (default) = backward-compat: пропускаем проверку.
            // Unarmed attack (Primary/Secondary без bind, skillId == "") — пропускаем (нет weapon requirement).
            //
            // REFACTOR 2026-07-26: Throwables subtype — проверяется НЕ через слоты оружия,
            // а через наличие Throwable предметов в инвентаре (equipSlot=None).
            if (skillConfig != null && skillConfig.requiredWeaponMask != WeaponClassMask.None && hasBind)
            {
                bool isThrowableSkill = skillConfig.subtype == CombatSubtype.Throwables;

                if (isThrowableSkill)
                {
                    int requiredCount = Mathf.Max(1, skillConfig.throwCount);
                    if (!HasThrowableInInventory(requiredCount, out string denyReason))
                    {
                        if (Debug.isDebugBuild)
                            Debug.LogWarning($"[SkillInputService/T-INP-09] slot={slot} skill='{skillId}' blocked: {denyReason}");
                        return false;
                    }
                }
                else
                {
                    if (!CheckWeaponMask(skillConfig, out string denyReason))
                    {
                        if (Debug.isDebugBuild)
                            Debug.LogWarning($"[SkillInputService/T-INP-09] slot={slot} skill='{skillId}' blocked: {denyReason} (requiredMask={skillConfig.requiredWeaponMask})");
                        return false;
                    }
                }
            }

            // 6.8) R5: Bows/Crossbows fallback — если character-forward raycast не нашёл цель,
            // ищем ближайшего NPC в радиусе rangedMaxRange (настраивается в инспекторе навыка).
            if (targetId == 0UL && skillConfig != null
                && (skillConfig.subtype == CombatSubtype.Bows || skillConfig.subtype == CombatSubtype.Crossbows)
                && skillConfig.rangedMaxRange > 0f)
            {
                targetId = FindNearestNpcInRange(skillConfig.rangedMaxRange);
                if (targetId != 0UL && ProjectLog.Verbose && Debug.isDebugBuild)
                {
                    Debug.Log($"[SkillInputService/R5] Bows/Crossbows fallback: found target {targetId} within {skillConfig.rangedMaxRange}m (skill='{skillId}')");
                }
            }

            // 6.9) T-HIGHLIGHT-01: Подсветить найденную цель outline'ом.
            if (targetId != 0UL)
            {
                var targetObj = FindGameObjectByTargetId(targetId);
                if (targetObj != null)
                {
                    ProjectC.Combat.Client.TargetHighlightService.Instance?.Highlight(targetObj, 1.5f);
                }
            }

            // 7) Animation: T-INP-08 data-driven path preferred.
            // T-CB20 S3: анимация — ТОЛЬКО предиктивная презентация. RPC уходит СРАЗУ ниже (не из
            // события/normalizedTime анимации): сервер владеет hit-moment (hitMomentSeconds),
            // контекст каста (цель/точка/scatter) фиксируется сейчас, а не перевыбирается на 60% клипа.
            bool clipPresentationPlayed = false;

            if (!skipAnimation && skillConfig != null && skillConfig.attackClip != null)
            {
                var animPlayer = _ownerPlayer != null ? _ownerPlayer.GetComponent<SkillAnimationPlayer>() : null;
                if (animPlayer != null)
                {
                    // T-CB20-05: Play вернул false (busy/кривой контроллер) — НЕ списываем кулдаун
                    // и не возвращаем true: падаем в legacy-путь ниже (мгновенный RPC), а не в тишину.
                    if (animPlayer.Play(skillConfig, slot, presentationOnly: true))
                    {
                        clipPresentationPlayed = true;
                        _slotCooldownUntil[slot] = Time.unscaledTime + skillConfig.cooldownSeconds;
                        PlayPlayerAttackSound(skillConfig);
                        // T-CB20-15: cast VFX и на clip-пути (был после early-return — только legacy играл вспышку).
                        var vfxOnClip = SkillVfxService.Instance;
                        if (vfxOnClip != null)
                        {
                            Transform characterOnClip = _ownerPlayer != null ? _ownerPlayer.transform : transform;
                            vfxOnClip.PlayCastVfx(skillConfig, characterOnClip);
                        }
                        if (ProjectLog.Verbose && Debug.isDebugBuild)
                        {
                            Debug.Log($"[SkillInputService] TryActivate: slot={slot} skill='{skillId}' [T-INP-08 clip-path] attackClip='{skillConfig.attackClip.name}' cooldown={skillConfig.cooldownSeconds:F1}s — RPC уходит сразу, сервер планирует hitMoment");
                        }
                    }
                    else
                    {
                        Debug.LogWarning($"[SkillInputService/T-CB20] Play('{skillId}') не стартовал (busy/no-state) — legacy fallback RPC");
                    }
                }
                if (Debug.isDebugBuild)
                {
                    Debug.LogWarning($"[SkillInputService] Skill '{skillId}' has attackClip='{skillConfig.attackClip.name}' but SkillAnimationPlayer not found on owner. Falling back to legacy SetTrigger.");
                }
            }

            // Legacy path: SetTrigger (без attackClip, или SkillAnimationPlayer missing).
            // T-CB20 S3: на clip-пути триггер уже сыгран презентером — не дублируем.
            if (!skipAnimation && !clipPresentationPlayed && _animator != null)
            {
                _animator.SetTrigger(trigger);
                PlayPlayerAttackSound(skillConfig);
            }

            // 7.5) T-VFX01: Cast VFX (muzzle flash / заряд) — сразу после анимации, до RPC.
            // (на clip-пути уже сыгран выше — T-CB20-15)
            if (!skipAnimation && !clipPresentationPlayed && skillConfig != null)
            {
                var vfxService = SkillVfxService.Instance;
                if (vfxService != null)
                {
                    Transform character = _ownerPlayer != null ? _ownerPlayer.transform : transform;
                    vfxService.PlayCastVfx(skillConfig, character);
                }
            }

            // 8) RPC на сервер. T-CB20 S3: сразу по инпуту (не ждём анимацию), со снапшотом
            // контекста этого прохода (цель/точка/scatter вычислены выше/здесь один раз).
            ulong castSeq = ++_nextCastSeq;
            try
            {
                bool isThrownAoe = skillConfig != null
                    && skillConfig.subtype == ProjectC.Skills.CombatSubtype.Throwables
                    && skillConfig.isActive;

                bool isRangedProjectile = skillConfig != null
                    && skillConfig.discipline == CombatDiscipline.Ranged
                    && skillConfig.subtype != CombatSubtype.Throwables
                    && skillConfig.aoeFormula == ProjectC.Skills.AoeFormula.SingleTarget
                    && skillConfig.isActive
                    && hasBind;

                if (isThrownAoe)
                {
                    float throwRange = skillConfig.throwRange;
                    Vector3 baseTargetPoint = GetThrowTarget(throwRange, targetId);
                    int throwCount = Mathf.Max(1, skillConfig.throwCount);

                    for (int i = 0; i < throwCount; i++)
                    {
                        Vector3 scatterOffset = Vector3.zero;
                        if (throwCount > 1 || skillConfig.throwScatter < 6)
                        {
                            int scatterRoll = Random.Range(1, 7);
                            float scatterFactor = Mathf.Max(0f, (float)(scatterRoll - skillConfig.throwScatter) / 6f);
                            if (scatterFactor > 0.01f)
                            {
                                Vector3 perp = Vector3.Cross(_ownerPlayer.transform.forward, Vector3.up).normalized;
                                scatterOffset = (perp * Random.Range(-1f, 1f) + _ownerPlayer.transform.forward * Random.Range(-0.3f, 0.3f))
                                    * scatterFactor * throwRange * 0.5f;
                            }
                        }
                        Vector3 targetPoint = baseTargetPoint + scatterOffset;

                        float dist = Vector3.Distance(_ownerPlayer.transform.position, targetPoint);
                        float flightTime = Mathf.Clamp(dist / 20f, 0.3f, 1.5f);

                        // T-VFX01: Projectile VFX через SkillVfxService.
                        var vfxService = SkillVfxService.Instance;
                        if (vfxService != null)
                        {
                            // onArrived: при приземлении снаряда → impact VFX
                            Vector3 impactPos = targetPoint;
                            var impactConfig = skillConfig;
                            vfxService.PlayProjectileVfx(skillConfig,
                                _ownerPlayer.transform.position, targetPoint,
                                onArrived: () =>
                                {
                                    vfxService.PlayImpactVfx(impactConfig, impactPos,
                                        ProjectC.Combat.Core.DamageType.Explosive, false);
                                });
                        }
                        else
                        {
                            // Fallback: старый примитивный ThrowArcVisual.
                            Color arcColor = new Color(1f, 0.4f, 0.1f);
                            ProjectC.Combat.Client.ThrowArcVisual.Fire(
                                _ownerPlayer.transform.position, targetPoint, flightTime,
                                skillConfig.aoeSize, arcColor);
                        }

                        if (skillConfig.debugVisualizeAoe)
                        {
                            var viz = ProjectC.Skills.DebugVisualization.SkillAoeDebugVisualizer.EnsureExists();
                            if (viz != null)
                            {
                                viz.ShowAoe(targetPoint, Vector3.up, skillConfig);
                            }
                        }

                        server.RequestSkillCastAtPointRpc(skillId, targetPoint, 0UL, castSeq);
                    }
                }
                else if (isRangedProjectile)
                {
                    ulong weaponSourceId = ResolveEquippedWeaponSourceId();
                    if (ProjectLog.Verbose && Debug.isDebugBuild)
                    {
                        Debug.Log($"[SkillInputService/R5] Ranged projectile: skill='{skillId}' target={targetId} weaponSourceId={weaponSourceId} — routing to RequestSkillCastRpc");
                    }
                    server.RequestSkillCastRpc(skillId, targetId, weaponSourceId, castSeq);
                }
                else if (skillConfig != null && skillConfig.aoeFormula != ProjectC.Skills.AoeFormula.SingleTarget)
                {
                    server.RequestSkillCastRpc(skillId, targetId, 0UL, castSeq);
                }
                else
                {
                    server.RequestAttackRpc(targetId, 0UL);
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[SkillInputService] RPC failed: {ex.Message}");
                return false;
            }

            _slotCooldownUntil[slot] = Time.unscaledTime + (skillConfig?.cooldownSeconds ?? 0.5f);

            if (skillConfig != null && skillConfig.debugVisualizeAoe && _ownerPlayer != null)
            {
                bool isThrown = skillConfig.subtype == ProjectC.Skills.CombatSubtype.Throwables
                    && skillConfig.isActive;
                if (!isThrown)
                {
                    var viz = ProjectC.Skills.DebugVisualization.SkillAoeDebugVisualizer.EnsureExists();
                    if (viz != null)
                    {
                        Vector3 origin = _ownerPlayer.transform.position + Vector3.up * 1.2f;
                        Vector3 forward = _ownerPlayer.transform.forward;
                        viz.OnSkillActivated(skillConfig, origin, forward);
                    }
                }
            }

            if (ProjectLog.Verbose && Debug.isDebugBuild)
            {
                string aoeInfo = skillConfig != null ? $" aoe={skillConfig.aoeFormula}/{skillConfig.aoeSize}m" : "";
                Debug.Log($"[SkillInputService] TryActivate: slot={slot} skill='{skillId}' target={targetId} trigger='{trigger}'{aoeInfo}");
            }
            return true;
        }

        /// <summary>
        /// T-SOUND14: голос/замах персонажа в момент реального старта атаки.
        /// Не вызывается из повторного OnAttackImpact (skipAnimation), чтобы не дублировать.
        /// </summary>
        private void PlayPlayerAttackSound(SkillNodeConfig config)
        {
            if (_ownerPlayer == null) return;
            var vocal = _ownerPlayer.GetComponent<PlayerVocalAudio>();
            if (vocal == null) return;

            bool ranged = config != null &&
                          (config.discipline == CombatDiscipline.Ranged ||
                           config.subtype == CombatSubtype.Throwables);
            PlayerVocalAudio.AttackSoundKind kind = ranged
                ? PlayerVocalAudio.AttackSoundKind.Ranged
                : (config != null && config.aoeFormula != AoeFormula.SingleTarget
                    ? PlayerVocalAudio.AttackSoundKind.Heavy
                    : PlayerVocalAudio.AttackSoundKind.Light);
            vocal.NotifyAttack(kind);
        }

        // T-CB20/UX-14: серверные отказы каста/атаки видны игроку тостом с причиной.
        // Раньше у CombatClientState.OnAttackError не было ни одного подписчика — отказы молчали.
        private void TrySubscribeAttackErrors()
        {
            if (_attackErrorSubscribed) return;
            var combatState = ProjectC.Combat.Client.CombatClientState.Instance;
            if (combatState == null) return;
            combatState.OnAttackError += HandleAttackErrorToast;
            _attackErrorSubscribed = true;
        }

        private void HandleAttackErrorToast(string code)
        {
            float now = Time.unscaledTime;
            if (now - _lastAttackErrorToastTime < 1.2f) return; // дебаунс спама (кулдаун-спам ЛКМ)
            _lastAttackErrorToastTime = now;

            string message = code switch
            {
                "OnCooldown" => "Ещё не готово (кулдаун)",
                "OutOfRange" => "Слишком далеко",
                "LineOfSightBlocked" => "Цель закрыта препятствием",
                "InvalidSource" => "Нет подходящего оружия",
                "SkillNotLearned" => "Навык не изучен",
                "SkillNotActive" => "Навык недоступен",
                "WeaponMismatch" => "Нужно другое оружие для этого навыка",
                "NoAmmo" => "Нет метательных предметов",
                "AlreadyDead" => "Цель уже мертва",
                "UnknownSkill" => "Неизвестный навык",
                _ => null,
            };
            if (string.IsNullOrEmpty(message)) return;
            // Локализация через Loc с RU-фолбэком, где ключи заведены; серверные коды стабильны.
            string localized = ProjectC.Localization.Loc.Get($"combat.error.{code}", message);
            ProjectC.Knowledge.KnowledgeToast.Instance?.ShowSystemToast(localized);
        }

        // === Slot mapping API (для CharacterWindow drag-and-drop) ===

        public void BindSlot(SkillInputSlot slot, string skillId)
        {
            if (slot == SkillInputSlot.None) return;
            if (string.IsNullOrEmpty(skillId))
            {
                _slotToSkillId.Remove(slot);
            }
            else
            {
                _slotToSkillId[slot] = skillId;
            }
            Debug.Log($"[SkillInputService] BindSlot: slot={slot} skill='{skillId ?? "(unbind)"}'");
            SaveSlotBindings();
        }

        public IReadOnlyList<string> GetAllSkillIds() => _allSkillIds;

        public string GetSkillForSlot(SkillInputSlot slot)
        {
            if (_slotToSkillId.TryGetValue(slot, out var id)) return id;
            return "";
        }

        public IReadOnlyDictionary<SkillInputSlot, string> GetAllBindings() => _slotToSkillId;

        public void SetKnownSkills(IEnumerable<string> skillIds)
        {
            _allSkillIds.Clear();
            if (skillIds != null) _allSkillIds.AddRange(skillIds);

            // T-CB20/UX-11: вычищаем бинды забытых/неизученных скиллов (раньше забытый навык
            // оставался в слоте и персистился, каст умирал молча / отклонялся сервером).
            if (skillIds != null)
            {
                var learnedSet = skillIds as HashSet<string> ?? new HashSet<string>(skillIds);
                var staleSlots = new List<SkillInputSlot>();
                foreach (var kvp in _slotToSkillId)
                    if (!string.IsNullOrEmpty(kvp.Value) && !learnedSet.Contains(kvp.Value))
                        staleSlots.Add(kvp.Key);
                if (staleSlots.Count > 0)
                {
                    foreach (var staleSlot in staleSlots) _slotToSkillId.Remove(staleSlot);
                    SaveSlotBindings();
                }
            }
        }

        private readonly System.Collections.Generic.List<string> _allSkillIds = new();

        public bool IsSlotBound(SkillInputSlot slot) => _slotToSkillId.ContainsKey(slot);

        // === Helpers ===

        private bool CheckWeaponMask(SkillNodeConfig skillConfig, out string denyReason)
        {
            denyReason = "";
            if (skillConfig == null) { denyReason = "no skillConfig"; return false; }

            var ecs = EquipmentClientState.Instance;
            if (ecs == null) { denyReason = "EquipmentClientState не инициализирован"; return false; }

            var activeWeapon = ecs.GetActiveWeapon();
            if (activeWeapon == null) { denyReason = "Нет оружия в WeaponMain/WeaponOff"; return false; }

            WeaponClassMask weaponBit = (WeaponClassMask)(1 << (int)activeWeapon.weaponClass);
            if ((skillConfig.requiredWeaponMask & weaponBit) == 0)
            {
                denyReason = $"Требуется {DescribeMaskShort(skillConfig.requiredWeaponMask)}, в руке {activeWeapon.weaponClass}";
                return false;
            }
            return true;
        }

        private static string DescribeMaskShort(WeaponClassMask mask)
        {
            if (mask == WeaponClassMask.None) return "(нет ограничения)";
            if (mask == WeaponClassMask.AnyWeapon) return "любое оружие";
            if (mask == WeaponClassMask.AnyMelee) return "ближнее оружие";
            if (mask == WeaponClassMask.AnyRanged) return "дальнобойное оружие";

            var parts = new List<string>();
            if ((mask & WeaponClassMask.Sword) != 0)         parts.Add("меч");
            if ((mask & WeaponClassMask.Dagger) != 0)        parts.Add("кинжал");
            if ((mask & WeaponClassMask.Spear) != 0)         parts.Add("копьё");
            if ((mask & WeaponClassMask.Mace) != 0)          parts.Add("булава");
            if ((mask & WeaponClassMask.Crossbow) != 0)      parts.Add("арбалет");
            if ((mask & WeaponClassMask.Pneumatic) != 0)     parts.Add("пневматика");
            if ((mask & WeaponClassMask.AntigravBlade) != 0) parts.Add("антиграв клинок");
            if ((mask & WeaponClassMask.MesiumRifle) != 0)   parts.Add("мезиевая винтовка");
            if ((mask & WeaponClassMask.Throwable) != 0)     parts.Add("метательное");
            return parts.Count == 0 ? mask.ToString() : string.Join(" или ", parts);
        }

        private bool HasThrowableInInventory(int requiredCount, out string denyReason)
        {
            denyReason = "";
            int foundCount = 0;

            var clientState = ProjectC.Items.Client.InventoryClientState.Instance;
            if (clientState != null && clientState.CurrentSnapshot.HasValue)
            {
                var snapshot = clientState.CurrentSnapshot.Value;
                if (snapshot.items != null)
                {
                    foreach (var item in snapshot.items)
                    {
                        var inv = ProjectC.Items.InventoryWorld.Instance;
                        if (inv != null)
                        {
                            var def = inv.GetItemDefinition(item.itemId);
                            if (def is WeaponItemData w && w.weaponClass == WeaponClass.Throwable)
                                foundCount += item.quantity;
                        }
                    }
                }
            }

            if (foundCount == 0)
            {
                var invDir = ProjectC.Items.InventoryWorld.Instance;
                if (invDir != null && _ownerPlayer != null)
                {
                    var data = invDir.GetOrCreate(_ownerPlayer.OwnerClientId);
                    foreach (ItemType type in System.Enum.GetValues(typeof(ItemType)))
                    {
                        var ids = data.GetIdsForType(type);
                        if (ids == null) continue;
                        foreach (int itemId in ids)
                        {
                            var def = invDir.GetItemDefinition(itemId);
                            if (def is WeaponItemData w && w.weaponClass == WeaponClass.Throwable)
                                foundCount += invDir.CountOf(_ownerPlayer.OwnerClientId, itemId);
                        }
                    }
                }
            }

            if (foundCount >= requiredCount)
                return true;

            denyReason = foundCount > 0
                ? $"Нужно {requiredCount} метательных предметов, есть только {foundCount}"
                : "Нет метательных предметов в инвентаре (нужен Throwable)";
            return false;
        }

        /// <summary>
        /// R5: Find nearest alive NpcTarget within range. Returns targetId or 0UL.
        /// Used for Bows/Crossbows fallback when character-forward raycast misses.
        /// </summary>
        private ulong FindNearestNpcInRange(float range)
        {
            ProjectC.Combat.Core.IDamageTarget nearest = null;
            float bestSq = range * range;
            Vector3 pos = _ownerPlayer != null ? _ownerPlayer.transform.position : transform.position;
            foreach (var npc in UnityEngine.Object.FindObjectsByType<ProjectC.Combat.NpcTarget>())
            {
                if (npc == null || !npc.IsAlive()) continue;
                float dSq = (npc.transform.position - pos).sqrMagnitude;
                if (dSq < bestSq) { bestSq = dSq; nearest = npc; }
            }
            // T-CROWD-HIT01: толпа PRIMUM через реестр прокси.
            foreach (var proxy in ProjectC.World.NpcPrimum.CrowdHitProxy.AliveProxies)
            {
                if (proxy == null || !proxy.IsAlive()) continue;
                float dSq = (proxy.transform.position - pos).sqrMagnitude;
                if (dSq < bestSq) { bestSq = dSq; nearest = proxy; }
            }
            return nearest != null ? nearest.GetTargetId() : 0UL;
        }

        /// <summary>
        /// T-HIGHLIGHT-01: Find a GameObject by targetId.
        /// Searches all NpcTarget + PlayerTarget components in scene.
        /// Returns the root GameObject of the target, or null.
        /// </summary>
        private GameObject FindGameObjectByTargetId(ulong targetId)
        {
            if (targetId == 0UL) return null;

            // Search NpcTargets
            foreach (var npc in UnityEngine.Object.FindObjectsByType<ProjectC.Combat.NpcTarget>())
            {
                if (npc != null && npc.GetTargetId() == targetId)
                    return npc.gameObject;
            }

            // Search PlayerTargets
            foreach (var pt in UnityEngine.Object.FindObjectsByType<ProjectC.Combat.PlayerTarget>())
            {
                if (pt != null && pt.GetTargetId() == targetId)
                    return pt.gameObject;
            }

            // T-CROWD-HIT01: толпа PRIMUM по реестру прокси.
            foreach (var proxy in ProjectC.World.NpcPrimum.CrowdHitProxy.AliveProxies)
            {
                if (proxy != null && proxy.GetTargetId() == targetId)
                    return proxy.gameObject;
            }

            return null;
        }

        /// <summary>
        /// R5: Resolve equipped weapon's itemId as sourceId for ranged projectile skills.
        /// Reads EquipmentClientState snapshot → WeaponMain/WeaponOff → itemId.
        /// Returns 0UL if no weapon equipped (server will return InvalidSource).
        /// </summary>
        private ulong ResolveEquippedWeaponSourceId()
        {
            var ecs = EquipmentClientState.Instance;
            if (ecs?.CurrentSnapshot != null)
            {
                var snap = ecs.CurrentSnapshot.Value;
                if (snap.equip.TryGetItemId(EquipSlot.WeaponMain, out int itemId) && itemId > 0)
                {
                    if (ProjectLog.Verbose && Debug.isDebugBuild) Debug.Log($"[SkillInputService/R5] ResolveEquippedWeaponSourceId: WeaponMain itemId={itemId}");
                    return (ulong)itemId;
                }
                if (snap.equip.TryGetItemId(EquipSlot.WeaponOff, out itemId) && itemId > 0)
                {
                    if (ProjectLog.Verbose && Debug.isDebugBuild) Debug.Log($"[SkillInputService/R5] ResolveEquippedWeaponSourceId: WeaponOff itemId={itemId}");
                    return (ulong)itemId;
                }
            }
            if (Debug.isDebugBuild) Debug.LogWarning("[SkillInputService/R5] ResolveEquippedWeaponSourceId: no weapon in slots, sourceId=0");
            return 0UL;
        }

        /// <summary>
        /// T-LOCK-01: точка кидка для throwables.
        /// Если есть locked target (Q/E) — кидаем в её сторону:
        ///   - цель в радиусе throwRange → точный бросок в позицию цели
        ///   - цель дальше → бросок в направлении цели на throwRange
        /// Если locked target нет — fallback на FindThrowTargetPoint (raycast/forward).
        /// </summary>
        private Vector3 GetThrowTarget(float throwRange, ulong targetId)
        {
            if (_ownerPlayer == null) return Vector3.zero;

            // Проверяем locked target (Q/E).
            if (targetId != 0UL && TargetLockService.Instance != null)
            {
                var lockedObj = TargetLockService.Instance.LockedTargetObject;
                if (lockedObj != null)
                {
                    var lockedDt = lockedObj.GetComponentInParent<ProjectC.Combat.Core.IDamageTarget>();
                    if (lockedDt != null && lockedDt.IsAlive())
                    {
                        Vector3 playerPos = _ownerPlayer.transform.position;
                        Vector3 toTarget = lockedDt.GetPosition() - playerPos;
                        float dist = toTarget.magnitude;

                        if (dist <= throwRange)
                        {
                            // Цель в радиусе — кидаем прямо в неё.
                            return lockedDt.GetPosition();
                        }
                        else
                        {
                            // Цель дальше радиуса — кидаем в её направлении на throwRange.
                            Vector3 flatDir = toTarget;
                            flatDir.y = 0;
                            if (flatDir.sqrMagnitude < 0.001f) flatDir = _ownerPlayer.transform.forward;
                            flatDir.Normalize();
                            return playerPos + flatDir * throwRange;
                        }
                    }
                }
            }

            // Fallback: текущая логика (вперёд по камере).
            return FindThrowTargetPoint(throwRange);
        }

        private Vector3 FindThrowTargetPoint(float throwRange = 15f)
        {
            if (_ownerPlayer == null) return Vector3.zero;

            Vector3 origin = _ownerPlayer.transform.position + Vector3.up * 1.5f;
            Vector3 forward = _ownerPlayer.transform.forward;

            if (Physics.Raycast(origin, forward, out RaycastHit hit, Mathf.Max(throwRange, 50f), ~0, QueryTriggerInteraction.Ignore))
            {
                return hit.point;
            }

            Vector3 flatDir = forward;
            flatDir.y = 0;
            if (flatDir.sqrMagnitude < 0.001f) flatDir = _ownerPlayer.transform.forward;
            flatDir.Normalize();

            return _ownerPlayer.transform.position + flatDir * throwRange;
        }

        public bool IsOnCooldown(SkillInputSlot slot)
        {
            if (_slotCooldownUntil.TryGetValue(slot, out float until))
            {
                return Time.unscaledTime < until;
            }
            return false;
        }

        public void ClearAllCooldowns()
        {
            _slotCooldownUntil.Clear();
        }

        // ==================== Slot Bindings Persistence ====================

        private void LoadSlotBindings()
        {
            if (_ownerPlayer == null) return;
            var save = SlotBindingsSave.Load(_ownerPlayer.OwnerClientId);
            if (save?.entries == null) return;

            foreach (var e in save.entries)
            {
                if (e.slot != SkillInputSlot.None && !string.IsNullOrEmpty(e.skillId))
                {
                    _slotToSkillId[e.slot] = e.skillId;
                    Debug.Log($"[SkillInputService] Loaded binding: {e.slot} → {e.skillId}");
                }
            }
        }

        private void SaveSlotBindings()
        {
            if (_ownerPlayer == null) return;
            var save = new SlotBindingsSave();
            var list = new List<SlotBindingEntry>();
            foreach (var kv in _slotToSkillId)
            {
                list.Add(new SlotBindingEntry { slot = kv.Key, skillId = kv.Value });
            }
            save.entries = list.ToArray();
            save.Save(_ownerPlayer.OwnerClientId);
        }
    }

    [System.Serializable]
    public struct SlotBindingEntry
    {
        public SkillInputSlot slot;
        public string skillId;
    }

    [System.Serializable]
    public class SlotBindingsSave
    {
        public SlotBindingEntry[] entries = new SlotBindingEntry[0];

        private static string GetPath(ulong clientId) =>
            Path.Combine(Application.persistentDataPath, "Skills", $"slot_bindings_{clientId}.json");

        public void Save(ulong clientId)
        {
            try
            {
                var dir = Path.GetDirectoryName(GetPath(clientId));
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var json = JsonUtility.ToJson(this, true);
                File.WriteAllText(GetPath(clientId), json);
            }
            catch (System.Exception ex) { Debug.LogWarning($"[SlotBindingsSave] Save failed: {ex.Message}"); }
        }

        public static SlotBindingsSave Load(ulong clientId)
        {
            try
            {
                var path = GetPath(clientId);
                if (!File.Exists(path)) return null;
                var json = File.ReadAllText(path);
                return JsonUtility.FromJson<SlotBindingsSave>(json);
            }
            catch (System.Exception ex) { Debug.LogWarning($"[SlotBindingsSave] Load failed: {ex.Message}"); return null; }
        }
    }
}
