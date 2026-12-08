// =====================================================================================
// PickupItem.cs — подбираемый предмет в мире (Project C: The Clouds)
// =====================================================================================
// Документация:
//   • docs/dev/INVENTORY_V2_REFACTOR.md — Phase 3 (PickupItem → InventoryClientState)
//
// Phase 3 ИЗМЕНЕНИЯ:
//   • Раньше: Collect() просто gameObject.SetActive(false). Предмет исчезал, но НЕ
//     попадал в инвентарь — цепочка была разорвана.
//   • Теперь: Collect() просит InventoryClientState → InventoryServer → валидация на
//     сервере → NetworkVariable<InventoryData> → InventoryClientState.OnSnapshotUpdated
//     → UI обновляется → ВСЁ через OnInventoryResult мы деактивируем (или реактивируем
//     при ошибке) GameObject.
//
// LEGACY: collectOld() оставлен для совместимости, вызывается только в edit-mode / тестах.
// =====================================================================================

using UnityEngine;
using System.Collections.Generic;
using ProjectC.Items.Client;
using ProjectC.Items.Dto;

namespace ProjectC.Items
{
    /// <summary>
    /// Подбираемый предмет в мире.
    /// Имеет trigger-коллайдер, покачивается, при подборе через E отправляет RPC на сервер.
    /// </summary>
    public class PickupItem : MonoBehaviour, Core.IInteractable
    {
        [Header("Item Data")]
        public ItemData itemData;
        [Tooltip("itemId в InventoryWorld._itemDatabase. Проставляется сервером при server-spawn (drop). Если 0 — будет вычислен через GetOrRegisterItemId при Collect().")]
        public int itemId;   // public — server пишет после Instantiate (см. InventoryServer.RequestDropRpc)

        /// <summary>T-INV-STACK01: сколько штук в этом пикапе (дропнутый стек). Scene-placed = 1.</summary>
        [Tooltip("Количество штук в дропнутом стеке. Сервер выставляет при дропе; на клиент приходит через PickupItemNetworkState.Quantity.")]
        public int quantity = 1;

        [Tooltip("T-COMP03: instanceId скрафченного компаньона (0 = обычный предмет).")]
        public int instanceId;

        [Header("Settings")]
        public float floatSpeed = 1f;
        public float floatAmplitude = 0.2f;

        [Header("Interaction")]
        [Tooltip("Радиус взаимодействия (используется IInteractable)")]
        public float interactionRadius = 3f;

        // T-PICKUP-RIDE-01: если pickup лежит на движущейся палубе — бобаинг
        // работает в local space палубы (PickupDeckRide ставит local parent).
        // Базовая точка хранится либо в мире (_startPosition, parent==null),
        // либо в local space относительно палубы (читается из _deckRide._localStartPos).
        private Vector3 _startPosition;
        private Core.PickupDeckRide _deckRide;
        private bool _isCollected = false;
        private bool _isAwaitingServer = false;   // защита от двойного E
        // T-ITEM-VIS01: визуал может создаваться позже Start (server выставляет
        // itemData после Instantiate), поэтому храним источник и инстанс.
        private ItemData _visualItem;
        private GameObject _visualInstance;
        private bool _visualAligned;
        private ProjectC.Items.Network.PickupItemNetworkState _netState;
        private bool _netStateLookupDone;
        private float _nextRegistryRetry;
        private static Dictionary<string, ItemData> _itemsByNameCache;
        // T-PICKUP-RIDE-01 fix (2026-09-15): случайная фаза bob, чтобы все пикапы
        // не качались синхронно (общий Time.time без оффсета давал «общий батут»).
        private float _bobPhase;

        // IInteractable implementation
        public string InstanceId => gameObject.name + "_" + GetHashCode();
        public string DisplayName => itemData != null ? itemData.itemName : "Unknown Item";
        public float InteractionRadius => interactionRadius;
        public Vector3 Position => transform.position;

        private void Start()
                {
                    _startPosition = transform.position;
                    _bobPhase = Random.Range(0f, Mathf.PI * 2f);

                    // Ensure trigger collider exists
                    var collider = GetComponent<Collider>();
                    if (collider == null)
                    {
                        collider = gameObject.AddComponent<SphereCollider>();
                    }
                    collider.isTrigger = true;

                    if (!_isCollected)
                        Core.InteractableManager.RegisterPickup(this);

                    // T-PICKUP-RIDE-01: добавить PickupDeckRide (local carry на палубе корабля).
                    // Если компонент уже есть (например, на scene-placed pickup'е) — оставляем.
                    if (GetComponent<Core.PickupDeckRide>() == null)
                    {
                        _deckRide = gameObject.AddComponent<Core.PickupDeckRide>();
                    }
                    else
                    {
                        _deckRide = GetComponent<Core.PickupDeckRide>();
                    }

                    // Equipment Visual System (Phase 1, 2026-06-29):
                    // Если на пикапе нет ни одного child-renderer (visual по старинке лежит в сцене),
                    // но у itemData задан visualPrefab — спавним копию как child.
                    // Это даёт designer'у единый путь: назначить visualPrefab на ItemData один раз,
                    // и любой дроп (server-spawn через InventoryServer.RequestDropRpc) будет иметь меш.
                    EnsureVisualFromItemData();
                }

