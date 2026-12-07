// CommTowerAudioBuilder.cs (T-COMMT10)
// Меню: ProjectC/Stations/Comm Towers/2. Build Procedural SFX
// Ближний звуковой слой башен связи: 3 бесшовные петли (электрический гул,
// дизель-генератор, сервоприводы) и 5 акцентов (реле, горн, пар, скрип мачты,
// радиопомехи). Детерминированные seed'ы, 44.1 кГц mono PCM.

#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Stations.CommTowers
{
    public static class CommTowerAudioBuilder
    {
        private const int SampleRate = 44100;
        private const string ClipsFolder = "Assets/_Project/Resources/Audio/Machines/CommTowers";

        public const string HumLoop = "CommTower_Hum_Loop";
        public const string DieselLoop = "CommTower_Diesel_Loop";
        public const string ServoLoop = "CommTower_Servo_Loop";
        public const string RelayClack = "CommTower_Relay_Clack";
        public const string HornPing = "CommTower_Horn_Ping";
        public const string SteamHiss = "CommTower_Steam_Hiss";
        public const string MastCreak = "CommTower_Mast_Creak";
        public const string RadioStatic = "CommTower_Radio_Static";

        private static readonly string[] LoopClips = { HumLoop, DieselLoop, ServoLoop };
        private static readonly string[] OneShotClips =
            { RelayClack, HornPing, SteamHiss, MastCreak, RadioStatic };

        [MenuItem("ProjectC/Stations/Comm Towers/2. Build Procedural SFX", false, 352)]
        public static void BuildMenu()
        {
            Debug.Log("[CommTowerAudio] " + ExecuteBuildAll());
        }

        [MenuItem("ProjectC/Stations/Comm Towers/2b. Verify Procedural SFX", false, 353)]
        public static void VerifyMenu()
        {
            Debug.Log("[CommTowerAudio][Verify] " + VerifyClips());
        }

        public static string ExecuteBuildAll()
        {
            EnsureFolder(ClipsFolder);

            WriteWav(HumLoop, HumLoopClip(2101));
            WriteWav(DieselLoop, DieselLoopClip(2213));
            WriteWav(ServoLoop, ServoLoopClip(2327));
            WriteWav(RelayClack, RelayClackClip(2439));
            WriteWav(HornPing, HornPingClip(2543));
            WriteWav(SteamHiss, SteamHissClip(2657));
            WriteWav(MastCreak, MastCreakClip(2777));
            WriteWav(RadioStatic, RadioStaticClip(2887));

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ApplyImportSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            return $"готово: 3 петли + 5 акцентов, папка={ClipsFolder}";
        }

        public static string VerifyClips()
        {
            var errors = new System.Collections.Generic.List<string>();
            foreach (string name in LoopClips) CheckClip(name, 8f, errors);
            foreach (string name in OneShotClips) CheckClip(name, 0.8f, errors);
            if (errors.Count > 0) return "FAIL: " + string.Join("; ", errors);
            return "ALL PASS! 3 петли + 5 акцентов на месте.";
        }

        private static void CheckClip(string name, float minLength,
            System.Collections.Generic.List<string> errors)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ClipsFolder + "/" + name + ".wav");
            if (clip == null) { errors.Add(name + ": нет клипа"); return; }
            if (clip.length < minLength)
                errors.Add($"{name}: {clip.length:F2}s < {minLength:F2}s");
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
                settings.loadType = loop ? AudioClipLoadType.CompressedInMemory
                                         : AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = loop ? AudioCompressionFormat.Vorbis
                                                  : AudioCompressionFormat.PCM;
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

        private static float[] HumLoopClip(int seed)
        {
            var buffer = NewBuffer(10f);
            AddTone(buffer, 0f, 10f, 50f, 0.34f, 0.12f, 0f);
            AddTone(buffer, 0f, 10f, 100f, 0.22f, 0.12f, 0f);
            AddTone(buffer, 0f, 10f, 200f, 0.12f, 0.12f, 0f, 5.0f, 0.012f);
            AddTone(buffer, 0f, 10f, 400f, 0.06f, 0.12f, 0f, 6.4f, 0.018f);
            AddTone(buffer, 0f, 10f, 800f, 0.03f, 0.12f, 0f, 7.1f, 0.024f);
            AddNoise(buffer, seed, 0f, 10f, 0.09f, 1800f, 120f, 0.1f, 0f);
            AddNoise(buffer, seed + 2, 0f, 10f, 0.035f, 5200f, 900f, 0.1f, 0f);
            ApplySlowMod(buffer, 0.11f, 0.16f);
            return Seamless(Normalize(buffer, 0.56f), 0.8f);
        }

        private static float[] DieselLoopClip(int seed)
        {
            var buffer = NewBuffer(12f);
            AddTone(buffer, 0f, 12f, 36f, 0.36f, 0.1f, 0f);
            AddTone(buffer, 0f, 12f, 72f, 0.24f, 0.1f, 0f);
            AddTone(buffer, 0f, 12f, 144f, 0.13f, 0.1f, 0f);
            AddTone(buffer, 0f, 12f, 288f, 0.06f, 0.1f, 0f, 3.6f, 0.014f);
            AddNoise(buffer, seed, 0f, 12f, 0.26f, 260f, 30f, 0.08f, 0f);
            AddNoise(buffer, seed + 1, 0f, 12f, 0.07f, 1400f, 240f, 0.08f, 0f);
            ApplyEngineMod(buffer, 7.8f, 0.3f);
            ApplySlowMod(buffer, 0.08f, 0.2f);
            return Seamless(Normalize(buffer, 0.60f), 0.9f);
        }

        private static float[] ServoLoopClip(int seed)
        {
            var buffer = NewBuffer(12f);
            AddTone(buffer, 0f, 12f, 48f, 0.32f, 0.08f, 0f);
            AddTone(buffer, 0f, 12f, 96f, 0.18f, 0.08f, 0f);
            AddTone(buffer, 0f, 12f, 192f, 0.10f, 0.08f, 0f, 5.2f, 0.016f);
            AddTone(buffer, 0f, 12f, 384f, 0.06f, 0.08f, 0f, 6.0f, 0.024f);
            AddTone(buffer, 0f, 12f, 780f, 0.04f, 0.08f, 0f, 6.8f, 0.032f);
            AddTone(buffer, 0f, 12f, 1560f, 0.016f, 0.08f, 0f, 7.4f, 0.02f);
            AddNoise(buffer, seed, 0f, 12f, 0.09f, 2200f, 160f, 0.06f, 0f);
            AddNoise(buffer, seed + 3, 0f, 12f, 0.045f, 4800f, 800f, 0.06f, 0f);
            ApplySlowMod(buffer, 0.12f, 0.15f);
            return Seamless(Normalize(buffer, 0.55f), 0.8f);
        }

        private static float[] RelayClackClip(int seed)
        {
            var buffer = NewBuffer(1.05f);
            for (int i = 0; i < 3; i++)
            {
                float t = i * 0.055f;
                AddNoise(buffer, seed + i, t, 0.022f, 0.72f - i * 0.1f, 10500f, 2200f,
                         0.0005f, 44f);
                AddTone(buffer, t, 0.30f, 92f + i * 14f, 0.48f - i * 0.08f, 0.001f, 12f);
                AddTone(buffer, t, 0.36f, 276f + i * 30f, 0.30f, 0.001f, 16f);
                AddTone(buffer, t, 0.28f, 980f + i * 90f, 0.18f, 0.0008f, 24f);
            }
            return Finish(buffer, 0.94f);
        }

        private static float[] HornPingClip(int seed)
        {
            var buffer = NewBuffer(2.6f);
            AddTone(buffer, 0f, 1.15f, 98f, 0.52f, 0.045f, 3.2f);
            AddTone(buffer, 0f, 1.15f, 196f, 0.34f, 0.045f, 3.4f);
            AddTone(buffer, 0f, 1.15f, 294f, 0.22f, 0.045f, 3.8f);
            AddTone(buffer, 0f, 1.15f, 392f, 0.12f, 0.045f, 4.2f);
            AddNoise(buffer, seed, 0f, 0.06f, 0.30f, 9000f, 1200f, 0.001f, 30f);
            AddTone(buffer, 0.42f, 2.0f, 98f, 0.20f, 0.10f, 2.6f);
            AddTone(buffer, 0.42f, 2.0f, 196f, 0.13f, 0.10f, 2.8f);
            AddTone(buffer, 0.42f, 2.0f, 294f, 0.08f, 0.10f, 3.0f);
            return Finish(buffer, 0.88f);
        }

        private static float[] SteamHissClip(int seed)
        {
            var buffer = NewBuffer(2.7f);
            AddNoise(buffer, seed, 0f, 0.05f, 0.55f, 12000f, 1800f, 0.001f, 38f);
            AddNoise(buffer, seed + 1, 0.01f, 2.55f, 0.84f, 9000f, 1400f, 0.014f, 2.4f);
            AddNoise(buffer, seed + 2, 0.03f, 1.9f, 0.24f, 4200f, 800f, 0.02f, 4.0f);
            AddTone(buffer, 0f, 0.5f, 64f, 0.48f, 0.002f, 10f);
            AddTone(buffer, 0.04f, 0.9f, 1480f, 0.08f, 0.004f, 6f);
            return Finish(buffer, 0.90f);
        }

        private static float[] MastCreakClip(int seed)
        {
            var buffer = NewBuffer(2.3f);
            AddSweep(buffer, 0.05f, 1.5f, 152f, 286f, 0.30f, 0.09f, 0.36f, 5.5f, 0.05f, 7.0f, 0.5f);
            AddSweep(buffer, 0.12f, 1.35f, 300f, 210f, 0.18f, 0.11f, 0.42f, 4.4f, 0.03f, 6.0f, 0.4f);
            AddTone(buffer, 0.04f, 1.6f, 88f, 0.2f, 0.08f, 0.4f);
            AddNoise(buffer, seed, 0.02f, 2.0f, 0.18f, 3000f, 600f, 0.05f, 0.32f);
            AddTone(buffer, 0.5f, 0.5f, 820f, 0.08f, 0.004f, 9f);
            return Finish(buffer, 0.78f);
        }

        private static float[] RadioStaticClip(int seed)
        {
            var buffer = NewBuffer(3.2f);
            AddNoise(buffer, seed, 0f, 3.1f, 0.15f, 5200f, 1000f, 0.01f, 0.3f);
            var rng = new System.Random(seed);
            for (int i = 0; i < 6; i++)
            {
                float start = 0.08f + (float)rng.NextDouble() * 2.8f;
                float duration = 0.04f + (float)rng.NextDouble() * 0.16f;
                AddNoise(buffer, seed + 10 + i, start, duration,
                         0.28f + (float)rng.NextDouble() * 0.2f, 6000f, 900f, 0.002f, 8f);
            }
            AddTone(buffer, 0.14f, 0.10f, 940f, 0.15f, 0.003f, 16f);
            AddTone(buffer, 0.46f, 0.08f, 1240f, 0.13f, 0.003f, 18f);
            AddTone(buffer, 0.86f, 0.11f, 880f, 0.14f, 0.003f, 15f);
            AddTone(buffer, 1.52f, 0.09f, 1520f, 0.11f, 0.003f, 20f);
            AddTone(buffer, 2.26f, 0.12f, 1060f, 0.13f, 0.003f, 17f);
            AddTone(buffer, 0f, 3.0f, 120f, 0.05f, 0.04f, 0.5f);
            return Finish(buffer, 0.70f);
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
                    short value = (short)Mathf.Clamp(Mathf.Round(samples[i] * 32767f),
                                                    -32768f, 32767f);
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
