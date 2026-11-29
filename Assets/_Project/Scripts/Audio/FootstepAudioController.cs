using ProjectC.Player;
using Unity.Netcode;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ProjectC.Audio
{
    /// <summary>
    /// Шаги игрока: синхронизированы с фазами анимации ходьбы/бега и играют звук
    /// только для той поверхности, на которой стоит персонаж.
    /// Металл определяется по ShipController в предках коллайдера, по имени материала
    /// или по FootstepSurfaceMarker. Остальные поверхности добавляются в FootstepSoundBank.
    /// Звук проигрывает только владелец — чужие шаги в сеть пока не отправляются.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    [RequireComponent(typeof(CharacterController))]
    public class FootstepAudioController : MonoBehaviour
    {
        private static readonly int s_speedHash = Animator.StringToHash("Speed");

        [Header("Звук")]
        [Tooltip("Банк шагов по поверхностям")]
        [SerializeField] private FootstepSoundBank _bank;

        [Tooltip("Общая громкость шагов (умножается на громкость поверхности)")]
        [SerializeField, Range(0f, 1f)] private float _masterVolume = 0.8f;

        [Tooltip("Случайный разброс громкости, чтобы шаги не звучали одинаково")]
        [SerializeField, Range(0f, 0.5f)] private float _volumeJitter = 0.1f;

        [Tooltip("Случайный разброс питча")]
        [SerializeField, Range(0f, 0.3f)] private float _pitchJitter = 0.05f;

        [Header("Синхронизация с анимацией")]
        [Tooltip("Фазы постановки стопы в цикле ходьбы (x = левая, y = правая). " +
                 "Измерено по HumanM@Walk01_Forward: 0.03 / 0.485")]
        [SerializeField] private Vector2 _walkStepPhases = new Vector2(0.03f, 0.485f);

        [Tooltip("Фазы постановки стопы в цикле бега (x = левая, y = правая). " +
                 "Измерено по HumanM@Sprint01_Forward: 0.11 / 0.605")]
        [SerializeField] private Vector2 _sprintStepPhases = new Vector2(0.11f, 0.605f);

        [Tooltip("Speed, выше которого используется набор фаз бега")]
        [SerializeField] private float _runSpeedThreshold = 8f;

        [Tooltip("Минимальный интервал между шагами (с)")]
        [SerializeField] private float _minStepInterval = 0.16f;

        [Tooltip("Минимальное значение параметра Speed, при котором персонаж считается идущим")]
        [SerializeField] private float _minAnimatorSpeed = 0.1f;

        [Tooltip("Запасной режим без аниматора: шаг каждые N метров")]
        [SerializeField] private float _fallbackStepDistance = 1.8f;

        [Header("Поверхность")]
        [Tooltip("Слои, по которым ищем землю под ногами")]
        [SerializeField] private LayerMask _groundMask = ~0;

        [Tooltip("Дополнительная дальность луча ниже подошвы контроллера (м)")]
        [SerializeField] private float _probeExtraDistance = 0.45f;

        [Tooltip("Как часто перепроверять поверхность (с)")]
        [SerializeField] private float _groundProbeInterval = 0.2f;

        [Tooltip("Имена материалов, которые считаются металлом")]
        [SerializeField] private string[] _metalMaterialKeywords =
        {
            "metal", "steel", "iron", "bronze", "brass", "plate", "hull", "rivet",
        };

        [Header("Приземление")]
        [SerializeField] private bool _landingEnabled = true;

        [Tooltip("Минимальное время в воздухе, после которого приземление звучит (с)")]
        [SerializeField] private float _landingMinAirTime = 0.15f;

        [Tooltip("Громкость приземления относительно шага")]
        [SerializeField] private float _landingVolumeScale = 1.25f;

        [Tooltip("Питч приземления относительно шага")]
        [SerializeField] private float _landingPitchScale = 0.9f;

        private AudioSource _source;
        private CharacterController _controller;
        private NetworkBehaviour _network;
        private Animator _animator;
        private bool _hasSpeedParameter;
        private float _animatorReacquireAt;

        private FootstepSurfaceType _currentSurface = FootstepSurfaceType.None;
        private float _nextProbeTime;
        private float _lastStepTime = -10f;

        private float _previousNormalizedTime = -1f;
        private int _lastStateHash;

        private bool _wasGrounded = true;
        private float _airTime;

        private Vector3 _lastPosition;
        private float _distanceSinceStep;

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _controller = GetComponent<CharacterController>();
            _network = GetComponent<NetworkBehaviour>();
            _lastPosition = transform.position;

            if (_source != null)
            {
                _source.playOnAwake = false;
                _source.loop = false;
                _source.dopplerLevel = 0f;
            }
        }

        private void Update()
        {
            if (!CanPlay())
            {
                ResetTransientState();
                return;
            }

            EnsureAnimator();

            float dt = Time.deltaTime;
            bool grounded = _controller.isGrounded;
            bool justLanded = grounded && !_wasGrounded;

            if (justLanded)
            {
                _currentSurface = ProbeSurface();
                _nextProbeTime = Time.unscaledTime + _groundProbeInterval;
                if (_landingEnabled && _airTime >= _landingMinAirTime)
                    PlayStep(_landingVolumeScale, _landingPitchScale, enforceCooldown: false);
            }
            else if (Time.unscaledTime >= _nextProbeTime)
            {
                _currentSurface = ProbeSurface();
                _nextProbeTime = Time.unscaledTime + _groundProbeInterval;
            }

            if (!grounded)
            {
                _airTime += dt;
                _previousNormalizedTime = -1f;
                _lastStateHash = 0;
            }
            else
            {
                _airTime = 0f;
                UpdateStepTiming();
            }

            _wasGrounded = grounded;
            _lastPosition = transform.position;
        }

        private bool CanPlay()
        {
            if (_controller == null || !_controller.enabled) return false;
            if (_network != null && _network.IsSpawned && !_network.IsOwner) return false;
            return true;
        }

        private void ResetTransientState()
        {
            _previousNormalizedTime = -1f;
            _lastStateHash = 0;
            _wasGrounded = false;
            _airTime = 0f;
            _distanceSinceStep = 0f;
            _lastPosition = transform.position;
        }

        private void UpdateStepTiming()
        {
            if (_animator == null || !_hasSpeedParameter)
            {
                UpdateDistanceStep();
                return;
            }

            float speed = _animator.GetFloat(s_speedHash);
            if (speed <= _minAnimatorSpeed)
            {
                _previousNormalizedTime = -1f;
                _lastStateHash = 0;
                return;
            }

            AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
            float normalizedTime = state.normalizedTime;
            Vector2 stepPhases = speed > _runSpeedThreshold ? _sprintStepPhases : _walkStepPhases;

            if (state.shortNameHash != _lastStateHash)
            {
                _lastStateHash = state.shortNameHash;
                _previousNormalizedTime = normalizedTime;
                return;
            }

            if (_previousNormalizedTime >= 0f &&
                (CrossedPhase(_previousNormalizedTime, normalizedTime, stepPhases.x) ||
                 CrossedPhase(_previousNormalizedTime, normalizedTime, stepPhases.y)))
            {
                PlayStep(1f, 1f, enforceCooldown: true);
            }

            _previousNormalizedTime = normalizedTime;
        }

        private void UpdateDistanceStep()
        {
            Vector3 delta = transform.position - _lastPosition;
            delta.y = 0f;
            float moved = delta.magnitude;
            if (moved <= 0.0001f) return;

            _distanceSinceStep += moved;
            if (_distanceSinceStep < _fallbackStepDistance) return;

            _distanceSinceStep = 0f;
            PlayStep(1f, 1f, enforceCooldown: true);
        }

        /// <summary>Пересечение фазы с учётом перехода normalizedTime через 1 → 0.</summary>
        private static bool CrossedPhase(float from, float to, float phase)
        {
            if (to < from) return phase > from || phase <= to;
            return from < phase && phase <= to;
        }

        private void PlayStep(float volumeScale, float pitchScale, bool enforceCooldown)
        {
            if (_bank == null || _currentSurface == FootstepSurfaceType.None) return;

            var entry = _bank.GetEntry(_currentSurface);
            if (entry == null) return;

            if (enforceCooldown && Time.time - _lastStepTime < _minStepInterval) return;

            AudioClip clip = _bank.PickClip(_currentSurface);
            if (clip == null) return;

            float volume = _masterVolume * entry.Volume * volumeScale *
                           Random.Range(1f - _volumeJitter, 1f + _volumeJitter);
            volume = Mathf.Clamp01(volume);
            if (volume <= 0.001f) return;

            _source.pitch = Mathf.Clamp(
                entry.Pitch * pitchScale * Random.Range(1f - _pitchJitter, 1f + _pitchJitter),
                0.5f, 2f);
            _source.PlayOneShot(clip, volume);
            _lastStepTime = Time.time;
        }

        private FootstepSurfaceType ProbeSurface()
        {
            float height = _controller.height > 0.01f ? _controller.height : 1.8f;
            Vector3 origin = transform.position + Vector3.up * (height * 0.5f - 0.05f);
            float distance = height * 0.5f + _probeExtraDistance;

            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, distance, _groundMask,
                    QueryTriggerInteraction.Ignore))
                return FootstepSurfaceType.None;

            var marker = hit.collider.GetComponentInParent<FootstepSurfaceMarker>();
            if (marker != null) return marker.Surface;

            if (IsMetalVehicleDeck(hit)) return FootstepSurfaceType.Metal;

            var physicsMaterial = hit.collider.sharedMaterial;
            if (physicsMaterial != null && MatchesKeyword(physicsMaterial.name))
                return FootstepSurfaceType.Metal;

            var renderer = hit.collider.GetComponentInParent<Renderer>();
            if (renderer != null)
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] != null && MatchesKeyword(materials[i].name))
                        return FootstepSurfaceType.Metal;
                }
            }

            return FootstepSurfaceType.None;
        }

        /// <summary>Палуба корабля (ShipController) или кабинки парома (ParomTrolley) — металл.</summary>
        private static bool IsMetalVehicleDeck(RaycastHit hit)
        {
            if (hit.collider.GetComponentInParent<ShipController>() != null) return true;
            if (hit.collider.GetComponentInParent<ProjectC.World.Parom.ParomTrolley>() != null) return true;

            Rigidbody body = hit.rigidbody != null ? hit.rigidbody : hit.collider.attachedRigidbody;
            if (body == null) return false;
            return body.GetComponent<ShipController>() != null ||
                   body.GetComponent<ProjectC.World.Parom.ParomTrolley>() != null;
        }

        private bool MatchesKeyword(string materialName)
        {
            if (string.IsNullOrEmpty(materialName) || _metalMaterialKeywords == null) return false;

            for (int i = 0; i < _metalMaterialKeywords.Length; i++)
            {
                string keyword = _metalMaterialKeywords[i];
                if (!string.IsNullOrEmpty(keyword) &&
                    materialName.IndexOf(keyword, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private void EnsureAnimator()
        {
            bool animatorValid = _animator != null && _animator.isActiveAndEnabled;
            if (animatorValid || Time.unscaledTime < _animatorReacquireAt) return;

            _animator = FindAnimatorWithController();
            _animatorReacquireAt = Time.unscaledTime + 0.5f;
            _hasSpeedParameter = HasSpeedParameter(_animator);
        }

        private Animator FindAnimatorWithController()
        {
            var animators = GetComponentsInChildren<Animator>(true);
            Animator fallback = null;
            for (int i = 0; i < animators.Length; i++)
            {
                var candidate = animators[i];
                if (candidate == null) continue;
                if (fallback == null) fallback = candidate;
                if (candidate.runtimeAnimatorController != null) return candidate;
            }
            return fallback;
        }

        private static bool HasSpeedParameter(Animator animator)
        {
            if (animator == null) return false;
            var parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].type == AnimatorControllerParameterType.Float &&
                    parameters[i].nameHash == s_speedHash)
                    return true;
            }
            return false;
        }
    }
}
