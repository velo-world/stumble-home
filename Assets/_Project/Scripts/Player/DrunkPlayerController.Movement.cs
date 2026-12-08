using UnityEngine;
using Velo.StumbleHome.Core;

namespace Velo.StumbleHome.Player
{
    /// <summary>
    /// 이동·중심 잡기·넘어짐·기상·감전·질주 피로와, 계산된 값을 CharacterVisual에 넘기는 부분.
    /// </summary>
    public sealed partial class DrunkPlayerController
    {
        private void TickWalking(float dt)
        {
            float stagger = SwayScale;
            bool centering = _useExternalInput ? _extCenter : StumbleInput.CenterHeld;
            bool grabInput = _useExternalInput ? _extGrab : StumbleInput.GrabHeld;
            bool vulnerable = drunkMeter != null && drunkMeter.IsVulnerable;

            UpdateGrab(grabInput && !vulnerable);
            bool grabbing = _grabAnchor != null;

            float rawMove = _useExternalInput ? _extMove : StumbleInput.MoveAxis;
            float rawStrafe = _useExternalInput ? _extStrafe : StumbleInput.CounterAxis;
            bool rawSprint = _useExternalInput ? _extSprint : StumbleInput.SprintHeld;
            bool jumpPressed = _useExternalInput ? _extJump : StumbleInput.JumpPressed;
            bool punchPressed = _useExternalInput ? _extPunch : StumbleInput.PunchPressed;
            bool kickPressed = _useExternalInput ? _extKick : StumbleInput.KickPressed;
            bool throwUpPressed = _useExternalInput ? _extThrowUp : StumbleInput.ThrowUpPressed;
            bool wasaBariPressed = _useExternalInput ? _extWasaBari : StumbleInput.WasaBariPressed;
            bool liftPressed = _useExternalInput ? _extLiftPressed : StumbleInput.LiftPressed;
            if (_useExternalInput)
            {
                _extJump = false;
                _extPunch = false;
                _extKick = false;
                _extThrowUp = false;
                _extWasaBari = false;
                _extLiftPressed = false;
            }

            UpdateCarry(liftPressed, vulnerable);
            bool carrying = _carriedBody != null;

            float moveAxis = vulnerable ? 0f : rawMove;
            float strafeAxis = vulnerable ? 0f : rawStrafe;
            bool sprinting = !vulnerable && !carrying && rawSprint && (Mathf.Abs(moveAxis) > 0.1f || Mathf.Abs(strafeAxis) > 0.1f);

            // 달리기는 누르자마자 툭 튀어나가지 않고 짧게 몰아쳐 차오른다(휘청→질주).
            _sprintRamp = Mathf.MoveTowards(_sprintRamp, sprinting ? 1f : 0f, (sprinting ? sprintRampSpeed : sprintRampSpeed * 1.6f) * dt);

            // 공중에서는 Shift로 더 빨라지지 않는다 — 점프 직전 속도만 유지하고 가속은 땅에서만.
            bool airborne = visual != null && visual.IsActiveRagdollMode && !visual.IsGrounded;
            if (airborne && !_wasGrounded)
            {
                _airSpeedCap = new Vector3(_horizontalVelocity.x, 0f, _horizontalVelocity.z).magnitude;
            }
            else if (!airborne)
            {
                _airSpeedCap = float.PositiveInfinity;
            }
            _wasGrounded = !airborne;

            // 지면에서 실제로 달리는 동안에만 휘청 게이지가 찬다(공중·업기·무방비는 제외).
            _fatiguePumping = sprinting && !airborne && !carrying && !vulnerable && _sprintRamp > 0.5f;

            // 1) 중심 흐트러짐 — 계속 걸어야 안 넘어진다.
            float noise = Mathf.PerlinNoise(Time.time * swaySpeed, 0.37f) * 2f - 1f;
            float drift = noise * driftSpeed * stagger;
            if (centering) drift *= centerSwayFactor;
            if (grabbing) drift *= grabSwayFactor;
            if (sprinting) drift *= sprintSwayMultiplier;
            // 질주 피로가 쌓일수록 중심이 더 크게 쏠린다 — 위험을 몸으로 느끼게.
            drift *= 1f + sprintFatigue * sprintFatigueDriftBoost;

            _balance += drift * dt;

            // 2) 카운터 스티어링: 몸이 쏠린 반대쪽으로 A/D를 누르면 중심을 0으로 되돌린다(걷기만으로 넘어지지 않게 0을 넘기지는 않음).
            if (_balance * strafeAxis < 0f)
            {
                _balance = Mathf.MoveTowards(_balance, 0f, counterSpeed * dt);
            }
            if (!_useExternalInput) _balance += StumbleInput.MouseDelta.x * mouseCounterStrength;
            _balance = Mathf.Clamp(_balance, -1f, 1f);

            float threshold = fallThreshold * (centering ? 1.15f : 1f);
            if (Mathf.Abs(_balance) >= threshold && !grabbing)
            {
                KnockDown(_balance > 0f ? "Swayed right" : "Swayed left");
                return;
            }

            // 3) 가만히 서 있으면 1.5초 뒤 넘어짐 (Space로 버티는 시간 연장, E로 잡으면 면제)
            GetCameraBasis(out Vector3 forward, out Vector3 right);
            bool idle = Mathf.Abs(moveAxis) < 0.1f && Mathf.Abs(strafeAxis) < 0.1f && !grabbing;

            if (idle && !grabbing)
            {
                float idleRate = centering ? 1f / Mathf.Max(1f, centerIdleMultiplier) : 1f;
                _idleTimer += dt * idleRate;
                if (_idleTimer >= idleFallDelay)
                {
                    KnockDown("Stood still - lost balance");
                    return;
                }
            }
            else
            {
                _idleTimer = 0f;
            }

            // 4) 이동 — WASD는 카메라 기준으로 전후좌우 방향 전환·이동, 쏠림은 옆으로 밀린다.
            float speed = walkSpeed * Mathf.Lerp(1f, sprintMultiplier, _sprintRamp);
            // 질주 중에는 일정 박자로 추진력이 탁탁 실려 비틀거리면서도 앞으로 쏟아진다.
            if (_sprintRamp > 0.01f)
            {
                float surgePhase = Mathf.Sin(Time.time * 3.4f + _stumbleSeed);
                speed *= 1f + Mathf.Max(0f, surgePhase) * sprintSurge * _sprintRamp;
            }
            if (drunkMeter != null) speed *= drunkMeter.MoveSpeedMultiplier;
            if (grabbing) speed *= 0.4f;
            // 업고 있으면 무겁고 비틀거려서 걷기만 된다(달리기는 입력을 무시).
            if (carrying) speed *= carry.speedMultiplier;
            if (airborne)
            {
                speed = Mathf.Min(speed, Mathf.Max(walkSpeed, _airSpeedCap));
            }

            Vector3 moveDir = forward * moveAxis + right * strafeAxis;
            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();
            Vector3 targetVelocity = moveDir * speed + right * (_balance * lateralDriftSpeed * Mathf.Max(0.15f, stagger));

            // 달릴 때는 랜덤하게 좌우로 비틀비틀 쏠린다(술 취해 허우적거리는 질주감).
            if (_sprintRamp > 0.05f && !grabbing && !airborne)
            {
                float sprintLurchNoise = Mathf.PerlinNoise(Time.time * 2.7f + _stumbleSeed, 4.91f) * 2f - 1f;
                float sprintJerk = Mathf.Sin(Time.time * 6.3f + _stumbleSeed * 1.7f) * 0.35f;
                float lurchMag = (sprintLurchNoise + sprintJerk) * 2.4f * _sprintRamp * Mathf.Max(0.35f, stagger);
                Vector3 moveSide = moveDir.sqrMagnitude > 0.01f
                    ? Vector3.Cross(Vector3.up, moveDir.normalized)
                    : right;
                targetVelocity += moveSide * lurchMag;
            }

            // 가만히 서 있을 때도 제자리에만 있지 않고 불규칙하게 조금씩 발이 밀리며 비틀거린다.
            if (idle && !grabbing && !vulnerable)
            {
                float urgency = _idleTimer > 0f ? Mathf.Clamp01(_idleTimer / Mathf.Max(0.1f, idleFallDelay)) : 0f;
                float nx = Mathf.PerlinNoise(Time.time * 1.6f + _stumbleSeed, 0.17f) * 2f - 1f;
                float nz = Mathf.PerlinNoise(0.83f, Time.time * 1.45f + _stumbleSeed) * 2f - 1f;
                float lurch = Mathf.Lerp(0.45f, 1.35f, urgency) * Mathf.Max(0.35f, stagger);
                targetVelocity += (forward * nz + right * nx) * lurch;
            }

            if (_grabAnchor != null)
            {
                Vector3 toAnchor = _grabAnchor.position - BodyPosition;
                toAnchor.y = 0f;
                float distance = toAnchor.magnitude;
                if (distance > 0.01f)
                {
                    float pull = Mathf.Clamp(distance - 1.1f, 0f, 1.5f);
                    targetVelocity += toAnchor.normalized * (pull * 2f);
                }
            }

            // 차는 동안은 딛는 발(왼발) 쪽으로 몸의 무게가 실린다.
            if (_kickActive)
            {
                float plant = Mathf.Sin(Mathf.Clamp01(1f - _kickTimer / Mathf.Max(0.01f, kick.duration)) * Mathf.PI);
                targetVelocity -= right * (plant * 0.9f);
            }

            float moveAccel = Mathf.Lerp(acceleration, sprintAcceleration, airborne ? 0f : _sprintRamp);
            if (airborne) moveAccel *= 0.35f;

            Vector3 face = new Vector3(moveDir.x, 0f, moveDir.z);
            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.SetActiveControl(targetVelocity, face.sqrMagnitude > 0.02f ? face.normalized : BodyForward, Mathf.Lerp(1f, 0.62f, SwayScale * 0.5f), moveAccel * 2.2f);
                _horizontalVelocity = visual.RagdollVelocity;
            }
            else
            {
                _horizontalVelocity = Vector3.Lerp(_horizontalVelocity, targetVelocity, 1f - Mathf.Exp(-moveAccel * dt));
                Vector3 velFace = new Vector3(_horizontalVelocity.x, 0f, _horizontalVelocity.z);
                if (velFace.sqrMagnitude > 0.02f)
                {
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(velFace.normalized, Vector3.up), turnSpeed * dt);
                }
                ApplyGravityAndMove(dt);
            }

