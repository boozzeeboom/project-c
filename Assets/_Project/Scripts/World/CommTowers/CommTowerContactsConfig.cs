// CommTowerContactsConfig.cs (T-COMMT10)
// Контакты башен связи: позывной, частота, радиус связи и подвязки под
// истории — NPC-диалог (id в Quests) и точка перехода (id в системе
// путешествий). Одна запись на вариант префаба.
//
// Ассет: Resources/World/CommTowers/CommTowerContacts (меню
// ProjectC/Stations/Comm Towers/6. Create Contact Config).

using System;
using UnityEngine;

namespace ProjectC.World.CommTowers
{
    [Serializable]
    public sealed class CommTowerContactEntry
    {
        public string callsign = "";
        public string frequency = "148.2 МГц";
        public string operatorName = "";

        [TextArea(2, 4)]
        public string greeting = "";

        [Tooltip("Строки сводки по башне (погода, техника, обстановка).")]
        public string[] statusLines = new string[0];

        [Tooltip("id NPC-диалога в Quests. Пусто — только служебная связь.")]
        public string npcDialogueId = "";

        [Tooltip("id точки перехода. Пусто — переход не подключён.")]
        public string travelTargetId = "";

        [Tooltip("Радиус зоны связи башни, м.")]
        [Min(500f)]
        public float rangeMeters = 7000f;
    }

    [CreateAssetMenu(menuName = "ProjectC/World/Comm Tower Contacts",
        fileName = "CommTowerContacts")]
    public sealed class CommTowerContactsConfig : ScriptableObject
    {
        public CommTowerContactEntry[] entries = Array.Empty<CommTowerContactEntry>();

        public CommTowerContactEntry Get(int variantIndex)
        {
            if (entries == null || entries.Length == 0) return null;
            int index = Mathf.Clamp(variantIndex, 0, entries.Length - 1);
            return entries[index];
        }

        public void EnsureDefaults()
        {
            if (entries == null || entries.Length == 0)
                entries = CreateDefaultEntries();
        }

        /// <summary>Дефолтные контакты под 10 вариантов CTW_CommTower_01..10.</summary>
        public static CommTowerContactEntry[] CreateDefaultEntries()
        {
            return new[]
            {
                Make("Гром-1", "148.2 МГц", "Смотритель Орлов",
                    "Башня «Гром-1» на связи. Реле прогрето, канал чист.",
                    "Ретранслятор: 4 из 4 каналов",
                    "Ветер 12 м/с, видимость 40 км"),
                Make("Верста", "149.6 МГц", "Радистка Мила",
                    "«Верста» слушает. Дальний ретранслятор держит восточный сектор.",
                    "Восточный сектор: связь устойчива",
                    "Помех нет, эфир тихий"),
                Make("Кузнец", "151.0 МГц", "Механик Дуб",
                    "«Кузнец» на линии. Дизель тянет ровно, искры в норме.",
                    "Дизель: 640 об/мин",
                    "Заземление в порядке"),
                Make("Свеча", "152.4 МГц", "Смотрительница Аня",
                    "«Свеча» отвечает. Наверху ветер, антенны поют.",
                    "Антенный пояс: 3 из 4 растяжек",
                    "Порывы до 21 м/с"),
                Make("Дозор", "153.8 МГц", "Сторож Глеб",
                    "«Дозор» на посту. Горизонт пуст, помех не вижу.",
                    "Горизонт: чисто",
                    "Радар: 1 отметка на севере"),
                Make("Колокол", "155.2 МГц", "Звонарь Тихон",
                    "«Колокол» на связи. Бью каждую четверть часа.",
                    "Колокол: исправен",
                    "Сигнал времени идёт по расписанию"),
                Make("Маяк-7", "156.6 МГц", "Маячник Вера",
                    "«Маяк-7» отвечает. Огонь горит, линза протёрта.",
                    "Маяк: красный, 12 вспышек/мин",
                    "Резервный генератор заряжен"),
                Make("Вымпел", "158.0 МГц", "Синоптик Ян",
                    "«Вымпел» слушает. Передаю метеосводку по сектору.",
                    "Давление 748 мм, к вечеру падает",
                    "Фронт облаков с юго-запада"),
                Make("Око", "159.4 МГц", "Наблюдатель Ким",
                    "«Око» на линии. Смотрю на запад, всё тихо.",
                    "Оптика: чисто",
                    "Западный сектор: без движения"),
                Make("Вьюга", "160.8 МГц", "Смотритель Мороз",
                    "«Вьюга» на связи. Внизу туман, наверху ясно.",
                    "Туман до 900 м",
                    "Обледенение мачты: лёгкое"),
            };
        }

        private static CommTowerContactEntry Make(string callsign, string frequency,
            string operatorName, string greeting, params string[] statusLines)
        {
            return new CommTowerContactEntry
            {
                callsign = callsign,
                frequency = frequency,
                operatorName = operatorName,
                greeting = greeting,
                statusLines = statusLines ?? new string[0],
                npcDialogueId = "",
                travelTargetId = "",
                rangeMeters = 7000f,
            };
        }
    }
}
