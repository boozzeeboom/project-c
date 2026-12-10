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
    public sealed class CrowdHitProxy : MonoBehaviour, IDamageTarget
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

        public PrimumCrowdNpc Owner => _owner;
        public bool Registered => _registered;
        public bool ProxyAlive => _currentHp > 0;

        public void Initialize(PrimumCrowdNpc owner, PrimumNpcCrowdDirector director, int maxHp)
        {
            _owner = owner;
            _director = director;
            _maxHp = Mathf.Max(1, maxHp);
            _currentHp = _maxHp;
            _targetId = s_nextTargetId++;
            if (!AliveProxies.Contains(this)) AliveProxies.Add(this);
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

        private void OnDestroy()
        {
            AliveProxies.Remove(this);
            if (_registered)
            {
                _registered = false;
                if (IsServerNow && CombatServer.Instance != null)
                    CombatServer.Instance.UnregisterTarget(_targetId);
            }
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
            if (attackerId != 0UL && ProjectC.Quests.QuestWorld.Instance != null)
                ProjectC.Quests.QuestWorld.Instance.ModifyNpcAttitude(
                    attackerId, _owner.BaseNpcId, _currentHp <= 0 ? -20 : -2);

            if (_currentHp <= 0)
            {
                _owner.HandleKilled(attackerId);
                return;
            }

            // Живой удар: реакция тела (бегство от атакующего) + паника ближайших соседей у директора.
            Vector3 threatPos = ResolveAttackerPosition(attackerId);
            _owner.ReactToHit(threatPos);
            if (_director != null) _director.NotifyCrowdHit(_owner, threatPos);
        }

        private static Vector3 ResolveAttackerPosition(ulong attackerId)
        {
            var network = NetworkManager.Singleton;
            if (network == null || attackerId == 0UL) return Vector3.zero;
            return network.ConnectedClients.TryGetValue(attackerId, out var client) && client.PlayerObject != null
                ? client.PlayerObject.transform.position
                : Vector3.zero;
        }
    }
}
