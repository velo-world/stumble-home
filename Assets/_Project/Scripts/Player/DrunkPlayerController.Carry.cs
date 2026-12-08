using UnityEngine;
using Velo.StumbleHome.Core;

namespace Velo.StumbleHome.Player
{
    /// <summary>
    /// 사람 들기·업기·내리기·던지기와 순간이동.
    /// 업힌 몸은 진짜 시뮬레이션 대신 운반자 골반 기준점에 단단히 붙여 옮긴다(겹침·부들거림 없음).
    /// 붙이는 동안 콜라이더를 끄고, 놓는 순간 잠깐 서로 무시한 뒤 원래대로 돌린다.
    /// </summary>
    public sealed partial class DrunkPlayerController
    {
        private float _carryCollisionTimer;

        /// <summary>업기 충돌 무시 시간이 끝나면 서로 부딪히게 되돌린다.</summary>
        private void TickCarry(float dt)
        {
            if (_carryCollisionTimer <= 0f) return;

            _carryCollisionTimer -= dt;
            if (_carryCollisionTimer > 0f) return;

            _carryCollisionTimer = 0f;
            if (visual != null && _carriedVisual != null) visual.IgnoreCollisionsWith(_carriedVisual, false);
        }

        /// <summary>G 입력(누름) 한 번으로 업기/내리기를 토글하는 업기 처리.</summary>
        private void UpdateCarry(bool liftPressed, bool vulnerable)
        {
            if (_carriedBody != null && (_carriedTransform == null || !_carriedBody.IsCarried))
            {
                ReleaseCarryLinks();
            }

            if (!liftPressed) return;

            // 업고 있는 중에 다시 누르면 내려놓는다.
            if (_carriedBody != null)
            {
                DropCarriedBody();
                return;
            }

            if (vulnerable) return;

            IHeavyBody target = FindHeavyBody();
            if (target == null) return;

            _carriedBody = target;
            _carriedTransform = target.BodyTransform;
            _carriedVisual = FindVisual(_carriedTransform);
            target.BeginCarried(gameObject);

            // 업고 있는 동안 서로 밀어내지 않게 미리 짝을 무시해 둔다(놓을 때 잠깐 유지).
            if (visual != null && _carriedVisual != null) visual.IgnoreCollisionsWith(_carriedVisual, true);
            _carryCollisionTimer = carry.collisionGrace;
        }

        /// <summary>전방 liftRange 안에서 등에 업을 수 있는 상대를 고른다.</summary>
        private IHeavyBody FindHeavyBody()
        {
            Vector3 chest = BodyPosition + Vector3.up * 0.9f;
            Vector3 center = chest + BodyForward * (carry.liftRange * 0.5f);
            float radius = carry.liftRadius + carry.liftRange * 0.45f;
            int count = Physics.OverlapSphereNonAlloc(center, radius, _contactHits, carry.mask, QueryTriggerInteraction.Ignore);

            IHeavyBody best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Collider hit = _contactHits[i];
                if (hit == null || hit.transform.IsChildOf(transform)) continue;

                IHeavyBody candidate = hit.GetComponentInParent<IHeavyBody>();
                if (candidate == null || ReferenceEquals(candidate, this)) continue;
                if (candidate.IsCarried || candidate.BodyTransform == null) continue;

                DrunkPlayerController other = candidate as DrunkPlayerController;
                if (other != null && (other._isCarried || other.IsFalling || other.CurrentState == MotionState.RoundOver || other.IsTased)) continue;

                Vector3 flat = candidate.BodyTransform.position - BodyPosition;
                flat.y = 0f;
                float distance = flat.magnitude;
                if (distance > carry.liftRange) continue;
                if (flat.sqrMagnitude > 0.0001f && Vector3.Dot(flat.normalized, BodyForward) < 0.1f) continue;

                if (distance < bestDistance)
                {
                    best = candidate;
                    bestDistance = distance;
                }
            }

            return best;
        }

