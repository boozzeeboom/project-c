// Project C: Skills/Battle — T-INP-08 (v2, self-sufficient)
// SkillAnimationPlayer: проигрывает AnimationClip из SkillNodeConfig.attackClip через Animator state machine.
//
// v2 changes (2026-06-29):
//   - Time-based watchdog вместо зависимости от Animation Events (clip может не иметь событий).
//   - Auto-restore фикс: exit transition (0.95) больше не блокирует восстановление.
//   - Перехват `_isCasting` навсегда решён: watchdog + принудительное восстановление.
//   - Animation Events (OnSkillAnimationEnd / OnAttackImpact) = опция (более точный тайминг).
//
// Контракт:
//   - SkillNodeConfig.attackClip != null →
//     1. Создаём AnimatorOverrideController (кешируем по InstanceID клипа).
//     2. Подменяем Motion в state "Skill" на attackClip.
//     3. SetTrigger("SkillPlay") → Animator переходит в state Skill, проигрывает клип.
//   - attackClip == null → no-op (legacy fallback SetTrigger("Attack") через SkillInputService).
//
// Завершение (без событий):
//   a) Watchdog: Time.unscaledTime - _castingStartTime >= _castMaxDuration → Restore()
//   b) Transition: IsInTransition && nextState != Skill → Restore()
//   c) Post-state: currentState != Skill && !IsInTransition → Restore()
//
// С событиями:
//   - OnSkillAnimationEnd() → Restore() (более точное, но не обязательное).
//   - OnAttackImpact() → FireImpactRpc() (более точный impact, fallback по normalizedTime).
//
// Требования к Animator Controller (уже настроены):
//   - state "Skill" с motion placeholder
//   - AnyState → Skill по trigger "SkillPlay"
//   - Skill → Idle по exit (0.95, 0.2s duration)

using System.Collections.Generic;
using ProjectC.Player; // CharacterCustomisationApplier (BodySwapped)
using UnityEngine;
using ProjectC.World.FloatingOrigin.Network;

namespace ProjectC.Skills
{
    public class SkillAnimationPlayer : MonoBehaviour
    {
        [SerializeField] private Animator _animator;
        [SerializeField] private string _skillStateName = "Skill";
        [SerializeField] private string _skillTriggerName = "SkillPlay";
        [SerializeField] private float _impactNormalizedTime = 0.6f;
        [SerializeField] private bool _waitForFinish = true;

        [Header("Safety (v2)")]
        [SerializeField, Tooltip("Буфер времени после окончания клипа до принудительного Restore(). Секунды.")]
        private float _restoreTimeBuffer = 0.5f;

        [Header("Override")]
        [SerializeField, Tooltip("Имя оригинального клипа для state Skill в корневом AnimatorController. В Unity 6 AnimatorOverrideController.this[] ищет ТОЛЬКО по имени клипа, не по имени состояния. Заполняется автоматически в Editor (Awake).")]
        private string _defaultSkillClipName = "HumanM@Attack1H01_L";

        // Cache AnimatorOverrideController'ов по InstanceID клипа (избегаем GC).
        private readonly Dictionary<int, AnimatorOverrideController> _overrideCache = new Dictionary<int, AnimatorOverrideController>();

        // Текущее состояние.
        public SkillNodeConfig CurrentSkill { get; private set; }
        public SkillInputSlot OriginalSlot { get; private set; }
        public bool IsCasting => _isCasting;
        private bool _isCasting;
        private float _castingStartTime;
        private float _castMaxDuration; // clip.length / speed + buffer
        private int _skillStateHash;

        // Оригинальный controller для восстановления.
        private RuntimeAnimatorController _originalController;

        // Состояние applyRootMotion до подмены.
        private bool _savedApplyRootMotion;

        // T-CB20-06: скорость Animator до подмены (attackClipSpeed применяется на время каста и восстанавливается).
        private float _savedAnimatorSpeed = 1f;

