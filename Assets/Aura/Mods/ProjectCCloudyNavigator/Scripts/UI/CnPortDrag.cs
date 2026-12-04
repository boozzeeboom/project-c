using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    internal sealed class CnPortDrag : PointerManipulator
    {
        private readonly VisualElement _surface;
        private readonly IReadOnlyList<VisualElement> _ports;
        private readonly string _caption;
        private readonly Action<VisualElement> _drop;
        private readonly Action _tap;
        private readonly Func<VisualElement, VisualElement> _resolve;
        private int _pointer = -1;
        private Vector2 _down;
        private Label _ghost;
        private VisualElement _hot;

        public CnPortDrag(VisualElement surface, IReadOnlyList<VisualElement> ports, string caption,
            Action<VisualElement> drop, Action tap = null, Func<VisualElement, VisualElement> resolve = null)
        {
            _surface = surface;
            _ports = ports;
            _caption = caption;
            _drop = drop;
            _tap = tap;
            _resolve = resolve;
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
            if (evt.button != 0 || !evt.isPrimary || _pointer >= 0 || _surface.ClassListContains("cn-port-busy")) return;
            _down = evt.position;
            _pointer = evt.pointerId;
            _surface.AddToClassList("cn-port-busy");
            target.CapturePointer(_pointer);
            evt.StopPropagation();
        }

        private void Move(PointerMoveEvent evt)
        {
            if (evt.pointerId != _pointer) return;
            evt.StopPropagation();
            Vector2 point = evt.position;
            if (_ghost == null)
            {
                if ((point - _down).sqrMagnitude < 36f) return;
                _ghost = CnStyle.Label(_caption, "cn-port-ghost");
                _ghost.enableRichText = false;
                _ghost.pickingMode = PickingMode.Ignore;
                _ghost.usageHints = UsageHints.DynamicTransform;
                _surface.Add(_ghost);
                target.AddToClassList("cn-port-source");
                foreach (var port in _ports) port.AddToClassList("cn-port-ready");
            }
            var at = _surface.WorldToLocal(point);
            float width = _surface.contentRect.width;
            float height = _surface.contentRect.height;
            _ghost.style.translate = new Translate(Mathf.Clamp(at.x + 13f, 0f, Mathf.Max(0f, width - 170f)),
                Mathf.Clamp(at.y + 12f, 0f, Mathf.Max(0f, height - 30f)), 0f);
            var hot = Hit(point);
            if (_hot == hot) return;
            _hot?.RemoveFromClassList("cn-port-hot");
            _hot = hot;
            _hot?.AddToClassList("cn-port-hot");
            _ghost.EnableInClassList("cn-port-hot", hot != null);
        }

        private VisualElement Hit(Vector2 point)
        {
            var hit = target.panel?.Pick(point);
            if (hit == null) return null;
            foreach (var port in _ports)
                if (port.enabledInHierarchy && (port == hit || port.Contains(hit))) return _resolve == null ? port : _resolve(hit);
            return null;
        }

        private void Up(PointerUpEvent evt)
        {
            if (evt.pointerId != _pointer || evt.button != 0) return;
            evt.StopPropagation();
            Vector2 point = evt.position;
            var picked = target.panel?.Pick(point);
            bool tap = _ghost == null && (point - _down).sqrMagnitude < 36f && picked != null && (picked == target || target.Contains(picked));
            var hit = _ghost == null ? null : Hit(point);
            Finish();
            if (hit != null) _drop(hit);
            else if (tap) _tap?.Invoke();
        }

        private void Cancel(PointerCancelEvent evt) { if (evt.pointerId == _pointer) Finish(); }
        private void Lost(PointerCaptureOutEvent evt) { if (evt.pointerId == _pointer) Finish(); }
        private void Detach(DetachFromPanelEvent evt) => Finish();

        private void Finish()
        {
            if (_pointer < 0) return;
            int pointer = _pointer;
            _pointer = -1;
            _surface.RemoveFromClassList("cn-port-busy");
            _hot?.RemoveFromClassList("cn-port-hot");
            _hot = null;
            if (_ghost != null)
            {
                foreach (var port in _ports) port.RemoveFromClassList("cn-port-ready");
                _ghost.RemoveFromHierarchy();
                _ghost = null;
                target.RemoveFromClassList("cn-port-source");
            }
            if (target.HasPointerCapture(pointer)) target.ReleasePointer(pointer);
        }
    }
}