        /// <summary>업힌 사람의 골반을 매 프레임 운반자 등 위 기준점에 붙여 따라오게 한다.</summary>
        private void UpdateCarriedPose()
        {
            if (_carriedBody == null || _carriedTransform == null)
            {
                ReleaseCarryLinks();
                return;
            }

            if (!_carriedBody.IsCarried)
            {
                ReleaseCarryLinks();
                return;
            }

            _carriedBody.MoveCarried(CarryAnchorPoint(), Quaternion.LookRotation(BodyForward, Vector3.up));
        }

        /// <summary>업힌 사람의 골반이 놓이는 자리 — 내 골반 기준 등 뒤·어깨 높이.</summary>
        private Vector3 CarryAnchorPoint()
        {
            Vector3 forward = BodyForward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            return BodyPosition
                + Vector3.up * carry.anchorOffset.y
                + forward * carry.anchorOffset.z
                + right * carry.anchorOffset.x;
        }

        /// <summary>업기 연결만 끊는다(몸은 그대로 둔다).</summary>
        private void ReleaseCarryLinks()
        {
            _carriedBody = null;
            _carriedTransform = null;
        }

        /// <summary>G를 다시 눌러 업기를 풀었을 때 — 던지지 않고 발이 땅에 닿는 자리에 살짝 내려놓는다.</summary>
        private void DropCarriedBody()
        {
            IHeavyBody body = _carriedBody;
            CharacterVisual bodyVisual = _carriedVisual;
            _carriedBody = null;
            _carriedTransform = null;
            _carriedVisual = null;
            if (body == null) return;

            Vector3 forward = BodyForward;
            Vector3 anchor = BodyPosition + forward * carry.dropForward + Vector3.up * 0.35f;
            anchor.y = GroundAnchorHeight(anchor, BodyPosition.y);

            body.DropCarried(anchor, Quaternion.LookRotation(forward, Vector3.up));

            if (bodyVisual != null && visual != null)
            {
                visual.IgnoreCollisionsWith(bodyVisual, true);
                _carryCollisionTimer = carry.collisionGrace;
            }
        }

        /// <summary>업고 있는 중 좌클릭 — 등 뒤로 집어던진다.</summary>
        private void ThrowCarriedBody()
        {
            IHeavyBody body = _carriedBody;
            CharacterVisual bodyVisual = _carriedVisual;
            _carriedBody = null;
            _carriedTransform = null;
            _carriedVisual = null;
            if (body == null) return;

            Vector3 forward = BodyForward;
            Vector3 behind = -forward;
            Vector3 anchor = BodyPosition + behind * carry.throwBack + Vector3.up * (carry.anchorOffset.y + 0.1f);
            Vector3 impulse = behind * carry.throwForce + Vector3.up * carry.throwLift;

            body.ThrowCarried(anchor, Quaternion.LookRotation(forward, Vector3.up), impulse);
            if (bodyVisual != null && visual != null)
            {
                visual.IgnoreCollisionsWith(bodyVisual, true);
                _carryCollisionTimer = carry.collisionGrace;
            }

            if (_audio != null) _audio.PlayPunch();
        }

        /// <summary>골반 기준점이 땅에서 0.62m 위(발이 지면에 닿는 높이)가 되게 내려놓는다.</summary>
        private static float GroundAnchorHeight(Vector3 anchor, float fallbackHeight)
        {
            if (Physics.Raycast(anchor + Vector3.up * 1.6f, Vector3.down, out RaycastHit hit, 3.6f, ~0, QueryTriggerInteraction.Ignore))
            {
                return hit.point.y + 0.62f;
            }

            return fallbackHeight;
        }

