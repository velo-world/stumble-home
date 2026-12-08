using UnityEngine;
using Velo.StumbleHome.Core;

namespace Velo.StumbleHome.Player
{
    /// <summary>
    /// 때리기·발차기·와사바리(목감싸 다리걸기)와 피격 반응.
    /// 세 기술 모두 "화면에 보이는 몸 부위가 실제로 상대 몸에 닿았는가"로 판정한다.
    ///   - 때리기: 주먹 반경 안의 상대
    ///   - 발차기: 발이 가장 멀리 뻗는 순간(elapsed = duration × impactPhase)의 실제 발 위치
    ///   - 와사바리: ① 목 높이에서 감아 잡기 → ② 실제 정강이·발 궤적이 상대 발목·정강이에 닿기
    /// 맞은 쪽은 맞은 부위와 골반에 나눠 힘을 받아, 발목이 걸리면 돌아 넘어지고 몸통을 맞으면 밀린다.
    /// </summary>
    public sealed partial class DrunkPlayerController
    {
        /// <summary>맞은 부위(발목·어깨) 관절에 싣는 충격량 배율. 4.5kg짜리 다리가 크게 휘청 나간다.</summary>
        private const float ContactShareAtPoint = 1.1f;

        /// <summary>골반(몸 전체)에 싣는 충격량 배율. 18kg 골반이 밀린다.</summary>
        private const float ContactShareAtBody = 2.2f;

        private Vector3 _wasaBariOrigin;
        private Vector3 _wasaBariFacing = Vector3.forward;
        private Vector3 _wasaBariClinchPoint;

        // ─────────────────────────────────────────────────────────────────────
        // 때리기
        // ─────────────────────────────────────────────────────────────────────

