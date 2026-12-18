using System.Collections.Generic;
using ProjectC.Combat;
using ProjectC.Combat.Core;
using Unity.Netcode;
using UnityEngine;

namespace ProjectC.World.NpcPrimum
{
    /// <summary>
    /// T-CROWD-HIT01 (10.12.2026): цель урона для тела толпы PRIMUM — данные без сети.
    ///
    /// Зачем отдельный компонент, а не NpcTarget: NpcTarget — NetworkBehaviour (NetworkObject,
    /// спавн-шторм, репликация HP), толпе это запрещено по устройству (crowd_brains/01).
    /// Прокси реализует тот же интерфейс поверх уже существующего тела: серверный тракт
    /// (CombatServer.ResolveAttack → DamageCalculator → ApplyDamage) не меняется.
    ///
    /// Ограничение MVP (осознанно): тела толпы клиент-локальны и спавнятся на UnityEngine.Random,
    /// поэтому targetId↔тело на хосте и на удалённом клиенте расходятся. Корректная работа —
    /// хост/сингл, где сервер и клиент видят одни тела. Детерминированный ростер и дельты
    /// героев — следующие этапы (crowd_brains/11 §5.2).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrowdHitProxy : MonoBehaviour, IDamageTarget, IAttacker
    {
        /// <summary>Все инициализированные прокси (клиентское наведение/лок ищут здесь, без глобальных сканов).</summary>
        public static readonly List<CrowdHitProxy> AliveProxies = new List<CrowdHitProxy>(1024);

        // Синтетический диапазон targetId толпы: далеко от clientId (малые) и NetworkObjectId.
        // Статический счётчик на сессию — уникальность внутри процесса/хоста гарантирована порядком спавна.
        private static ulong s_nextTargetId = 1UL << 60;

        private PrimumCrowdNpc _owner;
        private PrimumNpcCrowdDirector _director;
        private ulong _targetId;
        private int _currentHp;
        private int _maxHp = 30;
        private bool _registered;
        private bool _registeredAttacker;
        private CrowdFistSource _fistSource;
        private List<IDamageSource> _sources;
        private Dictionary<ulong, float> _cooldowns;

        public PrimumCrowdNpc Owner => _owner;
        public bool Registered => _registered;
        public bool RegisteredAttacker => _registeredAttacker;
        public bool ProxyAlive => _currentHp > 0;

        public void Initialize(PrimumCrowdNpc owner, PrimumNpcCrowdDirector director, int maxHp, ulong targetId = 0UL)
        {
            Deactivate();
            _owner = owner;
            _director = director;
            _maxHp = Mathf.Max(1, maxHp);
            _currentHp = _maxHp;
            // T-CROWD-DET01: директор передаёт детерминированный id (зона+индекс спавна);
            // глобальный счётчик — только фолбэк для ручных установок без директора.
            _targetId = targetId != 0UL ? targetId : s_nextTargetId++;
            _fistSource = new CrowdFistSource();
            _sources = new List<IDamageSource> { _fistSource };
            _cooldowns = null;
            if (!AliveProxies.Contains(this)) AliveProxies.Add(this);
        }

        /// <summary>
        /// T-PERF69: снять прокси с боя/наведения при возврате тела в пул. Раньше это делал
        /// только OnDestroy; пуловое тело остаётся живым, поэтому чистим реестры явно.
        /// </summary>
        public void Deactivate()
        {
            UnregisterAttacker();
            if (_registered)
            {
                _registered = false;
                if (IsServerNow && CombatServer.Instance != null)
                    CombatServer.Instance.UnregisterTarget(_targetId);
            }
            AliveProxies.Remove(this);
        }

        private static bool IsServerNow
            => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        /// <summary>Регистрация в серверном CombatServer (идемпотентно). Директор повторяет свипом после старта хоста.</summary>
        public bool TryRegister()
        {
            if (_registered || _targetId == 0UL || !IsServerNow) return _registered;
            if (CombatServer.Instance == null) return false;
            CombatServer.Instance.RegisterTarget(_targetId, this);
            _registered = true;
            return true;
        }

        /// <summary>T-CROWD-HIT03: регистрация как атакующий на время промоута в бойца (сервер).</summary>
        public bool TryRegisterAttacker()
        {
            if (_registeredAttacker || _targetId == 0UL || !IsServerNow) return _registeredAttacker;
            if (CombatServer.Instance == null) return false;
            CombatServer.Instance.RegisterAttacker(_targetId, this);
            _registeredAttacker = true;
            return true;
        }

        public void UnregisterAttacker()
        {
            if (!_registeredAttacker) return;
            _registeredAttacker = false;
            if (IsServerNow && CombatServer.Instance != null)
                CombatServer.Instance.UnregisterAttacker(_targetId);
        }

        private void OnDestroy()
        {
            Deactivate();
        }

        // === IDamageTarget ===
        public Vector3 GetPosition() => _owner != null ? _owner.transform.position : transform.position;
        public int GetCurrentHp() => _currentHp;
        public int GetMaxHp() => _maxHp;
        public int GetArmorDefense() => 0;
        public bool IsAlive() => _currentHp > 0 && _owner != null && _owner.IsInitialized;
        public bool IsPlayer() => false;

        public string GetDisplayName()
        {
            if (_owner != null && !string.IsNullOrEmpty(_owner.NpcId)) return _owner.NpcId;
            return "Crowd";
        }

        public ulong GetTargetId() => _targetId;

        public void ApplyDamage(DamageResult result, ulong attackerId)
        {
            // Как NpcTarget: урон applies только на сервере; клиент лишь показывает эффекты по RPC.
            if (!IsServerNow) return;
            if (!result.isHit || _currentHp <= 0) return;

            _currentHp = Mathf.Max(0, _currentHp - result.finalDamage);

            if (_owner == null) return;

            // Репутация как у штатных NPC (NpcBrain.OnNpcHpChanged): −2 за удар, −20 за убийство.
            // Ключ — БАЗОВЫЙ id определения: уникальные рантайм-id тел в снапшот не попадают.
            // attackerId==0 на хосте — ЛОКАЛЬНЫЙ игрок (OwnerClientId хоста = 0, см. NetworkPlayer):
            // репутацию ему пишем тем же id 0, как это уже делают штатные NPC на хосте.
            Vector3 threatPos = ResolveAttackerPosition(attackerId);
            if ((attackerId != 0UL || threatPos != Vector3.zero)
                && ProjectC.Quests.QuestWorld.Instance != null)
                ProjectC.Quests.QuestWorld.Instance.ModifyNpcAttitude(
                    attackerId, _owner.BaseNpcId, _currentHp <= 0 ? -20 : -2);

            if (_currentHp <= 0)
            {
                _owner.HandleKilled(attackerId);
                return;
            }

            // Живой удар: директор решает реакцию (промоут в бойца в пределах бюджета или бегство)
            // для жертвы и двух ближайших соседей.
            if (_director != null) _director.HandleCrowdHit(_owner, threatPos, attackerId);
            else _owner.ReactToHit(threatPos);
        }

        // === IAttacker (T-CROWD-HIT03: гражданский боец на время промоута) ===
        // Тот же синтетический id, что и у цели: _attackers и _targets — разные словари CombatServer.
        public ulong GetAttackerId() => _targetId;
        // STR 5: DamageCalculator прибавляет STR к роллу как есть (штатный NPC tier0 = 10);
        // гражданский кулак намеренно weaker: d4 + base 1 + STR 5 ≈ 8.5 за попадание.
        public int GetStrength() => 5;
        public int GetDexterity() => 10;
        public int GetIntelligence() => 10;

        public IReadOnlyList<IDamageSource> GetActiveDamageSources() => _sources;

        public IDamageSource GetDamageSource(ulong sourceId)
            => sourceId == 0UL ? _fistSource : null;

        public bool CanAttack(IDamageSource source, float now)
        {
            if (_cooldowns == null) return true;
            return !_cooldowns.TryGetValue(source.GetSourceId(), out float until) || now >= until;
        }

        public void SetCooldown(IDamageSource source, float until)
        {
            if (_cooldowns == null) _cooldowns = new Dictionary<ulong, float>();
            _cooldowns[source.GetSourceId()] = until;
        }

        /// <summary>Кулак гражданского: параметры-зеркало фолбэка NpcDefaultDamageSource, но weaker.</summary>
        private sealed class CrowdFistSource : IDamageSource
        {
            public ulong GetSourceId() => 0UL;
            public DamageType GetDamageType() => DamageType.Physical;
            public DamageDice GetDamageDice() => DamageDice.d4;
            public int GetBaseDamage() => 1;
            public int GetCritModifier() => 0;
            public float GetRange() => 2.0f;
            public float GetCooldownSeconds() => 1.5f;
            public float GetSkillMultiplier(ulong attackerId) => 1.0f;
            public string GetDisplayName() => "CrowdFist";
        }

        /// <summary>
        /// Позиция атакующего по его id. T-CROWD-HIT04: id==0 на хосте — локальный игрок
        /// (OwnerClientId хоста = 0): без этой ветки угроза не резолвилась, промоут не включался
        /// и тело просто убегало (репорт 10.12.2026: «не гонятся»). Общий для прокси и тела.
        /// </summary>
        public static Vector3 ResolveAttackerPosition(ulong attackerId)
        {
            var network = NetworkManager.Singleton;
            if (network == null) return Vector3.zero;
            if (attackerId == 0UL)
            {
                var local = network.SpawnManager != null ? network.SpawnManager.GetLocalPlayerObject() : null;
                return local != null ? local.transform.position : Vector3.zero;
            }
            return network.ConnectedClients.TryGetValue(attackerId, out var client) && client.PlayerObject != null
                ? client.PlayerObject.transform.position
                : Vector3.zero;
        }

        /// <summary>TargetId игрока-атакующего для ResolveAttack: при id==0 на хосте — из PlayerTarget локального игрока.</summary>
        public static ulong ResolveAttackerTargetId(ulong attackerId)
        {
            if (attackerId != 0UL) return attackerId;
            var network = NetworkManager.Singleton;
            var local = network != null && network.SpawnManager != null
                ? network.SpawnManager.GetLocalPlayerObject()
                : null;
            var target = local != null ? local.GetComponentInParent<ProjectC.Combat.PlayerTarget>() : null;
            return target != null ? target.GetTargetId() : 0UL;
        }
    }
}
