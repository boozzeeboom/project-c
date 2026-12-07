// LifeSupportAudioBuilder.cs (T-LIFE50) — процедурный звук сооружений
// жизнеобеспечения. 9 бесшовных петель и 9 one-shot акцентов в
// Resources/Audio/Machines/LifeSupport.
// Меню: ProjectC/Stations/Life Support/1. Generate Procedural Audio.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Stations
{
    public static class LifeSupportAudioBuilder
    {
        private const int SampleRate = 44100;
        private const string ClipsFolder = "Assets/_Project/Resources/Audio/Machines/LifeSupport";

        public const string BoilerLoop = "LS_Boiler_Loop";
        public const string DieselLoop = "LS_Diesel_Loop";
        public const string FanLoop = "LS_Fan_Loop";
        public const string TurbineLoop = "LS_Turbine_Loop";
        public const string PumpLoop = "LS_Pump_Loop";
        public const string SteamLoop = "LS_Steam_Loop";
        public const string WaterLoop = "LS_Water_Loop";
        public const string ElectricLoop = "LS_Electric_Hum_Loop";
        public const string VentLoop = "LS_Vent_Loop";
        public const string ValveClankA = "LS_Valve_Clank_01";
        public const string ValveClankB = "LS_Valve_Clank_02";
        public const string SteamRelease = "LS_Steam_Release";
        public const string MetalCreak = "LS_Metal_Creak";
        public const string Ratchet = "LS_Ratchet";
        public const string Ignition = "LS_Ignition";
        public const string Siren = "LS_Siren";
        public const string SparkCrackle = "LS_Spark_Crackle";
        public const string CoalShovel = "LS_Coal_Shovel";

        public static readonly string[] LoopClips =
        {
            BoilerLoop, DieselLoop, FanLoop, TurbineLoop, PumpLoop,
            SteamLoop, WaterLoop, ElectricLoop, VentLoop,
        };

        public static readonly string[] AccentClips =
        {
            ValveClankA, ValveClankB, SteamRelease, MetalCreak, Ratchet,
            Ignition, Siren, SparkCrackle, CoalShovel,
        };

        [MenuItem("ProjectC/Stations/Life Support/1. Generate Procedural Audio", false, 340)]
        public static void GenerateMenu()
        {
            Debug.Log("[LifeSupportAudio] " + GenerateAll());
        }

        [MenuItem("ProjectC/Stations/Life Support/2. Verify Audio", false, 341)]
        public static void VerifyMenu()
        {
            Debug.Log("[LifeSupportAudio][Verify] " + Verify());
        }

        public static string GenerateAll()
        {
            EnsureFolder(ClipsFolder);

            WriteWav(BoilerLoop, Boiler(4101), 0.84f);
            WriteWav(DieselLoop, Diesel(4201), 0.84f);
            WriteWav(FanLoop, Fan(4301), 0.82f);
            WriteWav(TurbineLoop, Turbine(4401), 0.80f);
            WriteWav(PumpLoop, Pump(4501), 0.84f);
            WriteWav(SteamLoop, Steam(4601), 0.78f);
            WriteWav(WaterLoop, Water(4701), 0.82f);
            WriteWav(ElectricLoop, ElectricHum(4801), 0.72f);
            WriteWav(VentLoop, Vent(4901), 0.78f);

            WriteWav(ValveClankA, Clank(5101, 380f, 0.0f), 0.84f);
            WriteWav(ValveClankB, Clank(5102, 455f, 0.12f), 0.84f);
            WriteWav(SteamRelease, SteamBlast(5201), 0.86f);
            WriteWav(MetalCreak, Creak(5301), 0.80f);
            WriteWav(Ratchet, RatchetSamples(5401), 0.82f);
            WriteWav(Ignition, IgnitionSamples(5501), 0.86f);
            WriteWav(Siren, SirenSamples(5601), 0.82f);
            WriteWav(SparkCrackle, Spark(5701), 0.82f);
            WriteWav(CoalShovel, Shovel(5801), 0.84f);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ApplyImportSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            return "готово: 9 петель + 9 one-shot в " + ClipsFolder;
        }

        public static string Verify()
        {
            var errors = new List<string>();
            foreach (string name in LoopClips)
                CheckClip(name, 1.0f, errors);
            foreach (string name in AccentClips)
                CheckClip(name, 0.3f, errors);
            return errors.Count == 0
                ? "OK: 18/18 клипов, моно."
                : "FAIL: " + string.Join("; ", errors);
        }

        private static void CheckClip(string name, float minLength, List<string> errors)
        {
            string path = ClipsFolder + "/" + name + ".wav";
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null) { errors.Add("нет клипа: " + name); return; }
            if (clip.length < minLength)
                errors.Add(name + ": короткий " + clip.length.ToString("F2") + "s");
            if (clip.channels != 1) errors.Add(name + ": не моно");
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
                bool isLoop = Array.IndexOf(LoopClips,
                    Path.GetFileNameWithoutExtension(path)) >= 0;
                var settings = importer.defaultSampleSettings;
                settings.loadType = isLoop
                    ? AudioClipLoadType.CompressedInMemory
                    : AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = isLoop
                    ? AudioCompressionFormat.Vorbis
                    : AudioCompressionFormat.PCM;
                settings.quality = isLoop ? 0.70f : 1f;
                settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                settings.preloadAudioData = true;
                importer.defaultSampleSettings = settings;
                importer.forceToMono = true;
                importer.loadInBackground = isLoop;
                importer.SaveAndReimport();
            }
        }

        // ============================================================ loops

        private static float[] Boiler(int seed)
        {
            const float dur = 10.0f;
            float[] b = NewBuffer(dur);
            var rng = new System.Random(seed);
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)SampleRate;
                float wobble = 1f + 0.06f * Mathf.Sin(t * 0.55f * Mathf.PI * 2f);
                b[i] += 0.30f * Mathf.Sin(2f * Mathf.PI * 38.5f * t * wobble);
                b[i] += 0.16f * Mathf.Sin(2f * Mathf.PI * 77f * t);
                b[i] += 0.08f * Mathf.Sin(2f * Mathf.PI * 116f * t + 0.6f);
            }
            AddNoise(b, seed, 0.10f, 240f, 0.5f);
            AddNoise(b, seed + 1, 0.035f, 2200f, 0.3f);
            for (int k = 0; k < 14; k++)
                AddHiss(b, (float)rng.NextDouble() * (dur - 0.8f), 0.05f, 0.4f + (float)rng.NextDouble() * 0.5f);
            return Seamless(b, 0.35f);
        }

        private static float[] Diesel(int seed)
        {
            const float dur = 12.0f;
            float[] b = NewBuffer(dur);
            var rng = new System.Random(seed);
            float beat = 60f / 420f;
            for (float t0 = 0f; t0 < dur; t0 += beat)
            {
                float offset = (t0 / beat) % 4f;
                float amp = offset < 0.5f ? 0.85f : (offset < 1.5f ? 0.62f : 0.72f);
                Thump(b, t0, 68f, 34f, amp, 0.115f);
                AddClick(b, t0, 0.10f, 1800f);
            }
            AddNoise(b, seed, 0.11f, 700f, 0.6f);
            for (int k = 0; k < 10; k++)
            {
                float t0 = (float)rng.NextDouble() * (dur - 0.5f);
                Thump(b, t0, 120f, 60f, 0.18f, 0.09f);
            }
            return Seamless(b, 0.3f);
        }

        private static float[] Fan(int seed)
        {
            const float dur = 10.5f;
            float[] b = NewBuffer(dur);
            AddNoise(b, seed, 0.16f, 900f, 0.7f);
            AddNoise(b, seed + 1, 0.05f, 3800f, 0.4f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)SampleRate;
                float mod = 0.85f + 0.15f * Mathf.Sin(2f * Mathf.PI * 0.19f * t);
                b[i] += 0.09f * Mathf.Sin(2f * Mathf.PI * 112f * t) * mod;
                b[i] += 0.04f * Mathf.Sin(2f * Mathf.PI * 224f * t);
            }
            return Seamless(b, 0.4f);
        }

        private static float[] Turbine(int seed)
        {
            const float dur = 10.0f;
            float[] b = NewBuffer(dur);
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)SampleRate;
                float vib = 1f + 0.004f * Mathf.Sin(2f * Mathf.PI * 3.1f * t);
                b[i] += 0.20f * Mathf.Sin(2f * Mathf.PI * 96f * t);
                b[i] += 0.12f * Mathf.Sin(2f * Mathf.PI * 192f * t * vib);
                b[i] += 0.035f * Mathf.Sin(2f * Mathf.PI * 1550f * t * vib);
            }
            AddNoise(b, seed, 0.08f, 1500f, 0.5f);
            return Seamless(b, 0.35f);
        }

        private static float[] Pump(int seed)
        {
            const float dur = 10.0f;
            float[] b = NewBuffer(dur);
            float beat = 0.78f;
            for (float t0 = 0f; t0 < dur; t0 += beat)
            {
                Thump(b, t0, 95f, 55f, 0.55f, 0.13f);
                AddClick(b, t0 + 0.02f, 0.06f, 2400f);
            }
            AddNoise(b, seed, 0.08f, 1200f, 0.45f);
            AddNoise(b, seed + 2, 0.05f, 420f, 0.5f);
            return Seamless(b, 0.3f);
        }

        private static float[] Steam(int seed)
        {
            const float dur = 10.5f;
            float[] b = NewBuffer(dur);
            AddNoise(b, seed, 0.10f, 5200f, 0.5f);
            AddNoise(b, seed + 1, 0.05f, 1500f, 0.4f);
            var rng = new System.Random(seed + 5);
            for (int k = 0; k < 20; k++)
                AddHiss(b, (float)rng.NextDouble() * (dur - 0.9f), 0.10f,
                        0.35f + (float)rng.NextDouble() * 0.45f);
            return Seamless(b, 0.5f);
        }

        private static float[] Water(int seed)
        {
            const float dur = 11.0f;
            float[] b = NewBuffer(dur);
            AddNoise(b, seed, 0.12f, 1600f, 0.55f);
            AddNoise(b, seed + 1, 0.06f, 420f, 0.45f);
            var rng = new System.Random(seed + 3);
            for (int k = 0; k < 34; k++)
                AddBubble(b, (float)rng.NextDouble() * (dur - 0.4f),
                          420f + (float)rng.NextDouble() * 700f,
                          0.05f + (float)rng.NextDouble() * 0.08f);
            for (int k = 0; k < 8; k++)
                AddChirp(b, (float)rng.NextDouble() * (dur - 0.5f), 120f, 70f, 0.18f, 0.04f, 8f);
            return Seamless(b, 0.35f);
        }

        private static float[] ElectricHum(int seed)
        {
            const float dur = 8.0f;
            float[] b = NewBuffer(dur);
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)SampleRate;
                b[i] += 0.24f * Mathf.Sin(2f * Mathf.PI * 50f * t);
                b[i] += 0.12f * Mathf.Sin(2f * Mathf.PI * 100f * t);
                b[i] += 0.06f * Mathf.Sin(2f * Mathf.PI * 150f * t + 0.9f);
                b[i] += 0.03f * Mathf.Sin(2f * Mathf.PI * 250f * t);
            }
            var rng = new System.Random(seed);
            for (int k = 0; k < 26; k++)
                AddClick(b, (float)rng.NextDouble() * (dur - 0.1f),
                         0.02f + (float)rng.NextDouble() * 0.04f, 5000f);
            return Seamless(b, 0.3f);
        }

        private static float[] Vent(int seed)
        {
            const float dur = 10.0f;
            float[] b = NewBuffer(dur);
            AddNoise(b, seed, 0.15f, 1400f, 0.8f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)SampleRate;
                float mod = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 0.13f * t + 1.2f);
                b[i] *= mod;
                b[i] += 0.03f * Mathf.Sin(2f * Mathf.PI * 640f * t) * mod;
            }
            return Seamless(b, 0.45f);
        }

        // ============================================================ one-shots

        private static float[] Clank(int seed, float freq, float delay)
        {
            float[] b = NewBuffer(0.9f + delay);
            int start = (int)(delay * SampleRate);
            AddClick(b, delay, 0.55f, 2800f);
            AddMode(b, start, freq, 0.42f, 0.42f);
            AddMode(b, start, freq * 2.71f, 0.22f, 0.30f);
            AddMode(b, start, freq * 4.13f, 0.12f, 0.22f);
            AddNoiseBurst(b, delay, 0.20f, 0.05f, 5000f);
            return b;
        }

        private static float[] SteamBlast(int seed)
        {
            float[] b = NewBuffer(1.6f);
            AddNoiseBurst(b, 0.02f, 0.55f, 0.9f, 4200f);
            AddNoiseBurst(b, 0.10f, 0.30f, 1.1f, 1200f);
            AddHiss(b, 0.05f, 0.12f, 1.2f);
            return b;
        }

        private static float[] Creak(int seed)
        {
            float[] b = NewBuffer(1.5f);
            var rng = new System.Random(seed);
            float phase = 0f;
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Clamp01(t / 0.25f) * Mathf.Clamp01((1.5f - t) / 0.6f);
                float f = Mathf.Lerp(190f, 95f, t / 1.5f);
                phase += 2f * Mathf.PI * f / SampleRate;
                float wobble = 0.6f + 0.4f * Mathf.Sin(t * 17f);
                b[i] += 0.16f * Mathf.Sin(phase * (1f + 0.02f * Mathf.Sin(t * 9f))) * env * wobble;
                b[i] += 0.05f * Mathf.Sin(phase * 2.02f) * env;
            }
            AddNoise(b, seed, 0.03f, 900f, 0.4f);
            return b;
        }

        private static float[] RatchetSamples(int seed)
        {
            float[] b = NewBuffer(0.9f);
            for (int k = 0; k < 8; k++)
            {
                float t0 = 0.04f + k * 0.095f;
                AddClick(b, t0, 0.34f - k * 0.018f, 2100f + k * 40f);
                AddMode(b, (int)(t0 * SampleRate), 720f + k * 35f, 0.10f, 0.05f);
            }
            return b;
        }

        private static float[] IgnitionSamples(int seed)
        {
            float[] b = NewBuffer(2.4f);
            AddNoiseBurst(b, 0.02f, 0.10f, 1.4f, 2200f);
            for (int k = 0; k < 3; k++)
            {
                Thump(b, 0.55f + k * 0.38f, 70f, 38f, 0.75f - k * 0.12f, 0.18f);
                AddClick(b, 0.55f + k * 0.38f, 0.16f, 1600f);
            }
            AddNoise(b, seed, 0.05f, 500f, 0.5f);
            return b;
        }

        private static float[] SirenSamples(int seed)
        {
            float[] b = NewBuffer(3.2f);
            float phase = 0f;
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)SampleRate;
                float sweep = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 0.55f * t - 1.57f);
                float f = Mathf.Lerp(410f, 690f, sweep);
                phase += 2f * Mathf.PI * f / SampleRate;
                float env = Mathf.Clamp01(t / 0.15f) * Mathf.Clamp01((3.2f - t) / 0.35f);
                b[i] += (0.22f * Mathf.Sin(phase) + 0.08f * Mathf.Sin(phase * 2f)) * env;
            }
            return b;
        }

        private static float[] Spark(int seed)
        {
            float[] b = NewBuffer(0.9f);
            var rng = new System.Random(seed);
            for (int k = 0; k < 30; k++)
            {
                float t0 = (float)rng.NextDouble() * 0.8f;
                AddClick(b, t0, 0.10f + (float)rng.NextDouble() * 0.20f,
                         3000f + (float)rng.NextDouble() * 5000f);
            }
            AddNoiseBurst(b, 0.0f, 0.10f, 0.4f, 6000f);
            return b;
        }

        private static float[] Shovel(int seed)
        {
            float[] b = NewBuffer(0.9f);
            AddNoiseBurst(b, 0.02f, 0.30f, 0.22f, 3200f);
            for (int k = 0; k < 6; k++)
            {
                float t0 = 0.18f + k * 0.085f;
                AddClick(b, t0, 0.20f - k * 0.02f, 1800f + k * 120f);
            }
            AddNoiseBurst(b, 0.22f, 0.18f, 0.45f, 900f);
            return b;
        }

        // ============================================================ dsp

        private static float[] NewBuffer(float seconds)
        {
            return new float[Mathf.CeilToInt(seconds * SampleRate)];
        }

        private static void Normalize(float[] samples, float peak)
        {
            float max = 0.0001f;
            for (int i = 0; i < samples.Length; i++)
                max = Mathf.Max(max, Mathf.Abs(samples[i]));
            float gain = peak / max;
            for (int i = 0; i < samples.Length; i++)
                samples[i] *= gain;
        }

        /// <summary>Кроссфейд конца в начало — петля без щелчка.</summary>
        private static float[] Seamless(float[] samples, float fadeSeconds)
        {
            int fade = Mathf.Clamp((int)(fadeSeconds * SampleRate), 1,
                                   Mathf.Max(1, samples.Length / 4));
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                samples[i] = samples[i] * k + samples[samples.Length - fade + i] * (1f - k);
            }
            float[] result = new float[samples.Length - fade];
            Array.Copy(samples, fade, result, 0, result.Length);
            return result;
        }

        private static void AddNoise(float[] buffer, int seed, float amp, float cutoff, float smoothing)
        {
            var rng = new System.Random(seed);
            float state = 0f;
            float alpha = Mathf.Clamp01(cutoff / (SampleRate * 0.5f));
            for (int i = 0; i < buffer.Length; i++)
            {
                float white = (float)rng.NextDouble() * 2f - 1f;
                state += alpha * (white - state);
                buffer[i] += state * amp;
            }
        }

        private static void AddNoiseBurst(float[] buffer, float start, float amp,
                                          float duration, float cutoff)
        {
            var rng = new System.Random((int)(start * 10000f) + 17);
            int from = Mathf.Clamp((int)(start * SampleRate), 0, buffer.Length - 1);
            int count = Mathf.Min(buffer.Length - from, (int)(duration * SampleRate));
            float state = 0f;
            float alpha = Mathf.Clamp01(cutoff / (SampleRate * 0.5f));
            for (int i = 0; i < count; i++)
            {
                float white = (float)rng.NextDouble() * 2f - 1f;
                state += alpha * (white - state);
                float env = Mathf.Clamp01(1f - i / (float)count);
                buffer[from + i] += state * amp * env;
            }
        }

        private static void AddHiss(float[] buffer, float start, float amp, float duration)
        {
            AddNoiseBurst(buffer, start, amp, duration, 7000f);
        }

        private static void AddClick(float[] buffer, float start, float amp, float freq)
        {
            int from = (int)(start * SampleRate);
            int count = Mathf.Min(buffer.Length - from, 220);
            if (count <= 0) return;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 70f);
                buffer[from + i] += Mathf.Sin(2f * Mathf.PI * freq * t) * amp * env;
            }
        }

        private static void AddMode(float[] buffer, int from, float freq, float amp, float decay)
        {
            int count = Mathf.Min(buffer.Length - from, (int)(decay * 4f * SampleRate));
            if (count <= 0) return;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t / Mathf.Max(0.01f, decay));
                buffer[from + i] += Mathf.Sin(2f * Mathf.PI * freq * t) * amp * env;
            }
        }

        private static void Thump(float[] buffer, float start, float f0, float f1,
                                  float amp, float duration)
        {
            int from = (int)(start * SampleRate);
            int count = Mathf.Min(buffer.Length - from, (int)(duration * 3f * SampleRate));
            if (count <= 0) return;
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)count;
                float f = Mathf.Lerp(f0, f1, t);
                phase += 2f * Mathf.PI * f / SampleRate;
                float env = Mathf.Exp(-t * 5.5f) * Mathf.Clamp01(t * 60f);
                buffer[from + i] += Mathf.Sin(phase) * amp * env;
            }
        }

        private static void AddBubble(float[] buffer, float start, float freq, float amp)
        {
            int from = (int)(start * SampleRate);
            int count = Mathf.Min(buffer.Length - from, (int)(0.09f * SampleRate));
            if (count <= 0) return;
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)count;
                float f = freq * (1f + 0.35f * t);
                phase += 2f * Mathf.PI * f / SampleRate;
                float env = Mathf.Sin(t * Mathf.PI);
                buffer[from + i] += Mathf.Sin(phase) * amp * env;
            }
        }

        private static void AddChirp(float[] buffer, float start, float f0, float f1,
                                     float amp, float duration, float vib)
        {
            int from = (int)(start * SampleRate);
            int count = Mathf.Min(buffer.Length - from, (int)(duration * SampleRate));
            if (count <= 0) return;
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)count;
                float f = Mathf.Lerp(f0, f1, t);
                phase += 2f * Mathf.PI * f / SampleRate;
                float env = Mathf.Sin(t * Mathf.PI);
                buffer[from + i] += Mathf.Sin(phase) * amp * env *
                                     (0.7f + 0.3f * Mathf.Sin(t * vib * Mathf.PI * 2f));
            }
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
