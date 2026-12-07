using System;
using Unity.Netcode;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP03: сетевой DTO конкретного компаньона. Идёт внутри InventorySnapshotDto,
    /// чтобы клиент мог показать уникальный окрас/масштаб и пересчитать локальные
    /// бонусы (скорость бега) без отдельного RPC.
    /// </summary>
    [Serializable]
    public struct CompanionInstanceDto : INetworkSerializable
    {
        public int instanceId;
        public int itemId;
        public byte rarity;
        public int quality;
        public int hueShiftDeg;
        public int accentHueShiftDeg;
        public int scaleBps;
        public int glowBps;
        public int paintVariant;
        public int audioPitchBps;
        public string displayName;
        public string archetypeKey;

        public int maxHealth;
        public int healthRegenHundredths;
        public int moveSpeedBps;
        public int armor;
        public int strength;
        public int dexterity;
        public int intelligence;
        public int craftSpeedBps;
        public int lootChanceBps;
        public int damageBps;
        public int hullRepairHundredths;
        public int hullMaxBps;
        public int shipArmor;
        public int shipSpeedBps;
        public int fuelEfficiencyBps;
        public int cargoCapacity;
        public int companionPowerBps;

        public CompanionBonusSet ToBonusSet()
        {
            return new CompanionBonusSet
            {
                maxHealth = maxHealth,
                healthRegenHundredths = healthRegenHundredths,
                moveSpeedBps = moveSpeedBps,
                armor = armor,
                strength = strength,
                dexterity = dexterity,
                intelligence = intelligence,
                craftSpeedBps = craftSpeedBps,
                lootChanceBps = lootChanceBps,
                damageBps = damageBps,
                hullRepairHundredths = hullRepairHundredths,
                hullMaxBps = hullMaxBps,
                shipArmor = shipArmor,
                shipSpeedBps = shipSpeedBps,
                fuelEfficiencyBps = fuelEfficiencyBps,
                cargoCapacity = cargoCapacity,
                companionPowerBps = companionPowerBps,
            };
        }

        public static CompanionInstanceDto FromInstance(CompanionInstance i)
        {
            if (i == null) return default;
            return new CompanionInstanceDto
            {
                instanceId = i.instanceId,
                itemId = i.itemId,
                rarity = (byte)i.rarity,
                quality = i.quality,
                hueShiftDeg = i.hueShiftDeg,
                accentHueShiftDeg = i.accentHueShiftDeg,
                scaleBps = i.scaleBps,
                glowBps = i.glowBps,
                paintVariant = i.paintVariant,
                audioPitchBps = i.audioPitchBps,
                displayName = i.displayName ?? "",
                archetypeKey = i.archetypeKey ?? "",
                maxHealth = i.bonuses.maxHealth,
                healthRegenHundredths = i.bonuses.healthRegenHundredths,
                moveSpeedBps = i.bonuses.moveSpeedBps,
                armor = i.bonuses.armor,
                strength = i.bonuses.strength,
                dexterity = i.bonuses.dexterity,
                intelligence = i.bonuses.intelligence,
                craftSpeedBps = i.bonuses.craftSpeedBps,
                lootChanceBps = i.bonuses.lootChanceBps,
                damageBps = i.bonuses.damageBps,
                hullRepairHundredths = i.bonuses.hullRepairHundredths,
                hullMaxBps = i.bonuses.hullMaxBps,
                shipArmor = i.bonuses.shipArmor,
                shipSpeedBps = i.bonuses.shipSpeedBps,
                fuelEfficiencyBps = i.bonuses.fuelEfficiencyBps,
                cargoCapacity = i.bonuses.cargoCapacity,
                companionPowerBps = i.bonuses.companionPowerBps,
            };
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref instanceId);
            serializer.SerializeValue(ref itemId);
            serializer.SerializeValue(ref rarity);
            serializer.SerializeValue(ref quality);
            serializer.SerializeValue(ref hueShiftDeg);
            serializer.SerializeValue(ref accentHueShiftDeg);
            serializer.SerializeValue(ref scaleBps);
            serializer.SerializeValue(ref glowBps);
            serializer.SerializeValue(ref paintVariant);
            serializer.SerializeValue(ref audioPitchBps);
            SerializeString(serializer, ref displayName);
            SerializeString(serializer, ref archetypeKey);

            serializer.SerializeValue(ref maxHealth);
            serializer.SerializeValue(ref healthRegenHundredths);
            serializer.SerializeValue(ref moveSpeedBps);
            serializer.SerializeValue(ref armor);
            serializer.SerializeValue(ref strength);
            serializer.SerializeValue(ref dexterity);
            serializer.SerializeValue(ref intelligence);
            serializer.SerializeValue(ref craftSpeedBps);
            serializer.SerializeValue(ref lootChanceBps);
            serializer.SerializeValue(ref damageBps);
            serializer.SerializeValue(ref hullRepairHundredths);
            serializer.SerializeValue(ref hullMaxBps);
            serializer.SerializeValue(ref shipArmor);
            serializer.SerializeValue(ref shipSpeedBps);
            serializer.SerializeValue(ref fuelEfficiencyBps);
            serializer.SerializeValue(ref cargoCapacity);
            serializer.SerializeValue(ref companionPowerBps);
        }

        private static void SerializeString<T>(BufferSerializer<T> serializer, ref string value) where T : IReaderWriter
        {
            bool has = !string.IsNullOrEmpty(value);
            serializer.SerializeValue(ref has);
            if (has)
            {
                if (serializer.IsReader) value = string.Empty;
                serializer.SerializeValue(ref value);
            }
            else if (serializer.IsReader)
            {
                value = null;
            }
        }
    }
}
