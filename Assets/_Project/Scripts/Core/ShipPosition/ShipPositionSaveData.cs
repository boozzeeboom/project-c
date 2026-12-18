// =====================================================================================
// ShipPositionSaveData.cs — DTO для сохранения позиций кораблей (T-PERSIST-DTO)
// =====================================================================================
// Документация:
//   • docs/Ships/SHIP_POSITION_PERSISTENCE_FINAL.md
//
// Чистый DTO без логики. Используется ShipPositionServer для save/restore.
// JsonUtility требует [Serializable] и public поля.
// =====================================================================================

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.Core.ShipPosition
{
    /// <summary>
    /// Данные сохранения одного корабля (player или NPC).
    /// Матчинг при restore — по shipId (_shipPersistentId).
    /// </summary>
    [Serializable]
    public class ShipPositionSaveData
    {
        // ═══ Identity ═══
        public string shipId;            // _shipPersistentId — стабильный ключ матчинга
        public string sceneName;         // валидация (сцена должна совпадать)
        public bool isNpc;               // true = NPC ship

        // ═══ Transform (всегда) ═══
        public float px, py, pz;         // world position
        public float rx, ry, rz, rw;     // world rotation (quaternion)

        // ═══ Player ship state ═══
        public bool isDocked;
        public bool isEngineRunning;     // T-PLAYER-PERSIST: состояние двигателя

        // ═══ Module loadout (T-ALT02) ═══
        // null у старых сейвов — модули не восстанавливаются.
        public List<ModuleLoadoutEntry> modules;

        // ═══ NPC NavTick state ═══
        public int navMode;              // (int)NavMode
        public float dwellTime;          // DwellTime на момент save
        public float dockedSinceTimeOffset; // Time.time - DockedSinceTime (для продолжения dwell)
        public bool scheduleAdvancedAfterDock;
        public bool cargoTradeDone;      // T-CARGO-NPC-01
        public string assignedPadId;     // null если не назначен

        // ═══ NPC flight state ═══
        public float pxCruise, pyCruise, pzCruise;  // CruiseTargetPos
        public float liftStartY;

        // ═══ NPC schedule FSM state (NpcShipState) ═══
        public int scheduleIndex;        // индекс в routes[]
        public string fromLocationId;    // CurrentRoute.fromLocationId
        public string toLocationId;      // CurrentRoute.toLocationId

        // ═══ Meta ═══
        public long savedAtUnix;         // DateTimeOffset.UtcNow.ToUnixTimeSeconds()
    }

    /// <summary>
    /// T-ALT02: одна запись установленного модуля для save/restore.
    /// slotName — имя GameObject слота, moduleId — канонический ID из ShipModuleCatalog.
    /// </summary>
    [Serializable]
    public class ModuleLoadoutEntry
    {
        public string slotName;
        public string moduleId;
        // T-MODQ01: provenance установки (ProjectC.Ship.ModuleProvenance как byte).
        // 0 = Paid — старые сейвы без полей читаются как обычные продаваемые модули.
        public byte source = 0;
        public string sourceQuestId = "";
    }

    /// <summary>
    /// JsonUtility требует контейнер верхнего уровня для массивов.
    /// </summary>
    [Serializable]
    public class ShipPositionListWrapper
    {
        public List<ShipPositionSaveData> ships = new List<ShipPositionSaveData>();
        public List<PlayerPositionSaveData> players = new List<PlayerPositionSaveData>(); // T-PLAYER-PERSIST

        // T-PAROM-20: состояние паромных веток (s/dir/station/dwelling).
        // Старые файлы без paroms читаются (null → пропуск restore).
        public List<ParomRouteSaveData> paroms;

        // T-FO-PERSIST01: суммарный сдвиг мира (LocalTranslation controlled rebase),
        // применённый к сохранённым координатам. Свежий старт грузит мир в исходном
        // origin — restore вычитает этот вектор из позиций до применения.
        // Нули (старые файлы) = коррекции нет, обратно совместимо.
        public float rbx, rby, rbz;
        public int rbFrame;
    }

    /// <summary>
    /// T-PLAYER-PERSIST: Данные сохранения позиции игрока.
    /// Матчинг при restore — по clientId (NGO NetworkClientId).
    /// </summary>
    [Serializable]
    public class PlayerPositionSaveData
    {
        public ulong clientId;           // NGO NetworkClientId
        public float px, py, pz;         // world position
        public bool inShip;              // игрок был на корабле в момент save?
        public string shipPersistentId;  // _shipPersistentId корабля (если inShip)
        // T-PAROM-21: игрок стоял на кабинке парома — ссылка на ветку.
        // Ресторр — на ЖИВУЮ позицию кабинки (s уже восстановлен T-PAROM-20),
        // мировая позиция игнорируется. Пусто = обычное поведение.
        public string platformRouteId;
        // T-SHIPDECK-01: игрок стоял на ПАЛУБЕ корабля пешком (после выхода F).
        // inShip=false (не пилотирует), поэтому без этой записи рестарт кладёт
        // игрока в пустоту точки палубы — корабль ресторится позже (6с) и уже
        // не под ним. Ресторр — на exit живого корабля после RestoreCompleted.
        public string platformShipId;
        // T-SHIPDECK-03: поза игрока в локальных координатах корня корабля
        // (inShip или platformShipId). Переживает FO-ребейс и движение судна:
        // ресторр — ship.ShipRoot.TransformPoint(shipLocal*), а не GetExitPosition.
        // hasShipLocalPose=false у старых сейвов — прежний fallback.
        public bool hasShipLocalPose;
        public float shipLocalX, shipLocalY, shipLocalZ;
        public float shipLocalQx, shipLocalQy, shipLocalQz, shipLocalQw;
        // T-VOX22: контекст локации игрока. 0 = Overworld, 1 = Mine.
        // Для Mine: minePairId + поза относительно mine-якоря (FO-safe, как shipLocalPose).
        // px/py/pz при этом хранят поверхностный якорь — fallback, если сцена/мир шахты
        // недоступны или сейв/мир повреждён (игрок никогда не спавнится в void).
        public int locationContext;
        public string minePairId;
        public bool hasMineLocalPose;
        public float mineLocalX, mineLocalY, mineLocalZ;
        public float mineLocalQx, mineLocalQy, mineLocalQz, mineLocalQw;
        public long savedAtUnix;
    }

    /// <summary>
    /// T-PAROM-20: данные сохранения паромной ветки.
    /// Матчинг при restore — по routeId (+ проверка sceneName).
    /// s — скаляр вдоль пути: FO-safe, кумулятив сдвига не нужен
    /// (ShiftWrapperByOffset список paroms намеренно не трогает).
    /// </summary>
    [Serializable]
    public class ParomRouteSaveData
    {
        public string routeId;           // ParomRoute.RouteId — стабильный ключ матчинга
        public string sceneName;         // валидация (ветка должна быть в той же сцене)
        public float s;                  // метры от старта
        public int dir;                  // +1 к концу, -1 к старту
        public int station;              // индекс текущей/целевой станции
        public bool dwelling;            // стоит на станции (а не едет)
        public float dwellRemaining;     // остаток стоянки, с (0 если едет)
        public long savedAtUnix;
    }
}
