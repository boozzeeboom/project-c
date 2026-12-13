// T-CARGO-NPC-01: NpcCargoTradeConfig — список товаров + настройки для NPC-курьера.
// Описывает ЧТО покупать и продавать NPC-кораблём на каждой станции dwell.
// D26-D30 см. docs/NPC_others_peacfull/npc_ship/CARGO/T_CARGO_NPC_01_DESIGN_2026-07-03.md §2.
//
// Pattern: NpcShipRoute (PeacefulShip/Core/NpcShipRoute.cs) — массив struct'ов внутри SO.
// Convention: один class = один .cs файл (Unity 6: T-DOCK-13c fix).

using System;
using UnityEngine;
using ProjectC.Trade;

namespace ProjectC.PeacefulShip.Core
{
    /// <summary>
    /// Один item в cargo-стратегии NPC-курьера.
    /// Новый способ настройки — ссылка tradeItem на TradeItemDefinition; строковый itemId оставлен
    /// как legacy fallback для уже существующих конфигураций.
    /// </summary>
    [Serializable]
    public struct NpcCargoTradeConfig
    {
        [Tooltip("TradeItemDefinition-ассет товара. Его itemId используется в runtime. Перетащи .asset из Assets/_Project/Trade/Data/Items/.")]
        public TradeItemDefinition tradeItem;

        [Tooltip("Legacy itemId товара. Используется как fallback, если Trade Item не назначен.")]
        public string itemId;

        public string GetResolvedItemId()
        {
            if (tradeItem != null && !string.IsNullOrEmpty(tradeItem.itemId))
                return tradeItem.itemId;

            return itemId;
        }

        [Tooltip("Сколько единиц купить за 1 dwell. TradeWorld может дать меньше если сток рынка кончился.")]
        [Min(0)] public int desiredQuantity;

        [Tooltip("True = при прилёте на станцию сначала продать этот item (если есть в cargo) перед покупкой. " +
                 "False = только покупать, не продавать (например, для NPC, развозящего подарки).")]
        public bool sellOnArrival;

        [Tooltip("Защита от случайной продажи: не продавать больше этого количества за 1 unload. " +
                 "0 = продать весь доступный стек. Use case: оставить 1-2 единицы 'на расход'.")]
        [Min(0)] public int maxKeepQuantity;

        [Tooltip("T-ECON02: ценовой потолок покупки. 0 = без ограничения. Иначе покупку пропускаем, " +
                 "если текущая цена рынка > factor × basePrice товара (TradeItemDefinition). " +
                 "Отсекает покупки у Примума (12×) и перегретых рынков.")]
        [Min(0f)] public float maxBuyPriceFactor;
    }

    /// <summary>
    /// Агрегатор: настройки поведения + список items.
    /// Лимиты cargo берутся с конкретного корабля, которому назначено расписание.
    /// По умолчанию useUnlimitedCredits=true, sellAllOnArrival=true, buyConfiguredItemsAfterSell=true.
    /// </summary>
    [Serializable]
    public class NpcCargoTradeListConfig
    {
        [Header("Behavior (T-CARGO-NPC-01)")]
        [Tooltip("True = NPC игнорирует проверку credits при покупке (безлимитный кошелёк для тестов). " +
                 "False = проверяется Repository.GetCredits(npcInstanceId) — и если не хватает, покупка отклоняется.")]
        public bool useUnlimitedCredits = true;

        [Tooltip("T-ECON02: стартовый бюджет (оборотка) при первом контакте с репозиторием и топ-ап " +
                 "«авансом гильдии» при балансе <20% сида. 0 = легаси-поведение (1000 CR).")]
        public float startingCredits = 0f;


        [Tooltip("True = при прилёте на станцию сначала продать ВСЁ cargo NPC-корабля на рынок этой станции. " +
                 "Это 'unload' фаза. D31: естественная последовательность курьера.")]
        public bool sellAllOnArrival = true;

        [Tooltip("True = после unload (если был) — скупить buyItems с рынка до заполнения трюма по лимитам назначенного корабля. " +
                 "Это обычный режим покупки по настроенному списку. D31.")]
        public bool buyConfiguredItemsAfterSell = true;

        [Tooltip("True = универсальный торговец: продать весь cargo на станции и купить случайные товары " +
                 "из ассортимента текущего рынка до полной загрузки по лимитам назначенного корабля. Buy Items игнорируется.")]
        public bool randomTradeItems = false;

        [Tooltip("Список товаров для покупки в обычном режиме. Выполняются в порядке массива. " +
                 "Если рынок не дал нужное qty (stock кончился) — идём к следующему item.")]
        public NpcCargoTradeConfig[] buyItems;
    }
}
