using UnityEngine;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.Core
{
    /// <summary>
    /// 3인칭 팔로우 카메라. 마우스로 시점을 돌리고, 취기 단계에 따라 화면을 살짝 기울인다.
    /// 벽에 끼일 때는 대상 쪽으로 당겨 온다(간이 처리).
    /// </summary>
    public sealed class ThirdPersonCamera : MonoBehaviour
    {
        [Header("대상")]
        [SerializeField] private Transform target;
        [SerializeField] private DrunkMeter drunkMeter;

        [Header("위치")]
        [SerializeField, Min(0.1f)] private float distance = 5.8f;
        [SerializeField] private float heightOffset = 2.05f;
        [SerializeField] private float lookAtHeight = 1.0f;
        [SerializeField, Min(0.1f)] private float followSharpness = 14f;

        [Header("벽 회피")]
        [Tooltip("벽에 가려 카메라를 당길 때 유지하는 최소 거리(m).")]
        [SerializeField, Min(0.1f)] private float minWallDistance = 0.6f;
        [Tooltip("장애물이 사라진 뒤 원래 거리로 돌아오는 부드러움(작을수록 천천히).")]
        [SerializeField, Min(0.1f)] private float wallReleaseSharpness = 6f;
        [Tooltip("사람을 업고 있을 때 추종 부드러움 배율(작을수록 몸 흔들림을 덜 탄다).")]
        [SerializeField, Range(0.2f, 1f)] private float carryingFollowScale = 0.75f;

        [Header("시점")]
        [Tooltip("픽셀당 회전 각도(도).")]
        [SerializeField, Min(0.01f)] private float mouseSensitivity = 0.22f;
        [SerializeField] private float pitchMin = -15f;
        [SerializeField] private float pitchMax = 70f;
        [SerializeField] private bool lockCursor = true;

        [Header("취기 연출")]
        [SerializeField, Min(0f)] private float rollAmount = 7f;
        [SerializeField, Min(0.1f)] private float rollSharpness = 3.5f;

        private DrunkPlayerController _playerController;
        private float _yaw;
        private float _pitch = 26f;
        private float _smoothedRoll;
        private float _wallDistance = -1f;

        public Transform Target => target;
        public float MouseSensitivity
        {
            get => mouseSensitivity;
            set
            {
                mouseSensitivity = Mathf.Clamp(value, 0.05f, 1.0f);
                PlayerPrefs.SetFloat("Stumble_MouseSens", mouseSensitivity);
            }
        }

        public void Configure(Transform followTarget, DrunkMeter meter)
        {
            target = followTarget;
            drunkMeter = meter;
            _playerController = target != null ? target.GetComponent<DrunkPlayerController>() : null;
            if (target != null) _yaw = target.eulerAngles.y;
        }

        private void Start()
        {
            if (PlayerPrefs.HasKey("Stumble_MouseSens"))
            {
                mouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat("Stumble_MouseSens"), 0.05f, 1.0f);
            }
            if (target == null)
            {
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                if (player != null) target = player.transform;
            }

            if (_playerController == null && target != null) _playerController = target.GetComponent<DrunkPlayerController>();
            if (drunkMeter == null && target != null) drunkMeter = target.GetComponent<DrunkMeter>();
            if (lockCursor) LockCursor(true);
        }

        private void Update()
        {
            if (!lockCursor) return;

            if (StumbleInput.CancelPressed) LockCursor(false);
            else if (Cursor.lockState != CursorLockMode.Locked && StumbleInput.PunchPressed) LockCursor(true);
        }

        private void LateUpdate()
        {
            if (target == null) return;

            float dt = Time.deltaTime;
            Vector2 mouseDelta = StumbleInput.MouseDelta;
            _yaw += mouseDelta.x * mouseSensitivity;
            _pitch = Mathf.Clamp(_pitch - mouseDelta.y * mouseSensitivity, pitchMin, pitchMax);

            Vector3 followPos = _playerController != null ? _playerController.CameraFocusTarget.position : target.position;
            Quaternion orbit = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 focus = followPos + Vector3.up * lookAtHeight;
            Vector3 desiredPosition = followPos + Vector3.up * heightOffset + orbit * (Vector3.back * distance);

            // 업고 있는 사람은 나와 카메라 사이에 있어도 장애물이 아니다.
            Transform carryRoot = _playerController != null ? _playerController.CurrentCarryTransform : null;
            bool carrying = carryRoot != null;

            // 벽에 끼지 않도록 대상 → 카메라 사이에 장애물이 있으면 당긴다.
            // 플레이어 자신의 CharacterController와 등에 업힌 몸은 후보에서 제외한다.
            Vector3 castDirection = desiredPosition - focus;
            float castDistance = castDirection.magnitude;
            if (castDistance > 0.01f)
            {
                Vector3 castVector = castDirection / castDistance;
                RaycastHit[] hits = Physics.SphereCastAll(focus, 0.25f, castVector, castDistance, ~0, QueryTriggerInteraction.Ignore);
                float nearest = castDistance;
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider hitCollider = hits[i].collider;
                    if (hitCollider == null) continue;

                    Transform hitTransform = hitCollider.transform;
                    if (hitTransform.IsChildOf(target)) continue;
                    if (carryRoot != null && hitTransform.IsChildOf(carryRoot)) continue;

                    IHeavyBody heavy = hitCollider.GetComponentInParent<IHeavyBody>();
                    if (heavy != null && heavy.IsCarried) continue;

                    if (hits[i].distance < nearest) nearest = hits[i].distance;
                }

                if (nearest < castDistance)
                {
                    // 벽을 만나면 빠르게 당기고, 벗어나면 천천히 풀어 화면이 툭 튀지 않게 한다.
                    float wanted = Mathf.Max(minWallDistance, nearest - 0.1f);
                    _wallDistance = _wallDistance < 0f ? wanted : Mathf.Lerp(_wallDistance, wanted, 1f - Mathf.Exp(-18f * dt));
                }
                else
                {
                    _wallDistance = _wallDistance < 0f ? castDistance : Mathf.Lerp(_wallDistance, castDistance, 1f - Mathf.Exp(-wallReleaseSharpness * dt));
                }

                desiredPosition = focus + castVector * Mathf.Min(_wallDistance, castDistance);
            }

            // 업힌 사람의 무게로 몸이 더 흔들리므로 추종을 조금 무디게 해 카메라가 떨리지 않게 한다.
            float follow = followSharpness * (carrying ? carryingFollowScale : 1f);
            transform.position = Vector3.Lerp(transform.position, desiredPosition, 1f - Mathf.Exp(-follow * dt));

            float stagger = drunkMeter != null ? drunkMeter.NormalizedStagger : 0f;
            float targetRoll = Mathf.Sin(Time.time * 1.7f) * rollAmount * stagger;
            _smoothedRoll = Mathf.Lerp(_smoothedRoll, targetRoll, 1f - Mathf.Exp(-rollSharpness * dt));

            Quaternion look = Quaternion.LookRotation(focus - transform.position, Vector3.up);
            transform.rotation = look * Quaternion.Euler(0f, 0f, _smoothedRoll);
        }

        private static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
