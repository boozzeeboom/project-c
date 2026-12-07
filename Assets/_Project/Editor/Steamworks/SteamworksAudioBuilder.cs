// SteamworksAudioBuilder.cs (T-STEAM50)
// Процедурный банк ближних звуков парового квартала: 20 петель механизмов
// и 10 акцентов. Меню: ProjectC/Steamworks/1. Generate Procedural Audio.

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Steamworks
{
    public static class SteamworksAudioBuilder
    {
        private const int SampleRate = 44100;
        public const string ClipsFolder = "Assets/_Project/Resources/Audio/Machines/Steamworks";

        public const string BoilerLoop = "Steamworks_Boiler_Loop";
        public const string GearsLoop = "Steamworks_Gears_Loop";
        public const string DieselLoop = "Steamworks_Diesel_Loop";
        public const string SawLoop = "Steamworks_Saw_Loop";
        public const string LatheLoop = "Steamworks_Lathe_Loop";
        public const string PressLoop = "Steamworks_Press_Loop";
        public const string ConveyorLoop = "Steamworks_Conveyor_Loop";
        public const string VentLoop = "Steamworks_Vent_Loop";
        public const string ElectricalLoop = "Steamworks_Electrical_Loop";
        public const string ClockLoop = "Steamworks_Clock_Loop";
        public const string WaterwheelLoop = "Steamworks_Waterwheel_Loop";
        public const string PumpLoop = "Steamworks_Pump_Loop";
        public const string ForgeLoop = "Steamworks_Forge_Loop";
        public const string LoomLoop = "Steamworks_Loom_Loop";
        public const string PrintingLoop = "Steamworks_Printing_Loop";
        public const string CraneLoop = "Steamworks_Crane_Loop";
        public const string MarketLoop = "Steamworks_Market_Loop";
        public const string SchoolLoop = "Steamworks_School_Loop";
        public const string LibraryLoop = "Steamworks_Library_Loop";
        public const string OvenLoop = "Steamworks_Oven_Loop";

        public const string SteamRelease = "Steamworks_Steam_Release";
        public const string GearClank = "Steamworks_Gear_Clank";
        public const string MetalGroan = "Steamworks_Metal_Groan";
        public const string ValveSqueak = "Steamworks_Valve_Squeak";
        public const string Whistle = "Steamworks_Whistle";
        public const string Hammer = "Steamworks_Hammer";
        public const string BellToll = "Steamworks_Bell_Toll";
        public const string WaterDrip = "Steamworks_Water_Drip";
        public const string Ratchet = "Steamworks_Ratchet";
        public const string DoorSlam = "Steamworks_Door_Slam";

        [MenuItem("ProjectC/Steamworks/1. Generate Procedural Audio", false, 400)]
        public static void GenerateMenu()
        {
            Debug.Log("[SteamworksAudio] " + GenerateAll());
        }

        [MenuItem("ProjectC/Steamworks/2. Verify Audio", false, 401)]
        public static void VerifyMenu()
        {
            Debug.Log("[SteamworksAudio][Verify] " + Verify());
        }

        public static string GenerateAll()
        {
            EnsureFolder(ClipsFolder);

            WriteLoop(BoilerLoop, BoilerSamples(5101));
            WriteLoop(GearsLoop, GearsSamples(5102));
            WriteLoop(DieselLoop, DieselSamples(5103));
            WriteLoop(SawLoop, SawSamples(5104));
            WriteLoop(LatheLoop, LatheSamples(5105));
            WriteLoop(PressLoop, PressSamples(5106));
            WriteLoop(ConveyorLoop, ConveyorSamples(5107));
            WriteLoop(VentLoop, VentSamples(5108));
            WriteLoop(ElectricalLoop, ElectricalSamples(5109));
            WriteLoop(ClockLoop, ClockSamples(5110));
            WriteLoop(WaterwheelLoop, WaterwheelSamples(5111));
            WriteLoop(PumpLoop, PumpSamples(5112));
            WriteLoop(ForgeLoop, ForgeSamples(5113));
            WriteLoop(LoomLoop, LoomSamples(5114));
            WriteLoop(PrintingLoop, PrintingSamples(5115));
            WriteLoop(CraneLoop, CraneSamples(5116));
            WriteLoop(MarketLoop, MarketSamples(5117));
            WriteLoop(SchoolLoop, SchoolSamples(5118));
            WriteLoop(LibraryLoop, LibrarySamples(5119));
            WriteLoop(OvenLoop, OvenSamples(5120));

            WriteOneShot(SteamRelease, SteamReleaseSamples(6101), 0.86f);
            WriteOneShot(GearClank, GearClankSamples(6102), 0.88f);
            WriteOneShot(MetalGroan, MetalGroanSamples(6103), 0.82f);
            WriteOneShot(ValveSqueak, ValveSqueakSamples(6104), 0.80f);
            WriteOneShot(Whistle, WhistleSamples(6105), 0.82f);
            WriteOneShot(Hammer, HammerSamples(6106), 0.88f);
            WriteOneShot(BellToll, BellTollSamples(6107), 0.80f);
            WriteOneShot(WaterDrip, WaterDripSamples(6108), 0.70f);
            WriteOneShot(Ratchet, RatchetSamples(6109), 0.82f);
            WriteOneShot(DoorSlam, DoorSlamSamples(6110), 0.84f);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ApplyImportSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            return "готово: 20 петель + 10 акцентов в " + ClipsFolder;
        }

        public static string Verify()
        {
            string[] names =
            {
                BoilerLoop, GearsLoop, DieselLoop, SawLoop, LatheLoop, PressLoop, ConveyorLoop,
                VentLoop, ElectricalLoop, ClockLoop, WaterwheelLoop, PumpLoop, ForgeLoop,
                LoomLoop, PrintingLoop, CraneLoop, MarketLoop, SchoolLoop, LibraryLoop, OvenLoop,
                SteamRelease, GearClank, MetalGroan, ValveSqueak, Whistle, Hammer, BellToll,
                WaterDrip, Ratchet, DoorSlam,
            };
            var errors = new List<string>();
            foreach (string name in names)
            {
                string path = ClipsFolder + "/" + name + ".wav";
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) { errors.Add("нет клипа: " + path); continue; }
                if (clip.length < 0.2f) errors.Add(name + ": слишком короткий");
                if (clip.channels != 1) errors.Add(name + ": не моно");
            }
            return errors.Count == 0
                ? "OK: 30/30 клипов на месте, моно."
                : "FAIL: " + string.Join("; ", errors);
        }

        private static void WriteLoop(string name, float[] samples)
        {
            Normalize(samples, 0.82f);
            WriteWav(name, samples);
        }

        private static void WriteOneShot(string name, float[] samples, float peak)
        {
            Normalize(samples, peak);
            WriteWav(name, samples);
        }

        private static void WriteWav(string name, float[] samples)
        {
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
                    writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(samples[i], -1f, 1f) * 32767f));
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

        // ================================================================
        // Loops
        // ================================================================

        private static float[] BoilerSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddNoiseBed(b, seed, 0.12f, 420f, 32f, 0.5f, 0.55f);
            AddNoiseBed(b, seed + 9, 0.035f, 3800f, 900f, 2.2f, 0.35f);
            AddTone(b, 0f, 41f, 0.09f, 0f, 0.4f, tremoloHz: 0.5f, tremoloDepth: 0.35f);
            AddTone(b, 0f, 82f, 0.035f, 0f, 0.4f, tremoloHz: 0.5f, tremoloDepth: 0.30f);
            for (int i = 0; i < 3; i++) AddGurgle(b, 0.7f + i * 2.6f, 0.05f, 120f + i * 18f);
            return MakeSeamless(b, 0.15f);
        }

        private static float[] GearsSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddNoiseBed(b, seed, 0.075f, 2400f, 140f, 3.4f, 0.60f);
            AddTone(b, 0f, 118f, 0.035f, 0f, 0.2f, tremoloHz: 5.8f, tremoloDepth: 0.75f);
            AddTone(b, 0f, 177f, 0.022f, 0f, 0.2f, tremoloHz: 8.7f, tremoloDepth: 0.70f);
            AddMetalHit(b, 0.7f, 0.11f, 240f, 6f);
            AddMetalHit(b, 3.4f, 0.09f, 310f, 7f);
            AddMetalHit(b, 6.2f, 0.10f, 190f, 5f);
            return MakeSeamless(b, 0.15f);
        }

        private static float[] DieselSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            for (int i = 0; i < 32; i++) AddThump(b, i * 0.25f, 0.16f, 46f, 7f);
            AddNoiseBed(b, seed, 0.055f, 1500f, 60f, 12f, 0.55f);
            AddTone(b, 0f, 92f, 0.04f, 0f, 0.15f, tremoloHz: 4f, tremoloDepth: 0.35f);
            return MakeSeamless(b, 0.12f);
        }

        private static float[] SawSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddTone(b, 0f, 420f, 0.05f, 0f, 0.05f, tremoloHz: 12f, tremoloDepth: 0.55f);
            AddTone(b, 0f, 630f, 0.028f, 0f, 0.05f, tremoloHz: 18f, tremoloDepth: 0.55f);
            AddNoiseBed(b, seed, 0.07f, 5200f, 600f, 9f, 0.45f);
            for (int i = 0; i < 4; i++) AddMetalHit(b, 0.9f + i * 1.7f, 0.06f, 520f, 9f);
            return MakeSeamless(b, 0.12f);
        }

        private static float[] LatheSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddTone(b, 0f, 185f, 0.045f, 0f, 0.1f, tremoloHz: 2.4f, tremoloDepth: 0.25f);
            AddTone(b, 0f, 370f, 0.025f, 0f, 0.1f, tremoloHz: 4.8f, tremoloDepth: 0.35f);
            AddNoiseBed(b, seed, 0.045f, 3000f, 220f, 3.2f, 0.5f);
            for (int i = 0; i < 5; i++) AddMetalHit(b, 0.4f + i * 1.5f, 0.055f, 760f + i * 40f, 12f);
            return MakeSeamless(b, 0.12f);
        }

        private static float[] PressSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            for (int i = 0; i < 6; i++) AddThump(b, i * 1.30f + 0.25f, 0.22f, 58f, 5f);
            AddNoiseBed(b, seed, 0.05f, 900f, 45f, 1.2f, 0.35f);
            for (int i = 0; i < 6; i++) AddClick(b, i * 1.30f + 0.18f, 0.09f, 1400f, 40f);
            return MakeSeamless(b, 0.12f);
        }

        private static float[] ConveyorSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddNoiseBed(b, seed, 0.06f, 1600f, 90f, 6f, 0.35f);
            AddTone(b, 0f, 74f, 0.035f, 0f, 0.1f, tremoloHz: 1.7f, tremoloDepth: 0.35f);
            for (int i = 0; i < 24; i++) AddClick(b, i * 0.333f, 0.045f, 900f + (i % 3) * 120f, 55f);
            return MakeSeamless(b, 0.12f);
        }

        private static float[] VentSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddNoiseBed(b, seed, 0.13f, 2100f, 130f, 2.2f, 0.35f);
            AddTone(b, 0f, 88f, 0.045f, 0f, 0.2f, tremoloHz: 2.2f, tremoloDepth: 0.25f);
            AddTone(b, 0f, 176f, 0.022f, 0f, 0.2f, tremoloHz: 4.4f, tremoloDepth: 0.3f);
            return MakeSeamless(b, 0.2f);
        }

        private static float[] ElectricalSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddTone(b, 0f, 50f, 0.055f, 0f, 0.1f);
            AddTone(b, 0f, 100f, 0.025f, 0f, 0.1f);
            AddNoiseBed(b, seed, 0.03f, 7000f, 1200f, 7f, 0.5f);
            for (int i = 0; i < 4; i++) AddCrackle(b, 1.2f + i * 1.9f, 0.10f, seed + i);
            return MakeSeamless(b, 0.12f);
        }

        private static float[] ClockSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            for (int i = 0; i < 8; i++)
            {
                AddClick(b, i, 0.12f, i % 2 == 0 ? 2100f : 1700f, 60f);
                AddMetalHit(b, i, 0.035f, i % 2 == 0 ? 880f : 740f, 18f);
            }
            AddNoiseBed(b, seed, 0.012f, 500f, 60f, 0.5f, 0.2f);
            return MakeSeamless(b, 0.1f);
        }

        private static float[] WaterwheelSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddNoiseBed(b, seed, 0.11f, 1200f, 120f, 1.4f, 0.55f);
            AddNoiseBed(b, seed + 3, 0.035f, 5200f, 900f, 3.0f, 0.45f);
            for (int i = 0; i < 6; i++) AddWoodCreak(b, 0.4f + i * 1.25f, 0.06f, 95f + i * 7f);
            return MakeSeamless(b, 0.15f);
        }

        private static float[] PumpSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            for (int i = 0; i < 5; i++) AddThump(b, i * 1.55f + 0.3f, 0.20f, 52f, 6f);
            AddNoiseBed(b, seed, 0.045f, 800f, 45f, 0.7f, 0.3f);
            for (int i = 0; i < 5; i++) AddGurgle(b, i * 1.55f + 0.8f, 0.05f, 160f);
            return MakeSeamless(b, 0.12f);
        }

        private static float[] ForgeSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddNoiseBed(b, seed, 0.10f, 900f, 55f, 0.9f, 0.55f);
            AddNoiseBed(b, seed + 4, 0.035f, 4200f, 500f, 2.3f, 0.45f);
            for (int i = 0; i < 4; i++) AddMetalHit(b, 0.6f + i * 1.8f, 0.13f, 180f + i * 20f, 4f);
            for (int i = 0; i < 3; i++) AddWhoosh(b, 1.4f + i * 2.2f, 0.07f, 0.5f);
            return MakeSeamless(b, 0.15f);
        }

        private static float[] LoomSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddNoiseBed(b, seed, 0.035f, 1400f, 120f, 4f, 0.35f);
            for (int i = 0; i < 22; i++)
            {
                float t = i * 0.36f;
                AddClick(b, t, 0.075f, 1200f + (i % 4) * 90f, 50f);
                AddWoodHit(b, t + 0.03f, 0.045f, 220f, 22f);
            }
            return MakeSeamless(b, 0.12f);
        }

        private static float[] PrintingSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            for (int i = 0; i < 8; i++) AddClick(b, i * 0.95f, 0.09f, 900f, 42f);
            for (int i = 0; i < 8; i++) AddThump(b, i * 0.95f + 0.12f, 0.08f, 95f, 10f);
            AddNoiseBed(b, seed, 0.03f, 2600f, 300f, 1.5f, 0.3f);
            return MakeSeamless(b, 0.12f);
        }

        private static float[] CraneSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddNoiseBed(b, seed, 0.05f, 1800f, 110f, 3.5f, 0.4f);
            AddTone(b, 0f, 64f, 0.04f, 0f, 0.1f, tremoloHz: 1.1f, tremoloDepth: 0.7f);
            for (int i = 0; i < 3; i++) AddMetalHit(b, 1.1f + i * 2.4f, 0.08f, 260f, 6f);
            for (int i = 0; i < 2; i++) AddWhoosh(b, 2.2f + i * 3.4f, 0.08f, 1.1f);
            return MakeSeamless(b, 0.15f);
        }

        private static float[] MarketSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddNoiseBed(b, seed, 0.045f, 900f, 180f, 0.7f, 0.45f);
            AddTone(b, 0f, 196f, 0.012f, 0f, 0.5f, tremoloHz: 0.3f, tremoloDepth: 0.6f);
            AddTone(b, 0f, 261f, 0.010f, 0f, 0.5f, tremoloHz: 0.22f, tremoloDepth: 0.6f);
            for (int i = 0; i < 3; i++) AddBell(b, 1.1f + i * 2.6f, 0.035f, 620f, 2.2f);
            return MakeSeamless(b, 0.2f);
        }

        private static float[] SchoolSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddNoiseBed(b, seed, 0.025f, 700f, 150f, 0.4f, 0.25f);
            AddBell(b, 1.0f, 0.06f, 520f, 1.8f);
            AddBell(b, 4.8f, 0.045f, 520f, 1.8f);
            return MakeSeamless(b, 0.2f);
        }

        private static float[] LibrarySamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddNoiseBed(b, seed, 0.012f, 500f, 60f, 0.25f, 0.2f);
            for (int i = 0; i < 8; i++) AddClick(b, i, 0.035f, 1500f, 70f);
            AddTone(b, 0f, 48f, 0.02f, 0f, 0.5f);
            return MakeSeamless(b, 0.15f);
        }

        private static float[] OvenSamples(int seed)
        {
            const float len = 8f;
            var b = NewBuffer(len);
            AddNoiseBed(b, seed, 0.09f, 800f, 45f, 0.8f, 0.5f);
            AddNoiseBed(b, seed + 5, 0.028f, 4400f, 600f, 1.9f, 0.4f);
            for (int i = 0; i < 3; i++) AddMetalHit(b, 1.5f + i * 2.1f, 0.07f, 300f, 8f);
            return MakeSeamless(b, 0.15f);
        }

        // ================================================================
        // Accents
        // ================================================================

        private static float[] SteamReleaseSamples(int seed)
        {
            var b = NewBuffer(1.6f);
            AddNoiseBed(b, seed, 0.22f, 7000f, 900f, 0f, 0f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)SampleRate;
                b[i] *= Mathf.Exp(-t * 2.4f) * Mathf.Clamp01(t / 0.03f);
            }
            return b;
        }

        private static float[] GearClankSamples(int seed)
        {
            var b = NewBuffer(1.1f);
            AddMetalHit(b, 0f, 0.45f, 240f, 8f);
            AddClick(b, 0f, 0.22f, 1600f, 35f);
            return b;
        }

        private static float[] MetalGroanSamples(int seed)
        {
            var b = NewBuffer(1.8f);
            AddChirp(b, 0.05f, 120f, 74f, 1.5f, 0.22f, 1.2f);
            AddNoiseBed(b, seed, 0.03f, 900f, 90f, 0f, 0f);
            return b;
        }

        private static float[] ValveSqueakSamples(int seed)
        {
            var b = NewBuffer(1.0f);
            AddChirp(b, 0f, 900f, 1900f, 0.75f, 0.16f, 2f);
            AddChirp(b, 0.10f, 1500f, 1100f, 0.55f, 0.10f, 3f);
            return b;
        }

        private static float[] WhistleSamples(int seed)
        {
            var b = NewBuffer(2.2f);
            AddTone(b, 0f, 620f, 0.18f, 0.6f, 0.12f);
            AddTone(b, 0f, 930f, 0.10f, 0.6f, 0.12f);
            AddTone(b, 0.25f, 660f, 0.12f, 0.5f, 0.10f);
            return b;
        }

        private static float[] HammerSamples(int seed)
        {
            var b = NewBuffer(0.9f);
            AddMetalHit(b, 0f, 0.45f, 380f, 10f);
            AddThump(b, 0f, 0.30f, 85f, 14f);
            return b;
        }

        private static float[] BellTollSamples(int seed)
        {
            var b = NewBuffer(4.2f);
            AddBell(b, 0f, 0.35f, 440f, 1.4f);
            AddBell(b, 0.02f, 0.18f, 660f, 1.8f);
            return b;
        }

        private static float[] WaterDripSamples(int seed)
        {
            var b = NewBuffer(0.6f);
            AddChirp(b, 0f, 1800f, 600f, 0.35f, 0.18f, 8f);
            return b;
        }

        private static float[] RatchetSamples(int seed)
        {
            var b = NewBuffer(1.2f);
            for (int i = 0; i < 12; i++) AddClick(b, i * 0.075f, 0.13f - i * 0.006f, 1200f + i * 30f, 70f);
            return b;
        }

        private static float[] DoorSlamSamples(int seed)
        {
            var b = NewBuffer(1.0f);
            AddThump(b, 0f, 0.38f, 62f, 12f);
            AddMetalHit(b, 0.01f, 0.22f, 210f, 9f);
            AddClick(b, 0.02f, 0.10f, 800f, 45f);
            return b;
        }

        // ================================================================
        // Synthesis primitives
        // ================================================================

        private static float[] NewBuffer(float seconds)
            => new float[Mathf.Max(1, Mathf.CeilToInt(seconds * SampleRate))];

        private static void AddTone(float[] buffer, float startSec, float freq, float amp,
            float decay, float attackSec, float phase = 0f, float tremoloHz = 0f, float tremoloDepth = 0f)
        {
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
            double w = 2.0 * Math.PI * Mathf.Max(10f, freq);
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

        private static void AddNoiseBed(float[] buffer, int seed, float amp, float lowpassHz,
            float highpassHz, float modHz, float modDepth)
        {
            var rng = new System.Random(seed);
            float lp = 0f, hpIn = 0f, hpOut = 0f;
            float lpA = 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Max(20f, lowpassHz) / SampleRate);
            float hpA = 1f / (1f + 2f * Mathf.PI * Mathf.Max(10f, highpassHz) / SampleRate);
            for (int n = 0; n < buffer.Length; n++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += lpA * (white - lp);
                float y = hpA * (hpOut + lp - hpIn);
                hpIn = lp;
                hpOut = y;
                float t = n / (float)SampleRate;
                float mod = modHz > 0.001f ? 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * modHz * t) : 1f;
                buffer[n] += amp * ((1f - modDepth) + modDepth * mod) * y;
            }
        }

        private static void AddMetalHit(float[] buffer, float startSec, float amp, float baseHz, float decay)
        {
            float[] partials = { 1f, 1.83f, 2.71f, 3.94f };
            float[] gain = { 1f, 0.62f, 0.40f, 0.24f };
            for (int i = 0; i < partials.Length; i++)
                AddTone(buffer, startSec, baseHz * partials[i], amp * gain[i], decay * (0.75f + i * 0.2f), 0.005f);
        }

        private static void AddBell(float[] buffer, float startSec, float amp, float baseHz, float decay)
        {
            float[] partials = { 1f, 2.02f, 2.96f, 4.13f, 5.43f };
            float[] gain = { 1f, 0.55f, 0.36f, 0.22f, 0.14f };
            for (int i = 0; i < partials.Length; i++)
                AddTone(buffer, startSec, baseHz * partials[i], amp * gain[i], decay * (0.8f + i * 0.25f), 0.01f);
        }

        private static void AddThump(float[] buffer, float startSec, float amp, float freq, float decay)
        {
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
            int length = Mathf.Min(buffer.Length - start, Mathf.RoundToInt(0.32f * SampleRate));
            double phase = 0.0;
            for (int n = 0; n < length; n++)
            {
                float t = n / (float)SampleRate;
                float k = t / 0.32f;
                float f = freq * (1f - 0.55f * Mathf.Clamp01(k));
                phase += 2.0 * Math.PI * f / SampleRate;
                float env = Mathf.Exp(-t * decay) * Mathf.Clamp01(n / (0.004f * SampleRate));
                buffer[start + n] += amp * env * (float)Math.Sin(phase);
            }
        }

        private static void AddClick(float[] buffer, float startSec, float amp, float freq, float decay)
        {
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
            int length = Mathf.Min(buffer.Length - start, Mathf.RoundToInt(0.055f * SampleRate));
            for (int n = 0; n < length; n++)
            {
                float t = n / (float)SampleRate;
                buffer[start + n] += amp * Mathf.Exp(-t * decay) *
                    (float)Math.Sin(2.0 * Math.PI * freq * t);
            }
        }

        private static void AddWoodHit(float[] buffer, float startSec, float amp, float freq, float decay)
        {
            AddTone(buffer, startSec, freq, amp, decay, 0.004f);
            AddTone(buffer, startSec, freq * 1.61f, amp * 0.55f, decay * 1.2f, 0.004f);
        }

        private static void AddGurgle(float[] buffer, float startSec, float amp, float freq)
        {
            AddChirp(buffer, startSec, freq * 1.4f, freq * 0.7f, 0.35f, amp, 9f);
        }

        private static void AddWoodCreak(float[] buffer, float startSec, float amp, float freq)
        {
            AddChirp(buffer, startSec, freq, freq * 0.72f, 0.75f, amp, 2.2f);
            AddChirp(buffer, startSec + 0.08f, freq * 1.15f, freq * 0.9f, 0.55f, amp * 0.55f, 3f);
        }

        private static void AddWhoosh(float[] buffer, float startSec, float amp, float duration)
        {
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
            int length = Mathf.Min(buffer.Length - start, Mathf.RoundToInt(duration * SampleRate));
            var rng = new System.Random((int)(startSec * 1000f) + 17);
            float lp = 0f;
            for (int n = 0; n < length; n++)
            {
                float k = n / (float)length;
                float env = Mathf.Sin(Mathf.PI * k);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.08f * (white - lp);
                buffer[start + n] += amp * env * lp;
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
                float f = Mathf.Lerp(freqFrom, freqTo, k);
                phase += 2.0 * Math.PI * f / SampleRate;
                float env = Mathf.Sin(Mathf.PI * k) * Mathf.Exp(-t * decay);
                buffer[start + n] += amp * env * (float)Math.Sin(phase);
            }
        }

        private static void AddCrackle(float[] buffer, float startSec, float amp, int seed)
        {
            var rng = new System.Random(seed);
            int start = Mathf.Max(0, Mathf.RoundToInt(startSec * SampleRate));
            int length = Mathf.Min(buffer.Length - start, Mathf.RoundToInt(0.45f * SampleRate));
            for (int n = 0; n < length; n++)
            {
                if (rng.NextDouble() < 0.03)
                {
                    float a = (float)(rng.NextDouble() * 2.0 - 1.0) * amp;
                    for (int k = 0; k < 30 && n + k < length; k++)
                        buffer[start + n + k] += a * Mathf.Exp(-k * 0.18f);
                }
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
            for (int i = 0; i < buffer.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(buffer[i]));
            if (peak < 0.0001f) return;
            float scale = targetPeak / peak;
            for (int i = 0; i < buffer.Length; i++) buffer[i] *= scale;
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
