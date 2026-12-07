using System;
using System.Collections.Generic;
using ProjectC.Items.Client;
using ProjectC.Items.Dto;
using ProjectC.UI.Client;
using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP01: связывает серверный инвентарь владельца с локальными
    /// компаньонами. Пока CompanionItemData лежит в инвентаре — компаньон
    /// существует в мире; при дропе/передаче/потере предмета — исчезает.
    ///
    /// Компонент добавляется NetworkPlayer только на клиенте-владельце.
    /// Сам компаньон — локальная сущность (без NetworkObject); остальные игроки
    /// видят своих компаньонов, а состояние предмета синхронизируется сервером.
    /// </summary>
    [DisallowMultipleComponent]
    public class CompanionInventoryBinder : MonoBehaviour
    {
        public static CompanionInventoryBinder Local { get; private set; }

        [Header("Limits")]
        [Tooltip("Сколько компаньонов одновременно может быть активно у игрока.")]
        [Min(1)] [SerializeField] private int _maxActiveCompanions = 2;

        [Header("Refresh")]
        [Tooltip("Интервал запроса snapshot'а, пока инвентарь ещё не пришёл.")]
        [Min(0.25f)] [SerializeField] private float _refreshInterval = 2f;

        [Header("Debug")]
        [SerializeField] private bool _debugLog;

        private readonly Dictionary<int, CompanionAgent> _active =
            new Dictionary<int, CompanionAgent>();
        private InventoryClientState _state;
        private float _nextRefresh;

        public Transform OwnerTransform => transform;

        private void Awake()
        {
            if (Local == null || Local == this) Local = this;
        }

        private void Start()
        {
            _nextRefresh = Time.time + 0.5f;
        }

        private void Update()
        {
            if (_state == null)
            {
                var instance = InventoryClientState.Instance;
                if (instance != null)
                {
                    _state = instance;
                    _state.OnSnapshotUpdated += HandleSnapshot;
                    if (_state.CurrentSnapshot.HasValue) Rebuild(_state.CurrentSnapshot.Value);
                }
            }

            if (_state == null || Time.time < _nextRefresh) return;
            _nextRefresh = Time.time + _refreshInterval;
            if (!_state.CurrentSnapshot.HasValue)
                _state.RequestRefresh();
        }

        private void OnDestroy()
        {
            if (_state != null) _state.OnSnapshotUpdated -= HandleSnapshot;
            DespawnAll();
            if (Local == this) Local = null;
        }

        private void HandleSnapshot(InventorySnapshotDto snapshot)
        {
            try
            {
                Rebuild(snapshot);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Companions] Snapshot handling failed: {ex}");
            }
        }

        private void Rebuild(InventorySnapshotDto snapshot)
        {
            var wanted = new List<KeyValuePair<int, CompanionItemData>>();
            // T-SOC-50: «Дрессировка» даёт +1 слот компаньона.
            var social = ProjectC.Skills.SocialSkillService.GetLocalProfile();
            int maxActive = _maxActiveCompanions + social.CompanionCapacityBonus;
            if (snapshot.items != null)
            {
                var seen = new HashSet<int>();
                for (int i = 0; i < snapshot.items.Length; i++)
                {
                    InventoryItemDto item = snapshot.items[i];
                    if (item.quantity <= 0) continue;
                    if (!seen.Add(item.itemId)) continue;

                    var definition = ItemIconResolver.GetDefinition(item.itemId, item.itemName)
                                     as CompanionItemData;
                    if (definition == null || definition.companionPrefab == null) continue;

                    wanted.Add(new KeyValuePair<int, CompanionItemData>(item.itemId, definition));
                    if (wanted.Count >= maxActive) break;
                }
            }

            var stale = new List<int>();
            foreach (var pair in _active)
            {
                bool stillWanted = false;
                for (int i = 0; i < wanted.Count; i++)
                {
                    if (wanted[i].Key != pair.Key) continue;
                    stillWanted = true;
                    break;
                }
                if (!stillWanted) stale.Add(pair.Key);
            }

            for (int i = 0; i < stale.Count; i++) Despawn(stale[i]);

            for (int i = 0; i < wanted.Count; i++)
            {
                int itemId = wanted[i].Key;
                if (_active.ContainsKey(itemId)) continue;
                Spawn(itemId, wanted[i].Value);
            }
        }

        private void Spawn(int itemId, CompanionItemData definition)
        {
            Vector3 position = transform.position;
            Quaternion rotation = Quaternion.LookRotation(transform.forward, Vector3.up);
            GameObject instance = Instantiate(definition.companionPrefab, position, rotation);
            instance.name = $"[Companion] {definition.itemName} ({definition.companionKind})";

            var agent = instance.GetComponent<CompanionAgent>();
            if (agent == null)
            {
                Debug.LogError($"[Companions] Prefab '{definition.companionPrefab.name}' has no CompanionAgent.");
                Destroy(instance);
                return;
            }

            agent.Initialize(transform, definition);
            agent.ApplyOwnerSkillBoost(ProjectC.Skills.SocialSkillService.GetLocalProfile().CompanionPowerMult);
            _active[itemId] = agent;
            if (_debugLog)
                Debug.Log($"[Companions] Deployed {definition.itemName} (kind={definition.companionKind})", this);
        }

        private void Despawn(int itemId)
        {
            if (!_active.TryGetValue(itemId, out var agent)) return;
            _active.Remove(itemId);
            if (agent != null) Destroy(agent.gameObject);
            if (_debugLog) Debug.Log($"[Companions] Recalled itemId={itemId}", this);
        }

        private void DespawnAll()
        {
            foreach (var pair in _active)
            {
                if (pair.Value != null) Destroy(pair.Value.gameObject);
            }
            _active.Clear();
        }
    }
}
