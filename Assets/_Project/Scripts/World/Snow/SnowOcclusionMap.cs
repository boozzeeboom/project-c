using System.Diagnostics;
using UnityEngine;

namespace ProjectC.World.Snow
{
    /// <summary>
    /// T-SNOW02: высотная карта перекрытий для снега.
    /// Вниз по сетке вокруг камеры бьются редкие raycast'ы, в R16-текстуру
    /// пишется верхняя поверхность. Шейдер сравнивает её с Y пикселя и гасит снег
    /// под крышами, навесами и в помещениях. Строится постепенно, по бюджету мс/кадр.
    /// </summary>
    public sealed class SnowOcclusionMap
    {
        private const float RayTopOffset = 800f;
        private const float RayLength = 1600f;

        private readonly Stopwatch _timer = new Stopwatch();
        private readonly int _excludedLayers;

        private Texture2D _texture;
        private ushort[] _front;
        private ushort[] _back;
        private int _resolution;
        private float _windowSize;
        private float _cellSize;

        private bool _building;
        private int _rowsDone;
        private Vector2 _buildCenter;
        private float _buildTopY;
        private float _buildMinY;

        private Vector2 _center;
        private bool _hasFront;

        public Texture2D Texture => _texture;
        public Vector4 Rect { get; private set; }
        public Vector2 HeightRange { get; private set; }
        public bool HasData => _hasFront;
        public bool IsBuilding => _building;

        public SnowOcclusionMap()
        {
            // Water, UI, атмосфера и зоны не должны считаться крышами.
            _excludedLayers = (1 << 4) | (1 << 5) | (1 << 9) | (1 << 31);
        }

        public void Tick(Vector3 focus, SnowSettings settings, float cameraSpeed)
        {
            if (settings == null || !settings.occlusionEnabled)
            {
                if (_building) _building = false;
                return;
            }

            EnsureResources(settings);
            if (_texture == null) return;

            // На быстром ходу окно перестраивается реже: на скорости важнее не тратить CPU,
            // а перекрытия под кораблём всё равно почти не видны.
            float threshold = Mathf.Max(settings.occlusionMoveThresholdMeters, cameraSpeed * 2f);
            Vector2 focusXZ = new Vector2(focus.x, focus.z);
            bool needBuild = !_hasFront ||
                             (focusXZ - _center).sqrMagnitude > threshold * threshold;

            if (!_building && needBuild)
            {
                _building = true;
                _rowsDone = 0;
                _buildCenter = focusXZ;
                _buildTopY = focus.y + RayTopOffset;
                _buildMinY = _buildTopY - RayLength;
            }

            if (_building)
                BuildStep(settings);
        }

        public void Dispose()
        {
            if (_texture != null)
            {
                Object.Destroy(_texture);
                _texture = null;
            }

            _front = null;
            _back = null;
            _hasFront = false;
            _building = false;
        }

        /// <summary>Сбросить карту: после Floating Origin старые высоты/окно больше не соответствуют миру.</summary>
        public void Invalidate()
        {
            _hasFront = false;
            _building = false;
            _rowsDone = 0;
        }

        private void EnsureResources(SnowSettings settings)
        {
            int resolution = Mathf.Clamp(settings.occlusionResolution, 32, 256);
            if (_texture != null && _resolution == resolution)
            {
                if (!Mathf.Approximately(_windowSize, settings.occlusionWindowMeters))
                    _hasFront = false;
                _windowSize = settings.occlusionWindowMeters;
                _cellSize = _windowSize / _resolution;
                return;
            }

            Dispose();

            _resolution = resolution;
            _windowSize = settings.occlusionWindowMeters;
            _cellSize = _windowSize / _resolution;
            _front = new ushort[_resolution * _resolution];
            _back = new ushort[_resolution * _resolution];

            _texture = new Texture2D(_resolution, _resolution, TextureFormat.R16, false, true)
            {
                name = "ProjectC_SnowOcclusion",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 0,
                hideFlags = HideFlags.HideAndDontSave
            };

            _texture.SetPixelData(_back, 0);
            _texture.Apply(false, false);
        }

        private void BuildStep(SnowSettings settings)
        {
            int mask = ~_excludedLayers;
            float budget = Mathf.Max(0.05f, settings.occlusionRayBudgetMs);

            _timer.Restart();
            while (_rowsDone < _resolution)
            {
                int row = _rowsDone;
                float wz = _buildCenter.y - _windowSize * 0.5f + (row + 0.5f) * _cellSize;

                for (int col = 0; col < _resolution; col++)
                {
                    float wx = _buildCenter.x - _windowSize * 0.5f + (col + 0.5f) * _cellSize;
                    Vector3 origin = new Vector3(wx, _buildTopY, wz);

                    if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, RayLength, mask,
                            QueryTriggerInteraction.Ignore))
                    {
                        bool terrain = hit.collider is TerrainCollider;
                        _back[row * _resolution + col] = terrain && !settings.occlusionIncludeTerrain
                            ? (ushort)0
                            : Encode(hit.point.y);
                    }
                    else
                    {
                        _back[row * _resolution + col] = 0;
                    }
                }

                _rowsDone++;
                if (_timer.Elapsed.TotalMilliseconds >= budget)
                    return;
            }

            FinishBuild();
        }

        private void FinishBuild()
        {
            ushort[] swap = _front;
            _front = _back;
            _back = swap;

            _center = _buildCenter;
            HeightRange = new Vector2(_buildMinY, RayLength);
            _hasFront = true;
            _building = false;
            Rect = new Vector4(
                _center.x - _windowSize * 0.5f,
                _center.y - _windowSize * 0.5f,
                _windowSize,
                1f);

            _texture.SetPixelData(_front, 0);
            _texture.Apply(false, false);
        }

        private ushort Encode(float worldY)
        {
            float t = Mathf.Clamp01((worldY - _buildMinY) / RayLength);
            return (ushort)Mathf.Clamp(Mathf.RoundToInt(t * 65535f), 0, 65535);
        }
    }
}
