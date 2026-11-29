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
        [Tooltip("Звук открытия панели")]
        public AudioClip OpenSound;
        [Tooltip("Звук закрытия панели")]
        public AudioClip CloseSound;
        [Tooltip("Звук ошибки")]
        public AudioClip ErrorSound;
        [Tooltip("Громкость UI-звуков (клип уже нормализован, поэтому множитель небольшой).")]
        [SerializeField, Range(0f, 1f)] private float _uiVolume = 0.22f;

        private AudioSource _audioSource;
        private float _lastClickTime;
        private float _lastPanelSoundTime;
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
            _audioSource.playOnAwake = false;
            _audioSource.outputAudioMixerGroup = null;

            // T-SOUND03: клипы UI лежат в Resources, ссылки в сцене не нужны.
            if (ClickSound == null) ClickSound = Resources.Load<AudioClip>("Audio/UI/Ui_Click_01");
            if (OpenSound == null) OpenSound = Resources.Load<AudioClip>("Audio/UI/Ui_Open_01");
            if (CloseSound == null) CloseSound = Resources.Load<AudioClip>("Audio/UI/Ui_Close_01");
            if (ErrorSound == null) ErrorSound = Resources.Load<AudioClip>("Audio/UI/Ui_Error_01");
            Debug.Log("[UIManager] Awake complete");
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
            HandleUiClickSound();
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
            if (_openPanels.Count == 0)
            {
                if (HasLiveGameplaySession)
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
            StartCoroutine(PlayAfterFrame(CloseSound, _uiVolume * 0.7f));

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
            PlaySound(ClickSound);
        }

        /// <summary>
        /// Единый клик UI для uGUI-элементов: не требует правок в каждой кнопке.
        /// UI Toolkit-панели обрабатываются отдельным этапом.
        /// </summary>
        private void HandleUiClickSound()
        {
            if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return;
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null) return;

            var pointer = new PointerEventData(eventSystem) { position = Mouse.current.position.ReadValue() };
            UiRaycastResults.Clear();
            eventSystem.RaycastAll(pointer, UiRaycastResults);

            for (int i = 0; i < UiRaycastResults.Count; i++)
            {
                if (UiRaycastResults[i].gameObject.GetComponentInParent<Selectable>() == null) continue;
                PlayClick();
                return;
            }
        }

        /// <summary>
        /// Воспроизвести звук ошибки
        /// </summary>
        public void PlayError()
        {
            PlaySound(ErrorSound, _uiVolume * 1.2f);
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
            PlayPanelSound(OpenSound, _uiVolume * 0.8f);
        }

        private System.Collections.IEnumerator PlayAfterFrame(AudioClip clip, float volume)
        {
            yield return null;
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

            UnityEngine.UIElements.UIDocument[] documents =
                FindObjectsByType<UnityEngine.UIElements.UIDocument>(FindObjectsInactive.Include);
            _uiDocuments.Clear();
            for (int i = 0; i < documents.Length; i++)
            {
                UnityEngine.UIElements.UIDocument document = documents[i];
                if (document != null) _uiDocuments.Add(document);
                UnityEngine.UIElements.VisualElement root = null;
                if (document != null)
                {
                    try { root = document.rootVisualElement; }
                    catch { root = null; }
                }
                if (root == null || !_hookedUiRoots.Add(root)) continue;

                root.RegisterCallback<UnityEngine.UIElements.PointerUpEvent>(
                    OnUiToolkitPointerUp, UnityEngine.UIElements.TrickleDown.TrickleDown);
            }
        }

        private void OnUiToolkitPointerUp(UnityEngine.UIElements.PointerUpEvent evt)
        {
            UnityEngine.UIElements.VisualElement element = evt.target as UnityEngine.UIElements.VisualElement;
            while (element != null && !(element is UnityEngine.UIElements.Button))
                element = element.parent;

            if (element != null) PlayClick();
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
                if (visible) PlayPanelSound(OpenSound, _uiVolume * 0.7f);
                else PlayPanelSound(CloseSound, _uiVolume * 0.6f);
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
