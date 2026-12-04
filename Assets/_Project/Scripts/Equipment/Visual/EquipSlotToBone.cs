// Project C: Equipment Visual System — Phase 2 (2026-06-29)
// EquipSlotToBone: единый маппинг EquipSlot → HumanBodyBones для персонажа-гуманоида M.
// По аналогии с NpcVisualApplier (T-NPC-05) — explicit table, не GetComponentInChildren.
//
// Дизайн: docs/Character/EquipmentVisual/00_DESIGN.md §3.3, 01_DATA_MODEL.md §2.
//
// Humanoid skeleton (Kevin Iglesias HumanM_Model, в NetworkPlayer.prefab) — стандартный
// Unity HumanBodyBones. Все 13 EquipSlot мапятся на одну из 54 костей humanoid rig.
// LastBone (54) — sentinel "use default" в ItemData.attachBoneOverride.

using UnityEngine;

namespace ProjectC.Equipment.Visual
{
    /// <summary>
    /// Phase 2: таблица маппинга EquipSlot → HumanBodyBones. Используется
    /// CharacterEquipmentVisualApplier для parent'инга visualPrefab к кости скелета.
    /// </summary>
    /// <remarks>
    /// Анти-restrictive: если Animator не humanoid или кость не найдена — TryGet* возвращает false.
    /// Вызывающий код (CharacterEquipmentVisualApplier) решает что делать (skip / warning).
    /// </remarks>
    public static class EquipSlotToBone
    {
        /// <summary>
        /// Получить Transform кости Animator'а для указанного EquipSlot.
        /// Default маппинг (используется когда ItemData.attachBoneOverride == LastBone).
        /// </summary>
        /// <param name="slot">EquipSlot (Head/Chest/WeaponMain/...)</param>
        /// <param name="animator">Animator персонажа (humanoid обязателен)</param>
        /// <param name="bone">out: Transform кости, null если не найдена</param>
        /// <returns>true если Animator валидный + кость найдена</returns>
        public static bool TryGetBoneTransform(EquipSlot slot, Animator animator, out Transform bone)
        {
            bone = null;
            if (animator == null || !animator.isHuman) return false;

            bone = slot switch
            {
                EquipSlot.Head       => animator.GetBoneTransform(HumanBodyBones.Head),
                EquipSlot.Chest      => GetUpperTorsoBone(animator),                         // грудная клетка (fallback на Spine)
                EquipSlot.Legs       => GetPelvisOrSpineBone(animator),                      // таз (или Spine, если Hips = root арматуры)
                EquipSlot.Feet       => animator.GetBoneTransform(HumanBodyBones.LeftFoot),  // основная нога; меш обычно симметричный
                EquipSlot.Back       => GetUpperTorsoBone(animator),                         // ранец/плащ на грудной клетке
                EquipSlot.Hands      => animator.GetBoneTransform(HumanBodyBones.LeftHand), // перчатки симметричные
                EquipSlot.Accessory1 => GetUpperTorsoBone(animator),                         // оплечье / нагрудный аксессуар
                EquipSlot.Accessory2 => GetPelvisOrSpineBone(animator),                      // поясной аксессуар
                EquipSlot.WeaponMain => animator.GetBoneTransform(HumanBodyBones.RightHand), // основное оружие — правая рука
                EquipSlot.WeaponOff  => animator.GetBoneTransform(HumanBodyBones.LeftHand),  // парное оружие / щит — левая рука
                EquipSlot.Module1    => GetUpperTorsoBone(animator),                         // имплант 1 — на торсе
                EquipSlot.Module2    => GetUpperTorsoBone(animator),
                EquipSlot.Module3    => GetUpperTorsoBone(animator),
                _ => null,
            };
            return bone != null;
        }

        /// <summary>
        /// Получить bone с учётом per-item override.
        /// Если <paramref name="overrideBone"/> != LastBone → используем его (override).
        /// Иначе → default маппинг по EquipSlot.
        /// </summary>
        public static bool TryGetBoneTransformWithOverride(
            EquipSlot slot,
            HumanBodyBones overrideBone,
            Animator animator,
            out Transform bone)
        {
            bone = null;
            if (animator == null || !animator.isHuman) return false;

            if (overrideBone != HumanBodyBones.LastBone)
            {
                if (overrideBone == HumanBodyBones.Hips)
                {
                    bone = GetPelvisOrSpineBone(animator);
                    return bone != null;
                }
                if (overrideBone == HumanBodyBones.Chest)
                {
                    bone = GetUpperTorsoBone(animator);
                    return bone != null;
                }
                bone = animator.GetBoneTransform(overrideBone);
                return bone != null;
            }

            return TryGetBoneTransform(slot, animator, out bone);
        }

        /// <summary>
        /// Возвращает кость грудной клетки (Chest), либо Spine если Chest не замаплена в аватаре.
        /// </summary>
        public static Transform GetUpperTorsoBone(Animator animator)
        {
            if (animator == null) return null;
            Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            return chest != null ? chest : animator.GetBoneTransform(HumanBodyBones.Spine);
        }

        /// <summary>
        /// На ригах вроде 1_5.fbx объект арматуры B-hips замаплен как Hips, но находится на земле (y=0)
        /// с поворотом -90° по X и localScale=100. В этом случае реальной костью таза/поясницы служит Spine.
        /// </summary>
        public static Transform GetPelvisOrSpineBone(Animator animator)
        {
            if (animator == null) return null;
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            if (hips == null) return spine;
            if (spine != null && IsArmatureRootHips(animator.transform, hips, spine))
            {
                return spine;
            }
            return hips;
        }

        public static bool IsArmatureRootHips(Transform animatorRoot, Transform hips, Transform spine)
        {
            if (hips == null || spine == null) return false;
            if (Mathf.Abs(hips.localScale.x) > 10f) return true;
            float rootY = animatorRoot != null ? animatorRoot.position.y : 0f;
            float hipsRelY = Mathf.Abs(hips.position.y - rootY);
            float spineRelY = Mathf.Abs(spine.position.y - rootY);
            return hipsRelY < 0.25f && spineRelY > 0.5f;
        }
    }
}
