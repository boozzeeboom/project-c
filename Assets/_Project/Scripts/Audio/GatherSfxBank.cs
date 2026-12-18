// =====================================================================================
// GatherSfxBank.cs — банк звуков добычи (T-MINE-REV01, аудио)
// =====================================================================================
// Назначение: рантайм-группировка one-shot клипов добычи по материалу.
// Клипы ищутся по именам в Resources/Audio/Gather — без GUID-ссылок,
// поэтому контент может жить в отдельном VCS (Lore), а код — в Git.
// Генерируется/обновляется меню ProjectC/Audio/Gather/Build Procedural Hit SFX.
// =====================================================================================

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>Материал узла — определяет набор звуков удара.</summary>
    public enum GatherSfxKind : byte
    {
        OreHeavy = 0,   // железо/тяжёлая руда — глухой металлический удар
        OreBright = 1,  // медь — звонкий металл
        Wood = 2,       // топор по дереву
        Crystal = 3,    // молоток по кристаллу — высокий звон
        Antigrav = 4,   // антигравий — низкий гул + электрический свист
    }

    [Serializable]
    public sealed class GatherSfxBank
    {
        public AudioClip[] oreHeavyHits = Array.Empty<AudioClip>();
        public AudioClip[] oreBrightHits = Array.Empty<AudioClip>();
        public AudioClip[] woodHits = Array.Empty<AudioClip>();
        public AudioClip[] crystalHits = Array.Empty<AudioClip>();
        public AudioClip[] antigravHits = Array.Empty<AudioClip>();
        // T-VOX32d: отдельные звуки разрушения блока в конце добычи (негромкая осыпь, не удар).
        public AudioClip[] oreHeavyBreaks = Array.Empty<AudioClip>();
        public AudioClip[] oreBrightBreaks = Array.Empty<AudioClip>();
        public AudioClip[] woodBreaks = Array.Empty<AudioClip>();
        public AudioClip[] crystalBreaks = Array.Empty<AudioClip>();
        public AudioClip[] antigravBreaks = Array.Empty<AudioClip>();
        public AudioClip[] completeClips = Array.Empty<AudioClip>();
        public AudioClip[] depletedClips = Array.Empty<AudioClip>();
        public AudioClip[] deniedClips = Array.Empty<AudioClip>();

        public const string ResourceFolder = "Audio/Gather";

        /// <summary>Собрать группы из Resources/Audio/Gather по префиксам имён.</summary>
        public static GatherSfxBank LoadFromResources()
        {
            var all = Resources.LoadAll<AudioClip>(ResourceFolder);
            var bank = new GatherSfxBank
            {
                oreHeavyHits = Filter(all, "Gather_OreHeavy_Hit_"),
                oreBrightHits = Filter(all, "Gather_OreBright_Hit_"),
                woodHits = Filter(all, "Gather_Wood_Chop_"),
                crystalHits = Filter(all, "Gather_Crystal_Hit_"),
                antigravHits = Filter(all, "Gather_Antigrav_Hit_"),
                oreHeavyBreaks = Filter(all, "Gather_Break_OreHeavy_"),
                oreBrightBreaks = Filter(all, "Gather_Break_OreBright_"),
                woodBreaks = Filter(all, "Gather_Break_Wood_"),
                crystalBreaks = Filter(all, "Gather_Break_Crystal_"),
                antigravBreaks = Filter(all, "Gather_Break_Antigrav_"),
                completeClips = Filter(all, "Gather_Complete_"),
                depletedClips = Filter(all, "Gather_Depleted_"),
                deniedClips = Filter(all, "Gather_Denied_"),
            };
            return bank;
        }

        public bool IsEmpty => oreHeavyHits.Length == 0 && oreBrightHits.Length == 0 &&
                               woodHits.Length == 0 && crystalHits.Length == 0 && antigravHits.Length == 0;

        private static AudioClip[] Filter(AudioClip[] all, string prefix)
        {
            var result = new List<AudioClip>(8);
            for (int i = 0; i < all.Length; i++)
            {
                var clip = all[i];
                if (clip != null && clip.name.StartsWith(prefix, StringComparison.Ordinal))
                    result.Add(clip);
            }
            result.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return result.ToArray();
        }

        public AudioClip[] GetHits(GatherSfxKind kind)
        {
            switch (kind)
            {
                case GatherSfxKind.OreBright: return oreBrightHits;
                case GatherSfxKind.Wood: return woodHits;
                case GatherSfxKind.Crystal: return crystalHits;
                case GatherSfxKind.Antigrav: return antigravHits;
                default: return oreHeavyHits;
            }
        }

        public AudioClip[] GetBreaks(GatherSfxKind kind)
        {
            switch (kind)
            {
                case GatherSfxKind.OreBright: return oreBrightBreaks;
                case GatherSfxKind.Wood: return woodBreaks;
                case GatherSfxKind.Crystal: return crystalBreaks;
                case GatherSfxKind.Antigrav: return antigravBreaks;
                default: return oreHeavyBreaks;
            }
        }
    }
}
