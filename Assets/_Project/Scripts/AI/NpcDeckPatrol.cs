using UnityEngine;

namespace ProjectC.AI
{
    /// <summary>
    /// T-CAPTAIN01: патруль фиксированного экипажа по палубным якорям.
    ///
    /// Компонент ставится ShipCrewSpawner на сервере после AttachToShipDeck().
    /// Ходит исключительно через NpcBrain.SetDeckActivityDestination(), поэтому движение
    /// идёт в nav-frame палубы (движущийся корабль), а бой на палубе имеет приоритет.
    /// На клиенте и вне палубного навмеша ничего не делает.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NpcDeckPatrol : MonoBehaviour
    {
        private const float TickInterval = 0.25f;

        private NpcBrain _brain;
        private Transform[] _waypoints;
        private int _index;
        private float _waitUntil;
        private float _nextTick;
        private float _arrivalDistance = 1f;
        private float _speed = 1.6f;
        private float _waitSeconds = 2f;
        private float _waypointSince;
        private const float StuckTimeoutSeconds = 20f;

        public void Configure(NpcBrain brain, Transform[] waypoints,
            float speed = 1.6f, float waitSeconds = 2f, float arrivalDistance = 1f)
        {
            _brain = brain;
            _waypoints = waypoints;
            _speed = speed;
            _waitSeconds = waitSeconds;
            _arrivalDistance = arrivalDistance;
            _index = 0;
            _waitUntil = 0f;
            _nextTick = 0f;
            _waypointSince = Time.unscaledTime;
        }

        private void Update()
        {
            if (_brain == null)
            {
                _brain = GetComponent<NpcBrain>();
                if (_brain == null) return;
            }

            if (!_brain.IsServer || _waypoints == null || _waypoints.Length == 0) return;
            if (Time.unscaledTime < _nextTick) return;
            _nextTick = Time.unscaledTime + TickInterval;

            if (!_brain.IsDeckNavigationActive) return;

            if (_brain.IsDeckCombatActive)
            {
                _brain.ClearDeckActivityDestination();
                return;
            }

            if (Time.unscaledTime < _waitUntil) return;

            var waypoint = _waypoints[_index];
            if (waypoint == null)
            {
                Advance();
                return;
            }

            _brain.SetDeckActivityDestination(waypoint.position, _speed);
            if (Time.unscaledTime - _waypointSince > StuckTimeoutSeconds)
            {
                _waitUntil = Time.unscaledTime + _waitSeconds;
                Advance();
                return;
            }
            if (_brain.IsDeckActivityArrived(_arrivalDistance))
            {
                _waitUntil = Time.unscaledTime + _waitSeconds;
                Advance();
            }
        }

        private void Advance()
        {
            _index = (_index + 1) % _waypoints.Length;
            _waypointSince = Time.unscaledTime;
        }
    }
}
