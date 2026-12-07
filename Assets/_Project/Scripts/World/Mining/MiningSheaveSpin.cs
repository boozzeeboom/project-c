using UnityEngine;

namespace ProjectC.World.Mining
{
    /// <summary>T-MINE-GEN01: вращение шкива оголовка шахты. Ось — локальная Z.</summary>
    public class MiningSheaveSpin : MonoBehaviour
    {
        [SerializeField] private float degreesPerSecond = 40f;

        private void Update()
        {
            transform.Rotate(0f, 0f, degreesPerSecond * Time.deltaTime, Space.Self);
        }
    }
}
