// SatelliteDishAudioBuilder.cs (T-SATD01)
// Меню: ProjectC/Stations/Satellite Dish/1. Build Procedural SFX
// Генерирует ближний звуковой слой коммуникационной тарелки: три бесшовные
// петли (сервоприводы, машинный зал, пар) и четыре акцента (лязг редуктора,
// сброс пара, радиопомехи, скрип конструкции). Детерминированные seed'ы,
// 44.1 кГц mono PCM.

#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Stations.SatelliteDish
{
    public static class SatelliteDishAudioBuilder
    {
        private const int SampleRate = 44100;
        private const string ClipsFolder = "Assets/_Project/Resources/Audio/Machines/SatelliteDish";

        private const string ServoLoop = "SatelliteDish_Servo_Loop";
        private const string MachineryLoop = "SatelliteDish_Machinery_Loop";
        private const string SteamLoop = "SatelliteDish_Steam_Loop";
        private const string GearClank = "SatelliteDish_Gear_Clank";
        private const string SteamVent = "SatelliteDish_Steam_Vent";
        private const string RadioStatic = "SatelliteDish_Radio_Static";
        private const string StructureCreak = "SatelliteDish_Structure_Creak";

        private static readonly string[] LoopClips = { ServoLoop, MachineryLoop, SteamLoop };
        private static readonly string[] OneShotClips = { GearClank, SteamVent, RadioStatic, StructureCreak };

        [MenuItem("ProjectC/Stations/Satellite Dish/1. Build Procedural SFX", false, 330)]
        public static void BuildMenu()
        {
            Debug.Log("[SatelliteDishAudio] " + ExecuteBuildAll());
        }

        [MenuItem("ProjectC/Stations/Satellite Dish/1b. Verify Procedural SFX", false, 331)]
        public static void VerifyMenu()
        {
            Debug.Log("[SatelliteDishAudio][Verify] " + VerifyClips());
        }

        public static string ExecuteBuildAll()
        {
            EnsureFolder(ClipsFolder);

            WriteWav(ServoLoop, ServoLoopClip(1101));
            WriteWav(MachineryLoop, MachineryLoopClip(1213));
            WriteWav(SteamLoop, SteamLoopClip(1327));
            WriteWav(GearClank, GearClankClip(1439));
            WriteWav(SteamVent, SteamVentClip(1543));
            WriteWav(RadioStatic, RadioStaticClip(1657));
            WriteWav(StructureCreak, StructureCreakClip(1777));

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ApplyImportSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            return $"готово: 3 петли + 4 акцента, папка={ClipsFolder}";
        }

        public static string VerifyClips()
        {
            var errors = new System.Collections.Generic.List<string>();
            foreach (string name in LoopClips) CheckClip(name, 8f, errors);
            foreach (string name in OneShotClips) CheckClip(name, 0.8f, errors);

            if (errors.Count > 0) return "FAIL: " + string.Join("; ", errors);
            return "ALL PASS! 3 бесшовные петли + 4 акцента на месте.";
        }

        private static void CheckClip(string name, float minLength, System.Collections.Generic.List<string> errors)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ClipsFolder + "/" + name + ".wav");
            if (clip == null) { errors.Add(name + ": нет клипа"); return; }
            if (clip.length < minLength)
                errors.Add($"{name}: длительность {clip.length:F2}s < {minLength:F2}s");
        }

        private static void WriteWav(string name, float[] samples)
        {
            WriteWavFile(ClipsFolder + "/" + name + ".wav", samples);
        }

        private static void ApplyImportSettings()
        {
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { ClipsFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) continue;

                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;

                bool loop = Array.IndexOf(LoopClips, Path.GetFileNameWithoutExtension(path)) >= 0;
                importer.forceToMono = true;
                importer.loadInBackground = loop;

                var settings = importer.defaultSampleSettings;
                settings.loadType = loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = loop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.PCM;
                settings.quality = loop ? 0.72f : 1f;
                settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                settings.preloadAudioData = true;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
            }
        }

        // ==========================================================
        // Рецепты
        // ==========================================================

        private static float[] ServoLoopClip(int seed)
        {
            var buffer = NewBuffer(12f);
            AddTone(buffer, 0f, 12f, 48.0f, 0.34f, 0.08f, 0f);
            AddTone(buffer, 0f, 12f, 96.0f, 0.20f, 0.08f, 0f);
            AddTone(buffer, 0f, 12f, 192.0f, 0.12f, 0.08f, 0f, 5.5f, 0.018f);
            AddTone(buffer, 0f, 12f, 384.0f, 0.075f, 0.08f, 0f, 6.2f, 0.026f);
            AddTone(buffer, 0f, 12f, 780.0f, 0.045f, 0.08f, 0f, 7.0f, 0.035f);
            AddTone(buffer, 0f, 12f, 1560.0f, 0.018f, 0.08f, 0f, 7.6f, 0.020f);
            AddNoise(buffer, seed, 0f, 12f, 0.10f, 1800f, 120f, 0.05f, 0f);
            AddNoise(buffer, seed + 3, 0f, 12f, 0.055f, 4600f, 900f, 0.05f, 0f);
            ApplySlowMod(buffer, 0.13f, 0.14f);
            return Seamless(Normalize(buffer, 0.58f), 0.8f);
        }

        private static float[] MachineryLoopClip(int seed)
        {
            var buffer = NewBuffer(12f);
            AddTone(buffer, 0f, 12f, 36.0f, 0.34f, 0.10f, 0f);
            AddTone(buffer, 0f, 12f, 72.0f, 0.22f, 0.10f, 0f);
            AddTone(buffer, 0f, 12f, 144.0f, 0.12f, 0.10f, 0f);
            AddTone(buffer, 0f, 12f, 288.0f, 0.06f, 0.10f, 0f, 3.4f, 0.012f);
            AddNoise(buffer, seed, 0f, 12f, 0.24f, 240f, 28f, 0.06f, 0f);
            AddNoise(buffer, seed + 1, 0f, 12f, 0.06f, 1200f, 220f, 0.06f, 0f);
            ApplyEngineMod(buffer, 7.2f, 0.28f);
            ApplySlowMod(buffer, 0.09f, 0.18f);
            return Seamless(Normalize(buffer, 0.60f), 0.9f);
        }

        private static float[] SteamLoopClip(int seed)
        {
            var buffer = NewBuffer(10f);
            AddNoise(buffer, seed, 0f, 10f, 0.34f, 9000f, 2100f, 0.08f, 0f);
            AddNoise(buffer, seed + 1, 0f, 10f, 0.14f, 4200f, 1200f, 0.08f, 0f);
            AddNoise(buffer, seed + 2, 0f, 10f, 0.10f, 500f, 35f, 0.08f, 0f);
            AddTone(buffer, 0f, 10f, 54.0f, 0.16f, 0.1f, 0f);
            AddTone(buffer, 0f, 10f, 108.0f, 0.07f, 0.1f, 0f);
            ApplySlowMod(buffer, 0.07f, 0.20f);
            return Seamless(Normalize(buffer, 0.52f), 0.7f);
        }

        private static float[] GearClankClip(int seed)
        {
            var buffer = NewBuffer(1.25f);
            AddNoise(buffer, seed, 0f, 0.024f, 0.78f, 11000f, 2400f, 0.0004f, 44f);
            AddNoise(buffer, seed + 1, 0f, 0.36f, 0.30f, 2900f, 150f, 0.002f, 15f);
            AddTone(buffer, 0f, 0.62f, 92f, 0.52f, 0.001f, 10f);
            AddTone(buffer, 0f, 0.72f, 276f, 0.36f, 0.001f, 13f);
            AddTone(buffer, 0f, 0.62f, 644f, 0.26f, 0.0008f, 19f);
            AddTone(buffer, 0f, 0.48f, 1380f, 0.16f, 0.0006f, 28f);
            AddTone(buffer, 0f, 0.32f, 2600f, 0.08f, 0.0005f, 42f);
            return Finish(buffer, 0.96f);
        }

        private static float[] SteamVentClip(int seed)
        {
            var buffer = NewBuffer(2.6f);
            AddNoise(buffer, seed, 0f, 0.05f, 0.55f, 12000f, 1800f, 0.001f, 38f);
            AddNoise(buffer, seed + 1, 0.01f, 2.45f, 0.86f, 9000f, 1500f, 0.012f, 2.8f);
            AddNoise(buffer, seed + 2, 0.02f, 1.8f, 0.24f, 4200f, 800f, 0.02f, 4.4f);
            AddTone(buffer, 0f, 0.55f, 64f, 0.52f, 0.002f, 10f);
            AddTone(buffer, 0.04f, 0.9f, 1480f, 0.09f, 0.004f, 6f);
            return Finish(buffer, 0.92f);
        }

        private static float[] RadioStaticClip(int seed)
        {
            var buffer = NewBuffer(3.4f);
            AddNoise(buffer, seed, 0f, 3.3f, 0.16f, 5200f, 1100f, 0.01f, 0.4f);
            var rng = new System.Random(seed);
            for (int i = 0; i < 7; i++)
            {
                float start = 0.10f + (float)rng.NextDouble() * 2.95f;
                float duration = 0.04f + (float)rng.NextDouble() * 0.18f;
                AddNoise(buffer, seed + 10 + i, start, duration, 0.30f + (float)rng.NextDouble() * 0.22f,
                         6000f, 900f, 0.002f, 8f);
            }

            AddTone(buffer, 0.16f, 0.11f, 940f, 0.16f, 0.003f, 16f);
            AddTone(buffer, 0.42f, 0.08f, 1240f, 0.14f, 0.003f, 18f);
            AddTone(buffer, 0.72f, 0.13f, 880f, 0.15f, 0.003f, 15f);
            AddTone(buffer, 1.34f, 0.09f, 1520f, 0.12f, 0.003f, 20f);
            AddTone(buffer, 2.10f, 0.12f, 1060f, 0.15f, 0.003f, 17f);
            AddTone(buffer, 2.55f, 0.08f, 1680f, 0.10f, 0.003f, 22f);
            AddTone(buffer, 0f, 3.2f, 120f, 0.06f, 0.04f, 0.5f);
            return Finish(buffer, 0.72f);
        }

        private static float[] StructureCreakClip(int seed)
        {
            var buffer = NewBuffer(2.4f);
            AddSweep(buffer, 0.05f, 1.55f, 168f, 286f, 0.30f, 0.10f, 0.35f, 5.8f, 0.045f, 7.5f, 0.55f);
            AddSweep(buffer, 0.10f, 1.42f, 296f, 224f, 0.18f, 0.12f, 0.42f, 4.6f, 0.032f, 6.2f, 0.45f);
            AddTone(buffer, 0.04f, 1.7f, 92f, 0.20f, 0.08f, 0.45f, 0.0f, 0.0f);
            AddNoise(buffer, seed, 0.02f, 2.1f, 0.20f, 3200f, 620f, 0.05f, 0.35f);
            AddTone(buffer, 0.52f, 0.55f, 820f, 0.09f, 0.004f, 9f);
            return Finish(buffer, 0.80f);
        }

        // ==========================================================
        // Синтез
        // ==========================================================

        private static float[] NewBuffer(float seconds)
            => new float[Mathf.Max(1, Mathf.CeilToInt(seconds * SampleRate))];

        private static void AddTone(float[] buffer, float startSec, float durationSec, float freq,
                                    float amp, float attackSec, float decay, float vibratoHz = 0f,
                                    float vibratoDepth = 0f)
        {
            int start = Mathf.Max(0, (int)(startSec * SampleRate));
            int length = Mathf.Min(buffer.Length - start, Mathf.Max(1, (int)(durationSec * SampleRate)));
            float phase = 0f;

            for (int n = 0; n < length; n++)
            {
                float t = n / (float)SampleRate;
                float freqNow = freq * (1f + vibratoDepth * Mathf.Sin(2f * Mathf.PI * vibratoHz * t));
                phase += 2f * Mathf.PI * Mathf.Max(10f, freqNow) / SampleRate;

                float env = attackSec > 0f ? Mathf.Clamp01(t / attackSec) : 1f;
                if (decay > 0f) env *= Mathf.Exp(-t * decay);
                env *= Mathf.Clamp01((durationSec - t) / 0.008f);
                buffer[start + n] += amp * env * Mathf.Sin(phase);
            }
        }

        private static void AddSweep(float[] buffer, float startSec, float durationSec,
                                     float freqFrom, float freqTo, float amp, float attackSec,
                                     float decay, float vibratoHz = 0f, float vibratoDepth = 0f,
                                     float tremoloHz = 0f, float tremoloDepth = 0f)
        {
            int start = Mathf.Max(0, (int)(startSec * SampleRate));
            int length = Mathf.Min(buffer.Length - start, Mathf.Max(1, (int)(durationSec * SampleRate)));
            float phase = 0f;

            for (int n = 0; n < length; n++)
            {
                float t = n / (float)SampleRate;
                float k = Mathf.Clamp01(t / Mathf.Max(0.001f, durationSec));
                float freq = Mathf.Lerp(freqFrom, freqTo, k);
                freq *= 1f + vibratoDepth * Mathf.Sin(2f * Mathf.PI * vibratoHz * t);
                phase += 2f * Mathf.PI * Mathf.Max(10f, freq) / SampleRate;

                float env = attackSec > 0f ? Mathf.Clamp01(t / attackSec) : 1f;
                if (decay > 0f) env *= Mathf.Exp(-t * decay);
                env *= Mathf.Clamp01((durationSec - t) / 0.008f);
                if (tremoloHz > 0f)
                    env *= (1f - tremoloDepth) + tremoloDepth *
                           (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * tremoloHz * t));
                buffer[start + n] += amp * env * Mathf.Sin(phase);
            }
        }

        private static void AddNoise(float[] buffer, int seed, float startSec, float durationSec,
                                     float amp, float lowpassHz, float highpassHz,
                                     float attackSec, float decay)
        {
            int start = Mathf.Max(0, (int)(startSec * SampleRate));
            int length = Mathf.Min(buffer.Length - start, Mathf.Max(1, (int)(durationSec * SampleRate)));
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
                float env = attackSec > 0f ? Mathf.Clamp01(t / attackSec) : 1f;
                if (decay > 0f) env *= Mathf.Exp(-t * decay);
                env *= Mathf.Clamp01((durationSec - t) / 0.008f);
                buffer[start + n] += amp * env * y;
            }
        }

        private static void ApplySlowMod(float[] buffer, float hz, float depth)
        {
            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float mod = 1f - depth + depth * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * hz * t));
                buffer[i] *= mod;
            }
        }

        private static void ApplyEngineMod(float[] buffer, float hz, float depth)
        {
            for (int i = 0; i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate;
                float mod = 1f - depth + depth * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * hz * t));
                buffer[i] *= mod;
            }
        }

        private static float[] Normalize(float[] buffer, float peakTarget)
        {
            float peak = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                float a = Mathf.Abs(buffer[i]);
                if (a > peak) peak = a;
            }
            if (peak > 0.0001f)
            {
                float scale = peakTarget / peak;
                for (int i = 0; i < buffer.Length; i++) buffer[i] *= scale;
            }
            return buffer;
        }

        private static float[] Seamless(float[] buffer, float fadeSeconds)
        {
            int fade = Mathf.Clamp((int)(fadeSeconds * SampleRate), 1, buffer.Length / 3);
            int length = buffer.Length - fade;
            var loop = new float[length];
            Array.Copy(buffer, loop, length);

            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                loop[i] = buffer[i] * k + buffer[length + i] * (1f - k);
            }
            return loop;
        }

        private static float[] Finish(float[] buffer, float peakTarget)
        {
            for (int i = 0; i < buffer.Length; i++)
                buffer[i] = (float)Math.Tanh(buffer[i] * 1.15f);

            Normalize(buffer, peakTarget);

            int fade = Mathf.Min(buffer.Length, SampleRate / 250);
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                buffer[buffer.Length - 1 - i] *= k;
                buffer[i] *= k;
            }
            return buffer;
        }

        private static void WriteWavFile(string path, float[] samples)
        {
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var writer = new BinaryWriter(stream))
            {
                int dataLength = samples.Length * 2;
                writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + dataLength);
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
                writer.Write(dataLength);

                for (int i = 0; i < samples.Length; i++)
                {
                    short value = (short)Mathf.Clamp(Mathf.Round(samples[i] * 32767f), -32768f, 32767f);
                    writer.Write(value);
                }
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
