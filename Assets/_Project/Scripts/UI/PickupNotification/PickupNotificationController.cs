using System.Collections.Generic;
using ProjectC.Items;
using ProjectC.Items.Client;
using ProjectC.Items.Dto;
using ProjectC.UI.Client;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectC.UI.PickupNotification
{
    /// <summary>
    /// T-UI23: HUD уведомлений о получении/списании предметов.
    /// Подписан на InventoryClientState.OnSnapshotUpdated и считает разницу количеств
    /// по itemId между соседними снапшотами — поэтому покрывает любой источник:
    /// подбор PickupItem, копку в шахте, сбор ResourceNode, сундуки, крафт, награды,
    /// выбрасывание и прочие изменения инвентаря.
    /// Визуал: до 6 круглых значков на общей орбите в правой нижней четверти экрана
    /// (75% / 75%). Повторное получение того же предмета обновляет существующий кружок
    /// (цифры + анимация кольца), а не создаёт новый.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UIDocument))]
    public sealed class PickupNotificationController : MonoBehaviour
    {
        private const int MaxPending = 64;
        private const string WidgetName = "pickup-notification-hud";
        private const string LayerName = "pickup-notification-layer";

        [Header("Layout")]
        [Tooltip("Центр виджета по X в долях ширины экрана (0.75 = правая нижняя четверть).")]
        [SerializeField] private float _anchorXPercent = 0.75f;

        [Tooltip("Центр виджета по Y в долях высоты экрана от верха (0.75 = правая нижняя четверть).")]
        [SerializeField] private float _anchorYPercent = 0.75f;

        [Tooltip("Сторона квадратного контейнера орбиты (px при 1920x1080).")]
        [SerializeField] private float _widgetSize = 240f;

        [Tooltip("Радиус орбиты для 2..6 кружков (px).")]
        [SerializeField] private float _orbitRadius = 72f;

        [Tooltip("Максимум одновременно отслеживаемых предметов (кружков в орбите).")]
        [SerializeField] private int _maxSlots = 6;

        [Header("Timing")]
        [Tooltip("Сколько секунд кружок держится после последнего изменения.")]
        [SerializeField] private float _holdSeconds = 2.4f;

        [Tooltip("Длительность затухания кружка (секунды).")]
        [SerializeField] private float _fadeSeconds = 0.35f;

        [Tooltip("Длительность анимации заполнения кольца (секунды).")]
        [SerializeField] private float _fillSeconds = 0.34f;

        [Header("Panel")]
        [SerializeField] private string _panelSettingsResourcePath = "UI/GatheringPanelSettings";

        private struct ItemMeta
        {
            public byte type;
            public string name;
        }

        private struct PendingDelta
        {
            public int itemId;
            public byte type;
            public string itemName;
            public int delta;
            public int total;
        }

        private UIDocument _doc;
        private VisualElement _layer;
        private VisualElement _widget;
        private bool _built;
        private InventoryClientState _state;
        private bool _hasBaseline;
        private bool _layoutDirty;
        private float _appliedPanelWidth = -1f;
        private float _appliedPanelHeight = -1f;

        private readonly Dictionary<int, int> _totals = new Dictionary<int, int>(32);
        private readonly Dictionary<int, int> _newTotals = new Dictionary<int, int>(32);
        private readonly Dictionary<int, ItemMeta> _meta = new Dictionary<int, ItemMeta>(32);
        private readonly List<PendingDelta> _pending = new List<PendingDelta>(8);
        private readonly List<PickupNotificationSlot> _slots = new List<PickupNotificationSlot>(6);

        private void Awake()
        {
            _doc = GetComponent<UIDocument>();
        }

        private void OnEnable()
        {
            TryBuild();
            EnsureSubscribed();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            ClearSlots();
            _pending.Clear();
            _layer?.RemoveFromHierarchy();
            _layer = null;
            _widget = null;
            _built = false;
        }

        private void Update()
        {
            if (!_built) TryBuild();
            else EnsureAttached();

            EnsureSubscribed();

            if (_built)
            {
                UpdateAnchor(false);
                Tick(Time.unscaledTime, Time.unscaledDeltaTime);
            }
        }

        private void TryBuild()
        {
            if (_doc == null) _doc = GetComponent<UIDocument>();
            if (_doc == null) return;

            if (_doc.panelSettings == null && !string.IsNullOrEmpty(_panelSettingsResourcePath))
            {
                var settings = Resources.Load<PanelSettings>(_panelSettingsResourcePath);
                if (settings != null) _doc.panelSettings = settings;
            }
            if (_doc.panelSettings == null || _doc.rootVisualElement == null) return;

            var root = _doc.rootVisualElement;
            var old = root.Q<VisualElement>(LayerName);
            if (old != null) old.RemoveFromHierarchy();

            // T-UI23 fix: rootVisualElement UIDocument может не иметь размеров панели
            // (в отличие от сцены-плейс UIDocument), поэтому проценты/отступы считались
            // от нуля и виджет уезжал в левый верхний угол. Кладём полноэкранный слой
            // и позиционируем виджет в явных пикселях от реального размера панели.
            _layer = new VisualElement
            {
                name = LayerName,
                pickingMode = PickingMode.Ignore
            };
            _layer.style.position = Position.Absolute;
            _layer.style.left = 0f;
            _layer.style.top = 0f;
            _layer.style.right = 0f;
            _layer.style.bottom = 0f;
            _layer.style.flexGrow = 1f;
            root.Add(_layer);

            _widget = new VisualElement
            {
                name = WidgetName,
                pickingMode = PickingMode.Ignore
            };
            _widget.style.position = Position.Absolute;
            _widget.style.width = _widgetSize;
            _widget.style.height = _widgetSize;

            _layer.Add(_widget);
            _built = true;
            UpdateAnchor(true);

            FlushPending();
        }

        private void EnsureAttached()
        {
            if (_layer == null || _doc == null) return;
            if (_layer.panel != null) return;
            var root = _doc.rootVisualElement;
            if (root == null) return;
            if (_layer.parent != root) root.Add(_layer);
        }

        /// <summary>
        /// Позиция виджета в пикселях от центра правой нижней четверти (75% / 75%).
        /// Размер берём у корня панели UI Toolkit (полный экран), с fallback на слой,
        /// rootVisualElement и Screen — затем пересчитываем при смене разрешения.
        /// </summary>
        private void UpdateAnchor(bool force)
        {
            if (_widget == null) return;
            Vector2 size = GetPanelSize();
            if (size.x < 1f || size.y < 1f) return;

            if (!force
                && Mathf.Abs(size.x - _appliedPanelWidth) < 0.5f
                && Mathf.Abs(size.y - _appliedPanelHeight) < 0.5f)
                return;

            _appliedPanelWidth = size.x;
            _appliedPanelHeight = size.y;
            _widget.style.left = size.x * _anchorXPercent - _widgetSize * 0.5f;
            _widget.style.top = size.y * _anchorYPercent - _widgetSize * 0.5f;
        }

        private Vector2 GetPanelSize()
        {
            var panel = _widget != null ? _widget.panel : null;
            if (panel == null && _layer != null) panel = _layer.panel;
            if (panel == null && _doc != null && _doc.rootVisualElement != null)
                panel = _doc.rootVisualElement.panel;
            if (panel != null && panel.visualTree != null)
            {
                float width = panel.visualTree.resolvedStyle.width;
                float height = panel.visualTree.resolvedStyle.height;
                if (IsUsableSize(width, height)) return new Vector2(width, height);
            }
            if (_layer != null)
            {
                float width = _layer.resolvedStyle.width;
                float height = _layer.resolvedStyle.height;
                if (IsUsableSize(width, height)) return new Vector2(width, height);
            }
            if (_doc != null && _doc.rootVisualElement != null)
            {
                float width = _doc.rootVisualElement.resolvedStyle.width;
                float height = _doc.rootVisualElement.resolvedStyle.height;
                if (IsUsableSize(width, height)) return new Vector2(width, height);
            }
            return new Vector2(Screen.width, Screen.height);
        }

        private static bool IsUsableSize(float width, float height)
        {
            return !float.IsNaN(width) && !float.IsNaN(height)
                && !float.IsInfinity(width) && !float.IsInfinity(height)
                && width > 1f && height > 1f;
        }

        private void EnsureSubscribed()
        {
            var state = InventoryClientState.Instance;
            if (ReferenceEquals(state, _state)) return;

            if (_state != null) _state.OnSnapshotUpdated -= HandleSnapshot;
            _state = state;
            ResetBaseline();
            _pending.Clear();
            ClearSlots();
            if (_state != null)
            {
                _state.OnSnapshotUpdated += HandleSnapshot;
                // Если снапшот уже пришёл до подписки (переподключение/возврат HUD) —
                // берём текущее состояние как базу без всплеска уведомлений.
                if (_state.CurrentSnapshot.HasValue)
                {
                    BuildTotals(_state.CurrentSnapshot.Value);
                    CopyNewTotalsToCurrent();
                    _hasBaseline = true;
                }
            }
        }

        private void Unsubscribe()
        {
            if (_state != null)
            {
                _state.OnSnapshotUpdated -= HandleSnapshot;
                _state = null;
            }
        }

        private void ResetBaseline()
        {
            _totals.Clear();
            _newTotals.Clear();
            _meta.Clear();
            _hasBaseline = false;
        }

        private void ClearSlots()
        {
            for (int i = 0; i < _slots.Count; i++) _slots[i].Dispose();
            _slots.Clear();
            _layoutDirty = true;
        }

        private void HandleSnapshot(InventorySnapshotDto snapshot)
        {
            BuildTotals(snapshot);

            // Первый снапшот — база (загруженный инвентарь), уведомления не показываем.
            if (!_hasBaseline)
            {
                CopyNewTotalsToCurrent();
                _hasBaseline = true;
                return;
            }

            foreach (var kv in _newTotals)
            {
                _totals.TryGetValue(kv.Key, out int oldTotal);
                int delta = kv.Value - oldTotal;
                if (delta != 0) Emit(kv.Key, delta, kv.Value);
            }
            foreach (var kv in _totals)
            {
                if (kv.Value > 0 && !_newTotals.ContainsKey(kv.Key))
                    Emit(kv.Key, -kv.Value, 0);
            }

            CopyNewTotalsToCurrent();
        }

        private void BuildTotals(InventorySnapshotDto snapshot)
        {
            _newTotals.Clear();

            var items = snapshot.items;
            if (items == null) return;

            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                if (item.itemId <= 0 || item.quantity <= 0) continue;

                _newTotals.TryGetValue(item.itemId, out int current);
                _newTotals[item.itemId] = current + item.quantity;

                _meta.TryGetValue(item.itemId, out ItemMeta meta);
                meta.type = item.type;
                if (!string.IsNullOrEmpty(item.itemName)) meta.name = item.itemName;
                _meta[item.itemId] = meta;
            }
        }

        private void CopyNewTotalsToCurrent()
        {
            _totals.Clear();
            foreach (var kv in _newTotals) _totals[kv.Key] = kv.Value;
        }

        private void Emit(int itemId, int delta, int total)
        {
            _meta.TryGetValue(itemId, out ItemMeta meta);
            var info = new PendingDelta
            {
                itemId = itemId,
                type = meta.type,
                itemName = meta.name,
                delta = delta,
                total = total
            };

            if (!_built || _widget == null)
            {
                if (_pending.Count < MaxPending) _pending.Add(info);
                return;
            }

            ApplyDelta(info, Time.unscaledTime);
        }

        private void FlushPending()
        {
            if (_pending.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = 0; i < _pending.Count; i++) ApplyDelta(_pending[i], now);
            _pending.Clear();
        }

        private void ApplyDelta(in PendingDelta info, float now)
        {
            PickupNotificationSlot existing = null;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].ItemId == info.itemId && !_slots[i].IsRemoving)
                {
                    existing = _slots[i];
                    break;
                }
            }

            if (existing != null)
            {
                existing.ApplyDelta(info.delta, info.total, now);
                return;
            }

            if (_slots.Count >= Mathf.Max(1, _maxSlots))
            {
                int victim = 0;
                for (int i = 1; i < _slots.Count; i++)
                    if (_slots[i].ExpireAt < _slots[victim].ExpireAt) victim = i;
                _slots[victim].Dispose();
                _slots.RemoveAt(victim);
                _layoutDirty = true;
            }

            float center = _widgetSize * 0.5f;
            var start = new Vector2(
                center - PickupNotificationSlot.Width * 0.5f,
                center - PickupNotificationSlot.CircleCenterY);

            Sprite icon = ItemIconResolver.GetIcon(info.itemId, (ItemType)info.type, info.itemName);
            var slot = new PickupNotificationSlot(
                info.itemId,
                (ItemType)info.type,
                info.itemName,
                info.delta,
                info.total,
                start,
                now,
                _holdSeconds,
                _fillSeconds,
                _fadeSeconds,
                icon);
            _widget.Add(slot.Root);
            _slots.Add(slot);
            _layoutDirty = true;
        }

        private void Tick(float now, float deltaTime)
        {
            if (_layoutDirty)
            {
                ApplyLayout();
                _layoutDirty = false;
            }

            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                if (_slots[i].Tick(now, deltaTime)) continue;
                _slots[i].Dispose();
                _slots.RemoveAt(i);
                _layoutDirty = true;
            }

            if (_layoutDirty)
            {
                ApplyLayout();
                _layoutDirty = false;
            }
        }

        private void ApplyLayout()
        {
            int count = _slots.Count;
            if (count == 0) return;

            float center = _widgetSize * 0.5f;
            for (int i = 0; i < count; i++)
            {
                float radius = count <= 1 ? 0f : _orbitRadius;
                float angleDeg = count <= 1 ? 0f : -90f + i * (360f / count);
                float rad = angleDeg * Mathf.Deg2Rad;
                float x = center + Mathf.Cos(rad) * radius;
                float y = center + Mathf.Sin(rad) * radius;
                _slots[i].SetTargetPosition(new Vector2(
                    x - PickupNotificationSlot.Width * 0.5f,
                    y - PickupNotificationSlot.CircleCenterY));
            }
        }
    }
}
