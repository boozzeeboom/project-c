// Project C: Real-Time Combat Engine — T-RTC04 + T-CB03
// WeaponDamageSource: IDamageSource adapter для WeaponItemData (T-CB03).
// Design: docs/Character/Skills/real-time-combat/60_NEXT_STEPS_T-CB01.md §2.3.
//
// До T-CB07 — GetSkillMultiplier возвращает 1.0 (навыки не подключены).
// После T-CB07 — читает SkillsWorld.GetLearnedSkillIds, накапливает mult из
// SkillEffect (type=StatMod, multiplier>0) — без cap per 2.18.
//
// До T-CB06 — GetArmorMult (в DamageCalculator) = 1.0 (default Physical/Ballistic).
// TODO (post T-CB06): GetArmorMult в PlayerTarget читает armorDefense.

using ProjectC.Combat.Core;

namespace ProjectC.Combat
{
    /// <summary>
    /// IDamageSource adapter для <see cref="ProjectC.Equipment.WeaponItemData"/>.
    /// Создаётся в <see cref="PlayerAttacker.RebuildSources"/> при equip оружия.
    /// </summary>
    public sealed class WeaponDamageSource : IDamageSource
    {
        private readonly ICombatDamageProvider _provider;
        private readonly ulong _sourceId;
        private readonly ulong _ownerClientId;

        public WeaponDamageSource(ICombatDamageProvider provider, ulong sourceId, ulong ownerClientId = ulong.MaxValue)
        {
            _provider = provider;
            _sourceId = sourceId;
            _ownerClientId = ownerClientId;
        }

        public ulong GetSourceId() => _sourceId;
        public DamageType GetDamageType() => _provider.GetDamageType();
        public DamageDice GetDamageDice() => _provider.GetDamageDice();

        public int GetBaseDamage()
        {
            int baseDmg = _provider.GetBaseDamage();
            if (_ownerClientId != ulong.MaxValue && ProjectC.Quests.QuestWorld.Instance != null &&
                ProjectC.Quests.QuestWorld.Instance.TryGetPlayerUpgradedItem(_ownerClientId, (int)_sourceId, out var upg) &&
                upg != null)
            {
                return UnityEngine.Mathf.Max(baseDmg, upg.finalStats.damage);
            }
            return baseDmg;
        }

        public int GetCritModifier()
        {
            int baseCrit = _provider.GetCritModifier();
            if (_ownerClientId != ulong.MaxValue && ProjectC.Quests.QuestWorld.Instance != null &&
                ProjectC.Quests.QuestWorld.Instance.TryGetPlayerUpgradedItem(_ownerClientId, (int)_sourceId, out var upg) &&
                upg != null)
            {
                return UnityEngine.Mathf.Max(baseCrit, upg.finalStats.critChance);
            }
            return baseCrit;
        }

        public float GetRange()
        {
            float baseRange = _provider.GetRange();
            if (_ownerClientId != ulong.MaxValue && ProjectC.Quests.QuestWorld.Instance != null &&
                ProjectC.Quests.QuestWorld.Instance.TryGetPlayerUpgradedItem(_ownerClientId, (int)_sourceId, out var upg) &&
                upg != null && upg.finalStats.rangeMilli > 0)
            {
                return UnityEngine.Mathf.Max(baseRange, upg.finalStats.rangeMilli / 1000f);
            }
            return baseRange;
        }

        public string GetDisplayName()
        {
            if (_ownerClientId != ulong.MaxValue && ProjectC.Quests.QuestWorld.Instance != null &&
                ProjectC.Quests.QuestWorld.Instance.TryGetPlayerUpgradedItem(_ownerClientId, (int)_sourceId, out var upg) &&
                upg != null && !string.IsNullOrEmpty(upg.displayName))
            {
                return upg.displayName;
            }
            return _provider.GetDisplayName();
        }

        /// <summary>
        /// Cooldown per damage dice tier (per design):
        ///   d4/d6 → 1.0s
        ///   d8/d10 → 1.5s
        ///   d12/d20 → 2.5s
        /// </summary>
        public float GetCooldownSeconds() => _provider.GetDamageDice() switch
        {
            DamageDice.d4 or DamageDice.d6 => 1.0f,
            DamageDice.d8 or DamageDice.d10 => 1.5f,
            DamageDice.d12 or DamageDice.d20 => 2.5f,
            _ => 1.0f,
        };

        /// <summary>
        /// T-CB07 hook: skillMult = product(1.0 + eff.multiplier) для всех StatMod-эффектов
        /// изученных навыков атакующего. Без cap per answer 2.18.
        /// </summary>
        public float GetSkillMultiplier(ulong attackerId)
        {
            return ComputeSkillMultiplierForAttack(attackerId, this, null);
        }

        /// <summary>
        /// Вычисляет боевой множитель навыков для атаки (учитывает кастуемый активный навык
        /// и изученные навыки соответствующей боевой дисциплины, исключая защитные/социальные).
        /// </summary>
        public static float ComputeSkillMultiplierForAttack(
            ulong attackerId,
            IDamageSource source,
            ProjectC.Skills.SkillNodeConfig activeSkill)
        {
            float mult = 1.0f;

            // 1. Если кастуется активный навык — его собственный multiplier применяется всегда
            if (activeSkill != null && activeSkill.effects != null)
            {
                for (int i = 0; i < activeSkill.effects.Length; i++)
                {
                    var eff = activeSkill.effects[i];
                    if (eff.type == ProjectC.Skills.SkillEffect.Type.StatMod && eff.multiplier > 0f)
                        mult *= (1.0f + eff.multiplier);
                }
            }

            var sw = ProjectC.Skills.SkillsWorld.Instance;
            if (sw == null) return mult;
            var learned = sw.GetLearnedSkillIds(attackerId);
            if (learned == null || learned.Count == 0) return mult;

            bool isRanged = (activeSkill != null && activeSkill.discipline == ProjectC.Skills.CombatDiscipline.Ranged)
                            || (source != null && source.GetRange() >= 3.0f);

            foreach (var skillId in learned)
            {
                if (activeSkill != null && skillId == activeSkill.skillId) continue; // уже учтён выше
                if (!sw.TryGetSkill(skillId, out var skill) || skill == null) continue;
                if (skill.category != ProjectC.Skills.SkillCategory.Combat) continue;
                if (skill.discipline == ProjectC.Skills.CombatDiscipline.Defense) continue; // защита идёт в броню

                // Для обычных и профильных ударов учитываем пассивные навыки и мастерство подходящей дисциплины
                if (skill.isActive && activeSkill != null && skill.discipline != ProjectC.Skills.CombatDiscipline.Combat)
                    continue;
                if (isRanged && skill.discipline == ProjectC.Skills.CombatDiscipline.Melee)
                    continue;
                if (!isRanged && skill.discipline == ProjectC.Skills.CombatDiscipline.Ranged)
                    continue;

                if (skill.effects == null) continue;
                foreach (var eff in skill.effects)
                {
                    if (eff.type == ProjectC.Skills.SkillEffect.Type.StatMod && eff.multiplier > 0f)
                    {
                        mult *= (1.0f + eff.multiplier);
                    }
                }
            }
            // T-COMP03: «Урон» от активных компаньонов атакующего (0, если нет инвентаря).
            if (attackerId != ulong.MaxValue)
                mult *= ProjectC.Companions.CompanionBonusService.GetPlayerBonuses(attackerId).DamageMult;

            return mult;
        }
    }
}
