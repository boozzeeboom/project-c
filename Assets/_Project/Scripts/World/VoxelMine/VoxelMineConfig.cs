using UnityEngine;

namespace ProjectC.World.VoxelMine
{
    // Конфиг мира шахты (T-VOX02, план v2 §5). Dormant по умолчанию:
    // enabled=false гейтит загрузчик, копку и балки до спайка T-VOX10.
    // Паттерн — VeilFactoryWorldConfig (версия дефолтов) + ResourceNodeConfig (private+Header).
    [CreateAssetMenu(menuName = "ProjectC/World/Voxel Mine Config", fileName = "VoxelMineConfig")]
    public sealed class VoxelMineConfig : ScriptableObject
    {
        public const int CurrentConfigVersion = 1;

        [HideInInspector] public int configVersion = CurrentConfigVersion;

        [Header("Главное (dormant до T-VOX10)")]
        [Tooltip("Включает контур шахты. По умолчанию выключено: основная игра не затрагивается.")]
        [SerializeField] private bool _enabled;

        [Header("Объём мира (блоки по 1 м)")]
        [SerializeField] private int _sizeX = 64;
        [SerializeField] private int _sizeY = 40;
        [SerializeField] private int _sizeZ = 64;
        [SerializeField] private int _frameThickness = 2;

        [Header("Генерация (адаптивный потенциал, T-VOX01)")]
        [SerializeField] private ulong _seed = 1234567UL;
        [Tooltip("Версия таблицы жил (справочно; фактическая версия — VeinTable.Version, T-VOX30 = 2).")]
        [SerializeField] private int _tableVersion = 2;
        [SerializeField] private float _caveThreshold = 0.34f;
        [SerializeField] private int _caveScale = 4;

        [Header("Вход гарантированной камеры")]
        [SerializeField] private int _entranceCenterX = 32;
        [SerializeField] private int _entranceFloorY = 10;
        [SerializeField] private int _entranceCenterZ = 32;

        [Header("Копка и балки")]
        [Tooltip("Досягаемость копки/балки, м (клиентский прицел; серверная валидация добавит запас).")]
        [SerializeField] private float _reachMeters = 4.5f;
        [Tooltip("ItemId-подсказка предмета балки (Teak Beam). Резолв по имени — в VoxelBlockCatalog.")]
        [SerializeField] private int _beamItemIdHint = 1087;
        [Tooltip("Пролёт потолка без опоры, блоков, до обрушения (VoxelCollapse).")]
        [SerializeField] private int _collapseMaxUnsupportedSpan = VoxelCollapse.DefaultMaxUnsupportedSpan;

        public bool Enabled
        {
            get { return _enabled; }
        }

        public int TableVersion
        {
            get { return _tableVersion; }
        }

        public float ReachMeters
        {
            get { return Mathf.Max(1f, _reachMeters); }
        }

        public int BeamItemIdHint
        {
            get { return _beamItemIdHint; }
        }

        public int CollapseMaxUnsupportedSpan
        {
            get { return Mathf.Max(0, _collapseMaxUnsupportedSpan); }
        }

        public int EntranceCenterX
        {
            get { return _entranceCenterX; }
        }

        public int EntranceFloorY
        {
            get { return _entranceFloorY; }
        }

        public int EntranceCenterZ
        {
            get { return _entranceCenterZ; }
        }

        // Чистая спецификация ядра из полей ассета (клампы — защита от битых значений).
        public VoxelWorldSpec ToSpec()
        {
            return new VoxelWorldSpec
            {
                SizeX = Mathf.Max(8, _sizeX),
                SizeY = Mathf.Max(8, _sizeY),
                SizeZ = Mathf.Max(8, _sizeZ),
                FrameThickness = Mathf.Clamp(_frameThickness, 1, 4),
                Seed = _seed,
                CaveThreshold = Mathf.Clamp01(_caveThreshold),
                CaveScale = Mathf.Max(1, _caveScale),
            };
        }

        private void OnValidate()
        {
            // Устаревший ассет не перезаливаем молча данными: только поднимаем версию
            // маркером; значения правит владелец в инспекторе (паттерн VeilFactory).
            if (configVersion < CurrentConfigVersion)
            {
                configVersion = CurrentConfigVersion;
            }
        }
    }
}
