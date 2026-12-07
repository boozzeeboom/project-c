// VeilFactoryAudioBuilder.cs (T-VEIL01) — процедурный звук завода VEIL.
// Пишет 6 бесшовных петель (генераторы, турбины, трубы, градирни, выхлоп,
// электрика) и 8 one-shot клипов (3 клапана, 2 реле, 2 стона металла, сброс
// пара) в Resources/Audio/Machines/VeilFactory.
// Меню: ProjectC/Stations/Veil Factory/1. Generate Procedural Audio.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Stations
{
    public static class VeilFactoryAudioBuilder
    {
        private const int SampleRate = 44100;
        private const string ClipsFolder = "Assets/_Project/Resources/Audio/Machines/VeilFactory";

        public const string GeneratorLoop = "VeilFactory_Generator_Loop";
        public const string TurbineLoop = "VeilFactory_Turbine_Loop";
        public const string PipesLoop = "VeilFactory_Pipes_Loop";
        public const string CoolingLoop = "VeilFactory_Cooling_Loop";
        public const string StacksLoop = "VeilFactory_Stacks_Loop";
        public const string ElectricalLoop = "VeilFactory_Electrical_Loop";
        public const string ValveClankA = "VeilFactory_Valve_Clank_01";
        public const string ValveClankB = "VeilFactory_Valve_Clank_02";
        public const string ValveClankC = "VeilFactory_Valve_Clank_03";
        public const string RelayClickA = "VeilFactory_Relay_Click_01";
        public const string RelayClickB = "VeilFactory_Relay_Click_02";
        public const string MetalGroanA = "VeilFactory_Metal_Groan_01";
        public const string MetalGroanB = "VeilFactory_Metal_Groan_02";
        public const string SteamRelease = "VeilFactory_Steam_Release";

        [MenuItem("ProjectC/Stations/Veil Factory/1. Generate Procedural Audio", false, 330)]
        public static void GenerateMenu()
        {
            Debug.Log("[VeilFactoryAudio] " + GenerateAll());
        }

        [MenuItem("ProjectC/Stations/Veil Factory/2. Verify Audio", false, 331)]
        public static void VerifyMenu()
        {
            Debug.Log("[VeilFactoryAudio][Verify] " + Verify());
        }

        public static string GenerateAll()
        {
            EnsureFolder(ClipsFolder);

            WriteWav(GeneratorLoop, GeneratorLoopSamples(2101), 0.86f);
            WriteWav(TurbineLoop, TurbineLoopSamples(2201), 0.86f);
            WriteWav(PipesLoop, PipesLoopSamples(2301), 0.82f);
            WriteWav(CoolingLoop, CoolingLoopSamples(2401), 0.82f);
            WriteWav(StacksLoop, StacksLoopSamples(2501), 0.80f);
            WriteWav(ElectricalLoop, ElectricalLoopSamples(2601), 0.78f);
            WriteWav(ValveClankA, ValveClankSamples(2701, 310f), 0.86f);
            WriteWav(ValveClankB, ValveClankSamples(2702, 385f), 0.86f);
            WriteWav(ValveClankC, ValveClankSamples(2703, 455f), 0.86f);
            WriteWav(RelayClickA, RelayClickSamples(2801, 0.55f), 0.82f);
            WriteWav(RelayClickB, RelayClickSamples(2802, 0.85f), 0.82f);
            WriteWav(MetalGroanA, MetalGroanSamples(2901, 96f, 58f, 2.6f), 0.82f);
            WriteWav(MetalGroanB, MetalGroanSamples(2902, 74f, 41f, 3.1f), 0.82f);
            WriteWav(SteamRelease, SteamReleaseSamples(3001), 0.86f);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ApplyImportSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            return "готово: 6 петель + 8 one-shot в " + ClipsFolder;
        }

        public static string Verify()
        {
            string[] names =
            {
                GeneratorLoop, TurbineLoop, PipesLoop, CoolingLoop, StacksLoop,
                ElectricalLoop, ValveClankA, ValveClankB, ValveClankC,
                RelayClickA, RelayClickB, MetalGroanA, MetalGroanB, SteamRelease,
            };
            var errors = new List<string>();
            foreach (string name in names)
            {
                string path = ClipsFolder + "/" + name + ".wav";
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) { errors.Add("нет клипа: " + path); continue; }
                if (clip.length < 0.25f)
                    errors.Add(name + ": слишком короткий (" + clip.length.ToString("F2") + "s)");
                if (clip.channels != 1) errors.Add(name + ": не моно");
            }

            return errors.Count == 0
                ? "OK: 14/14 клипов на месте, моно."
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
                settings.quality = isLoop ? 0.70f : 1f;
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

        private static float[] GeneratorLoopSamples(int seed)
        {
            const float generated = 12.4f;
            float[] buffer = NewBuffer(generated);
            AddTone(buffer, 0f, 32f, 0.24f, 0f, 0.05f);
            AddTone(buffer, 0f, 64f, 0.12f, 0f, 0.04f, tremoloHz: 2.3f, tremoloDepth: 0.30f);
            AddTone(buffer, 0f, 128f, 0.05f, 0f, 0.04f, tremoloHz: 2.3f, tremoloDepth: 0.18f);
            AddTone(buffer, 0f, 256f, 0.018f, 0f, 0.03f);
            AddNoiseBed(buffer, seed, 0.12f, 220f, 30f, 4.1f, 0.35f);
            var rng = new System.Random(seed);
            for (int i = 0; i < 9; i++)
            {
                float start = 0.7f + (float)rng.NextDouble() * 10.9f;
                AddMetalHit(buffer, start, 0.030f, 88f + (float)rng.NextDouble() * 46f, 7f);
            }
            return MakeSeamless(buffer, 1.4f);
        }

        private static float[] TurbineLoopSamples(int seed)
        {
            const float generated = 12.4f;
            float[] buffer = NewBuffer(generated);
            AddTone(buffer, 0f, 46f, 0.17f, 0f, 0.04f);
            AddTone(buffer, 0f, 92f, 0.10f, 0f, 0.04f, tremoloHz: 1.4f, tremoloDepth: 0.22f);
            AddTone(buffer, 0f, 184f, 0.045f, 0f, 0.04f);
            AddTone(buffer, 0f, 920f, 0.022f, 0f, 0.03f, tremoloHz: 7.5f, tremoloDepth: 0.18f);
            AddTone(buffer, 0f, 1380f, 0.012f, 0f, 0.03f);
            AddNoiseBed(buffer, seed, 0.16f, 2600f, 240f, 11.0f, 0.55f);
            return MakeSeamless(buffer, 1.4f);
        }

        private static float[] PipesLoopSamples(int seed)
        {
            const float generated = 10.4f;
            float[] buffer = NewBuffer(generated);
            AddNoiseBed(buffer, seed, 0.16f, 760f, 55f, 0.45f, 0.35f);
            AddTone(buffer, 0f, 54f, 0.10f, 0f, 0.04f, tremoloHz: 0.8f, tremoloDepth: 0.28f);
            AddTone(buffer, 0f, 108f, 0.035f, 0f, 0.04f);
            var rng = new System.Random(seed);
            for (int i = 0; i < 10; i++)
            {
                float start = 0.4f + (float)rng.NextDouble() * 9.6f;
                AddMetalHit(buffer, start, 0.055f, 180f + (float)rng.NextDouble() * 120f, 12f);
            }
            for (int i = 0; i < 8; i++)
            {
                float start = (float)rng.NextDouble() * 10.0f;
                AddChirp(buffer, start, 220f, 120f, 0.35f, 0.035f, 8f);
            }
            return MakeSeamless(buffer, 1.2f);
        }

        private static float[] CoolingLoopSamples(int seed)
        {
            const float generated = 12.4f;
            float[] buffer = NewBuffer(generated);
            AddNoiseBed(buffer, seed, 0.15f, 5200f, 380f, 0.23f, 0.38f);
            AddNoiseBed(buffer, seed + 5, 0.08f, 900f, 90f, 0.37f, 0.45f);
            AddTone(buffer, 0f, 28f, 0.13f, 0f, 0.06f);
            AddTone(buffer, 0f, 56f, 0.05f, 0f, 0.06f);
            AddChirp(buffer, 2.2f, 2800f, 900f, 1.6f, 0.035f, 0.5f);
            AddChirp(buffer, 7.8f, 2200f, 700f, 1.4f, 0.030f, 0.6f);
            return MakeSeamless(buffer, 1.4f);
        }

        private static float[] StacksLoopSamples(int seed)
        {
            const float generated = 10.4f;
            float[] buffer = NewBuffer(generated);
            AddTone(buffer, 0f, 24f, 0.22f, 0f, 0.06f);
            AddTone(buffer, 0f, 48f, 0.10f, 0f, 0.06f);
            AddTone(buffer, 0f, 96f, 0.032f, 0f, 0.05f);
            AddNoiseBed(buffer, seed, 0.18f, 340f, 40f, 0.31f, 0.42f);
            AddNoiseBed(buffer, seed + 9, 0.05f, 1800f, 300f, 0.19f, 0.30f);
            return MakeSeamless(buffer, 1.2f);
        }

        private static float[] ElectricalLoopSamples(int seed)
        {
            const float generated = 8.4f;
            float[] buffer = NewBuffer(generated);
            AddTone(buffer, 0f, 100f, 0.12f, 0f, 0.03f);
            AddTone(buffer, 0f, 200f, 0.05f, 0f, 0.03f);
            AddTone(buffer, 0f, 300f, 0.022f, 0f, 0.03f);
            AddNoiseBed(buffer, seed, 0.06f, 4200f, 1600f, 5.5f, 0.55f);
            var rng = new System.Random(seed);
            for (int i = 0; i < 18; i++)
            {
                float start = (float)rng.NextDouble() * 8.0f;
                AddNoiseBurst(buffer, seed + i, start, 0.025f,
                    0.10f + (float)rng.NextDouble() * 0.14f, 12000f, 2200f, 0.0004f, 150f);
            }
            return MakeSeamless(buffer, 1.0f);
        }

        // ==========================================================
        // One-shots
        // ==========================================================

        private static float[] ValveClankSamples(int seed, float baseHz)
        {
            float[] buffer = NewBuffer(1.1f);
            AddMetalHit(buffer, 0.01f, 0.80f, baseHz, 7f);
            AddMetalHit(buffer, 0.15f, 0.36f, baseHz * 1.14f, 11f);
            AddMetalHit(buffer, 0.36f, 0.18f, baseHz * 0.83f, 14f);
            AddNoiseBurst(buffer, seed, 0.01f, 0.10f, 0.28f, 7000f, 700f, 0.001f, 40f);
            return buffer;
        }

        private static float[] RelayClickSamples(int seed, float secondClick)
        {
            float[] buffer = NewBuffer(0.75f);
            AddNoiseBurst(buffer, seed, 0.01f, 0.035f, 0.45f, 9500f, 1400f, 0.0005f, 70f);
            AddMetalHit(buffer, 0.012f, 0.28f, 680f, 22f);
            AddNoiseBurst(buffer, seed + 3, secondClick, 0.030f, 0.32f,
                8500f, 1200f, 0.0005f, 85f);
            AddMetalHit(buffer, secondClick + 0.002f, 0.20f, 540f, 26f);
            return buffer;
        }

        private static float[] MetalGroanSamples(int seed, float freqFrom, float freqTo, float duration)
        {
            float[] buffer = NewBuffer(duration + 0.4f);
            AddChirp(buffer, 0.05f, freqFrom, freqTo, duration, 0.30f, 0.45f);
            AddChirp(buffer, 0.35f, freqFrom * 2.02f, freqTo * 1.7f, duration * 0.8f, 0.10f, 0.8f);
            AddNoiseBurst(buffer, seed, 0.05f, duration, 0.06f, 1200f, 140f, 0.4f, 1.1f);
            var rng = new System.Random(seed);
            for (int i = 0; i < 5; i++)
            {
                float start = 0.2f + (float)rng.NextDouble() * (duration - 0.4f);
                AddMetalHit(buffer, start, 0.035f, 130f + (float)rng.NextDouble() * 90f, 18f);
            }
            return buffer;
        }

        private static float[] SteamReleaseSamples(int seed)
        {
            float[] buffer = NewBuffer(3.4f);
            AddNoiseBurst(buffer, seed, 0.02f, 3.0f, 0.46f, 10000f, 1500f, 0.06f, 0.9f);
            AddChirp(buffer, 0.06f, 2400f, 620f, 2.0f, 0.10f, 0.6f);
            AddNoiseBurst(buffer, seed + 4, 0.9f, 1.8f, 0.20f, 6500f, 2300f, 0.10f, 1.4f);
            AddTone(buffer, 0f, 42f, 0.10f, 0.7f, 0.10f);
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
