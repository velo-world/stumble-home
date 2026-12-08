using System.Collections;
using UnityEngine;
using Velo.StumbleHome.Core;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 때리기/밀치기 테스트용 더미 취객. 맞으면 날아가 굴러다니다가 일어난다.
    /// Phase 3에서 실제 취객 AI로 교체된다.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class PrototypeDummy : MonoBehaviour, IPunchable, IHeavyBody, IKnockdownable, IKnockdownPullable
    {
        [Header("맞았을 때")]
        [SerializeField, Min(0f)] private float impulseMultiplier = 0.7f;
        [SerializeField, Min(0f)] private float tumbleTorque = 2.4f;
        [SerializeField, Min(0f)] private float getUpDelay = 1.8f;
        [SerializeField, Min(0.1f)] private float getUpDuration = 0.7f;
        [Tooltip("와사바리에 목이 잡힌 직후 잡은 쪽으로 끌려오는 가속도(m/s²).")]
        [SerializeField, Min(0f)] private float wasaBariDragAcceleration = 16f;

        [Header("서 있을 때")]
        [SerializeField, Min(0f)] private float idleSwayDegrees = 9f;
        [SerializeField, Min(0f)] private float idleSwaySpeed = 1.3f;

        private Rigidbody _body;
        private Collider _rootCollider;
        private CharacterVisual _visual;
        private float _downTimer;
        private bool _down;
        private bool _carried;
        private float _phase;

        public int LocalHits { get; private set; }
        public static int TotalHits { get; private set; }
        public Transform BodyTransform => transform;
        public bool IsCarried => _carried;

        public void Configure(CharacterVisual visualRef, float phase)
        {
            _visual = visualRef;
            _phase = phase;
        }

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _rootCollider = GetComponent<Collider>();
            if (_visual == null) _visual = GetComponentInChildren<CharacterVisual>();
            if (Mathf.Approximately(_phase, 0f)) _phase = UnityEngine.Random.value * 10f;

            if (_body != null)
            {
                _body.linearDamping = 1.8f;
                _body.angularDamping = 5.5f;
            }
        }

        private void Update()
        {
            if (_visual == null) return;

            if (_carried)
            {
                // 업혀 있는 동안엔 축 늘어져 운반자를 따라간다.
                _visual.FallBlend = 0.55f;
                _visual.Balance = 0.35f;
                _visual.Locomotion = 0f;
                _visual.SpinAngle = 0f;
                return;
            }

            if (_down)
            {
                _downTimer += Time.deltaTime;
                _visual.FallBlend = 1f;
                _visual.Locomotion = 0f;
                return;
            }

            float t = Time.time * idleSwaySpeed + _phase;
            _visual.FallBlend = 0f;
            _visual.Balance = Mathf.Sin(t) * (idleSwayDegrees / 26f);
            _visual.Locomotion = 0f;
            _visual.SpinAngle = 0f;
        }

        public void ReceivePunch(Vector3 impulse, Vector3 hitPoint, GameObject source, float amount)
        {
            LocalHits++;
            TotalHits++;

            Vector3 flatImpulse = new Vector3(impulse.x, Mathf.Min(impulse.y, 1.6f), impulse.z);
            Vector3 toppleAxis = Vector3.Cross(Vector3.up, flatImpulse.sqrMagnitude > 0.01f ? flatImpulse.normalized : Vector3.forward);

            if (_visual != null)
            {
                if (_rootCollider != null) _rootCollider.enabled = false;
                if (_body != null)
                {
                    _body.linearVelocity = Vector3.zero;
                    _body.angularVelocity = Vector3.zero;
                    _body.isKinematic = true;
                }

                if (!_visual.IsRagdollActive)
                {
                    _visual.EnableRagdoll(flatImpulse * 0.22f, toppleAxis * 3.2f);
                }
                _visual.AddPelvisImpulse(flatImpulse * 2.8f);
                _visual.AddPelvisTorque(toppleAxis * (tumbleTorque * 0.8f));
            }
            else if (_body != null)
            {
                _body.isKinematic = false;
                _body.constraints = RigidbodyConstraints.None;
                _body.AddForceAtPosition(flatImpulse * impulseMultiplier, hitPoint, ForceMode.Impulse);
                _body.AddTorque(toppleAxis * (tumbleTorque * 1.15f), ForceMode.Impulse);
            }

            if (!_down) StartCoroutine(GetUpRoutine());
            _down = true;
            _downTimer = 0f;
        }

        /// <summary>경찰 테이저건에 맞았을 때. 감전되며 쓰러진다.</summary>
        public void ApplyTaserShock(float duration)
        {
            float strength = Mathf.Clamp(duration, 0.5f, 5f) * 0.8f;
            Vector3 impulse = new Vector3(Random.Range(-strength, strength), 2.2f, Random.Range(-strength, strength));
            ReceivePunch(impulse, transform.position + Vector3.up * 1.1f, gameObject, 10f);
        }

        /// <summary>G로 업히기 시작. 물리를 끄고 운반자에게 붙는다.</summary>
        public void BeginCarried(GameObject carrier)
        {
            StopAllCoroutines();
            if (_visual != null && _visual.IsRagdollActive)
            {
                _visual.DisableRagdoll(out _);
            }
            _down = false;
            _downTimer = 0f;
            _carried = true;

            if (_rootCollider != null) _rootCollider.enabled = false;
            if (_body != null)
            {
                _body.isKinematic = true;
                _body.constraints = RigidbodyConstraints.None;
                _body.linearVelocity = Vector3.zero;
                _body.angularVelocity = Vector3.zero;
            }
        }

        public void MoveCarried(Vector3 neckPoint, Quaternion worldRotation)
        {
            if (!_carried) return;
            // 더미 가슴높이(1.15m)만큼 내리면 몸통이 운반자 어께에 걸치고 발은 허공에 뜨는 모양이 된다.
            transform.SetPositionAndRotation(neckPoint + Vector3.down * 1.15f, worldRotation);
        }

        public void DropCarried(Vector3 neckPoint, Quaternion worldRotation)
        {
            if (!_carried) return;
            _carried = false;

            transform.SetPositionAndRotation(neckPoint + Vector3.down * 1.55f, worldRotation);
            ReleasePhysics();
        }

        public void ThrowCarried(Vector3 neckPoint, Quaternion worldRotation, Vector3 impulse)
        {
            if (!_carried) return;
            _carried = false;

            transform.SetPositionAndRotation(neckPoint + Vector3.down * 1.3f, worldRotation);
            ReleasePhysics();
            ReceivePunch(impulse, transform.position + Vector3.up * 1.1f, null, 12f);
        }

        public void ReceiveKnockdown(Vector3 impulse, Vector3 hitPoint, GameObject source, string reason)
        {
            if (_carried) return;
            ReceivePunch(impulse, hitPoint, source, 14f);
        }

        /// <summary>와사바리에 목이 잡힌 직후 — 잡은 쪽으로 잠깐 끌려온다.</summary>
        public void PullToward(Vector3 worldPoint, float deltaTime)
        {
            if (_carried) return;

            if (_down && _visual != null && _visual.IsRagdollActive)
            {
                Vector3 dir = worldPoint - _visual.RagdollWorldPosition;
                dir.y = 0f;
                if (dir.sqrMagnitude < 0.0001f) return;
                _visual.AddPelvisAcceleration(dir.normalized * wasaBariDragAcceleration);
                return;
            }

            if (_body == null || _body.isKinematic) return;

            Vector3 direction = worldPoint - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            direction.Normalize();
            _body.AddForce(direction * wasaBariDragAcceleration, ForceMode.Acceleration);
        }

        private void ReleasePhysics()
        {
            if (_rootCollider != null) _rootCollider.enabled = true;
            if (_body == null) return;
            _body.isKinematic = false;
            _body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _down = false;
            _downTimer = 0f;
        }

        private IEnumerator GetUpRoutine()
        {
            yield return new WaitForSeconds(getUpDelay);

            if (_visual != null && _visual.IsRagdollActive)
            {
                _visual.DisableRagdoll(out Vector3 landedPos);
                if (Physics.Raycast(landedPos + Vector3.up * 1.2f, Vector3.down, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore))
                {
                    landedPos.y = hit.point.y + 0.05f;
                }
                else
                {
                    landedPos.y = transform.position.y;
                }

                transform.SetPositionAndRotation(landedPos, Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
                ReleasePhysics();
                yield break;
            }

            Vector3 startPosition = transform.position;
            Quaternion startRotation = transform.rotation;
            float yaw = transform.eulerAngles.y;

            if (_body != null) _body.isKinematic = true;

            float elapsed = 0f;
            while (elapsed < getUpDuration)
            {
                elapsed += Time.deltaTime;
                float k = Mathf.Clamp01(elapsed / getUpDuration);
                transform.position = Vector3.Lerp(startPosition, new Vector3(startPosition.x, 1.05f, startPosition.z), k);
                transform.rotation = Quaternion.Slerp(startRotation, Quaternion.Euler(0f, yaw, 0f), k);
                yield return null;
            }

            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            ReleasePhysics();
        }
    }
}
