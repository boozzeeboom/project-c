using ProjectC.Companions;
using UnityEngine;

namespace ProjectC.EditorTools.Companions
{
    /// <summary>T-COMP02: данные 20 mid-poly компаньонов (10 летающих, 10 наземных).</summary>
    public class CompanionRosterEntry
    {
        public string Key;
        public string ShortName;
        public string DisplayName;
        public string Description;
        public CompanionKind Kind;
        public string ModelPath;
        public Color Hull;
        public Color Accent;
        public Color Glow;
        public float FollowDistance;
        public float SideOffset;
        public float HeightOffset;
        public float StopDistance;
        public float MaxSpeed;
        public float Acceleration;
        public float GroundOffset;
        public int ItemId;
        public float AudioBaseHz;
        public int AudioSeed;
        public float AudioNoise;
    }

    public static class CompanionRosterDefs
    {
        public const string ModelRoot = "Assets/_Project/Art/Companions/Models";
        public const string PrefabRoot = "Assets/_Project/Prefabs/Companions";
        public const string ItemRoot = "Assets/_Project/Resources/Items/Companions";
        public const string RegistryPath = "Assets/_Project/Resources/Items/Data/ItemRegistry.asset";

        private static CompanionRosterEntry Fly(string key, string shortName, string name, string desc,
            Color hull, Color accent, Color glow, float follow, float side, float height,
            float stop, float speed, float accel, int itemId, float hz, int seed, float noise)
        {
            return new CompanionRosterEntry
            {
                Key = key,
                ShortName = shortName,
                DisplayName = name,
                Description = desc,
                Kind = CompanionKind.Flying,
                ModelPath = ModelRoot + "/" + key + "_" + shortName + ".fbx",
                Hull = hull, Accent = accent, Glow = glow,
                FollowDistance = follow, SideOffset = side, HeightOffset = height,
                StopDistance = stop, MaxSpeed = speed, Acceleration = accel,
                GroundOffset = 0f, ItemId = itemId,
                AudioBaseHz = hz, AudioSeed = seed, AudioNoise = noise,
            };
        }

        private static CompanionRosterEntry Gnd(string key, string shortName, string name, string desc,
            Color hull, Color accent, Color glow, float follow, float side,
            float stop, float speed, float accel, float groundOffset,
            int itemId, float hz, int seed, float noise)
        {
            return new CompanionRosterEntry
            {
                Key = key,
                ShortName = shortName,
                DisplayName = name,
                Description = desc,
                Kind = CompanionKind.Ground,
                ModelPath = ModelRoot + "/" + key + "_" + shortName + ".fbx",
                Hull = hull, Accent = accent, Glow = glow,
                FollowDistance = follow, SideOffset = side, HeightOffset = 0f,
                StopDistance = stop, MaxSpeed = speed, Acceleration = accel,
                GroundOffset = groundOffset, ItemId = itemId,
                AudioBaseHz = hz, AudioSeed = seed, AudioNoise = noise,
            };
        }

        private static Color C(float r, float g, float b) => new Color(r, g, b, 1f);

