using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ProjectC.Admin;
using ProjectC.Core;
using ProjectC.Input;
using ProjectC.Player;
using ProjectC.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UIDocument = UnityEngine.UIElements.UIDocument;
using VisualElement = UnityEngine.UIElements.VisualElement;
using Visibility = UnityEngine.UIElements.Visibility;
using PickingMode = UnityEngine.UIElements.PickingMode;

namespace ProjectC.PhotoMode
{
    /// <summary>
    /// T-PHOTO01: фоторежим (F10) поверх ШТАТНОЙ SpringArmCamera игрока.
    ///
    /// Что используем:
    /// - Единственную игровую камеру — SpringArmCamera из NetworkPlayer.DiagnosticCamera
    ///   (инстанс ThirdPersonCamera.prefab, независимый корень). Тот же Camera-компонент
    ///   с AudioListener/URP AdditionalCameraData/Billboard.ActiveCamera; НЕ создаём вторую
    ///   камеру, НЕ используем WorldCamera и парковочную MainCamera из Bootstrap.
    /// - Внутреннее состояние SpringArmCamera не меняем: на входе запоминаем FOV, на выходе
    ///   возвращаем FOV и вызываем Snap(). Пока фоторежим активен, курсор разблокирован
    ///   (CursorLockMode не Locked), поэтому SpringArmCamera.LateUpdate сам пропускает кадр,
    ///   а позой камеры управляет этот контроллер (DefaultExecutionOrder 900).
    ///   ShipAltitudeCameraFeedback (order 1000, вешается на камеру игрока всегда) каждый
    ///   LateUpdate принудительно возвращает fieldOfView = _baseFov даже вне корабля —
    ///   поэтому на входе он временно выключается (OnDisable снимает offset и возвращает
    ///   base FOV), а на выходе восстанавливается. Иначе слайдер FOV не работал бы.
    /// - Ввод персонажа блокируется в NetworkPlayer.Update по static IsActive + панель
    ///   "PhotoMode" в UIManager (SkillInputService/IsGameplayInputBlocked). ShipInputReader
    ///   на время фоторежима отключается, пилоту один раз уходит нулевой HelmInput.
    /// - Пост-эффекты — рантайм-Volume (PhotoModePostFX, priority 600), без мутации ассетов.
    /// - Floating Origin: если rebase сдвинул transform камеры (SpringArmCamera.TryApply...),
    ///   контроллер подхватывает дельту в _orbitPivot/_freePos до пересчёта позы.
    /// </summary>
    [DefaultExecutionOrder(900)]
    [DisallowMultipleComponent]
    public sealed class PhotoModeController : MonoBehaviour
    {
        public const string PanelName = "PhotoMode";
        private const int PanelPriority = 1000;
        private const float DefaultFocusFallback = 30f;
        private const float HitEpsilon = 0.0001f;

        private enum CameraMode
        {
            Orbit,
            Free
        }

        [Header("Орбита (вокруг цели SpringArm)")]
        [Tooltip("Минимальная дистанция орбиты (колесо/возврат из свободной камеры), м")]
        [SerializeField] private float orbitMinDistance = 0.6f;
        [Tooltip("Максимальная дистанция орбиты, м")]
        [SerializeField] private float orbitMaxDistance = 80f;
        [Tooltip("Шаг колеса: множитель дистанции = exp(-нотч * шаг)")]
        [SerializeField] private float orbitWheelStep = 0.12f;
        [Tooltip("Коллизия орбитальной камеры со статикой мира (сфера от пивота)")]
        [SerializeField] private bool orbitCollisionEnabled = true;
        [SerializeField] private float orbitCollisionRadius = 0.25f;
        [SerializeField] private float orbitCollisionOffset = 0.12f;
        [Tooltip("Минимальный зазор орбиты у стены, м")]
        [SerializeField] private float orbitMinDistanceFloor = 0.35f;

        [Header("Свободная камера")]
        [SerializeField] private float freeMoveSpeed = 6f;
        [SerializeField] private float freeBoostMultiplier = 3f;
        [SerializeField] private float freeMoveAcceleration = 40f;
        [SerializeField] private float freeWheelFovStep = 4f;

        [Header("Обзор")]
        [Tooltip("Базовая чувствительность, градусов на пиксель мыши (масштабируется SettingsManager.MouseSensitivity/3)")]
        [SerializeField] private float lookSensitivity = 0.14f;
        [SerializeField] private float panSensitivity = 0.0015f;
        [SerializeField] private float minPitch = -89f;
        [SerializeField] private float maxPitch = 89f;

        [Header("Снимки")]
        [SerializeField] private string photoFolderName = "PhotoMode";
        [Tooltip("Множитель разрешения ScreenCapture (1 = как окно)")]
        [Range(1, 2)]
        [SerializeField] private int screenshotSuperSize = 1;

        private static PhotoModeController _instance;
        public static PhotoModeController Instance => _instance;
        public static bool IsActive => _instance != null && _instance._active;

        private bool _active;
        private bool _cleanView;
        private bool _hideCharacter;
        private CameraMode _cameraMode = CameraMode.Orbit;

        private NetworkPlayer _player;
        private SpringArmCamera _springArm;
        private Camera _camera;
        private Transform _cameraTransform;
        private ShipAltitudeCameraFeedback _altitudeFeedback;
        private bool _altitudeFeedbackWasEnabled;
        private PhotoModeUI _ui;
        private readonly PhotoModePostFX _postFx = new PhotoModePostFX();

