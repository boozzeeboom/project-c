using ProjectC.Player;
using Unity.Netcode;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ProjectC.Audio
{
    /// <summary>
    /// Шаги игрока: синхронизированы с реальной постановкой стоп (Humanoid-кости LeftFoot/RightFoot) и играют звук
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
        [SerializeField, Range(0f, 1f)] private float _masterVolume = 0.2f;

        [Tooltip("Случайный разброс громкости, чтобы шаги не звучали одинаково")]
        [SerializeField, Range(0f, 0.5f)] private float _volumeJitter = 0.05f;

        [Tooltip("Случайный разброс питча")]
        [SerializeField, Range(0f, 0.3f)] private float _pitchJitter = 0.03f;

        [Header("Синхронизация со стопами")]
        [Tooltip("Насколько стопа должна подняться над положением покоя, чтобы детектор взвёлся (м). " +
                 "Измерено: ходьба поднимает стопу до ~0.29, бег — до ~0.65 при покое 0.127")]
        [SerializeField] private float _footArmOffset = 0.05f;

        [Tooltip("Высота стопы над положением покоя, на которой засчитывается касание палубы (м)")]
        [SerializeField] private float _footContactOffset = 0.015f;

        [Tooltip("Жёсткий лимит частоты: не чаще одного шага за интервал (0.22 = максимум ~4.5 шага/с)")]
        [SerializeField] private float _minStepInterval = 0.22f;

        [Tooltip("Минимальное значение параметра Speed, при котором персонаж считается идущим")]
        [SerializeField] private float _minAnimatorSpeed = 0.1f;

        [Tooltip("Запасной режим без Humanoid-костей: шаг каждые N метров")]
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
        [SerializeField] private float _landingVolumeScale = 1f;

        [Tooltip("Питч приземления относительно шага")]
        [SerializeField] private float _landingPitchScale = 0.9f;

        [Header("Отладка")]
        [Tooltip("Раз в 2 с писать в консоль фактическую частоту шагов (для настройки)")]
        [SerializeField] private bool _debugLog;

        private AudioSource _source;
        private CharacterController _controller;
        private NetworkBehaviour _network;
        private Animator _animator;
        private bool _hasSpeedParameter;
        private float _animatorReacquireAt;

        private FootstepSurfaceType _currentSurface = FootstepSurfaceType.None;
        private float _nextProbeTime;
        private float _lastStepTime = -10f;

        private Transform _leftFoot;
        private Transform _rightFoot;
        private bool _leftFootArmed;
        private bool _rightFootArmed;
        private float _footRestY = float.NaN;

        private bool _wasGrounded = true;
        private float _airTime;

        private Vector3 _lastPosition;
        private float _distanceSinceStep;

        private int _debugStepCount;
        private int _debugContactCount;
        private float _debugNextLogTime;

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _controller = GetComponent<CharacterController>();
            _network = GetComponent<NetworkBehaviour>();
            _lastPosition = transform.position;
            _debugNextLogTime = Time.unscaledTime + 2f;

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
                _leftFootArmed = false;
                _rightFootArmed = false;
            }
            else
            {
                _airTime = 0f;
                UpdateStepTiming();
            }

            _wasGrounded = grounded;
            _lastPosition = transform.position;

            if (_debugLog && Time.unscaledTime >= _debugNextLogTime)
            {
                if (_debugStepCount > 0)
                    Debug.Log($"[FOOTSTEP] played={_debugStepCount}/2s contacts={_debugContactCount} " +
                              $"surface={_currentSurface} master={_masterVolume:F2} grounded={grounded}");
                _debugStepCount = 0;
                _debugContactCount = 0;
                _debugNextLogTime = Time.unscaledTime + 2f;
            }
        }

        private bool CanPlay()
        {
            if (_controller == null || !_controller.enabled) return false;
            if (_network != null && _network.IsSpawned && !_network.IsOwner) return false;
            return true;
        }

        private void ResetTransientState()
        {
            _wasGrounded = false;
            _airTime = 0f;
            _distanceSinceStep = 0f;
            _lastPosition = transform.position;
            _leftFootArmed = false;
            _rightFootArmed = false;
        }

        private void UpdateStepTiming()
        {
            if (_animator == null)
            {
                UpdateDistanceStep();
                return;
            }

            bool moving;
            if (_hasSpeedParameter)
            {
                moving = _animator.GetFloat(s_speedHash) > _minAnimatorSpeed;
            }
            else
            {
                Vector3 delta = transform.position - _lastPosition;
                delta.y = 0f;
                moving = delta.sqrMagnitude > 0.0000001f;
            }

            if (_leftFoot == null || _rightFoot == null)
            {
                if (moving) UpdateDistanceStep();
                return;
            }

            float leftY = FootLocalY(_leftFoot);
            float rightY = FootLocalY(_rightFoot);

            if (!moving)
            {
                // Положение покоя калибруем по стоящей позе (или по минимальной стопе в движении).
                if (float.IsNaN(_footRestY)) _footRestY = Mathf.Min(leftY, rightY);
                _leftFootArmed = false;
                _rightFootArmed = false;
                return;
            }

            if (float.IsNaN(_footRestY)) _footRestY = Mathf.Min(leftY, rightY);

            float contactY = _footRestY + _footContactOffset;
            float armY = _footRestY + _footArmOffset;
            DetectFootPlant(leftY, ref _leftFootArmed, contactY, armY);
            DetectFootPlant(rightY, ref _rightFootArmed, contactY, armY);
        }

        /// <summary>Шаг засчитывается, когда поднятая стопа входит в зону контакта (касание палубы).</summary>
        private void DetectFootPlant(float footY, ref bool armed, float contactY, float armY)
        {
            if (footY > armY)
            {
                armed = true;
                return;
            }

            if (!armed || footY > contactY) return;

            armed = false;
            _debugContactCount++;
            PlayStep(1f, 1f, enforceCooldown: true);
        }

        private float FootLocalY(Transform foot)
        {
            return transform.InverseTransformPoint(foot.position).y;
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
            _debugStepCount++;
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
            CacheFootBones();
        }

        /// <summary>Кости стоп Humanoid-модели; по ним шаг синхронизируется с реальной постановкой ноги.</summary>
        private void CacheFootBones()
        {
            _leftFoot = null;
            _rightFoot = null;
            _leftFootArmed = false;
            _rightFootArmed = false;
            _footRestY = float.NaN;

            if (_animator == null || !_animator.isHuman) return;
            _leftFoot = _animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            _rightFoot = _animator.GetBoneTransform(HumanBodyBones.RightFoot);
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
