// =====================================================================================
// GatherAudioBuilder.cs — процедурные звуки добычи (T-MINE-REV01, аудио)
// =====================================================================================
// Генерирует короткие one-shot WAV для разных материалов:
//   OreHeavy   — тяжёлый металлический удар по железной руде
//   OreBright  — звонкий удар по меди
//   Wood       — топор по тиковому дереву
//   Crystal    — молоток по кристаллу (высокий звон)
//   Antigrav   — низкий гул + электрический свист
// + complete / depleted / denied.
// Затем создаёт Resources/Audio/GatherSfxBank.asset и раскладывает _sfxKind по конфигам.
// Меню: ProjectC/Audio/Gather/Build Procedural Hit SFX.
// =====================================================================================

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.Audio;
using ProjectC.ResourceNode;
using UnityEditor;
using UnityEngine;

namespace ProjectC.Editor.Audio
{
    public static class GatherAudioBuilder
    {
        private const int SampleRate = 44100;
        private const string ClipsFolder = "Assets/_Project/Resources/Audio/Gather";
        private const string NodesFolder = "Assets/_Project/Resources/ResourceNodes";

        [MenuItem("ProjectC/Audio/Gather/Build Procedural Hit SFX", priority = 300)]
        public static void BuildMenu()
        {
            Debug.Log("[GatherAudioBuilder] " + ExecuteBuildAll());
        }

        [MenuItem("ProjectC/Audio/Gather/Verify Gather SFX", priority = 301)]
        public static void VerifyMenu()
        {
            Debug.Log("[GatherAudioBuilder][Verify] " + VerifyGatherSfx());
        }

        public static string ExecuteBuildAll()
        {
            EnsureFolder(ClipsFolder);

            int written = 0;
            written += WriteVariants("Gather_OreHeavy_Hit", 4, 101, OreHeavy);
            written += WriteVariants("Gather_OreBright_Hit", 4, 201, OreBright);
            written += WriteVariants("Gather_Wood_Chop", 4, 301, Wood);
            written += WriteVariants("Gather_Crystal_Hit", 4, 401, Crystal);
            written += WriteVariants("Gather_Antigrav_Hit", 3, 501, Antigrav);
            written += WriteVariants("Gather_Complete", 2, 601, Complete);
            written += WriteVariants("Gather_Depleted", 2, 701, Depleted);
            written += WriteVariants("Gather_Denied", 1, 801, Denied);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ApplyImportSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var bank = GatherSfxBank.LoadFromResources();
            AssignKinds();
            AssetDatabase.SaveAssets();

            int hitCount = bank != null
                ? bank.oreHeavyHits.Length + bank.oreBrightHits.Length + bank.woodHits.Length +
                  bank.crystalHits.Length + bank.antigravHits.Length
                : 0;
            return $"готово: WAV={written}, ударов={hitCount}, группировка по именам={(hitCount > 0 ? "OK" : "FAIL")}, " +
                   $"папка={ClipsFolder}";
        }

        public static string VerifyGatherSfx()
        {
            var bank = GatherSfxBank.LoadFromResources();
            if (bank == null || bank.IsEmpty) return "FAIL: клипы не найдены в Resources/" + GatherSfxBank.ResourceFolder;

            var errors = new List<string>();
            CheckSet("oreHeavy", bank.oreHeavyHits, 4, errors);
            CheckSet("oreBright", bank.oreBrightHits, 4, errors);
            CheckSet("wood", bank.woodHits, 4, errors);
            CheckSet("crystal", bank.crystalHits, 4, errors);
            CheckSet("antigrav", bank.antigravHits, 3, errors);
            CheckSet("complete", bank.completeClips, 2, errors);
            CheckSet("depleted", bank.depletedClips, 2, errors);
            CheckSet("denied", bank.deniedClips, 1, errors);

            string[] configs =
            {
                "ResourceNode_IronVein.asset",
                "ResourceNode_CopperVein.asset",
                "ResourceNode_Tree.asset",
                "ResourceNode_PlantHerb.asset",
                "ResourceNode_RawAntigrav.asset",
            };

            foreach (string file in configs)
            {
                var cfg = AssetDatabase.LoadAssetAtPath<ResourceNodeConfig>(NodesFolder + "/" + file);
                if (cfg == null) { errors.Add(file + ": конфиг не найден"); continue; }
                if (bank.GetHits(cfg.SfxKind) == null || bank.GetHits(cfg.SfxKind).Length == 0)
                    errors.Add(file + ": нет клипов для kind=" + cfg.SfxKind);
            }

            if (errors.Count > 0) return "FAIL: " + string.Join("; ", errors);
            return "ALL PASS! 19 ударов + 2 complete + 2 depleted + 1 denied; 5/5 конфигов привязаны к наборам клипов.";
        }