        // Impact timing.
        private bool _impactFired;

        // T-CB20 S3: презентация без права на RPC (наблюдатели + предикция владельца после немедленной отправки каста).
        private bool _presentationOnly;

        // Trigger schedule: после подмены контроллера ждём LateUpdate для SetTrigger.
        private bool _triggerScheduled;

        // Позиция Y персонажа перед началом каста (для предотвращения ухода под пол).
        private float _castStartY;
        private GlobalMotionActorLink _coordinateLink;
        private GlobalMotionActorLink Coordinates => _coordinateLink ??= new GlobalMotionActorLink(this);

        public void OnGlobalMotionBaseline()
        {
            if (!Coordinates.Required) return;
            _castStartY = transform.position.y;
            DiscardCoordinateCast(); // A teleport/handoff baseline is not an origin-rebase transaction.
        }
        private void DiscardCoordinateCast()
        {
            _triggerScheduled = false;
            bool wasCasting = _isCasting;
            bool restoreRootMotion = _savedApplyRootMotion;
            if (wasCasting && _animator != null) _animator.ResetTrigger(_skillTriggerName);
            Restore();
            if (wasCasting && _animator != null) _animator.applyRootMotion = restoreRootMotion;
            _impactFired = true;
            // Do not disable the Animator, rewrite a clip, clear cooldowns or replay a queued impact on resume.
        }

        private void Awake()
        {
            _coordinateLink = new GlobalMotionActorLink(this);
            _skillStateHash = Animator.StringToHash(_skillStateName);
            if (_animator == null)
            {
                // Только активные: SkillAnimationPlayer добавляется в OnNetworkSpawn (после
                // whole-model swap при respawn), и старый body ещё жив (неактивен) до конца
                // кадра из-за deferred Destroy — его Animator брать нельзя.
                foreach (var a in GetComponentsInChildren<Animator>(false))
                {
                    if (a != null && a.runtimeAnimatorController != null) { _animator = a; break; }
                }
            }

            // Whole-model swap: подписываемся в Awake, чтобы получить BodySwapped до
            // CharacterCustomisationApplier.OnEnable (respawn race).
            var applier = GetComponent<CharacterCustomisationApplier>();
            if (applier != null)
                applier.BodySwapped += OnBodySwapped;

#if UNITY_EDITOR
            AutoDetectDefaultSkillClip();
#endif
        }

        private void OnBodySwapped(Animator newAnimator)
        {
            if (Coordinates.Required) DiscardCoordinateCast(); // Restore the OLD animator before replacing its reference.
            _animator = newAnimator;
            _originalController = null;
            _overrideCache.Clear();
        }

        private void OnDestroy()
        {
            var applier = GetComponent<CharacterCustomisationApplier>();
            if (applier != null)
                applier.BodySwapped -= OnBodySwapped;
        }

#if UNITY_EDITOR
        private void AutoDetectDefaultSkillClip()
        {
            if (_animator == null || _animator.runtimeAnimatorController == null) return;

            // Поднимаемся по цепочке AnimatorOverrideController → ... → AnimatorController
            RuntimeAnimatorController rootCtrl = _animator.runtimeAnimatorController;
            while (rootCtrl is AnimatorOverrideController aoc)
                rootCtrl = aoc.runtimeAnimatorController;

            if (rootCtrl is UnityEditor.Animations.AnimatorController editorCtrl)
            {
                foreach (var layer in editorCtrl.layers)
                {
                    foreach (var state in layer.stateMachine.states)
                    {
                        if (state.state.name == _skillStateName && state.state.motion != null)
                        {
                            _defaultSkillClipName = state.state.motion.name;
                            if (Debug.isDebugBuild)
                                Debug.Log($"[SkillAnimationPlayer] Auto-detected defaultSkillClip='{_defaultSkillClipName}' for state '{_skillStateName}'");
                            return;
                        }
                    }
                }
                Debug.LogWarning($"[SkillAnimationPlayer] State '{_skillStateName}' not found in root controller '{rootCtrl.name}'");
            }
        }
#endif