        private void TryPunch()
        {
            if (_punchCooldownRemaining > 0f) return;

            _punchCooldownRemaining = punch.cooldown;
            _spinTimer = punch.spinDuration;
            _spinActive = true;
            if (_audio != null) _audio.PlayPunch();

            Vector3 chest = BodyPosition + Vector3.up * 0.55f;
            Vector3 center = chest + BodyForward * (punch.range * 0.5f);
            int count = Physics.OverlapSphereNonAlloc(center, punch.radius + punch.range * 0.35f, _contactHits, punch.mask, QueryTriggerInteraction.Ignore);

            bool hitSomething = false;
            int struckCount = 0;
            for (int i = 0; i < count; i++)
            {
                Collider hit = _contactHits[i];
                if (hit == null || hit.transform.IsChildOf(transform)) continue;

                Vector3 hitPoint = hit.ClosestPoint(center);
                Vector3 direction = hitPoint - chest;
                if (direction.sqrMagnitude < 0.0001f) direction = BodyForward;
                direction.y = Mathf.Max(direction.y, 0.2f);
                Vector3 impulse = direction.normalized * punch.force;

                IPunchable punchable = hit.GetComponentInParent<IPunchable>();
                if (punchable != null && !ReferenceEquals(punchable, this))
                {
                    // 한 몸에 콜라이더가 여러 개라도 한 번만 맞는다.
                    bool alreadyStruck = false;
                    for (int s = 0; s < struckCount; s++)
                    {
                        if (ReferenceEquals(_struckBuffer[s], punchable)) { alreadyStruck = true; break; }
                    }
                    if (alreadyStruck) continue;
                    if (struckCount < _struckBuffer.Length) _struckBuffer[struckCount++] = punchable;

                    punchable.ReceivePunch(impulse, hitPoint, gameObject, punch.amount);
                    hitSomething = true;
                    continue;
                }

                Rigidbody body = hit.attachedRigidbody;
                if (body != null && !body.isKinematic)
                {
                    body.AddForceAtPosition(impulse, hitPoint, ForceMode.Impulse);
                    hitSomething = true;
                }
            }

            Punched?.Invoke(hitSomething);

            // 원심력 반작용 — 때린 본인도 360도 돌며 넘어질 수 있다.
            float selfFallChance = Mathf.Lerp(punch.selfFallChance, punch.selfFallChanceAtMaxDrunk, SwayScale);
            if (UnityEngine.Random.value < selfFallChance)
            {
                _pendingSelfFallReason = "Punch recoil - went spinning";
                _pendingSelfFall = punch.spinDuration * 0.7f;
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // 발차기 — 무릎 들기 → 뻗기 → 거두기, 판정은 발이 가장 멀리 뻗는 순간
        // ─────────────────────────────────────────────────────────────────────

        private void TickKick(float dt)
        {
            if (!_kickActive) return;

            _kickTimer -= dt;
            float elapsed = kick.duration - Mathf.Max(0f, _kickTimer);

            if (_kickImpactPending && elapsed >= kick.duration * kick.impactPhase)
            {
                ApplyKickImpact();
            }

            if (_kickTimer <= 0f)
            {
                _kickTimer = 0f;
                _kickActive = false;
                _kickImpactPending = false;
            }
        }

        private void TryKick()
        {
            if (_kickCooldownRemaining > 0f) return;

            _kickCooldownRemaining = kick.cooldown;
            _kickTimer = kick.duration;
            _kickActive = true;
            _kickImpactPending = true;
            if (_audio != null) _audio.PlayKick();

            // 취한 상태에서 발차기하다 헛발질·미끄러짐
            float selfFallChance = Mathf.Lerp(kick.selfFallChance, kick.selfFallChanceAtMaxDrunk, SwayScale);
            if (UnityEngine.Random.value < selfFallChance)
            {
                _pendingSelfFallReason = "Kicked too hard - slipped";
                _pendingSelfFall = kick.duration * 0.75f;
            }
        }

        /// <summary>발이 가장 멀리 뻗은 순간 — 실제 발 위치에서만 맞는다.</summary>
        private void ApplyKickImpact()
        {
            _kickImpactPending = false;

            Vector3 foot;
            Vector3 footVelocity;
            if (visual == null || !visual.TryGetKickFoot(out foot, out footVelocity))
            {
                foot = BodyPosition + BodyForward * (walkSpeed * 0.12f) + Vector3.up * 0.35f;
                footVelocity = BodyForward;
            }

            int count = Physics.OverlapSphereNonAlloc(foot, kick.footRadius, _contactHits, kick.mask, QueryTriggerInteraction.Ignore);

            bool hitSomething = false;
            int struckCount = 0;
            for (int i = 0; i < count; i++)
            {
                Collider hit = _contactHits[i];
                if (hit == null || hit.transform.IsChildOf(transform)) continue;

                Vector3 hitPoint = hit.ClosestPoint(foot);
                Vector3 direction = hitPoint - BodyPosition;
                direction.y = 0f;
                if (direction.sqrMagnitude < 0.0004f) direction = BodyForward;
                Vector3 impulse = direction.normalized * kick.force + Vector3.up * kick.lift;

                IPunchable punchable = hit.GetComponentInParent<IPunchable>();
                if (punchable != null && !ReferenceEquals(punchable, this))
                {
                    bool alreadyStruck = false;
                    for (int s = 0; s < struckCount; s++)
                    {
                        if (ReferenceEquals(_struckBuffer[s], punchable)) { alreadyStruck = true; break; }
                    }
                    if (alreadyStruck) continue;
                    if (struckCount < _struckBuffer.Length) _struckBuffer[struckCount++] = punchable;

                    punchable.ReceivePunch(impulse, hitPoint, gameObject, kick.amount);
                    hitSomething = true;
                    if (_audio != null) _audio.PlayImpact();
                    continue;
                }

                Rigidbody body = hit.attachedRigidbody;
                if (body != null && !body.isKinematic)
                {
                    body.AddForceAtPosition(impulse, hitPoint, ForceMode.Impulse);
                    hitSomething = true;
                }
            }

            _lastKickContactPoint = foot;
            _lastContactTime = Time.time;
            Punched?.Invoke(hitSomething);

            // 찬 쪽도 발이 튕겨 나가듯 살짝 뒤로 밀린다.
            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.AddPelvisImpulse(-BodyForward * kick.recoil);
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // 와사바리 — ① 목 감싸기 ② 정강이로 다리 걸기(판정) ③ 끌어내리기
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// 와사바리(목감싸 다리걸기 = 밭다리). 전방의 상대 목을 한쪽 팔로 감아 잡아당기고
        /// 동시에 정강이로 상대 다리를 걸어 넘어뜨린다. 판정은 호스트(시뮬레이션 켜진 쪽)에서만 일어난다.
        /// </summary>
        private void TryWasaBari()
        {
            if (_wasaBariCooldownRemaining > 0f) return;

            _wasaBariCooldownRemaining = sweep.cooldown;
            _wasaBariTimer = sweep.duration;
            _wasaBariActive = true;
            _wasaBariOrigin = BodyPosition;
            _wasaBariFacing = BodyForward;
            _wasaBariClinchPending = true;
            _wasaBariImpactPending = true;
            _wasaBariPullPending = true;
            _wasaBariDragTarget = null;
            _wasaBariDragRemaining = 0f;
            if (_audio != null) _audio.PlayWasaBari();

            // 만취하면 목을 잡다가 자기 발에 걸려 같이 넘어진다(빗나가도 헛발질로 넘어질 수 있다).
            float selfFallChance = Mathf.Lerp(sweep.selfFallChance, sweep.selfFallChanceAtMaxDrunk, SwayScale);
            if (UnityEngine.Random.value < selfFallChance)
            {
                _pendingSelfFallReason = "Wasa-bari - tripped over own legs";
                _pendingSelfFall = sweep.duration * 0.8f;
            }
        }

        private void TickSweep(float dt)
        {
            if (!_wasaBariActive) return;

            _wasaBariTimer -= dt;
            float elapsed = sweep.duration - Mathf.Max(0f, _wasaBariTimer);
            float phase = sweep.duration > 0.01f ? elapsed / sweep.duration : 1f;

            // ① 팔을 뻗어 상대 목을 감아 잡는다. 여기서 못 잡으면 다리도 걸리지 않는다.
            if (_wasaBariClinchPending && phase >= sweep.clinchPhase)
            {
                _wasaBariClinchPending = false;
                ApplySweepClinch();
            }

            // ② 정강이가 상대 다리에 닿는 순간에 넘어뜨린다.
            if (_wasaBariImpactPending && phase >= sweep.impactPhase)
            {
                ApplySweepImpact();
            }

            // ③ 상체·골반을 앞·아래로 실어 끌어내리는 무게를 준다.
            if (_wasaBariPullPending && phase >= sweep.pullPhase)
            {
                _wasaBariPullPending = false;
                if (visual != null && visual.IsActiveRagdollMode)
                {
                    visual.AddPelvisImpulse(_wasaBariFacing * sweep.lungeForce + Vector3.down * sweep.dropForce);
                    visual.AddPelvisTorque(new Vector3(sweep.tumbleTorque, UnityEngine.Random.Range(-0.6f, 0.6f), sweep.tumbleTorque * 0.5f));
                }
            }

            // 목이 잡힌 상대는 짧게 잡은 쪽으로 끌려온다.
            if (_wasaBariDragRemaining > 0f)
            {
                _wasaBariDragRemaining -= dt;
                if (_wasaBariDragTarget is IKnockdownPullable pullable && _wasaBariDragTarget is MonoBehaviour dragTarget && dragTarget != null)
                {
                    pullable.PullToward(BodyPosition, dt);
                }
            }

            if (_wasaBariTimer <= 0f)
            {
                _wasaBariTimer = 0f;
                _wasaBariActive = false;
                _wasaBariDragTarget = null;
                _wasaBariDragRemaining = 0f;
            }
        }

        /// <summary>목 감기 — 상대 목 높이에서만 잡히고, 잡히면 발이 끌려와 정강이 사거리에 든다.</summary>
        private void ApplySweepClinch()
        {
            IKnockdownable target = FindClinchTarget(out Vector3 clinchPoint);
            _wasaBariClinchPoint = clinchPoint;
            if (target == null) return;

            _wasaBariDragTarget = target;
            _wasaBariDragAnchor = _wasaBariOrigin;
            _wasaBariDragRemaining = sweep.dragDuration * 1.4f;
        }

        /// <summary>정강이로 다리 걸기 — 실제 발·정강이 궤적과 상대 다리 축의 거리로 판정한다.</summary>
        private void ApplySweepImpact()
        {
            _wasaBariImpactPending = false;
            if (!FindSweepContact(out IKnockdownable target, out Vector3 contact, out Vector3 shinVelocity))
            {
                // 다리가 상대 다리에 닿지 않았다 — 넘어지는 사람은 없다.
                if (logStateChanges) Debug.Log("[DrunkPlayer] Wasa-bari whiffed - shin never touched the legs", this);
                _wasaBariDragTarget = null;
                _wasaBariDragRemaining = 0f;
                return;
            }

            Vector3 towardSelf = _wasaBariOrigin - contact;
            towardSelf.y = 0f;
            towardSelf = towardSelf.sqrMagnitude > 0.0001f ? towardSelf.normalized : -_wasaBariFacing;

            Vector3 sweepDirection = new Vector3(shinVelocity.x, 0f, shinVelocity.z);
            sweepDirection = sweepDirection.sqrMagnitude > 0.09f ? sweepDirection.normalized : Vector3.Cross(Vector3.up, towardSelf);

            Vector3 impulse = sweepDirection * sweep.sweepForce
                + towardSelf * sweep.pullForce
                + Vector3.up * sweep.sweepLift;

            target.ReceiveKnockdown(impulse, contact, gameObject, "Wasa-bari - leg sweep");

            _wasaBariDragTarget = target;
            _wasaBariDragAnchor = _wasaBariOrigin;
            _wasaBariDragRemaining = sweep.dragDuration;
            _lastSweepContactPoint = contact;
            _lastContactTime = Time.time;

            if (_audio != null) _audio.PlayImpact();
        }

        /// <summary>목을 감을 수 있는 상대를 앞쪽에서 찾는다. 상대 목 높이를 실제 몸 높이에서 잰다.</summary>
        private IKnockdownable FindClinchTarget(out Vector3 clinchPoint)
        {
            Vector3 chest = _wasaBariOrigin + Vector3.up * 1.15f;
            clinchPoint = chest + _wasaBariFacing * (sweep.clinchReach * 0.6f);

            Vector3 center = chest + _wasaBariFacing * (sweep.clinchReach * 0.5f);
            float radius = sweep.clinchRadius + sweep.clinchReach * 0.5f;
            int count = Physics.OverlapSphereNonAlloc(center, radius, _contactHits, sweep.mask, QueryTriggerInteraction.Ignore);

            IKnockdownable best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Collider hit = _contactHits[i];
                if (hit == null || hit.transform.IsChildOf(transform)) continue;

                IKnockdownable candidate = hit.GetComponentInParent<IKnockdownable>();
                if (!IsStrikeable(candidate)) continue;

                Vector3 closest = hit.ClosestPoint(chest);
                Vector3 flat = closest - _wasaBariOrigin;
                flat.y = 0f;
                float distance = flat.magnitude;
                if (distance > sweep.clinchReach) continue;
                if (flat.sqrMagnitude > 0.0001f && Vector3.Dot(flat.normalized, _wasaBariFacing) < 0.35f) continue;

                CharacterVisual victim = FindVisual(hit.transform);
                float neckY;
                if (victim != null)
                {
                    victim.GetBodyAxis(out Vector3 bottom, out Vector3 top);
                    neckY = Mathf.Lerp(bottom.y, top.y, 0.82f);
                }
                else
                {
                    neckY = hit.bounds.center.y + hit.bounds.extents.y * 0.4f;
                }

                if (distance < bestDistance)
                {
                    best = candidate;
                    bestDistance = distance;
                    clinchPoint = new Vector3(closest.x, neckY, closest.z);
                }
            }

            return best;
        }

        /// <summary>
        /// 정강이(무릎~발)가 지나간 자리와 상대 다리 축(발바닥~정강이)이 실제로 닿았는지 본다.
        /// 접촉 높이가 발목·정강이 높이(ankleMin~ankleMax)여야 넘어진다.
        /// </summary>
        private bool FindSweepContact(out IKnockdownable target, out Vector3 contact, out Vector3 shinVelocity)
        {
            target = null;
            contact = _wasaBariOrigin;
            shinVelocity = _wasaBariFacing;

            Vector3 knee;
            Vector3 foot;
            Vector3 previousFoot;
            if (visual == null || !visual.TryGetSweepSegment(out knee, out foot, out shinVelocity))
            {
                knee = _wasaBariOrigin + Vector3.up * 0.42f;
                foot = _wasaBariOrigin + _wasaBariFacing * 0.35f + Vector3.up * 0.16f;
                previousFoot = knee;
                shinVelocity = _wasaBariFacing;
            }
            else
            {
                previousFoot = visual.SweepFootPrevious;
            }

            float bestDistance = float.MaxValue;

            // 정강이(무릎~발)가 지나간 자리
            EvaluateSweepSegment(knee, foot, ref target, ref contact, ref bestDistance);

            // 발이 이번 프레임에 지나온 짧은 구간 (빠른 걷어차기에서 한 프레임에 발이 지나갈 때)
            if ((previousFoot - foot).sqrMagnitude > 0.0004f)
            {
                EvaluateSweepSegment(previousFoot, foot, ref target, ref contact, ref bestDistance);
            }

            return target != null;
        }

        /// <summary>정강이 한 구간이 상대 다리 축에 실제로 닿았는지 보고, 가장 가까운 상대를 남긴다.</summary>
        private void EvaluateSweepSegment(Vector3 from, Vector3 to, ref IKnockdownable target, ref Vector3 contact, ref float bestDistance)
        {
            int count = Physics.OverlapCapsuleNonAlloc(from, to, sweep.shinRadius, _contactHits, sweep.mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider hit = _contactHits[i];
                if (hit == null || hit.transform.IsChildOf(transform)) continue;

                IKnockdownable candidate = hit.GetComponentInParent<IKnockdownable>();
                if (!IsStrikeable(candidate)) continue;

                CharacterVisual victim = FindVisual(hit.transform);
                Vector3 bottom;
                Vector3 top;
                if (victim != null)
                {
                    victim.GetBodyAxis(out bottom, out top);
                }
                else
                {
                    bottom = hit.bounds.center - Vector3.up * hit.bounds.extents.y;
                    top = hit.bounds.center + Vector3.up * hit.bounds.extents.y;
                }

                Vector3 legTop = bottom + Vector3.up * Mathf.Min(sweep.legHeight, Mathf.Max(0.1f, top.y - bottom.y));
                float distance = ContactGeometry.SegmentDistance(from, to, bottom, legTop, out _, out Vector3 onLeg);
                if (distance > sweep.shinRadius) continue;

                // 걸린 높이가 발목·정강이 높이여야 넘어진다(어깨를 스친 건 넘어짐이 아니다).
                float height = onLeg.y - bottom.y;
                if (height < sweep.ankleMin || height > sweep.ankleMax) continue;

                if (distance >= bestDistance) continue;
                bestDistance = distance;
                target = candidate;
                contact = onLeg;
            }
        }

        private bool IsStrikeable(IKnockdownable candidate)
        {
            if (candidate == null || ReferenceEquals(candidate, this)) return false;

            IHeavyBody heavy = candidate as IHeavyBody;
            if (heavy != null && heavy.IsCarried) return false;

            DrunkPlayerController other = candidate as DrunkPlayerController;
            if (other != null && (other._isCarried || other.IsFalling || other.CurrentState == MotionState.RoundOver || other.IsTased)) return false;

            return true;
        }

        private static CharacterVisual FindVisual(Transform body)
        {
            if (body == null) return null;
            CharacterVisual found = body.GetComponentInParent<CharacterVisual>();
            if (found != null) return found;
            return body.GetComponentInChildren<CharacterVisual>();
        }

        /// <summary>넘어지거나 순간이동할 때 진행 중인 기술 상태를 모두 지운다.</summary>
        private void ClearCombatState()
        {
            _wasaBariActive = false;
            _wasaBariTimer = 0f;
            _wasaBariClinchPending = false;
            _wasaBariImpactPending = false;
            _wasaBariPullPending = false;
            _wasaBariDragTarget = null;
            _wasaBariDragRemaining = 0f;
            _kickActive = false;
            _kickTimer = 0f;
            _kickImpactPending = false;
            _spinActive = false;
            _spinTimer = 0f;
            _pendingSelfFall = 0f;
        }

        // ─────────────────────────────────────────────────────────────────────
        // 넘어짐 · 피격
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>넘어진다. 사유는 UI에 표시된다. 맞은 지점을 주면 그 자리를 축으로 돌아 넘어진다.</summary>
        public void KnockDown(string reason, Vector3? hitImpulse = null, Vector3? hitPoint = null)
        {
            if (_state == MotionState.Falling || _state == MotionState.RoundOver) return;

            Vector3 fallVelocity = _horizontalVelocity + Vector3.up * Mathf.Max(0f, _verticalVelocity);
            Vector3 tumbleTorque = hitImpulse.HasValue
                ? ContactTumble(hitImpulse.Value, hitPoint ?? (BodyPosition + Vector3.up * 0.9f))
                : BodyForward * (-_balance * 4.5f) + Vector3.Cross(Vector3.up, BodyForward) * swayTumbleTorque;

            _state = MotionState.Falling;
            _stateTimer = 0f;
            _idleTimer = 0f;
            _balance = 0f;
            // 넘어지면 휘청 게이지를 크게 덜어 즉시 또 자빠지지 않게 한다.
            sprintFatigue = Mathf.Clamp01(sprintFatigueResetAfterFall);
            _sprintFatigueGraceTimer = sprintFatigueGrace;
            _fatiguePumping = false;
            _grabAnchor = null;
            ClearCombatState();
            if (_isCarried && visual != null) visual.EndCarriedHold(Vector3.zero);
            _isCarried = false;
            _carriedBy = null;
            DropCarriedBody();
            _horizontalVelocity *= 0.2f;

            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.SetActiveControl(Vector3.zero, BodyForward, 0f, 2f);
                visual.AddPelvisTorque(tumbleTorque);
            }
            else if (visual != null)
            {
                if (_controller != null) _controller.enabled = false;
                visual.EnableRagdoll(fallVelocity, tumbleTorque);
            }

            _lastFallReason = reason;
            _lastFallTime = Time.time;
            _fallCount++;

            if (_audio != null) _audio.PlayFall();
            Fell?.Invoke(reason);
            if (logStateChanges) Debug.Log($"[DrunkPlayer] Fell: {reason}", this);
        }

        /// <summary>
        /// 맞은 지점과 골반의 지레 거리로 만든 회전. 발목을 걷어차면 발을 축으로 몸이 크게 돌고,
        /// 몸통 한가운데를 맞으면 거의 돌지 않고 그대로 밀린다.
        /// </summary>
        private Vector3 ContactTumble(Vector3 impulse, Vector3 hitPoint)
        {
            Vector3 lever = hitPoint - BodyPosition;
            Vector3 torque = Vector3.Cross(lever, impulse) * contactTumbleScale;
            float magnitude = torque.magnitude;
            if (magnitude > contactTumbleMax && magnitude > 0.0001f) torque *= contactTumbleMax / magnitude;

            if (magnitude < 0.8f)
            {
                Vector3 horizontal = new Vector3(impulse.x, 0f, impulse.z);
                if (horizontal.sqrMagnitude > 0.0001f)
                {
                    torque += Vector3.Cross(Vector3.up, horizontal.normalized) * 1.2f;
                }
            }

            return torque;
        }

        /// <summary>맞은 부위와 골반에 힘을 나눠 싣는다. 부위별 관절이 실제로 반응한다.</summary>
        private void ApplyContactImpulse(Vector3 impulse, Vector3 hitPoint)
        {
            if (visual != null && (visual.IsActiveRagdollMode || visual.IsRagdollActive))
            {
                visual.ApplyImpulseAt(hitPoint, impulse * ContactShareAtPoint);
                visual.AddPelvisImpulse(impulse * ContactShareAtBody);
            }
            else
            {
                AddShove(impulse);
            }
        }

        /// <summary>팀원이 일으켜 줄 때. 지금은 기상 시간을 그대로 쓰고, Phase 2에서 0.5초 부축으로 확장한다.</summary>
        public void ReviveByTeammate()
        {
            if (_state != MotionState.Falling) return;
            BeginGetUp();
        }

        /// <summary>테이저건 등 감전. Phase 3 훅.</summary>
        public void ApplyStun(float seconds)
        {
            if (seconds <= 0f || _state == MotionState.RoundOver) return;
            _stunRemaining = seconds;
            _state = MotionState.Stunned;
            _stateTimer = 0f;
            _grabAnchor = null;
            ClearCombatState();
        }

        /// <summary>
        /// 경찰 테이저건 감전. 경련하며 강제로 쓰러지고 duration초 동안 일어나지 못한다.
        /// </summary>
        public void ApplyTaserShock(float duration)
        {
            if (duration <= 0f || _state == MotionState.RoundOver) return;

            _taserRemaining = Mathf.Max(_taserRemaining, duration);
            _stunRemaining = Mathf.Max(_stunRemaining, duration);
            _state = MotionState.Stunned;
            _stateTimer = 0f;
            _grabAnchor = null;
            _idleTimer = 0f;
            _balance = 0f;
            _lastFallReason = "Tased by police!";
            _lastFallTime = Time.time;
            ClearCombatState();

            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.SetActiveControl(Vector3.zero, BodyForward, 0f, 1.5f);
                visual.AddPelvisImpulse(new Vector3(UnityEngine.Random.Range(-1.4f, 1.4f), 2.6f, UnityEngine.Random.Range(-1.4f, 1.4f)));
                visual.AddPelvisTorque(new Vector3(UnityEngine.Random.Range(-4f, 4f), UnityEngine.Random.Range(-2f, 2f), UnityEngine.Random.Range(-4f, 4f)));
            }
            else
            {
                KnockDown("Tased by police!");
                _state = MotionState.Stunned;
            }

            if (_audio != null) _audio.PlayTaser();
            Fell?.Invoke("Tased by police!");
        }

