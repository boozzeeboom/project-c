// T-Q11b: NpcController — MonoBehaviour для scene-placed NPC.
// Trigger collider + NpcDefinition ref + server-side validation.
// См. docs/NPC_quests/02_V2_ARCHITECTURE.md §2.5 (NPC runtime), AGENTS.md: pattern
// от ChestController / MetaRequirementController (PlayerInteractor chain).
//
// Lifecycle:
//   - Scene-placed (не NetworkObject) — NPC state server-validated через QuestServer, не
//     через NGO replicated state. NPC "position" статичен в scene, dialogue state — server-side.
//   - OnTriggerEnter/Exit: tracks local player proximity (server uses QuestWorld for state).
//   - Interact(): client → server RequestTalkToNpcRpc через PlayerInteractor.
//   - Visual placeholder: Cube primitive с `displayName` text (T-Q18: portrait + animator).

using System.Collections.Generic;
using UnityEngine;
using TMPro;
using ProjectC.Quests;

namespace ProjectC.Quests
{
    /// <summary>
    /// Scene-placed NPC. Триггер при подходе игрока + dialog tree on E-key.
    /// </summary>
    /// <remarks>
    /// T-Q11b: NpcController — simple trigger + visual. T-Q15+ добавит:
    ///   - animator trigger prefix
    ///   - visual variations (portrait, sprite)
    ///   - faction-based outline (зелёный/красный)
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public class NpcController : MonoBehaviour
    {
        [Header("NPC Identity")]
        [Tooltip("NpcDefinition SO (id, displayName, factionId, defaultDialogTree).")]
        [SerializeField] private NpcDefinition definition;

        [Header("Interaction")]
        [Tooltip("Distance для E-key trigger (default 2.5 — близко к collider).")]
        [SerializeField] private float interactionDistance = 2.5f;

        [Header("Visual (placeholder)")]
        [Tooltip("Optional SpriteRenderer — если null, создаётся Cube primitive.")]
        [SerializeField] private SpriteRenderer portraitRenderer;
        [Tooltip("Optional TMPro label — создаётся автоматически если null.")]
        [SerializeField] private TextMeshPro nameLabel;

        // Cached collider (must be trigger)
        private Collider _triggerCollider;

        // Track player proximity (server-side authoritative)
        private bool _playerInRange;

        // T-CROWD-ID (10.12.2026): рантайм-id толпы. У толпы определений (100) меньше тел —
        // тела делят базовый definition, но каждое обязано иметь уникальный ключ реестра,
        // иначе Dictionary перезаписывает тела и E-диалог достаётся лишь ~100 последним.
        // Базовый id definition при этом не меняется: сервер резолвит его через Definition.
        private string _runtimeNpcId;

        public string NpcId => !string.IsNullOrEmpty(_runtimeNpcId)
            ? _runtimeNpcId
            : (definition != null ? definition.npcId : "");
        /// <summary>Базовый id определения (без рантайм-суффикса толпы) — ключ для QuestDatabase.</summary>
        public string BaseNpcId => definition != null ? definition.npcId : "";
        public NpcDefinition Definition => definition;
        public float InteractionDistance => interactionDistance;

        /// <summary>
        /// Пилотная толпа PRIMUM: личность выдаётся в рантайме (один шаблон — много разных NPC).
        /// Аддитивно: регистрирует NPC в реестре (E-key пайплайн) и обновляет нейм-плейт.
        /// Поведение scene-placed NPC не меняется.
        /// </summary>
        public void SetDefinition(NpcDefinition def, TextMeshPro label = null, string runtimeNpcId = null)
        {
            // T-PERF69: тело из пула переиспользуется под другую запись раскладки —
            // снимаем прежний ключ, иначе в реестре E-диалога останется чужой id.
            string previousId = NpcId;
            definition = def;
            _runtimeNpcId = runtimeNpcId;
            if (!string.IsNullOrEmpty(previousId) && !string.Equals(previousId, NpcId, System.StringComparison.Ordinal)
                && Registry.TryGetValue(previousId, out var previous) && previous == this)
                Registry.Remove(previousId);
            if (label != null) nameLabel = label;
            if (!string.IsNullOrEmpty(NpcId)) Registry[NpcId] = this;
            if (def != null) NpcNameResolver.Register(def.npcId, def.displayName);
            if (nameLabel != null && def != null)
            {
                nameLabel.text = def.displayName;
                // T-CROWD-PERF (10.12.2026): плейт НЕ активируем здесь. Единственный вызывающий —
                // толпа PRIMUM, у которой видимостью плейта целиком управляет LOD в PrimumCrowdNpc
                // (радиус 28 м). Прежний SetActive(true) на спавне платил TMP OnEnable/Layout/GC
                // на каждого NPC (замер T300 06-37-39: OnEnable ×505 за спавн-сегмент), после чего
                // LOD тут же гасил плейт обратно. Текст на неактивном TMP не требует активации.
            }
        }

        /// <summary>T-PERF69: сброс trigger-состояния при возврате тела в пул.</summary>
        public void ResetInteractionState()
        {
            _playerInRange = false;
        }

        private void Awake()
        {
            // Ensure collider is trigger
            _triggerCollider = GetComponent<Collider>();
            if (_triggerCollider != null && !_triggerCollider.isTrigger)
            {
                Debug.LogWarning($"[NpcController:{name}] Collider is not trigger — fixing. " +
                                 "NPC interact area MUST be trigger to avoid blocking player movement.");
                _triggerCollider.isTrigger = true;
            }

            // Ensure visual: create Cube primitive if no portrait/label
            if (portraitRenderer == null && nameLabel == null && GetComponent<MeshRenderer>() == null)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.transform.SetParent(transform, false);
                cube.transform.localPosition = new Vector3(0, 0.5f, 0);
                cube.transform.localScale = new Vector3(0.8f, 1.5f, 0.8f);
                // Remove cube collider (we have our own trigger)
                var cubeCol = cube.GetComponent<Collider>();
                if (cubeCol != null) Destroy(cubeCol);
                // Color it based on faction (placeholder — blue for friendly)
                var mr = cube.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    mr.material.color = Color.cyan;
                }
            }

