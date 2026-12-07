// =====================================================================================
// MetaRequirementToast.cs — UI-компонент тоста отказа в доступе (Project C: The Clouds)
// =====================================================================================
// Документация:
//   • docs/MetaRequirement/00_OVERVIEW.md
//
// Назначение: scene-placed MonoBehaviour с UIDocument. Подписывается на
// MetaRequirementClientState.OnAccessDenied и показывает Label в нижней части экрана.
//
// T-UI21: вид — CloudToastView (Liquid Clouds): капс-подпись «ДОСТУП • ЗАКРЫТО»,
// иконка замка, фейд и общая нижняя дорожка. Показывает reason как есть.
// =====================================================================================

using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using ProjectC.Localization;
using ProjectC.UI.Toast;

namespace ProjectC.MetaRequirement
{
    [RequireComponent(typeof(UIDocument))]
    public class MetaRequirementToast : MonoBehaviour
    {
        [Header("Settings")]
        [Tooltip("Длительность показа тоста в секундах.")]
        [SerializeField] private float _duration = 2.5f;

        [Tooltip("Cooldown между показами (защита от двойного deny).")]
        [SerializeField] private float _cooldown = 0.4f;

        private UIDocument _doc;
        private CloudToastView _view;
        private Coroutine _hideCoroutine;
        private float _lastShowTime = -10f;
        private bool _built = false;
        private bool _subscribed = false;

        private void Awake()
        {
            _doc = GetComponent<UIDocument>();
        }

        private void OnEnable()
        {
            // Делаем этот объект DontDestroyOnLoad — toast должен переживать стриминг сцен.
            // (Мы root, как MetaRequirementClientState, так что DDOL безопасен.)
            if (transform.parent == null && Application.isPlaying)
            {
                DontDestroyOnLoad(gameObject);
            }
        }

        private void OnDisable()
        {
            Unsubscribe();
            if (_hideCoroutine != null) { StopCoroutine(_hideCoroutine); _hideCoroutine = null; }
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;
            if (MetaRequirementClientState.Instance != null)
            {
                MetaRequirementClientState.Instance.OnAccessDenied -= ShowToast;
            }
            _subscribed = false;
        }

        private void Update()
        {
            if (!_built) TryBuild();
            if (!_subscribed) TrySubscribe();
        }

        private void TryBuild()
        {
            if (_doc == null) _doc = GetComponent<UIDocument>();
            if (_doc == null) return;
            if (_doc.rootVisualElement == null) return;
            if (_doc.panelSettings == null) return;

            var root = _doc.rootVisualElement;
            var old = root.Q<VisualElement>("meta-requirement-toast");
            if (old != null) old.RemoveFromHierarchy();

            _view?.Dispose();
            _view = new CloudToastView("meta-requirement-toast", 500f);
            root.Add(_view.Root);
            ProjectC.UI.GameplayUiFont.ApplyTree(_view.Root);
            _built = true;
        }

        private void TrySubscribe()
        {
            if (MetaRequirementClientState.Instance == null) return;
            MetaRequirementClientState.Instance.OnAccessDenied += ShowToast;
            _subscribed = true;
        }

        /// <summary>Public API: показать toast с заданным сообщением (для тестов / внешних вызовов).</summary>
        public void ShowToastExternal(string message) => ShowToast(0, message);

        private void ShowToast(ulong netId, string message)
        {
            if (!_built) TryBuild();
            if (_view == null) return;
            if (Time.unscaledTime - _lastShowTime < _cooldown) return;
            _lastShowTime = Time.unscaledTime;

            _view.SetContent(
                Loc.Get("ui.toast.access_denied_kicker", "ДОСТУП • ЗАКРЫТО"),
                string.Empty,
                message,
                string.Empty,
                CloudToastTone.Danger,
                "🔒");
            _view.Show();

            if (_hideCoroutine != null) StopCoroutine(_hideCoroutine);
            _hideCoroutine = StartCoroutine(HideAfter(_duration));
        }

        private IEnumerator HideAfter(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            _view?.Hide();
            _hideCoroutine = null;
        }
    }
}
