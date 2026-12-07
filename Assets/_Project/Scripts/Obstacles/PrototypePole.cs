using UnityEngine;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>전봇대 등 E로 붙잡을 수 있는 고정 오브젝트.</summary>
    public sealed class PrototypePole : MonoBehaviour, Core.IGrabbable
    {
        [SerializeField] private Transform grabPoint;

        public Transform GrabPoint => grabPoint != null ? grabPoint : transform;
    }
}
