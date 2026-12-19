using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectC.PhotoMode
{
    /// <summary>
    /// T-PHOTO01: рантайм-Volume фоторежима (global, priority 600).
    ///
    /// Контракт с существующим пост-стеком:
    /// - Ассеты и чужие VolumeProfile не мутируются: создаётся изолированный VolumeProfile
    ///   и уничтожается на выходе из фоторежима.
    /// - DayNight/температура живут в ColorAdjustments (priority 100/200). URP смешивает
    ///   параметры по overrideState: наш ColorAdjustments перекрывает ТОЛЬКО те параметры,
    ///   которые реально крутит пользователь (postExposure/contrast/saturation), и пишет
    ///   туда базовое значение активных чужих Volume + поправку фоторежима. colorFilter и
    ///   hueShift остаются с overrideState=false и продолжают идти из DayNight/температуры.
    ///   При нулевой поправке overrideState тоже false — картинка на входе 1:1 как в игре.
    /// - DepthOfField фоторежима перекрывает FocusVolume (GazeAutofocus/FarFocus, priority 300):
    ///   Bokeh с ручными focusDistance/aperture или Off (полностью отключить DoF).
    /// - EdgeDetection/облака/скибокс не трогаем.
    /// </summary>
    internal sealed class PhotoModePostFX
    {
        public const int VolumePriority = 600;

        private const float ParamEpsilon = 0.0001f;
        private const float PhotoFocalLength = 65f;
        private const int PhotoBladeCount = 6;
        private const float PhotoBladeCurvature = 0.65f;

        private GameObject _volumeGo;
        private Volume _volume;
        private VolumeProfile _profile;
        private ColorAdjustments _color;
        private WhiteBalance _whiteBalance;
        private DepthOfField _dof;

        // Базовые Volume сцены в порядке URP (по возрастанию priority), без нашего Volume.
        private readonly List<Volume> _baselineVolumes = new List<Volume>(8);

        public bool IsCreated => _volume != null && _profile != null;

        public void Create(Camera camera)
        {
            if (IsCreated) return;

            _volumeGo = new GameObject("PhotoModeVolume [runtime]");
            _volume = _volumeGo.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = VolumePriority;
            _volume.weight = 1f;

            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "PhotoModeRuntimeProfile";
            _profile.hideFlags = HideFlags.HideAndDontSave;

            _color = _profile.Add<ColorAdjustments>(true);
            // colorFilter/hueShift принадлежат DayNight и температуре — не перекрываем.
            _color.colorFilter.overrideState = false;
            _color.hueShift.overrideState = false;
            _color.postExposure.overrideState = false;
            _color.contrast.overrideState = false;
            _color.saturation.overrideState = false;

            _whiteBalance = _profile.Add<WhiteBalance>(true);
            _whiteBalance.temperature.overrideState = false;
            _whiteBalance.tint.overrideState = false;

            _dof = _profile.Add<DepthOfField>(true);
            _dof.mode.Override(DepthOfFieldMode.Off);

            _volume.profile = _profile;

            RefreshBaselineVolumes(camera);
        }

        /// <summary>
        /// Пересобрать список чужих Volume. Вызывается один раз на входе в фоторежим:
        /// за время сессии фоторежима состав Volume сцены не меняется.
        /// </summary>
        private void RefreshBaselineVolumes(Camera camera)
        {
            _baselineVolumes.Clear();

            LayerMask mask = ~0;
            if (camera != null && camera.TryGetComponent(out UniversalAdditionalCameraData cameraData))
                mask = cameraData.volumeLayerMask;

            Volume[] volumes = null;
            if (VolumeManager.instance != null && VolumeManager.instance.isInitialized)
                volumes = VolumeManager.instance.GetVolumes(mask);

            if (volumes == null || volumes.Length == 0)
                volumes = Object.FindObjectsByType<Volume>(FindObjectsInactive.Exclude);

            if (volumes == null) return;

            for (int i = 0; i < volumes.Length; i++)
            {
                Volume v = volumes[i];
                if (v == null || v == _volume) continue;
                if (!v.enabled || !v.isGlobal) continue;
                if (!v.HasInstantiatedProfile() && v.sharedProfile == null) continue;
                InsertSortedByPriority(_baselineVolumes, v);
            }
        }

        private static void InsertSortedByPriority(List<Volume> list, Volume volume)
        {
            int index = list.Count;
            while (index > 0 && list[index - 1].priority > volume.priority)
            {
                if (index < list.Count) list[index] = list[index - 1];
                else list.Add(list[index - 1]);
                index--;
            }

            if (index < list.Count) list[index] = volume;
            else list.Add(volume);
        }

        /// <summary>
        /// Применить настройки фоторежима. Вызывается каждый кадр из LateUpdate контроллера
        /// после установки позы камеры (до рендера).
        /// </summary>
        public void Apply(
            bool dofEnabled,
            float focusDistance,
            float aperture,
            float exposureEv,
            float contrast,
            float saturation,
            float temperature,
            float tint)
        {
            if (!IsCreated) return;

            bool useExposure = Mathf.Abs(exposureEv) > ParamEpsilon;
            bool useContrast = Mathf.Abs(contrast) > ParamEpsilon;
            bool useSaturation = Mathf.Abs(saturation) > ParamEpsilon;

            if (useExposure || useContrast || useSaturation)
            {
                ReadColorBaseline(out float baseExposure, out float baseContrast, out float baseSaturation);

                if (useExposure)
                    _color.postExposure.Override(Mathf.Clamp(baseExposure + exposureEv, -5f, 5f));
                else
                    _color.postExposure.overrideState = false;

                if (useContrast)
                    _color.contrast.Override(Mathf.Clamp(baseContrast + contrast, -100f, 100f));
                else
                    _color.contrast.overrideState = false;

                if (useSaturation)
                    _color.saturation.Override(Mathf.Clamp(baseSaturation + saturation, -100f, 100f));
                else
                    _color.saturation.overrideState = false;
            }
            else
            {
                _color.postExposure.overrideState = false;
                _color.contrast.overrideState = false;
                _color.saturation.overrideState = false;
            }

            bool useTemperature = Mathf.Abs(temperature) > ParamEpsilon;
            bool useTint = Mathf.Abs(tint) > ParamEpsilon;
            if (useTemperature)
                _whiteBalance.temperature.Override(Mathf.Clamp(temperature, -100f, 100f));
            else
                _whiteBalance.temperature.overrideState = false;

            if (useTint)
                _whiteBalance.tint.Override(Mathf.Clamp(tint, -100f, 100f));
            else
                _whiteBalance.tint.overrideState = false;

            if (dofEnabled)
            {
                _dof.mode.Override(DepthOfFieldMode.Bokeh);
                _dof.focusDistance.Override(Mathf.Clamp(focusDistance, 0.1f, 1000f));
                _dof.aperture.Override(Mathf.Clamp(aperture, 1f, 32f));
                _dof.focalLength.Override(PhotoFocalLength);
                _dof.bladeCount.Override(PhotoBladeCount);
                _dof.bladeCurvature.Override(PhotoBladeCurvature);
                _dof.highQualitySampling.Override(false);
            }
            else
            {
                _dof.mode.Override(DepthOfFieldMode.Off);
            }
        }

        /// <summary>
        /// Текущее итоговое значение ColorAdjustments без нашего Volume: повторяем
        /// порядок URP (Volume по возрастанию priority, Interp = from + (to - from) * weight).
        /// Нужно только когда пользователь реально меняет экспозицию/контраст/насыщенность.
        /// </summary>
        private void ReadColorBaseline(out float exposure, out float contrast, out float saturation)
        {
            exposure = 0f;
            contrast = 0f;
            saturation = 0f;

            for (int i = 0; i < _baselineVolumes.Count; i++)
            {
                Volume volume = _baselineVolumes[i];
                if (volume == null || !volume.enabled || volume.weight <= 0f) continue;

                VolumeProfile profile = volume.HasInstantiatedProfile() ? volume.profile : volume.sharedProfile;
                if (profile == null) continue;
                if (!profile.TryGet(out ColorAdjustments adjustments) || !adjustments.active) continue;

                float weight = Mathf.Clamp01(volume.weight);
                if (adjustments.postExposure.overrideState)
                    exposure = Mathf.Lerp(exposure, adjustments.postExposure.value, weight);
                if (adjustments.contrast.overrideState)
                    contrast = Mathf.Lerp(contrast, adjustments.contrast.value, weight);
                if (adjustments.saturation.overrideState)
                    saturation = Mathf.Lerp(saturation, adjustments.saturation.value, weight);
            }
        }

        public void Dispose()
        {
            if (_volume != null)
            {
                _volume.enabled = false;
                _volume.weight = 0f;
                _volume.profile = null;
            }

            if (_volumeGo != null)
            {
                Object.Destroy(_volumeGo);
                _volumeGo = null;
            }

            if (_profile != null)
            {
                for (int i = _profile.components.Count - 1; i >= 0; i--)
                {
                    if (_profile.components[i] != null)
                        Object.Destroy(_profile.components[i]);
                }
                Object.Destroy(_profile);
                _profile = null;
            }

            _volume = null;
            _color = null;
            _whiteBalance = null;
            _dof = null;
            _baselineVolumes.Clear();
        }
    }
}
