// Project C: Day/Night — T-CONST01
// ConstellationData: звёзды и линии созвездий для ночного неба.
// Данные только описывают небо; рендер, анимация и геймплейная разблокировка — в ConstellationController.

using UnityEngine;

namespace ProjectC.Core
{
    [CreateAssetMenu(fileName = "NewConstellationData", menuName = "ProjectC/DayNight/ConstellationData")]
    public class ConstellationData : ScriptableObject
    {
        [System.Serializable]
        public class Star
        {
            [Tooltip("Внутреннее имя звезды (Betelgeuse, Polaris, ...).")]
            public string name;

            [Tooltip("x = азимут 0..360°, y = высота -90..90°. Купол вращается целиком, поэтому координаты авторские.")]
            public Vector2 sphericalPosition;

            [Tooltip("Видимая звёздная величина: меньше = ярче. 0.1 — Ригель, 5.0 — тусклая.")]
            public float magnitude;

            [Tooltip("Цветовая температура в кельвинах. 3500 — оранжевая, 12000 — голубая.")]
            public float temperature;
        }

        [System.Serializable]
        public class Constellation
        {
            [Tooltip("Стабильный идентификатор для кода и лора (Orion, UrsaMajor, ...).")]
            public string constellationName;

            [Tooltip("Английское/авторское имя. Русское имя берётся из встроенного словаря или displayNameRu.")]
            public string localizedName;

            [Tooltip("Русское имя, если нужно переопределить словарь.")]
            public string displayNameRu;

            [Tooltip("Короткий код (Ori, UMa) для UI.")]
            public string abbreviation;

            [TextArea(2, 4)]
            [Tooltip("Короткая строка лора, показывается в HUD «Звёздочёта».")]
            public string lore;

            public Star[] stars;

            [Tooltip("Пары индексов звёзд: [0,1, 1,2, ...] — отрезки линий созвездия.")]
            public int[] linePairs;

            [Tooltip("Можно ли использовать созвездие как небесный ориентир.")]
            public bool isNavigable;

            public string hemisphere;

            [Tooltip("Цвет линий. Alpha = 0 — авто-палитра по индексу созвездия.")]
            public Color lineColor;

            [Tooltip("Радиус, в котором взгляд считается «на созвездии» для HUD, градусы.")]
            [Range(2f, 40f)]
            public float lookRadiusDegrees = 14f;
        }

        public Constellation[] constellations = new Constellation[0];

        private static readonly System.Collections.Generic.Dictionary<string, string> RussianNames =
            new System.Collections.Generic.Dictionary<string, string>
            {
                { "UrsaMajor", "Большая Медведица" },
                { "UrsaMinor", "Малая Медведица" },
                { "Orion", "Орион" },
                { "Cassiopeia", "Кассиопея" },
                { "Cygnus", "Лебедь" },
                { "Lyra", "Лира" },
                { "Scorpius", "Скорпион" },
                { "Leo", "Лев" },
                { "Gemini", "Близнецы" },
                { "Taurus", "Телец" },
                { "Aquila", "Орёл" },
                { "CanisMajor", "Большой Пёс" },
                { "CanisMinor", "Малый Пёс" },
                { "Virgo", "Дева" },
                { "Bootes", "Волопас" },
                { "Perseus", "Персей" },
                { "Auriga", "Возничий" },
                { "Ophiuchus", "Змееносец" },
                { "Pegasus", "Пегас" },
                { "Andromeda", "Андромеда" },
                { "Draco", "Дракон" },
                { "BackgroundStars", "Фоновые звёзды" },
                { "BackgroundStars2", "Фоновые звёзды II" },
            };

        public string GetDisplayName(Constellation constellation)
        {
            if (constellation == null) return string.Empty;
            if (!string.IsNullOrEmpty(constellation.displayNameRu)) return constellation.displayNameRu;
            if (!string.IsNullOrEmpty(constellation.constellationName) &&
                RussianNames.TryGetValue(constellation.constellationName, out var ru))
                return ru;
            if (!string.IsNullOrEmpty(constellation.localizedName)) return constellation.localizedName;
            return constellation.constellationName ?? string.Empty;
        }
    }
}
