// T-DOCKPAD03: DockPadVisualMarker — драйвер световой индикации пада (табличка + лампы платформы).
// Раньше (v5, T-DOCK-14) строил голографический квад над триггером; по финальному видению зона
// невидима, состояние показывают лампы таблички на заборе и лампы кромки платформы.
// Цвета — по арт-канону свечения: cyan = свободен/одобрен мне, янтарь = занят/pending (T-DOCKPAD01 §3.2).
// GUID компонента сохранён (сцены/префабы не ломаются); сериализованные материалы v5 больше не нужны.
using Unity.Netcode;
using UnityEngine;

namespace ProjectC.Docking.Stations
{
    public enum PadVisualState
    {
        Neutral, Free, Pending, AssignedToMe, AssignedOther, OccupiedNpc, OccupiedPlayer
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(DockingPadTriggerBox))]
    public class DockPadVisualMarker : MonoBehaviour
    {
        [Header("Лампы таблички и платформы (пусто — ищем по именам детей)")]
        [SerializeField] private MeshRenderer signLampCyan;
        [SerializeField] private MeshRenderer signLampAmber;
        [SerializeField] private MeshRenderer platformLampCyan;
        [SerializeField] private MeshRenderer platformLampAmber;

        private DockingPadTriggerBox _padBox;
        private PadStateSync _stateSync;

        private PadVisualState _currentState = PadVisualState.Neutral;
        private DockPadPlatformPhase _currentPhase = DockPadPlatformPhase.Parked;
        private bool _lastSignCyan, _lastSignAmber, _lastPlatCyan, _lastPlatAmber;
        private bool _lampsApplied;
        // T-PERF70: опрос состояния/видимости 8 Гц с фазой (мигание 1–2 Гц не страдает),
        // вместо 189 вызовов тяжёлой логики каждый кадр.
        private const float PollInterval = 0.125f;
        private float _nextPollAt;
        private float _phaseOffset;

        private void Start()
        {
            _padBox = GetComponent<DockingPadTriggerBox>();
            _stateSync = GetComponentInParent<PadStateSync>();
            string phaseKey = _padBox != null && !string.IsNullOrEmpty(_padBox.PadId) ? _padBox.PadId : name;
            _phaseOffset = Mathf.Abs(phaseKey.GetHashCode() & 7) * 0.015f;
            _nextPollAt = Time.unscaledTime + _phaseOffset;

            // Имена ставит префаб класса (T-DOCKPAD05): *SIGN_LampCyan/*SIGN_LampAmber/*PLT_LampCyan/*PLT_LampAmber.
            signLampCyan ??= FindRendererBySuffix("SIGN_LampCyan");
            signLampAmber ??= FindRendererBySuffix("SIGN_LampAmber");
            platformLampCyan ??= FindRendererBySuffix("PLT_LampCyan");
            platformLampAmber ??= FindRendererBySuffix("PLT_LampAmber");
        }

        private MeshRenderer FindRendererBySuffix(string suffix)
        {
            var renderers = GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].name.EndsWith(suffix))
                    return renderers[i];
            }
            return null;
        }

        private void LateUpdate()
        {
            if (_stateSync == null || _padBox == null) return;
            float now = Time.unscaledTime;
            if (now < _nextPollAt) return;
            _nextPollAt = now + PollInterval + _phaseOffset;

            // Невидимые пады (чёта за кадром) пропускаем, как в v5 (T-PERF22):
            // фаза мигания считается от времени, поэтому при появлении картинка не прыгает.
            if (signLampCyan != null && !signLampCyan.isVisible
                && (platformLampCyan == null || !platformLampCyan.isVisible))
                return;

            var entry = _stateSync.GetState(_padBox.PadId);
            var newState = DetermineState(entry);
            var phase = entry.HasValue ? (DockPadPlatformPhase)entry.Value.platformPhase : DockPadPlatformPhase.Parked;
            _currentState = newState;
            _currentPhase = phase;
            ApplyLamps(entry);
        }

        private PadVisualState DetermineState(PadStateEntry? state)
        {
            if (_stateSync == null) return PadVisualState.Neutral;

            bool hasState = state.HasValue;
            if (_padBox.IsShipInside || (hasState && state.Value.isOccupied))
            {
                bool isNpc = hasState && state.Value.occupiedIsNpc;
                return isNpc ? PadVisualState.OccupiedNpc : PadVisualState.OccupiedPlayer;
            }

            if (hasState && state.Value.isAssigned)
            {
                ulong localId = NetworkManager.Singleton != null
                    ? NetworkManager.Singleton.LocalClientId : 0;
                // Хост имеет id=0: от «никого» отличает сам флаг isAssigned (T-DOCKPAD02).
                return state.Value.assignedToClientId == localId
                    ? PadVisualState.AssignedToMe
                    : PadVisualState.AssignedOther;
            }

            if (hasState && state.Value.isPending)
                return PadVisualState.Pending;

            return hasState ? PadVisualState.Free : PadVisualState.Neutral;
        }

        private bool Blink(float hz)
        {
            return (Time.time * hz) % 1f < 0.6f;
        }

        private void ApplyLamps(PadStateEntry? state)
        {
            bool signCyan = false, signAmber = false, platCyan = false, platAmber = false;

            switch (_currentState)
            {
                case PadVisualState.Free:
                    signCyan = true;
                    platCyan = true;
                    break;
                case PadVisualState.Pending:
                {
                    ulong localId = NetworkManager.Singleton != null
                        ? NetworkManager.Singleton.LocalClientId : 0;
                    bool mine = state.HasValue && state.Value.assignedToClientId == localId;
                    if (mine) signCyan = Blink(2f);
                    else signAmber = Blink(1f);
                    break;
                }
                case PadVisualState.AssignedToMe:
                    signCyan = true;
                    platCyan = true;
                    break;
                case PadVisualState.AssignedOther:
                    signAmber = true;
                    break;
                case PadVisualState.OccupiedPlayer:
                case PadVisualState.OccupiedNpc:
                    signAmber = true;
                    if (_currentPhase == DockPadPlatformPhase.Approaching
                        || _currentPhase == DockPadPlatformPhase.Departing)
                        platAmber = Blink(1f);
                    else if (_currentPhase == DockPadPlatformPhase.Docked)
                        platAmber = true;
                    else
                        platAmber = true;
                    break;
                default: // Neutral — всё выключено
                    break;
            }

            if (_lampsApplied
                && signCyan == _lastSignCyan && signAmber == _lastSignAmber
                && platCyan == _lastPlatCyan && platAmber == _lastPlatAmber)
                return;

            SetLamp(signLampCyan, signCyan);
            SetLamp(signLampAmber, signAmber);
            SetLamp(platformLampCyan, platCyan);
            SetLamp(platformLampAmber, platAmber);

            _lastSignCyan = signCyan;
            _lastSignAmber = signAmber;
            _lastPlatCyan = platCyan;
            _lastPlatAmber = platAmber;
            _lampsApplied = true;
        }

        private static void SetLamp(MeshRenderer renderer, bool on)
        {
            if (renderer != null && renderer.enabled != on)
                renderer.enabled = on;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            var box = GetComponent<BoxCollider>();
            if (box == null) return;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0f, 0.85f, 1f, 0.25f);
            Gizmos.DrawWireCube(box.center, box.size);
            Gizmos.matrix = Matrix4x4.identity;
        }
#endif
    }
}