        private void LateUpdate()
        {
            if (!Coordinates.CanSimulate) { DiscardCoordinateCast(); return; }
            if (_triggerScheduled)
            {
                _triggerScheduled = false;
                _animator.ResetTrigger(_skillTriggerName);
                _animator.SetTrigger(_skillTriggerName);
                if (Debug.isDebugBuild)
                    Debug.Log($"[SkillAnimationPlayer] Delayed SkillPlay trigger fired");
            }

            // Position guard: предотвращаем уход персонажа под пол во время каста.
            // Анимация может сместить корневую кость (hips) по Y, CharacterController
            // продолжает Apply gravity, и персонаж "проваливается".
            if (_isCasting)
            {
                Vector3 pos = transform.position;
                if (pos.y < _castStartY - 0.01f)
                {
                    pos.y = _castStartY;
                    transform.position = pos;
                    if (Debug.isDebugBuild)
                        Debug.Log($"[SkillAnimationPlayer] Position guard: snapped Y back to {_castStartY:F2} (was {pos.y:F2})");
                }
            }
        }

        private void Update()
        {
            if (!Coordinates.CanSimulate) { DiscardCoordinateCast(); return; }
            if (!_isCasting || _animator == null || CurrentSkill == null || CurrentSkill.attackClip == null) return;

            float now = Time.unscaledTime;
            float elapsed = now - _castingStartTime;

            // === Watchdog (v2): принудительное восстановление по таймеру ===
            if (elapsed >= _castMaxDuration)
            {
                if (Debug.isDebugBuild)
                    Debug.Log($"[SkillAnimationPlayer] Watchdog: elapsed={elapsed:F2} >= max={_castMaxDuration:F2} — restoring");
                // T-CB20-05: анимация не дошла до impact (нет стейта Skill / кривой контроллер) —
                // удар НЕ должен теряться молча: fallback-RPC + warning.
                FireImpactFallbackOnce("watchdog");
                Restore();
                return;
            }

            var si = _animator.GetCurrentAnimatorStateInfo(0);
            bool inSkillState = si.shortNameHash == _skillStateHash || si.IsName(_skillStateName);

            // === Ждём, пока аниматор войдёт в Skill state ===
            // После подмены контроллера нужно время, чтобы trigger сработал.
            // Вместо мгновенного Restore() — ждём появления в Skill.
            if (!inSkillState && !_animator.IsInTransition(0))
            {
                return; // Ещё не началось — ждём
            }

            // === Transition ===
            if (_animator.IsInTransition(0))
            {
                var nextState = _animator.GetNextAnimatorStateInfo(0);
                bool nextIsSkill = nextState.shortNameHash == _skillStateHash || nextState.IsName(_skillStateName);
                if (nextIsSkill) return; // Переход В Skill — ждём завершения
                // Переход ИЗ Skill (exit transition) — анимация закончена
                if (Debug.isDebugBuild)
                    Debug.Log($"[SkillAnimationPlayer] Transition away from Skill — restoring");
                FireImpactFallbackOnce("transition-away");
                Restore();
                return;
            }

            // === В Skill state — активная фаза ===

            // Impact timing: если AnimationEvent не сработал — fire RPC по normalizedTime
            if (!_impactFired && si.normalizedTime >= _impactNormalizedTime)
            {
                _impactFired = true;
                FireImpactRpc();
            }

            // NormalizedTime >= 1 — анимация завершена (без transition — маловероятно, но safety)
            if (si.normalizedTime >= 1.0f)
            {
                FireImpactFallbackOnce("normalized-end");
                Restore();
            }
        }

