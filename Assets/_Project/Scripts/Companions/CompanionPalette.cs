using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP02: перекраска общего набора материалов компаньона через
    /// MaterialPropertyBlock. Позволяет держать 5 общих материалов на все
    /// 20 моделей, но давать каждому компаньону свою палитру.
    /// </summary>
    public class CompanionPalette : MonoBehaviour
    {
        [SerializeField] private Color _hullColor = new Color(0.62f, 0.66f, 0.72f, 1f);
        [SerializeField] private Color _accentColor = new Color(0.95f, 0.42f, 0.08f, 1f);
        [SerializeField] private Color _glowColor = new Color(0.25f, 1.35f, 2.4f, 1f);
        [Range(0f, 8f)] [SerializeField] private float _glowIntensity = 2.4f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public Color HullColor => _hullColor;
        public Color AccentColor => _accentColor;
        public Color GlowColor => _glowColor;

        public void SetColors(Color hull, Color accent, Color glow)
        {
            _hullColor = hull;
            _accentColor = accent;
            _glowColor = glow;
            Apply();
        }

        /// <summary>
        /// T-COMP03: уникальный окрас/масштаб скрафченного компаньона.
        /// hueShiftDeg — сдвиг оттенка корпуса, accentHueShiftDeg — акцента,
        /// glowMult — множитель свечения, scale — множитель размера визуала.
        /// </summary>
        public void ApplyVariation(int hueShiftDeg, int accentHueShiftDeg, float glowMult, float scale, int paintVariant)
        {
            float hue = hueShiftDeg / 360f;
            _hullColor = ShiftHsv(_hullColor, hue, paintVariant);
            _accentColor = ShiftHsv(_accentColor, accentHueShiftDeg / 360f, paintVariant + 3);
            _glowColor = ShiftHsv(_glowColor, hue * 0.6f, paintVariant + 5);
            _glowIntensity = Mathf.Clamp(_glowIntensity * Mathf.Max(0.2f, glowMult), 0.2f, 8f);

            if (scale > 0.01f && transform.childCount > 0)
            {
                Transform visual = transform.GetChild(0);
                if (visual != null && visual.name.StartsWith("Visual"))
                    visual.localScale = Vector3.one * scale;
            }
            Apply();
        }

        private static Color ShiftHsv(Color c, float hueShift, int variant)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            h = Mathf.Repeat(h + hueShift, 1f);
            // Лёгкая вариация насыщенности/яркости по «палитре материала».
            float sv = ((variant % 4) - 1.5f) * 0.035f;
            s = Mathf.Clamp01(s + sv);
            v = Mathf.Clamp01(v + sv * 0.6f);
            return Color.HSVToRGB(h, s, v);
        }

        private void Awake()
        {
            Apply();
        }

        public void Apply()
        {
            var renderers = GetComponentsInChildren<Renderer>(true);
            var mpb = new MaterialPropertyBlock();
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                Material mat = r.sharedMaterial;
                if (mat == null) continue;

                string n = mat.name;
                bool eye = n.IndexOf("Eye", System.StringComparison.OrdinalIgnoreCase) >= 0;
                bool hull = n.IndexOf("Hull", System.StringComparison.OrdinalIgnoreCase) >= 0;
                bool accent = n.IndexOf("Accent", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!eye && !hull && !accent) continue;

                r.GetPropertyBlock(mpb);
                if (eye)
                {
                    if (mat.HasProperty(EmissionColorId))
                        mpb.SetColor(EmissionColorId, _glowColor * _glowIntensity);
                    if (mat.HasProperty(BaseColorId))
                        mpb.SetColor(BaseColorId, _glowColor * 0.15f);
                }
                else
                {
                    Color c = hull ? _hullColor : _accentColor;
                    if (mat.HasProperty(BaseColorId)) mpb.SetColor(BaseColorId, c);
                    if (mat.HasProperty(ColorId)) mpb.SetColor(ColorId, c);
                }
                r.SetPropertyBlock(mpb);
            }
        }
    }
}