                /// <summary>
                /// Phase 1 (Equipment Visual System): если на этом GO нет child-renderer и
                /// у itemData есть visualPrefab — спавнит копию как child. Если в сцене уже
                /// есть visual (back-compat: scene-placed pickup) — не трогает.
                /// </summary>
                public void EnsureVisualFromItemData()
                {
                    // T-ITEM-VIS01: если сервер успел проставить только itemId,
                    // достаём ItemData из серверной базы.
                    if (itemData == null && itemId > 0)
                    {
                        itemData = ProjectC.Items.InventoryWorld.Instance?.GetItemDefinition(itemId);
                    }
                    _visualItem = itemData;
                    if (_visualInstance != null) return;
                    if (itemData == null || itemData.visualPrefab == null) return;

                    // T-ITEM-VIS01: старые пикапы имели пламейсхолдеры — куб из
                    // PickupItem_Test.prefab или примитив прямо на корне ([KeyRod_*]).
                    // Их нужно скрывать, иначе поверх нового visualPrefab остаётся куб.
                    // Настоящий дизайнерский визуал (свой меш/спрайт) не трогаем.
                    bool hasCustomVisual = false;
                    var existingRenderers = GetComponentsInChildren<Renderer>(true);
                    foreach (var r in existingRenderers)
                    {
                        if (r == null || !r.enabled) continue;
                        if (IsPlaceholderRenderer(r))
                        {
                            r.enabled = false;
                            continue;
                        }
                        hasCustomVisual = true;
                    }

                    if (hasCustomVisual) return; // визуал уже на месте

                    // Нет visual — спавним из itemData.visualPrefab.
                    var visualGo = Instantiate(itemData.visualPrefab, transform);
                    _visualInstance = visualGo;
                    visualGo.name = $"Visual_{itemData.itemName}";
                    // localPosition = identity: префаб уже позиционирован, дизайнер
                    // мог настроить transform внутри visualPrefab через Inspector.
                    visualGo.transform.localPosition = Vector3.zero;
                    // T-COMP02: поворот НЕ обнулять — у Blender-FBX в корне лежит
                    // осевая поправка (270° X); без неё модель лежит на боку.
                    // T-ITEM-VIS01: старые scene-pickup'ы масштабировали корень под примитив
                    // (например, тонкий стержень ключа). Компенсируем это, чтобы новый меш
                    // не сплющивало родительским scale.
                    // T-ITEM-VIS02: НЕ затирать собственный масштаб visualPrefab — он несёт
                    // размер модели (у FBX-архетипов корень ×100, у armor-префабов ~0.3).
                    // Замена на 1 превращала 30-см предмет в 3 мм — «визуала нет».
                    Vector3 authoredScale = visualGo.transform.localScale;
                    visualGo.transform.localScale =
                        Vector3.Scale(authoredScale, GetInverseLossyScale(transform));

                    // Disable все коллайдеры внутри visualPrefab (иначе будет конфликт с нашим trigger).
                    foreach (var col in visualGo.GetComponentsInChildren<Collider>(true))
                    {
                        if (col != null) col.enabled = false;
                    }

                }

                private static Vector3 GetInverseLossyScale(Transform t)
                {
                    Vector3 s = t.lossyScale;
                    return new Vector3(
                        Mathf.Approximately(s.x, 0f) ? 1f : 1f / s.x,
                        Mathf.Approximately(s.y, 0f) ? 1f : 1f / s.y,
                        Mathf.Approximately(s.z, 0f) ? 1f : 1f / s.z);
                }

                /// <summary>
                /// T-ITEM-VIS01: встроенные примитивы Unity (Cube/Sphere/…) и renderer
                /// на корне пикапа — это старые заглушки, а не дизайнерский визуал.
                /// </summary>
                private bool IsPlaceholderRenderer(Renderer r)
                {
                    if (r is SpriteRenderer) return false;
                    if (r.gameObject == gameObject) return true;

                    var meshFilter = r.GetComponent<MeshFilter>();
                    if (meshFilter == null || meshFilter.sharedMesh == null) return true;

                    switch (meshFilter.sharedMesh.name)
                    {
                        case "Cube":
                        case "Cube Instance":
                        case "Sphere":
                        case "Sphere Instance":
                        case "Cylinder":
                        case "Cylinder Instance":
                        case "Capsule":
                        case "Capsule Instance":
                        case "Plane":
                        case "Plane Instance":
                        case "Quad":
                        case "Quad Instance":
                            return true;
                        default:
                            return false;
                    }
                }