        /// <summary>T-CB20-05: возвращает false, если каст НЕ стартовал (busy / нет Animator /
        /// override не применился) — вызывающий НЕ должен списывать кулдаун и обязан уйти в legacy-путь.
        /// T-CB20 S3: presentationOnly=true — чисто показ (RPC шлёт SkillInputService сразу по инпуту,
        /// сервер владеет hit-moment); события клипа RPC не порождают.</summary>
        public bool Play(SkillNodeConfig skill, SkillInputSlot originalSlot, bool presentationOnly = false)
        {
            if (!Coordinates.CanSimulate) return false;
            if (skill == null || skill.attackClip == null) return false;
            if (_animator == null) ResolveAnimator();
            if (_animator == null || _animator.runtimeAnimatorController == null) return false;
            if (_waitForFinish && _isCasting)
            {
                if (Debug.isDebugBuild)
                    Debug.Log($"[SkillAnimationPlayer] Busy, ignoring Play('{skill.skillId}')");
                return false;
            }

            // Создаём override-controller для этого клипа (кешируем). null = placeholder-контракт
            // контроллера нарушен (T-CB20-13): явная ошибка в GetOrCreateOverride, не тихий no-op.
            var overrideController = GetOrCreateOverride(skill.attackClip);
            if (overrideController == null) return false;

            CurrentSkill = skill;
            OriginalSlot = originalSlot;
            _presentationOnly = presentationOnly;
            _impactFired = false;
            _isCasting = true;
            _castingStartTime = Time.unscaledTime;

            // Вычисляем максимальную длительность: clip.length / speed + буфер
            float clipLength = skill.attackClip.length;
            float speed = Mathf.Max(0.01f, skill.attackClipSpeed);
            _castMaxDuration = (clipLength / speed) + _restoreTimeBuffer;

            // Сохраняем оригинал (один раз).
            if (_originalController == null) _originalController = _animator.runtimeAnimatorController;

            // T-CB20-12: root motion — политика скилла (applyRootMotion в конфиге), не форсится всем клипам.
            _savedApplyRootMotion = _animator.applyRootMotion;
            _animator.applyRootMotion = skill.applyRootMotion;

            // T-CB20-06: attackClipSpeed реально применяется к Animator на время каста.
            _savedAnimatorSpeed = _animator.speed;
            _animator.speed = speed;

            // Сохраняем Y позиции для защиты от ухода под пол (Root Transform Position Y в клипе).
            _castStartY = transform.position.y;

            // Подменяем контроллер.
            _animator.runtimeAnimatorController = overrideController;

            // Триггер НЕ ставим сразу — откладываем на LateUpdate,
            // чтобы контроллер успел инициализироваться после подмены.
            _triggerScheduled = true;

            if (Debug.isDebugBuild)
                Debug.Log($"[SkillAnimationPlayer] Playing '{skill.skillId}' clip='{skill.attackClip.name}' len={clipLength:F2}s speed={speed:F2} maxDuration={_castMaxDuration:F2} — trigger scheduled for LateUpdate");
            return true;
        }

        // T-CB20-05: единственный fallback-impact, если анимация завершилась без события/0.6.
        private void FireImpactFallbackOnce(string reason)
        {
            if (_impactFired || !_isCasting) return;
            _impactFired = true;
            Debug.LogWarning($"[SkillAnimationPlayer/T-CB20] '{reason}': impact не сработал по анимации — fallback RPC для '{CurrentSkill?.skillId}'");
            FireImpactRpc();
        }

        /// <summary>Вызывается из Animation Event в клипе (если есть).</summary>
        public void OnSkillAnimationEnd() => Restore();

        /// <summary>Вызывается из Animation Event в клипе (если есть).</summary>
        public void OnAttackImpact()
        {
            if (!Coordinates.CanSimulate) { DiscardCoordinateCast(); return; }
            if (!_isCasting || _impactFired) return;
            _impactFired = true;
            FireImpactRpc();
        }

