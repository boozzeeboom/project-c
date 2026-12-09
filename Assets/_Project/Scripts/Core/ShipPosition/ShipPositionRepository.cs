// =====================================================================================
// ShipPositionRepository.cs — persistence для позиций кораблей (T-PERSIST-REPO)
// =====================================================================================
// Документация:
//   • docs/Ships/SHIP_POSITION_PERSISTENCE_FINAL.md §5.2
//
// Паттерн скопирован с JsonKeyRodInstanceRepository:
//   • IShipPositionRepository — interface
//   • JsonShipPositionRepository — JSON-файл в Application.persistentDataPath
//   • lock (_ioLock) для thread safety
//   • JsonUtility.ToJson/FromJson
// =====================================================================================

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ProjectC.Core.ShipPosition
{
    /// <summary>
    /// Repository для persistence позиций кораблей.
    /// Все корабли в одном JSON-файле: ShipPositions.json.
    /// </summary>
    public interface IShipPositionRepository
    {
        /// <summary>Load all persisted ship positions. Returns empty list if file not found.</summary>
        List<ShipPositionSaveData> LoadAll();

        /// <summary>Save all ship positions overwriting the file.</summary>
        void SaveAll(List<ShipPositionSaveData> ships);

        // T-PLAYER-PERSIST: unified save/load with player data
        /// <summary>Load all persisted data (ships + players).</summary>
        ShipPositionListWrapper LoadAllWrapper();

        /// <summary>Save all data (ships + players) overwriting the file.</summary>
        void SaveAll(ShipPositionListWrapper wrapper);

        /// <summary>
        /// Save all data and wait until the file is written (used before shutdown,
        /// where a background write could be lost with the process).
        /// </summary>
        void SaveAllBlocking(ShipPositionListWrapper wrapper);
    }

    /// <summary>
    /// Default impl: JSON файл в Application.persistentDataPath/ShipPositions.json.
    /// Один файл на все корабли (simple, atomic, debuggable).
    /// </summary>
    public class JsonShipPositionRepository : IShipPositionRepository
    {
        private readonly object _ioLock = new object();

        /// <summary>
        /// T-PERF06/7 (замер J): SaveAll логировал каждое сохранение (раз в 5 с). В редакторе один
        /// Debug.Log стоит ~64 КБ мусора (стек + консоль) — больше, чем сами данные сейва.
        /// Успешное сохранение пишется один раз за сессию, дальше только ошибки; VerboseLog вернёт шум.
        /// </summary>
        public static bool VerboseLog { get; set; }

        private static bool _saveLogged;

        private static void LogSaveOnce(string message)
        {
            if (!VerboseLog && _saveLogged) return;
            _saveLogged = true;
            Debug.Log(message);
        }

        private string FilePath
        {
            get
            {
                try { return Path.Combine(Application.persistentDataPath, "ShipPositions.json"); }
                catch { return "ShipPositions.json"; } // fallback для Editor/тесты
            }
        }

        public List<ShipPositionSaveData> LoadAll()
        {
            var path = FilePath;
            lock (_ioLock)
            {
                if (!File.Exists(path))
                {
                    Debug.Log($"[JsonShipPositionRepository] No save file at {path}. Returning empty.");
                    return new List<ShipPositionSaveData>();
                }

                try
                {
                    var json = File.ReadAllText(path);
                    var wrapper = JsonUtility.FromJson<ShipPositionListWrapper>(json);
                    if (wrapper == null || wrapper.ships == null)
                    {
                        return new List<ShipPositionSaveData>();
                    }
                    Debug.Log($"[JsonShipPositionRepository] Loaded {wrapper.ships.Count} ships from {path}");
                    return wrapper.ships;
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[JsonShipPositionRepository] LoadAll failed: {ex.Message}. Returning empty.");
                    return new List<ShipPositionSaveData>();
                }
            }
        }

        public void SaveAll(List<ShipPositionSaveData> ships)
        {
            var path = FilePath;

            var wrapper = new ShipPositionListWrapper { ships = ships };

            lock (_ioLock)
            {
                try
                {
                    var json = JsonUtility.ToJson(wrapper, prettyPrint: false);
                    File.WriteAllText(path, json);
                    LogSaveOnce($"[JsonShipPositionRepository] Saved {ships.Count} ships to {path}");
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[JsonShipPositionRepository] SaveAll failed: {ex.Message}");
                }
            }
        }

        // T-PLAYER-PERSIST: unified save/load with player data

        public ShipPositionListWrapper LoadAllWrapper()
        {
            var path = FilePath;
            lock (_ioLock)
            {
                if (!File.Exists(path))
                {
                    Debug.LogWarning($"[JsonShipPositionRepository] No save file at {path}. Returning empty wrapper.");
                    return new ShipPositionListWrapper();
                }

                try
                {
                    var json = File.ReadAllText(path);
                    var wrapper = JsonUtility.FromJson<ShipPositionListWrapper>(json);
                    return wrapper ?? new ShipPositionListWrapper();
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[JsonShipPositionRepository] LoadAllWrapper failed: {ex.Message}. Returning empty.");
                    return new ShipPositionListWrapper();
                }
            }
        }

        public void SaveAll(ShipPositionListWrapper wrapper)
        {
            if (!TrySerialize(wrapper, out string path, out string json, out int shipCount, out int playerCount, out int paromCount))
                return;

            // T-PERF41: сериализация идёт синхронно на главном потоке, а запись на диск
            // выполняется в фоновом пуле под тем же _ioLock, чтобы не блокировать кадр на I/O.
            System.Threading.Tasks.Task.Run(() =>
            {
                lock (_ioLock)
                    WriteFile(path, json, shipCount, playerCount, paromCount);
            });
        }

        public void SaveAllBlocking(ShipPositionListWrapper wrapper)
        {
            if (!TrySerialize(wrapper, out string path, out string json, out int shipCount, out int playerCount, out int paromCount))
                return;

            lock (_ioLock)
                WriteFile(path, json, shipCount, playerCount, paromCount);
        }

        private bool TrySerialize(ShipPositionListWrapper wrapper, out string path, out string json,
            out int shipCount, out int playerCount, out int paromCount)
        {
            path = FilePath;
            shipCount = wrapper?.ships?.Count ?? 0;
            playerCount = wrapper?.players?.Count ?? 0;
            paromCount = wrapper?.paroms?.Count ?? 0;
            try
            {
                json = JsonUtility.ToJson(wrapper, prettyPrint: false);
                return true;
            }
            catch (Exception ex)
            {
                json = null;
                Debug.LogError($"[JsonShipPositionRepository] SaveAll serialize failed: {ex.Message}");
                return false;
            }
        }

        private void WriteFile(string path, string json, int shipCount, int playerCount, int paromCount)
        {
            try
            {
                File.WriteAllText(path, json);
                LogSaveOnce($"[JsonShipPositionRepository] Saved {shipCount} ships + {playerCount} players + {paromCount} paroms to {path}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[JsonShipPositionRepository] SaveAll failed: {ex.Message}");
            }
        }
    }
}
