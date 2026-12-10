// T-STWFILL01: генеративный заполнитель кварталов домами Steamworks.

using System;
using UnityEditor;
using UnityEngine;

namespace ProjectC.Editor.StwFill
{
    /// <summary>Рисунок уличной сети сгенерированного района.</summary>
    public enum StwFillStyle
    {
        /// <summary>Прямая сетка улиц, кварталы-прямоугольники.</summary>
        StraightGrid = 0,

        /// <summary>Извилистые улицы-полосы: кварталы идут цепочкой вдоль кривой.</summary>
        WindingBands = 1,

        /// <summary>Кольцевые улицы + радиальные, в центре площадь.</summary>
        RingDistrict = 2,

        /// <summary>Сетка + центральный бульвар: кварталы сдвигаются, но не вырезаются.</summary>
        Mixed = 3
    }

    /// <summary>
    /// Настройки генератора. Плоскость-область задаёт прямоугольник в локальных осях объекта:
    /// поддерживаются MeshFilter (примитив Plane), BoxCollider и Renderer.
    /// </summary>
    [Serializable]
    public sealed class StwFillSettings
    {
        public const string DefaultRoadMaterialPath = "Assets/_Project/Materials/Cobble/M_PC_Cobble.mat";
        public const string DefaultAlleyMaterialPath = "Assets/_Project/Materials/Cobble/M_PC_Cobble_Granite.mat";
        public const string DefaultCurbMaterialPath = "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat";

        [Header("Область и стиль")]
        public GameObject area;
        public StwFillStyle style = StwFillStyle.StraightGrid;
        public int seed = 1001;
        public string catalogFolder = "Assets/_Project/Prefabs/Steamworks";
        public string outputRootSuffix = "_FILL";
        public bool replaceExisting = true;

        [Header("Улицы и проулки")]
        [Tooltip("Минимальная ширина проезжей улицы, м.")]
        public float streetWidthMin = 4f;

        [Tooltip("Максимальная ширина проезжей улицы, м.")]
        public float streetWidthMax = 6f;

        [Tooltip("Ширина обводной улицы по краю области, м.")]
        public float perimeterStreetWidth = 5f;

        [Tooltip("Ширина проулка между домами, м.")]
        public float alleyWidth = 2f;

        [Tooltip("Отступ фасада от кромки улицы, м.")]
        public float setback = 0.5f;

        [Tooltip("Поворот всей сетки/полос вокруг области, градусы.")]
        public float gridYaw;

        [Tooltip("Амплитуда извилистости улиц, м (Winding/Mixed).")]
        public float windingAmplitude = 10f;

        [Tooltip("Число радиальных улиц (Ring).")]
        public int radialStreetCount = 4;

        [Header("Кварталы")]
        [Tooltip("Ширина квартала вдоль улицы, м.")]
        public float blockWidthMin = 26f;
        public float blockWidthMax = 44f;

        [Tooltip("Глубина квартала (два ряда домов + проулок), м.")]
        public float blockDepthMin = 22f;
        public float blockDepthMax = 30f;

        public int minRowsPerBlock = 1;
        public int maxRowsPerBlock = 3;

        [Tooltip("Глубина дома (подбирается по каталогу), м.")]
        public float buildingDepthMin = 8f;
        public float buildingDepthMax = 13f;

        [Tooltip("Зазор между домами в ряду, м.")]
        public float buildingGapMin = 0.3f;
        public float buildingGapMax = 1f;

        [Tooltip("Боковой отступ ряда от кромки квартала, м.")]
        public float blockSideMargin = 0.5f;

        [Tooltip("Предохранитель: больше этого числа домов не ставится.")]
        public int maxBuildings = 4000;

        [Header("Веса застройки (0..1)")]
        public float weightResidential = 0.55f;
        public float weightTrade = 0.15f;
        public float weightProduction = 0.12f;
        public float weightMetalworks = 0.08f;
        public float weightInfrastructure = 0.05f;
        public float weightCivic = 0.05f;

        [Header("Покрытие")]
        public Material roadMaterial;
        public Material alleyMaterial;
        public Material curbMaterial;

        [Tooltip("Приподнятые бордюры на улицах. Для простых плоскостей выключено.")]
        public bool curbs;

        public bool roadColliders;
        public int roadColliderLayer = 8;

        [Tooltip("Подъём покрытия улиц над плоскостью области, м.")]
        public float roadLift = 0.02f;

        [Tooltip("Подъём плоскости проулков, м (чуть ниже улиц, чтобы не мерцало).")]
        public float alleyLift = 0.018f;

        [Header("Посадка домов")]
        [Tooltip("Привязывать низ дома лучом к существующим коллайдерам. Для плоской области выключено.")]
        public bool snapToSurface;

        public LayerMask surfaceMask = ~0;
        public float groundLift = 0.02f;
        public int buildingLayer = 8;

        [Header("Номера домов")]
        public bool addHouseNumbers = true;
        public bool addHouseSigns = true;

        [Tooltip("Префикс квартала — УНИКАЛЬНАЯ буква этого района: A -> A1-07, A1-08 … Повтор букв чужих районов блокирует генерацию (T-STWFILL02).")]
        public string quarterPrefix = "Q";

        [Tooltip("С какого номера начинаются кварталы (продолжение нумерации района).")]
        public int quarterStartIndex = 1;

        public string cityName = "Primum";

