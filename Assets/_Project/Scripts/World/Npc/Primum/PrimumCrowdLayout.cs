using System;
using ProjectC.Quests;
using UnityEngine;

namespace ProjectC.World.NpcPrimum
{
    /// <summary>
    /// T-PERF69: запечённая запись одного тела толпы (GTA-стриминг).
    /// Координаты home/spawn/route — В ЛОКАЛЬНЫХ координатах WorldRoot_0_0: корень едет
    /// при Floating Origin, поэтому раскладка остаётся корректной без пересчёта мировых точек.
    /// </summary>
    [Serializable]
    public struct PrimumCrowdEntry
    {
        public string crowdId;
        public string houseId;
        public string chunkId;
        public string zoneId;

        public NpcDefinition definition;
        public int modelIndex;

        public Vector3 homeLocal;
        public Vector3 spawnLocal;
        [Tooltip("Замкнутый маршрут кинематик-кольца (60–180 м) в локальных координатах WorldRoot.")]
        public Vector3[] routeLocal;

        public long hitTargetId;
        public float tickInterval;
        public float phase;
        public float kinematicSpeed;

        [Tooltip("Квестовый/сервисный NPC: всегда в ближнем кольце независимо от дистанции.")]
        public bool pinned;
    }

    /// <summary>
    /// T-PERF69: редакторский бейк раскладки толпы. Runtime-директор при наличии ассета
    /// не инстанцирует все тела на старте, а держит пул в кольцах вокруг камеры:
    /// ≤ streamFullRadius — полный мозг/агент/аниматор/коллайдер/диалог/урон;
    /// streamFullRadius..streamKinematicRadius — кинематика по запечённому маршруту без агента;
    /// дальше — тела нет.
    /// </summary>
    [CreateAssetMenu(fileName = "PrimumCrowdLayout", menuName = "ProjectC/NPC/Primum Crowd Layout", order = 211)]
    public sealed class PrimumCrowdLayout : ScriptableObject
    {
        [Header("Источник бейка")]
        public string sourceScenePath = string.Empty;
        public PrimumNpcCrowdDirector.CrowdZoneKind zoneKind;
        public PrimumCrowdConfig config;
        public int targetCount;
        public int seed;
        [TextArea] public string bakeNote = string.Empty;

        [Header("Записи")]
        public PrimumCrowdEntry[] entries = Array.Empty<PrimumCrowdEntry>();

        [Header("Границы (локальные WorldRoot)")]
        public Vector3 boundsMinLocal;
        public Vector3 boundsMaxLocal;
    }
}
