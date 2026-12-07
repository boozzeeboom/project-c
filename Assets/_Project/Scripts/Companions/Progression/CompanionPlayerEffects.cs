using ProjectC.Combat;
using ProjectC.Stats;
using Unity.Netcode;
using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP03 (сервер): секундные эффекты активных компаньонов на персонажа:
    ///   • регенерация HP (дробная, накапливается);
    ///   • пересчёт max HP / эффективных статов при смене набора компаньонов.
    /// Компонент добавляется к NetworkPlayer на сервере в PlayerTarget.OnNetworkSpawn.
    /// </summary>
    [DisallowMultipleComponent]
    public class CompanionPlayerEffects : MonoBehaviour
    {
        private PlayerTarget _target;
        private StatsServer _stats;
        private ulong _clientId;
        private float _regenAccum;
        private int _lastSignature;
        private float _nextTick;

        public void Initialize(ulong clientId, PlayerTarget target)
        {
            _clientId = clientId;
            _target = target;
            _stats = StatsServer.Instance;
            _lastSignature = int.MinValue;
        }

        private void Update()
        {
            if (!IsServer()) return;
            if (_target == null) return;
            if (Time.time < _nextTick) return;
            _nextTick = Time.time + 0.5f;

            var bonuses = CompanionBonusService.GetPlayerBonuses(_clientId);
            int sig = bonuses.ComputeSignature();
            if (sig != _lastSignature)
            {
                _lastSignature = sig;
                _stats ??= StatsServer.Instance;
                _stats?.RecomputeAndSendSnapshot(_clientId);
            }

            float regen = bonuses.HealthRegenPerSecond;
            if (regen <= 0f) return;
            _regenAccum += regen * 0.5f;
            if (_regenAccum >= 1f)
            {
                int heal = Mathf.FloorToInt(_regenAccum);
                _regenAccum -= heal;
                _target.Heal(heal);
            }
        }

        private static bool IsServer()
        {
            // NGO 2.x: NetworkBehaviour.IsServer в некоторых колбэках врёт; NetworkManager надёжнее.
            var nm = NetworkManager.Singleton;
            return nm != null && nm.IsServer;
        }
    }
}