        private static void CheckSet(string label, AudioClip[] clips, int expected, List<string> errors)
        {
            if (clips == null || clips.Length != expected)
            {
                errors.Add($"{label}: клипов {clips?.Length ?? 0}, ожидалось {expected}");
                return;
            }

            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null) { errors.Add($"{label}[{i}]: null"); continue; }
                if (clips[i].length < 0.08f) errors.Add($"{label}[{i}] '{clips[i].name}': длительность {clips[i].length:F2}s");
            }
        }

        private static int WriteVariants(string prefix, int count, int seedBase, Func<int, float[]> generator)
        {
            for (int i = 0; i < count; i++)
            {
                int seed = seedBase + i;
                float[] samples = generator(seed);
                WriteWav($"{ClipsFolder}/{prefix}_{i + 1:00}.wav", samples);
            }
            return count;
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

                importer.forceToMono = true;
                importer.loadInBackground = false;

                var settings = importer.defaultSampleSettings;
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.PCM;
                settings.quality = 1f;
                settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                settings.preloadAudioData = true;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
            }
        }

        private static void AssignKinds()
        {
            AssignKind("ResourceNode_IronVein.asset", GatherSfxKind.OreHeavy);
            AssignKind("ResourceNode_CopperVein.asset", GatherSfxKind.OreBright);
            AssignKind("ResourceNode_Tree.asset", GatherSfxKind.Wood);
            AssignKind("ResourceNode_PlantHerb.asset", GatherSfxKind.Crystal);
            AssignKind("ResourceNode_RawAntigrav.asset", GatherSfxKind.Antigrav);
        }

        private static void AssignKind(string file, GatherSfxKind kind)
        {
            string path = NodesFolder + "/" + file;
            var cfg = AssetDatabase.LoadAssetAtPath<ResourceNodeConfig>(path);
            if (cfg == null) return;

            var so = new SerializedObject(cfg);
            var prop = so.FindProperty("_sfxKind");
            if (prop == null) return;
            prop.enumValueIndex = (int)kind;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(cfg);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            Directory.CreateDirectory(path);
            AssetDatabase.Refresh();
        }

        // ==========================================================
        // Синтез
        // ==========================================================

        private static float[] NewBuffer(float seconds)
            => new float[Mathf.Max(1, Mathf.CeilToInt(seconds * SampleRate))];

        private static float Jitter(System.Random rng, float amount)
            => 1f + (float)(rng.NextDouble() * 2.0 - 1.0) * amount;

        private static void AddMode(float[] buffer, float startSec, float freq, float amp, float decay,
            float phase = 0f, float attackSec = 0.002f)
        {
            int start = Mathf.Max(0, (int)(startSec * SampleRate));
            float w = 2f * Mathf.PI * Mathf.Max(20f, freq);
            for (int i = start; i < buffer.Length; i++)
            {
                float t = (i - start) / (float)SampleRate;
                float env = Mathf.Exp(-t * decay);
                if (attackSec > 0f) env *= Mathf.Clamp01(t / attackSec);
                buffer[i] += amp * env * Mathf.Sin(w * t + phase);
            }
        }

        private static void AddChirp(float[] buffer, float startSec, float freqFrom, float freqTo,
            float duration, float amp, float decay, float tremoloHz = 0f, float tremoloDepth = 0f)
        {
            int start = Mathf.Max(0, (int)(startSec * SampleRate));
            int length = Mathf.Min(buffer.Length - start, Mathf.Max(1, (int)(duration * SampleRate)));
            float phase = 0f;

            for (int n = 0; n < length; n++)
            {
                float t = n / (float)SampleRate;
                float k = Mathf.Clamp01(t / Mathf.Max(0.001f, duration));
                float freq = Mathf.Lerp(freqFrom, freqTo, k);
                phase += 2f * Mathf.PI * freq / SampleRate;

                float env = Mathf.Sin(Mathf.PI * k) * Mathf.Exp(-t * decay);
                if (tremoloHz > 0f)
                    env *= (1f - tremoloDepth) + tremoloDepth * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * tremoloHz * t));

                buffer[start + n] += amp * env * Mathf.Sin(phase);
            }
        }

        private static void AddNoise(float[] buffer, int seed, float startSec, float duration, float amp,
            float decay, float lowpassHz, float highpassHz, float attackSec = 0.001f)
        {
            int start = Mathf.Max(0, (int)(startSec * SampleRate));
            int length = Mathf.Min(buffer.Length - start, Mathf.Max(1, (int)(duration * SampleRate)));
            var rng = new System.Random(seed);

            float lp = 0f;
            float hpIn = 0f;
            float hpOut = 0f;
            float lpA = 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Max(20f, lowpassHz) / SampleRate);
            float hpA = 1f / (1f + 2f * Mathf.PI * Mathf.Max(20f, highpassHz) / SampleRate);
            float fadeOut = Mathf.Min(0.005f, duration * 0.25f);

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
                if (attackSec > 0f) env *= Mathf.Clamp01(t / attackSec);
                if (fadeOut > 0f) env *= Mathf.Clamp01((duration - t) / fadeOut);

                buffer[start + n] += amp * env * y;
            }
        }

        private static float[] Finish(float[] buffer, float peakTarget)
        {
            float peak = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                float s = (float)Math.Tanh(buffer[i] * 1.15f);
                buffer[i] = s;
                float a = Mathf.Abs(s);
                if (a > peak) peak = a;
            }

            if (peak > 0.0001f)
            {
                float scale = peakTarget / peak;
                for (int i = 0; i < buffer.Length; i++) buffer[i] *= scale;
            }

            // Мягкий fade-out, чтобы обрезка буфера не щёлкала.
            int fade = Mathf.Min(buffer.Length, SampleRate / 200);
            for (int i = 0; i < fade; i++)
                buffer[buffer.Length - 1 - i] *= i / (float)fade;

            return buffer;
        }

        private static void WriteWav(string path, float[] samples)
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
                writer.Write((short)1);              // PCM
                writer.Write((short)1);              // mono
                writer.Write(SampleRate);
                writer.Write(SampleRate * 2);        // byte rate
                writer.Write((short)2);              // block align
                writer.Write((short)16);             // bits
                writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                writer.Write(dataLength);

                for (int i = 0; i < samples.Length; i++)
                {
                    short value = (short)Mathf.Clamp(Mathf.Round(samples[i] * 32767f), -32768f, 32767f);
                    writer.Write(value);
                }
            }
        }

        // ==========================================================
        // Рецепты клипов
        // ==========================================================

        private static float[] OreHeavy(int seed)
        {
            var rng = new System.Random(seed * 7919 + 17);
            var buf = NewBuffer(0.55f);

            AddNoise(buf, seed + 1, 0f, 0.012f, 0.85f, 45f, 9000f, 1800f, 0.0005f);
            AddNoise(buf, seed + 2, 0f, 0.22f, 0.32f, 20f, 2600f, 220f, 0.002f);

            AddMode(buf, 0f, 92f * Jitter(rng, 0.05f), 0.55f, 13f, 0.3f);
            AddMode(buf, 0f, 205f * Jitter(rng, 0.05f), 0.34f, 17f, 1.1f);
            AddMode(buf, 0f, 418f * Jitter(rng, 0.05f), 0.22f, 24f, 2.2f);
            AddMode(buf, 0f, 1120f * Jitter(rng, 0.04f), 0.13f, 34f, 0.8f);
            AddMode(buf, 0f, 2280f * Jitter(rng, 0.04f), 0.07f, 50f, 1.7f);
            AddMode(buf, 0f, 3400f * Jitter(rng, 0.03f), 0.04f, 70f, 2.6f);

            return Finish(buf, 0.92f);
        }

        private static float[] OreBright(int seed)
        {
            var rng = new System.Random(seed * 7919 + 29);
            var buf = NewBuffer(0.62f);

            AddNoise(buf, seed + 1, 0f, 0.01f, 0.8f, 55f, 11000f, 2600f, 0.0004f);
            AddNoise(buf, seed + 2, 0f, 0.18f, 0.2f, 18f, 5200f, 500f, 0.002f);

            AddMode(buf, 0f, 158f * Jitter(rng, 0.05f), 0.42f, 10f, 0.4f);
            AddMode(buf, 0f, 524f * Jitter(rng, 0.04f), 0.32f, 12f, 1.3f);
            AddMode(buf, 0f, 1480f * Jitter(rng, 0.04f), 0.20f, 18f, 2.1f);
            AddMode(buf, 0f, 2950f * Jitter(rng, 0.03f), 0.11f, 27f, 0.9f);
            AddMode(buf, 0f, 4300f * Jitter(rng, 0.03f), 0.05f, 42f, 2.8f);

            return Finish(buf, 0.9f);
        }

        private static float[] Wood(int seed)
        {
            var rng = new System.Random(seed * 7919 + 41);
            var buf = NewBuffer(0.42f);

            AddNoise(buf, seed + 1, 0f, 0.03f, 0.45f, 60f, 7000f, 1100f, 0.0005f);
            AddNoise(buf, seed + 2, 0f, 0.2f, 0.38f, 19f, 1600f, 200f, 0.002f);

            AddMode(buf, 0f, 88f * Jitter(rng, 0.06f), 0.55f, 21f, 0.2f);
            AddMode(buf, 0f, 168f * Jitter(rng, 0.06f), 0.30f, 25f, 1.4f);
            AddMode(buf, 0f, 340f * Jitter(rng, 0.05f), 0.10f, 34f, 2.3f);
            AddChirp(buf, 0.01f, 360f * Jitter(rng, 0.05f), 235f, 0.09f, 0.12f, 8f);

            return Finish(buf, 0.88f);
        }

        private static float[] Crystal(int seed)
        {
            var rng = new System.Random(seed * 7919 + 53);
            var buf = NewBuffer(0.9f);

            AddNoise(buf, seed + 1, 0f, 0.008f, 0.5f, 55f, 14000f, 3200f, 0.0004f);
            AddNoise(buf, seed + 2, 0.01f, 0.3f, 0.12f, 8f, 16000f, 5200f, 0.001f);

            AddMode(buf, 0f, 1350f * Jitter(rng, 0.03f), 0.30f, 5.0f, 0.3f, 0.001f);
            AddMode(buf, 0f, 2150f * Jitter(rng, 0.03f), 0.26f, 6.0f, 1.2f, 0.001f);
            AddMode(buf, 0f, 3320f * Jitter(rng, 0.02f), 0.20f, 7.5f, 2.0f, 0.001f);
            AddMode(buf, 0f, 4680f * Jitter(rng, 0.02f), 0.12f, 10.5f, 0.8f, 0.001f);
            AddMode(buf, 0.01f, 6120f * Jitter(rng, 0.02f), 0.06f, 14f, 2.6f, 0.001f);

            return Finish(buf, 0.88f);
        }

        private static float[] Antigrav(int seed)
        {
            var rng = new System.Random(seed * 7919 + 67);
            var buf = NewBuffer(0.68f);

            AddMode(buf, 0f, 58f * Jitter(rng, 0.05f), 0.5f, 9f, 0.4f);
            AddMode(buf, 0f, 87f * Jitter(rng, 0.05f), 0.24f, 12f, 1.6f);
            AddChirp(buf, 0.005f, 150f, 820f * Jitter(rng, 0.04f), 0.3f, 0.22f, 5.5f, 24f, 0.35f);
            AddNoise(buf, seed + 1, 0.02f, 0.28f, 0.12f, 12f, 9000f, 2200f, 0.002f);

            return Finish(buf, 0.9f);
        }

        private static float[] Complete(int seed)
        {
            var buf = NewBuffer(0.55f);
            float detune = 1f + ((seed & 1) == 0 ? -0.012f : 0.012f);
            AddMode(buf, 0f, 740f * detune, 0.32f, 6f, 0.2f, 0.01f);
            AddMode(buf, 0.06f, 1110f * detune, 0.24f, 7f, 1.4f, 0.01f);
            AddMode(buf, 0.12f, 1480f * detune, 0.12f, 9f, 2.1f, 0.01f);
            AddNoise(buf, seed + 1, 0.03f, 0.22f, 0.05f, 9f, 14000f, 4800f, 0.002f);
            return Finish(buf, 0.72f);
        }

        private static float[] Depleted(int seed)
        {
            var rng = new System.Random(seed * 7919 + 79);
            var buf = NewBuffer(0.62f);

            AddMode(buf, 0f, 72f, 0.5f, 9f, 0.5f);
            AddMode(buf, 0f, 118f * Jitter(rng, 0.05f), 0.28f, 10f, 1.7f);
            AddNoise(buf, seed + 1, 0f, 0.48f, 0.32f, 6f, 1400f, 120f, 0.002f);

            for (int i = 0; i < 6; i++)
            {
                float start = 0.04f + (float)rng.NextDouble() * 0.4f;
                float amp = 0.06f + (float)rng.NextDouble() * 0.12f;
                AddNoise(buf, seed + 10 + i, start, 0.035f, amp, 55f, 6000f, 700f, 0.0005f);
            }

            return Finish(buf, 0.9f);
        }

        private static float[] Denied(int seed)
        {
            var buf = NewBuffer(0.26f);
            AddMode(buf, 0f, 132f, 0.4f, 24f, 0.3f);
            AddMode(buf, 0f, 265f, 0.18f, 30f, 1.5f);
            AddNoise(buf, seed + 1, 0f, 0.06f, 0.22f, 40f, 2600f, 380f, 0.0008f);
            return Finish(buf, 0.7f);
        }
    }
}
#endif
