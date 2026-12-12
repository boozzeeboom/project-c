using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectC.UI
{
    /// <summary>
    /// Централизованный менеджер UI:
    /// - Отслеживает открытые панели (z-ordering)
    /// - Управляет приоритетами ввода (верхняя панель получает ввод)
    /// - Unified close (Escape закрывает верхнюю панель)
    /// - Cursor lock/unlock автоматически
    ///
    /// DefaultExecutionOrder = -200 — Update бежит ДО CharacterWindow.
    /// Это позволяет UIManager первым проверить Esc и решить:
    /// открыто ли CharacterWindow (через IsVisible ДО того, как он сам обработает Esc).
    ///
    /// Спринт 3: Задачи 3.2 + 3.6
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class UIManager : MonoBehaviour
    {
        public static UIManager Instance { get; private set; }

        [Header("Input Settings")]
        [Tooltip("Клавиша для закрытия верхней панели")]
        public KeyCode CloseKey = KeyCode.Escape;

        [Header("Audio Feedback")]
        [Tooltip("Звук клика по кнопке")]
        public AudioClip ClickSound;
        [Tooltip("Звук наведения на кнопку")]
        public AudioClip HoverSound;
        [Tooltip("Звук нажатия (до отпускания)")]
        public AudioClip PressSound;
        [Tooltip("Звук открытия панели")]
        public AudioClip OpenSound;
        [Tooltip("Звук закрытия панели")]
        public AudioClip CloseSound;
        [Tooltip("Звук ошибки")]
        public AudioClip ErrorSound;
        [Tooltip("Звук переключения вкладки")]
        public AudioClip TabSound;
        [Tooltip("Тик слайдера")]
        public AudioClip SliderSound;
        [Tooltip("Щелчок переключателя")]
        public AudioClip ToggleSound;
        [Tooltip("Опорная громкость UI (клипы нормализованы до −30 LUFS).")]
        [SerializeField, Range(0f, 1f)] private float _uiVolume = 0.5f;
        [SerializeField, Range(0f, 2f)] private float _hoverGain = 0.5f;
        [SerializeField, Range(0f, 2f)] private float _pressGain = 0.7f;
        [SerializeField, Range(0f, 2f)] private float _clickGain = 1f;
        [SerializeField, Range(0f, 2f)] private float _openGain = 0.8f;
        [SerializeField, Range(0f, 2f)] private float _closeGain = 0.7f;
        [SerializeField, Range(0f, 2f)] private float _tabGain = 0.9f;
        [SerializeField, Range(0f, 2f)] private float _sliderGain = 0.5f;
        [SerializeField, Range(0f, 2f)] private float _toggleGain = 0.9f;
        [SerializeField, Range(0f, 2f)] private float _errorGain = 1.2f;

        // T-SOUND05: публичные ручки для runtime-тюнера.
        public float UiVolume { get => _uiVolume; set => _uiVolume = Mathf.Max(0f, value); }
        public float HoverGain { get => _hoverGain; set => _hoverGain = Mathf.Max(0f, value); }
        public float PressGain { get => _pressGain; set => _pressGain = Mathf.Max(0f, value); }
        public float ClickGain { get => _clickGain; set => _clickGain = Mathf.Max(0f, value); }
        public float OpenGain { get => _openGain; set => _openGain = Mathf.Max(0f, value); }
        public float CloseGain { get => _closeGain; set => _closeGain = Mathf.Max(0f, value); }
        public float TabGain { get => _tabGain; set => _tabGain = Mathf.Max(0f, value); }
        public float SliderGain { get => _sliderGain; set => _sliderGain = Mathf.Max(0f, value); }
        public float ToggleGain { get => _toggleGain; set => _toggleGain = Mathf.Max(0f, value); }
        public float ErrorGain { get => _errorGain; set => _errorGain = Mathf.Max(0f, value); }

        private AudioSource _audioSource;
        private float _lastClickTime;
        private float _lastHoverTime;
        private float _lastSliderTime;
        private float _lastPanelSoundTime;
        private Selectable _hoveredSelectable;
        private Selectable _pressedSelectable;
        private Vector2 _lastMousePosition;
        private float _nextHoverRaycast;
        private UnityEngine.UIElements.VisualElement _hoveredToolkitTarget;
        private PointerEventData _pointerEventData;
        private EventSystem _pointerEventSystem;
        private static readonly List<RaycastResult> UiRaycastResults = new List<RaycastResult>();
        private readonly HashSet<UnityEngine.UIElements.VisualElement> _hookedUiRoots = new HashSet<UnityEngine.UIElements.VisualElement>();
        private readonly List<UnityEngine.UIElements.UIDocument> _uiDocuments = new List<UnityEngine.UIElements.UIDocument>();
        private readonly Dictionary<UnityEngine.UIElements.UIDocument, bool> _uiDocumentVisible = new Dictionary<UnityEngine.UIElements.UIDocument, bool>();
        private float _nextUiToolkitScan;
        private float _nextUiVisibilityScan;

        /// <summary>
        /// Стек открытых UI панелей (верхняя = последняя в списке)
        /// </summary>
        private List<UIPanelInfo> _openPanels = new List<UIPanelInfo>();

        /// <summary>
        /// Информация об открытой UI панели
        /// </summary>
        public class UIPanelInfo
        {
            public string PanelName;
            public int Priority; // Чем выше — тем важнее (получает ввод)
            public System.Action OnClose;
            public GameObject PanelObject;

            public UIPanelInfo(string name, int priority, System.Action onClose = null, GameObject obj = null)
            {
                PanelName = name;
                Priority = priority;
                OnClose = onClose;
                PanelObject = obj;
            }
        }

        private void Awake()
        {
            Debug.Log($"[UIManager] Awake called on {gameObject.name}, Instance={Instance}");
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                Debug.Log($"[UIManager] Instance set, DontDestroyOnLoad done");
            }
            else
            {
                Debug.LogWarning($"[UIManager] Duplicate detected, destroying {gameObject.name}");
                Destroy(gameObject);
                return;
            }

            // Создаём AudioSource для UI звуков
            _audioSource = gameObject.AddComponent<AudioSource>();
            ProjectC.Audio.AudioMixRouting.Apply(_audioSource, ProjectC.Audio.AudioChannel.Ui);
            _audioSource.playOnAwake = false;
            _audioSource.outputAudioMixerGroup = null;
            _audioSource.spatialBlend = 0f;
            _audioSource.bypassReverbZones = true;

            // T-SOUND03: клипы UI лежат в Resources, ссылки в сцене не нужны.
            if (ClickSound == null) ClickSound = Resources.Load<AudioClip>("Audio/UI/Ui_Click_01");
            if (OpenSound == null) OpenSound = Resources.Load<AudioClip>("Audio/UI/Ui_Open_01");
            if (CloseSound == null) CloseSound = Resources.Load<AudioClip>("Audio/UI/Ui_Close_01");
            if (ErrorSound == null) ErrorSound = Resources.Load<AudioClip>("Audio/UI/Ui_Error_01");
            if (HoverSound == null) HoverSound = Resources.Load<AudioClip>("Audio/UI/Ui_Hover_01");
            if (PressSound == null) PressSound = Resources.Load<AudioClip>("Audio/UI/Ui_Press_01");
            if (TabSound == null) TabSound = Resources.Load<AudioClip>("Audio/UI/Ui_Tab_01");
            if (SliderSound == null) SliderSound = Resources.Load<AudioClip>("Audio/UI/Ui_Slider_01");
            if (ToggleSound == null) ToggleSound = Resources.Load<AudioClip>("Audio/UI/Ui_Toggle_02");
            Debug.Log("[UIManager] Awake complete");
        }

        /// <summary>
        /// T-SOUND06: UIManager раньше создавался только из EscMenu/диалогов, поэтому
        /// в главном меню UI-звуков не было. Теперь он живёт с первого кадра Play Mode.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureInPlayMode()
        {
            EnsureExists();
        }

        private void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
#if UNITY_EDITOR
                Debug.Log($"[UIManager] Esc detected in Update. _openPanels={_openPanels.Count}");
#endif
            }

            HandleGlobalInput();
            HandleUiPointerSounds();
            HandleUiToolkitHooks();
            HandleUiDocumentVisibility();
        }

        /// <summary>
        /// Проверка CharacterWindow напрямую (без зависимости от порядка Update'ов).
        /// </summary>
        private static bool IsCharacterWindowVisible()
        {
            var cw = ProjectC.UI.Client.CharacterWindow.Instance;
            if (cw == null) return false;
            try { return cw.IsVisible(); }
            catch { return false; }
        }

        /// <summary>
        /// Единственный Esc-handler в проекте.
        /// 1. Стек UIManager не пуст → CloseTopPanel (EscMenu, KeybindingsWindow)
        /// 2. CharacterWindow видна → НИЧЕГО (она сама обработает Esc в своём Update)
        /// 3. Любое другое окно открыто (Crafting, Customisation, SkillTree) → НИЧЕГО (закроются сами)
        /// 4. Ничего не открыто → Toggle EscMenu
        /// </summary>
        private void HandleGlobalInput()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            if (!kb.escapeKey.wasPressedThisFrame) return;

            // 1. Стековая панель → закрыть
            if (_openPanels.Count > 0)
            {
                // EscMenu: если подменю открыто → NavigateBack, иначе обычный CloseTopPanel
                if (_openPanels[0].PanelName == "EscMenu"
                    && EscMenu.EscMenuWindow.Instance != null
                    && EscMenu.EscMenuWindow.Instance.IsInSubmenu())
                {
                    // KeybindingsWindow мог поглотить Esc (CancelListening) — тогда не NavigateBack
                    if (Settings.KeybindingsWindow.EscConsumedThisFrame)
                    {
                        Settings.KeybindingsWindow.EscConsumedThisFrame = false;
                        return;
                    }
                    EscMenu.EscMenuWindow.Instance.NavigateBack();
                    return;
                }
                // T-RCN02 R3 (F7): Esc в поиске модулей окна ремонта не закрывает окно — сначала Blur поля.
                if (_openPanels[0].PanelName == ProjectC.Ship.UI.RepairManagerWindow.PanelName
                    && ProjectC.Ship.UI.RepairManagerWindow.Instance != null
                    && ProjectC.Ship.UI.RepairManagerWindow.Instance.IsModuleSearchFocused())
                {
                    ProjectC.Ship.UI.RepairManagerWindow.Instance.BlurModuleSearch();
                    return;
                }
                CloseTopPanel();
                return;
            }

            // 2. CharacterWindow видна → НЕ трогаем, она закроется сама.
            if (IsCharacterWindowVisible())
            {
#if UNITY_EDITOR
                Debug.Log("[UIManager] Esc: CharacterWindow visible → nothing");
#endif
                return;
            }

            // 3. Любое внешнее окно открыто → НЕ трогаем, закроется в своём Update.
            if (IsAnyExternalWindowOpen())
            {
#if UNITY_EDITOR
                Debug.Log("[UIManager] Esc: external window open → nothing");
#endif
                return;
            }

            // 4. Открыть/закрыть EscMenu
            if (ProjectC.UI.EscMenu.EscMenuWindow.Instance != null)
            {
#if UNITY_EDITOR
                Debug.Log($"[UIManager] Esc: toggle EscMenu (currently open={ProjectC.UI.EscMenu.EscMenuWindow.Instance.IsOpen()})");
#endif
                ProjectC.UI.EscMenu.EscMenuWindow.Instance.Toggle();
            }
        }

        /// <summary>
        /// Проверяет, открыто ли любое окно, которое само обрабатывает Esc
        /// (MarketWindow, DialogWindow, InventoryUI, CommPanelWindow,
        ///  CraftingWindow, CustomisationWindow, SkillTreeWindow).
        /// </summary>
        private static bool IsAnyExternalWindowOpen()
        {
            // MarketWindow (рынок)
            try
            {
                var mw = ProjectC.Trade.Client.MarketWindow.Instance;
                if (mw != null && mw.IsVisible()) return true;
            }
            catch { }

            // DialogWindow (диалоги/квесты)
            try
            {
                var dw = ProjectC.Quests.UI.DialogWindow.Instance;
                if (dw != null && dw.IsOpen) return true;
            }
            catch { }

            // InventoryUI (Tab-колесо инвентаря)
            try
            {
                var inv = ProjectC.UI.Client.InventoryUI.Instance;
                if (inv != null && inv.IsVisible()) return true;
            }
            catch { }


            try
            {
                var cw = ProjectC.Crafting.UI.CraftingWindow.Instance;
                if (cw != null && cw.IsOpen) return true;
            }
            catch { }

            // CustomisationWindow
            try
            {
                var cust = ProjectC.Customisation.UI.CustomisationWindow.Instance;
                if (cust != null && cust.IsOpen()) return true;
            }
            catch { }

            // SkillTreeWindow
            try
            {
                var st = ProjectC.Skills.UI.SkillTreeWindow.Instance;
                if (st != null && st.IsOpen()) return true;
            }
            catch { }

            // SocialSkillTreeWindow (T-SOC-01)
            try
            {
                var sst = ProjectC.Skills.UI.SocialSkillTreeWindow.Instance;
                if (sst != null && sst.IsOpen()) return true;
            }
            catch { }

            // CommPanelWindow (диспетчерская связь)
            try
            {
                var comm = ProjectC.Docking.UI.CommPanelWindow.Instance;
                if (comm != null && comm.IsOpen) return true;
            }
            catch { }

            // ChartWindow (морская карта, M)
            try
            {
                var chart = ProjectC.UI.Chart.ChartWindow.Instance;
                if (chart != null && chart.IsOpen) return true;
            }
            catch { }

            // RepairManagerWindow (ремонтный менеджер в доке)
            try
            {
                var rmw = ProjectC.Ship.UI.RepairManagerWindow.Instance;
                if (rmw != null && rmw.IsOpen) return true;
            }
            catch { }

            // ShipCargoConsoleWindow (консоль трюма, T-MCN02 P8): раньше отсутствовала —
            // Esc на ней успевал открыть EscMenu поверх окна.
            try
            {
                var scw = ProjectC.Trade.Client.ShipCargoConsoleWindow.Instance;
                if (scw != null && scw.IsVisible()) return true;
            }
            catch { }

            return false;
        }

        /// <summary>
        /// Игра реально идёт: живая сессия и заспавненный локальный игрок.
        /// Загруженная WorldScene игрой не считается: global-пилот оставляет её в памяти
        /// после «ВЫХОДА В МЕНЮ», и Esc-меню открывалось прямо поверх главного меню.
        /// </summary>
        public static bool HasLiveGameplaySession
        {
            get
            {
                var networkManager = Unity.Netcode.NetworkManager.Singleton;
                if (networkManager == null || !networkManager.IsListening || networkManager.ShutdownInProgress)
                    return false;

                var localClient = networkManager.LocalClient;
                if (localClient == null) return false;

                var playerObject = localClient.PlayerObject;
                return playerObject != null && playerObject.IsSpawned;
            }
        }

        /// <summary>
        /// Возвращает true, когда любое модальное/игровое UI-окно открыто.
        /// Используется gameplay input-сервисами, чтобы ввод атаки и другие
        /// игровые действия не проходили сквозь UI.
        /// </summary>
        public static bool IsGameplayInputBlocked()
        {
            if (Instance != null && Instance._openPanels.Count > 0)
                return true;

            try
            {
                var esc = EscMenu.EscMenuWindow.Instance;
                if (esc != null && esc.IsOpen()) return true;
            }
            catch { }

            return IsCharacterWindowVisible() || IsAnyExternalWindowOpen();
        }

        /// <summary>
        /// T-UI22 S1: единый фокус-гард текстовых полей по ВСЕМ панелям (UITK focusController
        /// + uGUI EventSystem). Раньше проверялись только 2 поля (Chart/P из T-QKN01) и только
        /// uGUI-селект в хоткее CN: буква m/p/t/[ в поиске CN/Craft/Market открывала чужие окна.
        /// </summary>
        public static bool IsAnyTextInputFocused()
        {
            // uGUI: InputField / TMP_InputField у выбранного объекта (TMP ищем по имени типа).
            var eventSystem = EventSystem.current;
            if (eventSystem != null)
            {
                var selected = eventSystem.currentSelectedGameObject;
                if (selected != null)
                {
                    if (selected.TryGetComponent(out InputField _)) return true;
                    if (selected.GetComponent("TMP_InputField") != null) return true;
                }
            }

            // UITK: сфокусированный TextField в любой зарегистрированной панели.
            // Панели без регистрации (Craft/Comm/Chart…) ищем полным сканом документов —
            // метод зовётся только в кадре нажатия хоткея, не каждый кадр.
            if (Instance != null)
            {
                for (int i = 0; i < Instance._uiDocuments.Count; i++)
                    if (IsTextFieldFocused(Instance._uiDocuments[i])) return true;
            }
            else
            {
                var documents = FindObjectsByType<UnityEngine.UIElements.UIDocument>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < documents.Length; i++)
                    if (IsTextFieldFocused(documents[i])) return true;
            }

            return false;
        }

        private static bool IsTextFieldFocused(UnityEngine.UIElements.UIDocument document)
        {
            if (document == null || !document.isActiveAndEnabled) return false;

            UnityEngine.UIElements.VisualElement root;
            try { root = document.rootVisualElement; }
            catch { return false; }
            if (root == null || root.panel == null) return false;

            var focused = root.panel.focusController?.focusedElement;
            if (!(focused is UnityEngine.UIElements.TextField)) return false;

            // Сфокусированное, но скрытое поле (окно закрыто) печатать не может — не гард.
            // focusedElement — Focusable; VisualElement нужен для обхода родителей.
            var focusedElement = focused as UnityEngine.UIElements.VisualElement;
            for (var el = focusedElement; el != null; el = el.parent)
            {
                if (el.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None) return false;
            }

            return true;
        }

        /// <summary>
        /// Конвертировать KeyCode в Key (Input System)
        /// </summary>
        private static UnityEngine.InputSystem.Key KeyCodeToInputKey(KeyCode keyCode)
        {
            // Простая конвертация через enum cast (совпадает для большинства клавиш)
            if (System.Enum.IsDefined(typeof(UnityEngine.InputSystem.Key), (int)keyCode))
            {
                return (UnityEngine.InputSystem.Key)(int)keyCode;
            }
            return UnityEngine.InputSystem.Key.None;
        }

        // ==================== PANEL MANAGEMENT ====================

        /// <summary>
        /// Открыть UI панель
        /// </summary>
        /// <param name="panelName">Уникальное имя панели</param>
        /// <param name="priority">Приоритет (выше = поверх остальных)</param>
        /// <param name="onClose">Callback при закрытии</param>
        /// <param name="panelObj">GameObject панели (для cursor management)</param>
        public void OpenPanel(string panelName, int priority, System.Action onClose = null, GameObject panelObj = null)
        {
            // Проверяем не открыта ли уже
            if (IsPanelOpen(panelName))
            {
                Debug.LogWarning($"[UIManager] Панель {panelName} уже открыта");
                return;
            }

            var info = new UIPanelInfo(panelName, priority, onClose, panelObj);
            _openPanels.Add(info);

            // Сортируем по приоритету (верхняя = highest priority)
            _openPanels.Sort((a, b) => b.Priority.CompareTo(a.Priority));

            // Разблокируем курсор
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // Звук открытия — после фактического показа панели, иначе он опережает кадр.
            StartCoroutine(PlayOpenWhenVisible(panelObj));

            Debug.Log($"[UIManager] Открыта панель: {panelName} (priority: {priority})");
        }

        /// <summary>
        /// Закрыть UI панель
        /// </summary>
        public void ClosePanel(string panelName)
        {
            var info = _openPanels.Find(p => p.PanelName == panelName);
            if (info == null)
            {
                Debug.LogWarning($"[UIManager] Панель {panelName} не найдена для закрытия");
                return;
            }

            _openPanels.Remove(info);

            // Вызываем callback закрытия
            info.OnClose?.Invoke();

            // Если панелей больше нет и игра идёт — блокируем курсор.
            // Вне живой сессии (главное меню, загрузка, возврат после «ВЫХОДА В МЕНЮ»)
            // курсор остаётся свободным: иначе меню остаётся без мыши и не нажимается.
            // T-UI22 S1: курсор владеет только стек; не лочим поверх внешних окон
            // (Craft/Comm/Chart/…) и legacy P — иначе «мышь пропала, окно открыто».
            if (_openPanels.Count == 0)
            {
                if (HasLiveGameplaySession && !IsAnyExternalWindowOpen() && !IsCharacterWindowVisible())
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
                else
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
            }

            // Звук закрытия — со следующего кадра, когда панель уже скрыта.
            StartCoroutine(PlayAfterFrame(CloseSound, _uiVolume * _closeGain, 0.04f));

            Debug.Log($"[UIManager] Закрыта панель: {panelName}");
        }

        /// <summary>
        /// Закрыть верхнюю панель (по приоритету)
        /// </summary>
        public void CloseTopPanel()
        {
            if (_openPanels.Count == 0) return;

            var topPanel = _openPanels[0]; // Уже отсортировано
            ClosePanel(topPanel.PanelName);
        }

        /// <summary>
        /// Проверить открыта ли панель
        /// </summary>
        public bool IsPanelOpen(string panelName)
        {
            return _openPanels.Exists(p => p.PanelName == panelName);
        }

        /// <summary>
        /// Получить верхнюю открытую панель
        /// </summary>
        public UIPanelInfo GetTopPanel()
        {
            return _openPanels.Count > 0 ? _openPanels[0] : null;
        }

        /// <summary>
        /// Проверить может ли панель получать ввод (она верхняя?)
        /// </summary>
        public bool CanReceiveInput(string panelName)
        {
            var top = GetTopPanel();
            return top != null && top.PanelName == panelName;
        }

        /// <summary>
        /// Закрыть все открытые панели
        /// </summary>
        public void CloseAllPanels()
        {
            while (_openPanels.Count > 0)
            {
                CloseTopPanel();
            }
        }

        // ==================== AUDIO FEEDBACK ====================

        /// <summary>
        /// Воспроизвести UI звук
        /// </summary>
        public void PlaySound(AudioClip clip)
        {
            PlaySound(clip, _uiVolume);
        }

        public void PlaySound(AudioClip clip, float volume)
        {
            if (clip == null || _audioSource == null) return;

            _audioSource.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        /// <summary>
        /// Воспроизвести звук клика (для кнопок)
        /// </summary>
        public void PlayClick()
        {
            // Глобальный клик и явный PlayClick у кнопки не должны дублироваться.
            if (Time.unscaledTime - _lastClickTime < 0.08f) return;
            _lastClickTime = Time.unscaledTime;
            PlaySound(ClickSound, _uiVolume * _clickGain);
        }

        /// <summary>Тихий тик наведения (троттлинг против «пулемёта» при движении по меню).</summary>
        public void PlayHover()
        {
            if (Time.unscaledTime - _lastHoverTime < 0.05f) return;
            _lastHoverTime = Time.unscaledTime;
            PlaySound(HoverSound, _uiVolume * _hoverGain);
        }

        public void PlayPress()
        {
            PlaySound(PressSound, _uiVolume * _pressGain);
        }

        public void PlayTab()
        {
            PlaySound(TabSound != null ? TabSound : ClickSound, _uiVolume * _tabGain);
        }

        public void PlaySlider()
        {
            PlaySound(SliderSound, _uiVolume * _sliderGain);
        }

        public void PlayToggle()
        {
            PlaySound(ToggleSound != null ? ToggleSound : ClickSound, _uiVolume * _toggleGain);
        }

        /// <summary>
        /// Глобальные звуки uGUI без правок в каждой кнопке: hover, press, click (release).
        /// UI Toolkit обрабатывают callbacks ниже.
        /// </summary>
        private void HandleUiPointerSounds()
        {
            Mouse mouse = Mouse.current;
            EventSystem eventSystem = EventSystem.current;
            if (mouse == null || eventSystem == null) return;

            Vector2 position = mouse.position.ReadValue();
            bool moved = (position - _lastMousePosition).sqrMagnitude > 4f;
            _lastMousePosition = position;

            if (moved && !mouse.leftButton.isPressed && Time.unscaledTime >= _nextHoverRaycast)
            {
                // T-PERF42: hover-луч не чаще 20 Гц — GraphicRaycaster.RaycastAll по
                // HUD-канвасу каждый кадр давал ~0.4 мс/кадр при движении мышью.
                _nextHoverRaycast = Time.unscaledTime + 0.05f;
                Selectable hovered = RaycastSelectable(position, eventSystem);
                if (hovered != _hoveredSelectable)
                {
                    _hoveredSelectable = hovered;
                    if (hovered != null && hovered.IsInteractable()) PlayHover();
                }
            }

            if (mouse.leftButton.wasPressedThisFrame)
            {
                _pressedSelectable = RaycastSelectable(position, eventSystem);
                if (_pressedSelectable != null) PlayPress();
            }
            else if (mouse.leftButton.wasReleasedThisFrame)
            {
                Selectable released = RaycastSelectable(position, eventSystem);
                if (released != null && released == _pressedSelectable)
                {
                    if (IsTabObject(released.gameObject)) PlayTab();
                    else if (released is UnityEngine.UI.Toggle) PlayToggle();
                    else PlayClick();
                }
                _pressedSelectable = null;
            }
        }

        private Selectable RaycastSelectable(Vector2 screenPosition, EventSystem eventSystem)
        {
            // T-PERF42: PointerEventData переиспользуется — раньше создавался на каждый
            // сдвиг мыши/клик (GC в EventSystem.Update).
            if (_pointerEventData == null || _pointerEventSystem != eventSystem)
            {
                _pointerEventData = new PointerEventData(eventSystem);
                _pointerEventSystem = eventSystem;
            }
            _pointerEventData.Reset();
            _pointerEventData.position = screenPosition;
            UiRaycastResults.Clear();
            eventSystem.RaycastAll(_pointerEventData, UiRaycastResults);
            for (int i = 0; i < UiRaycastResults.Count; i++)
            {
                Selectable selectable = UiRaycastResults[i].gameObject.GetComponentInParent<Selectable>();
                if (selectable != null) return selectable;
            }
            return null;
        }

        private static bool IsTabObject(GameObject target)
        {
            Transform current = target != null ? target.transform : null;
            for (int depth = 0; current != null && depth < 4; depth++, current = current.parent)
            {
                if (IsTabName(current.name)) return true;
            }
            return false;
        }

        /// <summary>«tab», «tab-button», «Tabs», но не «table»/«stable».</summary>
        private static bool IsTabName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string lower = name.ToLowerInvariant();
            if (lower.StartsWith("table") || lower.Contains("stable")) return false;
            return lower.StartsWith("tab") || lower.Contains("-tab") || lower.Contains("_tab")
                || lower.EndsWith("tab") || lower.Contains("tabbutton") || lower.Contains("tab_button");
        }

        /// <summary>
        /// Воспроизвести звук ошибки
        /// </summary>
        public void PlayError()
        {
            PlaySound(ErrorSound, _uiVolume * _errorGain);
        }

        private System.Collections.IEnumerator PlayOpenWhenVisible(GameObject panelObject)
        {
            if (panelObject != null && !panelObject.activeInHierarchy)
            {
                float deadline = Time.unscaledTime + 1.5f;
                while (!panelObject.activeInHierarchy && Time.unscaledTime < deadline)
                    yield return null;
            }

            yield return null;
            yield return new WaitForSecondsRealtime(0.12f);
            PlayPanelSound(OpenSound, _uiVolume * _openGain);
        }

        private System.Collections.IEnumerator PlayAfterFrame(AudioClip clip, float volume, float delay = 0f)
        {
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            else yield return null;
            PlayPanelSound(clip, volume);
        }

        /// <summary>Открытие/закрытие панели не чаще 4 раз в секунду (UIManager + watcher).</summary>
        private void PlayPanelSound(AudioClip clip, float volume)
        {
            if (clip == null) return;
            if (Time.unscaledTime - _lastPanelSoundTime < 0.25f) return;
            _lastPanelSoundTime = Time.unscaledTime;
            PlaySound(clip, volume);
        }

        /// <summary>
        /// UI Toolkit: все Button в зарегистрированных UIDocument играют тот же клик.
        /// Регистрация идемпотентна и повторяется раз в 2 с — окна создаются позже.
        /// </summary>
        private void HandleUiToolkitHooks()
        {
            if (Time.unscaledTime < _nextUiToolkitScan) return;
            _nextUiToolkitScan = Time.unscaledTime + 2f;

            // T-PERF41: FindObjectsInactive.Include по 150k объектам сцены каждые 2 с
            // давал пики 11.8–14.4 мс (f319, f364). У неактивных UIDocument rootVisualElement == null,
            // поэтому достаточно сканировать только активные документы (Exclude).
            // T-PERF42: сам FindObjectsByType<UIDocument> в Unity 6.5 — это глобальный
            // обход всех объектов (~8–10 мс на 150k, замер 09.12), поэтому документы
            // собираются по корням сцен; стриминговые WorldScene_* пропускаются
            // (в них 150k+ объектов и нет UI Toolkit-окон — UI живёт в Bootstrap).
            CollectUiDocuments();

            for (int i = 0; i < _uiDocuments.Count; i++)
            {
                UnityEngine.UIElements.UIDocument document = _uiDocuments[i];
                UnityEngine.UIElements.VisualElement root = null;
                if (document != null)
                {
                    try { root = document.rootVisualElement; }
                    catch { root = null; }
                }
                if (root == null || !_hookedUiRoots.Add(root)) continue;

                root.RegisterCallback<UnityEngine.UIElements.PointerUpEvent>(
                    OnUiToolkitPointerUp, UnityEngine.UIElements.TrickleDown.TrickleDown);
                root.RegisterCallback<UnityEngine.UIElements.PointerEnterEvent>(
                    OnUiToolkitPointerEnter, UnityEngine.UIElements.TrickleDown.TrickleDown);
                root.RegisterCallback<UnityEngine.UIElements.PointerLeaveEvent>(
                    OnUiToolkitPointerLeave, UnityEngine.UIElements.TrickleDown.TrickleDown);
                root.RegisterCallback<UnityEngine.UIElements.PointerDownEvent>(
                    OnUiToolkitPointerDown, UnityEngine.UIElements.TrickleDown.TrickleDown);
                root.RegisterCallback<UnityEngine.UIElements.ChangeEvent<float>>(
                    OnUiToolkitFloatChange, UnityEngine.UIElements.TrickleDown.TrickleDown);
                root.RegisterCallback<UnityEngine.UIElements.ChangeEvent<bool>>(
                    OnUiToolkitBoolChange, UnityEngine.UIElements.TrickleDown.TrickleDown);
            }
        }

        /// <summary>
        /// T-PERF42: собрать UIDocument по корням загруженных сцен.
        /// FindObjectsByType по всему набору сцен стоил 8–10 мс каждый вызов и
        /// повторялся раз в 2 с (пики UIManager.Update на 10–12 мс). Bootstrap-сцена
        /// и DontDestroyOnLoad содержат единицы объектов, поэтому скан там бесплатный.
        /// Стриминговые WorldScene_* пропускаются: это 150k+ объектов мирового контента,
        /// где UI Toolkit-документов нет (окна создаются в Bootstrap).
        /// Если в лёгких сценах не нашлось ни одного документа — один раз идёт
        /// глобальный скан, чтобы не терять документы, созданные в другом месте.
        /// </summary>
        private void CollectUiDocuments()
        {
            _uiDocuments.Clear();
            int sceneCount = UnityEngine.SceneManagement.SceneManager.sceneCount;
            for (int sceneIndex = 0; sceneIndex < sceneCount; sceneIndex++)
            {
                UnityEngine.SceneManagement.Scene scene =
                    UnityEngine.SceneManagement.SceneManager.GetSceneAt(sceneIndex);
                if (!scene.isLoaded || IsWorldStreamingScene(scene)) continue;
                CollectDocumentsFromScene(scene);
            }

            // DontDestroyOnLoad-сцена: UIManager, NetworkManager и окна, созданные в рантайме.
            UnityEngine.SceneManagement.Scene ownScene = gameObject.scene;
            if (ownScene.IsValid() && !IsWorldStreamingScene(ownScene))
            {
                bool alreadyScanned = false;
                for (int sceneIndex = 0; sceneIndex < sceneCount; sceneIndex++)
                {
                    if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(sceneIndex).handle == ownScene.handle)
                    {
                        alreadyScanned = true;
                        break;
                    }
                }
                if (!alreadyScanned)
                {
                    try { CollectDocumentsFromScene(ownScene); }
                    catch (System.ArgumentException) { /* сцена ещё не загружена */ }
                }
            }

            if (_uiDocuments.Count > 0) return;

            UnityEngine.UIElements.UIDocument[] documents =
                FindObjectsByType<UnityEngine.UIElements.UIDocument>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < documents.Length; i++)
                if (documents[i] != null) _uiDocuments.Add(documents[i]);
        }

        private static bool IsWorldStreamingScene(UnityEngine.SceneManagement.Scene scene)
        {
            return scene.name.StartsWith("WorldScene_", System.StringComparison.Ordinal);
        }

        private void CollectDocumentsFromScene(UnityEngine.SceneManagement.Scene scene)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
            {
                GameObject root = roots[rootIndex];
                if (root == null) continue;
                UnityEngine.UIElements.UIDocument[] documents =
                    root.GetComponentsInChildren<UnityEngine.UIElements.UIDocument>(true);
                for (int i = 0; i < documents.Length; i++)
                    if (documents[i] != null) _uiDocuments.Add(documents[i]);
            }
        }

        private void OnUiToolkitPointerEnter(UnityEngine.UIElements.PointerEnterEvent evt)
        {
            var target = FindUiToolkitInteractive(evt.target as UnityEngine.UIElements.VisualElement);
            if (target == _hoveredToolkitTarget) return;
            _hoveredToolkitTarget = target;
            if (target != null) PlayHover();
        }

        private void OnUiToolkitPointerLeave(UnityEngine.UIElements.PointerLeaveEvent evt)
        {
            var target = FindUiToolkitInteractive(evt.target as UnityEngine.UIElements.VisualElement);
            if (target != null && target == _hoveredToolkitTarget) _hoveredToolkitTarget = null;
        }

        private void OnUiToolkitPointerDown(UnityEngine.UIElements.PointerDownEvent evt)
        {
            if (FindUiToolkitInteractive(evt.target as UnityEngine.UIElements.VisualElement) != null) PlayPress();
        }

        private void OnUiToolkitPointerUp(UnityEngine.UIElements.PointerUpEvent evt)
        {
            var target = FindUiToolkitInteractive(evt.target as UnityEngine.UIElements.VisualElement);
            if (target == null) return;
            if (IsTabElement(target)) PlayTab();
            else if (target is UnityEngine.UIElements.Toggle) PlayToggle();
            else PlayClick();
        }

        private void OnUiToolkitFloatChange(UnityEngine.UIElements.ChangeEvent<float> evt)
        {
            if (!(evt.target is UnityEngine.UIElements.Slider)) return;
            if (Time.unscaledTime - _lastSliderTime < 0.045f) return;
            _lastSliderTime = Time.unscaledTime;
            PlaySlider();
        }

        private void OnUiToolkitBoolChange(UnityEngine.UIElements.ChangeEvent<bool> evt)
        {
            if (evt.target is UnityEngine.UIElements.Toggle) PlayToggle();
        }

        /// <summary>
        /// Главное меню (мод ProjectCMainMenu) строит кнопки кастомными VisualElement
        /// с классом pc-btn, а не настоящим Button — раньше hover/клик по ним не звучал.
        /// Поэтому ищем либо стандартный контрол, либо самый внешний элемент с маркером кнопки.
        /// </summary>
        private static UnityEngine.UIElements.VisualElement FindUiToolkitInteractive(
            UnityEngine.UIElements.VisualElement element)
        {
            UnityEngine.UIElements.VisualElement marked = null;
            while (element != null)
            {
                if (element is UnityEngine.UIElements.Button ||
                    element is UnityEngine.UIElements.Toggle ||
                    element is UnityEngine.UIElements.Slider ||
                    element is UnityEngine.UIElements.DropdownField)
                {
                    return element;
                }
                if (IsInteractiveMarked(element)) marked = element;
                element = element.parent;
            }
            return marked;
        }

        private static readonly string[] InteractiveMarkers =
        {
            // T-UI22 S1: cn-hit — маркер кликабельности CN (CnStyle.Control/Tag); без него
            // значительная часть CN-элементов (VisualElement с ClickEvent) была беззвучной.
            "btn", "button", "-tab", "_tab", "menu-item", "menu_action", "menu-action", "cn-hit",
        };

        private static bool IsInteractiveMarked(UnityEngine.UIElements.VisualElement element)
        {
            if (element.pickingMode == UnityEngine.UIElements.PickingMode.Ignore) return false;

            if (MatchesMarker(element.name)) return true;
            var classes = element.GetClasses();
            foreach (string cls in classes)
            {
                if (MatchesMarker(cls)) return true;
            }
            return false;
        }

        private static bool MatchesMarker(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string lower = text.ToLowerInvariant();
            if (lower.StartsWith("table") || lower.Contains("stable")) return false;
            for (int i = 0; i < InteractiveMarkers.Length; i++)
            {
                if (lower.Contains(InteractiveMarkers[i])) return true;
            }
            return false;
        }

        private static bool IsTabElement(UnityEngine.UIElements.VisualElement element)
        {
            for (int depth = 0; element != null && depth < 6; depth++, element = element.parent)
            {
                if (!string.IsNullOrEmpty(element.name) &&
                    IsTabName(element.name)) return true;
                if (element.ClassListContains("tab") || element.ClassListContains("tab-button")) return true;
            }
            return false;
        }

        /// <summary>
        /// Универсальный watcher UI Toolkit-окон: открытие/закрытие звучит там, где окно
        /// реально стало видимым/скрытым, без правок в каждом окне.
        /// </summary>
        private void HandleUiDocumentVisibility()
        {
            if (Time.unscaledTime < _nextUiVisibilityScan) return;
            _nextUiVisibilityScan = Time.unscaledTime + 0.25f;

            for (int i = 0; i < _uiDocuments.Count; i++)
            {
                UnityEngine.UIElements.UIDocument document = _uiDocuments[i];
                if (document == null) continue;

                bool visible = IsDocumentVisible(document);
                if (!_uiDocumentVisible.TryGetValue(document, out bool wasVisible))
                {
                    _uiDocumentVisible[document] = visible;
                    continue;
                }
                if (visible == wasVisible) continue;

                _uiDocumentVisible[document] = visible;
                if (visible) StartCoroutine(PlayAfterFrame(OpenSound, _uiVolume * _openGain, 0.12f));
                else StartCoroutine(PlayAfterFrame(CloseSound, _uiVolume * _closeGain, 0.02f));
            }
        }

        private static bool IsDocumentVisible(UnityEngine.UIElements.UIDocument document)
        {
            if (document == null || !document.isActiveAndEnabled) return false;

            UnityEngine.UIElements.VisualElement root;
            try { root = document.rootVisualElement; }
            catch { return false; }
            if (root == null || root.panel == null) return false;

            return root.resolvedStyle.display != UnityEngine.UIElements.DisplayStyle.None
                && root.resolvedStyle.visibility == UnityEngine.UIElements.Visibility.Visible;
        }

        // ==================== HELPERS ====================

        /// <summary>
        /// Создать UIManager если ещё не существует
        /// </summary>
        public static UIManager EnsureExists()
        {
            if (Instance == null)
            {
                var go = new GameObject("[UIManager]");
                Instance = go.AddComponent<UIManager>();
                Debug.Log("[UIManager] Создан автоматически");
            }
            return Instance;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}
