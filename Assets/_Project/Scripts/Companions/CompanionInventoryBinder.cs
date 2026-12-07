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

        // T-COMP03: ключ — instanceId (0 → itemId для legacy-предметов без инстанса).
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
            CompanionClientBonuses.Rebuild(snapshot);

            var candidates = new List<(int key, CompanionItemData def, CompanionInstanceDto dto, int rarity, int quality)>();
            var companionsById = new Dictionary<int, CompanionInstanceDto>();
            if (snapshot.companions != null)
            {
                for (int i = 0; i < snapshot.companions.Length; i++)
                {
                    var dto = snapshot.companions[i];
                    if (dto.instanceId > 0) companionsById[dto.instanceId] = dto;
                }
            }

            // T-SOC-50: «Дрессировка» даёт +1 слот компаньона.
            var social = ProjectC.Skills.SocialSkillService.GetLocalProfile();
            int maxActive = _maxActiveCompanions + social.CompanionCapacityBonus;
            if (snapshot.items != null)
            {
                for (int i = 0; i < snapshot.items.Length; i++)
                {
                    InventoryItemDto item = snapshot.items[i];
                    if (item.quantity <= 0) continue;

                    var definition = ItemIconResolver.GetDefinition(item.itemId, item.itemName)
                                     as CompanionItemData;
                    if (definition == null || definition.companionPrefab == null) continue;

                    CompanionInstanceDto dto = default;
                    bool hasDto = item.instanceId > 0 && companionsById.TryGetValue(item.instanceId, out dto);
                    int key = hasDto ? item.instanceId : -item.itemId - 1; // legacy: стабильный ключ по itemId
                    candidates.Add((key, definition, hasDto ? dto : default,
                        hasDto ? dto.rarity : 0, hasDto ? dto.quality : 0));
                }
            }

            // T-COMP03: сервер активирует компаньонов по редкости → качеству → instanceId.
            // Клиент обязан выбрать тот же набор, иначе видимый компаньон и его бонусы расходятся.
            candidates.Sort((a, b) =>
            {
                int cmp = b.rarity.CompareTo(a.rarity);
                if (cmp != 0) return cmp;
                cmp = b.quality.CompareTo(a.quality);
                if (cmp != 0) return cmp;
                return a.key.CompareTo(b.key);
            });

            var wanted = new List<(int key, CompanionItemData def, CompanionInstanceDto dto)>(candidates.Count);
            for (int i = 0; i < candidates.Count && wanted.Count < maxActive; i++)
                wanted.Add((candidates[i].key, candidates[i].def, candidates[i].dto));

            var stale = new List<int>();
            foreach (var pair in _active)
            {
                bool stillWanted = false;
                for (int i = 0; i < wanted.Count; i++)
                {
                    if (wanted[i].key != pair.Key) continue;
                    stillWanted = true;
                    break;
                }
                if (!stillWanted) stale.Add(pair.Key);
            }

            for (int i = 0; i < stale.Count; i++) Despawn(stale[i]);

            for (int i = 0; i < wanted.Count; i++)
            {
                var entry = wanted[i];
                if (_active.ContainsKey(entry.key)) continue;
                Spawn(entry.key, entry.def, entry.dto);
            }
        }

        private void Spawn(int key, CompanionItemData definition, CompanionInstanceDto dto)
        {
            Vector3 position = transform.position;
            Quaternion rotation = Quaternion.LookRotation(transform.forward, Vector3.up);
            GameObject instance = Instantiate(definition.companionPrefab, position, rotation);
            string displayName = !string.IsNullOrEmpty(dto.displayName) ? dto.displayName : definition.itemName;
            instance.name = $"[Companion] {displayName} ({definition.companionKind})";

            var agent = instance.GetComponent<CompanionAgent>();
            if (agent == null)
            {
                Debug.LogError($"[Companions] Prefab '{definition.companionPrefab.name}' has no CompanionAgent.");
                Destroy(instance);
                return;
            }

            agent.Initialize(transform, definition);
            agent.ApplyOwnerSkillBoost(ProjectC.Skills.SocialSkillService.GetLocalProfile().CompanionPowerMult);
            if (dto.instanceId > 0)
            {
                agent.ApplyVariationPower(dto.companionPowerBps);
                var palette = instance.GetComponent<CompanionPalette>();
                if (palette != null)
                {
                    palette.ApplyVariation(dto.hueShiftDeg, dto.accentHueShiftDeg,
                        dto.glowBps / 10000f, dto.scaleBps / 10000f, dto.paintVariant);
                }
                var audio = instance.GetComponent<CompanionAudio>();
                if (audio != null) audio.SetPitchOffset(dto.audioPitchBps / 10000f);
            }
            _active[key] = agent;
            if (_debugLog)
                Debug.Log($"[Companions] Deployed {displayName} (kind={definition.companionKind})", this);
        }

        private void Despawn(int key)
        {
            if (!_active.TryGetValue(key, out var agent)) return;
            _active.Remove(key);
            if (agent != null) Destroy(agent.gameObject);
            if (_debugLog) Debug.Log($"[Companions] Recalled key={key}", this);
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
