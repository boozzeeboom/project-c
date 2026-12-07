// VeilFactorySmokeLod.cs (T-VEIL01) — дешёвый LOD для чёрного дыма завода.
// Дым из труб существует только вблизи: за пределами maxVisibleDistance
// эмиссия и рендер частиц выключаются, при возврате в resumeDistance — снова
// включаются. Позиция считается живьём через TransformPoint, поэтому
// Floating Origin не требует отдельного хука; мировые Vector3 не кэшируются.

using UnityEngine;

namespace ProjectC.World.VeilFactory
{
    [DisallowMultipleComponent]
    public sealed class VeilFactorySmokeLod : MonoBehaviour
    {
        [Header("Дым")]
        [Tooltip("Системы дыма труб, градирен и вентиляционных стояков.")]
        [SerializeField] private ParticleSystem[] _systems;

        [Tooltip("Локальная точка, по которой меряется дистанция (центр дымового облака).")]
        [SerializeField] private Vector3 _localCenter = new Vector3(0f, 44f, 0f);

        [Header("LOD")]
        [Tooltip("Дальше этой дистанции дым не рисуется и не эмитится.")]
        [Min(20f)] [SerializeField] private float _maxVisibleDistance = 900f;

        [Tooltip("Ближе этой дистанции дым включается снова (гистерезис).")]
        [Min(10f)] [SerializeField] private float _resumeDistance = 780f;

        [Tooltip("Интервал проверки дистанции, секунды.")]
        [Min(0.1f)] [SerializeField] private float _checkInterval = 0.5f;

        [Tooltip("Проверять дистанцию. Выключено — дым всегда включён (для отладки).")]
        [SerializeField] private bool _distanceCulling = true;

        private bool _smokeVisible = true;
        private float _timer;

        public int SystemCount => _systems != null ? _systems.Length : 0;
        public bool HasSystems => SystemCount > 0;

        private void OnEnable()
        {
            _smokeVisible = true;
            Apply(true);
            _timer = 0f;
        }

        private void OnDisable()
        {
            Apply(false);
        }

        private void Update()
        {
            if (!_distanceCulling) return;
            _timer += Time.deltaTime;
            if (_timer < _checkInterval) return;
            _timer = 0f;
            CheckDistance();
        }

        private void CheckDistance()
        {
            Transform focus = ResolveFocus();
            if (focus == null) return;

            Vector3 center = transform.TransformPoint(_localCenter);
            float sqr = (center - focus.position).sqrMagnitude;
            float on = _resumeDistance * _resumeDistance;
            float off = _maxVisibleDistance * _maxVisibleDistance;

            bool shouldShow = _smokeVisible ? sqr <= off : sqr < on;
            if (shouldShow == _smokeVisible) return;

            _smokeVisible = shouldShow;
            Apply(shouldShow);
        }

        private void Apply(bool visible)
        {
            if (_systems == null) return;
            for (int i = 0; i < _systems.Length; i++)
            {
                ParticleSystem system = _systems[i];
                if (system == null) continue;

                var emission = system.emission;
                emission.enabled = visible;

                var renderer = system.GetComponent<ParticleSystemRenderer>();
                if (renderer != null) renderer.enabled = visible;

                if (visible)
                    system.Play(true);
                else
                    system.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        /// <summary>
        /// Ближайший к заводу слушатель — это игрок. Camera.main не годится:
        /// в BootstrapScene есть статичная камера в сотнях километров от мира.
        /// </summary>
        private Transform ResolveFocus()
        {
            AudioListener listener = Object.FindAnyObjectByType<AudioListener>();
            if (listener != null) return listener.transform;

            Camera[] cameras = Camera.allCameras;
            Camera best = null;
            float bestSqr = float.MaxValue;
            Vector3 center = transform.TransformPoint(_localCenter);
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera camera = cameras[i];
                if (camera == null || !camera.isActiveAndEnabled || camera.targetTexture != null)
                    continue;
                float sqr = (camera.transform.position - center).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = camera;
                }
            }
            return best != null ? best.transform : null;
        }

        public void Bind(ParticleSystem[] systems, Vector3 localCenter)
        {
            _systems = systems ?? new ParticleSystem[0];
            _localCenter = localCenter;
        }

        /// <summary>
        /// Дальность дыма из конфига мира: завод живёт только внутри 1200 м,
        /// поэтому дым должен быть виден на подходе, а не только в 190 м.
        /// </summary>
        public void SetDistances(float maxVisible, float resume)
        {
            _maxVisibleDistance = Mathf.Max(20f, maxVisible);
            _resumeDistance = Mathf.Clamp(resume, 10f, _maxVisibleDistance - 1f);
        }
    }
}
