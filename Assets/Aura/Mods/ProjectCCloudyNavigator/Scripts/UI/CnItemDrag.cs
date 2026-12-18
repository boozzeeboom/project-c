// Cloudy Navigator — общий слой drag&drop предметов (T-CN-DRAG01).
//
// Один слой на всё окно: строки багажа, плитки дока и строки груза только регистрируют себя источником,
// а зоны приёма — целью. Слой рисует призрак предмета, подсвечивает цель и зону сброса справа.
// Правая 10 % экрана — сброс на землю в духе Apex: показ только для предметов личного багажа, потому что
// груз трюма не имеет слота инвентаря и выбрасывается сервером только через распаковку в багаж.
//
// Alt+ЛКМ на предмете багажа — быстрый сброс (Shift — весь стак), без перетаскивания.
// Перенос между багажом и трюмом идёт тем же запросом обменника, что и раньше: упаковками по курсу.
using System;
using System.Runtime.CompilerServices;
using ProjectCCloudyNavigator.Actions;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    /// <summary>Что именно тянут: предмет личного багажа, строку груза корабля или надетый предмет со станции.</summary>
    public sealed class CnDragPayload
    {
        public bool fromBag;
        public bool fromEquip;              // T-CN-UNEQUIP01: надетый предмет со слота станции
        public int inventoryItemId;
        public int slotIndex = -1;
        public int quantity = 1;
        public int maxStack = 1;
        public byte equipSlot;              // EquipSlot предмета (0 = надеть нельзя)
        public string cargoItemId;
        public ulong shipId;
        public string displayName;
        public Sprite icon;
    }

    /// <summary>Зона приёма: принимает ли груз, можно ли сейчас положить и что вызвать при отпускании.</summary>
    public sealed class CnDropTarget
    {
        public VisualElement Element;
        public Func<CnDragPayload, bool> Accepts;
        public Func<CnDragPayload, bool> CanDrop;
        public Func<CnDragPayload, bool, CnActionResult> Drop;

        /// <summary>Своя подсветка при наведении (например, раскрыть нужный слот персонажа). null — общая заливка Element.</summary>
        public Action<CnDragPayload, bool> OnHot;
        /// <summary>Снять свою подсветку, когда курсор ушёл с цели или перетаскивание завершено.</summary>
        public Action OnLeave;
        /// <summary>Разрешить дроп по геометрии, когда цель закрыта попапом. По умолчанию выключено:
        /// слоты и док под окном попапа игроку не видны.</summary>
        public bool AllowCovered;

        public bool AcceptsPayload(CnDragPayload payload) => payload != null && (Accepts == null || Accepts(payload));

        public bool CanAcceptPayload(CnDragPayload payload) =>
            AcceptsPayload(payload) && (CanDrop == null || CanDrop(payload));
    }

    /// <summary>Слой перетаскивания: призрак, подсветка цели и правая зона сброса на землю.</summary>
    public sealed class CnItemDrag
    {
        private const float DragThreshold = 6f;
        private const float GroundZoneWidth = 0.10f;
        private const float TapDefer = 0.25f;   // окно ожидания второго клика для тандема tap + doubleTap
        private static readonly Color DropIdleTint = new Color(0.29f, 0.23f, 0.13f);
        private static readonly Color DropHotTint = new Color(0.45f, 0.35f, 0.18f);

        private readonly CnActions _actions;
        private readonly CnTip _tip;
        private readonly ConditionalWeakTable<VisualElement, CnDropTarget> _targets = new();
        private readonly System.Collections.Generic.List<CnDropTarget> _targetList = new();

        private VisualElement _layer;
        private VisualElement _source;
        private CnDragPayload _payload;
        private CnDropTarget _hotTarget;
        private StyleColor _hotBackground;
        private bool _hotBackgroundSaved;
        private bool _groundHot;
        private bool _groundFill;
        private Action _pendingTap;
        private float _pendingTapTimer;

        private VisualElement _ghost;
        private VisualElement _ghostIcon;
        private Label _ghostName;
        private Label _ghostQty;
        private VisualElement _drop;
        private Label _dropTitle;
        private Label _dropHint;
        private VisualElement _cover;

        public CnItemDrag(CnActions actions, CnTip tip)
        {
            _actions = actions;
            _tip = tip;
        }

        /// <summary>Куда сообщать результат действия; окно ставит сюда показ строки «СЕЙЧАС» и сигнала попапа.</summary>
        public Action<CnActionResult> Report { get; set; }

        /// <summary>Началось перетаскивание (станция закрывает по нему контекстное меню слота).</summary>
        public Action DragBegan;

        /// <summary>Идёт ли перетаскивание прямо сейчас (плитки и строки не пересобираются, пока true).</summary>
        public bool IsDragging => _payload != null;

        /// <summary>Кадр окна: отсчёт отложенного одиночного клика (tap ждёт, не окажется ли он первым в двойном).</summary>
        public void Tick(float dt)
        {
            if (_pendingTap == null) return;
            _pendingTapTimer -= dt;
            if (_pendingTapTimer > 0f) return;
            var tap = _pendingTap;
            _pendingTap = null;
            tap?.Invoke();
        }

        internal void DeferTap(Action tap)
        {
            _pendingTap = tap;
            _pendingTapTimer = TapDefer;
        }

        internal void CancelPendingTap()
        {
            _pendingTap = null;
            _pendingTapTimer = 0f;
        }

        public void Mount(VisualElement parent)
        {
            if (parent == null || _layer != null) return;

            _layer = new VisualElement { name = "cn-item-drag", pickingMode = PickingMode.Ignore };
            _layer.AddToClassList("cn-item-drag");
            _layer.style.position = Position.Absolute;
            _layer.style.left = 0f;
            _layer.style.top = 0f;
            _layer.style.right = 0f;
            _layer.style.bottom = 0f;
            parent.Add(_layer);

            // Зона сброса справа. Игнорирует мышь: попадание считаем по координате, чтобы зона
            // работала и поверх затемнения, и поверх окна попапа.
            _drop = CnStyle.Box("cn-drop");
            _drop.pickingMode = PickingMode.Ignore;
            _drop.style.position = Position.Absolute;
            _drop.style.top = 0f;
            _drop.style.right = 0f;
            _drop.style.bottom = 0f;
            _drop.style.width = Length.Percent(GroundZoneWidth * 100f);
            _drop.style.display = DisplayStyle.None;
            CnStyle.Fill(_drop, DropIdleTint, 0.44f);

            var dropInner = CnStyle.Box("cn-drop__inner");
            dropInner.pickingMode = PickingMode.Ignore;
            _dropTitle = CnStyle.Label("СБРОС", "cn-drop__t");
            _dropTitle.pickingMode = PickingMode.Ignore;
            dropInner.Add(_dropTitle);
            _dropHint = CnStyle.Label(string.Empty, "cn-drop__h");
            _dropHint.pickingMode = PickingMode.Ignore;
            dropInner.Add(_dropHint);
            _drop.Add(dropInner);
            _layer.Add(_drop);

            // Подсветка цели, закрытой затемнением попапа: рисуется над scrim по worldBound слота.
            _cover = CnStyle.Box("cn-drop-cover");
            _cover.pickingMode = PickingMode.Ignore;
            _cover.style.position = Position.Absolute;
            _cover.style.display = DisplayStyle.None;
            CnStyle.Fill(_cover, CnStyle.Brass, 0.22f);
            _layer.Add(_cover);

            _ghost = CnStyle.Row("cn-item-ghost");
            _ghost.pickingMode = PickingMode.Ignore;
            _ghost.usageHints = UsageHints.DynamicTransform;
            _ghost.style.position = Position.Absolute;
            _ghost.style.left = 0f;
            _ghost.style.top = 0f;
            _ghost.style.display = DisplayStyle.None;

            _ghostIcon = CnStyle.Deco("cn-item-ghost__icon");
            _ghostName = CnStyle.Label(string.Empty, "cn-item-ghost__name");
            _ghostName.pickingMode = PickingMode.Ignore;
            _ghostQty = CnStyle.Label(string.Empty, "cn-item-ghost__qty");
            _ghostQty.pickingMode = PickingMode.Ignore;
            _ghost.Add(_ghostIcon);
            _ghost.Add(_ghostName);
            var spacer = CnStyle.Box("cn-grow");
            spacer.pickingMode = PickingMode.Ignore;
            _ghost.Add(spacer);
            _ghost.Add(_ghostQty);
            _layer.Add(_ghost);
        }

        /// <summary>Элемент становится зоной приёма. Один элемент — одна цель; повторная регистрация заменяет её.</summary>
        public void SetTarget(VisualElement element, CnDropTarget target)
        {
            if (element == null || target == null) return;
            target.Element = element;
            if (_targets.TryGetValue(element, out var old)) _targetList.Remove(old);
            _targets.Remove(element);
            _targets.Add(element, target);
            _targetList.Add(target);
            element.AddToClassList("cn-drop-target");
        }

        /// <summary>
        /// Сделать элемент источником предмета. tap — короткий клик, quickDrop — Alt+ЛКМ,
        /// doubleTap — двойной клик (T-CN-EQUIP03: надеть предмет из багажа),
        /// rightTap — ПКМ (T-CN-UNEQUIP01: снять надетый предмет).
        /// </summary>
        public IManipulator Attach(VisualElement source, CnDragPayload payload, Action tap = null,
            Action<bool> quickDrop = null, Action doubleTap = null, Action rightTap = null)
        {
            if (source == null || payload == null) return null;
            source.AddToClassList("cn-hit");
            var manipulator = new CnItemDragManipulator(this, payload, tap, quickDrop, doubleTap, rightTap);
            source.AddManipulator(manipulator);
            return manipulator;
        }

        /// <summary>Alt+ЛКМ: выбросить сразу, без перетаскивания. all — весь стек (Shift).</summary>
        public void QuickDrop(CnDragPayload payload, bool all)
        {
            var result = DropToGround(payload, all);
            if (!string.IsNullOrEmpty(result.message)) Report?.Invoke(result);
        }

        /// <summary>
        /// Надеть предмет из багажа в слот экипировки. T-CN-EQUIP03: занятый слот заменяется —
        /// EquipmentServer.RequestEquipReplacingRpc за одну операцию возвращает прежний предмет в багаж
        /// и ставит новый (пустой слот обрабатывается тем же запросом).
        /// </summary>
        public CnActionResult EquipToSlot(CnDragPayload payload, byte equipSlot)
        {
            if (payload == null) return CnActionResult.Fail("нечего надеть");
            if (!payload.fromBag)
                return CnActionResult.Fail("из трюма надеть нельзя: сначала распакуйте в багаж");
            if (payload.equipSlot == 0 || payload.equipSlot != equipSlot)
                return CnActionResult.Fail("предмет не для этого слота");
            if (payload.inventoryItemId <= 0) return CnActionResult.Fail("у предмета нет слота в багаже");

            return _actions.EquipItemReplacing(payload.inventoryItemId, equipSlot, payload.displayName);
        }

        /// <summary>T-CN-UNEQUIP01: снять надетый предмет со слота станции в багаж.</summary>
        public CnActionResult UnequipSlot(CnDragPayload payload)
        {
            if (payload == null || !payload.fromEquip) return CnActionResult.Fail("нечего снять");
            if (payload.equipSlot == 0) return CnActionResult.Fail("нечего снять");
            return _actions.UnequipItem(payload.equipSlot, payload.displayName);
        }

        internal void Begin(VisualElement source, CnDragPayload payload, Vector2 point)
        {
            Cancel();
            if (_layer == null || payload == null) return;

            DragBegan?.Invoke();

            _source = source;
            _payload = payload;
            _source?.AddToClassList("cn-drag-source");
            _tip?.Hide();

            // Попап при показе зовёт BringToFront и оказывается выше слоя перетаскивания — поднимаем слой
            // обратно, иначе призрак и правая зона сброса уходили бы под окно.
            _layer.BringToFront();

            _ghost.style.display = DisplayStyle.Flex;
            _ghostName.text = payload.displayName ?? "предмет";
            _ghostQty.text = "×" + Mathf.Max(1, payload.quantity);
            if (payload.icon != null)
            {
                _ghostIcon.style.backgroundImage = new StyleBackground(payload.icon);
                _ghostIcon.RemoveFromClassList("is-empty");
            }
            else
            {
                _ghostIcon.style.backgroundImage = new StyleBackground(StyleKeyword.Null);
                _ghostIcon.AddToClassList("is-empty");
            }

            if (payload.fromBag)
            {
                _dropTitle.text = "СБРОС";
                _drop.style.display = DisplayStyle.Flex;
                _dropHint.text = payload.quantity > 1
                    ? "Отпустите: 1 шт.\nShift — весь стак"
                    : "Отпустите:\nна землю";
            }
            else if (payload.fromEquip)
            {
                // T-CN-UNEQUIP01: правая зона для надетого предмета — отмена, а не снятие.
                _dropTitle.text = "ОТМЕНА";
                _drop.style.display = DisplayStyle.Flex;
                _dropHint.text = "Отпустите здесь,\nчтобы оставить надетым";
            }

            Move(point);
        }

        internal void Move(Vector2 point)
        {
            if (_layer == null || _payload == null || _layer.panel == null) return;

            Vector2 local = _layer.WorldToLocal(point);
            float width = _layer.contentRect.width;
            float height = _layer.contentRect.height;

            _ghost.style.translate = new Translate(
                Mathf.Clamp(local.x + 16f, 0f, Mathf.Max(0f, width - 250f)),
                Mathf.Clamp(local.y + 14f, 0f, Mathf.Max(0f, height - 46f)),
                0f);

            bool inGroundZone = width > 0f && local.x >= width * (1f - GroundZoneWidth);
            _groundHot = inGroundZone && (_payload.fromBag || _payload.fromEquip);
            if (_groundHot != _groundFill)
            {
                _groundFill = _groundHot;
                CnStyle.Fill(_drop, _groundHot ? DropHotTint : DropIdleTint, _groundHot ? 0.64f : 0.44f);
            }
            _drop.EnableInClassList("is-hot", _groundHot);
            _ghost.EnableInClassList("is-ground", _groundHot);

            // Надетый предмет не ищет зон приёма: снятие срабатывает при сбросе в любом месте,
            // кроме правой зоны сброса, поэтому подсвечивать нечего.
            if (_payload.fromEquip)
            {
                ClearHot();
                return;
            }

            if (_groundHot)
            {
                ClearHot();
                return;
            }

            var hit = _layer.panel.Pick(point);
            var target = FindTarget(hit, point);
            if (ReferenceEquals(target, _hotTarget)) return;

            ClearHot();
            if (target == null || !target.AcceptsPayload(_payload)) return;

            _hotTarget = target;
            var el = target.Element;
            if (el == null) return;

            // Цель может лежать под scrim попапа: тогда её собственная подсветка не видна, и зону
            // показывает отдельная рамка слоя драга — на тех же worldBound, что и слот.
            bool covered = hit == null || (hit != el && !el.Contains(hit));
            bool canDrop = target.CanAcceptPayload(_payload);

            // T-CN-EQUIP04: у цели своя подсветка (станция персонажа раскрывает конкретный слот).
            if (target.OnHot != null)
            {
                target.OnHot(_payload, canDrop);
                if (covered) ShowCover(el, canDrop);
                else HideCover();
                if (!canDrop) _ghost?.AddToClassList("is-blocked");
                return;
            }

            if (covered) ShowCover(el, canDrop);
            else HideCover();

            _hotBackground = el.style.backgroundColor;
            _hotBackgroundSaved = true;
            el.AddToClassList("cn-drop-ready");
            if (canDrop)
            {
                el.AddToClassList("cn-drop-ok");
                CnStyle.Fill(el, CnStyle.Brass, 0.16f);
                _ghost.RemoveFromClassList("is-blocked");
            }
            else
            {
                el.AddToClassList("cn-drop-blocked");
                CnStyle.Fill(el, CnStyle.DangerLine, 0.12f);
                _ghost.AddToClassList("is-blocked");
            }
        }

        internal void End(Vector2 point, bool all)
        {
            if (_payload == null)
            {
                FinishVisuals();
                return;
            }

            var payload = _payload;
            bool inDropZone = IsGroundZone(point);
            bool ground = payload.fromBag && inDropZone;
            CnActionResult result = default;
            bool acted = false;

            if (ground)
            {
                result = DropToGround(payload, all);
                acted = true;
            }
            else if (payload.fromEquip)
            {
                // T-CN-UNEQUIP01: надетый предмет снимается при сбросе в любом месте, кроме правой зоны сброса.
                if (!inDropZone)
                {
                    result = UnequipSlot(payload);
                    acted = true;
                }
            }
            else
            {
                var target = FindTarget(_layer?.panel?.Pick(point), point);
                if (target != null && target.AcceptsPayload(payload))
                {
                    result = target.Drop != null
                        ? target.Drop(payload, all)
                        : CnActionResult.Fail("зона приёма не настроена");
                    acted = true;
                }
            }

            FinishVisuals();
            if (acted && !string.IsNullOrEmpty(result.message)) Report?.Invoke(result);
        }

        public void Cancel()
        {
            CancelPendingTap();
            if (_payload == null && _source == null) return;
            FinishVisuals();
        }

        public void Dispose()
        {
            Cancel();
            if (_layer != null)
            {
                _layer.RemoveFromHierarchy();
                _layer = null;
            }
        }

        private CnActionResult DropToGround(CnDragPayload payload, bool all)
        {
            if (payload == null) return CnActionResult.Fail("нечего выбрасывать");
            if (!payload.fromBag)
                return CnActionResult.Fail("из трюма на землю не выбросить: сначала распакуйте в багаж");
            if (payload.slotIndex < 0) return CnActionResult.Fail("у предмета нет слота в багаже");

            int qty = all ? Mathf.Max(1, payload.quantity) : 1;
            return _actions.DropToGround(payload.slotIndex, qty, payload.displayName);
        }

        private bool IsGroundPoint(Vector2 point)
        {
            if (_layer == null || _payload == null || !_payload.fromBag) return false;
            return IsGroundZone(point);
        }

        private bool IsGroundZone(Vector2 point)
        {
            if (_layer == null) return false;
            float width = _layer.contentRect.width;
            if (width <= 0f) return false;
            return _layer.WorldToLocal(point).x >= width * (1f - GroundZoneWidth);
        }

        private CnDropTarget FindTarget(VisualElement hit, Vector2 point)
        {
            var picked = hit;
            while (hit != null && hit != _layer)
            {
                if (_targets.TryGetValue(hit, out var target)) return target;
                hit = hit.parent;
            }

            // Сквозь окно попапа не бросаем: цель под его содержимым — не то, куда метит игрок.
            // Прозрачен только затемняющий слой.
            if (picked != null && !IsScrim(picked)) return null;

            // Цель может быть закрыта попапом (например, слот персонажа — затемнением окна багажа).
            // Тогда ищем по геометрии: капля попадает в слот, даже если сверху лежит затемнение.
            for (int i = _targetList.Count - 1; i >= 0; i--)
            {
                var target = _targetList[i];
                var element = target.Element;
                // Отсоединённые цели (панель пересобрала бирку) чистим здесь же: во время драга
                // все живые цели уже в панели, поэтому panel == null — это именно мусор.
                if (element == null || element.panel == null)
                {
                    _targetList.RemoveAt(i);
                    continue;
                }
                if (!target.AllowCovered) continue;
                if (element.resolvedStyle.display == DisplayStyle.None) continue;
                if (!element.worldBound.Contains(point)) continue;
                if (!target.AcceptsPayload(_payload)) continue;
                return target;
            }
            return null;
        }

        private bool IsScrim(VisualElement element)
        {
            for (var ve = element; ve != null && ve != _layer; ve = ve.parent)
                if (ve.ClassListContains("cn-pop__scrim")) return true;
            return false;
        }

        private void ClearHot()
        {
            HideCover();
            var target = _hotTarget;
            _hotTarget = null;
            var el = target?.Element;
            target?.OnLeave?.Invoke();
            el?.RemoveFromClassList("cn-drop-ready");
            el?.RemoveFromClassList("cn-drop-ok");
            el?.RemoveFromClassList("cn-drop-blocked");
            if (el != null && _hotBackgroundSaved) el.style.backgroundColor = _hotBackground;
            _hotBackgroundSaved = false;
            _ghost?.RemoveFromClassList("is-blocked");
        }

        private void FinishVisuals()
        {
            _source?.RemoveFromClassList("cn-drag-source");
            _source = null;
            _payload = null;
            _groundHot = false;
            _groundFill = false;

            ClearHot();
            HideCover();

            if (_ghost != null)
            {
                _ghost.style.display = DisplayStyle.None;
                _ghost.RemoveFromClassList("is-ground");
                _ghost.RemoveFromClassList("is-blocked");
            }

            if (_drop != null)
            {
                _drop.style.display = DisplayStyle.None;
                _drop.RemoveFromClassList("is-hot");
                CnStyle.Fill(_drop, DropIdleTint, 0.44f);
            }
        }

        private void ShowCover(VisualElement element, bool ok)
        {
            if (_cover == null || _layer == null) return;
            var bounds = element.worldBound;
            var at = _layer.WorldToLocal(bounds.min);
            _cover.style.left = at.x;
            _cover.style.top = at.y;
            _cover.style.width = bounds.width;
            _cover.style.height = bounds.height;
            _cover.style.display = DisplayStyle.Flex;
            CnStyle.Fill(_cover, ok ? CnStyle.Brass : CnStyle.DangerLine, ok ? 0.22f : 0.18f);
        }

        private void HideCover()
        {
            if (_cover != null) _cover.style.display = DisplayStyle.None;
        }

        /// <summary>Манипулятор источника: захват указателя, порог 6 px, Alt+ЛКМ — быстрый сброс.</summary>
        private sealed class CnItemDragManipulator : PointerManipulator
        {
            private readonly CnItemDrag _drag;
            private readonly CnDragPayload _payload;
            private readonly Action _tap;
            private readonly Action<bool> _quickDrop;
            private readonly Action _doubleTap;
            private readonly Action _rightTap;
            private int _pointer = -1;
            private Vector2 _down;
            private bool _started;

            public CnItemDragManipulator(CnItemDrag drag, CnDragPayload payload, Action tap, Action<bool> quickDrop,
                Action doubleTap, Action rightTap)
            {
                _drag = drag;
                _payload = payload;
                _tap = tap;
                _quickDrop = quickDrop;
                _doubleTap = doubleTap;
                _rightTap = rightTap;
            }

            protected override void RegisterCallbacksOnTarget()
            {
                target.RegisterCallback<PointerDownEvent>(Down);
                target.RegisterCallback<PointerMoveEvent>(Move);
                target.RegisterCallback<PointerUpEvent>(Up);
                target.RegisterCallback<PointerCancelEvent>(Cancel);
                target.RegisterCallback<PointerCaptureOutEvent>(Lost);
                target.RegisterCallback<DetachFromPanelEvent>(Detach);
                target.RegisterCallback<ClickEvent>(Consume);
            }

            protected override void UnregisterCallbacksFromTarget()
            {
                Finish();
                target.UnregisterCallback<PointerDownEvent>(Down);
                target.UnregisterCallback<PointerMoveEvent>(Move);
                target.UnregisterCallback<PointerUpEvent>(Up);
                target.UnregisterCallback<PointerCancelEvent>(Cancel);
                target.UnregisterCallback<PointerCaptureOutEvent>(Lost);
                target.UnregisterCallback<DetachFromPanelEvent>(Detach);
                target.UnregisterCallback<ClickEvent>(Consume);
            }

            private static void Consume(ClickEvent evt) => evt.StopPropagation();

            private void Down(PointerDownEvent evt)
            {
                if (_pointer >= 0) return;

                // ПКМ: снятие надетого предмета (T-CN-UNEQUIP01), без захвата указателя и без драга.
                if (evt.button == 1)
                {
                    if (_rightTap == null) return;
                    evt.StopPropagation();
                    _drag.CancelPendingTap();
                    _rightTap();
                    return;
                }

                if (evt.button != 0 || !evt.isPrimary || _pointer >= 0) return;
                // Новое нажатие отменяет отложенный одиночный клик (второй клик пары — двойной).
                _drag.CancelPendingTap();
                if (IsControlTarget(evt.target as VisualElement)) return;

                if (evt.altKey)
                {
                    if (_quickDrop == null) return;
                    evt.StopPropagation();
                    _quickDrop(evt.shiftKey);
                    return;
                }

                // Shift/Ctrl — жесты деления стека, их обрабатывает строка багажа.
                if (evt.shiftKey || evt.ctrlKey || evt.commandKey) return;

                _pointer = evt.pointerId;
                _down = evt.position;
                _started = false;
                target.CapturePointer(_pointer);
                evt.StopPropagation();
            }

            private void Move(PointerMoveEvent evt)
            {
                if (evt.pointerId != _pointer) return;
                evt.StopPropagation();

                Vector2 point = evt.position;
                if (!_started)
                {
                    if ((point - _down).sqrMagnitude < CnItemDrag.DragThreshold * CnItemDrag.DragThreshold) return;
                    _started = true;
                    _drag.Begin(target, _payload, point);
                }

                _drag.Move(point);
            }

            private void Up(PointerUpEvent evt)
            {
                if (evt.pointerId != _pointer || evt.button != 0) return;
                evt.StopPropagation();

                Vector2 point = evt.position;
                bool started = _started;
                if (started) _drag.End(point, evt.shiftKey);
                else if ((point - _down).sqrMagnitude < CnItemDrag.DragThreshold * CnItemDrag.DragThreshold && IsInside(point))
                {
                    if (evt.clickCount >= 2 && _doubleTap != null) _doubleTap();
                    else if (_doubleTap != null && _tap != null) _drag.DeferTap(_tap);
                    else _tap?.Invoke();
                }

                Finish();
            }

            private void Cancel(PointerCancelEvent evt)
            {
                if (evt.pointerId == _pointer) Finish();
            }

            private void Lost(PointerCaptureOutEvent evt)
            {
                if (evt.pointerId == _pointer) Finish();
            }

            private void Detach(DetachFromPanelEvent evt) => Finish();

            private bool IsInside(Vector2 point)
            {
                var picked = target.panel?.Pick(point);
                return picked != null && (picked == target || target.Contains(picked));
            }

            private bool IsControlTarget(VisualElement element)
            {
                for (var ve = element; ve != null && ve != target; ve = ve.parent)
                {
                    if (ve is Button) return true;
                    if (ve.ClassListContains("cn-control") || ve.ClassListContains("cn-bgp__act")) return true;
                }
                return false;
            }

            private void Finish()
            {
                if (_pointer < 0) return;
                int pointer = _pointer;
                bool wasDragging = _started;
                _pointer = -1;
                _started = false;
                if (wasDragging) _drag.Cancel();
                if (target.HasPointerCapture(pointer)) target.ReleasePointer(pointer);
            }
        }
    }
}
