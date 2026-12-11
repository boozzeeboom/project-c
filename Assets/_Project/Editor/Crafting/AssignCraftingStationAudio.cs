// Временный редакторский скрипт (T-CRAFT-AUDIO01): назначает клипы звуков
// в существующие CraftingStationConfig по типу станции и настраивает импорт.

using UnityEditor;
using UnityEngine;
using ProjectC.Crafting;

public static class AssignCraftingStationAudio
{
    private const string StationFolder = "Assets/_Project/Resources/Crafting/Stations";
    private const string ClipFolder = "Assets/_Project/Resources/Audio/Crafting";

    [MenuItem("ProjectC/Crafting/Assign Station Audio (Open + Work Loop)")]
    public static void AssignFromMenu()
    {
        Execute();
    }

    public static void Execute()
    {
        AssetDatabase.Refresh();
        ConfigureClipImports();

        string[] guids = AssetDatabase.FindAssets("t:CraftingStationConfig", new[] { StationFolder });
        int assigned = 0;
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            var config = AssetDatabase.LoadAssetAtPath<CraftingStationConfig>(path);
            if (config == null) continue;

            string suffix = Suffix(config.StationType);
            AudioClip open = Resources.Load<AudioClip>("Audio/Crafting/Crafting_Open_" + suffix);
            AudioClip work = Resources.Load<AudioClip>("Audio/Crafting/Crafting_Work_" + suffix);
            if (open == null || work == null)
            {
                Debug.LogWarning("[CraftingAudio] " + config.name + ": не найдены клипы для " + suffix +
                                 " (open=" + (open != null) + ", work=" + (work != null) + ")");
                continue;
            }

            config.ConfigureAudioForEditor(open, work);
            EditorUtility.SetDirty(config);
            assigned++;
            Debug.Log("[CraftingAudio] " + config.name + " (" + config.StationType + "): " + open.name + " / " + work.name);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[CraftingAudio] Назначено конфигов столов: " + assigned);
    }

    private static void ConfigureClipImports()
    {
        string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { ClipFolder });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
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

    private static string Suffix(StationType type)
    {
        switch (type)
        {
            case StationType.Forge: return "Forge";
            case StationType.Loom: return "Loom";
            case StationType.Alchemy: return "TechLab";
            case StationType.Shipyard: return "Shipyard";
            case StationType.CompanionBench: return "TechLab"; // T-GT01: как в runtime (был баг — падал в Workbench)
            case StationType.Crusher: return "Crusher";
            case StationType.Smelter: return "Smelter";
            case StationType.FormingPress: return "FormingPress";
            case StationType.Lathe: return "Lathe";
            case StationType.Wiremill: return "Wiremill";
            case StationType.Assembler: return "Assembler";
            case StationType.ChemicalReactor: return "ChemicalReactor";
            default: return "Workbench";
        }
    }
}
