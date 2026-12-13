// Cloudy Navigator — общие приёмы вида.
//
// Палитра — та же, что в моде (src/palette.js): цвета берём из ProjectCMainMenuPalette, где они уже есть, остальное —
// ровно ключи PAL мода. Полупрозрачную заливку нельзя задавать сырым sRGB-цветом: проект в Linear, поэтому каждая
// такая заливка проходит через ProjectCMainMenuGamma.Alpha(alpha, tint, backdrop) с подложкой — вуалью окна.
// Шрифт — тело из ProjectCMainMenuFonts (SDF-атлас с паддингом 24): тот же приём, что в меню.
//
// Ширина текста для раскладки тросов (lines.js мода мерил её canvas.measureText) здесь — оценка по средней ширине
// глифа Inter: точного измерителя вне панели нет, а раскладке нужна только ширина «на глаз» для зазоров.
using System;
using ProjectCMainMenu;
using ProjectCCloudyNavigator.Actions;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Палитра, гамма-коррекция и мелкие фабрики элементов окна.</summary>
    public static class CnStyle
    {
        // ---- PAL мода (src/palette.js) ----
        public static readonly Color Veil = ProjectCMainMenuPalette.Hex("#0c1420");
        public static readonly Color VeilMid = ProjectCMainMenuPalette.Hex("#142031");
        public static readonly Color VeilSoft = ProjectCMainMenuPalette.Hex("#1c2a3e");
        public static readonly Color VeilHi = ProjectCMainMenuPalette.Hex("#26374e");
        public static readonly Color VeilEdge = ProjectCMainMenuPalette.Hex("#465970");
        public static readonly Color GasMid = ProjectCMainMenuPalette.Hex("#16412c");
        public static readonly Color GasBright = ProjectCMainMenuPalette.Hex("#2f7c50");
        public static readonly Color GasAccent = ProjectCMainMenuPalette.Hex("#54a373");
        public static readonly Color Ink = ProjectCMainMenuPalette.Hex("#edf3fb");
        public static readonly Color Muted = ProjectCMainMenuPalette.Hex("#b2c2d8");
        public static readonly Color Dim = ProjectCMainMenuPalette.Hex("#8fa4bf");
        public static readonly Color Accent = ProjectCMainMenuPalette.Hex("#78b891");
        public static readonly Color BrassDeep = ProjectCMainMenuPalette.Hex("#8d7a4e");   // PAL.brass
        public static readonly Color Brass = ProjectCMainMenuPalette.Hex("#b9915a");       // латунь бирок
        public static readonly Color Warn = ProjectCMainMenuPalette.Hex("#c98a4b");
        public static readonly Color DangerLine = ProjectCMainMenuPalette.Hex("#c25b45");  // PAL.danger
        public static readonly Color DangerInk = ProjectCMainMenuPalette.Hex("#e08a72");   // --danger-ink
        public static readonly Color Danger = ProjectCMainMenuPalette.Hex("#7a2420");

        public static readonly Color AtlasBrass = new Color32(230, 189, 126, 255);
        public static readonly Color Ice = new Color32(152, 200, 225, 255);

        /// <summary>Поверхность панели/карточки.</summary>
        public static readonly Color Panel = VeilSoft;

        /// <summary>Цвет внешней тени мода (rgba(0,0,0,.45…55)): альфа задаётся вызывающим, здесь только тон.</summary>
        public static readonly Color Shadow = Color.black;

        /// <summary>Шрифт тела на корень: в USS он не наследуется из ресурсов проекта, поэтому ставим кодом.</summary>
        public static void ApplyFont(VisualElement root)
        {
            if (root == null) return;

            var fonts = ProjectCMainMenuFonts.Load();
            if (fonts == null) return;

            var asset = fonts.BodyAsset;
            if (asset == null) return;

            root.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromSDFFont(asset));
        }

        /// <summary>Полупрозрачный цвет tint поверх подложки backdrop, исправленный под Linear.</summary>
        public static Color Alpha(Color tint, float alpha, Color backdrop)
        {
            float a = ProjectCMainMenuGamma.Alpha(alpha, ProjectCMainMenuGamma.Luma(tint),
                ProjectCMainMenuGamma.Luma(backdrop));
            return new Color(tint.r, tint.g, tint.b, a);
        }

        /// <summary>Тот же цвет с альфой поверх вуали окна — для заливок и волосков, которые ставит код.</summary>
        public static Color A(Color tint, float alpha) => Alpha(tint, alpha, Veil);

        /// <summary>Заливка элемента цветом мода rgba(tint, alpha) поверх вуали.</summary>
        public static void Fill(VisualElement element, Color tint, float alpha)
        {
            if (element == null) return;
            element.style.backgroundColor = A(tint, alpha);
        }

        public static Label Label(string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList("cn-l");   // сброс отступов темы (CN_Window.uss)
            if (!string.IsNullOrEmpty(className)) label.AddToClassList(className);
            return label;
        }

        public static Button Control(string text, string classes, Action clicked)
        {
            var button = new Button(clicked) { text = text, enableRichText = false };
            button.AddToClassList("cn-control");
            button.AddToClassList("cn-hit");
            foreach (string className in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                button.AddToClassList(className);
            return button;
        }

        public static Button Waypoint(string code, string title, bool active, Action select)
        {
            var port = Control(string.Empty, "cn-waypoint", select);
            port.Add(Label(code, "cn-waypoint-code"));
            port.Add(Label(title, "cn-waypoint-name"));
            port.EnableInClassList("is-on", active);
            return port;
        }

        /// <summary>Подпись капсом: в USS нет text-transform, верхний регистр делает код.</summary>
        public static Label Cap(string text, string className = "cn-cap")
        {
            return Label(text == null ? string.Empty : text.ToUpperInvariant(), className);
        }

        public static VisualElement Box(string className)
        {
            var box = new VisualElement();
            if (!string.IsNullOrEmpty(className)) box.AddToClassList(className);
            return box;
        }

        public static VisualElement Row(string className)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            if (!string.IsNullOrEmpty(className)) row.AddToClassList(className);
            return row;
        }

        /// <summary>Служебный ребёнок без событий (ореол, волосок, заклёпка).</summary>
        public static VisualElement Deco(string className)
        {
            var deco = Box(className);
            deco.pickingMode = PickingMode.Ignore;
            return deco;
        }

        /// <summary>
        /// Тень хоста (бывш. box-shadow, 06 §3): абсолютный ребёнок, вылезающий за хозяина на свои полосы,
        /// с запечённой рампой в backgroundImage. 9-slice держит толщину полосы, поэтому тень не растягивается
        /// при смене размера хоста. Ставится ПЕРВЫМ ребёнком — иначе перекроет содержимое.
        /// Числа мода записаны тремя значениями (--hs / --ht / --hb), поэтому разлёт по бокам один на обе стороны.
        /// </summary>
        public static VisualElement HaloShadow(VisualElement host, int spreadX, int top, int bottom,
            Color tint, float alpha)
        {
            if (host == null) return null;

            var halo = Deco("cn-halo");
            halo.AddToClassList("cn-halo--shadow");
            halo.style.position = Position.Absolute;
            halo.style.left = -(float)spreadX;
            halo.style.top = -(float)top;
            halo.style.right = -(float)spreadX;
            halo.style.bottom = -(float)bottom;
            halo.style.backgroundImage = new StyleBackground(Background.FromTexture2D(
                CnRamps.Shadow(spreadX, top, spreadX, bottom, tint, alpha)));

            halo.style.unitySliceLeft = spreadX;
            halo.style.unitySliceTop = top;
            halo.style.unitySliceRight = spreadX;
            halo.style.unitySliceBottom = bottom;
            halo.style.unitySliceType = SliceType.Sliced;

            host.Insert(0, halo);
            return halo;
        }

        /// <summary>
        /// Круглое свечение (бывш. box-shadow без смещения, 06 §3/§7): вылезает на spread во все стороны,
        /// альфой управляет USS-класс хоста (например .cn-slot.is-hl .cn-halo--glow).
        /// </summary>
        public static VisualElement HaloGlow(VisualElement host, int spread, Color tint, float alpha)
        {
            if (host == null) return null;

            var halo = Deco("cn-halo");
            halo.AddToClassList("cn-halo--glow");
            halo.style.position = Position.Absolute;
            halo.style.left = -(float)spread;
            halo.style.top = -(float)spread;
            halo.style.right = -(float)spread;
            halo.style.bottom = -(float)spread;
            halo.style.backgroundImage = new StyleBackground(Background.FromTexture2D(CnRamps.Glow(tint, alpha)));

            host.Insert(0, halo);
            return halo;
        }

        /// <summary>
        /// Внутренний ореол (06 §4: .halo-in, бывшая inset-тень): прозрачная середина и цвет на кромке хозяина,
        /// гаснущий внутрь на band px. Края нулевые — ореол лежит ровно по хозяину и не выходит за его обрезку.
        /// Ставится ПЕРВЫМ ребёнком: он должен лежать под содержимым.
        /// </summary>
        public static VisualElement HaloInner(VisualElement host, int band, Color tint, float alpha)
        {
            if (host == null) return null;

            int b = Mathf.Max(1, band);
            var halo = Deco("cn-halo");
            halo.AddToClassList("cn-halo--in");
            halo.style.position = Position.Absolute;
            halo.style.left = 0f;
            halo.style.top = 0f;
            halo.style.right = 0f;
            halo.style.bottom = 0f;
            halo.style.backgroundImage = new StyleBackground(Background.FromTexture2D(CnRamps.Inner(b, tint, alpha)));

            halo.style.unitySliceLeft = b;
            halo.style.unitySliceTop = b;
            halo.style.unitySliceRight = b;
            halo.style.unitySliceBottom = b;
            halo.style.unitySliceType = SliceType.Sliced;

            host.Insert(0, halo);
            return halo;
        }

        /// <summary>
        /// Кольцо-рамка (06 §6: .halo-string / .halo-endring / .halo-calring и прочие border-ореолы):
        /// абсолютный ребёнок только с рамкой. inset положительный — вылет наружу за хозяина (в моде inset
        /// записан отрицательным); round — радиус 50% у круглых узлов тросов.
        /// </summary>
        public static VisualElement Ring(VisualElement host, float inset, float width, Color tint, float alpha, bool round = false)
        {
            if (host == null) return null;

            var color = A(tint, alpha);
            var ring = Deco("cn-halo");
            ring.AddToClassList("cn-halo--ring");
            ring.style.position = Position.Absolute;
            ring.style.left = -inset;
            ring.style.top = -inset;
            ring.style.right = -inset;
            ring.style.bottom = -inset;
            ring.style.borderLeftWidth = width;
            ring.style.borderRightWidth = width;
            ring.style.borderTopWidth = width;
            ring.style.borderBottomWidth = width;
            ring.style.borderLeftColor = color;
            ring.style.borderRightColor = color;
            ring.style.borderTopColor = color;
            ring.style.borderBottomColor = color;

            if (round)
            {
                ring.style.borderTopLeftRadius = Length.Percent(50f);
                ring.style.borderTopRightRadius = Length.Percent(50f);
                ring.style.borderBottomLeftRadius = Length.Percent(50f);
                ring.style.borderBottomRightRadius = Length.Percent(50f);
            }

            host.Add(ring);
            return ring;
        }

        /// <summary>
        /// Кант (06 §5: .lb-plate > .halo-cap): полоса по верхнему или нижнему краю хозяина. outside ставит её
        /// за кромку, как bottom:-1px мода — кант не отнимает у хозяина пиксель раскладки.
        /// </summary>
        public static VisualElement Cap(VisualElement host, bool bottom, Color tint, float alpha,
            float thickness = 1f, bool outside = true)
        {
            if (host == null) return null;

            var cap = Deco("cn-halo");
            cap.AddToClassList("cn-halo--cap");
            cap.style.position = Position.Absolute;
            cap.style.left = 0f;
            cap.style.right = 0f;
            cap.style.height = thickness;
            if (bottom) cap.style.bottom = outside ? -thickness : 0f;
            else cap.style.top = outside ? -thickness : 0f;
            cap.style.backgroundColor = A(tint, alpha);

            host.Add(cap);
            return cap;
        }

        /// <summary>Волосок по литеральным числам мода (06 §5: .halo-calhair, .halo-rwhair, .halo-tilebar).</summary>
        public static VisualElement Bar(VisualElement host, float left, float top, float width, float height,
            Color tint, float alpha)
        {
            if (host == null) return null;

            var bar = Deco("cn-halo");
            bar.AddToClassList("cn-halo--bar");
            bar.style.position = Position.Absolute;
            bar.style.left = left;
            bar.style.top = top;
            bar.style.width = width;
            bar.style.height = height;
            bar.style.backgroundColor = A(tint, alpha);

            host.Add(bar);
            return bar;
        }

        /// <summary>
        /// Оценка ширины строки шрифтом Inter (средний глиф ≈ 0.55 em, жирный ≈ 0.6 em) плюс разрядка.
        /// Нужна только раскладке тросов и бирок; если ошиблась на пару пикселей — подпись режется многоточием.
        /// </summary>
        public static float TextWidth(string text, float size, bool bold, float letterSpacing = 0f)
        {
            if (string.IsNullOrEmpty(text)) return 0f;

            float em = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == ' ') em += 0.28f;
                else if (c == '·' || c == '.' || c == ',' || c == ':' || c == 'i' || c == 'l' || c == '|') em += 0.3f;
                else if (char.IsDigit(c)) em += 0.6f;
                else if (char.IsUpper(c)) em += 0.68f;
                else em += 0.56f;
            }

            return em * size * (bold ? 1.06f : 1f) + letterSpacing * text.Length;
        }

        /// <summary>
        /// Приборная бирка мода (.ln-act/.pin-btn): плитка 32 px, волосяная рамка-подложка, две заклёпки, капс с
        /// разрядкой, глагол слева и значение справа через волосок. Обработчик навешивает вызывающий.
        /// </summary>
        public static VisualElement Tag(string verb, string value = null, string modifier = null, float tilt = 0f)
        {
            var tag = Box("cn-tag");
            tag.AddToClassList("cn-hit");
            if (!string.IsNullOrEmpty(modifier)) tag.AddToClassList(modifier);

            var plate = Deco("cn-tag__plate");
            if (Mathf.Abs(tilt) > 0.01f) plate.style.rotate = new Rotate(new Angle(tilt, AngleUnit.Degree));
            Fill(plate, ProjectCMainMenuPalette.Hex("#090e0b"), 0.62f);
            tag.Add(plate);

            // 06 §5: .lb-plate > .halo-cap — латунный кант 1 px по нижней кромке плитки, на 1 px за неё.
            // У снятой бирки его нет: правило .cn-tag--off .cn-halo--cap в CN_Window.uss.
            Cap(plate, true, Brass, 1f);

            tag.Add(Rivet("cn-tag__riv--a"));
            tag.Add(Label(verb == null ? string.Empty : verb.ToUpperInvariant(), "cn-tag__v"));

            if (!string.IsNullOrEmpty(value))
            {
                tag.Add(Deco("cn-tag__sep"));
                tag.Add(Label(value.ToUpperInvariant(), "cn-tag__x"));
            }
            else
            {
                tag.AddToClassList("cn-tag--solo");
            }

            tag.Add(Rivet("cn-tag__riv--b"));
            return tag;
        }

        private static VisualElement Rivet(string side)
        {
            var riv = Deco("cn-tag__riv");
            riv.AddToClassList(side);
            return riv;
        }

        /// <summary>
        /// T-UI22 S3: бирка действия с общей семантикой (была скопирована байт-в-байт в Quests/Market/Repair/Craft):
        /// disabled — класс off + типс-причина + клик всё равно даёт Fail с причиной; иначе run() и результат в onResult.
        /// onInvoked — панельный хук перед run() (обычно сброс сигнатуры, чтобы перечитать состояние игры).
        /// </summary>
        public static VisualElement TagAction(CnTip tip, string verb, string value, string modifier, string disabled,
            Func<CnActionResult> run, Action<CnActionResult> onResult, Action onInvoked = null)
        {
            var tag = Tag(verb, value, modifier, 0f);
            if (disabled != null)
            {
                tag.AddToClassList("cn-tag--off");
                tag.tooltip = null;
                tip?.Hover(tag, () => CnTipCard.Make(verb, value).Row("состояние", "недоступно").Foot(disabled, 1));
            }

            tag.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                if (disabled != null)
                {
                    onResult?.Invoke(CnActionResult.Fail(disabled));
                    return;
                }

                if (run == null) return;
                onInvoked?.Invoke();
                onResult?.Invoke(run());
            });
            return tag;
        }

        /// <summary>Ширина бирки по формуле мода: max(96, текст капсом 10.5 px + разрядка + отступы 36).</summary>
        public static float TagWidth(string verb, string value)
        {
            string s = (verb ?? string.Empty) + (string.IsNullOrEmpty(value) ? string.Empty : " · " + value);
            string up = s.ToUpperInvariant();
            return Mathf.Max(96f, TextWidth(up, 10.5f, true, 1.47f) + 36f);
        }
    }
}
