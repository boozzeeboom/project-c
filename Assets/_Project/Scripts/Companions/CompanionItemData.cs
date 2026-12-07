using ProjectC.Items;
using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP01: предмет-компаньон. Наследует ItemData, поэтому работает через
    /// обычный инвентарь и PickupItem (подбор/дроп/передача) без отдельного типа.
    /// Пока предмет лежит в инвентаре — CompanionInventoryBinder держит компаньона
    /// в мире рядом с владельцем. Убрали предмет (дроп/передача/потеря) — компаньон
    /// уходит вместе с ним.
    /// </summary>
    [CreateAssetMenu(fileName = "NewCompanionItem", menuName = "Project C/Companion Item Data", order = 2)]
    public class CompanionItemData : ItemData
    {
        [Header("Companion")]
        [Tooltip("Тип компаньона: летающий или гусеничный.")]
        public CompanionKind companionKind = CompanionKind.Flying;

        [Tooltip("Префаб с CompanionAgent (FlyingCompanionAgent / GroundCompanionAgent). Спавнится локально у владельца.")]
        public GameObject companionPrefab;

        [Header("Follow")]
        [Tooltip("Дистанция следования от игрока (м).")]
        [Min(0.5f)] public float followDistance = 3.2f;

        [Tooltip("Боковой сдвиг точки следования (м, +вправо от игрока).")]
        public float sideOffset = 1.1f;

        [Tooltip("Высота парения над игроком для летающего компаньона (м). Для гусеничного не используется.")]
        [Min(0f)] public float heightOffset = 1.6f;

        [Tooltip("Радиус, внутри которого компаньон считается пришедшим (м).")]
        [Min(0.05f)] public float stopDistance = 0.7f;

        [Tooltip("Максимальная скорость (м/с).")]
        [Min(0.5f)] public float maxSpeed = 8f;

        [Tooltip("Ускорение/торможение (м/с²).")]
        [Min(0.5f)] public float acceleration = 18f;

        [Tooltip("Если компаньон отстал дальше этого расстояния — телепортируется к игроку (м).")]
        [Min(5f)] public float teleportDistance = 45f;

        [Tooltip("Отступ от земли для гусеничного (м).")]
        [Min(0f)] public float groundOffset = 0.03f;

        private void Reset()
        {
            itemType = ItemType.Tech;
            maxStack = 1;
            weightKg = 9f;
        }
    }
}