        // Входная поза/параметры штатной камеры — для возврата без рывка.
        private float _entryFov;
        private float _entryYaw;
        private float _entryPitch;
        private Vector3 _entryOrbitPivot;
        private float _entryOrbitDistance;
        private Vector3 _entryFreePos;

        // Состояние фото-камеры.
        private float _photoYaw;
        private float _photoPitch;
        private float _photoRoll;
        private float _photoFov;
        private Vector3 _orbitPivot;
        private float _orbitDistance;
        private Vector3 _freePos;
        private Vector3 _freeVelocity;
        private bool _isLooking;
        private bool _isPanning;
        private Vector3 _lastAppliedCameraPos;
        private bool _hasAppliedCameraPos;

        // Пост-эффекты фоторежима.
        private bool _dofEnabled;
        private float _focusDistance = DefaultFocusFallback;
        private float _defaultFocusDistance = DefaultFocusFallback;
        private float _aperture = 4f;
        private float _exposure;
        private float _contrast;
        private float _saturation;
        private float _temperature;
        private float _tint;
        private string _status = string.Empty;

        // Скрытие/возврат UI и персонажа.
        // T-PHOTO01 fix: UIDocument.enabled НЕ трогаем (disable/re-enable сбрасывает
        // стили/панель UI Toolkit — все окна всплывали без вёрстки). Прячем только
        // visibility/pickingMode корня, сохраняя исходные inline-значения.
        private struct HiddenDocument
        {
            public VisualElement Root;
            public UnityEngine.UIElements.StyleEnum<Visibility> VisibilityStyle;
            public PickingMode PickingMode;
        }

        private readonly List<Canvas> _hiddenCanvases = new List<Canvas>(16);
        private readonly List<HiddenDocument> _hiddenDocuments = new List<HiddenDocument>(8);
        private Renderer[] _playerRenderers;
        private bool[] _playerRendererStates;

        // Пилот в корабле: на время фоторежима глушим ShipInputReader и нулевой HelmInput.
        private ShipInputReader _shipInputReader;
        private bool _shipInputWasEnabled;

        // Снимок.
        private bool _captureInProgress;
        private Coroutine _captureRoutine;

        private readonly RaycastHit[] _orbitHitBuffer = new RaycastHit[16];
        private readonly RaycastHit[] _focusHitBuffer = new RaycastHit[16];

        // ==================== LIFECYCLE ====================

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (_instance != null) return;
            if (FindAnyObjectByType<PhotoModeController>() != null) return;
            var go = new GameObject("[PhotoModeController]");
            DontDestroyOnLoad(go);
            go.AddComponent<PhotoModeController>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void OnDestroy()
        {
            if (_active || _ui != null || _postFx.IsCreated)
                CleanupPhotoMode(fromPanelClose: true);
            if (_instance == this)
                _instance = null;
        }

        private void Update()
        {
            if (!_active)
            {
                if (WasPhotoModePressed() && CanEnterPhotoMode())
                    EnterPhotoMode();
                return;
            }

            if (!IsSessionStillValid())
            {
                RequestExit();
                return;
            }

            if (UIManager.Instance == null || !UIManager.Instance.IsPanelOpen(PanelName))
            {
                // Панель убрали из стека мимо ClosePanel (CloseAllPanels и т.п.) — подчищаемся.
                CleanupPhotoMode(fromPanelClose: false);
                return;
            }

            EnforcePhotoCursor();

            bool pointerOverUi = _ui != null && Mouse.current != null &&
                                 _ui.IsPointerOverPanel(Mouse.current.position.ReadValue());
            if (WasPhotoModePressed(pointerOverUi) || EscapePressedFallback())
            {
                RequestExit();
                return;
            }

            HandleHotkeys();
            HandleMouseLookZoomPan();
            HandleFreeMovement();
        }

        private void LateUpdate()
        {
            if (!_active || _cameraTransform == null) return;

            // T-PHOTO01 + Floating Origin: rebase сдвигает transform камеры через
            // SpringArmCamera.TryApplyGlobalMotionCameraTranslation. Забираем дельту в
            // мировое состояние фото-камеры, иначе кадр вернёт её в досдвиговые координаты.
            if (_hasAppliedCameraPos)
            {
                Vector3 externalDelta = _cameraTransform.position - _lastAppliedCameraPos;
                if (externalDelta.sqrMagnitude > 1e-8f)
                {
                    _orbitPivot += externalDelta;
                    _freePos += externalDelta;
                }
            }

            Quaternion viewRotation = Quaternion.Euler(_photoPitch, _photoYaw, _photoRoll);
            Vector3 viewForward = Quaternion.Euler(_photoPitch, _photoYaw, 0f) * Vector3.forward;
            Vector3 position;

            if (_cameraMode == CameraMode.Orbit)
            {
                Vector3 toCamera = -viewForward;
                float allowed = _orbitDistance;
                if (orbitCollisionEnabled)
                    allowed = ResolveOrbitCollision(_orbitPivot, toCamera, allowed);
                position = _orbitPivot + toCamera * allowed;
            }
            else
            {
                position = _freePos;
            }

            _cameraTransform.SetPositionAndRotation(position, viewRotation);
            if (_camera != null)
                _camera.fieldOfView = Mathf.Clamp(_photoFov, PhotoModeUI.FovMin, PhotoModeUI.FovMax);
            _lastAppliedCameraPos = position;
            _hasAppliedCameraPos = true;

            _postFx.Apply(_dofEnabled, _focusDistance, _aperture,
                _exposure, _contrast, _saturation, _temperature, _tint);
        }

