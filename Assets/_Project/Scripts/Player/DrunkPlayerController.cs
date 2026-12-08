using System;
using UnityEngine;
using Velo.StumbleHome.Core;

namespace Velo.StumbleHome.Player
{
    /// <summary>
    /// 취중귀가 조작 프로토타입. 기획 v0.2 4.2~4.5.
    /// CharacterController + 절차적 상체 기울기만 쓴다(풀 래그돌 금지 — 네트워크 동기화와 복구가 지옥이 된다).
    /// 입력은 StumbleInput을 거치므로 Input System / Legacy 어느 설정에서도 동작한다.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [DisallowMultipleComponent]
    public sealed class DrunkPlayerController : MonoBehaviour, IPunchable
    {
        public enum MotionState
        {
            Walking,
            Falling,
            GettingUp,
            Stunned,
            RoundOver
        }

        [Header("참조")]
        [Tooltip("비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] private DrunkMeter drunkMeter;
        [Tooltip("라운드 제한시간. 비워도 동작한다.")]
        [SerializeField] private GameTimer gameTimer;
        [Tooltip("이동 기준 카메라. 비우면 Camera.main을 쓴다.")]
        [SerializeField] private Transform cameraTransform;
        [Tooltip("캐릭터 비주얼(프리미티브 조립). 비우면 자식에서 찾는다.")]
        [SerializeField] private CharacterVisual visual;

        [Header("이동")]
        [SerializeField, Min(0f)] private float walkSpeed = 5.6f;
        [SerializeField, Min(0f)] private float sprintMultiplier = 1.95f;
        [SerializeField, Min(0.1f)] private float acceleration = 14f;
        [Tooltip("달리기로 몰아칠 때의 가속도. 걷기보다훨씬 민첩하게 툭 튀어나간다.")]
        [SerializeField, Min(0.1f)] private float sprintAcceleration = 32f;
        [Tooltip("Shift를 누른 뒤 최고 속도까지 차오르는 속도(초당 비율).")]
        [SerializeField, Min(0.1f)] private float sprintRampSpeed = 3.6f;
        [Tooltip("질주 중 일정 박자로 탁탁 튀어나가는 추진력 변동 폭.")]
        [SerializeField, Range(0f, 0.6f)] private float sprintSurge = 0.24f;
        [SerializeField, Min(0f)] private float turnSpeed = 360f;
        [SerializeField, Min(1f)] private float jumpVelocity = 5.8f;
        [SerializeField] private float gravity = -22f;

        [Header("중심 · 비틀거림")]
        [Tooltip("가만히 서 있을 때 넘어지기까지 걸리는 시간(초). 자전거 원리.")]
        [SerializeField, Min(0.1f)] private float idleFallDelay = 1.5f;
        [SerializeField, Min(0f)] private float swaySpeed = 1.25f;
        [Tooltip("중심이 한쪽으로 흐트러지는 속도(1/초).")]
        [SerializeField, Min(0f)] private float driftSpeed = 1.15f;
        [Tooltip("A/D로 되돌리는 속도(1/초).")]
        [SerializeField, Min(0f)] private float counterSpeed = 1.1f;
        [Tooltip("마우스 이동 1px당 중심 보정량.")]
        [SerializeField, Min(0f)] private float mouseCounterStrength = 0.0008f;
        [Tooltip("중심이 흐트러질 때 옆으로 밀리는 속도(m/s).")]
        [SerializeField, Min(0f)] private float lateralDriftSpeed = 1.85f;
        [SerializeField, Min(0.1f)] private float fallThreshold = 0.92f;
        [Tooltip("Space 중심 잡을 때 흔들림 배율.")]
        [SerializeField, Range(0.05f, 1f)] private float centerSwayFactor = 0.3f;
        [Tooltip("Space 중심 잡을 때 서 있어도 버티는 시간 배율.")]
        [SerializeField, Min(1f)] private float centerIdleMultiplier = 3f;
        [Tooltip("달릴 때 흔들림 증가 배율.")]
        [SerializeField, Min(1f)] private float sprintSwayMultiplier = 1.3f;

        [Header("넘어짐")]
        [SerializeField, Min(0.1f)] private float fallDuration = 1.6f;
        [SerializeField, Min(0.05f)] private float getUpDuration = 0.6f;
        [Tooltip("기어가기 속도 배율.")]
        [SerializeField, Range(0.1f, 1f)] private float crawlSpeedFactor = 0.4f;

        [Tooltip("Play 시작 직후 넘어지지 않고 버티는 유예 시간(초). 이후 정지 판정은 idleFallDelay를 따른다.")]
        [SerializeField, Min(0f)] private float startGraceSeconds = 2.5f;

        [Header("때리기")]
        [SerializeField, Min(0f)] private float punchCooldown = 5f;
        [SerializeField, Min(0f)] private float punchRange = 1.3f;
        [SerializeField, Min(0f)] private float punchRadius = 0.55f;
        [SerializeField, Min(0f)] private float punchForce = 9f;
        [SerializeField, Min(0f)] private float punchAmount = 12f;
        [SerializeField, Min(0f)] private float punchSpinDegrees = 360f;
        [SerializeField, Min(0.05f)] private float punchSpinDuration = 0.45f;
        [Tooltip("때린 본인이 반작용으로 넘어질 확률(멀쩡할 때).")]
        [SerializeField, Range(0f, 1f)] private float punchSelfFallChance = 0.2f;
        [Tooltip("때린 본인이 반작용으로 넘어질 확률(만취).")]
        [SerializeField, Range(0f, 1f)] private float punchSelfFallChanceAtMaxDrunk = 0.65f;
        [SerializeField] private LayerMask punchMask = ~0;

        [Header("발로 까기")]
        [SerializeField, Min(0f)] private float kickCooldown = 3.5f;
        [SerializeField, Min(0f)] private float kickRange = 1.65f;
        [SerializeField, Min(0f)] private float kickRadius = 0.6f;
        [SerializeField, Min(0f)] private float kickForce = 13f;
        [SerializeField, Min(0f)] private float kickAmount = 16f;
        [SerializeField, Min(0.05f)] private float kickAnimDuration = 0.35f;
        [SerializeField, Range(0f, 1f)] private float kickSelfFallChance = 0.18f;
        [SerializeField, Range(0f, 1f)] private float kickSelfFallChanceAtMaxDrunk = 0.55f;

        [Header("잡기")]
        [SerializeField, Min(0f)] private float grabRange = 1.6f;
        [SerializeField] private LayerMask grabMask = ~0;
        [Tooltip("붙잡고 있을 때 흔들림 배율.")]
        [SerializeField, Range(0.05f, 1f)] private float grabSwayFactor = 0.35f;

        [Header("디버그")]
        [SerializeField] private bool logStateChanges;

        /// <summary>넘어졌을 때 사유와 함께 호출(UI 토스트용).</summary>
        public event Action<string> Fell;

        /// <summary>다시 일어섰을 때 호출.</summary>
        public event Action GotUp;

        /// <summary>때리기 실행 시 대상 적중 여부와 함께 호출.</summary>
        public event Action<bool> Punched;

        public MotionState CurrentState => _state;
        public bool IsFalling => _state == MotionState.Falling;
        public bool IsRoundOver => _state == MotionState.RoundOver;
        public bool IsTased => _taserRemaining > 0f;
        public bool RoundSucceeded { get; private set; }
        public Vector3 RespawnPoint => _spawnPoint;
        public DrunkMeter Meter => drunkMeter;
        public GameTimer Timer => gameTimer;
        public Transform CameraFocusTarget => visual != null && (visual.IsActiveRagdollMode || visual.IsRagdollActive) && visual.RagdollPivot != null ? visual.RagdollPivot : transform;
        public Vector3 BodyPosition => visual != null && visual.IsActiveRagdollMode ? visual.RagdollWorldPosition : transform.position;
        public Vector3 BodyForward => visual != null && visual.IsActiveRagdollMode ? visual.RagdollForward : transform.forward;

        /// <summary>-1(왼쪽) ~ 1(오른쪽) 중심 쏠림.</summary>
        public float Balance => _balance;

        public float PunchCooldownRemaining => _punchCooldownRemaining;
        public float PunchCooldownRatio => punchCooldown <= 0f ? 1f : 1f - Mathf.Clamp01(_punchCooldownRemaining / punchCooldown);
        public string LastFallReason => _lastFallReason;
        public float TimeSinceLastFall => Time.time - _lastFallTime;
        public int FallCount => _fallCount;

        private CharacterController _controller;
        private float _standHeight;
        private Vector3 _standCenter;
        private bool _simulationEnabled = true;
        private bool _useExternalInput;
        private float _extMove;
        private float _extStrafe;
        private bool _extSprint;
        private float _sprintRamp;
        private float _airSpeedCap = float.PositiveInfinity;
        private bool _wasGrounded = true;
        private bool _extCenter;
        private bool _extGrab;
        private bool _extPunch;
        private bool _extKick;
        private bool _extJump;
        private bool _extThrowUp;
        private float _extCameraYaw;

        public void SetSimulationEnabled(bool enabled)
        {
            _simulationEnabled = enabled;
        }

        public void SetExternalInput(float move, float strafe, bool sprint, bool center, bool grab, bool punch, bool kick, bool jump, bool throwUp, float cameraYaw)
        {
            _useExternalInput = true;
            _extMove = move;
            _extStrafe = strafe;
            _extSprint = sprint;
            _extCenter = center;
            _extGrab = grab;
            if (punch) _extPunch = true;
            if (kick) _extKick = true;
            if (jump) _extJump = true;
            if (throwUp) _extThrowUp = true;
            _extCameraYaw = cameraYaw;
        }

        private MotionState _state = MotionState.Walking;
        private float _stateTimer;
        private float _idleTimer;
        private float _balance;
        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private float _punchCooldownRemaining;
        private float _kickCooldownRemaining;
        private float _kickTimer;
        private bool _kickActive;
        private float _spinTimer;
        private bool _spinActive;
        private float _pendingSelfFall;
        private string _pendingSelfFallReason = "Punch recoil - went spinning";
        private float _stunRemaining;
        private float _taserRemaining;
        private Transform _grabAnchor;
        private Vector3 _spawnPoint;
        private bool _spawnCaptured;
        private float _stumbleSeed;
        private PrototypeAudio _audio;

        private string _lastFallReason = string.Empty;
        private float _lastFallTime = -99f;
        private int _fallCount;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (_controller != null)
            {
                _standHeight = _controller.height;
                _standCenter = _controller.center;
            }

            if (drunkMeter == null) drunkMeter = GetComponent<DrunkMeter>();
            if (visual == null) visual = GetComponentInChildren<CharacterVisual>();
            _audio = PrototypeAudio.EnsureOn(gameObject);
        }

        private void Start()
        {
            if (!_spawnCaptured)
            {
                _spawnPoint = transform.position;
                _spawnCaptured = true;
            }

            if (visual != null)
            {
                if (_controller != null) _controller.enabled = false;
                visual.EnableActiveRagdollMode();
            }

            _idleTimer = -startGraceSeconds;
            _stumbleSeed = UnityEngine.Random.Range(0f, 100f);
        }

        private void OnEnable()
        {
            if (gameTimer != null) gameTimer.Expired += HandleTimerExpired;
        }

        private void OnDisable()
        {
            if (gameTimer != null) gameTimer.Expired -= HandleTimerExpired;
        }

        /// <summary>프로토타입 부트스트랩이 런타임에 배선할 때 사용한다.</summary>
        public void Configure(DrunkMeter meter, GameTimer timer, Transform cameraRef, CharacterVisual visualRef, Vector3 spawn)
        {
            if (gameTimer != null) gameTimer.Expired -= HandleTimerExpired;

            drunkMeter = meter;
            gameTimer = timer;
            if (cameraRef != null) cameraTransform = cameraRef;
            if (visualRef != null) visual = visualRef;
            _spawnPoint = spawn;
            _spawnCaptured = true;

            if (gameTimer != null) gameTimer.Expired += HandleTimerExpired;
        }

        private void Update()
        {
            if (!_simulationEnabled) return;
            float dt = Time.deltaTime;
            TickTimers(dt);

            if (StumbleInput.DrinkPressed && drunkMeter != null) drunkMeter.Drink();
            if (StumbleInput.SoberPillPressed && drunkMeter != null) drunkMeter.ConsumeSoberPill();
            if (StumbleInput.ResetToCheckpointPressed) ResetToCheckpoint();

            switch (_state)
            {
                case MotionState.RoundOver:
                    _horizontalVelocity = Vector3.Lerp(_horizontalVelocity, Vector3.zero, 1f - Mathf.Exp(-6f * dt));
                    ApplyGravityAndMove(dt);
                    break;
                case MotionState.Falling:
                    TickFalling(dt);
                    break;
                case MotionState.GettingUp:
                    TickGettingUp(dt);
                    break;
                case MotionState.Stunned:
                    TickStunned(dt);
                    break;
                default:
                    TickWalking(dt);
                    break;
            }

            UpdateVisual();
            RespawnIfOutOfBounds();
        }

        private void TickTimers(float dt)
        {
            if (_punchCooldownRemaining > 0f) _punchCooldownRemaining = Mathf.Max(0f, _punchCooldownRemaining - dt);
            if (_kickCooldownRemaining > 0f) _kickCooldownRemaining = Mathf.Max(0f, _kickCooldownRemaining - dt);

            if (_kickActive)
            {
                _kickTimer -= dt;
                if (_kickTimer <= 0f)
                {
                    _kickTimer = 0f;
                    _kickActive = false;
                }
            }

            if (_spinActive)
            {
                _spinTimer -= dt;
                if (_spinTimer <= 0f)
                {
                    _spinTimer = 0f;
                    _spinActive = false;
                }
            }

            if (_pendingSelfFall > 0f)
            {
                _pendingSelfFall -= dt;
                if (_pendingSelfFall <= 0f) KnockDown(_pendingSelfFallReason);
            }
        }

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
            if (_useExternalInput)
            {
                _extJump = false;
                _extPunch = false;
                _extKick = false;
                _extThrowUp = false;
            }

            float moveAxis = vulnerable ? 0f : rawMove;
            float strafeAxis = vulnerable ? 0f : rawStrafe;
            bool sprinting = !vulnerable && rawSprint && (Mathf.Abs(moveAxis) > 0.1f || Mathf.Abs(strafeAxis) > 0.1f);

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

            // 1) 중심 흐트러짐 — 계속 걸어야 안 넘어진다.
            float noise = Mathf.PerlinNoise(Time.time * swaySpeed, 0.37f) * 2f - 1f;
            float drift = noise * driftSpeed * stagger;
            if (centering) drift *= centerSwayFactor;
            if (grabbing) drift *= grabSwayFactor;
            if (sprinting) drift *= sprintSwayMultiplier;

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
                float surgePhase = Mathf.Sin(Time.time * 5.2f + _stumbleSeed);
                speed *= 1f + Mathf.Max(0f, surgePhase) * sprintSurge * _sprintRamp;
            }
            if (drunkMeter != null) speed *= drunkMeter.MoveSpeedMultiplier;
            if (grabbing) speed *= 0.4f;
            if (airborne)
            {
                speed = Mathf.Min(speed, Mathf.Max(walkSpeed, _airSpeedCap));
            }

