// Project C: Social Skills — T-SOC-50
// SocialSkillCatalog: единый источник правды для 50 социальных навыков.
// Используется Editor-генератором ассетов (Ресурсы/Skills) и документацией.
//
// Грейды: один навык = один узел DAG. Грейд линии (I → II → III) — отдельные узлы
// с prerequisite на предыдущий грейд. Кросс-линии задают «что без чего не учится».

namespace ProjectC.Skills
{
    public static class SocialSkillCatalog
    {
        public const int ExpectedSkillCount = 50;

        // Шаг сетки дерева в «логических» единицах (UI умножает на свой SCALE).
        public const int TreeColumnStep = 64;
        public const int TreeRowStep = 15;

        // Колонки дерева (11 линий). Внутри колонки Row задаёт вертикальный порядок.
        // treeX/treeY ассета считаются как Column/Row (см. SocialSkillAssetBuilder).
        public const int ColumnRhetoric    = 0;
        public const int ColumnCommerce    = 1;
        public const int ColumnContacts    = 2;
        public const int ColumnScholarship = 3;
        public const int ColumnCartography = 4;
        public const int ColumnPiloting    = 5;
        public const int ColumnComms       = 6;
        public const int ColumnCrafting    = 7;
        public const int ColumnMining      = 8;
        public const int ColumnCompanions  = 9;
        public const int ColumnSurvival    = 10;

        public sealed class Effect
        {
            public readonly string Id;
            public readonly float Value;

            public Effect(string id, float value)
            {
                Id = id;
                Value = value;
            }
        }

        public sealed class Def
        {
            public string Id;
            public string Name;
            public string Description;
            public int Grade;
            public float Xp;
            public int IntTier;
            public string[] Prereqs;
            public Effect[] Effects;
            public int Column;
            public int Row;
        }

        private static Effect E(string id, float value) => new Effect(id, value);

        private static Def D(
            string id, string name, string description,
            int grade, float xp, int intTier,
            int column, int row, string[] prereqs, params Effect[] effects)
        {
            return new Def
            {
                Id = id,
                Name = name,
                Description = description,
                Grade = grade,
                Xp = xp,
                IntTier = intTier,
                Prereqs = prereqs ?? System.Array.Empty<string>(),
                Effects = effects ?? System.Array.Empty<Effect>(),
                Column = column,
                Row = row,
            };
        }

        private static readonly string[] None = System.Array.Empty<string>();

