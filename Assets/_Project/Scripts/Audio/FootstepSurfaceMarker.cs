using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// Явная метка поверхности для шагов. Вешается на коллайдер (или его предка),
    /// если материал/принадлежность к кораблю не позволяют определить поверхность автоматически.
    /// </summary>
    [DisallowMultipleComponent]
    public class FootstepSurfaceMarker : MonoBehaviour
    {
        [SerializeField] private FootstepSurfaceType _surface = FootstepSurfaceType.Metal;

        public FootstepSurfaceType Surface => _surface;
    }
}
