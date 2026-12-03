using UnityEngine;

namespace ProjectC.World.NpcPrimum
{
    /// <summary>Пол модели NPC для подбора имени/определения. Child — нейтральный пул.</summary>
    public enum PrimumNpcModelGender
    {
        Male = 0,
        Female = 1,
        Neutral = 2
    }

    /// <summary>
    /// T-NAME01: пол модели по имени FBX. Проверяем Female раньше Male:
    /// в строке "Female" есть подстрока "male".
    /// </summary>
    public static class PrimumNpcModelGenderUtil
    {
        public static PrimumNpcModelGender Resolve(GameObject model)
        {
            if (model == null) return PrimumNpcModelGender.Neutral;
            string name = model.name;

            if (name.IndexOf("Female", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Woman", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Auntie", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return PrimumNpcModelGender.Female;

            if (name.IndexOf("Male", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return PrimumNpcModelGender.Male;

            return PrimumNpcModelGender.Neutral;
        }
    }
}