        private void Update()
        {
            // Visual bobbing (остановлено если собран)
            if (!_isCollected)
            {
                // T-ITEM-VIS01: дозапуск визуала, если itemData пришёл после Start.
                if (itemData == null)
                {
                    TryResolveItemDataFromNetwork();
                }
                if (_visualItem != itemData)
                {
                    EnsureVisualFromItemData();
                }
                if (_visualInstance != null && !_visualAligned)
                {
                    AlignVisualToGround();
                }
                // T-PICKUP-RIDE-01 fix (2026-09-15): на палубе НЕ трогаем transform.position —
                // LateUpdate PickupDeckRide сам двигает его за палубой через carry-формулу
                // (и тянет за собой базу бобаинга). В свободном режиме — ApplyFreeBob
                // вокруг стабильной базы. Старая связка «RefreshWorldBase каждый кадр +
                // запись позиции» была интегратором синуса (~60× усиление) — все пикапы
                // синхронно прыгали «как на батуте». См. docs/dev/PICKUP_BOB_INTEGRATOR_FIX.md.
                if (_deckRide == null || _deckRide.DeckParent == null)
                {
                    Vector3 bob = Vector3.up * Mathf.Sin(Time.time * floatSpeed + _bobPhase) * floatAmplitude;
                    _deckRide?.ApplyFreeBob(bob);
                }
                transform.Rotate(Vector3.up, 30f * Time.deltaTime);
            }
        }