        // ==================== ENTER / EXIT ====================

        private static bool WasPhotoModePressed(bool pointerOverUi = false)
        {
            var rt = InputBindingsRuntime.Instance;
            var cfg = rt != null ? rt.Config : null;
            if (cfg != null)
            {
                var binding = cfg.FindActionBinding(InputBindingsConfig.GameAction.PhotoMode);
                if (binding.HasValue)
                {
                    var b = binding.Value;
                    if (!pointerOverUi && b.mouseButtonRaw != 0 && Mouse.current != null)
                    {
                        if (b.mouseButtonRaw == 1 && Mouse.current.leftButton.wasPressedThisFrame) return true;
                        if (b.mouseButtonRaw == 2 && Mouse.current.rightButton.wasPressedThisFrame) return true;
                        if (b.mouseButtonRaw == 3 && Mouse.current.middleButton.wasPressedThisFrame) return true;
                    }
                    if (b.key != Key.None && Keyboard.current != null)
                    {
                        if (b.key == Key.F10 && CtrlOrAltHeld(Keyboard.current)) return false;
                        return Keyboard.current[b.key].wasPressedThisFrame;
                    }
                    return false;
                }
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return false;
            if (CtrlOrAltHeld(keyboard)) return false; // Ctrl+F10 занят MotionBricks
            return keyboard.f10Key.wasPressedThisFrame;
        }

        private static bool CtrlOrAltHeld(Keyboard keyboard)
        {
            return keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed ||
                   keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed;
        }

        private static bool EscapePressedFallback()
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
        }

        private bool CanEnterPhotoMode()
        {
            if (!UIManager.HasLiveGameplaySession) return false;
            if (UIManager.Instance != null && UIManager.IsGameplayInputBlocked()) return false;
            if (UIManager.IsAnyTextInputFocused()) return false;
            if (AdminRuntimeWindow.IsTypingText) return false;
            if (AdminRuntimeWindow.Instance != null && AdminRuntimeWindow.Instance.IsVisible) return false;
            if (Cursor.lockState != CursorLockMode.Locked) return false;

            if (!TryResolveLocalPlayer(out NetworkPlayer player, out SpringArmCamera springArm))
                return false;
            if (!player.InputEnabled) return false;

            Camera cam = springArm.CameraComponent;
            if (cam == null || !cam.enabled || !cam.gameObject.activeInHierarchy) return false;
            if (!springArm.isActiveAndEnabled || !springArm.CameraInitialized) return false;
            return true;
        }

        private static bool TryResolveLocalPlayer(out NetworkPlayer player, out SpringArmCamera springArm)
        {
            player = null;
            springArm = null;

            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening || nm.LocalClient == null) return false;
            NetworkObject playerObject = nm.LocalClient.PlayerObject;
            if (playerObject == null) return false;

            player = playerObject.GetComponent<NetworkPlayer>();
            if (player == null || !player.IsOwner || !player.IsSpawned) return false;

            springArm = ResolvePlayerSpringArm(player);
            return springArm != null;
        }

