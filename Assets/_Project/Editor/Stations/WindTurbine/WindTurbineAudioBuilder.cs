// WindTurbineAudioBuilder.cs (T-WINDMILL01) — процедурный звук ветряной мельницы.
// 3 бесшовные петли (ротор, генератор, электрика) и 7 one-shot (скрипы шестерён,
// стоны металла, щелчки реле) в Resources/Audio/Machines/WindTurbine.
// Меню: ProjectC/Stations/Wind Turbine/1. Generate Procedural Audio.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Stations
{
    public static class WindTurbineAudioBuilder
    {
        private const int SampleRate = 44100;
        public const string ClipsFolder = "Assets/_Project/Resources/Audio/Machines/WindTurbine";

        public const string RotorLoop = "WindTurbine_Rotor_Loop";
        public const string GeneratorLoop = "WindTurbine_Generator_Loop";
        public const string ElectricalLoop = "WindTurbine_Electrical_Loop";
        public const string GearCreakA = "WindTurbine_Gear_Creak_01";
        public const string GearCreakB = "WindTurbine_Gear_Creak_02";
        public const string GearCreakC = "WindTurbine_Gear_Creak_03";
        public const string MetalGroanA = "WindTurbine_Metal_Groan_01";
        public const string MetalGroanB = "WindTurbine_Metal_Groan_02";
        public const string RelayClickA = "WindTurbine_Relay_Click_01";
        public const string RelayClickB = "WindTurbine_Relay_Click_02";

        [MenuItem("ProjectC/Stations/Wind Turbine/1. Generate Procedural Audio", false, 330)]
        public static void GenerateMenu()
        {
            Debug.Log("[WindTurbineAudio] " + GenerateAll());
        }

        [MenuItem("ProjectC/Stations/Wind Turbine/2. Verify Audio", false, 331)]
        public static void VerifyMenu()
        {
            Debug.Log("[WindTurbineAudio][Verify] " + Verify());
        }

        public static string GenerateAll()
        {
            EnsureFolder(ClipsFolder);

            WriteWav(RotorLoop, RotorLoopSamples(2101), 0.88f);
            WriteWav(GeneratorLoop, GeneratorLoopSamples(2201), 0.86f);
            WriteWav(ElectricalLoop, ElectricalLoopSamples(2301), 0.80f);
            WriteWav(GearCreakA, GearCreakSamples(2401, 170f), 0.90f);
            WriteWav(GearCreakB, GearCreakSamples(2402, 215f), 0.90f);
            WriteWav(GearCreakC, GearCreakSamples(2403, 145f), 0.90f);
            WriteWav(MetalGroanA, MetalGroanSamples(2501, 74f), 0.90f);
            WriteWav(MetalGroanB, MetalGroanSamples(2502, 58f), 0.90f);
            WriteWav(RelayClickA, RelayClickSamples(2601, 900f), 0.92f);
            WriteWav(RelayClickB, RelayClickSamples(2602, 1180f), 0.92f);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ApplyImportSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            return "готово: 3 петли + 7 one-shot в " + ClipsFolder;
        }

        public static string Verify()
        {
            string[] names =
            {
                RotorLoop, GeneratorLoop, ElectricalLoop,
                GearCreakA, GearCreakB, GearCreakC,
                MetalGroanA, MetalGroanB, RelayClickA, RelayClickB,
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
                ? "OK: 10/10 клипов на месте, моно."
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
                settings.quality = isLoop ? 0.78f : 1f;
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

        private static float[] RotorLoopSamples(int seed)
        {
            const float generated = 9.0f;
            float[] buffer = NewBuffer(generated);

            // Воздух вокруг лопастей и низкий гул редуктора.
            AddNoiseBed(buffer, seed, 0.11f, 1150f, 55f, 4f / generated, 0.55f);
            AddNoiseBed(buffer, seed + 7, 0.042f, 4600f, 650f, 4f / generated, 0.75f);
            AddTone(buffer, 0f, 31f, 0.075f, 0f, 0.02f, tremoloHz: 4f / generated, tremoloDepth: 0.55f);
            AddTone(buffer, 0f, 62f, 0.038f, 0f, 0.02f, tremoloHz: 4f / generated, tremoloDepth: 0.45f);

            // Четыре прохода лопастей за 9 секунд (0.444 Гц).
            for (int i = 0; i < 4; i++)
            {
                float t = i * 2.25f;
                AddWhoosh(buffer, seed + 100 + i, t, 1.35f, 0.30f, 190f, 2700f, 420f);
                AddTone(buffer, t + 0.02f, 48f, 0.18f, 5.0f, 0.01f);
                AddTone(buffer, t + 0.03f, 96f, 0.07f, 8.0f, 0.01f);
                AddNoiseBurst(buffer, seed + 200 + i, t + 0.02f, 0.18f, 0.055f,
                    9000f, 1500f, 0.002f, 18f);
            }

            return MakeSeamless(buffer, 1.0f);
        }

        private static float[] GeneratorLoopSamples(int seed)
        {
            const float generated = 6.0f;
            float[] buffer = NewBuffer(generated);

            // Сеть 50 Гц и её гармоники.
            AddTone(buffer, 0f, 50f, 0.16f, 0f, 0.02f);
            AddTone(buffer, 0f, 100f, 0.075f, 0f, 0.02f);
            AddTone(buffer, 0f, 150f, 0.040f, 0f, 0.02f);
            AddTone(buffer, 0f, 200f, 0.024f, 0f, 0.02f);
            AddTone(buffer, 0f, 300f, 0.014f, 0f, 0.02f);
            AddTone(buffer, 0f, 37f, 0.055f, 0f, 0.02f, tremoloHz: 2f, tremoloDepth: 0.30f);
            AddTone(buffer, 0f, 620f, 0.010f, 0f, 0.02f);

            AddNoiseBed(buffer, seed, 0.070f, 900f, 70f, 1f / generated, 0.40f);
            AddNoiseBed(buffer, seed + 5, 0.028f, 3600f, 1000f, 2f / generated, 0.55f);

            // Ритмичные толчки поршневой группы.
            for (int i = 0; i < 4; i++)
                AddMetalHit(buffer, 0.10f + i * 1.5f, 0.055f, 92f, 9f);

            return MakeSeamless(buffer, 1.0f);
        }

        private static float[] ElectricalLoopSamples(int seed)
        {
            const float generated = 6.0f;
            float[] buffer = NewBuffer(generated);

            AddTone(buffer, 0f, 3150f, 0.015f, 0f, 0.02f);
            AddTone(buffer, 0f, 4725f, 0.009f, 0f, 0.02f);
            AddTone(buffer, 0f, 6300f, 0.005f, 0f, 0.02f);
            AddTone(buffer, 0f, 100f, 0.018f, 0f, 0.02f, tremoloHz: 50f, tremoloDepth: 0.85f);
            AddChirp(buffer, 0.10f, 3120f, 3185f, 4.4f, 0.008f, 0.05f);

            AddNoiseBed(buffer, seed, 0.010f, 8000f, 2600f, 2f / generated, 0.50f);

            var rng = new System.Random(seed);
            for (int i = 0; i < 9; i++)
            {
                float t = 0.25f + (float)rng.NextDouble() * 5.4f;
                AddNoiseBurst(buffer, seed + 10 + i, t, 0.006f, 0.045f, 11000f, 1600f, 0.0002f, 65f);
            }

            return MakeSeamless(buffer, 1.0f);
        }

        // ==========================================================
        // One-shots
        // ==========================================================

        private static float[] GearCreakSamples(int seed, float baseHz)
        {
            float[] buffer = NewBuffer(1.9f);
            var rng = new System.Random(seed);
            float j = 0.92f + (float)rng.NextDouble() * 0.16f;

            AddChirp(buffer, 0.02f, baseHz * j, baseHz * 0.66f * j, 1.05f, 0.20f, 2.2f);
            AddChirp(buffer, 0.52f, baseHz * 1.25f * j, baseHz * 0.85f * j, 0.55f, 0.14f, 3.0f);
            AddChirp(buffer, 1.02f, baseHz * 0.78f * j, baseHz * 0.55f * j, 0.48f, 0.11f, 4.0f);

            AddMetalHit(buffer, 0.015f, 0.20f, baseHz * 1.15f, 8f);
            AddMetalHit(buffer, 0.60f, 0.13f, baseHz * 1.72f, 11f);
            AddMetalHit(buffer, 1.14f, 0.09f, baseHz * 2.30f, 14f);

            AddNoiseBurst(buffer, seed + 1, 0.02f, 0.09f, 0.07f, 7000f, 1200f, 0.002f, 35f);
            AddNoiseBurst(buffer, seed + 2, 0.55f, 0.07f, 0.055f, 6500f, 1400f, 0.002f, 42f);
            AddNoiseBurst(buffer, seed + 3, 1.05f, 0.06f, 0.04f, 6000f, 1500f, 0.002f, 50f);

            return buffer;
        }

        private static float[] MetalGroanSamples(int seed, float baseHz)
        {
            float[] buffer = NewBuffer(3.2f);
            var rng = new System.Random(seed);
            float j = 0.9f + (float)rng.NextDouble() * 0.2f;

            AddChirp(buffer, 0.02f, baseHz * j, baseHz * 0.62f * j, 2.4f, 0.22f, 0.85f);
            AddChirp(buffer, 0.18f, baseHz * 1.45f * j, baseHz * 1.10f * j, 2.0f, 0.10f, 1.2f);

            AddTone(buffer, 0.03f, 182f * j, 0.055f, 1.4f, 0.10f, tremoloHz: 3.1f, tremoloDepth: 0.35f);
            AddTone(buffer, 0.05f, 238f * j, 0.035f, 1.8f, 0.12f, tremoloHz: 4.3f, tremoloDepth: 0.30f);
            AddTone(buffer, 0.02f, 392f * j, 0.020f, 2.2f, 0.15f);
            AddTone(buffer, 0.02f, 618f * j, 0.012f, 2.8f, 0.15f);

            AddNoiseBurst(buffer, seed + 1, 0.02f, 2.7f, 0.075f, 620f, 90f, 0.20f, 0.60f);
            AddMetalHit(buffer, 0.55f, 0.07f, baseHz * 2.1f, 7f);
            AddMetalHit(buffer, 1.70f, 0.05f, baseHz * 2.8f, 9f);

            return buffer;
        }

        private static float[] RelayClickSamples(int seed, float baseHz)
        {
            float[] buffer = NewBuffer(0.55f);

            AddNoiseBurst(buffer, seed + 1, 0.004f, 0.004f, 0.70f, 12000f, 2000f, 0.0001f, 180f);
            AddMetalHit(buffer, 0.006f, 0.32f, baseHz, 40f);
            AddTone(buffer, 0.006f, 118f, 0.26f, 60f, 0.001f);

            AddNoiseBurst(buffer, seed + 2, 0.175f, 0.004f, 0.55f, 11000f, 1800f, 0.0001f, 190f);
            AddMetalHit(buffer, 0.178f, 0.22f, baseHz * 1.33f, 45f);
            AddTone(buffer, 0.178f, 92f, 0.18f, 55f, 0.001f);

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

        private static void AddWhoosh(float[] buffer, int seed, float startSec, float duration,
            float amp, float lowFrom, float lowMid, float lowTo)
        {
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
            int length = Mathf.Min(buffer.Length - start, Mathf.Max(1, Mathf.RoundToInt(duration * SampleRate)));
            var rng = new System.Random(seed);
            float lp = 0f;
            for (int n = 0; n < length; n++)
            {
                float k = n / (float)Mathf.Max(1, length - 1);
                float cutoff = k < 0.5f ? Mathf.Lerp(lowFrom, lowMid, k * 2f)
                                        : Mathf.Lerp(lowMid, lowTo, (k - 0.5f) * 2f);
                float a = 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Max(20f, cutoff) / SampleRate);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += a * (white - lp);
                float env = Mathf.Sin(Mathf.PI * k);
                env *= env;
                buffer[start + n] += amp * env * lp;
            }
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
