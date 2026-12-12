// Project C: Knowledge System V3
// KnowledgeRevealTrigger: server-authoritative MonoBehaviour для trigger zone.
// Дизайнер кидает ассеты в инспектор — игрок открывает их при входе в зону.
// Design: docs/Character/Knowledges/07_KNOWLEDGE_SYSTEM_V3_INTEGRATION_PLAN.md §4 V3.2

using UnityEngine;
using UnityEngine.Events;
using Unity.Netcode;
using ProjectC.Skills;
using ProjectC.Crafting;
using ProjectC.Quests;
using ProjectC.Factions;

namespace ProjectC.Knowledge
{
    [RequireComponent(typeof(Collider))]
    public class KnowledgeRevealTrigger : MonoBehaviour
    {
        [Header("Ассеты, открываемые при активации")]
        public SkillNodeConfig[] skillsToReveal;
        public RecipeData[] recipesToReveal;
        public FactionDefinition[] factionsToReveal;
        public NpcDefinition[] npcsToReveal;

        [Header("Заводы VEIL (T-KNFACT01)")]
        [Tooltip("Стабильные factoryId вида veilfactory-{seed}-{i:D2}-{j:D2} (реестр спавнера после скана).")]
        public string[] veilFactoryIdsToReveal;

        [Header("Активация")]
        [Tooltip("Сработать только один раз (рекомендуется для зон).")]
        public bool triggerOnce = true;

        [Tooltip("Теги объектов, которые считаются игроком.")]
        public string[] playerTags = { "Player" };

        [Tooltip("Событие вызывается на сервере после открытия знаний (VFX, звук).")]
        public UnityEvent onRevealed;

        private readonly System.Collections.Generic.HashSet<ulong> _triggeredClients = new System.Collections.Generic.HashSet<ulong>();

        private void Awake()
        {
            var col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            // Server-only: триггер существует на всех машинах, RPC не нужен
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;

            if (!MatchesPlayerTag(other)) return;

            var netObj = other.GetComponentInParent<NetworkObject>();
            if (netObj == null) return;
            ulong clientId = netObj.OwnerClientId;
            // FIX T-CRAFT-REV01: В NGO OwnerClientId == 0 — это Хост! Проверяем per-player вместо отсечения 0.
            if (triggerOnce && _triggeredClients.Contains(clientId)) return;

            var allAssets = CollectAssets();
            int unlocked = 0;
            if (KnowledgeManager.Instance != null)
                unlocked = KnowledgeManager.Instance.UnlockAll(clientId, allAssets);

            // T-KNFACT01: заводы тем же триггером (знания-снапшоты шлёт сам фасад).
            if (veilFactoryIdsToReveal != null && veilFactoryIdsToReveal.Length > 0)
            {
                var km = KnowledgeManager.EnsureCreated();
                for (int i = 0; i < veilFactoryIdsToReveal.Length; i++)
                {
                    if (km.UnlockFactoryKnowledge(clientId, veilFactoryIdsToReveal[i])) unlocked++;
                }
            }

            // T-CB20/K07: помечаем сработавшим только при осмысленной попытке. Раньше Add стоял
            // безоговорочно: ранний вход до готовности менеджера/сканера заводов навсегда
            // «съедал» триггер в этой серверной сессии. Теперь: unlocked>0 — готово; менеджер
            // был готов и заводов в триггере нет (0 новых = уже известно) — готово; иначе повтор при следующем входе.
            bool veilPending = veilFactoryIdsToReveal != null && veilFactoryIdsToReveal.Length > 0 && unlocked == 0;
            if (triggerOnce && !veilPending && (unlocked > 0 || KnowledgeManager.Instance != null))
                _triggeredClients.Add(clientId);
            // T-QKN01: событие — только при реально открытых знаниях (раньше VFX/звук
            // срабатывали и при нуле новых, и при отсутствующем менеджере).
            if (unlocked > 0) onRevealed?.Invoke();
        }

        // T-QKN01: пустой playerTags раньше означал «любой коллайдер» (мусор, животное —
        // триггер срабатывал от любого объекта с NetworkObject). Теперь — никто,
        // с однократным предупреждением в лог.
        private bool _warnedEmptyTags;

        private bool MatchesPlayerTag(Collider other)
        {
            if (playerTags == null || playerTags.Length == 0)
            {
                if (!_warnedEmptyTags)
                {
                    _warnedEmptyTags = true;
                    Debug.LogWarning($"[KnowledgeRevealTrigger] {name}: playerTags пуст — триггер никого не пропускает (укажите тег игрока).", this);
                }
                return false;
            }
            for (int i = 0; i < playerTags.Length; i++)
            {
                if (other.CompareTag(playerTags[i])) return true;
            }
            return false;
        }

        private Object[] CollectAssets()
        {
            int count = 0;
            if (skillsToReveal != null) count += skillsToReveal.Length;
            if (recipesToReveal != null) count += recipesToReveal.Length;
            if (factionsToReveal != null) count += factionsToReveal.Length;
            if (npcsToReveal != null) count += npcsToReveal.Length;

            var all = new Object[count];
            int idx = 0;

            if (skillsToReveal != null)
                for (int i = 0; i < skillsToReveal.Length; i++)
                    all[idx++] = skillsToReveal[i];
            if (recipesToReveal != null)
                for (int i = 0; i < recipesToReveal.Length; i++)
                    all[idx++] = recipesToReveal[i];
            if (factionsToReveal != null)
                for (int i = 0; i < factionsToReveal.Length; i++)
                    all[idx++] = factionsToReveal[i];
            if (npcsToReveal != null)
                for (int i = 0; i < npcsToReveal.Length; i++)
                    all[idx++] = npcsToReveal[i];

            return all;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            var col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;

            // Validate recipeIds
            if (recipesToReveal != null)
            {
                foreach (var r in recipesToReveal)
                {
                    if (r != null && string.IsNullOrEmpty(r.RecipeId))
                        Debug.LogWarning($"[KnowledgeRevealTrigger] Recipe '{r.name}' has empty recipeId — knowledge unlock will fail.", this);
                }
            }
            // Validate skillIds
            if (skillsToReveal != null)
            {
                foreach (var s in skillsToReveal)
                {
                    if (s != null && string.IsNullOrEmpty(s.skillId))
                        Debug.LogWarning($"[KnowledgeRevealTrigger] Skill '{s.name}' has empty skillId — knowledge unlock will fail.", this);
                }
            }
        }
#endif
    }
}