        [Tooltip("Высота таблички над дверью, м от низа дома (только летающий фолбэк без плоского слота).")]
        public float signHeight = 3.55f;

        [Tooltip("Настоящая 3D-пластина на фасаде (слот ищется по геометрии префаба, T-STWFILL03). Выкл — летающие TMP как раньше.")]
        public bool signPlates = true;

        [Tooltip("Корпус пластины и кронштейна (по умолчанию тёмная сталь M_PC_Steel_v2_Dark).")]
        public Material signPlateMaterial;

        [Tooltip("Кант и заклёпки пластины (по умолчанию M_PC_Bronze_Brass).")]
        public Material signTrimMaterial;

        [Tooltip("Писать список номеров квартал-дом в сгенерированную папку.")]
        public bool writeManifest = true;

        public float AverageStreetWidth => Mathf.Max(0.1f, (streetWidthMin + streetWidthMax) * 0.5f);

        public float AverageBlockWidth => Mathf.Max(1f, (blockWidthMin + blockWidthMax) * 0.5f);

        public float AverageBlockDepth => Mathf.Max(1f, (blockDepthMin + blockDepthMax) * 0.5f);

        /// <summary>Приводит значения в безопасные рамки и подставляет материалы/слои по умолчанию.</summary>
        public void EnsureDefaults()
        {
            streetWidthMin = Mathf.Clamp(streetWidthMin, 2f, 12f);
            streetWidthMax = Mathf.Clamp(streetWidthMax, streetWidthMin, 16f);
            perimeterStreetWidth = Mathf.Clamp(perimeterStreetWidth, 2f, 12f);
            alleyWidth = Mathf.Clamp(alleyWidth, 1.5f, 4f);
            setback = Mathf.Clamp(setback, 0f, 2f);
            windingAmplitude = Mathf.Clamp(windingAmplitude, 0f, 60f);
            radialStreetCount = Mathf.Clamp(radialStreetCount, 2, 12);

            blockWidthMin = Mathf.Max(12f, blockWidthMin);
            blockWidthMax = Mathf.Max(blockWidthMin + 1f, blockWidthMax);
            blockDepthMin = Mathf.Max(12f, blockDepthMin);
            blockDepthMax = Mathf.Max(blockDepthMin + 1f, blockDepthMax);

            minRowsPerBlock = Mathf.Clamp(minRowsPerBlock, 1, 6);
            maxRowsPerBlock = Mathf.Clamp(maxRowsPerBlock, minRowsPerBlock, 8);

            buildingDepthMin = Mathf.Clamp(buildingDepthMin, 4f, 20f);
            buildingDepthMax = Mathf.Clamp(buildingDepthMax, buildingDepthMin, 24f);
            buildingGapMin = Mathf.Clamp(buildingGapMin, 0f, 3f);
            buildingGapMax = Mathf.Clamp(buildingGapMax, buildingGapMin, 5f);
            blockSideMargin = Mathf.Clamp(blockSideMargin, 0f, 2f);
            maxBuildings = Mathf.Clamp(maxBuildings, 1, 8000);

            weightResidential = Mathf.Max(0f, weightResidential);
            weightTrade = Mathf.Max(0f, weightTrade);
            weightProduction = Mathf.Max(0f, weightProduction);
            weightMetalworks = Mathf.Max(0f, weightMetalworks);
            weightInfrastructure = Mathf.Max(0f, weightInfrastructure);
            weightCivic = Mathf.Max(0f, weightCivic);

            if (string.IsNullOrEmpty(catalogFolder)) catalogFolder = "Assets/_Project/Prefabs/Steamworks";
            if (string.IsNullOrEmpty(outputRootSuffix)) outputRootSuffix = "_FILL";
            if (string.IsNullOrEmpty(quarterPrefix)) quarterPrefix = "Q";
            if (string.IsNullOrEmpty(cityName)) cityName = "Primum";

            quarterStartIndex = Mathf.Max(1, quarterStartIndex);
            signHeight = Mathf.Clamp(signHeight, 2f, 12f);
            roadLift = Mathf.Clamp(roadLift, 0f, 0.5f);
            alleyLift = Mathf.Clamp(alleyLift, 0f, 0.5f);
            groundLift = Mathf.Clamp(groundLift, 0f, 0.5f);

            if (signPlateMaterial == null)
                signPlateMaterial = AssetDatabase.LoadAssetAtPath<Material>(StwFillSignPlate.IronMaterialPath);
            if (signTrimMaterial == null)
                signTrimMaterial = AssetDatabase.LoadAssetAtPath<Material>(StwFillSignPlate.BrassMaterialPath);

            if (roadMaterial == null) roadMaterial = AssetDatabase.LoadAssetAtPath<Material>(DefaultRoadMaterialPath);
            if (alleyMaterial == null) alleyMaterial = AssetDatabase.LoadAssetAtPath<Material>(DefaultAlleyMaterialPath);
            if (curbMaterial == null) curbMaterial = AssetDatabase.LoadAssetAtPath<Material>(DefaultCurbMaterialPath);
            if (roadMaterial == null) roadMaterial = alleyMaterial;
            if (alleyMaterial == null) alleyMaterial = roadMaterial;

            int primum = LayerMask.NameToLayer("PRIMUM");
            if (buildingLayer <= 0 && primum >= 0) buildingLayer = primum;
            if (roadColliderLayer <= 0 && primum >= 0) roadColliderLayer = primum;
        }
    }
}