        public static readonly Def[] All =
        {
            // ============================================================
            // 1. РИТОРИКА (7) — диалоги, квесты, репутация
            // ============================================================
            D("social_basic_talk", "Базовый разговор",
                "Умение поддержать беседу. Каждый новый диалог приносит больше опыта Интеллекта.",
                1, 0f, 0, ColumnRhetoric, 0, None,
                E(SocialSkillEffectId.DialogXp, 0.10f)),

            D("social_persuasion", "Убеждение",
                "Вы умеете склонять собеседника к своей точке зрения: диалоги, скидка при покупке, рост отношения.",
                2, 100f, 2, ColumnRhetoric, 1, new[] { "social_basic_talk" },
                E(SocialSkillEffectId.DialogXp, 0.25f),
                E(SocialSkillEffectId.TradeBuyDiscount, 0.02f),
                E(SocialSkillEffectId.TradeRepGain, 0.25f)),

            D("social_leadership", "Лидерство",
                "Ведёте людей за собой. Диалоги, торговля и репутация растут, спутники слушаются лучше.",
                3, 200f, 4, ColumnRhetoric, 2, new[] { "social_barter", "social_persuasion" },
                E(SocialSkillEffectId.DialogXp, 0.15f),
                E(SocialSkillEffectId.TradeBuyDiscount, 0.03f),
                E(SocialSkillEffectId.TradeSellBonus, 0.03f),
                E(SocialSkillEffectId.TradeRepGain, 0.20f)),

            D("social_oratory", "Ораторское искусство",
                "Публичные речи и доклады заказчикам. Награда опытом за принятые и завершённые квесты выше.",
                3, 160f, 3, ColumnRhetoric, 3, new[] { "social_persuasion" },
                E(SocialSkillEffectId.QuestXp, 0.10f)),

            D("social_diplomacy", "Дипломатия",
                "Переговоры без давления. Квесты и репутация с фракциями растут быстрее.",
                4, 240f, 4, ColumnRhetoric, 4, new[] { "social_persuasion" },
                E(SocialSkillEffectId.QuestXp, 0.05f),
                E(SocialSkillEffectId.TradeRepGain, 0.20f)),

            D("social_intimidation", "Устрашение",
                "Торговцы уступают под вашим взглядом: заметная скидка при покупке, но без прироста симпатии.",
                4, 220f, 4, ColumnRhetoric, 5, new[] { "social_barter" },
                E(SocialSkillEffectId.TradeBuyDiscount, 0.05f)),

            D("social_rumors", "Слухи и сплетни",
                "Вы знаете, где искать информацию. Открытие знаний приносит больше опыта Интеллекта.",
                3, 150f, 3, ColumnRhetoric, 6, new[] { "social_basic_talk", "social_scholar_1" },
                E(SocialSkillEffectId.KnowledgeXp, 0.15f)),

            // ============================================================
            // 2. ТОРГОВЛЯ (6) — цены, опт, контракты
            // ============================================================
            D("social_barter", "Торговля",
                "Классический торг: дешевле покупаете и дороже продаёте на рынках и у торговцев.",
                2, 100f, 2, ColumnCommerce, 0, new[] { "social_basic_talk" },
                E(SocialSkillEffectId.TradeBuyDiscount, 0.05f),
                E(SocialSkillEffectId.TradeSellBonus, 0.05f)),

            D("social_trade_appraisal_1", "Оценка товара I",
                "Базовое понимание ценностей: продаёте товар немного выгоднее.",
                1, 60f, 0, ColumnCommerce, 1, new[] { "social_basic_talk" },
                E(SocialSkillEffectId.TradeSellBonus, 0.05f)),

            D("social_trade_appraisal_2", "Оценка товара II",
                "Видите скрытые дефекты и достоинства товара, торгуетесь точнее.",
                2, 120f, 2, ColumnCommerce, 2, new[] { "social_trade_appraisal_1" },
                E(SocialSkillEffectId.TradeSellBonus, 0.05f)),

            D("social_trade_appraisal_3", "Оценка товара III",
                "Экспертная оценка: максимальная надбавка к цене продажи.",
                3, 180f, 3, ColumnCommerce, 3, new[] { "social_trade_appraisal_2" },
                E(SocialSkillEffectId.TradeSellBonus, 0.05f)),

            D("social_trade_bulk", "Оптовые сделки",
                "Крупные партии выкупаете со скидкой (до 8% при большом объёме).",
                3, 170f, 3, ColumnCommerce, 4, new[] { "social_trade_appraisal_2", "social_barter" },
                E(SocialSkillEffectId.TradeBulkDiscount, 0.08f)),

            D("social_trade_contracts", "Контрактное дело",
                "Умеете выбивать лучшие условия: награда за контракты выше на 12%.",
                4, 240f, 4, ColumnCommerce, 5, new[] { "social_barter", "social_persuasion" },
                E(SocialSkillEffectId.ContractReward, 0.12f)),

            // ============================================================
            // 3. ТОРГОВЫЕ СВЯЗИ (2) — элитные ветки
            // ============================================================
            D("social_trade_merchant_guild", "Торговая гильдия",
                "Ваше имя знают в гильдии: лучшие цены и максимальный рост репутации торговцев.",
                5, 320f, 5, ColumnContacts, 0, new[] { "social_leadership", "social_trade_appraisal_2" },
                E(SocialSkillEffectId.TradeBuyDiscount, 0.04f),
                E(SocialSkillEffectId.TradeSellBonus, 0.04f),
                E(SocialSkillEffectId.TradeRepGain, 0.30f)),

            D("social_trade_black_market", "Чёрный рынок",
                "Знакомства в серой торговле: очень выгодная продажа, но репутация растёт медленнее.",
                5, 320f, 5, ColumnContacts, 1, new[] { "social_intimidation", "social_trade_appraisal_2" },
                E(SocialSkillEffectId.TradeSellBonus, 0.08f),
                E(SocialSkillEffectId.TradeRepGain, -0.15f)),

            // ============================================================
            // 4. УЧЁНОСТЬ (4) — знания
            // ============================================================
            D("social_scholar_1", "Учёность I",
                "Систематическое чтение и анализ: открытие знаний приносит больше опыта Интеллекта.",
                1, 70f, 1, ColumnScholarship, 0, new[] { "social_basic_talk" },
                E(SocialSkillEffectId.KnowledgeXp, 0.10f)),

            D("social_scholar_2", "Учёность II",
                "Вы замечаете связи между фактами, знания усваиваются быстрее.",
                2, 130f, 2, ColumnScholarship, 1, new[] { "social_scholar_1" },
                E(SocialSkillEffectId.KnowledgeXp, 0.10f)),

            D("social_scholar_3", "Учёность III",
                "Энциклопедическая память: максимум опыта за каждое открытие.",
                3, 190f, 3, ColumnScholarship, 2, new[] { "social_scholar_2" },
                E(SocialSkillEffectId.KnowledgeXp, 0.10f)),

            D("social_lore_keeper", "Хранитель знаний",
                "Вы соединяете науку и звёзды: открытие знаний даёт значительно больше опыта.",
                4, 280f, 4, ColumnScholarship, 3, new[] { "social_scholar_3", "social_stargazer" },
                E(SocialSkillEffectId.KnowledgeXp, 0.20f)),

            // ============================================================
            // 5. КАРТОГРАФИЯ (5) — звёзды, карты, маршруты
            // ============================================================
            D("social_stargazer", "Звёздочёт",
                "Читаете ночное небо: видите линии созвездий и увереннее держите связь на дальних маршрутах.",
                2, 150f, 2, ColumnCartography, 0, new[] { "social_basic_talk" },
                E(SocialSkillEffectId.ConstellationSight, 1f),
                E(SocialSkillEffectId.CommRange, 0.05f)),

            D("social_cartographer_1", "Картограф I",
                "Читаете карты и схемы: уверенный приём сигнала и знание окрестностей.",
                1, 70f, 1, ColumnCartography, 1, new[] { "social_basic_talk" },
                E(SocialSkillEffectId.CommRange, 0.10f)),

            D("social_cartographer_2", "Картограф II",
                "Составляете собственные карты, лучше ориентируетесь в эфире.",
                2, 130f, 2, ColumnCartography, 2, new[] { "social_cartographer_1" },
                E(SocialSkillEffectId.CommRange, 0.10f)),

            D("social_cartographer_3", "Картограф III",
                "Соединяете звёздные и наземные карты — максимальный радиус обзора связи.",
                3, 190f, 3, ColumnCartography, 3, new[] { "social_cartographer_2", "social_stargazer" },
                E(SocialSkillEffectId.CommRange, 0.10f)),

            D("social_route_memory", "Память маршрутов",
                "Помните каждый изгиб воздушных путей: чуть быстрее ходите и меньше жжёте топливо.",
                4, 240f, 4, ColumnCartography, 4, new[] { "social_cartographer_3" },
                E(SocialSkillEffectId.ShipSpeed, 0.02f),
                E(SocialSkillEffectId.FuelEfficiency, 0.03f)),

            // ============================================================
            // 6. ПИЛОТИРОВАНИЕ (6)
            // ============================================================
            D("social_pilot_1", "Пилотаж I",
                "Уверенное управление кораблём: выше предельная скорость.",
                2, 110f, 2, ColumnPiloting, 0, new[] { "social_cartographer_1" },
                E(SocialSkillEffectId.ShipSpeed, 0.03f)),

            D("social_pilot_2", "Пилотаж II",
                "Чувствуете машину: ещё выше скорость и точнее манёвры.",
                3, 170f, 3, ColumnPiloting, 1, new[] { "social_pilot_1" },
                E(SocialSkillEffectId.ShipSpeed, 0.03f)),

            D("social_pilot_3", "Пилотаж III",
                "Мастер высшего пилотажа: максимум скорости без потери управления.",
                4, 230f, 4, ColumnPiloting, 2, new[] { "social_pilot_2" },
                E(SocialSkillEffectId.ShipSpeed, 0.03f)),

            D("social_pilot_fuel", "Экономия топлива",
                "Рассчитываете режим двигателя: расход топлива ниже на 8%.",
                4, 240f, 4, ColumnPiloting, 3, new[] { "social_pilot_2", "social_scholar_1" },
                E(SocialSkillEffectId.FuelEfficiency, 0.08f)),

            D("social_pilot_storm", "Штормовой пилот",
                "Читаете турбулентность и держите корабль ровно: шторм бьёт слабее на 25%.",
                5, 320f, 5, ColumnPiloting, 4, new[] { "social_pilot_2", "social_weather_reading" },
                E(SocialSkillEffectId.StormResist, 0.25f)),

            D("social_pilot_repair", "Полевой ремонт",
                "Латаете корпус своими руками: ремонт в доке дешевле на 20%.",
                4, 230f, 4, ColumnPiloting, 5, new[] { "social_pilot_1", "social_craft_artisan_1" },
                E(SocialSkillEffectId.RepairDiscount, 0.20f)),

            // ============================================================
            // 7. СВЯЗЬ И СТЫКОВКА (5)
            // ============================================================
            D("social_comm_etiquette_1", "Этикет связи I",
                "Вежливый и чёткий вызов: дальность связи выше на 15%.",
                1, 60f, 0, ColumnComms, 0, new[] { "social_basic_talk" },
                E(SocialSkillEffectId.CommRange, 0.15f)),

            D("social_comm_etiquette_2", "Этикет связи II",
                "Вас узнают по голосу и отвечают быстрее: ещё +15% дальности связи.",
                2, 120f, 2, ColumnComms, 1, new[] { "social_comm_etiquette_1" },
                E(SocialSkillEffectId.CommRange, 0.15f)),

            D("social_radio_operator", "Радист",
                "Профессионально работаете с эфиром: больше дальность и чище сигнал.",
                3, 180f, 3, ColumnComms, 2, new[] { "social_comm_etiquette_2", "social_cartographer_1" },
                E(SocialSkillEffectId.CommRange, 0.10f),
                E(SocialSkillEffectId.ScannerDetail, 1f)),

            D("social_dock_priority", "Приоритет стыковки",
                "Диспетчеры дают вам больше времени на посадку: окно стыковки +50%.",
                4, 240f, 4, ColumnComms, 3, new[] { "social_comm_etiquette_2", "social_pilot_1" },
                E(SocialSkillEffectId.DockWindow, 0.50f)),

            D("social_distress", "Сигнал бедствия",
                "В критический момент вас выручают: при пустом баке возможна аварийная дозаправка.",
                5, 320f, 5, ColumnComms, 4, new[] { "social_radio_operator", "social_leadership" },
                E(SocialSkillEffectId.EmergencyRefuel, 1f)),

            // ============================================================
            // 8. КРАФТ (5)
            // ============================================================
            D("social_craft_artisan_1", "Мастерство I",
                "Понимаете ценность материала: при крафте качество считается с +5 INT.",
                2, 120f, 2, ColumnCrafting, 0, new[] { "social_basic_talk", "social_trade_appraisal_1" },
                E(SocialSkillEffectId.CraftIntBonus, 5f)),

            D("social_craft_artisan_2", "Мастерство II",
                "Точная рука и верный глаз: ещё +5 INT к роллу качества.",
                3, 180f, 3, ColumnCrafting, 1, new[] { "social_craft_artisan_1" },
                E(SocialSkillEffectId.CraftIntBonus, 5f)),

            D("social_craft_artisan_3", "Мастерство III",
                "Виртуоз ремесла: суммарно +15 INT к качеству создаваемых вещей.",
                4, 240f, 4, ColumnCrafting, 2, new[] { "social_craft_artisan_2" },
                E(SocialSkillEffectId.CraftIntBonus, 5f)),

            D("social_craft_speed", "Поточная работа",
                "Организуете рабочее место: крафт идёт на 10% быстрее.",
                3, 180f, 3, ColumnCrafting, 3, new[] { "social_craft_artisan_1" },
                E(SocialSkillEffectId.CraftSpeed, 0.10f)),

            D("social_craft_materials", "Бережливый мастер",
                "Ни грамма впустую: 15% шанс вернуть один ингредиент после крафта.",
                5, 320f, 5, ColumnCrafting, 4, new[] { "social_craft_artisan_2", "social_scholar_1" },
                E(SocialSkillEffectId.CraftRefund, 0.15f)),

            // ============================================================
            // 9. ДОБЫЧА (5)
            // ============================================================
            D("social_mining_prospector_1", "Старатель I",
                "Чутьё на руду: 12% шанс добыть лишнюю единицу ресурса.",
                1, 70f, 1, ColumnMining, 0, new[] { "social_cartographer_1" },
                E(SocialSkillEffectId.MiningYield, 0.12f)),

            D("social_mining_prospector_2", "Старатель II",
                "Видите структуру жилы: ещё 12% шанс лишней единицы.",
                2, 130f, 2, ColumnMining, 1, new[] { "social_mining_prospector_1" },
                E(SocialSkillEffectId.MiningYield, 0.12f)),

            D("social_mining_prospector_3", "Старатель III",
                "Опытный старатель: суммарно 36% шанс дополнительной добычи.",
                3, 190f, 3, ColumnMining, 2, new[] { "social_mining_prospector_2" },
                E(SocialSkillEffectId.MiningYield, 0.12f)),

            D("social_mining_speed", "Быстрая добыча",
                "Работаете без лишних замахов: сбор ресурса на 10% быстрее.",
                2, 120f, 2, ColumnMining, 3, new[] { "social_mining_prospector_1" },
                E(SocialSkillEffectId.MiningSpeed, 0.10f)),

            D("social_mining_rare", "Редкие жилы",
                "Находите то, что другие пропускают: 8% шанс редкой жилы (+1 ресурс).",
                5, 330f, 5, ColumnMining, 4, new[] { "social_mining_prospector_3", "social_scholar_2" },
                E(SocialSkillEffectId.MiningRare, 0.08f)),

            // ============================================================
            // 10. КОМПАНЬОНЫ (2)
            // ============================================================
            D("social_animal_handling", "Дрессировка",
                "Спутники доверяют вам: можно держать на одного активного компаньона больше.",
                2, 120f, 2, ColumnCompanions, 0, new[] { "social_basic_talk" },
                E(SocialSkillEffectId.CompanionCapacity, 1f)),

            D("social_companion_command", "Командование спутником",
                "Спутник понимает команды с полуслова: скорость и дальность сопровождения +15%.",
                4, 240f, 4, ColumnCompanions, 1, new[] { "social_animal_handling", "social_leadership" },
                E(SocialSkillEffectId.CompanionPower, 0.15f)),

            // ============================================================
            // 11. ВЫЖИВАНИЕ (3)
            // ============================================================
            D("social_weather_reading", "Чтение погоды",
                "Предчувствуете шторм: турбулентность и урон от непогоды слабее на 10%.",
                2, 120f, 2, ColumnSurvival, 0, new[] { "social_stargazer" },
                E(SocialSkillEffectId.StormResist, 0.10f)),

            D("social_altitude_permits", "Высотные допуски",
                "Знаете, где коридоры мягче: штраф высотного коридора слабее на 30%.",
                4, 240f, 4, ColumnSurvival, 1, new[] { "social_pilot_1", "social_comm_etiquette_1" },
                E(SocialSkillEffectId.AltitudeTolerance, 0.30f)),

            D("social_medic", "Медик",
                "Держите себя в руках до конца: +20% HP после смерти и меньше потерь знаний.",
                3, 190f, 3, ColumnSurvival, 2, new[] { "social_scholar_1" },
                E(SocialSkillEffectId.RespawnHp, 0.20f),
                E(SocialSkillEffectId.KnowledgeLossProt, 0.30f)),
        };
    }
}
