using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    internal sealed class CnPressureRibbon : VisualElement
    {
        private readonly CnMotion _motion;
        private float _bearing = .72f;
        private float _remaining;
        private float _drawn;

        public CnPressureRibbon(VisualElement header, CnMotion motion)
        {
            _motion = motion;
            pickingMode = PickingMode.Ignore;
            AddToClassList("cn-pressure-ribbon");
            generateVisualContent += Paint;
            header.Insert(0, this);
            header.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (_motion.Reduced || contentRect.width <= 1f) return;
                _bearing = Mathf.Clamp01(this.WorldToLocal(evt.position).x / contentRect.width);
                Pulse();
            });
        }

        public void Pulse()
        {
            _remaining = _motion.Reduced ? 0f : .52f;
            MarkDirtyRepaint();
        }

        public void Tick(float delta)
        {
            if (_remaining <= 0f) return;
            _remaining = _motion.Reduced ? 0f : Mathf.Max(0f, _remaining - delta);
            _drawn += delta;
            if (_drawn < .033f && _remaining > 0f) return;
            _drawn = 0f;
            MarkDirtyRepaint();
        }

        private void Paint(MeshGenerationContext context)
        {
            var size = contentRect.size;
            if (!(size.x > 2f && size.y > 2f)) return;
            var painter = context.painter2D;
            float pulse = _remaining / .52f;
            for (int band = 0; band < 8; band++)
            {
                painter.lineWidth = band == 4 ? 1.6f : 1f;
                painter.strokeColor = band == 4 ? new Color32(223, 184, 124, 104) : new Color32(97, 202, 186, 66);
                painter.BeginPath();
                for (int sample = 0; sample <= 56; sample++)
                {
                    float along = sample / 56f;
                    float wave = Mathf.Sin(along * 8f + band * .13f) * .14f + Mathf.Cos(along * 15f - band * .09f) * .06f;
                    float wake = Mathf.Max(0f, 1f - Mathf.Abs(along - _bearing) * 4f);
                    var point = new Vector2(along * size.x, size.y * (.28f + band * .067f + wave - pulse * wake * wake * .24f));
                    if (sample == 0) painter.MoveTo(point); else painter.LineTo(point);
                }
                painter.Stroke();
            }
        }
    }
}
