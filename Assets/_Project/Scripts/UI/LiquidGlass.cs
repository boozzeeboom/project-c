// T-UI22 S2: «стекло» для standalone-окон в языке CN — запечённые рампы тени и
// внутренней кромки (тот же приём, что CnRamps/CnStyle.Halo* в Cloudy Navigator,
// но своя реализация без зависимости от Aura-модов как от API: в USS нет box-shadow
// и градиентов, единственный способ мягкой тени — текстура в backgroundImage + 9-slice).
//
// Применение: ApplyWindow(host) — внешняя тень + внутренняя ледяная кромка для окон
// с overflow:visible у хоста; ApplyInnerOnly(host) — только внутренняя кромка для
// окон с overflow:hidden (как Repair). Вызов идемпотентен (гард по классу ребёнка).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectC.UI
{
    /// <summary>Процедурное стеклянное оформление окон: тень хоста и внутренний ореол.</summary>
    public static class LiquidGlass
    {
        private const string ShadowClass = "liquid-glass-shadow";
        private const string InnerClass = "liquid-glass-inner";
        private const int Core = 8;

        private static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();

        /// <summary>Окно целиком: внешняя тень (34/20/48 по образцу CnPopup) + внутренняя кромка Ice .10.</summary>
        public static void ApplyWindow(VisualElement host)
        {
            ApplyShadow(host, 30, 20, 44, 0.5f);
            ApplyInner(host, 12, new Color32(152, 200, 225, 255), 0.10f);
        }

        /// <summary>Только внутренняя кромка (для хостов с overflow:hidden, напр. Repair).</summary>
        public static void ApplyInnerOnly(VisualElement host)
        {
            ApplyInner(host, 12, new Color32(152, 200, 225, 255), 0.10f);
        }

        /// <summary>Внешняя тень: абсолютный ребёнок, вылезает за хоста на полосы spread, 9-slice держит толщину.</summary>
        public static void ApplyShadow(VisualElement host, int spreadX, int top, int bottom, float alpha)
        {
            if (host == null || HasChildWithClass(host, ShadowClass)) return;

            var deco = new VisualElement { pickingMode = PickingMode.Ignore };
            deco.AddToClassList(ShadowClass);
            deco.style.position = Position.Absolute;
            deco.style.left = -spreadX;
            deco.style.top = -top;
            deco.style.right = -spreadX;
            deco.style.bottom = -bottom;
            deco.style.backgroundImage = new StyleBackground(Background.FromTexture2D(
                ShadowTexture(spreadX, top, spreadX, bottom, alpha)));
            deco.style.unitySliceLeft = spreadX;
            deco.style.unitySliceTop = top;
            deco.style.unitySliceRight = spreadX;
            deco.style.unitySliceBottom = bottom;
            deco.style.unitySliceType = SliceType.Sliced;
            host.Insert(0, deco);
        }

        /// <summary>Внутренняя кромка: альфа на границе хоста, гаснет внутрь на band px (9-slice ядро прозрачно).</summary>
        public static void ApplyInner(VisualElement host, int band, Color tint, float alpha)
        {
            if (host == null || HasChildWithClass(host, InnerClass)) return;

            int b = Mathf.Max(1, band);
            var deco = new VisualElement { pickingMode = PickingMode.Ignore };
            deco.AddToClassList(InnerClass);
            deco.style.position = Position.Absolute;
            deco.style.left = 0f;
            deco.style.top = 0f;
            deco.style.right = 0f;
            deco.style.bottom = 0f;
            deco.style.backgroundImage = new StyleBackground(Background.FromTexture2D(
                InnerTexture(b, tint, alpha)));
            deco.style.unitySliceLeft = b;
            deco.style.unitySliceTop = b;
            deco.style.unitySliceRight = b;
            deco.style.unitySliceBottom = b;
            deco.style.unitySliceType = SliceType.Sliced;
            host.Insert(0, deco);
        }

        private static bool HasChildWithClass(VisualElement host, string className)
        {
            for (int i = 0; i < host.childCount; i++)
                if (host[i].ClassListContains(className)) return true;
            return false;
        }

        private static Texture2D ShadowTexture(int left, int top, int right, int bottom, float alpha)
        {
            int l = Mathf.Max(1, left), t = Mathf.Max(1, top), r = Mathf.Max(1, right), b = Mathf.Max(1, bottom);
            string key = "sh:" + l + ":" + t + ":" + r + ":" + b + ":" + Mathf.RoundToInt(alpha * 255f);
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;

            int w = l + Core + r, h = t + Core + b;
            var pixels = new Color32[w * h];
            byte aMax = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool inX = x < l || x >= w - r;
                    bool inY = y < t || y >= h - b;
                    float fx = 1f, fy = 1f;
                    if (x < l) fx = x / (float)l; else if (x >= w - r) fx = (w - 1 - x) / (float)r;
                    if (y < t) fy = y / (float)t; else if (y >= h - b) fy = (h - 1 - y) / (float)b;

                    float f = 0f;
                    if (inX && inY) f = Mathf.Min(fx, fy);
                    else if (inX) f = fx;
                    else if (inY) f = fy;

                    pixels[y * w + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(f * aMax));
                }
            }
            return Store(key, w, h, pixels);
        }

        private static Texture2D InnerTexture(int band, Color tint, float alpha)
        {
            string key = "in:" + band + ":" + ColorKey(tint) + ":" + Mathf.RoundToInt(alpha * 255f);
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;

            int b = Mathf.Max(1, band);
            int w = b + Core + b, h = w;
            var pixels = new Color32[w * h];
            Color32 ink = tint;
            byte aMax = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float fx = 0f, fy = 0f;
                    if (x < b) fx = 1f - (x + 0.5f) / b; else if (x >= w - b) fx = (w - 0.5f - x) / b;
                    if (y < b) fy = 1f - (y + 0.5f) / b; else if (y >= h - b) fy = (h - 0.5f - y) / b;

                    float f = Mathf.Max(fx, fy);
                    ink.a = (byte)Mathf.RoundToInt(f * aMax);
                    pixels[y * w + x] = ink;
                }
            }
            return Store(key, w, h, pixels);
        }

        private static string ColorKey(Color c)
        {
            var c32 = (Color32)c;
            return c32.r + "." + c32.g + "." + c32.b;
        }

        private static Texture2D Store(string key, int w, int h, Color32[] pixels)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false)
            {
                name = "liquid-glass",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            Cache[key] = tex;
            return tex;
        }
    }
}
