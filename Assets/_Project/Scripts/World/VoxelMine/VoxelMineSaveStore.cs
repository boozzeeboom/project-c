using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ProjectC.World.VoxelMine
{
    // T-VOX22: персистенс воксельного мира (финальные состояния изменённых клеток).
    // Базис мира детерминирован (seed/size/tableVersion + InitializeEntrance),
    // поэтому в файл пишутся только клетки, отличные от базиса; при загрузке они
    // применяются к свежему VoxelWorldData. Битый/несовместимый файл -> null
    // (свежий мир, без void и без падения).
    [Serializable]
    public sealed class VoxelMineSaveDelta
    {
        public int x;
        public int y;
        public int z;
        public byte block;
        public byte shape;
    }

    // T-VOX37: размещённый mesh-модуль в сейве (anchor = минимальный угол footprint).
    [Serializable]
    public sealed class VoxelMineSaveModule
    {
        public int instanceId;
        public int x;
        public int y;
        public int z;
        public byte moduleIndex;
        public byte rotation;
    }

    [Serializable]
    public sealed class VoxelMineSaveData
    {
        public int version = VoxelMineSaveStore.CurrentVersion;
        public ulong seed;
        public int sizeX;
        public int sizeY;
        public int sizeZ;
        public int tableVersion;
        public int entranceX;
        public int entranceY;
        public int entranceZ;
        public long savedAtUnix;
        public List<VoxelMineSaveDelta> deltas = new List<VoxelMineSaveDelta>();
        public List<VoxelMineSaveModule> modules = new List<VoxelMineSaveModule>();
    }

    public static class VoxelMineSaveStore
    {
        // v2 (T-VOX37): добавлен список modules; v1 читается как мир без модулей.
        public const int CurrentVersion = 2;
        public const int MinSupportedVersion = 1;
        public const string DefaultFileName = "VoxelMine.json";
        private const int MaxDeltas = 500000;
        private const int MaxModules = 10000;

        public static string DefaultPath
        {
            get
            {
                try { return Path.Combine(Application.persistentDataPath, DefaultFileName); }
                catch { return DefaultFileName; }
            }
        }

        public static bool Save(
            string path,
            VoxelWorldSpec spec,
            int tableVersion,
            int entranceX,
            int entranceY,
            int entranceZ,
            List<VoxelDelta> deltas,
            List<VoxelModulePlacement> modules = null)
        {
            if (string.IsNullOrEmpty(path) || spec == null)
            {
                return false;
            }

            try
            {
                VoxelMineSaveData data = new VoxelMineSaveData
                {
                    version = CurrentVersion,
                    seed = spec.Seed,
                    sizeX = spec.SizeX,
                    sizeY = spec.SizeY,
                    sizeZ = spec.SizeZ,
                    tableVersion = tableVersion,
                    entranceX = entranceX,
                    entranceY = entranceY,
                    entranceZ = entranceZ,
                    savedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    deltas = new List<VoxelMineSaveDelta>(deltas != null ? deltas.Count : 0),
                    modules = new List<VoxelMineSaveModule>(modules != null ? modules.Count : 0),
                };

                if (deltas != null)
                {
                    for (int i = 0; i < deltas.Count; i++)
                    {
                        VoxelDelta d = deltas[i];
                        if (!spec.IsInside(d.X, d.Y, d.Z))
                        {
                            continue;
                        }

                        data.deltas.Add(new VoxelMineSaveDelta
                        {
                            x = d.X,
                            y = d.Y,
                            z = d.Z,
                            block = (byte)d.Block,
                            shape = (byte)d.Shape,
                        });
                    }
                }

                if (modules != null)
                {
                    for (int i = 0; i < modules.Count && i < MaxModules; i++)
                    {
                        VoxelModulePlacement m = modules[i];
                        data.modules.Add(new VoxelMineSaveModule
                        {
                            instanceId = m.InstanceId,
                            x = m.X,
                            y = m.Y,
                            z = m.Z,
                            moduleIndex = m.ModuleIndex,
                            rotation = m.Rotation,
                        });
                    }
                }

                string json = JsonUtility.ToJson(data, false);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json);
                File.Copy(tmp, path, true);
                File.Delete(tmp);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[VoxelMine] T-VOX22 save failed: " + e.Message);
                return false;
            }
        }

        public static VoxelMineSaveData Load(
            string path,
            VoxelWorldSpec expectedSpec,
            int expectedTableVersion)
        {
            if (string.IsNullOrEmpty(path) || expectedSpec == null || !File.Exists(path))
            {
                return null;
            }

            try
            {
                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json))
                {
                    Debug.LogWarning("[VoxelMine] T-VOX22 save file пуст — старт со свежим миром.");
                    return null;
                }

                VoxelMineSaveData data = JsonUtility.FromJson<VoxelMineSaveData>(json);
                if (data == null || data.version < MinSupportedVersion || data.version > CurrentVersion)
                {
                    Debug.LogWarning("[VoxelMine] T-VOX22 save version несовместим — старт со свежим миром.");
                    return null;
                }

                if (data.seed != expectedSpec.Seed || data.sizeX != expectedSpec.SizeX
                    || data.sizeY != expectedSpec.SizeY || data.sizeZ != expectedSpec.SizeZ
                    || data.tableVersion != expectedTableVersion)
                {
                    Debug.LogWarning("[VoxelMine] T-VOX22 save не совпал с конфигом мира (seed/size/table) — старт со свежим миром.");
                    return null;
                }

                if (data.deltas == null)
                {
                    data.deltas = new List<VoxelMineSaveDelta>();
                }

                if (data.modules == null)
                {
                    data.modules = new List<VoxelMineSaveModule>();
                }

                if (data.deltas.Count > MaxDeltas)
                {
                    Debug.LogWarning("[VoxelMine] T-VOX22 save слишком большой (" + data.deltas.Count + ") — старт со свежим миром.");
                    return null;
                }

                if (data.modules.Count > MaxModules)
                {
                    Debug.LogWarning("[VoxelMine] T-VOX37 save: слишком много модулей (" + data.modules.Count + ") — старт со свежим миром.");
                    return null;
                }

                return data;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[VoxelMine] T-VOX22 save битый (" + e.GetType().Name + ") — старт со свежим миром.");
                return null;
            }
        }
    }
}
