using UnityEngine;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 빌라 현관문(도어락) 도착 판정. 여기까지 비틀거리며 오면 귀가 성공이다.
    /// </summary>
    public sealed class HomeDoor : MonoBehaviour
    {
        [SerializeField, Min(0.5f)] private float reachDistance = 2.4f;
        [SerializeField, Min(0.5f)] private float lateralRange = 3.2f;

        private DrunkPlayerController _player;
        private bool _completed;

        public void Configure(DrunkPlayerController playerRef)
        {
            _player = playerRef;
        }

        private void Update()
        {
            if (_completed) return;

            if (_player == null)
            {
                _player = Object.FindFirstObjectByType<DrunkPlayerController>();
                return;
            }

            if (_player.IsRoundOver) return;

            Vector3 body = _player.BodyPosition;
            float ahead = transform.position.z - body.z;
            if (ahead > reachDistance || ahead < -1.6f) return;
            if (Mathf.Abs(body.x - transform.position.x) > lateralRange) return;

            _completed = true;
            _player.EndRound(true, "Made it home!");
        }
    }
}
