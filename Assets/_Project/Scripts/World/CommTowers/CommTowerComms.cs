// CommTowerComms.cs (T-COMMT10)
// Клиентское состояние связи с башней и точки расширения под истории/квесты:
//   • Contacted — событие «игрок вышел на связь с башней» (локальные системы,
//     журнал, HUD, будущие квесты);
//   • NpcDialogueId на инстансе башни — вызов существующего NPC-диалога через
//     NetworkPlayer.RequestTalkToNpc (сервер Quests);
//   • TravelHandler — переход к башне. Пока не задан: телепорт идёт через
//     глобальные координаты (T-FO04D), поэтому систему переходов подключают
//     снаружи, а не Vector3-телепортом здесь.

using System;
using UnityEngine;

namespace ProjectC.World.CommTowers
{
    public static class CommTowerComms
    {
        /// <summary>Башня, с которой сейчас открыт канал (null — канал закрыт).</summary>
        public static CommTowerInstance Active { get; private set; }

        public static event Action<CommTowerInstance> ActiveChanged;
        public static event Action<CommTowerInstance> Contacted;

        /// <summary>
        /// Подключаемый обработчик перехода к башне. Возвращает true, если переход
        /// принят (FO-безопасный маршрут). По умолчанию не задан.
        /// </summary>
        public static Func<CommTowerInstance, bool> TravelHandler { get; set; }

        public static void Contact(CommTowerInstance tower)
        {
            if (tower == null) return;
            Active = tower;
            Contacted?.Invoke(tower);
            ActiveChanged?.Invoke(tower);
        }

        public static void HangUp()
        {
            if (Active == null) return;
            Active = null;
            ActiveChanged?.Invoke(null);
        }

        public static bool TryTravel(CommTowerInstance tower, out string error)
        {
            error = null;
            if (tower == null)
            {
                error = "Башня не выбрана.";
                return false;
            }
            if (!tower.HasTravelTarget)
            {
                error = "Канал перехода не настроен.";
                return false;
            }
            if (TravelHandler == null)
            {
                error = "Система переходов не подключена.";
                return false;
            }
            if (!TravelHandler(tower))
            {
                error = "Переход отклонён.";
                return false;
            }
            return true;
        }

        public static string FormatDistance(float meters)
        {
            return meters >= 1000f ? $"{meters / 1000f:F1} км" : $"{meters:F0} м";
        }

        /// <summary>Уровень сигнала 0..1 по дистанции до края зоны.</summary>
        public static float SignalQuality01(CommTowerInstance tower, Vector3 worldPoint)
        {
            if (tower == null || tower.RangeMeters <= 1f) return 0f;
            float t = 1f - tower.DistanceTo(worldPoint) / tower.RangeMeters;
            return Mathf.Clamp01(t);
        }

        internal static void ResetState()
        {
            Active = null;
            TravelHandler = null;
            ActiveChanged = null;
            Contacted = null;
        }
    }
}