            Vector3 moveDir = forward * moveAxis + right * strafeAxis;
            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();
            Vector3 targetVelocity = moveDir * speed + right * (_balance * lateralDriftSpeed * Mathf.Max(0.15f, stagger));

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

            if (!vulnerable && jumpPressed) TryJump();
            if (!vulnerable && punchPressed) TryPunch();
            if (!vulnerable && kickPressed) TryKick();
            if (!vulnerable && throwUpPressed && drunkMeter != null) drunkMeter.ThrowUp();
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

            if (_stateTimer >= fallDuration) BeginGetUp();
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

        /// <summary>넘어진다. 사유는 UI에 표시된다.</summary>
        public void KnockDown(string reason, Vector3? hitImpulse = null)
        {
            if (_state == MotionState.Falling || _state == MotionState.RoundOver) return;

            Vector3 fallVelocity = _horizontalVelocity + Vector3.up * Mathf.Max(0f, _verticalVelocity);
            Vector3 tumbleTorque = hitImpulse.HasValue
                ? Vector3.Cross(Vector3.up, hitImpulse.Value) * 0.45f
                : BodyForward * (-_balance * 4.5f) + Vector3.Cross(Vector3.up, BodyForward) * 3.2f;

            _state = MotionState.Falling;
            _stateTimer = 0f;
            _idleTimer = 0f;
            _balance = 0f;
            _pendingSelfFall = 0f;
            _grabAnchor = null;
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
            _pendingSelfFall = 0f;
            _idleTimer = 0f;
            _balance = 0f;
            _lastFallReason = "Tased by police!";
            _lastFallTime = Time.time;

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

            KnockDown(reason, impulse);

            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.AddPelvisImpulse(impulse);
                visual.AddPelvisTorque(new Vector3(
                    UnityEngine.Random.Range(-7f, 7f),
                    UnityEngine.Random.Range(-5f, 5f),
                    UnityEngine.Random.Range(-7f, 7f)));
            }

