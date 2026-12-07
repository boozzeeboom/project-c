// AirPurifierFlowVfx.cs (T-AIRP01) — поток газа и чистого воздуха в префабе.
// Включает/выключает 4 лёгкие Shuriken-системы вместе с механизмом.
// Своего Update нет: состояние приходит событием AirPurifierMechanism.RunningChanged.

using UnityEngine;

namespace ProjectC.World.AirPurifier
{
    [DisallowMultipleComponent]
    public sealed class AirPurifierFlowVfx : MonoBehaviour
    {
        [Header("Ссылки")]
        [SerializeField] private AirPurifierMechanism _mechanism;
        [SerializeField] private ParticleSystem _intakeGas;
        [SerializeField] private ParticleSystem[] _cleanAir = new ParticleSystem[3];

        [Header("Поведение")]
        [Tooltip("Выключать поток, когда механизм остановлен.")]
        [SerializeField] private bool _followRunningState = true;

        public bool HasAllSystems => _mechanism != null && _intakeGas != null &&
                                     _cleanAir != null && _cleanAir.Length == 3;

        public int SystemCount
        {
            get
            {
                int count = _intakeGas != null ? 1 : 0;
                if (_cleanAir == null) return count;
                for (int i = 0; i < _cleanAir.Length; i++)
                    if (_cleanAir[i] != null) count++;
                return count;
            }
        }

        private void Awake()
        {
            ApplyState(IsRunning, instant: true);
        }

        private void OnEnable()
        {
            if (_followRunningState && _mechanism != null)
                _mechanism.RunningChanged += OnRunningChanged;

            ApplyState(IsRunning, instant: false);
        }

        private void OnDisable()
        {
            if (_mechanism != null)
                _mechanism.RunningChanged -= OnRunningChanged;
        }

        private bool IsRunning => !_followRunningState || _mechanism == null || _mechanism.Running;

        private void OnRunningChanged(bool running)
        {
            ApplyState(running, instant: false);
        }

        private void ApplyState(bool running, bool instant)
        {
            ApplyToSystem(_intakeGas, running, instant);
            if (_cleanAir == null) return;
            for (int i = 0; i < _cleanAir.Length; i++)
                ApplyToSystem(_cleanAir[i], running, instant);
        }

        private static void ApplyToSystem(ParticleSystem system, bool running, bool instant)
        {
            if (system == null) return;

            var emission = system.emission;
            emission.enabled = running;

            if (running)
            {
                if (!system.isPlaying) system.Play();
                return;
            }

            if (!system.isPlaying) return;
            system.Stop(true, instant
                ? ParticleSystemStopBehavior.StopEmittingAndClear
                : ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>Сборщик префаба (Editor) назначает ссылки явно.</summary>
        public void Bind(AirPurifierMechanism mechanism, ParticleSystem intakeGas,
                         ParticleSystem[] cleanAir)
        {
            _mechanism = mechanism;
            _intakeGas = intakeGas;
            _cleanAir = cleanAir ?? new ParticleSystem[3];
        }
    }
}
