// CraftingStation.cs (T-C04) - scene-placed NetworkBehaviour. Server: state machine +
// CompleteCraft. Client: trigger register + IInteractable. Pattern: ResourceNode T-G02.
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using ProjectC.Core;
using ProjectC.Items;
using MetaReq = ProjectC.MetaRequirement.MetaRequirement;

namespace ProjectC.Crafting
{
    [DisallowMultipleComponent]
    public class CraftingStation : NetworkBehaviour, IInteractable
    {
        [Header("Config")]
        [SerializeField] private CraftingStationConfig _config;

        [Header("MetaRequirement (tool check, optional)")]
        [SerializeField] private MetaReq _metaRequirement;

        // ==========================================================
        // Replicated state
        // ==========================================================
        private readonly NetworkVariable<CraftingJobState> _replicatedState = new NetworkVariable<CraftingJobState>(
            CraftingJobState.Empty,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<ulong> _jobOwnerClientId = new NetworkVariable<ulong>(
            CraftingJob.NoOwner, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<FixedString64Bytes> _activeRecipeId = new NetworkVariable<FixedString64Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // T-PERF02: гонка старта спамит варнингом N раз — достаточно 1 раза за домен.
        private static bool s_warnedServerNull;

        public CraftingStationConfig Config => _config;
        public CraftingJobState CurrentState => _replicatedState.Value;
        public ulong CurrentOwner => _jobOwnerClientId.Value;
        public string ActiveRecipeId => _activeRecipeId.Value.ToString();

        // IInteractable
        public string InstanceId => NetworkObjectId.ToString();
        public string DisplayName => _config != null ? _config.DisplayName : "Станция";
        public float InteractionRadius => _config != null ? _config.InteractRadius : 4f;
        public Vector3 Position => transform.position;

        // ==========================================================
        // Unity lifecycle
        // ==========================================================
        private void Awake()
        {
            if (_metaRequirement == null) _metaRequirement = GetComponent<MetaReq>();
            InitAnimation();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Debug.Log($"[CraftingStation {NetworkObjectId}] OnNetworkSpawn: IsServer={IsServer}, config={(_config!=null?_config.DisplayName:"NULL")}");

            // T-C07b: регистрируем рецепты и предметы на обоих (Host — одна статика)
            if (_config != null)
            {
                foreach (var r in _config.AllowedRecipes)
                {
                    if (r == null) continue;
                    CraftingWorld.RegisterRecipe(r);
                    // T2: регистрируем itemId через InventoryWorld (единый реестр)
                    foreach (var ing in r.Ingredients)
                    {
                        if (ing.item != null) InventoryWorld.Instance?.GetOrRegisterItemId(ing.item);
                        // T-GT01: альтернативы ИЛИ-слотов регистрируем тем же реестром
                        if (ing.alternatives != null)
                            foreach (var alt in ing.alternatives)
                                if (alt != null) InventoryWorld.Instance?.GetOrRegisterItemId(alt);
                    }
                    foreach (var outItem in r.Outputs) { if (outItem.item != null) InventoryWorld.Instance?.GetOrRegisterItemId(outItem.item); }
                }
            }

            // T-C07b: client-side анимация
            SubscribeStateChanged();

            if (IsServer)
            {
                if (CraftingServer.Instance == null)
                {
                    // T-PERF02: гонка старта; recovery не подтверждён — варнинг 1 раз за домен, не N раз.
                    if (!s_warnedServerNull)
                    {
                        s_warnedServerNull = true;
                        Debug.LogWarning($"[CraftingStation {NetworkObjectId}] OnNetworkSpawn: CraftingServer.Instance==null. Регистрация не произойдёт.", this);
                    }
                }
                else
                {
                    CraftingWorld.RegisterStation(NetworkObjectId, this);
                    Debug.Log($"[CraftingStation {NetworkObjectId}] Registered in CraftingWorld. Recipes: {(_config?.AllowedRecipes?.Count ?? 0)}");
                }
            }
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            UnsubscribeStateChanged();
            if (IsServer && CraftingServer.Instance != null)
            {
                CraftingWorld.UnregisterStation(NetworkObjectId);
            }
        }

        // ==========================================================
        // Trigger регистрация
        // ==========================================================
        private void OnTriggerEnter(Collider other)
        {
            if (!other.CompareTag("Player")) return;
            InteractableManager.RegisterCraftingStation(this);
        }

        private void OnTriggerExit(Collider other)
        {
            if (!other.CompareTag("Player")) return;
            InteractableManager.UnregisterCraftingStation(this);
        }

        // ==========================================================
        // Server-side API (called by CraftingServer)
        // ==========================================================

        /// <summary>Можно ли начать крафт? (Server-only, вызывается из CraftingServer.StartCraftRpc)</summary>
        public bool CanStartCraft(ulong clientId, out string reason)
        {
            reason = "";
            if (_config == null) { reason = "CraftingStation: _config == null"; return false; }
            if (_replicatedState.Value == CraftingJobState.InProgress) { reason = "Крафт уже идёт"; return false; }
            if (_replicatedState.Value == CraftingJobState.Completed) { reason = "Крафт завершён, заберите результат"; return false; }

            // MetaReq tool check
            if (_metaRequirement != null && !_metaRequirement.CanPlayerUse(clientId, out reason))
            {
                return false;
            }
            return true;
        }

        /// <summary>Запуск крафта. Server-only. CraftingServer вызывает после проверок.</summary>
        public void ServerStartCraft(ulong clientId, string recipeId, float startTime, float duration, System.Collections.Generic.List<CommittedIngredientDto> committed, string resultItemName)
        {
            _jobOwnerClientId.Value = clientId;
            _activeRecipeId.Value = new FixedString64Bytes(recipeId ?? string.Empty);
            _replicatedState.Value = CraftingJobState.InProgress;
            // обновим CraftingWorld.GetJob(this.netId)
            var job = CraftingWorld.GetJob(NetworkObjectId);
            if (job != null)
            {
                job.OwnerClientId = clientId;
                job.RecipeId = recipeId;
                job.State = CraftingJobState.InProgress;
                job.StartTime = startTime;
                job.Duration = duration;
                job.ResultItemName = resultItemName;
                job.Committed.Clear();
                job.Committed.AddRange(committed);
            }
        }

        /// <summary>Отмена. Server-only.</summary>
        public void ServerCancelCraft()
        {
            _replicatedState.Value = CraftingJobState.Empty;
            _jobOwnerClientId.Value = CraftingJob.NoOwner;
            _activeRecipeId.Value = default;
            var job = CraftingWorld.GetJob(NetworkObjectId);
            if (job != null)
            {
                // B2: ресурсы возвращены в CancelCraftRpc. Здесь только сброс состояния.
                job.Reset();
            }
        }

        /// <summary>Сбор готового результата. Server-only. Сбрасывает в Empty.</summary>
        public void ServerCollect()
        {
            _replicatedState.Value = CraftingJobState.Empty;
            _jobOwnerClientId.Value = CraftingJob.NoOwner;
            _activeRecipeId.Value = default;
            var job = CraftingWorld.GetJob(NetworkObjectId);
            if (job != null) job.Reset();
        }

        /// <summary>
        /// Завершение крафта (CraftingWorld.OnTick). Server-only. Переход InProgress → Completed.
        /// Имя метода зафиксировано: CraftingWorld.OnTick вызывает его через reflection (T-C02 forward-binding).
        /// FIX T-C07: также обновляем job.State — иначе BuildSnapshot продолжит слать state=2.
        /// </summary>
        public void CompleteCraft()
        {
            if (_replicatedState.Value != CraftingJobState.InProgress) return;
            _replicatedState.Value = CraftingJobState.Completed;
            // Критично: обновляем job.State — BuildSnapshot читает оттуда.
            // Если не обновить — клиент навсегда видит InProgress (state=2).
            var job = CraftingWorld.GetJob(NetworkObjectId);
            if (job != null) job.State = CraftingJobState.Completed;
        }

        // ==========================================================
        // Client-side: Open crafting window on F (handled in NetworkPlayer)
        // ==========================================================
        public void OnInteracted()
        {
            // T-C06: CraftingWindow.Show(NetworkObjectId, _config)
            // T-C05: CraftingClientState.RequestSubscribe(NetworkObjectId)
            // Пока — заглушка
            Debug.Log($"[CraftingStation {NetworkObjectId}] OnInteracted: name='{DisplayName}' state={_replicatedState.Value}");
        }

        // ==========================================================
        // Client-side: animation (T-C07c, pattern ResourceNode T-G06)
        // ==========================================================
        private Renderer _renderer;
        private MaterialPropertyBlock _mpb;
        private Vector3 _baseScale;
        private Coroutine _animCoroutine;
        private bool _onValueChangedSubscribed = false;
        private static readonly int _emissionColorId = Shader.PropertyToID("_EmissionColor");

        private void InitAnimation()
        {
            _renderer = GetComponent<Renderer>();
            if (_renderer != null)
            {
                // T-C07c: используем материальный ассет (как ResourceNode_Default) — emission пре-включён
                var mat = UnityEngine.Resources.Load<UnityEngine.Material>("Materials/CraftingStation_Default");
                if (mat != null)
                {
                    _renderer.sharedMaterial = mat;
                }
                else if (_renderer.sharedMaterial != null)
                {
                    // Fallback: runtime material — включаем emission вручную
                    mat = _renderer.sharedMaterial;
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor(_emissionColorId, new Color(0.05f, 0.05f, 0.1f));
                }
                _mpb = new MaterialPropertyBlock();
                _renderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(_emissionColorId, new Color(0.08f, 0.06f, 0.02f)); // warm dim idle
                _renderer.SetPropertyBlock(_mpb);
            }
            _baseScale = transform.localScale;
        }

        private void SubscribeStateChanged()
        {
            if (_onValueChangedSubscribed) return;
            _replicatedState.OnValueChanged += OnReplicatedStateChanged;
            OnReplicatedStateChanged(CraftingJobState.Empty, _replicatedState.Value);
            _onValueChangedSubscribed = true;
        }

        private void UnsubscribeStateChanged()
        {
            if (!_onValueChangedSubscribed) return;
            _replicatedState.OnValueChanged -= OnReplicatedStateChanged;
            _onValueChangedSubscribed = false;
        }

        private void OnReplicatedStateChanged(CraftingJobState previous, CraftingJobState current)
        {
            if (!IsClient) return;
            if (_animCoroutine != null) { StopCoroutine(_animCoroutine); _animCoroutine = null; }

            switch (current)
            {
                case CraftingJobState.Empty:
                case CraftingJobState.Buffered:
                    transform.localScale = _baseScale;
                    ApplyEmission(new Color(0.1f, 0.15f, 0.05f)); // dim green
                    break;
                case CraftingJobState.InProgress:
                    _animCoroutine = StartCoroutine(InProgressPulse());
                    break;
                case CraftingJobState.Completed:
                    ApplyEmission(new Color(0.3f, 0.5f, 0.2f)); // bright green flash
                    _animCoroutine = StartCoroutine(CompletedGlow());
                    break;
            }
        }

        private System.Collections.IEnumerator InProgressPulse()
        {
            float period = 1.5f;
            while (true)
            {
                float t = Mathf.Sin(Time.time * (2f * Mathf.PI / period));
                float scaleLerp = (t + 1f) * 0.5f; // 0..1
                float amp = 0.04f;
                transform.localScale = _baseScale * (1f + amp * scaleLerp);
                float emLerp = (t + 1f) * 0.5f;
                // HDR colors — видимое свечение (как ResourceNode)
                Color color = Color.Lerp(new Color(0.6f, 0.4f, 0.0f), new Color(2.0f, 1.2f, 0.0f), emLerp);
                ApplyEmission(color);
                yield return null;
            }
        }

        private System.Collections.IEnumerator CompletedGlow()
        {
            float duration = 0.8f;
            float elapsed = 0f;
            // HDR start — яркая вспышка
            Color startColor = new Color(1.5f, 2.5f, 0.5f);
            Color endColor = new Color(0.1f, 0.15f, 0.05f);
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float k = Mathf.Clamp01(elapsed / duration);
                ApplyEmission(Color.Lerp(startColor, endColor, k));
                yield return null;
            }
            _animCoroutine = null;
        }

        private void ApplyEmission(Color color)
        {
            if (_renderer == null || _mpb == null) return;
            _renderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(_emissionColorId, color);
            _renderer.SetPropertyBlock(_mpb);
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            float r = _config != null ? _config.InteractRadius : 4f;
            Gizmos.color = new Color(0.5f, 0.7f, 1f, 0.3f);
            Gizmos.DrawWireSphere(transform.position, r);
        }

        private void OnValidate()
        {
            if (_config == null) Debug.LogWarning($"[CraftingStation] '{gameObject.name}': _config не задан.", this);
        }
#endif
    }
}