            if (_audio != null) _audio.PlayImpact();
        }

        /// <summary>지정 지점으로 즉시 이동한다. 체크포인트 복귀·낙하 복구에 쓴다.</summary>
        public void TeleportTo(Vector3 position)
        {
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
            _grabAnchor = null;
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

        /// <summary>밀치기/차량 충돌 등 외부 힘. Phase 3 훅.</summary>
        public void AddShove(Vector3 impulse)
        {
            _horizontalVelocity += new Vector3(impulse.x, 0f, impulse.z) * 0.35f;
            _verticalVelocity = Mathf.Max(_verticalVelocity, impulse.y * 0.2f);
        }

        void IPunchable.ReceivePunch(Vector3 impulse, Vector3 hitPoint, GameObject source, float amount)
        {
            AddShove(impulse);
            KnockDown("Knocked down by a punch", impulse);
        }

        private void TryPunch()
        {
            if (_punchCooldownRemaining > 0f) return;

            _punchCooldownRemaining = punchCooldown;
            _spinTimer = punchSpinDuration;
            _spinActive = true;
            if (_audio != null) _audio.PlayPunch();

            Vector3 chest = BodyPosition + Vector3.up * 0.55f;
            Vector3 center = chest + BodyForward * (punchRange * 0.5f);
            Collider[] hits = Physics.OverlapSphere(center, punchRadius + punchRange * 0.35f, punchMask, QueryTriggerInteraction.Ignore);

            bool hitSomething = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hit = hits[i];
                if (hit.transform.IsChildOf(transform)) continue;

                Vector3 hitPoint = hit.ClosestPoint(center);
                Vector3 direction = hitPoint - chest;
                if (direction.sqrMagnitude < 0.0001f) direction = transform.forward;
                direction.y = Mathf.Max(direction.y, 0.2f);
                Vector3 impulse = direction.normalized * punchForce;

                IPunchable punchable = hit.GetComponentInParent<IPunchable>();
                if (punchable != null && !ReferenceEquals(punchable, this))
                {
                    punchable.ReceivePunch(impulse, hitPoint, gameObject, punchAmount);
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
            float selfFallChance = Mathf.Lerp(punchSelfFallChance, punchSelfFallChanceAtMaxDrunk, SwayScale);
            if (UnityEngine.Random.value < selfFallChance)
            {
                _pendingSelfFallReason = "Punch recoil - went spinning";
                _pendingSelfFall = punchSpinDuration * 0.7f;
            }
        }

        private void TryKick()
        {
            if (_kickCooldownRemaining > 0f) return;

            _kickCooldownRemaining = kickCooldown;
            _kickTimer = kickAnimDuration;
            _kickActive = true;
            if (_audio != null) _audio.PlayKick();

            Vector3 hip = BodyPosition + Vector3.up * 0.15f;
            Vector3 center = hip + BodyForward * (kickRange * 0.55f);
            Collider[] hits = Physics.OverlapSphere(center, kickRadius + kickRange * 0.35f, punchMask, QueryTriggerInteraction.Ignore);

            bool hitSomething = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hit = hits[i];
                if (hit.transform.IsChildOf(transform)) continue;

                Vector3 hitPoint = hit.ClosestPoint(center);
                Vector3 direction = hitPoint - hip;
                if (direction.sqrMagnitude < 0.0001f) direction = transform.forward;
                direction.y = Mathf.Max(direction.y, 0.35f);
                Vector3 impulse = direction.normalized * kickForce;

                IPunchable punchable = hit.GetComponentInParent<IPunchable>();
                if (punchable != null && !ReferenceEquals(punchable, this))
                {
                    punchable.ReceivePunch(impulse, hitPoint, gameObject, kickAmount);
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

            // 취한 상태에서 발차기하다 헛발질·미끄러짐
            float selfFallChance = Mathf.Lerp(kickSelfFallChance, kickSelfFallChanceAtMaxDrunk, SwayScale);
            if (UnityEngine.Random.value < selfFallChance)
            {
                _pendingSelfFallReason = "Kicked too hard - slipped";
                _pendingSelfFall = kickAnimDuration * 0.75f;
            }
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
            visual.Locomotion = _state == MotionState.Walking
                ? new Vector3(_horizontalVelocity.x, 0f, _horizontalVelocity.z).magnitude / Mathf.Max(0.01f, walkSpeed * Mathf.Lerp(1f, sprintMultiplier, _sprintRamp))
                : 0f;
            visual.SpinAngle = _spinActive ? Mathf.Lerp(0f, punchSpinDegrees, 1f - Mathf.Clamp01(_spinTimer / Mathf.Max(0.01f, punchSpinDuration))) : 0f;
            visual.KickBlend = _kickActive ? Mathf.Sin(Mathf.Clamp01(1f - _kickTimer / Mathf.Max(0.01f, kickAnimDuration)) * Mathf.PI) : 0f;
            visual.IdleUrgency = _state == MotionState.Walking && _idleTimer > 0f ? Mathf.Clamp01(_idleTimer / Mathf.Max(0.1f, idleFallDelay)) : 0f;
            visual.Stun = _state == MotionState.Stunned || _taserRemaining > 0f;
            visual.ThrowUp = drunkMeter != null && drunkMeter.IsVulnerable;
        }

        private void RespawnIfOutOfBounds()
        {
            if (BodyPosition.y > -8f) return;
            TeleportTo(_spawnPoint);
        }

        public void EndRound(bool success, string reason)
        {
            if (_state == MotionState.RoundOver) return;
            RoundSucceeded = success;
            _state = MotionState.RoundOver;
            _grabAnchor = null;
            _idleTimer = 0f;
            if (!success && visual != null && visual.IsActiveRagdollMode)
            {
                visual.SetActiveControl(Vector3.zero, BodyForward, 0f, 0f);
            }
            if (!success) Fell?.Invoke(reason);
            if (logStateChanges) Debug.Log($"[DrunkPlayer] Round over ({(success ? "win" : "fail")}): {reason}", this);
        }

        private void HandleTimerExpired()
        {
            _state = MotionState.RoundOver;
            _grabAnchor = null;
            _idleTimer = 0f;
            if (logStateChanges) Debug.Log("[DrunkPlayer] Round over - the door is locked", this);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.35f);
            Vector3 chest = transform.position + Vector3.up * 1.0f;
            Gizmos.DrawWireSphere(chest + transform.forward * (punchRange * 0.5f), punchRadius + punchRange * 0.35f);
            Gizmos.color = new Color(0.2f, 0.9f, 0.6f, 0.5f);
            Gizmos.DrawRay(chest + transform.forward * 0.2f, transform.forward * grabRange);
        }
    }
}
