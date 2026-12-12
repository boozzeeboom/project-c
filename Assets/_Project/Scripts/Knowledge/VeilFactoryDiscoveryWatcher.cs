// T-KNFACT01: VeilFactoryDiscoveryWatcher — клиентский сбор координат заводов приближением.
// Когда локальный игрок (пешком или пилот) подходит к заводу VEIL на DiscoveryRadius,
// watcher просит сервер выдать знание (QuestServer.RequestUnlockFactoryKnowledgeRpc);
// сервер авторитетно перепроверяет: сайт существует и игрок действительно рядом.
// NPC-выдача придёт позже (диалог-действие UnlockVeilFactory уже готово ниже по стеку).

using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using ProjectC.Player;
using ProjectC.World.VeilFactory;

namespace ProjectC.Knowledge
{
    [DisallowMultipleComponent]
    public sealed class VeilFactoryDiscoveryWatcher : MonoBehaviour
    {
        /// <summary>Радиус «увидел завод» — должен совпадать с серверной проверкой в QuestServer (500 м).</summary>
        public const float DiscoveryRadius = 500f;

        private const float CheckIntervalSeconds = 1f;
        private const float RequestRetrySeconds = 5f;

        public static VeilFactoryDiscoveryWatcher Instance { get; private set; }

        private float _nextCheckAt;
        private readonly Dictionary<string, float> _lastRequestAt = new Dictionary<string, float>();

        public static void EnsureExists()
        {
            if (Instance != null || !Application.isPlaying) return;
            var go = new GameObject("[VeilFactoryDiscoveryWatcher]");
            DontDestroyOnLoad(go);
            go.AddComponent<VeilFactoryDiscoveryWatcher>();
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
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

        private void Update()
        {
            if (Time.unscaledTime < _nextCheckAt) return;
            _nextCheckAt = Time.unscaledTime + CheckIntervalSeconds;
            Tick();
        }

        private void Tick()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) return;

            var spawner = VeilFactoryWorldSpawner.Instance;
            if (spawner == null || !spawner.ScanFinished) return;

            var knownState = FactoryKnowledgeClientState.Instance;
            if (knownState == null) return;

            var playerObj = nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
            if (playerObj == null) return;
            var np = playerObj.GetComponent<NetworkPlayer>();
            if (np == null) return;
            Vector3 playerPos = np.GetEffectivePosition();

            var server = ProjectC.Quests.QuestServer.Instance;
            if (server == null) return;

            float now = Time.unscaledTime;
            var factories = spawner.Factories;
            for (int i = 0; i < factories.Count; i++)
            {
                var info = factories[i];
                if (knownState.IsKnown(info.FactoryId)) continue;

                Vector3 sitePos = spawner.GetRuntimePosition(info);
                if (Vector3.Distance(playerPos, sitePos) > DiscoveryRadius) continue;

                if (_lastRequestAt.TryGetValue(info.FactoryId, out float last) && now - last < RequestRetrySeconds)
                    continue;
                _lastRequestAt[info.FactoryId] = now;
                server.RequestUnlockFactoryKnowledgeRpc(info.FactoryId);
            }
        }

        // Auto-spawn на старте приложения (AfterSceneLoad — до загрузки WorldScene_0_0 и сети).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawn()
        {
            if (Instance != null) return;
            EnsureExists();
        }
    }
}
