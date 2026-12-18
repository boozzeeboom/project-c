// Project C: Real-Time Combat Engine — T-RTC06 + T-RTC08
// CombatServer: NetworkBehaviour, server-authoritative hub для combat.
// Design: docs/Character/Skills/real-time-combat/10_DESIGN.md §5, 20_TECHNICAL.md §2-3.
//
// Scene-placed в BootstrapScene (Phase: scene-integration). Singleton через Instance.
// Не знает о Player/Npc/Ship — работает через IAttacker/IDamageTarget/IDamageSource.
//
// Flow: client → RequestAttackRpc → ResolveAttack → DamageCalculator → broadcast AttackLandedTargetRpc.

using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using ProjectC.Combat.Client;
using ProjectC.Combat.Core;
using ProjectC.Combat.Network;
using ProjectC.Core;
using ProjectC.Items;

namespace ProjectC.Combat
{
    public class CombatServer : NetworkBehaviour
    {
        public static CombatServer Instance { get; private set; }
        private static readonly IRangePolicy _meleeRange = new MeleeRangePolicy();
        private static readonly IRangePolicy _rangedRange = new RangedRangePolicy();

        [Header("Debug")]
        [Tooltip("Включить подробные логи в консоль.")]
        [SerializeField] private bool _debugLog = false;

        // === Registries (server-side only) ===
        private readonly Dictionary<ulong, IAttacker> _attackers = new Dictionary<ulong, IAttacker>();
        private readonly Dictionary<ulong, IDamageTarget> _targets = new Dictionary<ulong, IDamageTarget>();

        // === Cooldown (per 2.3 — централизованно в CombatServer) ===
        // (attackerId, sourceId) → readyTime (Time.unscaledTime)
        private readonly Dictionary<(ulong, ulong), float> _cooldowns = new Dictionary<(ulong, ulong), float>();

        // === T-CB20 S3: серверный планировщик каста (hitMomentSeconds) ===
        // Валидация и кулдаун — в момент запроса; урон — в момент удара по снапшоту.
        // Сервер НЕ читает AnimationClip: момент задаёт SkillNodeConfig.hitMomentSeconds.
        private struct PendingSkillCast
        {
            public float ResolveTime;
            public float ScheduleTime;
            public ulong AttackerId;
            public string SkillId;
            public ulong PrimaryTargetId;
            public ulong SourceId;
            public Vector3? TargetPoint;
            public Vector3 ForwardOverride; // T-CB20-04: направление на момент каста, а не на момент удара
            public ulong CastSeq;
        }
        private readonly List<PendingSkillCast> _pendingCasts = new List<PendingSkillCast>();

        private void Update()
        {
            if (!IsServer || _pendingCasts.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = _pendingCasts.Count - 1; i >= 0; i--)
            {
                if (_pendingCasts[i].ResolveTime > now) continue;
                var pending = _pendingCasts[i];
                _pendingCasts.RemoveAt(i);
                ResolvePendingCast(pending);
            }
        }

        // === Rate limit (anti-spam, 10 ops/sec per client) ===
        private readonly Dictionary<ulong, float> _nextAllowedTime = new Dictionary<ulong, float>();
        private const float RATE_LIMIT_INTERVAL = 0.1f;

        // === Lifecycle ===

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (!IsServer) return;
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[CombatServer] OnNetworkSpawn: another Instance already set. Replacing.");
            }
            Instance = this;
            if (_debugLog) Debug.Log("[CombatServer] OnNetworkSpawn: Instance set, IsServer=True.");

            RecoverExistingEntities();