        public static readonly CompanionRosterEntry[] All =
        {
            Fly("Comp_Fly_01", "Sokol", "Дрон «Сокол»",
                "Быстрый разведчик на четырёх винтах. Держится высоко и облетает препятствия.",
                C(0.62f, 0.66f, 0.72f), C(0.95f, 0.42f, 0.08f), C(0.25f, 1.35f, 2.4f),
                3.4f, 1.2f, 1.7f, 0.7f, 10f, 22f, 2200, 210f, 7001, 0.05f),
            Fly("Comp_Fly_02", "Osa", "Дрон «Оса»",
                "Стреловидный дрон с машущими крыльями. Юркий, любит лететь рядом с плечом.",
                C(0.78f, 0.64f, 0.16f), C(0.12f, 0.10f, 0.08f), C(2.4f, 1.25f, 0.15f),
                3.0f, -1.0f, 1.5f, 0.6f, 9.5f, 24f, 2201, 320f, 7002, 0.09f),
            Fly("Comp_Fly_03", "Koltso", "Дрон «Кольцо»",
                "Гироскопический дрон-обруч с тремя винтами. Медленно вращает кольцо на ходу.",
                C(0.30f, 0.52f, 0.62f), C(0.90f, 0.72f, 0.22f), C(0.35f, 1.5f, 2.2f),
                3.2f, 1.0f, 1.6f, 0.7f, 8.5f, 18f, 2202, 170f, 7003, 0.06f),
            Fly("Comp_Fly_04", "Fonar", "Дрон «Фонарь»",
                "Летающий фонарь с тёплым ядром и двумя боковыми вентиляторами.",
                C(0.24f, 0.26f, 0.24f), C(0.92f, 0.68f, 0.18f), C(2.6f, 1.7f, 0.35f),
                3.0f, 1.1f, 1.8f, 0.8f, 7.5f, 16f, 2203, 140f, 7004, 0.04f),
            Fly("Comp_Fly_05", "Skat", "Дрон «Скат»",
                "Плоский манта-дрон с двумя канальными винтами и длинным хвостом.",
                C(0.20f, 0.30f, 0.38f), C(0.85f, 0.35f, 0.30f), C(0.3f, 1.1f, 2.4f),
                3.6f, 1.3f, 1.9f, 0.8f, 9.0f, 15f, 2204, 120f, 7005, 0.05f),
            Fly("Comp_Fly_06", "Oko", "Дрон «Око»",
                "Дрон-глаз с тремя осколками на орбите. Смотрит на владельца и мигает.",
                C(0.36f, 0.30f, 0.44f), C(0.92f, 0.78f, 0.30f), C(2.2f, 0.35f, 1.6f),
                3.3f, -1.2f, 1.7f, 0.7f, 8.0f, 18f, 2205, 90f, 7006, 0.04f),
            Fly("Comp_Fly_07", "Blyudtse", "Дрон «Блюдце»",
                "Классическая летающая тарелка с куполом и тремя посадочными опорами.",
                C(0.60f, 0.62f, 0.66f), C(0.15f, 0.55f, 0.62f), C(0.4f, 1.8f, 1.2f),
                3.5f, 1.2f, 1.6f, 0.8f, 8.2f, 16f, 2206, 160f, 7007, 0.03f),
            Fly("Comp_Fly_08", "Meduza", "Дрон «Медуза»",
                "Дрон-медуза с шестью щупальцами и пульсирующим ядром.",
                C(0.28f, 0.36f, 0.52f), C(0.55f, 0.30f, 0.72f), C(1.6f, 0.5f, 2.4f),
                3.2f, -1.1f, 1.9f, 0.9f, 7.2f, 14f, 2207, 110f, 7008, 0.03f),
            Fly("Comp_Fly_09", "Kait", "Дрон «Кайт»",
                "Дрон-кайт с катушкой троса. Любит парить выше остальных.",
                C(0.66f, 0.30f, 0.24f), C(0.92f, 0.86f, 0.72f), C(0.3f, 1.2f, 2.6f),
                3.8f, 1.4f, 2.0f, 0.9f, 8.8f, 15f, 2208, 180f, 7009, 0.07f),
            Fly("Comp_Fly_10", "Zhuk", "Дрон «Жук»",
                "Бронированный жук с четырьмя винтами в кольцевых гондолах.",
                C(0.22f, 0.30f, 0.20f), C(0.85f, 0.62f, 0.12f), C(2.0f, 1.4f, 0.2f),
                3.1f, -1.0f, 1.5f, 0.7f, 8.6f, 20f, 2209, 150f, 7010, 0.08f),

            Gnd("Comp_Gnd_01", "Gusenitsa", "Робот «Гусеница»",
                "Гусеничная платформа с фарой и антенной. Уверенно берёт ступеньки.",
                C(0.42f, 0.44f, 0.40f), C(0.85f, 0.55f, 0.12f), C(0.3f, 1.6f, 1.0f),
                2.8f, 1.0f, 0.8f, 7.0f, 16f, 0.03f, 2210, 70f, 7101, 0.10f),
            Gnd("Comp_Gnd_02", "Rover", "Робот «Ровер»",
                "Четырёхколёсный ровер с сенсорной мачтой и грузовым отсеком.",
                C(0.58f, 0.58f, 0.54f), C(0.18f, 0.42f, 0.62f), C(0.3f, 1.2f, 2.2f),
                3.0f, -1.0f, 0.7f, 8.0f, 20f, 0.03f, 2211, 85f, 7102, 0.07f),
            Gnd("Comp_Gnd_03", "Geksa", "Робот «Гекса»",
                "Шестиногий шагоход. Медленнее колёсных, но проходит по камням.",
                C(0.34f, 0.40f, 0.30f), C(0.80f, 0.70f, 0.20f), C(1.6f, 1.8f, 0.25f),
                2.7f, 1.0f, 0.8f, 6.2f, 14f, 0.04f, 2212, 120f, 7103, 0.08f),
            Gnd("Comp_Gnd_04", "Pes", "Робот «Пёс»",
                "Четвероногий робот-пёс с подвижной челюстью и хвостом.",
                C(0.50f, 0.46f, 0.40f), C(0.72f, 0.24f, 0.16f), C(0.4f, 1.8f, 1.2f),
                2.6f, -1.1f, 0.6f, 7.6f, 18f, 0.03f, 2213, 95f, 7104, 0.06f),
            Gnd("Comp_Gnd_05", "Zmey", "Робот «Змей»",
                "Сегментированный змей. Извивается на ходу и проходит узкие проходы.",
                C(0.26f, 0.34f, 0.30f), C(0.85f, 0.62f, 0.18f), C(0.4f, 2.0f, 0.6f),
                2.9f, 1.1f, 0.7f, 6.8f, 15f, 0.05f, 2214, 130f, 7105, 0.09f),
            Gnd("Comp_Gnd_06", "Tank", "Робот «Танк»",
                "Мини-танк с вращающейся башней и коротким стволом.",
                C(0.36f, 0.38f, 0.32f), C(0.78f, 0.50f, 0.12f), C(2.0f, 1.4f, 0.2f),
                3.2f, -1.2f, 0.9f, 6.0f, 12f, 0.04f, 2215, 55f, 7106, 0.12f),
            Gnd("Comp_Gnd_07", "Shar", "Робот «Шар»",
                "Катящийся шар в клетке с вращающимся ядром-глазом.",
                C(0.30f, 0.34f, 0.42f), C(0.88f, 0.30f, 0.22f), C(0.5f, 1.6f, 2.4f),
                2.8f, 1.0f, 0.7f, 8.5f, 22f, 0.03f, 2216, 75f, 7107, 0.11f),
            Gnd("Comp_Gnd_08", "Skid", "Робот «Скид»",
                "Ховер-скид на воздушной подушке с двумя канальными винтами.",
                C(0.46f, 0.48f, 0.50f), C(0.22f, 0.55f, 0.66f), C(0.4f, 1.9f, 2.0f),
                3.1f, -1.0f, 0.8f, 8.2f, 18f, 0.07f, 2217, 100f, 7108, 0.10f),
            Gnd("Comp_Gnd_09", "Mnogonozhka", "Робот «Многоножка»",
                "Многоножка на восьми лапах. Семенит, покачивая сегментами тела.",
                C(0.40f, 0.34f, 0.28f), C(0.82f, 0.68f, 0.24f), C(1.8f, 1.5f, 0.3f),
                2.7f, 1.0f, 0.7f, 6.4f, 15f, 0.04f, 2218, 115f, 7109, 0.09f),
            Gnd("Comp_Gnd_10", "Pogruzhchik", "Робот «Погрузчик»",
                "Погрузчик с вилами и маячком. Возит мелочь и важно гудит.",
                C(0.72f, 0.58f, 0.14f), C(0.18f, 0.18f, 0.16f), C(2.2f, 1.2f, 0.15f),
                3.0f, -1.1f, 0.9f, 5.8f, 12f, 0.03f, 2219, 60f, 7110, 0.13f),
        };
    }
}
