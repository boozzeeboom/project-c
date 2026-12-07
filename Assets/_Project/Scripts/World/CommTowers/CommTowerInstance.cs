// CommTowerInstance.cs (T-COMMT10)
// Данные одной поставленной башни связи: позывной, частота, радиус связи и
// точки расширения (NPC-диалог, переход). Живёт на корне инстанса префаба,
// регистрируется в CommTowerRegistry для рации и карты.
//
// Floating Origin: мировые координаты не кэшируются — только transform.position
// при каждом запросе. Башня едет с WorldRoot_0_0, поэтому после сдвига
// расстояния считаются корректно.

using UnityEngine;

namespace ProjectC.World.CommTowers
{
    [DisallowMultipleComponent]
    public sealed class CommTowerInstance : MonoBehaviour
    {
        [SerializeField] private string _towerId = "";
        [SerializeField] private int _variantIndex;
        [SerializeField] private string _callsign = "";
        [SerializeField] private string _frequency = "";
        [SerializeField] private string _operatorName = "";
        [SerializeField] private string _greeting = "";
        [SerializeField] private string[] _statusLines = new string[0];
        [SerializeField] private string _npcDialogueId = "";
        [SerializeField] private string _travelTargetId = "";
        [SerializeField] private float _rangeMeters = 6000f;

        public string TowerId => _towerId;
        public int VariantIndex => _variantIndex;
        public string Callsign => _callsign;
        public string Frequency => _frequency;
        public string OperatorName => _operatorName;
        public string Greeting => _greeting;
        public string[] StatusLines => _statusLines;
        public string NpcDialogueId => _npcDialogueId;
        public string TravelTargetId => _travelTargetId;
        public float RangeMeters => _rangeMeters;

        public Vector3 WorldPosition => transform.position;
        public bool HasNpcDialogue => !string.IsNullOrEmpty(_npcDialogueId);
        public bool HasTravelTarget => !string.IsNullOrEmpty(_travelTargetId);
        public bool IsOperational => isActiveAndEnabled;

        public void Configure(string towerId, int variantIndex, string callsign,
            string frequency, string operatorName, string greeting, string[] statusLines,
            string npcDialogueId, string travelTargetId, float rangeMeters)
        {
            _towerId = towerId ?? "";
            _variantIndex = variantIndex;
            _callsign = callsign ?? "";
            _frequency = frequency ?? "";
            _operatorName = operatorName ?? "";
            _greeting = greeting ?? "";
            _statusLines = statusLines ?? new string[0];
            _npcDialogueId = npcDialogueId ?? "";
            _travelTargetId = travelTargetId ?? "";
            _rangeMeters = Mathf.Max(500f, rangeMeters);
        }

        private void OnEnable()
        {
            CommTowerRegistry.Register(this);
        }

        private void OnDisable()
        {
            CommTowerRegistry.Unregister(this);
        }

        public float DistanceTo(Vector3 worldPoint)
        {
            return Vector3.Distance(transform.position, worldPoint);
        }

        /// <summary>Точка внутри зоны связи башни (3D).</summary>
        public bool IsInZone(Vector3 worldPoint)
        {
            return DistanceTo(worldPoint) <= _rangeMeters;
        }

        /// <summary>Точка внутри зоны связи по горизонтали — для карты.</summary>
        public bool IsInZoneXZ(float worldX, float worldZ)
        {
            Vector3 p = transform.position;
            float dx = p.x - worldX;
            float dz = p.z - worldZ;
            return dx * dx + dz * dz <= _rangeMeters * _rangeMeters;
        }
    }
}
