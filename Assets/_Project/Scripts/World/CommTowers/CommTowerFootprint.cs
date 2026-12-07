// CommTowerFootprint.cs (T-COMMT10)
// Радиус пятна башни для цоколя и коллизии. Габарит префаба у башен с
// растяжками (05, 09) включает якоря и в разы больше самой базы, поэтому
// ширину цоколя берём отсюда, а не из Renderer.bounds.

using UnityEngine;

namespace ProjectC.World.CommTowers
{
    [DisallowMultipleComponent]
    public sealed class CommTowerFootprint : MonoBehaviour
    {
        [Tooltip("Полуширина пятна базы, м (радиус описанной площадки).")]
        [Min(4f)] [SerializeField] private float _radius = 20f;

        public float Radius => _radius;

        public void SetRadius(float radius)
        {
            _radius = Mathf.Max(4f, radius);
        }
    }
}
