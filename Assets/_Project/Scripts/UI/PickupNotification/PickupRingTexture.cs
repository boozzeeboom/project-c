using UnityEngine;

namespace ProjectC.UI.PickupNotification
{
    /// <summary>
    /// T-UI23: процедурная текстура кружка уведомления — тёмный диск, дорожка кольца
    /// и дуговая заливка с градиентом (зелёный при получении, красный при списании).
    /// Проход по заполнению рисуется по часовой стрелке от 12 часов.
    /// </summary>
    internal sealed class PickupRingTexture
    {
        public const int Size = 72;

        // Геометрия в пикселях текстуры (центр 35.5, внешний радиус 30).
        private const float OuterRadius = 30.0f;
        private const float RingWidth = 5.5f;
        private const float InnerRadius = OuterRadius - RingWidth;
        private const float DiscRadius = InnerRadius + 0.5f;
        private const float GlowWidth = 5.0f;
        private const float TwoPi = Mathf.PI * 2f;

        private static readonly Color32 DiscColor = new Color32(11, 24, 32, 238);
        private static readonly Color32 TrackColor = new Color32(58, 78, 98, 230);
        private static readonly Color GainStart = new Color32(38, 146, 94, 255);
        private static readonly Color GainEnd = new Color32(158, 247, 184, 255);
        private static readonly Color LossStart = new Color32(148, 40, 36, 255);
        private static readonly Color LossEnd = new Color32(255, 150, 122, 255);

        private static float[] _radius;
        private static float[] _angle;
        private static float[] _bandMask;
        private static float[] _glowMask;
        private static Color32[] _basePixels;
        private static int[] _activePixels;

        private readonly Texture2D _texture;
        private readonly Color32[] _pixels;
        private float _lastProgress = -1f;
        private bool _lastLoss;
        private bool _valid;

        public Texture2D Texture => _texture;

        public PickupRingTexture()
        {
            EnsureSharedTables();
            _pixels = new Color32[Size * Size];
            _texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false, false)
            {
                name = "PickupNotificationRing",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            Redraw(0f, false, true);
        }

        public void Redraw(float progress, bool loss, bool force = false)
        {
            progress = Mathf.Clamp01(progress);
            if (!force && _valid && loss == _lastLoss && Mathf.Abs(progress - _lastProgress) < 0.0015f)
                return;

            _valid = true;
            _lastProgress = progress;
            _lastLoss = loss;

            System.Array.Copy(_basePixels, _pixels, _pixels.Length);

            if (progress > 0.0005f)
            {
                Color colorFrom = loss ? LossStart : GainStart;
                Color colorTo = loss ? LossEnd : GainEnd;
                bool full = progress >= 0.9995f;

                for (int k = 0; k < _activePixels.Length; k++)
                {
                    int index = _activePixels[k];
                    float angle = _angle[index];

                    float edge;
                    if (full)
                    {
                        edge = 1f;
                    }
                    else
                    {
                        float arcDistance = (progress - angle) * TwoPi * _radius[index];
                        edge = Mathf.Clamp01(arcDistance / 1.4f + 0.5f);
                    }
                    if (edge <= 0f) continue;

                    float band = _bandMask[index];
                    Color32 pixel = _pixels[index];

                    if (band > 0f)
                    {
                        float t = Mathf.Clamp01(angle / progress);
                        Color fill = Color.LerpUnclamped(colorFrom, colorTo, t);
                        BlendOver(ref pixel, fill, edge * band);
                    }

                    float glow = _glowMask[index];
                    if (glow > 0f)
                    {
                        BlendOver(ref pixel, colorTo, glow * edge * 0.42f);
                    }

                    _pixels[index] = pixel;
                }
            }

            _texture.SetPixels32(_pixels);
            _texture.Apply(false, false);
        }

        public void Destroy()
        {
            if (_texture == null) return;
            if (Application.isPlaying) Object.Destroy(_texture);
            else Object.DestroyImmediate(_texture);
        }

        private static void EnsureSharedTables()
        {
            if (_basePixels != null) return;

            int count = Size * Size;
            _radius = new float[count];
            _angle = new float[count];
            _bandMask = new float[count];
            _glowMask = new float[count];
            _basePixels = new Color32[count];

            var active = new System.Collections.Generic.List<int>(count / 2);
            float center = (Size - 1) * 0.5f;
            float invTwoPi = 1f / TwoPi;

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int index = y * Size + x;
                    float dx = x - center;
                    float dy = y - center;
                    float radius = Mathf.Sqrt(dx * dx + dy * dy);

                    // 0 — верх (12 часов), далее по часовой стрелке.
                    float angle = Mathf.Atan2(dx, dy) * invTwoPi;
                    if (angle < 0f) angle += 1f;

                    float disc = Mathf.Clamp01(DiscRadius - radius + 0.5f);
                    float band = Mathf.Clamp01(radius - InnerRadius + 0.5f)
                                 * Mathf.Clamp01(OuterRadius - radius + 0.5f);
                    float glowT = Mathf.Clamp01(1f - (radius - OuterRadius) / GlowWidth);
                    float glow = radius >= OuterRadius - 0.5f ? glowT * glowT : 0f;

                    _radius[index] = radius;
                    _angle[index] = angle;
                    _bandMask[index] = band;
                    _glowMask[index] = glow;

                    Color32 pixel = new Color32(0, 0, 0, 0);
                    BlendOver(ref pixel, DiscColor, disc * (DiscColor.a / 255f));
                    BlendOver(ref pixel, TrackColor, band * (TrackColor.a / 255f));
                    _basePixels[index] = pixel;

                    if (band > 0f || glow > 0f) active.Add(index);
                }
            }

            _activePixels = active.ToArray();
        }

        private static void BlendOver(ref Color32 destination, Color source, float sourceAlpha)
        {
            if (sourceAlpha <= 0f) return;
            if (sourceAlpha > 1f) sourceAlpha = 1f;

            float dstAlpha = destination.a / 255f;
            float outAlpha = sourceAlpha + dstAlpha * (1f - sourceAlpha);
            if (outAlpha <= 0.0001f)
            {
                destination = new Color32(0, 0, 0, 0);
                return;
            }

            float dstFactor = dstAlpha * (1f - sourceAlpha);
            float invOut = 1f / outAlpha;
            float r = (source.r * 255f * sourceAlpha + destination.r * dstFactor) * invOut;
            float g = (source.g * 255f * sourceAlpha + destination.g * dstFactor) * invOut;
            float b = (source.b * 255f * sourceAlpha + destination.b * dstFactor) * invOut;

            destination = new Color32(
                (byte)Mathf.RoundToInt(Mathf.Clamp(r, 0f, 255f)),
                (byte)Mathf.RoundToInt(Mathf.Clamp(g, 0f, 255f)),
                (byte)Mathf.RoundToInt(Mathf.Clamp(b, 0f, 255f)),
                (byte)Mathf.RoundToInt(Mathf.Clamp(outAlpha * 255f, 0f, 255f)));
        }
    }
}
