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
    public sealed class PrototypeDummy : MonoBehaviour, IPunchable
    {
        [Header("맞았을 때")]
        [SerializeField, Min(0f)] private float impulseMultiplier = 1.4f;
        [SerializeField, Min(0f)] private float tumbleTorque = 6f;
        [SerializeField, Min(0f)] private float getUpDelay = 1.8f;
        [SerializeField, Min(0.1f)] private float getUpDuration = 0.7f;

        [Header("서 있을 때")]
        [SerializeField, Min(0f)] private float idleSwayDegrees = 9f;
        [SerializeField, Min(0f)] private float idleSwaySpeed = 1.3f;

        private Rigidbody _body;
        private CharacterVisual _visual;
        private float _downTimer;
        private bool _down;
        private float _phase;

        public int LocalHits { get; private set; }
        public static int TotalHits { get; private set; }

        public void Configure(CharacterVisual visualRef, float phase)
        {
            _visual = visualRef;
            _phase = phase;
        }

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            if (_visual == null) _visual = GetComponentInChildren<CharacterVisual>();
            if (Mathf.Approximately(_phase, 0f)) _phase = UnityEngine.Random.value * 10f;
        }

        private void Update()
        {
            if (_visual == null) return;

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

            if (_body != null)
            {
                _body.isKinematic = false;
                _body.constraints = RigidbodyConstraints.None;
                _body.AddForceAtPosition(impulse * impulseMultiplier, hitPoint, ForceMode.Impulse);
                _body.AddTorque(UnityEngine.Random.insideUnitSphere * tumbleTorque, ForceMode.Impulse);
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

        private IEnumerator GetUpRoutine()
        {
            yield return new WaitForSeconds(getUpDelay);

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
            if (_body != null)
            {
                _body.isKinematic = false;
                _body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
                _body.linearVelocity = Vector3.zero;
                _body.angularVelocity = Vector3.zero;
            }

            _down = false;
            _downTimer = 0f;
        }
    }
}
