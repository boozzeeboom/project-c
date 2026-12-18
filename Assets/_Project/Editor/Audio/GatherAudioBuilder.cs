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
            written += WriteVariants("Gather_Break_OreHeavy", 2, 111, BreakHeavy);
            written += WriteVariants("Gather_Break_OreBright", 2, 211, BreakBright);
            written += WriteVariants("Gather_Break_Wood", 2, 311, BreakWood);
            written += WriteVariants("Gather_Break_Crystal", 2, 411, BreakCrystal);
            written += WriteVariants("Gather_Break_Antigrav", 2, 511, BreakAntigrav);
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
            int breakCount = bank != null
                ? bank.oreHeavyBreaks.Length + bank.oreBrightBreaks.Length + bank.woodBreaks.Length +
                  bank.crystalBreaks.Length + bank.antigravBreaks.Length
                : 0;
            return $"готово: WAV={written}, ударов={hitCount}, разрушений={breakCount}, группировка по именам={(hitCount > 0 ? "OK" : "FAIL")}, " +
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
            CheckSet("breakHeavy", bank.oreHeavyBreaks, 2, errors);
            CheckSet("breakBright", bank.oreBrightBreaks, 2, errors);
            CheckSet("breakWood", bank.woodBreaks, 2, errors);
            CheckSet("breakCrystal", bank.crystalBreaks, 2, errors);
            CheckSet("breakAntigrav", bank.antigravBreaks, 2, errors);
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
                if (bank.GetBreaks(cfg.SfxKind) == null || bank.GetBreaks(cfg.SfxKind).Length == 0)
                    errors.Add(file + ": нет клипов разрушения для kind=" + cfg.SfxKind);
            }

            if (errors.Count > 0) return "FAIL: " + string.Join("; ", errors);
            return "ALL PASS! 19 ударов + 10 разрушений + 2 complete + 2 depleted + 1 denied; 5/5 конфигов привязаны к наборам клипов.";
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

        // T-VOX32c: сухой каменный удар кирки — короткий транзиент + быстро гаснущий «стук»
        // и звонкий клац, БЕЗ длинных низких синус-мод (92/205/418 Hz давали «удар по бочке»).
        private static float[] OreHeavy(int seed)
        {
            var rng = new System.Random(seed * 7919 + 17);
            var buf = NewBuffer(0.22f);

            AddNoise(buf, seed + 1, 0f, 0.006f, 0.95f, 140f, 12000f, 2400f, 0.0002f);
            AddNoise(buf, seed + 2, 0f, 0.085f, 0.55f, 52f, 5200f, 700f, 0.0004f);
            AddNoise(buf, seed + 3, 0f, 0.15f, 0.16f, 28f, 2400f, 300f, 0.001f);

            AddMode(buf, 0f, 240f * Jitter(rng, 0.08f), 0.24f, 95f, 0.4f, 0.0004f);
            AddMode(buf, 0f, 520f * Jitter(rng, 0.07f), 0.18f, 110f, 1.1f, 0.0004f);
            AddMode(buf, 0f, 1750f * Jitter(rng, 0.05f), 0.12f, 85f, 0.6f, 0.0004f);
            AddMode(buf, 0f, 3100f * Jitter(rng, 0.05f), 0.07f, 105f, 1.6f, 0.0004f);
            AddMode(buf, 0f, 4900f * Jitter(rng, 0.04f), 0.03f, 130f, 2.4f, 0.0004f);

            return Finish(buf, 0.86f);
        }

        // T-VOX32c: звонкий рудный «клик» без долгих низких резонансов.
        private static float[] OreBright(int seed)
        {
            var rng = new System.Random(seed * 7919 + 29);
            var buf = NewBuffer(0.24f);

            AddNoise(buf, seed + 1, 0f, 0.006f, 0.9f, 140f, 14000f, 2800f, 0.0002f);
            AddNoise(buf, seed + 2, 0f, 0.08f, 0.4f, 48f, 7000f, 900f, 0.0004f);

            AddMode(buf, 0f, 420f * Jitter(rng, 0.07f), 0.18f, 85f, 0.4f, 0.0004f);
            AddMode(buf, 0f, 980f * Jitter(rng, 0.05f), 0.18f, 75f, 1.2f, 0.0004f);
            AddMode(buf, 0f, 1920f * Jitter(rng, 0.05f), 0.14f, 70f, 0.7f, 0.0004f);
            AddMode(buf, 0f, 3400f * Jitter(rng, 0.04f), 0.08f, 95f, 1.8f, 0.0004f);
            AddMode(buf, 0f, 5200f * Jitter(rng, 0.04f), 0.04f, 120f, 2.5f, 0.0004f);

            return Finish(buf, 0.86f);
        }

        // T-VOX32c: деревянный «тук» топора — короткие моды и очень короткий chirp, без «бочки».
        private static float[] Wood(int seed)
        {
            var rng = new System.Random(seed * 7919 + 41);
            var buf = NewBuffer(0.2f);

            AddNoise(buf, seed + 1, 0f, 0.018f, 0.7f, 95f, 8000f, 1200f, 0.0003f);
            AddNoise(buf, seed + 2, 0f, 0.08f, 0.3f, 42f, 2800f, 400f, 0.0005f);

            AddMode(buf, 0f, 260f * Jitter(rng, 0.08f), 0.26f, 78f, 0.3f, 0.0004f);
            AddMode(buf, 0f, 470f * Jitter(rng, 0.07f), 0.18f, 92f, 1.2f, 0.0004f);
            AddChirp(buf, 0f, 520f * Jitter(rng, 0.05f), 330f, 0.035f, 0.16f, 70f);

            return Finish(buf, 0.84f);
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

        // T-VOX32c: осыпание — сухой треск породы, без низкого «барабана» (72/118 Hz).
        private static float[] Depleted(int seed)
        {
            var rng = new System.Random(seed * 7919 + 79);
            var buf = NewBuffer(0.5f);

            AddNoise(buf, seed + 1, 0f, 0.36f, 0.34f, 9f, 1800f, 180f, 0.002f);
            AddMode(buf, 0f, 150f, 0.18f, 32f, 0.4f);

            for (int i = 0; i < 7; i++)
            {
                float start = 0.02f + (float)rng.NextDouble() * 0.32f;
                float amp = 0.07f + (float)rng.NextDouble() * 0.12f;
                AddNoise(buf, seed + 10 + i, start, 0.03f, amp, 80f, 6500f, 800f, 0.0004f);
            }

            return Finish(buf, 0.82f);
        }

        // T-VOX32d: негромкий сухой звук разрушения блока в конце добычи.
        // Камень/тяжёлые руды: короткий треск + осыпающиеся клики обломков, без низкого «бочки».
        private static float[] BreakHeavy(int seed)
        {
            var rng = new System.Random(seed * 7919 + 97);
            var buf = NewBuffer(0.34f);

            AddNoise(buf, seed + 1, 0f, 0.03f, 0.55f, 95f, 6500f, 900f, 0.0005f);
            AddNoise(buf, seed + 2, 0.004f, 0.22f, 0.38f, 16f, 1800f, 160f, 0.002f);
            AddNoise(buf, seed + 3, 0.004f, 0.06f, 0.28f, 55f, 700f, 110f, 0.001f);

            for (int i = 0; i < 5; i++)
            {
                float start = 0.03f + (float)rng.NextDouble() * 0.17f;
                float amp = 0.08f + (float)rng.NextDouble() * 0.08f;
                AddNoise(buf, seed + 10 + i, start, 0.018f, amp, 120f, 7000f, 1000f, 0.0004f);
            }

            return Finish(buf, 0.82f);
        }

        // T-VOX32d: разрушение рудного блока — короткий звонкий скол + осыпь.
        private static float[] BreakBright(int seed)
        {
            var rng = new System.Random(seed * 7919 + 109);
            var buf = NewBuffer(0.32f);

            AddNoise(buf, seed + 1, 0f, 0.008f, 0.5f, 140f, 14000f, 2500f, 0.0003f);
            AddNoise(buf, seed + 2, 0.003f, 0.18f, 0.26f, 20f, 5200f, 500f, 0.0015f);

            AddMode(buf, 0f, 1400f * Jitter(rng, 0.05f), 0.10f, 60f, 0.5f, 0.0005f);
            AddMode(buf, 0.008f, 2500f * Jitter(rng, 0.05f), 0.12f, 68f, 1.2f, 0.0005f);
            AddMode(buf, 0.016f, 3900f * Jitter(rng, 0.04f), 0.07f, 82f, 2.0f, 0.0005f);

            for (int i = 0; i < 4; i++)
            {
                float start = 0.03f + (float)rng.NextDouble() * 0.16f;
                float amp = 0.06f + (float)rng.NextDouble() * 0.07f;
                AddNoise(buf, seed + 10 + i, start, 0.016f, amp, 130f, 9000f, 1400f, 0.0004f);
            }

            return Finish(buf, 0.82f);
        }

        // T-VOX32d: разрушение деревянной балки — треск и пара коротких щепок.
        private static float[] BreakWood(int seed)
        {
            var rng = new System.Random(seed * 7919 + 121);
            var buf = NewBuffer(0.28f);

            AddNoise(buf, seed + 1, 0f, 0.016f, 0.6f, 100f, 5000f, 700f, 0.0004f);
            AddNoise(buf, seed + 2, 0.004f, 0.13f, 0.24f, 28f, 2600f, 350f, 0.0012f);
            AddChirp(buf, 0f, 620f * Jitter(rng, 0.05f), 280f, 0.045f, 0.18f, 55f);
            AddChirp(buf, 0.03f, 480f * Jitter(rng, 0.06f), 220f, 0.04f, 0.12f, 65f);

            for (int i = 0; i < 3; i++)
            {
                float start = 0.04f + (float)rng.NextDouble() * 0.12f;
                float amp = 0.08f + (float)rng.NextDouble() * 0.06f;
                AddNoise(buf, seed + 10 + i, start, 0.014f, amp, 130f, 5000f, 900f, 0.0004f);
            }

            return Finish(buf, 0.80f);
        }

        // T-VOX32d: разрушение кристалла — короткий стеклянный звон и крошка.
        private static float[] BreakCrystal(int seed)
        {
            var rng = new System.Random(seed * 7919 + 133);
            var buf = NewBuffer(0.42f);

            AddNoise(buf, seed + 1, 0f, 0.02f, 0.45f, 85f, 14000f, 2500f, 0.0004f);
            AddNoise(buf, seed + 2, 0.01f, 0.25f, 0.07f, 11f, 12000f, 3000f, 0.002f);

            AddMode(buf, 0f, 1900f * Jitter(rng, 0.04f), 0.17f, 20f, 0.3f, 0.0005f);
            AddMode(buf, 0.01f, 2800f * Jitter(rng, 0.04f), 0.15f, 24f, 1.1f, 0.0005f);
            AddMode(buf, 0.02f, 3900f * Jitter(rng, 0.03f), 0.12f, 28f, 1.8f, 0.0005f);
            AddMode(buf, 0.03f, 5200f * Jitter(rng, 0.03f), 0.08f, 34f, 2.4f, 0.0005f);

            for (int i = 0; i < 4; i++)
            {
                float start = 0.04f + (float)rng.NextDouble() * 0.2f;
                float amp = 0.05f + (float)rng.NextDouble() * 0.06f;
                AddNoise(buf, seed + 10 + i, start, 0.02f, amp, 110f, 14000f, 2800f, 0.0004f);
            }

            return Finish(buf, 0.84f);
        }

        // T-VOX32d: разрушение антигравия — короткое электрическое шипение с угасающим тоном.
        private static float[] BreakAntigrav(int seed)
        {
            var rng = new System.Random(seed * 7919 + 149);
            var buf = NewBuffer(0.4f);

            AddMode(buf, 0f, 88f * Jitter(rng, 0.06f), 0.16f, 26f, 0.4f, 0.001f);
            AddChirp(buf, 0f, 420f * Jitter(rng, 0.05f), 140f, 0.14f, 0.20f, 16f, 26f, 0.35f);
            AddNoise(buf, seed + 1, 0f, 0.26f, 0.22f, 13f, 9000f, 1600f, 0.0015f);
            AddNoise(buf, seed + 2, 0f, 0.03f, 0.35f, 95f, 12000f, 2200f, 0.0005f);
            AddNoise(buf, seed + 3, 0.09f, 0.02f, 0.12f, 110f, 10000f, 2000f, 0.0005f);

            return Finish(buf, 0.84f);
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
