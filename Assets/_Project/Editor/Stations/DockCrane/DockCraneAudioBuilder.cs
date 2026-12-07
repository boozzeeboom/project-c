// DockCraneAudioBuilder.cs (T-DOCKCRANE01) — процедурный звук докового крана.
// Пишет 5 бесшовных петель (дизель, лебёдка, гидравлика, пар, рельсы)
// и 6 one-shot клипов (гудок, тормоз, удар ящика, цепь, сброс пара, рында)
// в Resources/Audio/Machines/DockCrane.
// Меню: ProjectC/Stations/Dock Crane/1. Generate Procedural Audio.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Stations
{
    public static class DockCraneAudioBuilder
    {
        private const int SampleRate = 44100;
        private const string ClipsFolder = "Assets/_Project/Resources/Audio/Machines/DockCrane";

        private const string DieselLoop = "DockCrane_Diesel_Loop";
        private const string WinchLoop = "DockCrane_Winch_Loop";
        private const string HydraulicLoop = "DockCrane_Hydraulic_Loop";
        private const string SteamLoop = "DockCrane_Steam_Loop";
        private const string RailLoop = "DockCrane_Rail_Loop";
        private const string Horn = "DockCrane_Horn";
        private const string BrakeClank = "DockCrane_Brake_Clank";
        private const string CrateImpact = "DockCrane_Crate_Impact";
        private const string ChainRattle = "DockCrane_Chain_Rattle";
        private const string SteamRelease = "DockCrane_Steam_Release";
        private const string Bell = "DockCrane_Bell";

        [MenuItem("ProjectC/Stations/Dock Crane/1. Generate Procedural Audio", false, 330)]
        public static void GenerateMenu()
        {
            Debug.Log("[DockCraneAudio] " + GenerateAll());
        }

        [MenuItem("ProjectC/Stations/Dock Crane/2. Verify Audio", false, 331)]
        public static void VerifyMenu()
        {
            Debug.Log("[DockCraneAudio][Verify] " + Verify());
        }

        public static string GenerateAll()
        {
            EnsureFolder(ClipsFolder);

            WriteWav(DieselLoop, DieselLoopSamples(2101), 0.84f);
            WriteWav(WinchLoop, WinchLoopSamples(2201), 0.82f);
            WriteWav(HydraulicLoop, HydraulicLoopSamples(2301), 0.80f);
            WriteWav(SteamLoop, SteamLoopSamples(2401), 0.78f);
            WriteWav(RailLoop, RailLoopSamples(2501), 0.82f);
            WriteWav(Horn, HornSamples(2601), 0.86f);
            WriteWav(BrakeClank, BrakeClankSamples(2701), 0.84f);
            WriteWav(CrateImpact, CrateImpactSamples(2801), 0.86f);
            WriteWav(ChainRattle, ChainRattleSamples(2901), 0.82f);
            WriteWav(SteamRelease, SteamReleaseSamples(3001), 0.84f);
            WriteWav(Bell, BellSamples(3101), 0.80f);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ApplyImportSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            return "готово: 5 петель + 6 one-shot в " + ClipsFolder;
        }

        public static string Verify()
        {
            string[] names =
            {
                DieselLoop, WinchLoop, HydraulicLoop, SteamLoop, RailLoop,
                Horn, BrakeClank, CrateImpact, ChainRattle, SteamRelease, Bell,
            };
            var errors = new List<string>();
            foreach (string name in names)
            {
                string path = ClipsFolder + "/" + name + ".wav";
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) { errors.Add("нет клипа: " + path); continue; }
                if (clip.length < 0.25f)
                    errors.Add(name + ": слишком короткий (" + clip.length.ToString("F2") + "s)");
                if (clip.channels != 1)
                    errors.Add(name + ": не моно");
            }

            return errors.Count == 0
                ? "OK: 11/11 клипов на месте, моно."
                : "FAIL: " + string.Join("; ", errors);
        }

        private static void WriteWav(string name, float[] samples, float targetPeak)
        {
            Normalize(samples, targetPeak);
            string path = ClipsFolder + "/" + name + ".wav";
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ClipsFolder);

            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var writer = new BinaryWriter(stream))
            {
                int dataBytes = samples.Length * 2;
                writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + dataBytes);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(SampleRate);
                writer.Write(SampleRate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                writer.Write(dataBytes);

                for (int i = 0; i < samples.Length; i++)
                {
                    float value = Mathf.Clamp(samples[i], -1f, 1f);
                    writer.Write((short)Mathf.RoundToInt(value * 32767f));
                }
            }
        }

        private static void ApplyImportSettings()
        {
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { ClipsFolder });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) continue;
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;

                bool isLoop = path.EndsWith("_Loop.wav", StringComparison.OrdinalIgnoreCase);
                var settings = importer.defaultSampleSettings;
                settings.loadType = isLoop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = isLoop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.PCM;
                settings.quality = isLoop ? 0.72f : 1f;
                settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                settings.preloadAudioData = true;
                importer.defaultSampleSettings = settings;
                importer.forceToMono = true;
                importer.loadInBackground = isLoop;
                importer.SaveAndReimport();
            }
        }

        // ==========================================================
        // Loops
        // ==========================================================

        private static float[] DieselLoopSamples(int seed)
        {
            const float generated = 12.4f;
            float[] buffer = NewBuffer(generated);

            AddTone(buffer, 0f, 42f, 0.20f, 0f, 0.15f, tremoloHz: 3.4f, tremoloDepth: 0.62f);
            AddTone(buffer, 0f, 84f, 0.10f, 0f, 0.15f, tremoloHz: 3.4f, tremoloDepth: 0.52f);
            AddTone(buffer, 0f, 126f, 0.045f, 0f, 0.12f, tremoloHz: 3.4f, tremoloDepth: 0.30f);
            AddTone(buffer, 0f, 168f, 0.020f, 0f, 0.10f);
            AddNoiseBed(buffer, seed, 0.16f, 560f, 55f, 0.9f, 0.35f);
            AddNoiseBed(buffer, seed + 5, 0.06f, 2600f, 380f, 2.2f, 0.45f);

            var rng = new System.Random(seed);
            for (int i = 0; i < 26; i++)
            {
                float start = (float)rng.NextDouble() * (generated - 0.2f);
                AddMetalHit(buffer, start, 0.035f, 210f + (float)rng.NextDouble() * 160f, 15f);
            }
            return MakeSeamless(buffer, 1.3f);
        }

        private static float[] WinchLoopSamples(int seed)
        {
            const float generated = 11.4f;
            float[] buffer = NewBuffer(generated);

            AddTone(buffer, 0f, 96f, 0.12f, 0f, 0.2f, tremoloHz: 1.1f, tremoloDepth: 0.20f);
            AddTone(buffer, 0f, 192f, 0.07f, 0f, 0.2f);
            AddTone(buffer, 0f, 384f, 0.030f, 0f, 0.2f);
            AddTone(buffer, 0f, 860f, 0.020f, 0f, 0.2f, tremoloHz: 0.7f, tremoloDepth: 0.35f);
            AddTone(buffer, 0f, 1480f, 0.010f, 0f, 0.2f, tremoloHz: 0.5f, tremoloDepth: 0.30f);
            AddNoiseBed(buffer, seed, 0.10f, 1700f, 320f, 3.1f, 0.40f);

            var rng = new System.Random(seed);
            for (int i = 0; i < 9; i++)
            {
                float start = 0.4f + (float)rng.NextDouble() * 10.2f;
                AddMetalHit(buffer, start, 0.06f, 320f + (float)rng.NextDouble() * 220f, 13f);
            }
            return MakeSeamless(buffer, 1.2f);
        }

        private static float[] HydraulicLoopSamples(int seed)
        {
            const float generated = 10.2f;
            float[] buffer = NewBuffer(generated);

            AddTone(buffer, 0f, 58f, 0.16f, 0f, 0.1f, tremoloHz: 7.2f, tremoloDepth: 0.55f);
            AddTone(buffer, 0f, 116f, 0.08f, 0f, 0.1f, tremoloHz: 7.2f, tremoloDepth: 0.45f);
            AddTone(buffer, 0f, 232f, 0.035f, 0f, 0.1f, tremoloHz: 7.2f, tremoloDepth: 0.30f);
            AddNoiseBed(buffer, seed, 0.12f, 3100f, 520f, 4.7f, 0.55f);
            AddNoiseBed(buffer, seed + 3, 0.06f, 820f, 90f, 1.9f, 0.30f);

            var rng = new System.Random(seed);
            for (int i = 0; i < 5; i++)
            {
                float start = 0.5f + (float)rng.NextDouble() * 9.2f;
                AddMetalHit(buffer, start, 0.045f, 450f + (float)rng.NextDouble() * 180f, 18f);
            }
            return MakeSeamless(buffer, 1.0f);
        }

        private static float[] SteamLoopSamples(int seed)
        {
            const float generated = 9.4f;
            float[] buffer = NewBuffer(generated);

            AddNoiseBed(buffer, seed, 0.18f, 7600f, 1900f, 0.8f, 0.25f);
            AddNoiseBed(buffer, seed + 9, 0.08f, 1400f, 260f, 0.5f, 0.30f);
            AddTone(buffer, 0f, 68f, 0.05f, 0f, 0.2f, tremoloHz: 0.32f, tremoloDepth: 0.30f);
            AddTone(buffer, 0f, 1960f, 0.006f, 0f, 0.2f, tremoloHz: 0.22f, tremoloDepth: 0.20f);
            return MakeSeamless(buffer, 1.0f);
        }

        private static float[] RailLoopSamples(int seed)
        {
            const float generated = 10.6f;
            float[] buffer = NewBuffer(generated);

            AddTone(buffer, 0f, 28f, 0.13f, 0f, 0.25f, tremoloHz: 1.3f, tremoloDepth: 0.25f);
            AddTone(buffer, 0f, 56f, 0.05f, 0f, 0.25f);
            AddNoiseBed(buffer, seed, 0.16f, 420f, 40f, 1.7f, 0.38f);
            AddNoiseBed(buffer, seed + 2, 0.05f, 2200f, 700f, 0.9f, 0.25f);

            var rng = new System.Random(seed);
            for (int i = 0; i < 10; i++)
            {
                float start = 0.3f + i * 1.02f + (float)rng.NextDouble() * 0.08f;
                AddMetalHit(buffer, start, 0.10f, 150f + (float)rng.NextDouble() * 90f, 11f);
                AddNoiseBurst(buffer, seed + i, start, 0.10f, 0.06f, 3400f, 280f, 0.002f, 26f);
            }
            return MakeSeamless(buffer, 1.1f);
        }

        // ==========================================================
        // One-shots
        // ==========================================================

        private static float[] HornSamples(int seed)
        {
            float[] buffer = NewBuffer(2.7f);
            AddTone(buffer, 0.0f, 110f, 0.30f, 0.20f, 0.16f);
            AddTone(buffer, 0.0f, 147f, 0.24f, 0.20f, 0.16f);
            AddTone(buffer, 0.0f, 220f, 0.12f, 0.22f, 0.16f);
            AddTone(buffer, 0.0f, 294f, 0.08f, 0.24f, 0.16f);
            AddTone(buffer, 0.0f, 440f, 0.025f, 0.30f, 0.16f);
            AddNoiseBurst(buffer, seed, 0.0f, 2.2f, 0.035f, 900f, 180f, 0.02f, 0.6f);
            return buffer;
        }

        private static float[] BrakeClankSamples(int seed)
        {
            float[] buffer = NewBuffer(1.2f);
            AddMetalHit(buffer, 0.0f, 0.75f, 185f, 8f);
            AddMetalHit(buffer, 0.12f, 0.38f, 265f, 10f);
            AddChirp(buffer, 0.05f, 1800f, 620f, 0.55f, 0.10f, 4.5f);
            AddNoiseBurst(buffer, seed, 0.0f, 0.28f, 0.22f, 6500f, 600f, 0.001f, 22f);
            return buffer;
        }

        private static float[] CrateImpactSamples(int seed)
        {
            float[] buffer = NewBuffer(1.1f);
            AddTone(buffer, 0.0f, 52f, 0.52f, 10f, 0.002f);
            AddTone(buffer, 0.0f, 104f, 0.18f, 13f, 0.002f);
            AddMetalHit(buffer, 0.0f, 0.38f, 160f, 9f);
            AddNoiseBurst(buffer, seed, 0.0f, 0.20f, 0.34f, 4200f, 280f, 0.001f, 30f);
            AddNoiseBurst(buffer, seed + 4, 0.04f, 0.42f, 0.10f, 12000f, 2200f, 0.002f, 12f);
            return buffer;
        }

        private static float[] ChainRattleSamples(int seed)
        {
            float[] buffer = NewBuffer(1.7f);
            var rng = new System.Random(seed);
            for (int i = 0; i < 9; i++)
            {
                float start = 0.01f + (float)rng.NextDouble() * 1.35f;
                float hz = 380f + (float)rng.NextDouble() * 480f;
                AddMetalHit(buffer, start, 0.16f + (float)rng.NextDouble() * 0.16f, hz, 14f);
            }
            AddNoiseBurst(buffer, seed, 0.02f, 0.65f, 0.09f, 9000f, 1500f, 0.01f, 7f);
            return buffer;
        }

        private static float[] SteamReleaseSamples(int seed)
        {
            float[] buffer = NewBuffer(2.3f);
            AddNoiseBurst(buffer, seed, 0.02f, 1.95f, 0.46f, 10000f, 1500f, 0.035f, 1.2f);
            AddChirp(buffer, 0.04f, 2300f, 780f, 1.5f, 0.10f, 0.9f);
            AddNoiseBurst(buffer, seed + 7, 0.48f, 1.25f, 0.17f, 6200f, 2400f, 0.06f, 1.8f);
            return buffer;
        }

        private static float[] BellSamples(int seed)
        {
            float[] buffer = NewBuffer(2.1f);
            float[] partials = { 1f, 2.02f, 2.71f, 4.12f, 5.43f, 6.79f };
            float[] gain = { 0.30f, 0.20f, 0.14f, 0.09f, 0.05f, 0.03f };
            for (int i = 0; i < partials.Length; i++)
                AddTone(buffer, 0.0f, 520f * partials[i], gain[i], 2.2f + i * 0.6f, 0.004f, i * 0.9f);
            AddMetalHit(buffer, 0.0f, 0.18f, 620f, 9f);
            return buffer;
        }

        // ==========================================================
        // Synthesis
        // ==========================================================

        private static float[] NewBuffer(float seconds)
            => new float[Mathf.Max(1, Mathf.CeilToInt(seconds * SampleRate))];

        private static void AddTone(float[] buffer, float startSec, float freq, float amp,
            float decay, float attackSec, float phase = 0f, float tremoloHz = 0f, float tremoloDepth = 0f)
        {
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
            double w = 2.0 * Math.PI * Mathf.Max(20f, freq);
            for (int i = start; i < buffer.Length; i++)
            {
                float t = (i - start) / (float)SampleRate;
                float env = decay > 0.001f ? Mathf.Exp(-t * decay) : 1f;
                if (attackSec > 0.001f) env *= Mathf.Clamp01(t / attackSec);
                if (tremoloHz > 0.001f)
                {
                    float trem = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * tremoloHz * t + phase);
                    env *= (1f - tremoloDepth) + tremoloDepth * trem;
                }
                buffer[i] += amp * env * (float)Math.Sin(w * t + phase);
            }
        }

        private static void AddChirp(float[] buffer, float startSec, float freqFrom, float freqTo,
            float duration, float amp, float decay)
        {
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
            int length = Mathf.Min(buffer.Length - start, Mathf.Max(1, Mathf.RoundToInt(duration * SampleRate)));
            double phase = 0.0;
            for (int n = 0; n < length; n++)
            {
                float t = n / (float)SampleRate;
                float k = Mathf.Clamp01(t / Mathf.Max(0.001f, duration));
                float freq = Mathf.Lerp(freqFrom, freqTo, k);
                phase += 2.0 * Math.PI * freq / SampleRate;
                float env = Mathf.Sin(Mathf.PI * k) * Mathf.Exp(-t * decay);
                buffer[start + n] += amp * env * (float)Math.Sin(phase);
            }
        }

        private static void AddMetalHit(float[] buffer, float startSec, float amp, float baseHz, float decay)
        {
            float[] partials = { 1f, 1.83f, 2.71f, 3.94f };
            float[] gain = { 1f, 0.62f, 0.40f, 0.24f };
            for (int i = 0; i < partials.Length; i++)
            {
                float f = baseHz * partials[i];
                AddTone(buffer, startSec, f, amp * gain[i], decay * (1f + partials[i] * 0.35f),
                    0.001f, i * 0.7f);
            }
            AddNoiseBurst(buffer, 17 + Mathf.RoundToInt(baseHz), startSec, 0.045f,
                amp * 0.55f, 9000f, 900f, 0.0005f, 95f);
        }

        private static void AddNoiseBurst(float[] buffer, int seed, float startSec, float duration,
            float amp, float lowpassHz, float highpassHz, float attackSec, float decay)
        {
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
            int length = Mathf.Min(buffer.Length - start, Mathf.Max(1, Mathf.RoundToInt(duration * SampleRate)));
            var rng = new System.Random(seed);
            float lp = 0f;
            float hpIn = 0f;
            float hpOut = 0f;
            float lpA = 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Max(20f, lowpassHz) / SampleRate);
            float hpA = 1f / (1f + 2f * Mathf.PI * Mathf.Max(20f, highpassHz) / SampleRate);

            for (int n = 0; n < length; n++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += lpA * (white - lp);
                float x = lp;
                float y = hpA * (hpOut + x - hpIn);
                hpIn = x;
                hpOut = y;
                float t = n / (float)SampleRate;
                float env = Mathf.Exp(-t * decay);
                if (attackSec > 0.0001f) env *= Mathf.Clamp01(t / attackSec);
                buffer[start + n] += amp * env * y;
            }
        }

        private static void AddNoiseBed(float[] buffer, int seed, float amp, float lowpassHz,
            float highpassHz, float modHz, float modDepth)
        {
            var rng = new System.Random(seed);
            float lp = 0f;
            float hpIn = 0f;
            float hpOut = 0f;
            float lpA = 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Max(20f, lowpassHz) / SampleRate);
            float hpA = 1f / (1f + 2f * Mathf.PI * Mathf.Max(20f, highpassHz) / SampleRate);

            for (int n = 0; n < buffer.Length; n++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += lpA * (white - lp);
                float x = lp;
                float y = hpA * (hpOut + x - hpIn);
                hpIn = x;
                hpOut = y;
                float t = n / (float)SampleRate;
                float mod = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * modHz * t);
                buffer[n] += amp * ((1f - modDepth) + modDepth * mod) * y;
            }
        }

        private static float[] MakeSeamless(float[] buffer, float fadeSec)
        {
            int fade = Mathf.Clamp(Mathf.RoundToInt(fadeSec * SampleRate), 1, buffer.Length / 3);
            int outputLength = buffer.Length - fade;
            for (int i = 0; i < fade; i++)
            {
                float t = i / (float)fade;
                buffer[i] = buffer[i] * t + buffer[outputLength + i] * (1f - t);
            }
            var result = new float[outputLength];
            Array.Copy(buffer, result, outputLength);
            return result;
        }

        private static void Normalize(float[] buffer, float targetPeak)
        {
            float peak = 0f;
            for (int i = 0; i < buffer.Length; i++)
                peak = Mathf.Max(peak, Mathf.Abs(buffer[i]));
            if (peak < 0.0001f) return;
            float scale = targetPeak / peak;
            for (int i = 0; i < buffer.Length; i++)
                buffer[i] *= scale;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent)) return;
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
#endif
