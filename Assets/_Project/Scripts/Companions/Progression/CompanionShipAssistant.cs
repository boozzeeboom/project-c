using ProjectC.Player;
using ProjectC.Ship.Combat;
using Unity.Netcode;
using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP03 (сервер): бортовая помощь компаньона пилота.
    /// Пока игрок за штурвалом:
    ///   • авторемонт корпуса (HullRepair);
    ///   • пересчёт максимального корпуса (HullMax);
    ///   • броня корпуса читается в ShipHull.GetArmorDefense.
    /// Компонент добавляется к ShipHull на сервере при спавне корабля.
    /// </summary>
    [DisallowMultipleComponent]
    public class CompanionShipAssistant : MonoBehaviour
    {
        private ShipHull _hull;
        private ShipController _controller;
        private float _repairAccum;
        private int _lastHullMaxBps;
        private float _nextTick;
        private float _lastTick;

        public void Initialize(ShipHull hull, ShipController controller)
        {
            _hull = hull;
            _controller = controller;
        }

        private void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;
            if (_hull == null || _controller == null) return;
            if (Time.time < _nextTick) return;
            float dt = _lastTick <= 0f ? 0.5f : Mathf.Clamp(Time.time - _lastTick, 0.05f, 1.5f);
            _lastTick = Time.time;
            _nextTick = Time.time + 0.5f;

            ulong pilot = _controller.GetPrimaryPilotClientId();
            CompanionBonusSet bonuses = pilot != 0
                ? CompanionBonusService.GetShipBonuses(pilot)
                : default;

            if (bonuses.hullMaxBps != _lastHullMaxBps)
            {
                _lastHullMaxBps = bonuses.hullMaxBps;
                _hull.SetCompanionMaxHullBps(bonuses.hullMaxBps);
            }

            float repair = bonuses.HullRepairPerSecond;
            if (repair <= 0f) return;
            _repairAccum += repair * dt;
            if (_repairAccum >= 1f)
            {
                int amount = Mathf.FloorToInt(_repairAccum);
                _repairAccum -= amount;
                _hull.RepairAmount(amount);
            }
        }
    }
}
