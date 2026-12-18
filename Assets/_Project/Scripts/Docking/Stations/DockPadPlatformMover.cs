// T-DOCKPAD03: DockPadPlatformMover — локальная анимация платформы пада между парком и днищем.
// Фазу инициирует СЕРВЕР (DockingWorld через PadStateSync): Approaching/Docked — платформа
// у днища, Departing/Parked — уезжает в парк. Клиенты анимируют детерминированно от момента,
// когда заметили смену фазы (серверное Time.time между клиентами несопоставимо).
// Платформа — чайлд корня пада, поэтому floating-origin сдвиг корней сцен её везёт бесплатно;
// мировых координат здесь не кэшируется.
using Unity.Netcode;
using UnityEngine;

namespace ProjectC.Docking.Stations
{
    [DisallowMultipleComponent]
    public class DockPadPlatformMover : MonoBehaviour
    {
        [Header("Платформа (пусто — ищем ребёнка с именем *PlatformRoot)")]
        [SerializeField] private Transform platformRoot;

        [Header("Смещение платформы в парк от док-позы (в пространстве родителя PlatformRoot)")]
        [SerializeField] private Vector3 parkOffset;

        private DockingPadTriggerBox _padBox;
        private PadStateSync _stateSync;

        private Vector3 _dockLocalPosition;
        private Vector3 _animFrom;
        private Vector3 _animTo;
        private float _animStartTime;
        private float _animDuration;
        private bool _animating;
        private DockPadPlatformPhase _lastPhase = DockPadPlatformPhase.Parked;
        private bool _phaseKnown;
        // T-PERF70: 189 падов тикали опрос фазы каждый кадр; опрашиваем 8 Гц с фазовым
        // разбросом, а интерполяцию анимации по-прежнему пишем каждый кадр, пока _animating.
        private const float PhasePollInterval = 0.125f;
        private float _nextPhasePollAt;
        private float _phaseOffset;

        private void Awake()
        {
            _padBox = GetComponent<DockingPadTriggerBox>();
            _stateSync = GetComponentInParent<PadStateSync>();

            if (platformRoot == null)
                platformRoot = FindChildBySuffix(transform, "PlatformRoot");
            if (platformRoot != null)
                _dockLocalPosition = platformRoot.localPosition;
            string phaseKey = _padBox != null && !string.IsNullOrEmpty(_padBox.PadId) ? _padBox.PadId : name;
            _phaseOffset = Mathf.Abs(phaseKey.GetHashCode() & 7) * 0.015f;
            _nextPhasePollAt = Time.unscaledTime + _phaseOffset;
        }

        private static Transform FindChildBySuffix(Transform parent, string suffix)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child.name.EndsWith(suffix)) return child;
                var found = FindChildBySuffix(child, suffix);
                if (found != null) return found;
            }
            return null;
        }

        private void LateUpdate()
        {
            if (platformRoot == null || _padBox == null || _stateSync == null) return;

            float now = Time.unscaledTime;
            if (now >= _nextPhasePollAt)
            {
                _nextPhasePollAt = now + PhasePollInterval + _phaseOffset;
                var entry = _stateSync.GetState(_padBox.PadId);
                if (entry.HasValue)
                {
                    var phase = (DockPadPlatformPhase)entry.Value.platformPhase;
                    if (!_phaseKnown || phase != _lastPhase)
                    {
                        BeginPhaseAnim(phase);
                        _lastPhase = phase;
                        _phaseKnown = true;
                    }
                }
            }

            if (!_animating) return;
            float t = _animDuration > 0.01f ? (Time.time - _animStartTime) / _animDuration : 1f;
            if (t >= 1f)
            {
                platformRoot.localPosition = _animTo;
                _animating = false;
                return;
            }
            float eased = t * t * (3f - 2f * t); // smoothstep
            platformRoot.localPosition = Vector3.Lerp(_animFrom, _animTo, eased);
        }

        private void BeginPhaseAnim(DockPadPlatformPhase phase)
        {
            bool toDock = phase == DockPadPlatformPhase.Approaching || phase == DockPadPlatformPhase.Docked;
            _animFrom = platformRoot.localPosition;
            _animTo = toDock ? _dockLocalPosition : _dockLocalPosition + parkOffset;

            float fullDist = Mathf.Max(0.01f, parkOffset.magnitude);
            float partDist = Vector3.Distance(_animFrom, _animTo);
            float baseSeconds = _padBox != null
                ? (toDock ? _padBox.PlatformApproachSeconds : _padBox.PlatformDepartSeconds)
                : 4f;
            _animDuration = Mathf.Max(0.05f, baseSeconds * (partDist / fullDist));
            _animStartTime = Time.time;
            _animating = partDist > 0.01f;
            if (!_animating) platformRoot.localPosition = _animTo;
        }
    }
}