            // Ensure name label
            if (nameLabel == null && definition != null && !string.IsNullOrEmpty(definition.displayName))
            {
                var labelGo = new GameObject("NameLabel");
                labelGo.transform.SetParent(transform, false);
                labelGo.transform.localPosition = new Vector3(0, 2.0f, 0);
                nameLabel = labelGo.AddComponent<TextMeshPro>();
                nameLabel.text = definition.displayName;
                nameLabel.fontSize = 32;
                nameLabel.alignment = TextAlignmentOptions.Center;
                nameLabel.color = Color.yellow;
            }
        }

        // C4: server-side registry for distance checks (scene-placed NPCs).
        private static readonly Dictionary<string, NpcController> Registry = new Dictionary<string, NpcController>();

        private void OnEnable()
        {
            if (!string.IsNullOrEmpty(NpcId))
                Registry[NpcId] = this;
            if (definition != null) NpcNameResolver.Register(definition.npcId, definition.displayName);
        }

        private void OnDisable()
        {
            if (!string.IsNullOrEmpty(NpcId) && Registry.TryGetValue(NpcId, out var c) && c == this)
                Registry.Remove(NpcId);
        }

        /// <summary>C4: найти NpcController по npcId (для server-side distance check).</summary>
        public static NpcController Find(string npcId)
        {
            if (string.IsNullOrEmpty(npcId)) return null;
            return Registry.TryGetValue(npcId, out var c) ? c : null;
        }

        /// <summary>
        /// T-PERF09: ближайший доступный NPC из OnEnable/OnDisable-реестра.
        /// Сохраняет прежнее правило trigger-or-distance без FindObjectsByType на каждый запрос.
        /// </summary>
        public static NpcController FindNearest(Vector3 playerPosition, out float minDistance)
        {
            NpcController nearest = null;
            minDistance = float.MaxValue;
            foreach (var npc in Registry.Values)
            {
                if (npc == null || !npc.isActiveAndEnabled || npc.Definition == null) continue;
                if (!npc.PlayerInRange && !npc.IsWithinDistance(playerPosition)) continue;

                float distance = Vector3.Distance(playerPosition, npc.transform.position);
                if (distance < minDistance)
                {
                    minDistance = distance;
                    nearest = npc;
                }
            }
            return nearest;
        }

        // S11: реагировать только на local player (remote player'ы, особенно на host,
        // не должны двигать _playerInRange — иначе E-key выбирает чужого NPC).
        private static bool IsLocalPlayerCollider(Collider other)
        {
            var np = other != null ? other.GetComponentInParent<ProjectC.Player.NetworkPlayer>() : null;
            return np != null && np.IsLocalPlayer;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!other.CompareTag("Player")) return;
            if (!IsLocalPlayerCollider(other)) return;
            _playerInRange = true;
            if (Debug.isDebugBuild && ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[NpcController:{NpcId}] Player entered range");
        }

        private void OnTriggerExit(Collider other)
        {
            if (!other.CompareTag("Player")) return;
            if (!IsLocalPlayerCollider(other)) return;
            _playerInRange = false;
            if (Debug.isDebugBuild && ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[NpcController:{NpcId}] Player exited range");
        }

        /// <summary>True если local player в trigger range. T-Q11b: cheap check без raycast.</summary>
        public bool PlayerInRange => _playerInRange;

        /// <summary>Distance check (alternative к trigger — fallback если collider doesn't have isTrigger).</summary>
        public bool IsWithinDistance(Vector3 playerPosition)
        {
            return Vector3.Distance(transform.position, playerPosition) <= interactionDistance;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = _playerInRange ? Color.green : Color.yellow;
            Gizmos.DrawWireSphere(transform.position, interactionDistance);
        }
#endif
    }
}