            if (!vulnerable && jumpPressed && !carrying) TryJump();
            if (!vulnerable && punchPressed)
            {
                // 업고 있는 중 좌클릭은 때리기가 아니라 등 뒤로 집어던지기다.
                if (carrying) ThrowCarriedBody();
                else TryPunch();
            }
            if (!vulnerable && kickPressed && !carrying) TryKick();
            if (!vulnerable && wasaBariPressed && !carrying) TryWasaBari();
            if (!vulnerable && throwUpPressed && drunkMeter != null) drunkMeter.ThrowUp();

            // 업힌 사람을 내 등 위 어께 높이에 매 프레임 붙여 따라오게 한다.
            if (_carriedBody != null) UpdateCarriedPose();
        }

        private void TryJump()
        {
            if (visual != null && visual.IsActiveRagdollMode)
            {
                if (!visual.IsGrounded) return;
                visual.Jump(jumpVelocity);
                if (_audio != null) _audio.PlayJump();
            }
            else if (_controller != null && _controller.isGrounded)
            {
                _verticalVelocity = jumpVelocity;
                if (_audio != null) _audio.PlayJump();
            }
        }

        private void TickFalling(float dt)
        {
            _stateTimer += dt;

            // 넘어지는 중·누워 있는 동안엔 이동 입력을 막아 실제 물리 관성으로만 쓰러진다.
            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.SetActiveControl(Vector3.zero, BodyForward, 0f, 0f);
            }
            else if (visual == null || !visual.IsRagdollActive)
            {
                _horizontalVelocity = Vector3.Lerp(_horizontalVelocity, Vector3.zero, 1f - Mathf.Exp(-4f * dt));
                ApplyGravityAndMove(dt);
            }

            if (_stateTimer >= fallDuration && HasFallGetUpInput()) BeginGetUp();
        }

        private bool HasFallGetUpInput()
        {
            if (_useExternalInput)
            {
                bool any = Mathf.Abs(_extMove) > 0.1f
                    || Mathf.Abs(_extStrafe) > 0.1f
                    || _extSprint
                    || _extJump
                    || _extPunch
                    || _extKick
                    || _extWasaBari
                    || _extLiftPressed;
                _extJump = false;
                _extPunch = false;
                _extKick = false;
                _extThrowUp = false;
                _extWasaBari = false;
                _extLiftPressed = false;
                return any;
            }

            return Mathf.Abs(StumbleInput.MoveAxis) > 0.1f
                || Mathf.Abs(StumbleInput.CounterAxis) > 0.1f
                || StumbleInput.SprintHeld
                || StumbleInput.JumpPressed
                || StumbleInput.PunchPressed
                || StumbleInput.KickPressed
                || StumbleInput.WasaBariPressed
                || StumbleInput.LiftPressed;
        }

        private void BeginGetUp()
        {
            if (visual != null && visual.IsActiveRagdollMode)
            {
                _state = MotionState.GettingUp;
                _stateTimer = 0f;
                return;
            }

            if (visual != null && visual.IsRagdollActive)
            {
                visual.DisableRagdoll(out Vector3 landedPos);
                if (Physics.Raycast(landedPos + Vector3.up * 1.2f, Vector3.down, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore))
                {
                    landedPos.y = hit.point.y + 0.05f;
                }
                else
                {
                    landedPos.y = transform.position.y;
                }

                transform.position = landedPos;
                _horizontalVelocity = Vector3.zero;
                _verticalVelocity = 0f;
            }

            if (_controller != null) _controller.enabled = true;
            _state = MotionState.GettingUp;
            _stateTimer = 0f;
        }

        private void TickGettingUp(float dt)
        {
            _stateTimer += dt;
            float t = Mathf.Clamp01(_stateTimer / Mathf.Max(0.01f, getUpDuration));

            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.SetActiveControl(Vector3.zero, BodyForward, Mathf.SmoothStep(0.15f, 1f, t), 4f);
            }
            else
            {
                if (_controller != null)
                {
                    _controller.height = Mathf.Lerp(_standHeight * 0.45f, _standHeight, t);
                    _controller.center = new Vector3(_standCenter.x, _controller.height * 0.5f, _standCenter.z);
                }

                _horizontalVelocity = Vector3.Lerp(_horizontalVelocity, Vector3.zero, 1f - Mathf.Exp(-5f * dt));
                ApplyGravityAndMove(dt);
            }

            if (t >= 1f)
            {
                _state = MotionState.Walking;
                _stateTimer = 0f;
                _idleTimer = 0f;
                _balance = 0f;
                GotUp?.Invoke();
            }
        }

        private void TickStunned(float dt)
        {
            _stunRemaining -= dt;

            if (_taserRemaining > 0f)
            {
                _taserRemaining -= dt;

                // 감전 경련: 몸이 바닥에서 튀어오르며 팔다리가 떨린다.
                if (visual != null && visual.IsActiveRagdollMode && UnityEngine.Random.value < 0.4f)
                {
                    visual.AddPelvisTorque(new Vector3(
                        UnityEngine.Random.Range(-3.4f, 3.4f),
                        UnityEngine.Random.Range(-1.6f, 1.6f),
                        UnityEngine.Random.Range(-3.4f, 3.4f)));
                }
            }

            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.SetActiveControl(Vector3.zero, BodyForward, _taserRemaining > 0f ? 0f : 0.25f, 6f);
            }
            else
            {
                _horizontalVelocity = Vector3.Lerp(_horizontalVelocity, Vector3.zero, 1f - Mathf.Exp(-8f * dt));
                ApplyGravityAndMove(dt);
            }

            if (_stunRemaining <= 0f)
            {
                _stunRemaining = 0f;
                _taserRemaining = 0f;
                BeginGetUp();
            }
        }

        private void ApplyGravityAndMove(float dt)
        {
            if (_controller == null || !_controller.enabled) return;
            if (_controller.isGrounded && _verticalVelocity < 0f) _verticalVelocity = -2f;
            _verticalVelocity += gravity * dt;
            _controller.Move((_horizontalVelocity + Vector3.up * _verticalVelocity) * dt);
        }

        private void UpdateGrab(bool wantsGrab)
        {
            if (!wantsGrab)
            {
                _grabAnchor = null;
                return;
            }

            if (_grabAnchor != null) return;

            Vector3 origin = BodyPosition + Vector3.up * 0.55f + BodyForward * 0.2f;
            if (!Physics.SphereCast(origin, 0.3f, BodyForward, out RaycastHit hit, grabRange, grabMask, QueryTriggerInteraction.Ignore)) return;
            if (hit.collider.transform.IsChildOf(transform)) return;

            IGrabbable grabbable = hit.collider.GetComponentInParent<IGrabbable>();
            _grabAnchor = grabbable != null ? grabbable.GrabPoint : hit.collider.transform;
        }

        private void GetCameraBasis(out Vector3 forward, out Vector3 right)
        {
            if (_useExternalInput)
            {
                Quaternion yawRot = Quaternion.Euler(0f, _extCameraYaw, 0f);
                forward = yawRot * Vector3.forward;
                right = yawRot * Vector3.right;
                return;
            }

            Transform cam = cameraTransform;
            if (cam == null && Camera.main != null) cam = Camera.main.transform;

            if (cam == null)
            {
                forward = transform.forward;
                right = transform.right;
                return;
            }

            forward = cam.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = transform.forward;
            forward.Normalize();

            right = cam.right;
            right.y = 0f;
            right.Normalize();
        }

        private float SwayScale => drunkMeter != null ? drunkMeter.SwayScale : 0.45f;

        /// <summary>
        /// 질주 피로 갱신. 차는 속도는 취기에 비례하고(SwayScale), 숙취해소제 중에는 차지 않고 빨리 준다.
        /// 네트워크 클라이언트도 같은 계산을 하지만 판정(넘어짐)은 호스트에서만 일어난다.
        /// </summary>
        private void TickSprintFatigue(float dt)
        {
            bool soberPace = SwayScale <= 0.01f;

            if (_fatiguePumping && !soberPace)
            {
                float fillSeconds = Mathf.Lerp(sprintFatigueMaxSeconds, sprintIrritableSeconds, SwayScale);
                sprintFatigue = Mathf.Clamp01(sprintFatigue + dt / Mathf.Max(0.1f, fillSeconds));
                _sprintFatigueGraceTimer = sprintFatigueGrace;

                if (sprintFatigue >= 1f)
                {
                    CollapseFromSprintFatigue();
                }

                return;
            }

            if (soberPace)
            {
                _sprintFatigueGraceTimer = 0f;
                sprintFatigue = Mathf.MoveTowards(sprintFatigue, 0f, sprintFatigueSoberDecayPerSecond * dt);
                return;
            }

            if (_sprintFatigueGraceTimer > 0f)
            {
                _sprintFatigueGraceTimer = Mathf.Max(0f, _sprintFatigueGraceTimer - dt);
                return;
            }

            sprintFatigue = Mathf.MoveTowards(sprintFatigue, 0f, sprintFatigueDecayPerSecond * dt);
        }

        /// <summary>게이지가 가득 찼다 — 다리가 풀려 앞으로 고꾸라진다.</summary>
        private void CollapseFromSprintFatigue()
        {
            sprintFatigue = 1f;
            _sprintFatigueGraceTimer = 0f;

            Vector3 forward = BodyForward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : transform.forward;

            Vector3 impulse = forward * sprintFatigueFallForwardForce + Vector3.up * sprintFatigueFallLiftForce;
            KnockDown("Ran too long - legs gave out", impulse);

            if (visual != null && visual.IsActiveRagdollMode)
            {
                // 몸통이 앞으로 고꾸라지도록 오른쪽 축으로 굴린다(뒤로 젖혀지지 않게).
                Vector3 pitchAxis = Vector3.Cross(Vector3.up, forward);
                visual.AddPelvisImpulse(impulse);
                visual.AddPelvisTorque(pitchAxis * sprintFatigueFallTorque
                    + new Vector3(UnityEngine.Random.Range(-0.5f, 0.5f), UnityEngine.Random.Range(-0.9f, 0.9f), 0f));
            }

            if (_audio != null) _audio.PlaySprintCollapse();
        }

        /// <summary>업혀 있는 동안의 틱 — 조작 불가, 몸은 운반자가 부르는 MoveCarried가 옮긴다.</summary>
        private void TickBeingCarried()
        {
            if (_state == MotionState.RoundOver) return;

            _state = MotionState.Walking;
            _stateTimer = 0f;
            _idleTimer = 0f;
            _balance = 0f;
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _grabAnchor = null;
            ClearCombatState();

            if (visual != null) visual.SetActiveControl(Vector3.zero, BodyForward, 0f, 0f);
        }

        private void UpdateVisual()
        {
            if (visual == null) return;

            float fallBlend;
            if (_state == MotionState.Falling)
                fallBlend = Mathf.Clamp01(_stateTimer / Mathf.Max(0.15f, fallDuration * 0.45f));
            else if (_state == MotionState.GettingUp)
                fallBlend = 1f - Mathf.Clamp01(_stateTimer / Mathf.Max(0.01f, getUpDuration));
            else
                fallBlend = 0f;

            visual.Balance = _balance;
            visual.FallBlend = fallBlend;
            visual.IsGettingUp = _state == MotionState.GettingUp;
            visual.SprintAmount = _sprintRamp;
            visual.SprintFatigue = sprintFatigue;
            visual.Locomotion = _state == MotionState.Walking
                ? new Vector3(_horizontalVelocity.x, 0f, _horizontalVelocity.z).magnitude / Mathf.Max(0.01f, walkSpeed * Mathf.Lerp(1f, sprintMultiplier, _sprintRamp))
                : 0f;
            visual.SpinAngle = _spinActive ? Mathf.Lerp(0f, punch.spinDegrees, 1f - Mathf.Clamp01(_spinTimer / Mathf.Max(0.01f, punch.spinDuration))) : 0f;

            // 발차기: 동작 진행도와 세기(양 끝이 0인 봉우리)를 함께 넘겨 무릎 들기→뻗기→거두기를 만든다.
            float kickProgress = _kickActive ? Mathf.Clamp01(1f - _kickTimer / Mathf.Max(0.01f, kick.duration)) : 0f;
            visual.KickPhase = kickProgress;
            visual.KickBlend = _kickActive ? Mathf.Sin(kickProgress * Mathf.PI) : 0f;

            // 와사바리: 시작 10%에 자세가 서고 마지막 12%에 풀린다(끌어내리는 순간 자세가 사라지지 않게).
            float sweepProgress = _wasaBariActive ? Mathf.Clamp01(1f - _wasaBariTimer / Mathf.Max(0.01f, sweep.duration)) : 0f;
            visual.WasaBariPhase = sweepProgress;
            visual.WasaBariBlend = _wasaBariActive
                ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(sweepProgress / 0.10f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - sweepProgress) / 0.12f))
                : 0f;

            visual.CarryBlend = Mathf.MoveTowards(visual.CarryBlend, _carriedBody != null ? 1f : 0f, Time.deltaTime * 6f);
            visual.IdleUrgency = _state == MotionState.Walking && _idleTimer > 0f ? Mathf.Clamp01(_idleTimer / Mathf.Max(0.1f, idleFallDelay)) : 0f;
            visual.Stun = _state == MotionState.Stunned || _taserRemaining > 0f;
            visual.ThrowUp = drunkMeter != null && drunkMeter.IsVulnerable;
            if (_isCarried) visual.FallBlend = 0f;
        }
    }
}