        /// <summary>지정 지점으로 즉시 이동한다. 체크포인트 복귀·낙하 복구에 쓴다.</summary>
        public void TeleportTo(Vector3 position)
        {
            // 업혀 있는 중에 순간이동하면 물리를 되돌려 놓는다(안 그러면 kinematic인 채로 남는다).
            if (_isCarried && visual != null) visual.EndCarriedHold(Vector3.zero);

            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.TeleportRagdoll(position + Vector3.up * 0.6f);
            }
            else if (_controller != null)
            {
                _controller.enabled = false;
                transform.position = position + Vector3.up * 0.2f;
                transform.rotation = Quaternion.identity;
                _controller.enabled = true;
            }

            transform.position = position;
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _state = MotionState.Walking;
            _stateTimer = 0f;
            _stunRemaining = 0f;
            _taserRemaining = 0f;
            _balance = 0f;
            _idleTimer = 0f;
            sprintFatigue = 0f;
            _sprintFatigueGraceTimer = 0f;
            _grabAnchor = null;
            ClearCombatState();
            _isCarried = false;
            _carriedBy = null;
            DropCarriedBody();
        }

        /// <summary>체크포인트 통과 시 부활 지점을 옮긴다.</summary>
        public void SetCheckpoint(Vector3 position)
        {
            _spawnPoint = position;
            _spawnCaptured = true;
        }

        /// <summary>R 키로 마지막 체크포인트에 다시 선다.</summary>
        public void ResetToCheckpoint()
        {
            if (_state == MotionState.RoundOver) return;
            TeleportTo(_spawnPoint);
            _lastFallReason = "Reset to last checkpoint";
            _lastFallTime = Time.time;
        }

        // ─────────────────────────────────────────────────────────────────────
        // 업히는 쪽
        // ─────────────────────────────────────────────────────────────────────

        void IHeavyBody.BeginCarried(GameObject carrier)
        {
            if (_state == MotionState.RoundOver) return;

            DropCarriedBody();

            _isCarried = true;
            _carriedBy = carrier != null ? carrier.transform : null;
            _state = MotionState.Walking;
            _stateTimer = 0f;
            _stunRemaining = 0f;
            _taserRemaining = 0f;
            _grabAnchor = null;
            _balance = 0f;
            _idleTimer = 0f;
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            ClearCombatState();

            if (visual != null)
            {
                visual.SetActiveControl(Vector3.zero, BodyForward, 0f, 0f);
                visual.BeginCarriedHold();
            }
        }

        void IHeavyBody.MoveCarried(Vector3 anchor, Quaternion worldRotation)
        {
            if (!_isCarried || visual == null) return;

            Vector3 smoothed = visual.SmoothCarryAnchor(anchor, carry.followStiffness);
            visual.MoveRagdollRoot(smoothed, worldRotation);
            visual.ApplyCarriedPose(worldRotation);
        }

        void IHeavyBody.DropCarried(Vector3 anchor, Quaternion worldRotation)
        {
            if (!_isCarried) return;

            _isCarried = false;
            _carriedBy = null;
            _state = MotionState.Walking;
            _stateTimer = 0f;
            _balance = 0.3f;
            _idleTimer = 0f;
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;

            if (visual != null)
            {
                visual.EndCarriedHold(Vector3.zero);
                visual.TeleportRagdoll(anchor);
                visual.ApplyCarriedPose(worldRotation);
            }
        }

        void IHeavyBody.ThrowCarried(Vector3 anchor, Quaternion worldRotation, Vector3 impulse)
        {
            if (!_isCarried) return;

            _isCarried = false;
            _carriedBy = null;

            // 던지는 순간의 기본 속도는 충격량보다 작게 — 판을 띄우듯 날빠지게
            if (visual != null)
            {
                visual.EndCarriedHold(impulse * 0.3f);
                visual.TeleportRagdoll(anchor);
            }

            KnockDown("Thrown over the shoulder", impulse, anchor + Vector3.up * 0.4f);

            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.AddPelvisImpulse(impulse * 2.5f);
                visual.AddPelvisTorque(new Vector3(
                    UnityEngine.Random.Range(-6f, 6f),
                    UnityEngine.Random.Range(-4f, 4f),
                    UnityEngine.Random.Range(-6f, 6f)));
            }
        }
    }
}
