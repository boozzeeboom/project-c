// T-STWFILL01: окно генератора плотных кварталов Steamworks.

using UnityEditor;
using UnityEngine;

namespace ProjectC.Editor.StwFill
{
    public sealed class StwFillWindow : EditorWindow
    {
        [SerializeField] private StwFillSettings _settings = new StwFillSettings();
        private Vector2 _scroll;
        private string _result = string.Empty;

        private void OnEnable()
        {
            _settings.EnsureDefaults();
        }

        [MenuItem("ProjectC/World/Steamworks Fill/Генератор кварталов…", false, 450)]
        public static void Open()
        {
            var window = GetWindow<StwFillWindow>("Steamworks Fill");
            window.minSize = new Vector2(430f, 560f);
            window.Show();
        }

        [MenuItem("ProjectC/World/Steamworks Fill/Сгенерировать на выделенной области (seed 1001)", false, 451)]
        public static void GenerateOnSelection()
        {
            GameObject area = Selection.activeGameObject;
            if (area == null)
            {
                Debug.LogError("[StwFill] Выделите объект-плоскость области.");
                return;
            }

            var settings = new StwFillSettings { area = area, seed = 1001 };
            StwFillReport report = StwFillGenerator.Generate(settings);
            Debug.Log(report.ToText());

            var window = GetWindow<StwFillWindow>("Steamworks Fill");
            window._settings = settings;
            window._result = report.ToText();
            window.Repaint();
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            GUILayout.Label("Генератор кварталов Steamworks", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Плотная застройка из Assets/_Project/Prefabs/Steamworks на плоскости-области:\n" +
                "улицы 4–6 м, проулки 2 м, дома фасадом к улице, номера квартал-дом (Q1-07).\n" +
                "Область — примитив Plane (MeshFilter), объект с BoxCollider или Renderer.\n" +
                "400 x 400 м даёт ~600 домов; большие районы генерируйте частями (seed + первый квартал).",
                MessageType.Info);

            EditorGUILayout.Space();
            GUILayout.Label("Область", EditorStyles.boldLabel);
            _settings.area = (GameObject)EditorGUILayout.ObjectField("Плоскость района", _settings.area, typeof(GameObject), true);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Взять выделенный объект"))
                {
                    if (Selection.activeGameObject != null) _settings.area = Selection.activeGameObject;
                }

                using (new EditorGUI.DisabledScope(_settings.area == null))
                {
                    if (GUILayout.Button("Выделить область"))
                        Selection.activeGameObject = _settings.area;
                }
            }

            string areaError = null;
            if (_settings.area != null && StwFillArea.TryGetRect(_settings.area, out Vector2 areaCenter,
                    out Vector2 areaSize, out areaError))
            {
                EditorGUILayout.HelpBox($"Область: {areaSize.x:0.#} x {areaSize.y:0.#} м, центр {areaCenter}.", MessageType.None);
                if (!string.IsNullOrEmpty(areaError))
                    EditorGUILayout.HelpBox(areaError, MessageType.Warning);
            }
            else if (_settings.area != null)
            {
                EditorGUILayout.HelpBox(areaError, MessageType.Warning);
            }

            EditorGUILayout.Space();
            GUILayout.Label("План", EditorStyles.boldLabel);
            _settings.style = (StwFillStyle)EditorGUILayout.EnumPopup("Рисунок улиц", _settings.style);
            _settings.seed = EditorGUILayout.IntField("Seed", _settings.seed);
            _settings.catalogFolder = EditorGUILayout.TextField("Каталог префабов", _settings.catalogFolder);
            _settings.gridYaw = EditorGUILayout.Slider("Поворот сетки", _settings.gridYaw, -180f, 180f);

            if (_settings.style == StwFillStyle.WindingBands || _settings.style == StwFillStyle.Mixed)
                _settings.windingAmplitude = EditorGUILayout.Slider("Извилистость, м", _settings.windingAmplitude, 0f, 40f);

            if (_settings.style == StwFillStyle.RingDistrict)
                _settings.radialStreetCount = EditorGUILayout.IntSlider("Радиальных улиц", _settings.radialStreetCount, 2, 12);

