using UnityEngine;
using Velo.StumbleHome.Core;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 빌라촌 골목의 '남의 집' 현관문. 마지막 골목에 똑같이 생긴 문 4개 중 진짜 우리 집을
    /// 찾는 구간에서, 가짜 문에 다가가면 경고음과 함께 튕겨 나가 넘어진다.
    /// 문이 향한 방향(transform.forward)이 골목 안쪽이고 transform.right가 문 폭 방향이므로
    /// 옆 벽에 붙은 문에서도 정면 거리와 좌우 폭을 문 로컬 좌표로 잰다.
    /// 진짜 문은 HomeDoor가 맡는다.
    /// </summary>
    public sealed class FakeHomeDoor : MonoBehaviour
    {
        [Tooltip("이 거리 안으로 다가오면 남의 집 판정.")]
        [SerializeField, Min(0.5f)] private float reachDistance = 2.2f;
        [Tooltip("문 중심에서 이 좌우 폭 안에 있으면 문 앞으로 본다.")]
        [SerializeField, Min(0.5f)] private float lateralRange = 2.6f;
        [Tooltip("한 번 튕겨 나온 뒤 다시 반응하기까지의 시간(초).")]
        [SerializeField, Min(0.1f)] private float cooldown = 3f;
        [Tooltip("골목 안쪽으로 밀어내는 힘.")]
        [SerializeField, Min(0f)] private float pushForce = 5.5f;

        private DrunkPlayerController _player;
        private float _nextAllowedTime;

        private void Update()
        {
            if (_player == null)
            {
                _player = Object.FindFirstObjectByType<DrunkPlayerController>();
                return;
            }

            if (_player.IsRoundOver) return;
            if (Time.time < _nextAllowedTime) return;

            Vector3 toPlayer = _player.BodyPosition - transform.position;
            toPlayer.y = 0f;

            float ahead = Vector3.Dot(toPlayer, transform.forward);
            if (ahead > reachDistance || ahead < -1.6f) return;
            if (Mathf.Abs(Vector3.Dot(toPlayer, transform.right)) > lateralRange) return;

            _nextAllowedTime = Time.time + cooldown;
            Vector3 push = transform.forward * pushForce + Vector3.up * 1.2f;

            // 넘어짐 사유가 그대로 HUD 경고 문구가 된다.
            _player.ApplyImpactKnockback(push, "Wrong house!");
            PrototypeAudio.EnsureOn(_player.gameObject).PlayWrongDoor();
        }
    }
}