            if (IsInvoking(nameof(RecoverExistingEntities)))
            {
                CancelInvoke(nameof(RecoverExistingEntities));
            }
            Invoke(nameof(RecoverExistingEntities), 1.0f);
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            if (Instance == this) Instance = null;
        }

        private void RecoverExistingEntities()
        {
            // T-PERF70: раньше четыре FindObjectsByType по всей сцене давали ~74 мс спайка
            // (f146) на старте/через 1 с. Все четыре типа — NetworkBehaviour, поэтому берём
            // их с уже заспавненных NetworkObject (SpawnedObjects — десятки, не тысячи).
            NetworkManager manager = NetworkManager.Singleton;
            var spawnManager = manager != null ? manager.SpawnManager : null;
            if (spawnManager == null) return;

            foreach (var kv in spawnManager.SpawnedObjects)
            {
                var obj = kv.Value;
                if (obj == null || !obj.IsSpawned) continue;

                var playerAttackers = obj.GetComponentsInChildren<PlayerAttacker>(false);
                for (int i = 0; i < playerAttackers.Length; i++)
                {
                    var pa = playerAttackers[i];
                    if (pa == null) continue;
                    ulong id = pa.ClientId;
                    if (!_attackers.ContainsKey(id))
                    {
                        _attackers[id] = pa;
                        if (_debugLog && ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[CombatServer] RecoverExistingEntities: registered PlayerAttacker id={id}");
                    }
                }

                var playerTargets = obj.GetComponentsInChildren<PlayerTarget>(false);
                for (int i = 0; i < playerTargets.Length; i++)
                {
                    var pt = playerTargets[i];
                    if (pt == null) continue;
                    ulong id = pt.ClientId;
                    if (!_targets.ContainsKey(id))
                    {
                        _targets[id] = pt;
                        if (_debugLog && ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[CombatServer] RecoverExistingEntities: registered PlayerTarget id={id}");
                    }
                }

                var npcAttackers = obj.GetComponentsInChildren<NpcAttacker>(false);
                for (int i = 0; i < npcAttackers.Length; i++)
                {
                    var na = npcAttackers[i];
                    if (na == null) continue;
                    ulong id = na.GetAttackerId();
                    if (id == 0) continue;
                    if (!_attackers.ContainsKey(id))
                    {
                        _attackers[id] = na;
                        if (_debugLog && ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[CombatServer] RecoverExistingEntities: registered NpcAttacker id={id}");
                    }
                }

                var npcTargets = obj.GetComponentsInChildren<NpcTarget>(false);
                for (int i = 0; i < npcTargets.Length; i++)
                {
                    var nt = npcTargets[i];
                    if (nt == null) continue;
                    ulong id = nt.GetTargetId();
                    if (id == 0) continue;
                    if (!_targets.ContainsKey(id))
                    {
                        _targets[id] = nt;
                        if (_debugLog && ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[CombatServer] RecoverExistingEntities: registered NpcTarget id={id}");
                    }
                }
            }

            if (_debugLog && ProjectC.Core.ProjectLog.Verbose)
            {
                Debug.Log($"[CombatServer] RecoverExistingEntities done: attackers={_attackers.Count}, targets={_targets.Count}");
            }
        }

        public void RegisterAttacker(ulong id, IAttacker attacker)
        {
            if (attacker == null) return;
            _attackers[id] = attacker;
            if (_debugLog && ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[CombatServer] Registered attacker id={id} ({attacker.GetType().Name})");
        }

        public void RegisterTarget(ulong id, IDamageTarget target)
        {
            if (target == null) return;
            _targets[id] = target;
            if (_debugLog && ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[CombatServer] Registered target id={id} ({target.GetType().Name})");
        }

        public void UnregisterAttacker(ulong id) { _attackers.Remove(id); }
        public void UnregisterTarget(ulong id) { _targets.Remove(id); }

        public bool IsCooldownReady(ulong attackerId, ulong sourceId, float now)
        {
            return !_cooldowns.TryGetValue((attackerId, sourceId), out float ready) || now >= ready;
        }

        public void SetCooldown(ulong attackerId, ulong sourceId, float until)
        {
            _cooldowns[(attackerId, sourceId)] = until;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestAttackRpc(ulong targetId, ulong sourceId, RpcParams rpcParams = default)
        {
            ulong attackerId = rpcParams.Receive.SenderClientId;
            if (!RateLimit(attackerId)) return;
            ResolveAttack(attackerId, targetId, sourceId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestSkillCastRpc(string skillId, ulong primaryTargetId, ulong sourceId, ulong castSeq = 0, RpcParams rpcParams = default)
        {
            ulong attackerId = rpcParams.Receive.SenderClientId;
            if (!RateLimit(attackerId)) return;
            ResolveSkillCast(attackerId, skillId, primaryTargetId, sourceId, null, castSeq);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestSkillCastAtPointRpc(string skillId, Vector3 targetPoint, ulong sourceId, ulong castSeq = 0, RpcParams rpcParams = default)
        {
            ulong attackerId = rpcParams.Receive.SenderClientId;
            if (!RateLimit(attackerId)) return;
            ResolveSkillCast(attackerId, skillId, 0UL, sourceId, targetPoint, castSeq);
        }

        // T-CB20 S3: бродкаст старта каста всем клиентам — презентация анимации у наблюдателей
        // (владелец играет предиктивно и свой бродкаст игнорирует). Раньше каст видел только кастер.
        [Rpc(SendTo.SpecifiedInParams)]
        public void SkillCastStartedTargetRpc(ulong casterId, string skillId, ulong castSeq, RpcParams rpcParams)
        {
            var state = CombatClientState.Instance;
            if (state != null) state.HandleSkillCastStarted(casterId, skillId, castSeq);
        }

        private void BroadcastSkillCastStarted(ulong casterId, string skillId, ulong castSeq)
        {
            var rpcParams = new RpcParams { Send = new RpcSendParams { Target = RpcTarget.Everyone } };
            SkillCastStartedTargetRpc(casterId, skillId, castSeq, rpcParams);
        }

        public void ResolveAttack(ulong attackerId, ulong targetId, ulong sourceId)
        {
            if (!_attackers.TryGetValue(attackerId, out var attacker))
            {
                if (_debugLog) Debug.LogWarning($"[CombatServer] ResolveAttack: attacker {attackerId} not registered.");
                return;
            }
            if (!_targets.TryGetValue(targetId, out var target))
            {
                if (_debugLog) Debug.LogWarning($"[CombatServer] ResolveAttack: target {targetId} not registered.");
                return;
            }
            if (!target.IsAlive()) { SendErrorToClient(attackerId, "AlreadyDead"); return; }
            if (!attacker.IsAlive()) return;

            // Self-damage guard: basic attacks should never hit the attacker.
            if (targetId == attackerId)
            {
                if (_debugLog) Debug.LogWarning($"[CombatServer] ResolveAttack: attacker {attackerId} targeted self — blocked.");
                return;
            }

            var source = attacker.GetDamageSource(sourceId);
            if (source == null) { SendErrorToClient(attackerId, "InvalidSource"); return; }

            float now = Time.unscaledTime;
            if (!attacker.CanAttack(source, now)) { SendErrorToClient(attackerId, "OnCooldown"); return; }

            // T-LOCK-01: Obstruction check для unarmed/melee (ResolveAttack).
            // Серверный raycast от атакующего к цели. Если другой IDamageTarget на пути —
            // перенаправляем урон в него. Если стена — miss.
            {
                Vector3 attackerPos = attacker.GetPosition() + Vector3.up * 1.2f;
                Vector3 toTarget = target.GetPosition() - attackerPos;
                float tDist = toTarget.magnitude;
                if (tDist > 0.01f && Physics.Raycast(attackerPos, toTarget.normalized,
                    out RaycastHit obsHit, tDist, ~0, QueryTriggerInteraction.Ignore))
                {
                    var obstruction = obsHit.collider.GetComponentInParent<IDamageTarget>();
                    if (obstruction != null && obstruction.GetTargetId() != targetId)
                    {
                        if (_debugLog && ProjectLog.Verbose) Debug.Log($"[CombatServer/Obstruction] ResolveAttack: target={target.GetDisplayName()} blocked by {obstruction.GetDisplayName()}, redirecting damage");
                        target = obstruction;
                        targetId = target.GetTargetId();
                    }
                    else if (obstruction == null)
                    {
                        if (_debugLog && ProjectLog.Verbose) Debug.Log($"[CombatServer/Obstruction] ResolveAttack: target={target.GetDisplayName()} blocked by non-damageable ({obsHit.collider.name}), MISS");

                        SendErrorToClient(attackerId, "LineOfSightBlocked");
                        return;
                    }
                    // else: obstruction == target — OK.
                }
            }

            IRangePolicy rangePolicy = source.GetRange() < 3.0f ? _meleeRange : _rangedRange;

            if (!rangePolicy.IsInRange(attacker, target, source))
            {
                SendErrorToClient(attackerId, "OutOfRange");
                return;
            }

            var result = DamageCalculator.Calculate(attacker, target, source, rangePolicy);
            float attackCooldown = ComputeAdjustedCooldown(attacker, source.GetCooldownSeconds(), null);
            attacker.SetCooldown(source, now + attackCooldown);

            if (_debugLog && ProjectLog.Verbose)
            {
                if (result.isHit)
                    Debug.Log($"[DamageCalculator] attacker={attackerId} → target={targetId}, source={source.GetDisplayName()}: baseAttack={result.baseAttack}, hitChance={result.hitChance:F2}, isHit=True, isCrit={result.isCrit}, preDefense={result.preDefenseDamage}, defense={result.effectiveDefense}, final={result.finalDamage}, type={result.damageType}");
                else
                    Debug.Log($"[DamageCalculator] attacker={attackerId} → target={targetId}, source={source.GetDisplayName()}: MISS (hitChance={result.hitChance:F2})");
            }

            // T-CB20 S3: базовая атака тоже анонсируется наблюдателям (legacy-свинг на их клиентах).
            BroadcastSkillCastStarted(attackerId, "", 0);

            if (result.isHit) target.ApplyDamage(result, attackerId);

            var dto = DamageResultDto.FromResult(result);
            var rpcParams = new RpcParams { Send = new RpcSendParams { Target = RpcTarget.Everyone } };
            AttackLandedTargetRpc(dto, rpcParams);

            WorldEventBus.Publish(new AttackLandedEvent { PlayerId = attackerId, Result = result });
            if (result.isHit) WorldEventBus.Publish(new DamageDealtEvent { PlayerId = attackerId, Result = result });
            if (result.isHit && !target.IsAlive())
            {
                WorldEventBus.Publish(new EntityKilledEvent { PlayerId = attackerId, Result = result });
                EntityKilledTargetRpc(dto, rpcParams);
            }
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void AttackLandedTargetRpc(DamageResultDto dto, RpcParams rpcParams)
        {
            var state = CombatClientState.Instance;
            if (state != null) state.HandleAttackLanded(dto);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void EntityKilledTargetRpc(DamageResultDto dto, RpcParams rpcParams)
        {
            var state = CombatClientState.Instance;
            if (state != null) state.HandleEntityKilled(dto);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void AttackErrorTargetRpc(ulong clientId, string code, RpcParams rpcParams)
        {
            var state = CombatClientState.Instance;
            if (state != null) state.HandleError(code);
        }

        private bool RateLimit(ulong clientId)
        {
            float now = Time.unscaledTime;
            if (_nextAllowedTime.TryGetValue(clientId, out float next) && now < next) return false;
            _nextAllowedTime[clientId] = now + RATE_LIMIT_INTERVAL;
            return true;
        }

        private void SendErrorToClient(ulong clientId, string code)
        {
            var rpcParams = new RpcParams { Send = new RpcSendParams { Target = RpcTarget.Single(clientId, RpcTargetUse.Temp) } };
            AttackErrorTargetRpc(clientId, code, rpcParams);
            if (_debugLog && ProjectLog.Verbose) Debug.Log($"[CombatServer] AttackError → client={clientId}: {code}");
        }

        public void ResolveSkillCast(ulong attackerId, string skillId, ulong primaryTargetId, ulong sourceId, Vector3? targetPoint = null, ulong castSeq = 0)
        {
            if (string.IsNullOrEmpty(skillId))
            {
                SendErrorToClient(attackerId, "EmptySkillId");
                return;
            }

            if (!_attackers.TryGetValue(attackerId, out var attacker))
            {
                if (_debugLog) Debug.LogWarning($"[CombatServer] ResolveSkillCast: attacker {attackerId} not registered.");
                return;
            }

            if (!attacker.IsAlive())
            {
                if (_debugLog) Debug.LogWarning($"[CombatServer] ResolveSkillCast: attacker {attackerId} not alive.");
                return;
            }

            var skillsWorld = ProjectC.Skills.SkillsWorld.Instance;
            if (skillsWorld == null)
            {
                SendErrorToClient(attackerId, "SkillsWorldMissing");
                return;
            }
            if (!skillsWorld.TryGetSkill(skillId, out var skillConfig) || skillConfig == null)
            {
                if (_debugLog) Debug.LogWarning($"[CombatServer] ResolveSkillCast: skillId '{skillId}' not found.");
                SendErrorToClient(attackerId, "UnknownSkill");
                return;
            }
            if (!skillConfig.isActive)
            {
                SendErrorToClient(attackerId, "SkillNotActive");
                return;
            }

            // T-CB20/K02: серверный гейт изученного навыка. Раньше любой клиент мог прямым
            // RPC кастовать любой активный скилл, не изучая его (проверка была только на клиенте).
            // NPC-атакеры не затрагиваем: их скиллы выдаёт NpcSkillSet, не изучение игроком.
            if (attacker.IsPlayer() && !skillsWorld.HasLearnedSkill(attackerId, skillId))
            {
                SendErrorToClient(attackerId, "SkillNotLearned");
                return;
            }

            var source = attacker.GetDamageSource(sourceId);
            
            // R5: If source not found but sourceId looks like an equipped weapon (non-zero, non-thrown),
            // try rebuilding PlayerAttacker sources — RebuildSources may have run before equipment was loaded.
            if (source == null && sourceId != 0)
            {
                if (attacker is PlayerAttacker pa)
                {
                    pa.RebuildSources();
                    source = attacker.GetDamageSource(sourceId);
                    if (source != null && _debugLog)
                        Debug.Log($"[CombatServer/R5] RebuildSources recovered: sourceId={sourceId} → {source.GetDisplayName()}");
                }
            }
            
            // R4: for thrown skills, resolve damage source from inventory (throwables are not equipped).
            // NPCs provide their own NpcSkillDamageSource — skip inventory lookup.
            bool useTargetPoint = targetPoint.HasValue && targetPoint.Value.sqrMagnitude > 0.01f;
            if (useTargetPoint && (source == null || source.GetDisplayName() == "Unarmed") && attacker.IsPlayer())
            {
                source = ResolveThrowableSourceFromInventory(attackerId);
            }
            
            if (source == null)
            {
                if (_debugLog) Debug.LogWarning($"[CombatServer] ResolveSkillCast: InvalidSource — sourceId={sourceId} not found in attacker's active sources (count={attacker.GetActiveDamageSources().Count}). skill='{skillId}'");

                SendErrorToClient(attackerId, "InvalidSource");
                return;
            }

            // T-CB20/T-CB20-01: серверная проверка requiredWeaponMask (раньше — только клиент
            // в SkillInputService.CheckWeaponMask). Класс оружия берём по эффективному sourceId
            // источника: для throwable-пути это itemId из инвентаря (WeaponDamageSource хранит его).
            if (attacker.IsPlayer() && skillConfig.requiredWeaponMask != ProjectC.Equipment.WeaponClassMask.None)
            {
                var weaponBit = ProjectC.Equipment.WeaponClassMask.None;
                ulong effectiveSourceId = source.GetSourceId();
                var invForMask = InventoryWorld.Instance;
                if (effectiveSourceId != 0 && invForMask != null &&
                    invForMask.GetItemDefinition((int)effectiveSourceId) is ProjectC.Equipment.WeaponItemData wid)
                {
                    weaponBit = (ProjectC.Equipment.WeaponClassMask)(1 << (int)wid.weaponClass);
                }
                if ((skillConfig.requiredWeaponMask & weaponBit) == 0)
                {
                    SendErrorToClient(attackerId, "WeaponMismatch");
                    return;
                }
            }

            float now = Time.unscaledTime;
            if (!attacker.CanAttack(source, now))
            {
                SendErrorToClient(attackerId, "OnCooldown");
                return;
            }

            // T-CB20-02/T-CB20-09: точка броска — в пределах throwRange (±2м допуск на лаг),
            // боезапас строго ≥ throwCount. Раньше: граната в любую точку мира и частичное
            // списание при касте «вникуда».
            if (useTargetPoint && attacker.IsPlayer())
            {
                float throwRange = skillConfig.throwRange > 0f ? skillConfig.throwRange : 25f;
                float distToPoint = Vector3.Distance(attacker.GetPosition(), targetPoint.Value);
                if (distToPoint > throwRange + 2f)
                {
                    SendErrorToClient(attackerId, "OutOfRange");
                    return;
                }
                int needThrowables = Mathf.Max(1, skillConfig.throwCount);
                if (CountThrowablesInInventory(attackerId) < needThrowables)
                {
                    SendErrorToClient(attackerId, "NoAmmo");
                    return;
                }
            }

            // R4: consume throwable(s) BEFORE target collection.
            // NPCs have unlimited ammo — skip inventory consumption.
            if (useTargetPoint && attacker.IsPlayer())
            {
                int consumeCount = Mathf.Max(1, skillConfig.throwCount);
                ConsumeThrowableFromInventory(attackerId, consumeCount);
            }

            // T-CB20 S3: валидация пройдена, каст закоммичен (предметы/боезапас уже списаны выше).
            // Сервер владеет hit-moment: при hitMomentSeconds>0 урон откладывается на серверный
            // таймер по СНАПШОТУ цели/точки — клиентская анимация момент удара больше не определяет.
            BroadcastSkillCastStarted(attackerId, skillId, castSeq);
            float hitDelay = skillConfig.hitMomentSeconds;
            if (hitDelay > 0.01f)
            {
                float baseCdAtSchedule = skillConfig.cooldownSeconds > 0.05f ? skillConfig.cooldownSeconds : source.GetCooldownSeconds();
                attacker.SetCooldown(source, now + ComputeAdjustedCooldown(attacker, baseCdAtSchedule, skillConfig));
                Vector3 snapshotForward = Vector3.forward;
                if (attacker is MonoBehaviour mbSnap && mbSnap.transform != null) snapshotForward = mbSnap.transform.forward;
                _pendingCasts.Add(new PendingSkillCast
                {
                    ResolveTime = now + hitDelay,
                    ScheduleTime = now,
                    AttackerId = attackerId,
                    SkillId = skillId,
                    PrimaryTargetId = primaryTargetId,
                    SourceId = sourceId,
                    TargetPoint = targetPoint,
                    ForwardOverride = snapshotForward,
                    CastSeq = castSeq,
                });
                if (_debugLog) Debug.Log($"[CombatServer/T-CB20] SkillCast scheduled: skill='{skillId}' caster={attackerId} seq={castSeq} hitDelay={hitDelay:F2}s");
                return;
            }

            ResolveSkillCastResolved(attackerId, skillId, primaryTargetId, sourceId, targetPoint,
                skillConfig, source, attacker, useTargetPoint, now, cooldownAlreadySet: false, forwardOverride: null);
        }

        // T-CB20 S3: отложенный резолв по расписанию. Кулдаун уже списан в момент schedule.
        private void ResolvePendingCast(PendingSkillCast pending)
        {
            if (!_attackers.TryGetValue(pending.AttackerId, out var attacker))
            {
                if (_debugLog) Debug.LogWarning($"[CombatServer/T-CB20] PendingCast dropped: attacker {pending.AttackerId} not registered (skill='{pending.SkillId}').");
                return;
            }
            if (!attacker.IsAlive())
            {
                if (_debugLog) Debug.Log($"[CombatServer/T-CB20] PendingCast dropped: attacker {pending.AttackerId} dead before hitMoment (skill='{pending.SkillId}').");
                return;
            }
            var skillsWorld = ProjectC.Skills.SkillsWorld.Instance;
            if (skillsWorld == null || !skillsWorld.TryGetSkill(pending.SkillId, out var skillConfig) || skillConfig == null)
            {
                if (_debugLog) Debug.LogWarning($"[CombatServer/T-CB20] PendingCast dropped: skill '{pending.SkillId}' no longer resolvable.");
                return;
            }

            // Источник перерезолвим на момент удара (оружие могли сменить за время замаха).
            var source = attacker.GetDamageSource(pending.SourceId);
            if (source == null && pending.SourceId != 0 && attacker is PlayerAttacker pa)
            {
                pa.RebuildSources();
                source = attacker.GetDamageSource(pending.SourceId);
            }
            bool useTargetPoint = pending.TargetPoint.HasValue && pending.TargetPoint.Value.sqrMagnitude > 0.01f;
            if (useTargetPoint && (source == null || source.GetDisplayName() == "Unarmed") && attacker.IsPlayer())
                source = ResolveThrowableSourceFromInventory(pending.AttackerId);
            if (source == null)
            {
                if (_debugLog) Debug.LogWarning($"[CombatServer/T-CB20] PendingCast dropped: source {pending.SourceId} gone at hitMoment (skill='{pending.SkillId}').");
                return;
            }

            ResolveSkillCastResolved(pending.AttackerId, pending.SkillId, pending.PrimaryTargetId, pending.SourceId,
                pending.TargetPoint, skillConfig, source, attacker, useTargetPoint, pending.ScheduleTime, cooldownAlreadySet: true, forwardOverride: pending.ForwardOverride);
        }

        // Тело резолва скилла (цели → расчёт → broadcast). Вынесено из ResolveSkillCast без смены логики (T-CB20 S3).
        private void ResolveSkillCastResolved(ulong attackerId, string skillId, ulong primaryTargetId, ulong sourceId,
            Vector3? targetPoint, ProjectC.Skills.SkillNodeConfig skillConfig, IDamageSource source, IAttacker attacker,
            bool useTargetPoint, float now, bool cooldownAlreadySet, Vector3? forwardOverride)
        {
            Vector3 aoeOrigin;
            if (useTargetPoint) { aoeOrigin = targetPoint.Value; }
            else { aoeOrigin = attacker.GetPosition() + Vector3.up * 1.2f; }

            Vector3 forward = Vector3.forward;
            if (forwardOverride.HasValue) forward = forwardOverride.Value;
            else if (attacker is MonoBehaviour mb && mb.transform != null) { forward = mb.transform.forward; }

            if (_debugLog) Debug.Log($"[CombatServer] ResolveSkillCast: skill='{skillId}' aoeOrigin={aoeOrigin} aoeSize={skillConfig.aoeSize} useTargetPoint={useTargetPoint} targetsInRegistry={_targets.Count}");


            var results = new System.Collections.Generic.List<ProjectC.Combat.Core.IDamageTarget>();
            var hitPoints = new System.Collections.Generic.List<Vector3>();

            // R5: For ranged single-target skills, log the resolved source for debugging.
            bool isRangedSingleTarget = skillConfig.discipline == ProjectC.Skills.CombatDiscipline.Ranged
                && skillConfig.subtype != ProjectC.Skills.CombatSubtype.Throwables
                && skillConfig.aoeFormula == ProjectC.Skills.AoeFormula.SingleTarget;

            if (isRangedSingleTarget)
            {
                if (_debugLog) Debug.Log($"[CombatServer/R5] Ranged single-target: skill='{skillId}' sourceId={sourceId} source={source?.GetDisplayName() ?? "NULL"} sourceType={source?.GetDamageType().ToString() ?? "N/A"} sourceRange={source?.GetRange() ?? 0f:F1}m");

            }

            if (skillConfig.aoeFormula == ProjectC.Skills.AoeFormula.SingleTarget)
            {
                // T-LOCK-01: Obstruction check for locked/primary target.
                // Server-side raycast: attacker → preferredTarget.
                // If obstruction = another IDamageTarget → redirect damage.
                // If obstruction = non-damageable (wall) → miss.
                if (primaryTargetId != 0 && _targets.TryGetValue(primaryTargetId, out var preferredTarget))
                {
                    Vector3 attackerPos = attacker.GetPosition() + Vector3.up * 1.2f;
                    Vector3 toPreferred = preferredTarget.GetPosition() - attackerPos;
                    float dist = toPreferred.magnitude;

                    if (dist > 0.01f && Physics.Raycast(attackerPos, toPreferred.normalized,
                        out RaycastHit obstructionHit, dist, ~0, QueryTriggerInteraction.Ignore))
                    {
                        var obstruction = obstructionHit.collider.GetComponentInParent<ProjectC.Combat.Core.IDamageTarget>();
                        if (obstruction != null && obstruction.GetTargetId() != primaryTargetId)
                        {
                            // Obstruction is another damageable — redirect damage to it.
                            if (_debugLog) Debug.Log($"[CombatServer/Obstruction] skill='{skillId}': preferred={preferredTarget.GetDisplayName()} blocked by {obstruction.GetDisplayName()}, redirecting damage");

                            results.Add(obstruction);
                            hitPoints.Add(obstructionHit.point);
                        }
                        else if (obstruction == null)
                        {
                            // Raycast hit a wall/terrain — shot blocked, miss.
                            if (_debugLog) Debug.Log($"[CombatServer/Obstruction] skill='{skillId}': preferred={preferredTarget.GetDisplayName()} blocked by non-damageable ({obstructionHit.collider.name}), MISS");

                            SendErrorToClient(attackerId, "LineOfSightBlocked");
                            return;
                        }
                        else
                        {
                            // obstruction == preferredTarget — raycast hit the target directly, OK.
                            results.Add(preferredTarget);
                            hitPoints.Add(preferredTarget.GetPosition());
                        }
                    }
                    else
                    {
                        // No obstruction — raycast missed everything (or dist too small), target is clear.
                        results.Add(preferredTarget);
                        hitPoints.Add(preferredTarget.GetPosition());
                    }
                }
                else if (!ProjectC.Combat.Core.TargetingService.TryGetTarget(
                    aoeOrigin, forward, ProjectC.Combat.Core.TargetingService.DefaultMaxDistance,
                    ProjectC.Combat.Core.TargetingService.DefaultMask,
                    out var hit, out var hp))
                {
                    if (_debugLog) Debug.Log($"[CombatServer] ResolveSkillCast: no target in range.");
                    return;
                }
                else
                {
                    results.Add(hit);
                    hitPoints.Add(hp);
                }
            }
            else
            {
                CollectAoeTargetsFromRegistry(aoeOrigin, forward,
                    skillConfig.aoeFormula, skillConfig.aoeSize, skillConfig.aoeConeAngleDeg, skillConfig.aoeWidth,
                    results, hitPoints,
                    attackerId, skillConfig.AllowSelfDamage);
            }

            if (results.Count == 0)
            {
                string context = isRangedSingleTarget ? "NO target found (SingleTarget)" : "NO targets in AOE";
                if (_debugLog) Debug.LogWarning($"[CombatServer] ResolveSkillCast: {context}! skill='{skillId}' origin={aoeOrigin} size={skillConfig.aoeSize} registryTargets={_targets.Count}");

                return;
            }

            // T-CB20 S3: для отложенного каста кулдаун уже списан в момент schedule — не продлеваем.
            if (!cooldownAlreadySet)
            {
                float baseSkillCd = skillConfig.cooldownSeconds > 0.05f ? skillConfig.cooldownSeconds : source.GetCooldownSeconds();
                float skillCooldown = ComputeAdjustedCooldown(attacker, baseSkillCd, skillConfig);
                attacker.SetCooldown(source, now + skillCooldown);
            }

            int hitsLanded = 0;
            for (int i = 0; i < results.Count; i++)
            {
                var target = results[i];
                if (target == null) continue;
                if (!target.IsAlive()) continue;

                if (!useTargetPoint)
                {
                    IRangePolicy rangePolicy = source.GetRange() < 3.0f
                        ? (IRangePolicy)new MeleeRangePolicy()
                        : new RangedRangePolicy();
                    if (!rangePolicy.IsInRange(attacker, target, source)) continue;
                }

                // T-LOCK-01: Per-target obstruction check for AOE skills.
                // Raycast from attacker to each target. If another IDamageTarget blocks → redirect.
                // If non-damageable blocks → skip this target.
                if (!useTargetPoint)
                {
                    Vector3 attackerPos = attacker.GetPosition() + Vector3.up * 1.2f;
                    Vector3 toTarget = target.GetPosition() - attackerPos;
                    float tDist = toTarget.magnitude;
                    if (tDist > 0.01f && Physics.Raycast(attackerPos, toTarget.normalized,
                        out RaycastHit aoeObsHit, tDist, ~0, QueryTriggerInteraction.Ignore))
                    {
                        var aoeObs = aoeObsHit.collider.GetComponentInParent<ProjectC.Combat.Core.IDamageTarget>();
                        if (aoeObs != null && aoeObs.GetTargetId() != target.GetTargetId())
                        {
                            // Redirect damage to obstruction instead.
                            if (_debugLog) Debug.Log($"[CombatServer/AOE-Obstruction] skill='{skillId}': target={target.GetDisplayName()} blocked by {aoeObs.GetDisplayName()}, redirecting");

                            target = aoeObs;
                        }
                        else if (aoeObs == null)
                        {
                            // Wall/terrain — skip this target entirely.
                            if (_debugLog) Debug.Log($"[CombatServer/AOE-Obstruction] skill='{skillId}': target={target.GetDisplayName()} blocked by non-damageable ({aoeObsHit.collider.name}), skipping");

                            continue;
                        }
                        // else: aoeObs == target — raycast hit the target, OK.
                    }
                }

                IRangePolicy rangePolicyForCalc;
                if (useTargetPoint) { rangePolicyForCalc = new AoeRangePolicy(); }
                else
                {
                    rangePolicyForCalc = source.GetRange() < 3.0f
                        ? (IRangePolicy)new MeleeRangePolicy()
                        : new RangedRangePolicy();
                }

                var result = DamageCalculator.Calculate(attacker, target, source, rangePolicyForCalc, skillConfig);

                // R5: Bows/Crossbows D100 hit/damage scaling.
                // Roll D100: if roll <= rangedHitChance → hit with roll% of base damage (1-100%).
                // If roll > rangedHitChance → miss.
                bool isRangedWeaponSkill = skillConfig != null
                    && (skillConfig.subtype == ProjectC.Skills.CombatSubtype.Bows
                        || skillConfig.subtype == ProjectC.Skills.CombatSubtype.Crossbows);
                if (isRangedWeaponSkill && result.isHit)
                {
                    int d100Roll = Random.Range(1, 101); // 1..100
                    // DEX увеличивает меткость и стабильность урона из лука/арбалета (+2.5% за тир DEX)
                    float dexAccuracyBonus = Mathf.Max(0f, (attacker.GetDexterity() - 10) * 0.5f);
                    float hitChance = Mathf.Clamp(skillConfig.rangedHitChance + dexAccuracyBonus, 0f, 99f);
                    if (d100Roll <= hitChance)
                    {
                        float dmgPct = Mathf.Clamp01((d100Roll + dexAccuracyBonus * 0.5f) / 100f);
                        int unscaledPre = result.preDefenseDamage;
                        int unscaledFinal = result.finalDamage;
                        result.preDefenseDamage = Mathf.Max(1, (int)(unscaledPre * dmgPct));
                        result.finalDamage = Mathf.Max(1, (int)(unscaledFinal * dmgPct));
                        if (_debugLog) Debug.Log($"[CombatServer/R5-D100] skill='{skillId}' d100={d100Roll} <= hitChance={hitChance} → HIT, dmgPct={dmgPct:F2}, preDefense: {unscaledPre}→{result.preDefenseDamage}, final: {unscaledFinal}→{result.finalDamage}");

                    }
                    else
                    {
                        result.isHit = false;
                        result.finalDamage = 0;
                        if (_debugLog) Debug.Log($"[CombatServer/R5-D100] skill='{skillId}' d100={d100Roll} > hitChance={hitChance} → MISS");

                    }
                }

                if (_debugLog) Debug.Log($"[DamageCalculator/AOE] attacker={attackerId} → target={target.GetTargetId()} ({target.GetDisplayName()}), skill='{skillId}', source={source.GetDisplayName()}: isHit={result.isHit} preDefense={result.preDefenseDamage} final={result.finalDamage} isCrit={result.isCrit}");


                if (result.isHit)
                {
                    target.ApplyDamage(result, attackerId);
                    hitsLanded++;
                    if (_debugLog) Debug.Log($"[CombatServer] AOE damage applied: target={target.GetDisplayName()} hpAfter={target.GetCurrentHp()}/{target.GetMaxHp()}");

                }

                var dto = DamageResultDto.FromResult(result);
                dto.skillId = skillId; // T-CB20-16
                var rpcParams = new RpcParams { Send = new RpcSendParams { Target = RpcTarget.Everyone } };
                AttackLandedTargetRpc(dto, rpcParams);

                WorldEventBus.Publish(new AttackLandedEvent { PlayerId = attackerId, Result = result });
                if (result.isHit) WorldEventBus.Publish(new DamageDealtEvent { PlayerId = attackerId, Result = result });
                if (result.isHit && !target.IsAlive())
                {
                    WorldEventBus.Publish(new EntityKilledEvent { PlayerId = attackerId, Result = result });
                    EntityKilledTargetRpc(dto, rpcParams);
                }
            }

            if (_debugLog)
            {
                Debug.Log($"[CombatServer] ResolveSkillCast: skill='{skillId}' formula={skillConfig.aoeFormula} targets={results.Count} hits={hitsLanded} attacker={attackerId}");
            }
        }

        private void CollectAoeTargetsFromRegistry(
            Vector3 origin, Vector3 forward,
            ProjectC.Skills.AoeFormula formula, float size, float coneAngleDeg, float width,
            System.Collections.Generic.List<ProjectC.Combat.Core.IDamageTarget> outResults,
            System.Collections.Generic.List<Vector3> outHitPoints,
            ulong attackerId = ulong.MaxValue, bool allowSelfDamage = false)
        {
            var seen = new HashSet<ulong>();
            int totalChecked = 0, aliveCount = 0, inRangeCount = 0;
            foreach (var kvp in _targets)
            {
                var target = kvp.Value;
                if (target == null) continue;
                totalChecked++;
                if (!target.IsAlive()) continue;
                aliveCount++;

                // Self-damage filter: skip the attacker unless the skill explicitly allows self-damage.
                // T-CB20: sentinel ulong.MaxValue вместо 0 — иначе хост (clientId=0) попадал в собственные сферы.
                if (!allowSelfDamage && attackerId != ulong.MaxValue && target.GetTargetId() == attackerId)
                    continue;

                Vector3 targetPos = target.GetPosition();
                Vector3 toTarget = targetPos - origin;
                float dist = toTarget.magnitude;

                bool inAoe = false;
                switch (formula)
                {
                    case ProjectC.Skills.AoeFormula.Sphere:
                        inAoe = dist <= size;
                        break;
                    case ProjectC.Skills.AoeFormula.Cone:
                        if (dist <= size && dist > 0.001f)
                        {
                            float dot = Vector3.Dot(toTarget.normalized, forward);
                            float cosHalfAngle = Mathf.Cos(coneAngleDeg * 0.5f * Mathf.Deg2Rad);
                            inAoe = dot >= cosHalfAngle;
                        }
                        break;
                    case ProjectC.Skills.AoeFormula.Line:
                    {
                        float halfW = Mathf.Max(0.1f, width * 0.5f);
                        Vector3 lineEnd = origin + forward * size;
                        Vector3 closest = ClosestPointOnSegment(origin, lineEnd, targetPos);
                        float lateralDist = Vector3.Distance(targetPos, closest);
                        inAoe = lateralDist <= halfW && dist <= size + halfW;
                        break;
                    }
                    case ProjectC.Skills.AoeFormula.Box:
                    {
                        float halfW = Mathf.Max(0.1f, width * 0.5f);
                        float halfL = size * 0.5f;
                        Vector3 center = origin + forward * halfL;
                        Vector3 local = Quaternion.Inverse(Quaternion.LookRotation(forward)) * (targetPos - center);
                        inAoe = Mathf.Abs(local.x) <= halfW && Mathf.Abs(local.y) <= halfW && Mathf.Abs(local.z) <= halfL;
                        break;
                    }
                }

                if (_debugLog) Debug.Log($"[CombatServer] AOE check: target='{target.GetDisplayName()}' pos={targetPos} dist={dist:F1}m inAoe={inAoe} (origin={origin}, size={size})");


                if (!inAoe) continue;
                inRangeCount++;

                ulong id = target.GetTargetId();
                if (!seen.Add(id)) continue;

                outResults.Add(target);
                outHitPoints.Add(targetPos);
            }

            if (_debugLog) Debug.Log($"[CombatServer] CollectAoeTargetsFromRegistry: formula={formula} size={size} totalTargets={totalChecked} alive={aliveCount} inRange={inRangeCount} uniqueFound={outResults.Count}");

        }

        private static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 point)
        {
            Vector3 ab = b - a;
            float t = Vector3.Dot(point - a, ab) / ab.sqrMagnitude;
            t = Mathf.Clamp01(t);
            return a + t * ab;
        }

        /// <summary>
        /// Вычисляет итоговый кулдаун с учётом Ловкости (DEX) и навыка быстрой перезарядки (ranged_reload).
        /// </summary>
        private static float ComputeAdjustedCooldown(
            IAttacker attacker,
            float baseCooldown,
            ProjectC.Skills.SkillNodeConfig skillConfig)
        {
            float cd = Mathf.Max(0.1f, baseCooldown);
            float dexHaste = Mathf.Clamp((attacker.GetDexterity() - 10) * 0.005f, 0f, 0.30f);
            cd /= (1f + dexHaste);

            if (attacker.IsPlayer() &&
                skillConfig != null &&
                skillConfig.discipline == ProjectC.Skills.CombatDiscipline.Ranged &&
                ProjectC.Skills.SkillsWorld.Instance != null &&
                ProjectC.Skills.SkillsWorld.Instance.HasLearnedSkill(attacker.GetAttackerId(), "ranged_reload"))
            {
                cd *= 0.80f;
            }

            return Mathf.Max(0.15f, cd);
        }

        // T-CB20-09: суммарное количество throwable-предметов в инвентаре (строгий precheck
        // перед кастом: частичное списание + каст с нехваткой запрещены новым гейтом NoAmmo).
        private int CountThrowablesInInventory(ulong attackerId)
        {
            var inv = ProjectC.Items.InventoryWorld.Instance;
            if (inv == null) return 0;

            int total = 0;
            var data = inv.GetOrCreate(attackerId);
            foreach (ItemType type in System.Enum.GetValues(typeof(ItemType)))
            {
                var ids = data.GetIdsForType(type);
                if (ids == null) continue;
                foreach (int itemId in ids)
                {
                    var def = inv.GetItemDefinition(itemId);
                    if (def is ProjectC.Equipment.WeaponItemData w && w.weaponClass == ProjectC.Equipment.WeaponClass.Throwable)
                        total += inv.CountOf(attackerId, itemId);
                }
            }
            return total;
        }

        private IDamageSource ResolveThrowableSourceFromInventory(ulong attackerId)
        {
            var inv = ProjectC.Items.InventoryWorld.Instance;
            if (inv == null) { if (_debugLog) Debug.LogWarning("[CombatServer] ResolveThrowableSourceFromInventory: InventoryWorld.Instance is null."); return null; }

            var data = inv.GetOrCreate(attackerId);
            foreach (ItemType type in System.Enum.GetValues(typeof(ItemType)))
            {
                var ids = data.GetIdsForType(type);
                if (ids == null) continue;
                foreach (int itemId in ids)
                {
                    var def = inv.GetItemDefinition(itemId);
                    if (def is ProjectC.Equipment.WeaponItemData w && w.weaponClass == ProjectC.Equipment.WeaponClass.Throwable)
                    {
                        if (_debugLog) Debug.Log($"[CombatServer] ResolveThrowableSourceFromInventory: found {w.itemName} (id={itemId}, dmg={w.damageDice}+{w.baseDamage}, radius={w.explosionRadius}m)");
                        return new ProjectC.Combat.WeaponDamageSource(w, (ulong)itemId);
                    }
                }
            }
            if (_debugLog) Debug.LogWarning("[CombatServer] ResolveThrowableSourceFromInventory: no Throwable weapon found in player inventory.");
            return null;
        }

        private void ConsumeThrowableFromInventory(ulong attackerId, int count)
        {
            var inv = ProjectC.Items.InventoryWorld.Instance;
            if (inv == null) { if (_debugLog) Debug.LogWarning("[CombatServer] ConsumeThrowableFromInventory: InventoryWorld.Instance is null."); return; }

            int remaining = count;
            var data = inv.GetOrCreate(attackerId);
            foreach (ItemType type in System.Enum.GetValues(typeof(ItemType)))
            {
                var ids = data.GetIdsForType(type);
                if (ids == null) continue;
                foreach (int itemId in ids)
                {
                    var def = inv.GetItemDefinition(itemId);
                    if (def is ProjectC.Equipment.WeaponItemData w && w.weaponClass == ProjectC.Equipment.WeaponClass.Throwable)
                    {
                        int available = inv.CountOf(attackerId, itemId);
                        if (available <= 0) continue;
                        int toRemove = Mathf.Min(remaining, available);
                        var result = inv.RemoveItems(attackerId, itemId, def.itemType, toRemove);
                        if (_debugLog)
                            Debug.Log($"[CombatServer] ConsumeThrowableFromInventory: removed {toRemove}x {def.itemName} (id={itemId}) code={result.code} msg={result.message}");
                        remaining -= toRemove;
                        if (remaining <= 0)
                        {
                            if (ProjectC.Items.Network.InventoryServer.Instance != null)
                                ProjectC.Items.Network.InventoryServer.Instance.PushSnapshot(attackerId);
                            return;
                        }
                    }
                }
            }
            if (remaining < count && ProjectC.Items.Network.InventoryServer.Instance != null)
                ProjectC.Items.Network.InventoryServer.Instance.PushSnapshot(attackerId);
            if (_debugLog && remaining > 0)
                Debug.LogWarning($"[CombatServer] ConsumeThrowableFromInventory: could only consume {count - remaining}/{count} throwables.");
        }
    }
}