            EditorGUILayout.Space();
            GUILayout.Label("Улицы и проулки", EditorStyles.boldLabel);
            _settings.streetWidthMin = EditorGUILayout.Slider("Улица min, м", _settings.streetWidthMin, 3f, 10f);
            _settings.streetWidthMax = EditorGUILayout.Slider("Улица max, м", _settings.streetWidthMax,
                _settings.streetWidthMin, 12f);
            _settings.perimeterStreetWidth = EditorGUILayout.Slider("Обводная улица, м", _settings.perimeterStreetWidth, 3f, 10f);
            _settings.alleyWidth = EditorGUILayout.Slider("Проулок, м", _settings.alleyWidth, 1.5f, 4f);
            _settings.setback = EditorGUILayout.Slider("Отступ фасада, м", _settings.setback, 0f, 2f);

            EditorGUILayout.Space();
            GUILayout.Label("Кварталы", EditorStyles.boldLabel);
            _settings.blockWidthMin = EditorGUILayout.Slider("Ширина квартала min, м", _settings.blockWidthMin, 16f, 60f);
            _settings.blockWidthMax = EditorGUILayout.Slider("Ширина квартала max, м", _settings.blockWidthMax,
                _settings.blockWidthMin, 80f);
            _settings.blockDepthMin = EditorGUILayout.Slider("Глубина квартала min, м", _settings.blockDepthMin, 14f, 50f);
            _settings.blockDepthMax = EditorGUILayout.Slider("Глубина квартала max, м", _settings.blockDepthMax,
                _settings.blockDepthMin, 60f);
            _settings.minRowsPerBlock = EditorGUILayout.IntSlider("Рядов min", _settings.minRowsPerBlock, 1, 4);
            _settings.maxRowsPerBlock = EditorGUILayout.IntSlider("Рядов max", _settings.maxRowsPerBlock,
                _settings.minRowsPerBlock, 4);
            _settings.buildingDepthMin = EditorGUILayout.Slider("Глубина дома min, м", _settings.buildingDepthMin, 5f, 18f);
            _settings.buildingDepthMax = EditorGUILayout.Slider("Глубина дома max, м", _settings.buildingDepthMax,
                _settings.buildingDepthMin, 20f);
            _settings.buildingGapMin = EditorGUILayout.Slider("Зазор домов min, м", _settings.buildingGapMin, 0f, 3f);
            _settings.buildingGapMax = EditorGUILayout.Slider("Зазор домов max, м", _settings.buildingGapMax,
                _settings.buildingGapMin, 4f);
            _settings.blockSideMargin = EditorGUILayout.Slider("Боковой отступ ряда, м", _settings.blockSideMargin, 0f, 2f);

            EditorGUILayout.Space();
            GUILayout.Label("Типы застройки (веса)", EditorStyles.boldLabel);
            _settings.weightResidential = EditorGUILayout.Slider("Жилые", _settings.weightResidential, 0f, 1f);
            _settings.weightTrade = EditorGUILayout.Slider("Торговля", _settings.weightTrade, 0f, 1f);
            _settings.weightProduction = EditorGUILayout.Slider("Производство", _settings.weightProduction, 0f, 1f);
            _settings.weightMetalworks = EditorGUILayout.Slider("Металл", _settings.weightMetalworks, 0f, 1f);
            _settings.weightInfrastructure = EditorGUILayout.Slider("Инфраструктура", _settings.weightInfrastructure, 0f, 1f);
            _settings.weightCivic = EditorGUILayout.Slider("Городское", _settings.weightCivic, 0f, 1f);

