using UnityEngine;

namespace ProjectC.Equipment.Visual
{
    /// <summary>
    /// Узел экипировки на SkinnedMeshRenderer (деталь пересекает сустав:
    /// башмак shin/foot/toe, нога thigh/lowerLeg, кисть lowerArm/hand).
    /// Меши — в пространстве тела (bind pose), веса/биндпозы запечены билдером
    /// под мужской и женский скелеты; порядок bones[i] соответствует bindposes мешей.
    /// </summary>
    public class EquipmentSkinMount : MonoBehaviour
    {
        public HumanBodyBones[] bones = new HumanBodyBones[0];
        public HumanBodyBones rootBone = HumanBodyBones.Hips;
        public Mesh maleMesh;
        public Mesh femaleMesh;
    }
}
