using UnityEngine;

namespace ProjectC.World.Generation
{
    /// <summary>
    /// Генеративные ферменные опоры под площадкой/строением.
    ///
    /// Компонент — только описание: геометрию собирает editor-инструмент
    /// (PlatformSupportTrussTool) и кладёт запечёнными мешами в
    /// Assets/_Project/Generated/Supports/&lt;id&gt;/. В рантайме ничего не генерируется,
    /// поэтому пересборка площадки = выделить объект и нажать «Пересобрать опоры».
    ///
    /// Опоры строятся от фактических границ площадки (Renderer bounds) и фактических
    /// коллайдеров настила, низ — до поверхности Terrain под опорой. Всё, что попадает
    /// под корни WorldScene_*, едет с floating origin вместе с остальной сценой.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlatformSupportTruss : MonoBehaviour
    {
        [Header("Источник площадки")]
        [SerializeField] private Transform _platform;
        [Tooltip("Фильтр имён рендереров/коллайдеров площадки. Пусто — брать все рендереры объекта.")]
        [SerializeField] private string _footprintFilter = "PLATFORMS";
        [Tooltip("Если у площадки нет коллайдеров — считать опорной всю прямоугольную область рендереров.")]
        [SerializeField] private bool _rectangleFallback = true;

        [Header("Сетка опор")]
        [Tooltip("Шаг сетки опор, м. Для площадки ~1.5 км рабочий диапазон 120–180.")]
        [SerializeField] private float _spacing = 150f;
        [Tooltip("Отступ сетки от края площадки, м.")]
        [SerializeField] private float _edgeMargin = 30f;
        [Tooltip("Случайный сдвиг опоры от узла сетки, доля шага.")]
        [Range(0f, 0.35f)] [SerializeField] private float _jitter = 0.14f;
        [SerializeField] private int _seed = 424242;
        [Tooltip("Отступ центра опоры от кромки настила, м. 0 — авто (полукапители + вынос + 3 м).")]
        [SerializeField] private float _edgeInset;

        [Header("Когда опора нужна")]
        [Tooltip("Минимальный просвет между низом настила и террейном, м. Меньше — площадка и так лежит на скале.")]
        [SerializeField] private float _minDrop = 25f;
        [Tooltip("Максимальный просвет, м. Больше — не строим (защита от дыр в террейне).")]
        [SerializeField] private float _maxDrop = 1800f;

        [Header("Профиль фермы")]
        [Tooltip("Ширина пояса опоры у настила, м.")]
        [SerializeField] private float _topWidth = 26f;
        [Tooltip("Расширение к низу: доля высоты на каждую сторону.")]
        [SerializeField] private float _batter = 0.012f;
        [SerializeField] private float _maxBaseWidth = 64f;
        [Tooltip("Высота яруса фермы, м.")]
        [SerializeField] private float _tierHeight = 30f;
        [SerializeField] private float _chordSize = 2.2f;
        [SerializeField] private float _beltSize = 1.5f;
        [SerializeField] private float _braceSize = 1.0f;

        [Header("Капитель и фундамент")]
        [Tooltip("Вынос капители за габарит фермы под настилом, м.")]
        [SerializeField] private float _capitalSpread = 6f;
        [Tooltip("Высота фундаментного блока над террейном, м.")]
        [SerializeField] private float _footingHeight = 14f;
        [Tooltip("Заглубление фундамента в террейн, м.")]
        [SerializeField] private float _footingEmbed = 8f;
        [Tooltip("Расширение фундамента относительно низа фермы.")]
        [SerializeField] private float _footingOversize = 1.35f;

        [Header("Связи между опорами")]
        [SerializeField] private bool _lateralTies = true;
        [Range(0, 5)] [SerializeField] private int _tieLevels = 3;
        [Tooltip("Связи ставятся только между опорами не ниже этой высоты, м.")]
        [SerializeField] private float _tieMinHeight = 100f;
        [Tooltip("Максимальный пролёт связи, в шагах сетки.")]
        [SerializeField] private float _tieMaxSpan = 2.0f;
        [Tooltip("Арочные фермы между опорами (нижняя арка + верхний пояс + подвески).")]
        [SerializeField] private bool _arches = true;
        [Tooltip("Минимальная высота перекрытия опор для арки, м.")]
        [SerializeField] private float _archMinOverlap = 180f;
        [Tooltip("Большие диагональные раскосы X между опорами.")]
        [SerializeField] private bool _megaDiagonals = true;
        [Tooltip("Минимальная высота перекрытия опор для мега-раскосов, м.")]
        [SerializeField] private float _diagonalMinOverlap = 110f;

        [Header("Материалы (процедурные сталь/ржавчина)")]
        [SerializeField] private Material _structuralMaterial;
        [SerializeField] private Material _braceMaterial;
        [SerializeField] private Material _footingMaterial;

        [Header("Сгенерировано (не править вручную)")]
        [SerializeField] private GameObject _generatedRoot;
        [SerializeField] private string _generatedId = "";
        [SerializeField] private int _generatedTowers;
        [SerializeField] private int _generatedVertices;

        public Transform Platform => _platform != null ? _platform : transform.parent;
        public Transform PlatformOverride { get => _platform; set => _platform = value; }
        public string FootprintFilter { get => _footprintFilter; set => _footprintFilter = value; }
        public bool RectangleFallback { get => _rectangleFallback; set => _rectangleFallback = value; }

        public float Spacing { get => _spacing; set => _spacing = value; }
        public float EdgeMargin { get => _edgeMargin; set => _edgeMargin = value; }
        public float Jitter { get => _jitter; set => _jitter = value; }
        public int Seed { get => _seed; set => _seed = value; }
        public float EdgeInset { get => _edgeInset; set => _edgeInset = value; }

        public float MinDrop { get => _minDrop; set => _minDrop = value; }
        public float MaxDrop { get => _maxDrop; set => _maxDrop = value; }

        public float TopWidth { get => _topWidth; set => _topWidth = value; }
        public float Batter { get => _batter; set => _batter = value; }
        public float MaxBaseWidth { get => _maxBaseWidth; set => _maxBaseWidth = value; }
        public float TierHeight { get => _tierHeight; set => _tierHeight = value; }
        public float ChordSize { get => _chordSize; set => _chordSize = value; }
        public float BeltSize { get => _beltSize; set => _beltSize = value; }
        public float BraceSize { get => _braceSize; set => _braceSize = value; }

        public float CapitalSpread { get => _capitalSpread; set => _capitalSpread = value; }
        public float FootingHeight { get => _footingHeight; set => _footingHeight = value; }
        public float FootingEmbed { get => _footingEmbed; set => _footingEmbed = value; }
        public float FootingOversize { get => _footingOversize; set => _footingOversize = value; }

        public bool LateralTies { get => _lateralTies; set => _lateralTies = value; }
        public int TieLevels { get => _tieLevels; set => _tieLevels = value; }
        public float TieMinHeight { get => _tieMinHeight; set => _tieMinHeight = value; }
        public float TieMaxSpan { get => _tieMaxSpan; set => _tieMaxSpan = value; }
        public bool Arches { get => _arches; set => _arches = value; }
        public float ArchMinOverlap { get => _archMinOverlap; set => _archMinOverlap = value; }
        public bool MegaDiagonals { get => _megaDiagonals; set => _megaDiagonals = value; }
        public float DiagonalMinOverlap { get => _diagonalMinOverlap; set => _diagonalMinOverlap = value; }

        public Material StructuralMaterial { get => _structuralMaterial; set => _structuralMaterial = value; }
        public Material BraceMaterial { get => _braceMaterial; set => _braceMaterial = value; }
        public Material FootingMaterial { get => _footingMaterial; set => _footingMaterial = value; }

        public GameObject GeneratedRoot { get => _generatedRoot; set => _generatedRoot = value; }
        public string GeneratedId { get => _generatedId; set => _generatedId = value; }
        public int GeneratedTowers { get => _generatedTowers; set => _generatedTowers = value; }
        public int GeneratedVertices { get => _generatedVertices; set => _generatedVertices = value; }

        public bool HasGenerated => _generatedRoot != null;

        /// <summary>
        /// Имя папки сгенерированных мешей. Задаётся инструментом один раз, чтобы
        /// переименование объекта в сцене не осиротило меши.
        /// </summary>
        public string EffectiveId
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(_generatedId)) return _generatedId.Trim();
                return string.IsNullOrWhiteSpace(name) ? "Supports" : name;
            }
        }

        private void OnValidate()
        {
            _spacing = Mathf.Max(20f, _spacing);
            _edgeMargin = Mathf.Max(0f, _edgeMargin);
            _edgeInset = Mathf.Max(0f, _edgeInset);
            _minDrop = Mathf.Max(0f, _minDrop);
            _maxDrop = Mathf.Max(_minDrop + 1f, _maxDrop);
            _topWidth = Mathf.Max(4f, _topWidth);
            _batter = Mathf.Clamp(_batter, 0f, 0.05f);
            _maxBaseWidth = Mathf.Max(_topWidth, _maxBaseWidth);
            _tierHeight = Mathf.Max(6f, _tierHeight);
            _chordSize = Mathf.Max(0.2f, _chordSize);
            _beltSize = Mathf.Max(0.2f, _beltSize);
            _braceSize = Mathf.Max(0.2f, _braceSize);
            _capitalSpread = Mathf.Max(0f, _capitalSpread);
            _footingHeight = Mathf.Max(2f, _footingHeight);
            _footingEmbed = Mathf.Max(0f, _footingEmbed);
            _footingOversize = Mathf.Max(1f, _footingOversize);
            _tieLevels = Mathf.Clamp(_tieLevels, 0, 5);
            _tieMinHeight = Mathf.Max(0f, _tieMinHeight);
            _tieMaxSpan = Mathf.Clamp(_tieMaxSpan, 1f, 3f);
            _archMinOverlap = Mathf.Max(0f, _archMinOverlap);
            _diagonalMinOverlap = Mathf.Max(0f, _diagonalMinOverlap);
        }
    }
}
