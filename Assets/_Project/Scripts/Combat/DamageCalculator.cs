// Project C: Real-Time Combat Engine — T-RTC05
// DamageCalculator — static class, server-authoritative ERPR damage formula.
// Design: docs/Character/Skills/real-time-combat/10_DESIGN.md §4,
//         docs/Character/Skills/Battle/10_DESIGN.md §7.1.
//
// ERPR-формула (server rolls dice, client NEVER calculates):
//   final = max(0, (1dN + base + STR) × locMult × critMult × skillMult) − effectiveDefense
// где:
//   - locMult = 1.0 (real-time, отключён per 2.17)
//   - critMult = 2.0 если (1d100 + critMod) ≥ 100, иначе 1.0
//   - skillMult = 1.0 (навыки opt-in, после T-CB01..T-CB09)
//   - effectiveDefense = armorDefense × typeMultiplier (Physical/Ballistic=1.0, Antigrav=0.5,
//     Explosive=0.7, Mesium=0.0)

using ProjectC.Combat.Core;
using ProjectC.Equipment;
using ProjectC.Items;
using ProjectC.Skills;
using ProjectC.Stats;
using UnityEngine;

namespace ProjectC.Combat
{
    public static class DamageCalculator
    {
        // === HitChance threshold for crit (ERPR 1d100) ===
        public const int BaseCritThreshold = 100;

        // === Crit multiplier ===
        public const float CritMultiplier = 2.0f;

        /// <summary>
        /// Полный расчёт damage. Вызывать ТОЛЬКО на сервере (rolling dice).
        /// </summary>
        /// <param name="attacker">IAttacker (Player/Npc/Ship), реализация через IAttacker interface.</param>
        /// <param name="defender">IDamageTarget.</param>
        /// <param name="source">IDamageSource (оружие, граната, ...).</param>
        /// <param name="rangePolicy">IRangePolicy (melee/ranged) — используется для hitChance.</param>
        /// <param name="skill">Опциональный SkillNodeConfig (T-CB07, после T-CB01..T-CB09). MVP = null.</param>
        public static DamageResult Calculate(
            IAttacker attacker,
            IDamageTarget defender,
            IDamageSource source,
            IRangePolicy rangePolicy,
            object skill = null)
        {
            var skillCfg = skill as SkillNodeConfig;

            // 1. Base attack: roll dN + base + weaponModuleBonus + профильная характеристика (STR/DEX/INT) + бонус активного навыка
            int roll = source.GetDamageDice().Roll();
            int statContribution = ResolveStatContribution(attacker, source, skillCfg, out int activeSkillFlatBonus);
            int moduleWeaponBonus = ResolveModuleWeaponDamageBonus(attacker);
            int baseContribution = source.GetBaseDamage() + moduleWeaponBonus + activeSkillFlatBonus;
            int baseAttack = roll + baseContribution + statContribution;

            // 2. Hit chance (from range policy)
            float hitChance = rangePolicy.CalculateHitChance(attacker, defender, source);
            bool isHit = Random.value < hitChance;

            ulong attackerId = attacker.GetAttackerId();
            ulong targetId = defender.GetTargetId();
            ulong sourceId = source.GetSourceId();
            DamageType dmgType = source.GetDamageType();

            if (!isHit)
            {
                return DamageResult.Miss(
                    hitChance, dmgType, attackerId, targetId, sourceId,
                    attacker.GetPosition(), defender.GetPosition());
            }

            // 3. Hit location — ОТКЛЮЧЕН в real-time (per 2.17)
            float locMult = 1.0f;
            byte hitLocation = 1;  // Torso (default)

            // 4. Crit: 1d100 + weaponCritMod + dex/int crit bonus >= 100
            // DEX даёт +1% крита за каждые 2 ед. сверх 10 (+2.5% за тир); INT даёт +1% за каждые 5 ед. сверх 10
            int critRoll = Random.Range(1, 101);
            int statCritBonus = ResolveStatCritBonus(attacker);
            bool isCrit = (critRoll + source.GetCritModifier() + statCritBonus) >= BaseCritThreshold;
            float critMult = isCrit ? ResolveCritMultiplier(attacker) : 1.0f;

            // 5. Skill multiplier: учитывает сам кастуемый навык, изученные боевые навыки и тактический бонус INT
            float skillMult = ResolveSkillMultiplier(attacker, source, skillCfg);

            // 6. Pre-defense damage
            int preDefense = Mathf.RoundToInt(baseAttack * locMult * critMult * skillMult);

            // 7. Defense (armor × typeMultiplier)
            int totalArmor = defender.GetArmorDefense();
            float armorMult = dmgType.ArmorMultiplier();
            int effectiveDefense = Mathf.RoundToInt(totalArmor * armorMult);

            // 8. Final
            int final = Mathf.Max(0, preDefense - effectiveDefense);

            return new DamageResult
            {
                baseAttack = baseAttack,
                diceRoll = roll,
                strengthContribution = statContribution,
                baseContribution = baseContribution,
                locMult = locMult,
                critMult = critMult,
                skillMult = skillMult,
                hitChance = hitChance,
                preDefenseDamage = preDefense,
                effectiveDefense = effectiveDefense,
                finalDamage = final,
                isCrit = isCrit,
                isHit = true,
                hitLocation = hitLocation,
                damageType = dmgType,
                attackerId = attackerId,
                targetId = targetId,
                sourceId = sourceId,
                attackerPosition = attacker.GetPosition(),
                targetPosition = defender.GetPosition(),
            };
        }