        /// <summary>차량 충돌·폭발 등 큰 충격. 그대로 날아가 넘어진다.</summary>
        public void ApplyImpactKnockback(Vector3 impulse, string reason)
        {
            if (_state == MotionState.RoundOver) return;

            ApplyContactImpulse(impulse, BodyPosition + Vector3.up * 0.6f);
            KnockDown(reason, impulse);

            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.AddPelvisTorque(new Vector3(
                    UnityEngine.Random.Range(-7f, 7f),
                    UnityEngine.Random.Range(-5f, 5f),
                    UnityEngine.Random.Range(-7f, 7f)));
            }

            if (_audio != null) _audio.PlayImpact();
        }

        /// <summary>밀치기/차량 충돌 등 외부 힘. Phase 3 훅.</summary>
        public void AddShove(Vector3 impulse)
        {
            if (visual != null && visual.IsActiveRagdollMode)
            {
                Vector3 groundImpulse = new Vector3(impulse.x, Mathf.Min(impulse.y, 1.8f), impulse.z);
                visual.AddPelvisImpulse(groundImpulse * 3.5f);
                return;
            }

            _horizontalVelocity += new Vector3(impulse.x, 0f, impulse.z) * 0.35f;
            _verticalVelocity = Mathf.Max(_verticalVelocity, impulse.y * 0.2f);
        }

        void IPunchable.ReceivePunch(Vector3 impulse, Vector3 hitPoint, GameObject source, float amount)
        {
            if (_isCarried) return;
            ApplyContactImpulse(impulse, hitPoint);
            KnockDown("Knocked down by a punch", impulse, hitPoint);
        }

        void IKnockdownable.ReceiveKnockdown(Vector3 impulse, Vector3 hitPoint, GameObject source, string reason)
        {
            ApplyContactImpulse(impulse, hitPoint);
            KnockDown(string.IsNullOrEmpty(reason) ? "Wasa-bari" : reason, impulse, hitPoint);
        }

        /// <summary>와사바리로 목이 잡힌 직후 — 잡은 쪽으로 잠깐 끌려온다.</summary>
        void IKnockdownPullable.PullToward(Vector3 worldPoint, float deltaTime)
        {
            if (_isCarried || _state == MotionState.RoundOver) return;

            Vector3 direction = worldPoint - BodyPosition;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            direction.Normalize();

            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.AddPelvisAcceleration(direction * sweep.dragAcceleration);
            }
            else
            {
                _horizontalVelocity += direction * (sweep.dragAcceleration * deltaTime);
            }
        }
    }
}
