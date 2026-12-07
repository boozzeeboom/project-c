// WaterPurifierAudioBuilder.cs (T-WTRP01) — процедурный звук водоочистителя.
// Пишет 4 бесшовные петли (вода, фильтры, турбины, пар) и 4 one-shot клипа
// (два клапана, сброс пара, хлопок заслонки) в Resources/Audio/Machines/WaterPurifier.
// Меню: ProjectC/Stations/Water Purifier/1. Generate Procedural Audio.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Stations
{
    public static class WaterPurifierAudioBuilder
    {
        private const int SampleRate = 44100;
        private const string ClipsFolder = "Assets/_Project/Resources/Audio/Machines/WaterPurifier";

        private const string WaterLoop = "WaterPurifier_Water_Loop";
        private const string FilterLoop = "WaterPurifier_Filter_Loop";
        private const string TurbineLoop = "WaterPurifier_Turbine_Loop";
        private const string SteamLoop = "WaterPurifier_Steam_Loop";
        private const string ValveClankA = "WaterPurifier_Valve_Clank_01";
        private const string ValveClankB = "WaterPurifier_Valve_Clank_02";
        private const string SteamRelease = "WaterPurifier_Steam_Release";
        private const string DamperSlap = "WaterPurifier_Damper_Slap";

        [MenuItem("ProjectC/Stations/Water Purifier/1. Generate Procedural Audio", false, 310)]
        public static void GenerateMenu()
        {
            Debug.Log("[WaterPurifierAudio] " + GenerateAll());
        }

        [MenuItem("ProjectC/Stations/Water Purifier/2. Verify Audio", false, 311)]
        public static void VerifyMenu()
        {
            Debug.Log("[WaterPurifierAudio][Verify] " + Verify());
        }

        public static string GenerateAll()
        {
            EnsureFolder(ClipsFolder);

            WriteWav(WaterLoop, WaterLoopSamples(1101), 0.86f);
            WriteWav(FilterLoop, FilterLoopSamples(1201), 0.86f);
            WriteWav(TurbineLoop, TurbineLoopSamples(1301), 0.86f);
            WriteWav(SteamLoop, SteamLoopSamples(1401), 0.80f);
            WriteWav(ValveClankA, ValveClankSamples(1501, 380f), 0.82f);
            WriteWav(ValveClankB, ValveClankSamples(1502, 455f), 0.82f);
            WriteWav(SteamRelease, SteamReleaseSamples(1601), 0.84f);
            WriteWav(DamperSlap, DamperSlapSamples(1701), 0.86f);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ApplyImportSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            return "готово: 4 петли + 4 one-shot в " + ClipsFolder;
        }

        public static string Verify()
        {
            string[] names =
            {
                WaterLoop, FilterLoop, TurbineLoop, SteamLoop,
                ValveClankA, ValveClankB, SteamRelease, DamperSlap,
            };
            var errors = new List<string>();
            foreach (string name in names)
            {
                string path = ClipsFolder + "/" + name + ".wav";
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) { errors.Add("нет клипа: " + path); continue; }
                if (clip.length < 0.25f) errors.Add(name + ": слишком короткий (" + clip.length.ToString("F2") + "s)");
                if (clip.channels != 1) errors.Add(name + ": не моно");
            }

            return errors.Count == 0
                ? "OK: 8/8 клипов на месте, моно."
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

        private static float[] WaterLoopSamples(int seed)
        {
            const float generated = 11.2f;
            float[] buffer = NewBuffer(generated);
            AddNoiseBed(buffer, seed, 0.22f, 1050f, 70f, 0.11f, 0.45f);

            var rng = new System.Random(seed);
            for (int i = 0; i < 24; i++)
            {
                float start = (float)rng.NextDouble() * (generated - 0.4f);
                float freq = 430f + (float)rng.NextDouble() * 560f;
                float amp = 0.09f + (float)rng.NextDouble() * 0.10f;
                AddBubble(buffer, start, freq, amp);
            }
            for (int i = 0; i < 5; i++)
            {
                float start = 0.8f + (float)rng.NextDouble() * 9.4f;
                AddChirp(buffer, start, 135f, 78f, 0.30f, 0.06f, 7f);
            }
            return MakeSeamless(buffer, 1.2f);
        }

        private static float[] FilterLoopSamples(int seed)
        {
            const float generated = 11.2f;
            float[] buffer = NewBuffer(generated);
            AddTone(buffer, 0f, 42f, 0.16f, 0f, 0.03f, tremoloHz: 3.1f, tremoloDepth: 0.45f);
            AddTone(buffer, 0f, 84f, 0.06f, 0f, 0.03f, tremoloHz: 3.1f, tremoloDepth: 0.28f);
            AddTone(buffer, 0f, 126f, 0.025f, 0f, 0.03f);
            AddNoiseBed(buffer, seed, 0.10f, 420f, 45f, 0.17f, 0.35f);

            var rng = new System.Random(seed);
            for (int i = 0; i < 7; i++)
            {
                float start = 0.6f + (float)rng.NextDouble() * 9.8f;
                AddMetalHit(buffer, start, 0.035f, 260f + (float)rng.NextDouble() * 130f, 9f);
            }
            return MakeSeamless(buffer, 1.2f);
        }

        private static float[] TurbineLoopSamples(int seed)
        {
            const float generated = 11.2f;
            float[] buffer = NewBuffer(generated);
            AddTone(buffer, 0f, 38f, 0.11f, 0f, 0.02f);
            AddTone(buffer, 0f, 76f, 0.07f, 0f, 0.02f, tremoloHz: 1.7f, tremoloDepth: 0.25f);
            AddTone(buffer, 0f, 152f, 0.025f, 0f, 0.02f);
            AddNoiseBed(buffer, seed, 0.15f, 1900f, 260f, 9.5f, 0.55f);
            AddTone(buffer, 0f, 860f, 0.012f, 0f, 0.02f);
            AddTone(buffer, 0f, 1290f, 0.008f, 0f, 0.02f);
            return MakeSeamless(buffer, 1.2f);
        }

        private static float[] SteamLoopSamples(int seed)
        {
            const float generated = 9.2f;
            float[] buffer = NewBuffer(generated);
            AddNoiseBed(buffer, seed, 0.20f, 7200f, 2100f, 0.17f, 0.55f);
            AddNoiseBed(buffer, seed + 7, 0.05f, 3000f, 900f, 0.31f, 0.40f);
            return MakeSeamless(buffer, 1.2f);
        }

        // ==========================================================
        // One-shots
        // ==========================================================

        private static float[] ValveClankSamples(int seed, float baseHz)
        {
            float[] buffer = NewBuffer(1.0f);
            AddMetalHit(buffer, 0.01f, 0.85f, baseHz, 7f);
            AddMetalHit(buffer, 0.14f, 0.38f, baseHz * 1.13f, 11f);
            AddNoiseBurst(buffer, seed, 0.01f, 0.10f, 0.30f, 7000f, 700f, 0.001f, 38f);
            return buffer;
        }

        private static float[] SteamReleaseSamples(int seed)
        {
            float[] buffer = NewBuffer(2.8f);
            AddNoiseBurst(buffer, seed, 0.02f, 2.4f, 0.42f, 9500f, 1600f, 0.05f, 1.1f);
            AddChirp(buffer, 0.05f, 2450f, 720f, 1.8f, 0.10f, 0.7f);
            AddNoiseBurst(buffer, seed + 3, 0.55f, 1.5f, 0.16f, 6000f, 2200f, 0.08f, 1.6f);
            return buffer;
        }

        private static float[] DamperSlapSamples(int seed)
        {
            float[] buffer = NewBuffer(0.9f);
            AddTone(buffer, 0.005f, 62f, 0.55f, 16f, 0.002f);
            AddMetalHit(buffer, 0.01f, 0.55f, 235f, 9f);
            AddNoiseBurst(buffer, seed, 0.005f, 0.14f, 0.45f, 5200f, 300f, 0.001f, 34f);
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

        private static void AddBubble(float[] buffer, float startSec, float freq, float amp)
        {
            AddChirp(buffer, startSec, freq, freq * 2.1f, 0.10f, amp, 26f);
            AddTone(buffer, startSec, Mathf.Max(70f, freq * 0.34f), amp * 0.35f, 34f, 0.002f);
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