        /// <summary>
        /// Определяет вклад профильной характеристики (STR / DEX / INT) для данной атаки или навыка.
        /// Силовое мили → STR; кинжалы/копья → 70% DEX + 30% STR; стрелковое → DEX;
        /// антиграв/взрывчатка/мезий и INT-навыки → INT (или гибрид STR/DEX + INT).
        /// </summary>
        private static int ResolveStatContribution(
            IAttacker attacker,
            IDamageSource source,
            SkillNodeConfig skill,
            out int activeSkillFlatBonus)
        {
            activeSkillFlatBonus = 0;
            int str = attacker.GetStrength();
            int dex = attacker.GetDexterity();
            int intel = attacker.GetIntelligence();

            // Если кастуется конкретный боевой навык — учитываем его профильный StatType и прямой бонус
            if (skill != null)
            {
                if (skill.effects != null && skill.effects.Length > 0)
                {
                    float flatSum = 0f;
                    StatType primaryStat = skill.effects[0].statType;
                    for (int i = 0; i < skill.effects.Length; i++)
                    {
                        if (skill.effects[i].type == SkillEffect.Type.StatMod && skill.effects[i].floatValue > 0f)
                            flatSum += skill.effects[i].floatValue;
                    }
                    activeSkillFlatBonus = Mathf.RoundToInt(flatSum);

                    switch (primaryStat)
                    {
                        case StatType.Dexterity:
                            // Для ближнего боя на DEX (кинжал, копьё, точный удар) добавляем 25% бонуса STR сверх 10
                            if (skill.discipline == CombatDiscipline.Melee || skill.discipline == CombatDiscipline.Combat)
                                return Mathf.RoundToInt(dex + Mathf.Max(0, str - 10) * 0.25f);
                            return dex;
                        case StatType.Intelligence:
                            // Для гранат/антиграва/ловушек: основа INT + 25% бонуса DEX сверх 10 (точность броска/наведения)
                            return Mathf.RoundToInt(intel + Mathf.Max(0, dex - 10) * 0.25f);
                        case StatType.Strength:
                            return str;
                    }
                }

                if (skill.discipline == CombatDiscipline.Ranged)
                {
                    if (skill.subtype == CombatSubtype.Throwables)
                        return Mathf.RoundToInt(intel * 0.7f + dex * 0.3f);
                    return dex;
                }
                if (skill.discipline == CombatDiscipline.Placed)
                    return Mathf.RoundToInt(intel * 0.75f + dex * 0.25f);
            }

            // Обычная атака или навык без явного StatType: определяем по оружию и DamageType
            DamageType dmgType = source.GetDamageType();
            switch (dmgType)
            {
                case DamageType.Ballistic:
                    return dex;
                case DamageType.Antigrav:
                    // Антиграв-клинок / оружие сочетает физическую мощь и знание антиграв-поля
                    return Mathf.RoundToInt(str * 0.5f + intel * 0.5f);
                case DamageType.Explosive:
                    return Mathf.RoundToInt(intel * 0.7f + dex * 0.3f);
                case DamageType.Mesium:
                    return Mathf.RoundToInt(intel * 0.6f + dex * 0.4f);
                default:
                    ulong srcId = source.GetSourceId();
                    if (srcId != 0 && InventoryWorld.Instance != null)
                    {
                        var def = InventoryWorld.Instance.GetItemDefinition((int)srcId);
                        if (def is WeaponItemData w)
                        {
                            if (w.weaponClass == WeaponClass.Dagger)
                                return Mathf.RoundToInt(dex * 0.75f + str * 0.25f);
                            if (w.weaponClass == WeaponClass.Spear)
                                return Mathf.RoundToInt(dex * 0.6f + str * 0.4f);
                            if (w.handling == WeaponHandling.Ranged)
                                return dex;
                        }
                    }
                    return str;
            }
        }

        private static int ResolveModuleWeaponDamageBonus(IAttacker attacker)
        {
            if (!attacker.IsPlayer() || EquipmentWorld.Instance == null) return 0;
            EquipmentWorld.Instance.GetModuleEffectBonuses(
                attacker.GetAttackerId(), out float weaponDmg, out _, out _);
            return Mathf.RoundToInt(weaponDmg);
        }

        private static int ResolveStatCritBonus(IAttacker attacker)
        {
            int dexBonus = Mathf.Max(0, (attacker.GetDexterity() - 10) / 2);
            int intBonus = Mathf.Max(0, (attacker.GetIntelligence() - 10) / 5);
            return Mathf.Clamp(dexBonus + intBonus, 0, 45);
        }

        private static float ResolveCritMultiplier(IAttacker attacker)
        {
            // Интеллект (знание уязвимых точек) усиливает критический урон: +0.05x за тир INT (до 2.5x)
            float intBonus = Mathf.Clamp((attacker.GetIntelligence() - 10) * 0.01f, 0f, 0.5f);
            return CritMultiplier + intBonus;
        }

        private static float ResolveSkillMultiplier(IAttacker attacker, IDamageSource source, SkillNodeConfig activeSkill)
        {
            float mult = WeaponDamageSource.ComputeSkillMultiplierForAttack(
                attacker.GetAttackerId(), source, activeSkill);

            // Интеллект даёт тактическое усиление при использовании активных боевых навыков (+2% за тир INT)
            if (activeSkill != null)
            {
                float intSkillBonus = Mathf.Clamp((attacker.GetIntelligence() - 10) * 0.004f, 0f, 0.40f);
                mult *= (1.0f + intSkillBonus);
            }
            return mult;
        }
    }
}
