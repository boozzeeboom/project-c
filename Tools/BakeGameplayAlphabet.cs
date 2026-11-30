using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;

public static class BakeGameplayAlphabet
{
    public static string Execute()
    {
        const string path = "Assets/_Project/Resources/UI/GameplayAlphabet.asset";
        if (EditorApplication.isPlayingOrWillChangePlaymode || AssetDatabase.LoadMainAssetAtPath(path) != null)
            return "Not created: in Play Mode or asset already exists.";
        const string sourcePath = "Assets/TextMesh Pro/Fonts/LiberationSans.ttf";
        var source = AssetDatabase.LoadAssetAtPath<Font>(sourcePath);
        if (!source) throw new InvalidOperationException("Missing font: " + sourcePath);
        var atlas = FontAsset.CreateFontAsset(source, 48, 4, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
        var glyphs = new SortedSet<uint>();
        foreach (int scalar in Enumerable.Range(32, 95).Concat(Enumerable.Range(160, 224))
            .Concat(Enumerable.Range(0x400, 96)).Concat("‐‑–—‘’“”„•…‰‹›€₽№←↑→↓−".Select(ch => (int)ch)))
            glyphs.Add((uint)scalar);
        atlas.getFontFeatures = false;
        atlas.TryAddCharacters(glyphs.ToArray(), out uint[] missing, false);
        foreach (char required in "AZaz09éßАяЁё—→№")
            if (!atlas.characterLookupTable.ContainsKey(required)) throw new InvalidOperationException("Missing: " + required);
        var textures = atlas.atlasTextures;
        if (atlas.glyphTable.Any(glyph => glyph.atlasIndex < 0 || glyph.atlasIndex >= textures.Length || !textures[glyph.atlasIndex]))
            throw new InvalidOperationException("Glyph refers to a missing texture.");
        atlas.fallbackFontAssetTable = new List<FontAsset>();
        var settings = new SerializedObject(atlas);
        settings.FindProperty("m_ClearDynamicDataOnBuild").boolValue = false;
        settings.ApplyModifiedPropertiesWithoutUndo();
        atlas.name = "GameplayAlphabet";
        atlas.material.name = "GameplayAlphabet Material";
        atlas.hideFlags = atlas.material.hideFlags = HideFlags.None;
        AssetDatabase.CreateAsset(atlas, path);
        for (int index = 0; index < textures.Length; index++)
        {
            if (!textures[index]) continue;
            textures[index].name = "GameplayAlphabet SDF " + index;
            textures[index].hideFlags = HideFlags.None;
            AssetDatabase.AddObjectToAsset(textures[index], atlas);
        }
        AssetDatabase.AddObjectToAsset(atlas.material, atlas);
        EditorUtility.SetDirty(atlas);
        AssetDatabase.SaveAssetIfDirty(atlas);
        return path + ": " + atlas.characterTable.Count + " character entries, pages=" + textures.Count(texture => texture) + "; missing optional=" + (missing?.Length ?? 0);
    }
}
