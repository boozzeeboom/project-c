using UnityEngine;

namespace ProjectC.Core
{
    /// <summary>
    /// T-JITTER-NPC (29.11): держит ЛОКАЛЬНЫЕ координаты визуалов NPC маленькими.
    ///
    /// Причина: humanoid-скиннинг Unity деградирует, когда в цепочке трансформов меша есть
    /// большие числа. Замер (эдитор, одна и та же модель/клип/кадр, дельта вершин за кадр):
    ///   • вся цепочка на 40 км (как было у персонажа до Floating Origin) — mean 3.19 мм, max 14.09 мм;
    ///   • контейнер на -39936, ребёнок local +40062 (нынешняя схема после FO) — mean 0.79 мм, max 5.69 мм;
    ///   • контейнер рядом с содержимым, ребёнок local ~0 — mean 0.48 мм, max 1.45 мм.
    /// Floating Origin двигает КОРНИ сцен, поэтому у контейнеров, которые сами стоят в 40 км от корня,
    /// дети остаются на ~40 км в его системе — и меш «дрожит» на 1–6 мм/кадр.
    ///
    /// Решение: контейнер ставим пивотом к его содержимому, а детям возвращаем прежнее МИРОВОЕ
    /// положение, поэтому их localPosition становится маленьким. Дальше контейнер едет вместе с
    /// миром (FO сдвигает его так же, как двигал раньше), и локальные координаты остаются малыми.
    /// Мировое положение ни одного NPC не меняется.
    /// </summary>
    public static class NpcRenderLocalizer
    {
        /// <summary>Local дальше 1 км от родителя — заведомо «дальняя» схема, которую надо перепивотить.</summary>
        private const float LargeLocalSqr = 1000f * 1000f;

        private static readonly System.Collections.Generic.HashSet<Transform> Done =
            new System.Collections.Generic.HashSet<Transform>();

        /// <summary>Один раз на контейнер: контейнер — в центр детей, дети сохраняют мировое положение.</summary>
        public static bool EnsureLocalFrame(Transform container)
        {
            if (container == null) return false;
            if (!Done.Add(container)) return false;
            return RelocalizeToCentroid(container);
        }

        /// <summary>
        /// Вызывается по NPC: если он сам стоит далеко от родителя (40 км), перепивотить родителя.
        /// Так срабатывает только «дальняя» схема; NPC на палубах/в трюмах (малый local) не трогаем.
        /// </summary>
        public static bool EnsureLocalFrameFor(Transform npc)
        {
            if (npc == null) return false;
            Transform parent = npc.parent;
            if (parent == null) return false;
            if (npc.localPosition.sqrMagnitude < LargeLocalSqr) return false;
            return EnsureLocalFrame(parent);
        }

        /// <summary>Пивот контейнера в центр прямых детей; их мировые позиции/повороты сохраняются.</summary>
        public static bool RelocalizeToCentroid(Transform container)
        {
            if (container == null) return false;
            int count = container.childCount;
            if (count == 0) return false;

            var worldPositions = new Vector3[count];
            var worldRotations = new Quaternion[count];
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                Transform child = container.GetChild(i);
                worldPositions[i] = child.position;
                worldRotations[i] = child.rotation;
                sum += worldPositions[i];
            }

            container.position = sum / count;
            for (int i = 0; i < count; i++)
            {
                Transform child = container.GetChild(i);
                if (child != null) child.SetPositionAndRotation(worldPositions[i], worldRotations[i]);
            }
            return true;
        }

        /// <summary>Сброс кэша «уже перепивочено» (пере-спавн толпы, смена тира).</summary>
        public static void Forget(Transform container)
        {
            if (container != null) Done.Remove(container);
        }
    }
}
