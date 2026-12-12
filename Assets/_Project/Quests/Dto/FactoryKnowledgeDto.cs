// T-KNFACT01: FactoryKnowledgeDto — server -> client sync payload for known VEIL factories.
// Pattern: knownNpcs in NpcAttitudeSnapshotDto (id остаётся ключом, имя — для UI).
// Позиция — authored (доребейзный кадр): клиент резолвит runtime сам
// (спавнер TransformPoint, до скана — authored + CumulativeRebaseOffset).

using Unity.Netcode;
using UnityEngine;

namespace ProjectC.Quests.Dto
{
    public struct FactoryKnowledgeEntryDto : INetworkSerializable
    {
        public string factoryId;      // veilfactory-{seed}-{i:D2}-{j:D2}
        public string displayName;    // «Завод Вейл-B №2»
        public byte variant;          // 0=Mega, 1=B, 2=C, 3=D
        public string prefabName;
        public float authoredX, authoredY, authoredZ;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref factoryId);
            s.SerializeValue(ref displayName);
            s.SerializeValue(ref variant);
            s.SerializeValue(ref prefabName);
            s.SerializeValue(ref authoredX);
            s.SerializeValue(ref authoredY);
            s.SerializeValue(ref authoredZ);
        }
    }

    public struct FactoryKnowledgeSnapshotDto : INetworkSerializable
    {
        public FactoryKnowledgeEntryDto[] entries;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            int len = entries?.Length ?? 0;
            s.SerializeValue(ref len);
            if (s.IsReader) entries = len > 0 ? new FactoryKnowledgeEntryDto[len] : null;
            for (int i = 0; i < len; i++)
            {
                var e = entries != null ? entries[i] : default;
                e.NetworkSerialize(s);
                if (entries != null) entries[i] = e;
            }
        }
    }
}
