using ProjectC.Equipment;
using ProjectC.Items;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectC.World.VoxelMine
{
    // T-VOX38: тёмная шахта — локальный для шахты override ambient/fog/солнца, SSAO через
    // отдельный mine-рендерер (ProjectC_URP_Renderer_Mine) и персональный свет:
    //   • карманный фонарь — слабый тёплый point у камеры, всегда внутри шахты;
    //   • фонарь-каска — spot от головы по взгляду, если в слоте Head предмет с ItemLightProfile(HeadSpot);
    //   • поясной фонарь — point AOE на поясе, если в Accessory1/2 предмет с ItemLightProfile(BeltAoe).
    // T-VOX31: свет по вокселям — стационарный point у входной камеры и пул point-света
    // у ближайших emissive-руд из VoxelLightMap (Crystal/Antigrav/Gold).
    // Всё включается только пока локальный игрок внутри объёма шахты; на поверхности ничего не меняется.
    public sealed class VoxelMineLighting : MonoBehaviour
    {
        public const string MineRendererName = "ProjectC_URP_Renderer_Mine";

        [Header("Тёмная шахта (ambient / fog / отражения)")]
        [SerializeField] private Color _ambientColor = new Color(0.022f, 0.025f, 0.032f, 1f);
        [SerializeField] private Color _fogColor = new Color(0.010f, 0.012f, 0.016f, 1f);
        [SerializeField] private float _fogDensity = 0.045f;
        [SerializeField] private float _reflectionIntensity = 0.10f;

        [Header("Карманный фонарь (базовый, всегда в шахте)")]
        [SerializeField] private Color _pocketColor = new Color(1f, 0.90f, 0.74f, 1f);
        [SerializeField] private float _pocketIntensity = 0.85f;
        [SerializeField] private float _pocketRange = 6.5f;

        [Header("Фонарь-каска по умолчанию (если у профиля пустые поля)")]
        [SerializeField] private Color _defaultHeadColor = new Color(1f, 0.94f, 0.82f, 1f);
        [SerializeField] private float _defaultHeadIntensity = 6.5f;
        [SerializeField] private float _defaultHeadRange = 22f;
        [SerializeField] private float _defaultHeadSpotAngle = 58f;
        [SerializeField] private float _defaultHeadInnerSpotAngle = 28f;

        [Header("T-VOX31: свет по вокселям (вход + emissive-руды)")]
        [SerializeField] private Color _entranceLightColor = new Color(0.72f, 0.84f, 1f, 1f);
        [SerializeField] private float _entranceLightIntensity = 1.35f;
        [SerializeField] private float _entranceLightRange = 12f;
        [SerializeField] private float _oreLightIntensityScale = 1f;
        [SerializeField] private float _oreLightMaxDistance = 18f;

        private const int OreLightPoolSize = 4;
        private VoxelMineWorldView _worldView;
        private Light _pocketLight;
        private Light _headLight;
        private Light _beltLight;
        private Light _entranceLight;
        private Light[] _oreLights;
        private readonly VoxelLightEmitter[] _selectedEmitters = new VoxelLightEmitter[OreLightPoolSize];
        private readonly float[] _selectedDistancesSq = new float[OreLightPoolSize];
        private int _selectedEmitterCount;
        private int _cachedLightVersion = -1;
        private float _oreLightRefreshAt;
        private Light _sun;
        private bool _inside;
        private bool _overrideActive;
        private bool _sunOverridden;
        private bool _savedSunEnabled;
        private AmbientMode _savedAmbientMode;
        private Color _savedAmbientLight;
        private float _savedAmbientIntensity;
        private bool _savedFog;
        private Color _savedFogColor;
        private float _savedFogDensity;
        private FogMode _savedFogMode;
        private float _savedReflectionIntensity;
        private Camera _rendererCamera;
        private UniversalAdditionalCameraData _switchedCameraData;
        private bool _rendererApplied;
        private int _mineRendererIndex = -2;

        public bool IsInsideMine => _inside;

        public void Init(VoxelMineWorldView worldView)
        {
            _worldView = worldView;
        }

        private void OnDisable()
        {
            RestoreOverrides();
            RestoreRenderer();
            SetLightsActive(false);
            _inside = false;
        }

        private void LateUpdate()
        {
            if (_worldView == null)
            {
                return;
            }

            Transform player = ResolveLocalPlayerTransform();
            bool inside = player != null && _worldView.IsWorldPositionInsideMine(player.position, 2f);

            if (inside != _inside)
            {
                _inside = inside;
                if (inside)
                {
                    SaveOverrides();
                    EnsureLights();
                    Debug.Log("[VoxelMine] T-VOX38: вход в шахту — тёмный свет, SSAO, карманный фонарь включены.", this);
                }
                else
                {
                    RestoreOverrides();
                    RestoreRenderer();
                    SetLightsActive(false);
                    Debug.Log("[VoxelMine] T-VOX38: выход из шахты — свет мира восстановлен.", this);
                }
            }

            if (!inside)
            {
                return;
            }

            ApplyOverrides();
            UpdateCameraRenderer(player);
            UpdateLights(player);
        }

        // === Персональный свет ===

        private void EnsureLights()
        {
            if (_pocketLight == null)
            {
                _pocketLight = CreateLight("VoxelMinePocketLight", LightType.Point, LightShadows.None);
            }

            if (_headLight == null)
            {
                _headLight = CreateLight("VoxelMineHelmetLight", LightType.Spot, LightShadows.Soft);
                _headLight.enabled = false;
            }

            if (_beltLight == null)
            {
                _beltLight = CreateLight("VoxelMineBeltLight", LightType.Point, LightShadows.None);
                _beltLight.enabled = false;
            }

            if (_entranceLight == null)
            {
                _entranceLight = CreateLight("VoxelMineEntranceLight", LightType.Point, LightShadows.None);
                _entranceLight.enabled = false;
            }

            if (_oreLights == null)
            {
                _oreLights = new Light[OreLightPoolSize];
                for (int i = 0; i < _oreLights.Length; i++)
                {
                    _oreLights[i] = CreateLight("VoxelMineOreLight_" + i, LightType.Point, LightShadows.None);
                    _oreLights[i].enabled = false;
                }
            }
        }

        private Light CreateLight(string lightName, LightType type, LightShadows shadows)
        {
            GameObject go = new GameObject(lightName);
            go.transform.SetParent(transform, false);
            Light light = go.AddComponent<Light>();
            light.type = type;
            light.shadows = shadows;
            light.renderMode = LightRenderMode.ForcePixel;
            light.intensity = 0f;
            light.enabled = false;
            return light;
        }

        private void SetLightsActive(bool active)
        {
            if (_pocketLight != null) _pocketLight.enabled = active;
            if (_headLight != null) _headLight.enabled = false;
            if (_beltLight != null) _beltLight.enabled = false;
            if (_entranceLight != null) _entranceLight.enabled = false;
            if (_oreLights != null)
            {
                for (int i = 0; i < _oreLights.Length; i++)
                {
                    if (_oreLights[i] != null) _oreLights[i].enabled = false;
                }
            }
            _selectedEmitterCount = 0;
            _cachedLightVersion = -1;
        }

        private void UpdateLights(Transform player)
        {
            Camera cam = _rendererCamera != null ? _rendererCamera : ResolveAimCamera(player);
            Vector3 camPos = cam != null ? cam.transform.position : player.position + Vector3.up * 1.6f;
            Vector3 camForward = cam != null ? cam.transform.forward : player.forward;

            // Карманный фонарь: слабая тёплая сфера у камеры, чтобы в шахте можно было ориентироваться без снаряжения.
            _pocketLight.transform.position = camPos;
            _pocketLight.color = _pocketColor;
            _pocketLight.intensity = _pocketIntensity;
            _pocketLight.range = _pocketRange;
            _pocketLight.enabled = true;

            ItemLightProfile headProfile = null;
            ItemLightProfile beltProfile = null;
            EquipmentClientState eq = EquipmentClientState.Instance;
            if (eq != null && eq.CurrentSnapshot.HasValue)
            {
                EquipmentData equip = eq.CurrentSnapshot.Value.equip;
                headProfile = GetEquippedProfile(equip, EquipSlot.Head, ItemLightKind.HeadSpot);
                beltProfile = GetEquippedProfile(equip, EquipSlot.Accessory1, ItemLightKind.BeltAoe);
                if (beltProfile == null)
                {
                    beltProfile = GetEquippedProfile(equip, EquipSlot.Accessory2, ItemLightKind.BeltAoe);
                }
            }

            // Фонарь-каска: луч от головы вдоль взгляда камеры.
            bool hasHead = headProfile != null;
            _headLight.enabled = hasHead;
            if (hasHead)
            {
                Vector3 headPos = player.position + Vector3.up * 1.55f + camForward * 0.25f;
                _headLight.transform.position = headPos;
                _headLight.transform.rotation = Quaternion.LookRotation(camForward, Vector3.up);
                _headLight.color = headProfile.color;
                _headLight.intensity = headProfile.intensity > 0f ? headProfile.intensity : _defaultHeadIntensity;
                _headLight.range = headProfile.range > 0.1f ? headProfile.range : _defaultHeadRange;
                _headLight.spotAngle = headProfile.spotAngle > 1f ? headProfile.spotAngle : _defaultHeadSpotAngle;
                _headLight.innerSpotAngle = headProfile.innerSpotAngle > 0f ? headProfile.innerSpotAngle : _defaultHeadInnerSpotAngle;
                _headLight.shadows = headProfile.castShadows ? LightShadows.Soft : LightShadows.None;
            }

            // Поясной фонарь: AOE-свет вокруг пояса.
            bool hasBelt = beltProfile != null;
            _beltLight.enabled = hasBelt;
            if (hasBelt)
            {
                _beltLight.transform.position = player.position + Vector3.up * 0.95f;
                _beltLight.color = beltProfile.color;
                _beltLight.intensity = beltProfile.intensity;
                _beltLight.range = beltProfile.range;
                _beltLight.shadows = beltProfile.castShadows ? LightShadows.Soft : LightShadows.None;
            }

            UpdateVoxelLights(player);
        }

        // === T-VOX31: свет по вокселям (вход + emissive-руды) ===

        private void UpdateVoxelLights(Transform player)
        {
            if (_entranceLight != null)
            {
                _entranceLight.transform.position = _worldView.EntranceWorldPosition;
                _entranceLight.color = _entranceLightColor;
                _entranceLight.intensity = _entranceLightIntensity;
                _entranceLight.range = _entranceLightRange;
                _entranceLight.enabled = true;
            }

            if (_oreLights == null)
            {
                return;
            }

            VoxelLightMap map = _worldView.LightMap;
            if (map != null && (map.Version != _cachedLightVersion || Time.unscaledTime >= _oreLightRefreshAt))
            {
                _cachedLightVersion = map.Version;
                _oreLightRefreshAt = Time.unscaledTime + 0.1f;
                SelectNearestEmitters(map, player.position);
            }

            for (int i = 0; i < _oreLights.Length; i++)
            {
                Light light = _oreLights[i];
                if (light == null)
                {
                    continue;
                }

                if (i >= _selectedEmitterCount)
                {
                    light.enabled = false;
                    continue;
                }

                VoxelLightEmitter emitter = _selectedEmitters[i];
                GetOreLightStyle(emitter.Block, out Color color, out float intensity, out float range);
                light.transform.position = _worldView.transform.TransformPoint(
                    new Vector3(emitter.X + 0.5f, emitter.Y + 0.5f, emitter.Z + 0.5f));
                light.color = color;
                light.intensity = intensity * _oreLightIntensityScale;
                light.range = range;
                light.enabled = true;
            }
        }

        private void SelectNearestEmitters(VoxelLightMap map, Vector3 origin)
        {
            _selectedEmitterCount = 0;
            float maxDistanceSq = _oreLightMaxDistance * _oreLightMaxDistance;
            var emitters = map.Emitters;
            for (int i = 0; i < emitters.Count; i++)
            {
                VoxelLightEmitter emitter = emitters[i];
                Vector3 world = _worldView.transform.TransformPoint(
                    new Vector3(emitter.X + 0.5f, emitter.Y + 0.5f, emitter.Z + 0.5f));
                float d2 = (world - origin).sqrMagnitude;
                if (d2 > maxDistanceSq)
                {
                    continue;
                }

                int insertAt;
                if (_selectedEmitterCount < OreLightPoolSize)
                {
                    insertAt = _selectedEmitterCount;
                    _selectedEmitterCount++;
                }
                else
                {
                    if (d2 >= _selectedDistancesSq[OreLightPoolSize - 1])
                    {
                        continue;
                    }

                    insertAt = OreLightPoolSize - 1;
                }

                while (insertAt > 0 && _selectedDistancesSq[insertAt - 1] > d2)
                {
                    _selectedDistancesSq[insertAt] = _selectedDistancesSq[insertAt - 1];
                    _selectedEmitters[insertAt] = _selectedEmitters[insertAt - 1];
                    insertAt--;
                }

                _selectedDistancesSq[insertAt] = d2;
                _selectedEmitters[insertAt] = emitter;
            }
        }

        private static void GetOreLightStyle(VoxelBlockId block, out Color color, out float intensity, out float range)
        {
            switch (block)
            {
                case VoxelBlockId.CrystalOre:
                    color = new Color(0.35f, 0.85f, 1f, 1f);
                    intensity = 2.3f;
                    range = 6.5f;
                    break;
                case VoxelBlockId.AntigravOre:
                    color = new Color(0.30f, 0.70f, 1f, 1f);
                    intensity = 2.6f;
                    range = 7.5f;
                    break;
                case VoxelBlockId.GoldOre:
                    color = new Color(1f, 0.78f, 0.35f, 1f);
                    intensity = 1.35f;
                    range = 5f;
                    break;
                default:
                    color = Color.white;
                    intensity = 0f;
                    range = 4f;
                    break;
            }
        }

        private static ItemLightProfile GetEquippedProfile(EquipmentData equip, EquipSlot slot, ItemLightKind kind)
        {
            if (equip.slotOccupied == null || equip.slotItemIds == null)
            {
                return null;
            }

            if (!equip.TryGetItemId(slot, out int itemId) || itemId <= 0)
            {
                return null;
            }

            InventoryWorld inv = InventoryWorld.Instance;
            if (inv == null)
            {
                return null;
            }

            ItemData data = inv.GetItemDefinition(itemId);
            if (data == null || data.lightProfile == null)
            {
                return null;
            }

            return data.lightProfile.kind == kind ? data.lightProfile : null;
        }

        // === Ambient / fog / солнце ===

        private void SaveOverrides()
        {
            _savedAmbientMode = RenderSettings.ambientMode;
            _savedAmbientLight = RenderSettings.ambientLight;
            _savedAmbientIntensity = RenderSettings.ambientIntensity;
            _savedFog = RenderSettings.fog;
            _savedFogColor = RenderSettings.fogColor;
            _savedFogDensity = RenderSettings.fogDensity;
            _savedFogMode = RenderSettings.fogMode;
            _savedReflectionIntensity = RenderSettings.reflectionIntensity;
            _sun = ResolveSun();
            _sunOverridden = false;
            if (_sun != null)
            {
                _savedSunEnabled = _sun.enabled;
                _sunOverridden = true;
            }
            _overrideActive = true;
        }

        private void ApplyOverrides()
        {
            if (!_overrideActive)
            {
                return;
            }

            // Пишем в LateUpdate — после DayNightController.Update, иначе он перезапишет ambient/fog.
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = _ambientColor;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = _fogColor;
            RenderSettings.fogDensity = _fogDensity;
            RenderSettings.reflectionIntensity = _reflectionIntensity;

            if (_sun == null)
            {
                _sun = ResolveSun();
                if (_sun != null)
                {
                    _savedSunEnabled = _sun.enabled;
                    _sunOverridden = true;
                }
            }

            if (_sun != null)
            {
                _sun.enabled = false;
            }
        }

        private void RestoreOverrides()
        {
            if (!_overrideActive)
            {
                return;
            }

            _overrideActive = false;
            RenderSettings.ambientMode = _savedAmbientMode;
            RenderSettings.ambientLight = _savedAmbientLight;
            RenderSettings.ambientIntensity = _savedAmbientIntensity;
            RenderSettings.fog = _savedFog;
            RenderSettings.fogColor = _savedFogColor;
            RenderSettings.fogDensity = _savedFogDensity;
            RenderSettings.fogMode = _savedFogMode;
            RenderSettings.reflectionIntensity = _savedReflectionIntensity;

            if (_sunOverridden && _sun != null)
            {
                _sun.enabled = _savedSunEnabled;
            }

            _sunOverridden = false;
        }

        private static Light ResolveSun()
        {
            Light sun = RenderSettings.sun;
            if (sun == null && ProjectC.Core.DayNightController.Instance != null)
            {
                sun = ProjectC.Core.DayNightController.Instance.sunLight;
            }
            return sun;
        }

        // === SSAO через mine-рендерер (только камера игрока в шахте) ===

        private void UpdateCameraRenderer(Transform player)
        {
            Camera cam = ResolveAimCamera(player);
            if (cam != _rendererCamera)
            {
                if (_switchedCameraData != null)
                {
                    _switchedCameraData.SetRenderer(0);
                }
                _switchedCameraData = null;
                _rendererCamera = cam;
                _rendererApplied = false;
            }

            if (cam == null)
            {
                return;
            }

            int index = FindMineRendererIndex();
            if (index < 0)
            {
                return;
            }

            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            if (data == null)
            {
                return;
            }

            if (_switchedCameraData != data)
            {
                if (_switchedCameraData != null)
                {
                    _switchedCameraData.SetRenderer(0);
                }
                _switchedCameraData = data;
                _rendererApplied = false;
            }

            if (!_rendererApplied)
            {
                data.SetRenderer(index);
                _rendererApplied = true;
            }
        }

        private void RestoreRenderer()
        {
            if (_switchedCameraData != null)
            {
                _switchedCameraData.SetRenderer(0);
            }
            _switchedCameraData = null;
            _rendererCamera = null;
            _rendererApplied = false;
        }

        private int FindMineRendererIndex()
        {
            if (_mineRendererIndex != -2)
            {
                return _mineRendererIndex;
            }

            _mineRendererIndex = -1;
            UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null)
            {
                return _mineRendererIndex;
            }

            var renderers = urp.rendererDataList;
            for (int i = 0; i < renderers.Length; i++)
            {
                ScriptableRendererData rd = renderers[i];
                if (rd != null && rd.name == MineRendererName)
                {
                    _mineRendererIndex = i;
                    break;
                }
            }
            return _mineRendererIndex;
        }

        // === Резолв локального игрока и камеры ===

        private static Transform ResolveLocalPlayerTransform()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.LocalClient == null || nm.LocalClient.PlayerObject == null)
            {
                return null;
            }
            return nm.LocalClient.PlayerObject.transform;
        }

        private static Camera ResolveAimCamera(Transform player)
        {
            if (player != null)
            {
                ProjectC.Player.NetworkPlayer np = player.GetComponent<ProjectC.Player.NetworkPlayer>();
                if (np != null && np.DiagnosticCamera != null && np.DiagnosticCamera.CameraComponent != null)
                {
                    return np.DiagnosticCamera.CameraComponent;
                }
            }
            return Camera.main;
        }
    }
}
