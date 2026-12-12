// T-KNFACT01: FactoryKnowledgeClientState — клиентская проекция знаний о заводах VEIL.
// Pattern: NpcAttitudeClientState (known ids + имена из снапшота сервера).
// Получает snapshot'ы от QuestServer через NetworkPlayer.ReceiveFactoryKnowledgeTargetRpc.

using System;
using System.Collections.Generic;
using UnityEngine;
using ProjectC.Quests.Dto;
using ProjectC.World.FloatingOrigin.Network;

namespace ProjectC.Knowledge
{
    /// <summary>Клиентская запись знания о заводе (authored-позиция из снапшота сервера).</summary>
    public struct FactoryKnowledgeEntry
    {
        public string factoryId;
        public string displayName;
        public byte variant;
        public string prefabName;
        public Vector3 authoredPos;
    }

    [DisallowMultipleComponent]
    public class FactoryKnowledgeClientState : MonoBehaviour
    {
        public static FactoryKnowledgeClientState Instance { get; private set; }

        [Header("Lifecycle")]
        [SerializeField] private bool dontDestroyOnLoad = true;

        public FactoryKnowledgeSnapshotDto? CurrentSnapshot { get; private set; }

        private readonly Dictionary<string, FactoryKnowledgeEntry> _known =
            new Dictionary<string, FactoryKnowledgeEntry>();

        public IReadOnlyDictionary<string, FactoryKnowledgeEntry> Known => _known;
        public int KnownCount => _known.Count;

        public event Action<FactoryKnowledgeSnapshotDto> OnFactoryKnowledgeUpdated;

        public static void EnsureExists()
        {
            if (Instance != null || !Application.isPlaying) return;
            var go = new GameObject("[FactoryKnowledgeClientState]");
            DontDestroyOnLoad(go);
            go.AddComponent<FactoryKnowledgeClientState>();
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                if (dontDestroyOnLoad) DontDestroyOnLoad(gameObject);
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Server → client handler (NetworkPlayer.ReceiveFactoryKnowledgeTargetRpc).</summary>
        public void OnFactoryKnowledgeSnapshotReceived(FactoryKnowledgeSnapshotDto snapshot)
        {
            CurrentSnapshot = snapshot;
            _known.Clear();
            if (snapshot.entries != null)
            {
                for (int i = 0; i < snapshot.entries.Length; i++)
                {
                    var e = snapshot.entries[i];
                    if (string.IsNullOrEmpty(e.factoryId)) continue;
                    _known[e.factoryId] = new FactoryKnowledgeEntry
                    {
                        factoryId = e.factoryId,
                        displayName = string.IsNullOrEmpty(e.displayName) ? e.factoryId : e.displayName,
                        variant = e.variant,
                        prefabName = e.prefabName ?? "",
                        authoredPos = new Vector3(e.authoredX, e.authoredY, e.authoredZ),
                    };
                }
            }
            OnFactoryKnowledgeUpdated?.Invoke(snapshot);
            if (Debug.isDebugBuild && ProjectC.Core.ProjectLog.Verbose)
                Debug.Log($"[FactoryKnowledgeClientState] snapshot: {_known.Count} factories known");
        }

        public bool IsKnown(string factoryId)
        {
            return !string.IsNullOrEmpty(factoryId) && _known.ContainsKey(factoryId);
        }

        public bool TryGet(string factoryId, out FactoryKnowledgeEntry entry)
        {
            entry = default;
            return !string.IsNullOrEmpty(factoryId) && _known.TryGetValue(factoryId, out entry);
        }

        /// <summary>
        /// Живая runtime-позиция завода в текущем FO-кадре: сначала реестр спавнера
        /// (TransformPoint — едет сам), до скана/без спавнера — authored + кумулятив.
        /// </summary>
        public bool TryGetRuntimePosition(FactoryKnowledgeEntry entry, out Vector3 runtimePos)
        {
            runtimePos = default;
            if (string.IsNullOrEmpty(entry.factoryId)) return false;

            var spawner = ProjectC.World.VeilFactory.VeilFactoryWorldSpawner.Instance;
            if (spawner != null && spawner.ScanFinished && spawner.TryGetFactory(entry.factoryId, out var info))
            {
                runtimePos = spawner.GetRuntimePosition(info);
                return true;
            }

            runtimePos = entry.authoredPos + GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset;
            return true;
        }

        // Auto-spawn: как QuestClientState.AutoSpawn — переживает scene loads, создаётся до сети.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            if (Instance != null) return;
            EnsureExists();
        }
    }
}
