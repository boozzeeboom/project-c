// Project C: Real-Time Combat Engine — T-RTC07
// CombatClientState: singleton MonoBehaviour, клиентский event-bus для combat UI/notifications.
// Design: docs/Character/Skills/real-time-combat/10_DESIGN.md §6, 20_TECHNICAL.md §2.2.
//
// Создаётся в NetworkManagerController.Awake() → CreateCombatClientState() (root GO, DontDestroyOnLoad).
// Server broadcast DamageResultDto → AttackLandedTargetRpc → CombatClientState.HandleAttackLanded.

using System;
using Unity.Netcode;
using UnityEngine;
using ProjectC.Combat.Core;
using ProjectC.Combat.Network;
using ProjectC.Skills.Vfx;  // T-VFX01: SkillVfxService
using ProjectLog = ProjectC.Core.ProjectLog;

namespace ProjectC.Combat.Client
{
    public class CombatClientState : MonoBehaviour
    {
        public static CombatClientState Instance { get; private set; }

        /// <summary>Стреляет при получении AttackLandedTargetRpc (hit или miss). Полезно для UI / SFX.</summary>
        public event Action<DamageResult> OnAttackLanded;
        /// <summary>Стреляет только при result.isHit (урон реально нанесён).</summary>
        public event Action<DamageResult> OnDamageDealt;
        /// <summary>Стреляет при result.isHit && target HP → 0.</summary>
        public event Action<DamageResult> OnEntityKilled;
        /// <summary>OutOfRange / OnCooldown / AlreadyDead error.</summary>
        public event Action<string> OnAttackError;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[CombatClientState] Duplicate instance, destroying.");
                Destroy(this);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            Debug.Log("[CombatClientState] Awake: singleton created.");
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // === Server → Client handlers ===

        [Header("Projectile")]
        [Tooltip("Время полёта снаряда (сек). Меньше = быстрее.")]
        [SerializeField] private float _projectileTravelTime = 0.25f;

        public void HandleAttackLanded(DamageResultDto dto)
        {
            var result = ToResult(dto);
            OnAttackLanded?.Invoke(result);

            // T-VFX01: Impact VFX для всех попаданий.
            if (result.isHit)
            {
                var vfxService = SkillVfxService.Instance;
                if (vfxService != null)
                {
                    // Ищем SkillNodeConfig по skillId из DTO (если передан).
                    // DTO пока не несёт skillId — impact будет без config'а (generic).
                    // В Phase 2 добавим skillId в DamageResultDto.
                    vfxService.PlayImpactVfx(null, result.targetPosition,
                        result.damageType, result.isCrit);
                }
            }

            // Phase R2: ProjectileVisual для ranged атак (Ballistic/Mesium).
            if (result.isHit && (result.damageType == DamageType.Ballistic || result.damageType == DamageType.Mesium))
            {
                Color trailColor = result.damageType == DamageType.Mesium
                    ? new Color(0.2f, 1f, 0.5f)  // green (mesium)
                    : new Color(1f, 0.85f, 0.3f); // yellow/orange (bolt/bullet)
                if (ProjectLog.Verbose && Debug.isDebugBuild) Debug.Log($"[CombatClientState] Spawning ProjectileVisual: type={result.damageType}, from={result.attackerPosition}, to={result.targetPosition}");


                ProjectileVisual.Fire(result.attackerPosition, result.targetPosition, _projectileTravelTime, trailColor);
            }

            if (ProjectLog.Verbose && Debug.isDebugBuild)
            {
                if (result.isHit)
                {
                    Debug.Log($"[CombatClientState] AttackLanded: attacker={result.attackerId} → target={result.targetId}, dmg={result.finalDamage}, crit={result.isCrit}, type={result.damageType}");
                }
                else
                {
                    Debug.Log($"[CombatClientState] AttackMissed: attacker={result.attackerId} → target={result.targetId}, hitChance={result.hitChance:F2}");
                }
            }

            if (result.isHit) OnDamageDealt?.Invoke(result);
        }

        public void HandleEntityKilled(DamageResultDto dto)
        {
            var result = ToResult(dto);
            OnEntityKilled?.Invoke(result);
            if (ProjectLog.Verbose && Debug.isDebugBuild)
            {
                Debug.Log($"[CombatClientState] EntityKilled: target={result.targetId}, finalDmg={result.finalDamage}");
            }
        }

        public void HandleError(string code)
        {
            OnAttackError?.Invoke(code);
            if (ProjectLog.Verbose && Debug.isDebugBuild) Debug.Log($"[CombatClientState] AttackError: {code}");
        }

        // T-CB20 S3: презентация каста у наблюдателей. Владелец играет предиктивно по инпуту
        // (SkillInputService) и свой бродкаст игнорирует. NPC сюда не попадают (их анимацию
        // реплицирует NetworkAnimator) — резолв только по игрокам.
        public void HandleSkillCastStarted(ulong casterId, string skillId, ulong castSeq)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null) return;
            if (nm.IsClient && nm.LocalClientId == casterId) return;
            var playerObj = nm.SpawnManager.GetPlayerNetworkObject(casterId);
            if (playerObj == null) return;

            var animPlayer = playerObj.GetComponent<ProjectC.Skills.SkillAnimationPlayer>();
            if (animPlayer == null) return;

            if (!string.IsNullOrEmpty(skillId) &&
                ProjectC.Skills.SkillsClientState.Instance != null &&
                ProjectC.Skills.SkillsClientState.Instance.TryGetSkillConfig(skillId, out var cfg) &&
                cfg != null && cfg.attackClip != null)
            {
                animPlayer.Play(cfg, ProjectC.Skills.SkillInputSlot.None, presentationOnly: true);
            }
            else
            {
                animPlayer.PlayLegacyAttackTrigger();
            }
        }

        private static DamageResult ToResult(DamageResultDto dto)
        {
            return new DamageResult
            {
                baseAttack = dto.baseAttack,
                locMult = dto.locMult,
                critMult = dto.critMult,
                skillMult = dto.skillMult,
                hitChance = dto.hitChance,
                preDefenseDamage = dto.preDefenseDamage,
                effectiveDefense = dto.effectiveDefense,
                finalDamage = dto.finalDamage,
                isCrit = dto.isCrit,
                isHit = dto.isHit,
                hitLocation = dto.hitLocation,
                damageType = (DamageType)dto.damageType,
                attackerId = dto.attackerId,
                targetId = dto.targetId,
                sourceId = dto.sourceId,
                attackerPosition = dto.attackerPosition,
                targetPosition = dto.targetPosition,
            };
        }
    }
}