            EditorGUILayout.Space();
            GUILayout.Label("Покрытие", EditorStyles.boldLabel);
            _settings.roadMaterial = (Material)EditorGUILayout.ObjectField("Материал улиц", _settings.roadMaterial, typeof(Material), false);
            _settings.alleyMaterial = (Material)EditorGUILayout.ObjectField("Материал проулков", _settings.alleyMaterial, typeof(Material), false);
            _settings.curbs = EditorGUILayout.Toggle("Бордюры", _settings.curbs);
            _settings.roadLift = EditorGUILayout.Slider("Подъём улиц, м", _settings.roadLift, 0f, 0.3f);
            _settings.alleyLift = EditorGUILayout.Slider("Подъём проулков, м", _settings.alleyLift, 0f, 0.3f);
            _settings.roadColliders = EditorGUILayout.Toggle("Коллайдеры улиц", _settings.roadColliders);

            EditorGUILayout.Space();
            GUILayout.Label("Посадка и номера", EditorStyles.boldLabel);
            _settings.snapToSurface = EditorGUILayout.Toggle("Привязка к поверхности (raycast)", _settings.snapToSurface);
            using (new EditorGUI.DisabledScope(!_settings.snapToSurface))
                _settings.surfaceMask = EditorGUILayout.MaskField("Маска поверхности", _settings.surfaceMask.value, LayerNames());
            _settings.buildingLayer = EditorGUILayout.LayerField("Слой домов", _settings.buildingLayer);

            _settings.addHouseNumbers = EditorGUILayout.Toggle("Номера домов (HouseMarker)", _settings.addHouseNumbers);
            using (new EditorGUI.DisabledScope(!_settings.addHouseNumbers))
            {
                _settings.addHouseSigns = EditorGUILayout.Toggle("Таблички TMP", _settings.addHouseSigns);
                _settings.quarterPrefix = EditorGUILayout.TextField("Префикс квартала", _settings.quarterPrefix);
                _settings.quarterStartIndex = EditorGUILayout.IntField("Первый квартал", _settings.quarterStartIndex);
                _settings.cityName = EditorGUILayout.TextField("Город", _settings.cityName);
                _settings.signHeight = EditorGUILayout.Slider("Высота таблички, м", _settings.signHeight, 2.2f, 8f);
                _settings.signPlates = EditorGUILayout.Toggle("3D-пластины на фасадах", _settings.signPlates);
                using (new EditorGUI.DisabledScope(!_settings.signPlates))
                {
                    _settings.signPlateMaterial = (Material)EditorGUILayout.ObjectField("Корпус пластины", _settings.signPlateMaterial, typeof(Material), false);
                    _settings.signTrimMaterial = (Material)EditorGUILayout.ObjectField("Кант/заклёпки", _settings.signTrimMaterial, typeof(Material), false);
                }
                _settings.writeManifest = EditorGUILayout.Toggle("Список номеров (txt)", _settings.writeManifest);
            }

            _settings.replaceExisting = EditorGUILayout.Toggle("Заменять прошлый район", _settings.replaceExisting);
            _settings.maxBuildings = EditorGUILayout.IntSlider("Лимит домов", _settings.maxBuildings, 50, 8000);

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(_settings.area == null))
                {
                    if (GUILayout.Button("Превью (без сцены)", GUILayout.Height(28)))
                    {
                        StwFillReport report = StwFillGenerator.Preview(_settings);
                        _result = report.ToText();
                        Debug.Log(_result);
                    }

                    if (GUILayout.Button("Сгенерировать", GUILayout.Height(28)))
                    {
                        StwFillReport report = StwFillGenerator.Generate(_settings);
                        _result = report.ToText();
                        Debug.Log(_result);
                    }
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(_settings.area == null))
                {
                    if (GUILayout.Button("Снести район"))
                    {
                        _result = StwFillGenerator.Remove(_settings);
                        Debug.Log(_result);
                    }
                }
            }

            if (!string.IsNullOrEmpty(_result))
            {
                EditorGUILayout.Space();
                GUILayout.Label("Результат", EditorStyles.boldLabel);
                EditorGUILayout.TextArea(_result, GUILayout.MinHeight(130f));
            }

            EditorGUILayout.EndScrollView();
        }

        private static string[] LayerNames()
        {
            var names = new string[32];
            for (int i = 0; i < names.Length; i++) names[i] = LayerMask.LayerToName(i);
            return names;
        }
    }
}
