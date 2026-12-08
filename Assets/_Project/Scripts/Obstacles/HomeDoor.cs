using UnityEngine;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 빌라 현관문(도어락) 도착 판정. 여기까지 비틀거리며 오면 귀가 성공이다.
    /// 문이 향한 방향(transform.forward)이 곧 플레이어가 서 있는 쪽이므로,
    /// 코스가 어느 방향으로 끝나든 문 로컬 좌표로 정면 거리를 잰다.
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

            // 문은 스케일이 다른 큐브라 InverseTransformPoint를 쓰면 거리가 왜곡된다.
            // 정규화된 문의 forward/right로 정면 거리와 좌우 폭을 잰다.
            Vector3 toPlayer = _player.BodyPosition - transform.position;
            toPlayer.y = 0f;

            float ahead = Vector3.Dot(toPlayer, transform.forward);
            if (ahead > reachDistance || ahead < -1.6f) return;
            if (Mathf.Abs(Vector3.Dot(toPlayer, transform.right)) > lateralRange) return;

            _completed = true;
            _player.EndRound(true, "Made it home!");
        }
    }
}