        private void Restore()
        {
            if (!_isCasting) return;
            _isCasting = false;
            if (_animator != null && _originalController != null && _animator.runtimeAnimatorController != _originalController)
            {
                _animator.runtimeAnimatorController = _originalController;
                _animator.applyRootMotion = _savedApplyRootMotion;
                _animator.speed = _savedAnimatorSpeed; // T-CB20-06: вернуть скорость Animator
                if (Debug.isDebugBuild)
                    Debug.Log($"[SkillAnimationPlayer] Restored original controller");
            }
            _originalController = null;
            CurrentSkill = null;
            OriginalSlot = SkillInputSlot.None;
        }

        // T-CB20 S3: legacy-свинг наблюдателю по бродкасту каста без клипа / базовой атаки.
        public void PlayLegacyAttackTrigger()
        {
            if (!Coordinates.CanSimulate) return;
            if (_animator == null) ResolveAnimator();
            if (_animator != null) _animator.SetTrigger("Attack");
        }

        private void ResolveAnimator()
        {
            foreach (var a in GetComponentsInChildren<Animator>(false))
            {
                if (a != null && a.runtimeAnimatorController != null) { _animator = a; break; }
            }
        }

        private void FireImpactRpc()
        {
            if (_presentationOnly) return; // T-CB20 S3: показ не порождает RPC — его шлёт инпут сразу
            if (!Coordinates.CanSimulate) return;
            var sis = Coordinates.Required ? GetComponent<SkillInputService>() : SkillInputService.Instance;
            if (sis != null) sis.TryActivate(OriginalSlot, skipAnimation: true);
        }

        private AnimatorOverrideController GetOrCreateOverride(AnimationClip clip)
        {
            int key = (int)EntityId.ToULong(clip.GetEntityId());
            if (_overrideCache.TryGetValue(key, out var cached)) return cached;

            var baseCtrl = _animator.runtimeAnimatorController;
            var overrideCtrl = new AnimatorOverrideController(baseCtrl);

            // Unity 6: AnimatorOverrideController.this[string] работает ТОЛЬКО по имени клипа,
            // не по имени состояния (T-INP-08). Используем имя оригинального клипа для Skill state.
            // T-CB20-13: валидируем рантайм-резолвом — раньше при несовпадении имени placeholder
            // (female-контроллер, чужой риг) override молча не применялся и играл placeholder.
            string placeholderName = ResolvePlaceholderClipName(overrideCtrl);
            if (string.IsNullOrEmpty(placeholderName))
            {
                Debug.LogError($"[SkillAnimationPlayer/T-CB20] Не найден placeholder-клип стейта '{_skillStateName}' " +
                               $"(ожидался '{_defaultSkillClipName}') в контроллере '{baseCtrl.name}'. " +
                               $"Клип '{clip.name}' НЕ будет проигран. Проверьте Animator Controller игрока.");
                return null;
            }

            overrideCtrl[placeholderName] = clip;
            _overrideCache[key] = overrideCtrl;
            return overrideCtrl;
        }

        // Рантайм-резолв имени placeholder-клипа: сначала сериализованное имя, затем любой
        // оригинальный клип со словом Attack в имени (покрывает female-override цепочки).
        private string ResolvePlaceholderClipName(AnimatorOverrideController overrideCtrl)
        {
            var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            overrideCtrl.GetOverrides(pairs);
            if (pairs.Count == 0) return !string.IsNullOrEmpty(_defaultSkillClipName) ? _defaultSkillClipName : null;

            if (!string.IsNullOrEmpty(_defaultSkillClipName))
            {
                for (int i = 0; i < pairs.Count; i++)
                    if (pairs[i].Key != null && pairs[i].Key.name == _defaultSkillClipName)
                        return _defaultSkillClipName;
            }
            for (int i = 0; i < pairs.Count; i++)
                if (pairs[i].Key != null && pairs[i].Key.name.IndexOf("Attack", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return pairs[i].Key.name;
            return null;
        }
    }
}