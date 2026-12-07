// CommTowerLights.cs (T-COMMT10) — сигнальные лампы башни.
// Красный маяк мигает, янтарные огни «дышат», зелёные горят ровно, циановые
// плавно пульсируют. Цвет пишется в MaterialPropertyBlock, поэтому общий
// материал лампы не размножается по инстансам. Дальше visibleDistance
// обновление пропускается.

using UnityEngine;

namespace ProjectC.World.CommTowers
{
    [DisallowMultipleComponent]
    public sealed class CommTowerLights : MonoBehaviour
    {
        private static readonly int GlowId = Shader.PropertyToID("_Glow_Color");
        private static readonly int CoreId = Shader.PropertyToID("_Core_Color");

        [Header("Лампы (привязывает сборщик префаба)")]
        [SerializeField] private Renderer[] _redLamps = new Renderer[0];
        [SerializeField] private Renderer[] _amberLamps = new Renderer[0];
        [SerializeField] private Renderer[] _greenLamps = new Renderer[0];
        [SerializeField] private Renderer[] _cyanLamps = new Renderer[0];

        [Header("Цвета (HDR)")]
        [ColorUsage(true, true)] [SerializeField] private Color _redColor =
            new Color(1.0f, 0.08f, 0.03f, 1f);
        [ColorUsage(true, true)] [SerializeField] private Color _amberColor =
            new Color(1.0f, 0.42f, 0.04f, 1f);
        [ColorUsage(true, true)] [SerializeField] private Color _greenColor =
            new Color(0.10f, 1.0f, 0.25f, 1f);
        [ColorUsage(true, true)] [SerializeField] private Color _cyanColor =
            new Color(0.15f, 0.72f, 1.0f, 1f);

        [Header("Работа")]
        [Min(10f)] [SerializeField] private float _visibleDistance = 1500f;
        [Range(0.02f, 0.5f)] [SerializeField] private float _updateInterval = 0.08f;
        [Range(0f, 20f)] [SerializeField] private float _intensity = 7f;
        [SerializeField] private bool _running = true;

        private MaterialPropertyBlock _block;
        private Camera _camera;
        private float _timer;
        private float _time;
        private bool _near = true;

        public int LampCount => ArrayLength(_redLamps) + ArrayLength(_amberLamps) +
                                ArrayLength(_greenLamps) + ArrayLength(_cyanLamps);

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
        }

        private void Update()
        {
            if (!_running || LampCount == 0) return;
            if (_block == null) _block = new MaterialPropertyBlock();

            _timer -= Time.deltaTime;
            if (_timer > 0f) return;
            _timer = _updateInterval;

            if (!_near && !IsNear()) return;
            _near = IsNear();
            if (!_near) return;

            _time += _updateInterval;
            float red = 0.28f + 0.72f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(_time * 3.6f), 3f);
            float amber = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(_time * 1.4f));
            float green = 0.94f + 0.06f * Mathf.Sin(_time * 0.8f);
            float cyan = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(_time * 2.0f + 1.2f));

            Apply(_redLamps, _redColor, red, 0.7f);
            Apply(_amberLamps, _amberColor, amber, 0.5f);
            Apply(_greenLamps, _greenColor, green, 0.3f);
            Apply(_cyanLamps, _cyanColor, cyan, 0.9f);
        }

        private bool IsNear()
        {
            if (_camera == null || !_camera.isActiveAndEnabled) _camera = Camera.main;
            if (_camera == null) return true;
            float sqr = (_camera.transform.position - transform.position).sqrMagnitude;
            return sqr <= _visibleDistance * _visibleDistance;
        }

        private void Apply(Renderer[] lamps, Color color, float level, float phase)
        {
            if (lamps == null) return;
            float pulse = level * (0.92f + 0.08f * Mathf.Sin(_time * 1.9f + phase));
            Color glow = color * (_intensity * pulse);
            Color core = color * (_intensity * pulse * 0.55f);
            core.a = 1f;
            glow.a = 1f;

            for (int i = 0; i < lamps.Length; i++)
            {
                Renderer renderer = lamps[i];
                if (renderer == null) continue;
                Material material = renderer.sharedMaterial;
                if (material == null || !material.HasProperty(GlowId)) continue;

                renderer.GetPropertyBlock(_block);
                _block.SetColor(GlowId, glow);
                if (material.HasProperty(CoreId)) _block.SetColor(CoreId, core);
                renderer.SetPropertyBlock(_block);
            }
        }

        private static int ArrayLength(Renderer[] items) => items != null ? items.Length : 0;

        /// <summary>Сборщик префаба: привязывает группы ламп по материалам.</summary>
        public void Bind(Renderer[] red, Renderer[] amber, Renderer[] green, Renderer[] cyan)
        {
            _redLamps = red ?? new Renderer[0];
            _amberLamps = amber ?? new Renderer[0];
            _greenLamps = green ?? new Renderer[0];
            _cyanLamps = cyan ?? new Renderer[0];
        }
    }
}
