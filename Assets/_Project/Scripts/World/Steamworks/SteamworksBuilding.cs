using UnityEngine;

namespace ProjectC.World.Steamworks
{
    /// <summary>T-STEAM50: паспорт здания для карты, аудита и будущих систем.</summary>
    [DisallowMultipleComponent]
    public sealed class SteamworksBuilding : MonoBehaviour
    {
        [Header("Идентификация")]
        public string buildingId = "";
        public string displayName = "";
        public string kind = "";
        public string audioKey = "";

        [Header("Габариты")]
        public int floors = 1;
        public float width = 0f;
        public float depth = 0f;
    }
}
