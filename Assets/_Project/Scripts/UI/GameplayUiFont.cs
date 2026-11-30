using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using FontAsset = UnityEngine.TextCore.Text.FontAsset;
using UnityEngine.UIElements;

namespace ProjectC.UI
{
    internal static class GameplayUiFont
    {
        private static FontAsset _shared;
        private static bool _hasEmoji;

        internal static void Apply(VisualElement element)
        {
            if (!_shared)
            {
                var baked = Resources.Load<FontAsset>("UI/GameplayAlphabet");
                if (!baked) return;
                _shared = Object.Instantiate(baked);
                _shared.fallbackFontAssetTable = new List<FontAsset>();
                var emoji = FontAsset.CreateFontAsset("Segoe UI Emoji", "Regular", 48, 0, GlyphRenderMode.COLOR);
                _hasEmoji = emoji != null;
                AddFallback(emoji);
                AddFallback(FontAsset.CreateFontAsset("Segoe UI Symbol", "Regular", 48, 4, GlyphRenderMode.SDFAA));
            }
            element.style.unityFontDefinition = FontDefinition.FromSDFFont(_shared);
            if (_hasEmoji && element is TextElement text) text.emojiFallbackSupport = false;
        }

        private static void AddFallback(FontAsset font)
        {
            if (!font) return;
            font.getFontFeatures = false;
            _shared.fallbackFontAssetTable.Add(font);
        }

        internal static void ApplyTree(VisualElement root)
        {
            Apply(root);
            root.Query<TextElement>().ForEach(Apply);
        }

        internal static void SetText(TextElement element, string text)
        {
            if (element.text != text) element.text = text;
        }
    }
}