        private void OnEnable()
        {
            if (!_isCollected)
            {
                Core.InteractableManager.RegisterPickup(this);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            // Register with InteractableManager when player enters trigger
            if (other.CompareTag("Player") || other.GetComponent<CharacterController>() != null)
            {
                Core.InteractableManager.RegisterPickup(this);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            // Не удаляем из InteractableManager в OnTriggerExit: FindNearestPickup проверяет
            // точную дистанцию, а выключение CharacterController в GlobalCoordinates вызывало ложный Exit.
        }

        private void OnDisable()
        {
            // Ensure cleanup when object is disabled
            Core.InteractableManager.UnregisterPickup(this);
        }

        /// <summary>
        /// Phase 3 (INVENTORY_V2_REFACTOR.md): запросить pickup у сервера.
        /// Вызывается из NetworkPlayer.Update при E (или из ItemPickupSystem).
        /// НЕ деактивирует сразу — ждёт server confirmation через OnInventoryResult.
        /// T-KEY-05: для Key-предметов читает instanceId из KeyRodInstanceBinding.
        /// </summary>
        public void Collect()
        {
            if (_isCollected || itemData == null) return;
            if (_isAwaitingServer)
            {
                // Защита от двойного E / спама
                return;
            }

            // Получить itemId: сначала пробуем прямое поле (если server-spawn).
            // Fallback: вычислить через InventoryWorld (для scene-placed pickup'ов).
            int itemId = this.itemId;
            if (itemId <= 0)
            {
                itemId = ProjectC.Items.InventoryWorld.Instance?.GetOrRegisterItemId(itemData) ?? -1;
            }
            if (itemId < 0)
            {
                Debug.LogWarning($"[PickupItem] Cannot resolve itemId for {itemData?.itemName} (InventoryWorld.Instance == null? Network not started?)");
                return;
            }

            // P1-refactor: для Key instanceId=0 (TryPickup найдёт Active+NONE).
            // T-COMP03: для компаньонов instanceId приходит с сервера.
            int pickupInstanceId = instanceId;

            // Попробовать отправить запрос через новый v2 client state
            var clientState = ProjectC.Items.Client.InventoryClientState.Instance;
            if (clientState != null)
            {
                _isAwaitingServer = true;
                int pickupQty = quantity > 0 ? quantity : 1;
                // T-KEY-05: передаём instanceId (0 для обычных предметов)
                // T-INV-STACK01: quantity — дропнутый стек подбирается целиком
                clientState.RequestPickup(itemId, itemData.itemType, pickupInstanceId, transform.position, pickupQty,
                    HandlePickupResult);
            }
            else
            {
                // Крайний случай: нет v2 client state. Fallback на legacy — деактивируем молча.
                Debug.LogWarning($"[PickupItem] No InventoryClientState, falling back to legacy collect. {itemData.itemName}");
                ForceCollect();
            }
        }

        /// <summary>
        /// Обработка результата pickup от сервера.
        /// Подписка одноразовая: после обработки — отписка.
        /// </summary>
        private void HandlePickupResult(InventoryResultDto result)
        {
            _isAwaitingServer = false;

            if (result.IsSuccess)
            {
                _isCollected = true;
                gameObject.SetActive(false);
                Core.InteractableManager.UnregisterPickup(this);
                Debug.Log($"[PickupItem] {itemData?.itemName} успешно подобран");
            }
            else
            {
                // Failure: не деактивируем — пусть висит, попробуют ещё раз
                string msg = !string.IsNullOrEmpty(result.message)
                    ? result.message
                    : InventoryClientState.LocalizeResultCode((InventoryResultCode)result.code);
                Debug.LogWarning($"[PickupItem] Pickup failed: {msg}");
            }
        }

        /// <summary>
        /// LEGACY: принудительно деактивировать (без server RPC).
        /// Используется ТОЛЬКО в edge-cases: нет network, edit-mode, тесты.
        /// </summary>
        public void ForceCollect()
        {
            if (_isCollected || itemData == null) return;
            _isCollected = true;
            gameObject.SetActive(false);
            Core.InteractableManager.UnregisterPickup(this);
        }

        /// <summary>
        /// T-ITEM-VIS01: клиент получает только itemId по сети; ItemData
        /// восстанавливаем из ItemRegistry (тот же id, что на сервере).
        /// </summary>
        private void TryResolveItemDataFromNetwork()
        {
            if (_netState == null && !_netStateLookupDone)
            {
                _netState = GetComponent<ProjectC.Items.Network.PickupItemNetworkState>();
                _netStateLookupDone = true;
            }
            if (_netState == null) return;

            int networkedId = _netState.ItemId.Value;
            if (networkedId <= 0) return;

            // T-INV-STACK01: количество в дропнутом стеке (сервер → все клиенты).
            quantity = Mathf.Max(1, _netState.Quantity.Value);
            instanceId = _netState.InstanceId.Value;

            if (ItemRegistry.Instance == null && Time.time >= _nextRegistryRetry)
            {
                _nextRegistryRetry = Time.time + 2f;
                var registry = Resources.Load<ItemRegistry>("Items/Data/ItemRegistry");
                if (registry == null) registry = Resources.Load<ItemRegistry>("ItemRegistry");
                if (registry != null) ItemRegistry.SetInstance(registry);
            }

            if (ItemRegistry.Instance != null &&
                ItemRegistry.Instance.TryGetItem(networkedId, out var definition) &&
                definition != null)
            {
                itemData = definition;
                itemId = networkedId;
                return;
            }

            // Ассеты вне ItemRegistry (экипировка/модули) ищем по имени.
            var networkedName = _netState.ItemName.Value.ToString();
            if (!string.IsNullOrEmpty(networkedName))
            {
                itemData = FindItemByName(networkedName);
                if (itemData != null) itemId = networkedId;
            }
        }

        private static ItemData FindItemByName(string itemName)
        {
            if (string.IsNullOrEmpty(itemName)) return null;

            if (_itemsByNameCache == null)
            {
                _itemsByNameCache = new Dictionary<string, ItemData>(System.StringComparer.OrdinalIgnoreCase);
                CacheItems(_itemsByNameCache, Resources.LoadAll<ItemData>("Items"));
                CacheItems(_itemsByNameCache, Resources.LoadAll<ItemData>("Equipment"));
            }

            return _itemsByNameCache.TryGetValue(itemName, out var definition) ? definition : null;
        }

        private static void CacheItems(Dictionary<string, ItemData> cache, ItemData[] items)
        {
            if (items == null) return;
            foreach (var item in items)
            {
                if (item == null || string.IsNullOrEmpty(item.itemName)) continue;
                cache[item.itemName] = item;
            }
        }

        /// <summary>
        /// T-ITEM-VIS01: ставит низ модели на точку пикапа, чтобы предмет
        /// не утопал в полу/палубе. Повторяется, пока Renderer.bounds не станет валидным.
        /// </summary>
        private void AlignVisualToGround()
        {
            var renderers = _visualInstance.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }
            if (bounds.size.y <= 0.0001f) return; // bounds ещё не посчитаны

            float parentScaleY = Mathf.Abs(transform.lossyScale.y);
            if (parentScaleY < 0.0001f) parentScaleY = 1f;

            float worldOffset = (transform.position.y + floatAmplitude) - bounds.min.y;
            Vector3 localPosition = _visualInstance.transform.localPosition;
            _visualInstance.transform.localPosition =
                new Vector3(localPosition.x, worldOffset / parentScaleY, localPosition.z);
            _visualAligned = true;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, interactionRadius);
        }
    }
}
