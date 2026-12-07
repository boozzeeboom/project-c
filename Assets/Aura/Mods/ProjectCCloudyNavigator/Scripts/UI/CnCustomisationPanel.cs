// Cloudy Navigator — окно внешности персонажа из общего хаба (T-CN-CUST).
//
// Легаси-окно CustomisationWindow открывается из P и остаётся как есть: у него своя UXML-вёрстка и свой
// жизненный цикл. Здесь — такая же панель средствами навигатора: те же данные, тот же файл сохранения и
// тот же CharacterCustomisationApplier, но вёрстка на CnStyle/CN_Window.uss и поведение попапа хаба.
//
// Данные не дублируются: панель читает и меняет рабочий сейв через публичный API CustomisationWindow
// (CurrentSave / SetBodyType / SetProportions / SetSkinColor / Reset*). Сохранение и применение остаются
// в одном месте — в легаси-окне.
using System;
using ProjectC.Customisation;
using ProjectC.Customisation.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Внешность: тип тела, пропорции и цвет кожи, в вёрстке Cloudy Navigator.</summary>
    public sealed class CnCustomisationPanel
    {
        private const float MinScale = 0.7f;
        private const float MaxScale = 1.3f;

        private readonly VisualElement _root;
        private readonly CnTip _tip;
        private readonly CnFigure _figure;

        private readonly VisualElement _maleCard;
        private readonly VisualElement _femaleCard;

        private readonly Slider _height;
        private readonly Slider _width;
        private readonly Label _heightValue;
        private readonly Label _widthValue;

        private readonly Slider _skinR;
        private readonly Slider _skinG;
        private readonly Slider _skinB;
        private readonly Label _skinRValue;
        private readonly Label _skinGValue;
        private readonly Label _skinBValue;
        private readonly VisualElement _swatch;
        private readonly Label _swatchValue;
        private readonly Label _status;

        private CustomisationWindow _window;
        private string _signature = string.Empty;
        private float _nextCheck;
        private bool _syncing;

        public CnCustomisationPanel(CnTip tip)
        {
            _tip = tip;
            _root = CnStyle.Box("cn-cust");

            var head = CnStyle.Row("cn-cust__head");
            head.Add(CnStyle.Label("ВНЕШНОСТЬ", "cn-cust__title"));
            head.Add(CnStyle.Label("пол · пропорции · цвет кожи", "cn-cust__sub"));
            _root.Add(head);

            var cols = CnStyle.Row("cn-cust__cols");
            cols.style.alignItems = Align.Stretch;

            // ---- левая колонка: предпросмотр фигуры и текущий цвет кожи
            var preview = CnStyle.Box("cn-cust__preview");
            preview.Add(CnStyle.Label("ПРЕДПРОСМОТР", "cn-cust__kicker"));
            var figHost = CnStyle.Box("cn-cust__fig");
            _figure = new CnFigure();
            figHost.Add(_figure.Root);
            preview.Add(figHost);

            var swatchRow = CnStyle.Row("cn-cust__swatchrow");
            _swatch = CnStyle.Deco("cn-cust__swatch");
            swatchRow.Add(_swatch);
            _swatchValue = CnStyle.Label("—", "cn-cust__swatchk");
            swatchRow.Add(_swatchValue);
            preview.Add(swatchRow);
            preview.Add(CnStyle.Label("Изменения сохраняются и применяются сразу.", "cn-cust__hint"));
            cols.Add(preview);

            // ---- правая колонка: элементы управления
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("cn-cust__scroll");
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            var side = CnStyle.Box("cn-cust__side");
            scroll.Add(side);
            cols.Add(scroll);
            _root.Add(cols);

            side.Add(CnStyle.Label("ПОЛ", "cn-cust__sect"));
            var cards = CnStyle.Row("cn-cust__cards");
            _maleCard = BodyCard(cards, "МУЖСКОЙ", "Базовая модель HumanM", CharacterBodyType.Male, false);
            _femaleCard = BodyCard(cards, "ЖЕНСКИЙ", "Базовая модель HumanF", CharacterBodyType.Female, true);
            side.Add(cards);

            side.Add(CnStyle.Label("ПРОПОРЦИИ", "cn-cust__sect"));
            _height = AddSlider(side, "Рост", MinScale, MaxScale, out _heightValue, () => ApplyProportions());
            _width = AddSlider(side, "Полнота", MinScale, MaxScale, out _widthValue, () => ApplyProportions());
            var resetProportions = CnStyle.Control("СБРОСИТЬ", "cn-cust__reset", () =>
            {
                _window?.ResetProportionsToDefaults();
                Sync();
            });
            var resetProportionsRow = CnStyle.Row("cn-cust__resetrow");
            resetProportionsRow.Add(resetProportions);
            side.Add(resetProportionsRow);

            side.Add(CnStyle.Label("ЦВЕТ КОЖИ", "cn-cust__sect"));
            _skinR = AddSlider(side, "R", 0f, 1f, out _skinRValue, () => ApplySkin());
            _skinG = AddSlider(side, "G", 0f, 1f, out _skinGValue, () => ApplySkin());
            _skinB = AddSlider(side, "B", 0f, 1f, out _skinBValue, () => ApplySkin());

            var resetSkin = CnStyle.Control("СБРОСИТЬ ЦВЕТ", "cn-cust__reset", () =>
            {
                _window?.ResetSkinToDefaults();
                Sync();
            });
            var resetSkinRow = CnStyle.Row("cn-cust__resetrow");
            resetSkinRow.Add(resetSkin);
            side.Add(resetSkinRow);

            _status = CnStyle.Label(string.Empty, "cn-cust__status");
            side.Add(_status);
        }

        public VisualElement Build() => _root;

        /// <summary>Показ: подхватить актуальный сейв (мог измениться в легаси-окне из P).</summary>
        public void Open()
        {
            _window = CustomisationWindow.Instance;
            _signature = string.Empty;
            _nextCheck = 0f;
            Sync();
        }

        /// <summary>Данные могли измениться под окном; пересборка только по смене значений.</summary>
        public void Refresh()
        {
            // Сейв меняется только действиями игрока, поэтому опроса раз в 0.25 с достаточно.
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.25f;

            if (_window != CustomisationWindow.Instance)
            {
                _window = CustomisationWindow.Instance;
                _signature = string.Empty;
            }

            string signature = Signature();
            if (signature == _signature) return;
            Sync();
        }

        // ------------------------------------------------------------------ постройка

        private VisualElement BodyCard(VisualElement host, string title, string subtitle,
            CharacterBodyType bodyType, bool last)
        {
            var card = CnStyle.Box("cn-cust__card");
            if (last) card.AddToClassList("is-last");
            card.AddToClassList("cn-hit");
            card.Add(CnStyle.Label(title, "cn-cust__card-t"));
            card.Add(CnStyle.Label(subtitle, "cn-cust__card-d"));
            card.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                if (_syncing) return;
                _window?.SetBodyType(bodyType);
                Sync();
            });

            string label = title;
            _tip?.Hover(card, () => CnTipCard.Make(label,
                _window != null ? "текущий выбор подсвечен" : "окно внешности недоступно")
                .Foot("клик — применить"));
            host.Add(card);
            return card;
        }

        private Slider AddSlider(VisualElement host, string label, float low, float high,
            out Label valueLabel, Action changed)
        {
            var row = CnStyle.Row("cn-cust__row");
            row.Add(CnStyle.Label(label, "cn-cust__k"));

            var slider = new Slider(low, high) { showInputField = false, value = low };
            slider.AddToClassList("cn-cust__slider");
            slider.AddToClassList("cn-hit");   // ПКМ по ползунку — не «пустое место», попап не закрываем
            row.Add(slider);

            valueLabel = CnStyle.Label("—", "cn-cust__v");
            row.Add(valueLabel);

            slider.RegisterValueChangedCallback(_ =>
            {
                if (_syncing) return;
                changed?.Invoke();
            });

            host.Add(row);
            return slider;
        }

        // ------------------------------------------------------------------ данные

        private void ApplyProportions()
        {
            if (_syncing || _window == null) return;
            _window.SetProportions(_height.value, _width.value);
            Sync();
        }

        private void ApplySkin()
        {
            if (_syncing || _window == null) return;
            _window.SetSkinColor(_skinR.value, _skinG.value, _skinB.value);
            Sync();
        }

        private void Sync()
        {
            if (_window == null) _window = CustomisationWindow.Instance;
            if (_window == null)
            {
                _status.text = "окно внешности недоступно";
                _signature = "none";
                return;
            }

            var save = _window.CurrentSave;
            if (save == null)
            {
                _status.text = "сохранение внешности недоступно";
                _signature = "none";
                return;
            }

            _syncing = true;

            _maleCard.EnableInClassList("is-on", save.bodyType == CharacterBodyType.Male);
            _femaleCard.EnableInClassList("is-on", save.bodyType == CharacterBodyType.Female);

            _height.SetValueWithoutNotify(Mathf.Clamp(save.heightScale, MinScale, MaxScale));
            _width.SetValueWithoutNotify(Mathf.Clamp(save.widthScale, MinScale, MaxScale));
            _heightValue.text = _height.value.ToString("F2");
            _widthValue.text = _width.value.ToString("F2");

            _skinR.SetValueWithoutNotify(Mathf.Clamp01(save.skinColorR));
            _skinG.SetValueWithoutNotify(Mathf.Clamp01(save.skinColorG));
            _skinB.SetValueWithoutNotify(Mathf.Clamp01(save.skinColorB));
            _skinRValue.text = Mathf.RoundToInt(_skinR.value * 255f).ToString();
            _skinGValue.text = Mathf.RoundToInt(_skinG.value * 255f).ToString();
            _skinBValue.text = Mathf.RoundToInt(_skinB.value * 255f).ToString();

            _swatch.style.backgroundColor = new Color(_skinR.value, _skinG.value, _skinB.value, 1f);
            _swatchValue.text = "КОЖА " + _skinRValue.text + " · " + _skinGValue.text + " · " + _skinBValue.text;

            _status.text = save.bodyType == CharacterBodyType.Female ? "Текущий выбор: Женский" : "Текущий выбор: Мужской";
            _status.text += " · изменения применяются сразу";

            _syncing = false;
            _signature = Signature();
        }

        private string Signature()
        {
            var save = _window != null ? _window.CurrentSave : null;
            if (save == null) return "none";
            return ((int)save.bodyType) + ":" + save.heightScale.ToString("F3") + ":" + save.widthScale.ToString("F3") +
                   ":" + save.skinColorR.ToString("F3") + ":" + save.skinColorG.ToString("F3") + ":" + save.skinColorB.ToString("F3");
        }
    }
}
