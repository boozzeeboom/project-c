// T-COMP02: процедурные звуки 20 компаньонов (idle-петля, движение, «чирик»).
// Меню: ProjectC/Companions/Roster/0. Generate Audio

#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Companions
{
    public static class CompanionAudioBuilder
    {
        public const string AudioRoot = "Assets/_Project/Audio/Companions";
        private const int SampleRate = 22050;
        private const float TAU = Mathf.PI * 2f;

        [MenuItem("ProjectC/Companions/Roster/0. Generate Audio", false, 600)]
        public static void GenerateAll()
        {
            GenerateAll(true);
        }

        public static void GenerateAll(bool force)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[CompanionAudio] Остановите Play Mode.");
                return;
            }

            int written = 0;
            foreach (var e in CompanionRosterDefs.All)
            {
                string dir = AudioRoot + "/" + e.ShortName;
                Directory.CreateDirectory(dir);
                if (force || !File.Exists(dir + "/idle.wav"))
                    WriteClip(dir + "/idle.wav", MakeIdle(e), true);
                if (force || !File.Exists(dir + "/move.wav"))
                    WriteClip(dir + "/move.wav", MakeMove(e), true);
                if (force || !File.Exists(dir + "/chirp.wav"))
                    WriteClip(dir + "/chirp.wav", MakeChirp(e), false);
                written += 3;
            }

            AssetDatabase.Refresh();
            Debug.Log($"[CompanionAudio] Сгенерировано {written} WAV в {AudioRoot}.");
        }

        public static string ClipPath(CompanionRosterEntry e, string name)
            => AudioRoot + "/" + e.ShortName + "/" + name + ".wav";

        public static AudioClip Load(CompanionRosterEntry e, string name)
            => AssetDatabase.LoadAssetAtPath<AudioClip>(ClipPath(e, name));

        // ------------------------------------------------------------------
        // Синтез
        // ------------------------------------------------------------------

        private static float[] MakeIdle(CompanionRosterEntry e)
        {
            const float dur = 3f;
            int n = Mathf.RoundToInt(dur * SampleRate);
            float f0 = Mathf.Round(e.AudioBaseHz * dur) / dur;
            var noise = PeriodicNoise(e.AudioSeed, SampleRate / 2, 0.035f);
            var s = new float[n];

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float lfo = 1f + 0.1f * Mathf.Sin(TAU * 0.5f * t);
                float v = 0.55f * Mathf.Sin(TAU * f0 * t)
                        + 0.26f * Mathf.Sin(TAU * 2f * f0 * t + 0.6f)
                        + 0.12f * Mathf.Sin(TAU * 3f * f0 * t + 1.1f);
                v = v * 0.62f * lfo + noise[i % noise.Length] * e.AudioNoise;
                s[i] = v;
            }

            Normalize(s, 0.82f);
            return s;
        }

        private static float[] MakeMove(CompanionRosterEntry e)
        {
            const float dur = 2f;
            int n = Mathf.RoundToInt(dur * SampleRate);
            float f0 = Mathf.Round(e.AudioBaseHz * 1.35f * dur) / dur;
            var noise = PeriodicNoise(e.AudioSeed + 17, SampleRate / 2, 0.08f);
            var s = new float[n];

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float pulse = 0.72f + 0.28f * Mathf.Sin(TAU * 6f * t);
                float v = 0.5f * Mathf.Sin(TAU * f0 * t)
                        + 0.3f * Mathf.Sin(TAU * 2f * f0 * t + 0.4f)
                        + 0.15f * Mathf.Sin(TAU * 3f * f0 * t + 0.9f);
                v = v * 0.55f * pulse + noise[i % noise.Length] * e.AudioNoise * 1.6f;
                s[i] = v;
            }

            Normalize(s, 0.8f);
            return s;
        }

        private static float[] MakeChirp(CompanionRosterEntry e)
        {
            const float dur = 0.55f;
            int n = Mathf.RoundToInt(dur * SampleRate);
            var s = new float[n];
            float f0 = e.AudioBaseHz * 1.8f;
            float f1 = e.AudioBaseHz * 3.4f;
            float phase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float k = t / dur;
                float f = Mathf.Lerp(f0, f1, k * k);
                phase += TAU * f / SampleRate;
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(k)) * (1f - k * 0.6f);
                float v = Mathf.Sin(phase) * 0.75f + Mathf.Sin(phase * 0.5f) * 0.2f;
                if (i < 90) v += (1f - i / 90f) * 0.35f;
                s[i] = v * env;
            }

            Normalize(s, 0.85f);
            return s;
        }

        private static float[] PeriodicNoise(int seed, int length, float smoothing)
        {
            var rng = new System.Random(seed);
            var buf = new float[length];
            float lp = 0f;
            for (int i = 0; i < length; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * smoothing;
                buf[i] = lp * 3.2f;
            }
            Normalize(buf, 0.65f);
            return buf;
        }

        private static void Normalize(float[] samples, float peak)
        {
            float max = 0.0001f;
            for (int i = 0; i < samples.Length; i++)
                max = Mathf.Max(max, Mathf.Abs(samples[i]));
            float scale = peak / max;
            for (int i = 0; i < samples.Length; i++)
                samples[i] *= scale;
        }

        // ------------------------------------------------------------------
        // WAV / импорт
        // ------------------------------------------------------------------

        private static void WriteClip(string path, float[] samples, bool loop)
        {
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                int dataBytes = samples.Length * 2;
                w.Write(new[] { 'R', 'I', 'F', 'F' });
                w.Write(36 + dataBytes);
                w.Write(new[] { 'W', 'A', 'V', 'E' });
                w.Write(new[] { 'f', 'm', 't', ' ' });
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(SampleRate);
                w.Write(SampleRate * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' });
                w.Write(dataBytes);
                for (int i = 0; i < samples.Length; i++)
                {
                    short v = (short)(Mathf.Clamp(samples[i], -1f, 1f) * 32767f);
                    w.Write(v);
                }
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) return;
            var settings = importer.defaultSampleSettings;
            settings.loadType = loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = loop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.PCM;
            settings.quality = 0.65f;
            importer.defaultSampleSettings = settings;
            importer.forceToMono = true;
            importer.loadInBackground = false;
            importer.SaveAndReimport();
        }
    }
}
#endif