        /// <summary>
        /// Штатная камера игрока: DiagnosticCamera (SpringArmCamera, инстанс ThirdPersonCamera.prefab).
        /// Фолбэк — SpringArmCamera с целью == игрок (или его корабль в режиме пилота).
        /// Никогда не берём WorldCamera / Camera.main / вторую камеру.
        /// </summary>
        private static SpringArmCamera ResolvePlayerSpringArm(NetworkPlayer player)
        {
            if (player == null) return null;

            SpringArmCamera diagnostic = player.DiagnosticCamera;
            if (diagnostic != null) return diagnostic;

            Transform expectedTarget = player.transform;
            if (player.IsInShip && player.CurrentShip != null)
                expectedTarget = player.CurrentShip.ShipRoot;

            SpringArmCamera[] all = FindObjectsByType<SpringArmCamera>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                SpringArmCamera cam = all[i];
                if (cam == null) continue;
                Transform target = cam.TargetTransform;
                if (target == player.transform || target == expectedTarget)
                    return cam;
            }
            return null;
        }

        private void EnterPhotoMode()
        {
            if (!TryResolveLocalPlayer(out NetworkPlayer player, out SpringArmCamera springArm))
                return;

            Camera cam = springArm.CameraComponent;
            if (cam == null) return;

            _player = player;
            _springArm = springArm;
            _springArm.SetExternalCameraControl(true);
            _camera = cam;
            _cameraTransform = cam.transform;

            // ВАЖНО: ShipAltitudeCameraFeedback (order 1000) в каждом LateUpdate делает
            // RemoveAppliedOffset -> принудительно возвращает fieldOfView = _baseFov,
            // даже когда игрок не в корабле. На время фоторежима выключаем его:
            // OnDisable снимет текущий offset (позиция/крен/FOV) и вернёт чистый base FOV.
            _altitudeFeedback = cam.GetComponent<ShipAltitudeCameraFeedback>();
            _altitudeFeedbackWasEnabled = _altitudeFeedback != null && _altitudeFeedback.enabled;
            if (_altitudeFeedback != null && _altitudeFeedback.enabled)
                _altitudeFeedback.enabled = false;

            _entryFov = cam.fieldOfView;
            _entryYaw = NormalizeAngle(_cameraTransform.eulerAngles.y);
            _entryPitch = Mathf.Clamp(NormalizeAngle(_cameraTransform.eulerAngles.x), minPitch, maxPitch);

            Vector3 forward = _cameraTransform.forward;
            float initialDistance = ComputeInitialOrbitDistance(forward);
            _entryOrbitPivot = _cameraTransform.position + forward * initialDistance;
            _entryOrbitDistance = initialDistance;
            _entryFreePos = _cameraTransform.position;

            _photoYaw = _entryYaw;
            _photoPitch = _entryPitch;
            _photoRoll = 0f;
            _photoFov = Mathf.Clamp(_entryFov, PhotoModeUI.FovMin, PhotoModeUI.FovMax);
            _orbitPivot = _entryOrbitPivot;
            _orbitDistance = _entryOrbitDistance;
            _freePos = _entryFreePos;
            _freeVelocity = Vector3.zero;
            _cameraMode = CameraMode.Orbit;
            _isLooking = false;
            _isPanning = false;
            _cleanView = false;
            _hideCharacter = false;
            _lastAppliedCameraPos = _cameraTransform.position;
            _hasAppliedCameraPos = true;

            CacheCharacterRenderers();
            HideOtherUi();

            _defaultFocusDistance = ComputeCenterFocusDistance();
            ResetPhotoSettingsToDefaults();

            _postFx.Create(_camera);

            _ui = new PhotoModeUI();
            HookUi();

            _status = "Готово к съёмке";
            RefreshUi();

            FreezeShipInputIfNeeded();

            var uiManager = UIManager.EnsureExists();
            uiManager.OpenPanel(PanelName, PanelPriority, OnPhotoPanelClosed, _ui != null ? _ui.CanvasObject : null);

            _active = true;
            EnforcePhotoCursor();

            Debug.Log($"[PhotoMode] Вход: player={_player.name}, camera={_camera.name}, " +
                      $"target={(_springArm.TargetTransform != null ? _springArm.TargetTransform.name : "<none>")}, " +
                      $"fov={_entryFov:F1}, focus={_defaultFocusDistance:F1}м");
        }

        private void OnPhotoPanelClosed()
        {
            // Вызывается из UIManager.ClosePanel (Esc/F10/кнопка/форс-выход).
            // Курсор после этого выставит сам ClosePanel — не дублируем.
            CleanupPhotoMode(fromPanelClose: true);
        }

        private void RequestExit()
        {
            if (!_active) return;
            var uiManager = UIManager.Instance;
            if (uiManager != null && uiManager.IsPanelOpen(PanelName))
            {
                uiManager.ClosePanel(PanelName); // -> OnPhotoPanelClosed -> CleanupPhotoMode
                return;
            }
            CleanupPhotoMode(fromPanelClose: false);
        }

        private void CleanupPhotoMode(bool fromPanelClose)
        {
            _active = false;

            if (_captureRoutine != null)
            {
                StopCoroutine(_captureRoutine);
                _captureRoutine = null;
            }
            _captureInProgress = false;

            RestoreShipInput();
            RestoreCharacterRenderers();
            RestoreOtherUi();

            if (_ui != null)
            {
                _ui.Dispose();
                _ui = null;
            }

            _postFx.Dispose();

            if (_camera != null)
                _camera.fieldOfView = _entryFov;
            if (_springArm != null)
            {
                _springArm.SetExternalCameraControl(false);
                _springArm.Snap();
            }

            if (_altitudeFeedback != null)
            {
                _altitudeFeedback.enabled = _altitudeFeedbackWasEnabled;
                _altitudeFeedback = null;
                _altitudeFeedbackWasEnabled = false;
            }

            if (!fromPanelClose)
            {
                bool live = UIManager.HasLiveGameplaySession;
                Cursor.lockState = live ? CursorLockMode.Locked : CursorLockMode.None;
                Cursor.visible = !live;
            }

            _player = null;
            _springArm = null;
            _camera = null;
            _cameraTransform = null;
            _hasAppliedCameraPos = false;
            _cleanView = false;
            _isLooking = false;
            _isPanning = false;
            _status = string.Empty;

            Debug.Log("[PhotoMode] Выход: камера возвращена SpringArmCamera");
        }

        private bool IsSessionStillValid()
        {
            if (_player == null || !_player.IsSpawned || !_player.IsOwner || !_player.InputEnabled) return false;
            if (!UIManager.HasLiveGameplaySession) return false;
            if (_springArm == null || !_springArm.isActiveAndEnabled) return false;
            if (_camera == null || !_camera.enabled || !_camera.gameObject.activeInHierarchy) return false;
            if (_springArm.CameraComponent != _camera) return false;
            return true;
        }

        // ==================== INPUT / CAMERA ====================

        private void HandleHotkeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.vKey.wasPressedThisFrame)
                SetCameraMode(_cameraMode == CameraMode.Orbit ? CameraMode.Free : CameraMode.Orbit);

            if (keyboard.hKey.wasPressedThisFrame)
                SetCleanView(!_cleanView);

            if (keyboard.cKey.wasPressedThisFrame)
            {
                _hideCharacter = !_hideCharacter;
                ApplyCharacterVisibility();
                RefreshUi();
            }

            if (keyboard.spaceKey.wasPressedThisFrame)
                CaptureScreenshot();
        }

        private void HandleMouseLookZoomPan()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 mousePosition = mouse.position.ReadValue();
            bool overUi = !_isLooking && !_isPanning && _ui != null && _ui.IsPointerOverPanel(mousePosition);

            bool startedLooking = false;
            if (mouse.rightButton.wasPressedThisFrame && !overUi)
            {
                _isLooking = true;
                startedLooking = true;
                EnforcePhotoCursor(); // Locked на время драга: курсор не упирается в край окна
            }
            else if (_isLooking && !mouse.rightButton.isPressed)
            {
                _isLooking = false;
                EnforcePhotoCursor();
            }

            bool startedPanning = false;
            if (mouse.middleButton.wasPressedThisFrame && !overUi && _cameraMode == CameraMode.Orbit)
            {
                _isPanning = true;
                startedPanning = true;
                EnforcePhotoCursor();
            }
            else if (_isPanning && (!mouse.middleButton.isPressed || _cameraMode != CameraMode.Orbit))
            {
                _isPanning = false;
                EnforcePhotoCursor();
            }

            // Кадр захвата кнопки пропускаем: принудительный Locked-центр курсора может
            // дать разовый скачок delta; дальше в Locked дельты чистые.
            Vector2 delta = (startedLooking || startedPanning) ? Vector2.zero : mouse.delta.ReadValue();

            if (_isLooking && delta.sqrMagnitude > 0f)
            {
                float sensScale = Mathf.Clamp(SettingsManager.MouseSensitivity / 3f, 0.25f, 3f);
                float sens = lookSensitivity * sensScale;
                float invert = SettingsManager.InvertY ? -1f : 1f;
                _photoYaw += delta.x * sens;
                _photoPitch = Mathf.Clamp(_photoPitch - delta.y * sens * invert, minPitch, maxPitch);
            }

            if (_isPanning && _cameraMode == CameraMode.Orbit && delta.sqrMagnitude > 0f)
            {
                Quaternion viewRotation = Quaternion.Euler(_photoPitch, _photoYaw, 0f);
                Vector3 right = viewRotation * Vector3.right;
                Vector3 up = viewRotation * Vector3.up;
                float scale = _orbitDistance * panSensitivity;
                _orbitPivot += (-right * delta.x - up * delta.y) * scale;
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > HitEpsilon && !overUi && !_isLooking && !_isPanning)
            {
                float notches = Mathf.Abs(scroll) > 10f ? scroll / 120f : scroll;
                if (Mathf.Abs(notches) > HitEpsilon)
                {
                    if (_cameraMode == CameraMode.Orbit)
                    {
                        _orbitDistance = Mathf.Clamp(
                            _orbitDistance * Mathf.Exp(-notches * orbitWheelStep),
                            orbitMinDistance, orbitMaxDistance);
                    }
                    else
                    {
                        _photoFov = Mathf.Clamp(_photoFov - notches * freeWheelFovStep,
                            PhotoModeUI.FovMin, PhotoModeUI.FovMax);
                        RefreshUi();
                    }
                }
            }
        }

        private void HandleFreeMovement()
        {
            if (_cameraMode != CameraMode.Free)
                return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            float x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
            float z = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
            float y = (keyboard.eKey.isPressed ? 1f : 0f) - (keyboard.qKey.isPressed ? 1f : 0f);

            Quaternion yawRotation = Quaternion.Euler(0f, _photoYaw, 0f);
            Vector3 forward = Quaternion.Euler(_photoPitch, _photoYaw, 0f) * Vector3.forward;
            Vector3 right = yawRotation * Vector3.right;

            Vector3 direction = forward * z + right * x + Vector3.up * y;
            if (direction.sqrMagnitude > 1f)
                direction.Normalize();

            bool boost = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
            float speed = freeMoveSpeed * (boost ? freeBoostMultiplier : 1f);
            Vector3 targetVelocity = direction * speed;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float acceleration = freeMoveAcceleration * (boost ? freeBoostMultiplier : 1f);
            _freeVelocity = Vector3.MoveTowards(_freeVelocity, targetVelocity, acceleration * dt);
            if (_freeVelocity.sqrMagnitude > 1e-8f)
                _freePos += _freeVelocity * dt;
        }

        private void SetCameraMode(CameraMode mode)
        {
            if (_cameraMode == mode)
            {
                RefreshUi();
                return;
            }

            if (mode == CameraMode.Free)
            {
                // Берём фактическую позицию (с учётом коллизии орбиты) — кадр не прыгает.
                _freePos = _cameraTransform != null ? _cameraTransform.position : _freePos;
                _freeVelocity = Vector3.zero;
            }
            else
            {
                // Возврат в орбиту: пивот на луче текущего взгляда, кадр не прыгает.
                Vector3 forward = Quaternion.Euler(_photoPitch, _photoYaw, 0f) * Vector3.forward;
                Vector3 cameraPosition = _cameraTransform != null ? _cameraTransform.position : _freePos;
                float distance = Mathf.Clamp(_orbitDistance > 0.1f ? _orbitDistance : 5f, 2f, 20f);
                _orbitDistance = distance;
                _orbitPivot = cameraPosition + forward * distance;
            }

            _cameraMode = mode;
            _isLooking = false;
            _isPanning = false;
            EnforcePhotoCursor();
            RefreshUi();
        }

        private void SetCleanView(bool clean)
        {
            if (_cleanView == clean) return;
            _cleanView = clean;
            if (_ui != null)
                _ui.Show(!_cleanView);
            EnforcePhotoCursor();
            RefreshUi();
        }

        private void EnforcePhotoCursor()
        {
            if (!_active) return;

            // Активный драг (ПКМ обзор / СКМ сдвиг кадра): курсор Locked, чтобы не упирался
            // в край экрана; SpringArmCamera пропускает LateUpdate по _externalControl.
            if (_isLooking || _isPanning)
            {
                if (Cursor.lockState != CursorLockMode.Locked) Cursor.lockState = CursorLockMode.Locked;
                if (Cursor.visible) Cursor.visible = false;
                return;
            }

            if (_cleanView)
            {
                if (Cursor.lockState != CursorLockMode.Confined) Cursor.lockState = CursorLockMode.Confined;
                if (Cursor.visible) Cursor.visible = false;
            }
            else
            {
                if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
                if (!Cursor.visible) Cursor.visible = true;
            }
        }

        // ==================== CAMERA MATH ====================

        private float ComputeInitialOrbitDistance(Vector3 forward)
        {
            if (_springArm != null && _springArm.TargetTransform != null && _player != null)
            {
                float height = _player.IsInShip ? 4f : 1.5f;
                Vector3 center = _springArm.TargetTransform.position + Vector3.up * height;
                float along = Vector3.Dot(center - _cameraTransform.position, forward);
                if (along > 0.75f && along < 200f)
                    return Mathf.Clamp(along, 1f, 60f);
            }
            return 5f;
        }

        private float ComputeCenterFocusDistance()
        {
            if (_cameraTransform == null) return DefaultFocusFallback;

            Vector3 origin = _cameraTransform.position;
            Vector3 direction = _cameraTransform.forward;

            // Основной ориентир — цель штатной SpringArm (персонаж/корабль в кресле):
            // именно она в центре кадра на входе, поэтому дефолтный фокус не улетает
            // сквозь персонажа в фон (луч сквозь тело игнорирует его коллайдеры).
            if (_springArm != null && _springArm.TargetTransform != null && _player != null)
            {
                float height = _player.IsInShip ? 4f : 1.5f;
                Vector3 center = _springArm.TargetTransform.position + Vector3.up * height;
                float along = Vector3.Dot(center - origin, direction);
                if (along > 0.5f)
                    return Mathf.Clamp(along, PhotoModeUI.FocusMin, PhotoModeUI.FocusMax);
            }

            int count = Physics.RaycastNonAlloc(origin, direction, _focusHitBuffer,
                PhotoModeUI.FocusMax, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _focusHitBuffer[i];
                Collider collider = hit.collider;
                if (collider == null) continue;
                if (_player != null && collider.transform.IsChildOf(_player.transform)) continue;
                if (hit.distance < 0.2f) continue;
                if (hit.distance < best) best = hit.distance;
            }

            if (best == float.MaxValue) return DefaultFocusFallback;
            return Mathf.Clamp(best, PhotoModeUI.FocusMin, PhotoModeUI.FocusMax);
        }

        private float ResolveOrbitCollision(Vector3 pivot, Vector3 toCamera, float maxDistance)
        {
            if (maxDistance <= 0f) return maxDistance;

            int count = Physics.SphereCastNonAlloc(pivot, orbitCollisionRadius, toCamera,
                _orbitHitBuffer, maxDistance, ~0, QueryTriggerInteraction.Ignore);
            float allowed = maxDistance;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _orbitHitBuffer[i];
                if (hit.collider == null) continue;
                if (ShouldIgnoreOrbitCollider(hit.collider)) continue;

                float distance = hit.distance <= 0.01f
                    ? orbitMinDistanceFloor
                    : hit.distance - orbitCollisionOffset;
                if (distance < allowed) allowed = distance;
            }

            return Mathf.Clamp(allowed, orbitMinDistanceFloor, maxDistance);
        }

        private bool ShouldIgnoreOrbitCollider(Collider collider)
        {
            Transform t = collider.transform;
            if (_player != null && (t == _player.transform || t.IsChildOf(_player.transform))) return true;
            Transform target = _springArm != null ? _springArm.TargetTransform : null;
            if (target != null && (t == target || t.IsChildOf(target))) return true;
            if (collider.GetComponentInParent<UnityEngine.AI.NavMeshAgent>() != null) return true;
            if (collider.GetComponentInParent<CharacterController>() != null) return true;
            return false;
        }

        private static float NormalizeAngle(float angle)
        {
            return Mathf.Repeat(angle + 180f, 360f) - 180f;
        }

        // ==================== CHARACTER / UI / SHIP ====================

        private void CacheCharacterRenderers()
        {
            _playerRenderers = null;
            _playerRendererStates = null;
            if (_player == null) return;

            _playerRenderers = _player.GetComponentsInChildren<Renderer>(true);
            _playerRendererStates = new bool[_playerRenderers.Length];
            for (int i = 0; i < _playerRenderers.Length; i++)
                _playerRendererStates[i] = _playerRenderers[i] != null && _playerRenderers[i].enabled;
        }

        private void ApplyCharacterVisibility()
        {
            if (_playerRenderers == null || _playerRendererStates == null) return;
            for (int i = 0; i < _playerRenderers.Length; i++)
            {
                Renderer renderer = _playerRenderers[i];
                if (renderer == null) continue;
                renderer.enabled = _hideCharacter ? false : _playerRendererStates[i];
            }
        }

        private void RestoreCharacterRenderers()
        {
            if (_playerRenderers == null || _playerRendererStates == null) return;
            for (int i = 0; i < _playerRenderers.Length; i++)
            {
                Renderer renderer = _playerRenderers[i];
                if (renderer != null)
                    renderer.enabled = _playerRendererStates[i];
            }
            _playerRenderers = null;
            _playerRendererStates = null;
            _hideCharacter = false;
        }

        private void HideOtherUi()
        {
            _hiddenCanvases.Clear();
            _hiddenDocuments.Clear();

            Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude);
            for (int i = 0; i < canvases.Length; i++)
            {
                Canvas canvas = canvases[i];
                if (canvas == null || !canvas.enabled) continue;
                if (_ui != null && canvas.gameObject == _ui.CanvasObject) continue;
                _hiddenCanvases.Add(canvas);
                canvas.enabled = false;
            }

            UIDocument[] documents = FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude);
            for (int i = 0; i < documents.Length; i++)
            {
                UIDocument document = documents[i];
                if (document == null || !document.enabled) continue;
                VisualElement root = document.rootVisualElement;
                if (root == null) continue;

                _hiddenDocuments.Add(new HiddenDocument
                {
                    Root = root,
                    VisibilityStyle = root.style.visibility,
                    PickingMode = root.pickingMode
                });
                root.style.visibility = Visibility.Hidden;
                root.pickingMode = PickingMode.Ignore;
            }
        }

        private void RestoreOtherUi()
        {
            for (int i = 0; i < _hiddenCanvases.Count; i++)
            {
                if (_hiddenCanvases[i] != null)
                    _hiddenCanvases[i].enabled = true;
            }
            _hiddenCanvases.Clear();

            for (int i = 0; i < _hiddenDocuments.Count; i++)
            {
                HiddenDocument state = _hiddenDocuments[i];
                if (state.Root == null) continue;
                state.Root.style.visibility = state.VisibilityStyle;
                state.Root.pickingMode = state.PickingMode;
            }
            _hiddenDocuments.Clear();
        }

        private void FreezeShipInputIfNeeded()
        {
            _shipInputReader = null;
            _shipInputWasEnabled = false;

            if (_player == null || !_player.IsInShip || _player.CurrentShip == null) return;

            var ship = _player.CurrentShip;
            _shipInputReader = ship.GetComponent<ShipInputReader>();
            if (_shipInputReader != null)
            {
                _shipInputWasEnabled = _shipInputReader.enabled;
                _shipInputReader.enabled = false;
            }

            // NetworkPlayer.Update в фоторежиме не шлёт ввод; без нулевого пакета сервер
            // мог бы удерживать последний HelmInput (heartbeat) и корабль продолжил бы ход.
            ship.SendShipInput(0f, 0f, 0f, 0f, false, 0f, 0f, 0f, 0f, 0f, false);
        }

        private void RestoreShipInput()
        {
            if (_shipInputReader != null)
                _shipInputReader.enabled = _shipInputWasEnabled;
            _shipInputReader = null;
            _shipInputWasEnabled = false;
        }

        // ==================== PHOTO SETTINGS / UI ====================

        private void HookUi()
        {
            if (_ui == null) return;
            _ui.FovChanged += OnUiFovChanged;
            _ui.RollChanged += OnUiRollChanged;
            _ui.FocusChanged += OnUiFocusChanged;
            _ui.ApertureChanged += OnUiApertureChanged;
            _ui.ExposureChanged += OnUiExposureChanged;
            _ui.ContrastChanged += OnUiContrastChanged;
            _ui.SaturationChanged += OnUiSaturationChanged;
            _ui.TemperatureChanged += OnUiTemperatureChanged;
            _ui.TintChanged += OnUiTintChanged;
            _ui.DofChanged += OnUiDofChanged;
            _ui.FreeCameraChanged += OnUiFreeCameraChanged;
            _ui.HideCharacterChanged += OnUiHideCharacterChanged;
            _ui.CaptureClicked += CaptureScreenshot;
            _ui.ResetClicked += ResetPhotoMode;
            _ui.ExitClicked += RequestExit;
            _ui.OpenFolderClicked += OpenPhotoFolder;
        }

        private void OnUiFovChanged(float value)
        {
            _photoFov = Mathf.Clamp(value, PhotoModeUI.FovMin, PhotoModeUI.FovMax);
            RefreshUi();
        }

        private void OnUiRollChanged(float value)
        {
            _photoRoll = Mathf.Clamp(value, PhotoModeUI.RollMin, PhotoModeUI.RollMax);
            RefreshUi();
        }

        private void OnUiFocusChanged(float value)
        {
            _focusDistance = Mathf.Clamp(value, PhotoModeUI.FocusMin, PhotoModeUI.FocusMax);
            RefreshUi();
        }

        private void OnUiApertureChanged(float value)
        {
            _aperture = Mathf.Clamp(value, PhotoModeUI.ApertureMin, PhotoModeUI.ApertureMax);
            RefreshUi();
        }

        private void OnUiExposureChanged(float value)
        {
            _exposure = Mathf.Clamp(value, PhotoModeUI.ExposureMin, PhotoModeUI.ExposureMax);
            RefreshUi();
        }

        private void OnUiContrastChanged(float value)
        {
            _contrast = Mathf.Clamp(value, -PhotoModeUI.ColorRange, PhotoModeUI.ColorRange);
            RefreshUi();
        }

        private void OnUiSaturationChanged(float value)
        {
            _saturation = Mathf.Clamp(value, -PhotoModeUI.ColorRange, PhotoModeUI.ColorRange);
            RefreshUi();
        }

        private void OnUiTemperatureChanged(float value)
        {
            _temperature = Mathf.Clamp(value, -PhotoModeUI.ColorRange, PhotoModeUI.ColorRange);
            RefreshUi();
        }

        private void OnUiTintChanged(float value)
        {
            _tint = Mathf.Clamp(value, -PhotoModeUI.ColorRange, PhotoModeUI.ColorRange);
            RefreshUi();
        }

        private void OnUiDofChanged(bool value)
        {
            _dofEnabled = value;
            RefreshUi();
        }

        private void OnUiFreeCameraChanged(bool value)
        {
            SetCameraMode(value ? CameraMode.Free : CameraMode.Orbit);
        }

        private void OnUiHideCharacterChanged(bool value)
        {
            _hideCharacter = value;
            ApplyCharacterVisibility();
            RefreshUi();
        }

        private void ResetPhotoSettingsToDefaults()
        {
            _dofEnabled = SettingsManager.DepthOfField;
            _focusDistance = Mathf.Clamp(_defaultFocusDistance, PhotoModeUI.FocusMin, PhotoModeUI.FocusMax);
            _aperture = 4f;
            _exposure = 0f;
            _contrast = 0f;
            _saturation = 0f;
            _temperature = 0f;
            _tint = 0f;
        }

        private void ResetPhotoMode()
        {
            if (!_active) return;

            ResetPhotoSettingsToDefaults();
            _cameraMode = CameraMode.Orbit;
            _photoYaw = _entryYaw;
            _photoPitch = _entryPitch;
            _photoRoll = 0f;
            _photoFov = Mathf.Clamp(_entryFov, PhotoModeUI.FovMin, PhotoModeUI.FovMax);
            _orbitPivot = _entryOrbitPivot;
            _orbitDistance = _entryOrbitDistance;
            _freePos = _entryFreePos;
            _freeVelocity = Vector3.zero;
            _isLooking = false;
            _isPanning = false;
            _cleanView = false;
            _hideCharacter = false;
            ApplyCharacterVisibility();
            if (_ui != null)
                _ui.Show(true);
            _status = "Настройки сброшены";
            EnforcePhotoCursor();
            RefreshUi();
        }

        private void RefreshUi()
        {
            if (_ui == null) return;
            var state = new PhotoModeUI.State
            {
                Fov = _photoFov,
                Roll = _photoRoll,
                FocusDistance = _focusDistance,
                Aperture = _aperture,
                Exposure = _exposure,
                Contrast = _contrast,
                Saturation = _saturation,
                Temperature = _temperature,
                Tint = _tint,
                DofEnabled = _dofEnabled,
                FreeCamera = _cameraMode == CameraMode.Free,
                HideCharacter = _hideCharacter,
                Status = _status
            };
            _ui.Refresh(state);
        }

        // ==================== SCREENSHOT ====================

        private string GetPhotoDirectory()
        {
            try
            {
                string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                if (!string.IsNullOrEmpty(pictures))
                    return Path.Combine(pictures, "Project C", photoFolderName);
            }
            catch (Exception)
            {
                // ниже фолбэк в persistentDataPath
            }
            return Path.Combine(Application.persistentDataPath, photoFolderName);
        }

        private bool TryEnsurePhotoDirectory(out string directory)
        {
            directory = GetPhotoDirectory();
            try
            {
                Directory.CreateDirectory(directory);
                return true;
            }
            catch (Exception e)
            {
                _status = "Не удалось создать папку снимков";
                Debug.LogWarning($"[PhotoMode] Папка снимков недоступна ({directory}): {e.Message}");
                RefreshUi();
                return false;
            }
        }

        private void CaptureScreenshot()
        {
            if (!_active || _captureInProgress) return;
            if (!TryEnsurePhotoDirectory(out string directory)) return;

            string fileName = "ProjectC_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture) + ".png";
            string path = Path.Combine(directory, fileName);
            _captureRoutine = StartCoroutine(CaptureRoutine(path, fileName));
        }

        private IEnumerator CaptureRoutine(string path, string fileName)
        {
            _captureInProgress = true;

            // Снимок всегда без UI: панель прячем на время кадра(ов) захвата.
            // HUD/остальные Canvas уже выключены на входе в фоторежим.
            if (_ui != null) _ui.Show(false);

            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path, Mathf.Max(1, screenshotSuperSize));
            yield return new WaitForEndOfFrame();
            yield return null;

            _captureInProgress = false;
            _captureRoutine = null;

            if (!_active || _ui == null) yield break;

            _ui.Show(!_cleanView);
            _status = "Снимок: " + fileName;
            RefreshUi();
            if (UIManager.Instance != null)
                UIManager.Instance.PlayClick();
        }

        private void OpenPhotoFolder()
        {
            if (!_active) return;
            if (!TryEnsurePhotoDirectory(out string directory)) return;
            try
            {
                Application.OpenURL("file:///" + directory.Replace('\\', '/').Replace(" ", "%20"));
            }
            catch (Exception e)
            {
                _status = "Не удалось открыть папку снимков";
                Debug.LogWarning($"[PhotoMode] OpenURL failed: {e.Message}");
                RefreshUi();
            }
        }
    }
}
