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
    public sealed class DrunkPlayerController : MonoBehaviour, IPunchable, IKnockdownable, IHeavyBody, IKnockdownPullable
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
        [SerializeField, Min(0f)] private float sprintMultiplier = 1.5f;
        [SerializeField, Min(0.1f)] private float acceleration = 14f;
        [Tooltip("달리기로 몰아칠 때의 가속도. 걷기보다훨씬 민첩하게 툭 튀어나간다.")]
        [SerializeField, Min(0.1f)] private float sprintAcceleration = 20f;
        [Tooltip("Shift를 누른 뒤 최고 속도까지 차오르는 속도(초당 비율).")]
        [SerializeField, Min(0.1f)] private float sprintRampSpeed = 2.4f;
        [Tooltip("질주 중 일정 박자로 탁탁 튀어나가는 추진력 변동 폭.")]
        [SerializeField, Range(0f, 0.6f)] private float sprintSurge = 0.10f;
        [SerializeField, Min(0f)] private float turnSpeed = 360f;
        [SerializeField, Min(1f)] private float jumpVelocity = 5.8f;
        [SerializeField] private float gravity = -22f;

        [Header("질주 피로 (휘청 게이지)")]
        [Tooltip("계속 달리면 차오르는 휘청 게이지 0~1. 다 차면 발이 꼬여 앞으로 자빠진다.")]
        [SerializeField, Range(0f, 1f)] private float sprintFatigue;
        [Tooltip("만취 최대에서 게이지가 가득 차 자빠지기까지 걸리는 시간(초).")]
        [SerializeField, Min(0.5f)] private float sprintIrritableSeconds = 3.5f;
        [Tooltip("멀쩡할 때(SwayScale 0) 게이지가 가득 차기까지 걸리는 시간(초).")]
        [SerializeField, Min(0.5f)] private float sprintFatigueMaxSeconds = 9f;
        [Tooltip("달리기를 놓았을 때 게이지가 줄어드는 속도(1/초).")]
        [SerializeField, Min(0f)] private float sprintFatigueDecayPerSecond = 0.22f;
        [Tooltip("달리기를 놓은 뒤 감소가 시작되기까지의 유예(초).")]
        [SerializeField, Min(0f)] private float sprintFatigueGrace = 0.45f;
        [Tooltip("넘어진 뒤 남는 게이지. 즉시 또 넘어지지 않게 한다.")]
        [SerializeField, Range(0f, 1f)] private float sprintFatigueResetAfterFall = 0.3f;
        [Tooltip("숙취해소제 버프 중(휘청 없음) 게이지가 줄어드는 속도(1/초).")]
        [SerializeField, Min(0f)] private float sprintFatigueSoberDecayPerSecond = 0.6f;
        [Tooltip("게이지가 높을수록 중심 쏠림이 커지는 배율 가산. 배율 = 1 + 게이지 × 이 값.")]
        [SerializeField, Min(0f)] private float sprintFatigueDriftBoost = 0.7f;
        [Tooltip("게이지가 가득 찼을 때 앞으로 자빠지며 실리는 전진 충격량.")]
        [SerializeField, Min(0f)] private float sprintFatigueFallForwardForce = 3.2f;
        [Tooltip("게이지가 가득 찼을 때 실리는 위쪽 충격량(발이 뜨며 고꾸라지는 느낌).")]
        [SerializeField, Min(0f)] private float sprintFatigueFallLiftForce = 0.4f;
        [Tooltip("게이지가 가득 찼을 때 몸통을 전방으로 굴리는 토크.")]
        [SerializeField, Min(0f)] private float sprintFatigueFallTorque = 2.2f;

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
        [SerializeField, Min(0f)] private float kickForce = 22f;
        [SerializeField, Min(0f)] private float kickAmount = 20f;
        [SerializeField, Min(0.05f)] private float kickAnimDuration = 0.35f;
        [SerializeField, Range(0f, 1f)] private float kickSelfFallChance = 0.18f;
        [SerializeField, Range(0f, 1f)] private float kickSelfFallChanceAtMaxDrunk = 0.55f;

        [Header("잡기")]
        [SerializeField, Min(0f)] private float grabRange = 1.6f;
        [SerializeField] private LayerMask grabMask = ~0;
        [Tooltip("붙잡고 있을 때 흔들림 배율.")]
        [SerializeField, Range(0.05f, 1f)] private float grabSwayFactor = 0.35f;

        [Header("와사바리 (목감싸 다리걸기 = 밭다리)")]
        [Tooltip("한쪽 팔로 상대 목을 감아 잡고 다리를 걸어 넘어뜨린다. Q.")]
        [SerializeField, Min(0f)] private float wasaBariCooldown = 6f;
        [Tooltip("상대 목을 잡을 수 있는 거리(m).")]
        [SerializeField, Min(0f)] private float wasaBariRange = 2.2f;
        [SerializeField, Min(0f)] private float wasaBariRadius = 0.85f;
        [Tooltip("목을 감아 잡아당기는 힘. 상대는 발이 걸려 뒤로 쓰러진다.")]
        [SerializeField, Min(0f)] private float wasaBariPullForce = 11f;
        [SerializeField, Min(0f)] private float wasaBariLiftForce = 2.4f;
        [Tooltip("와사바리 동작(팔 뻗어 목 감싸기 → 다리 걸기 → 끌어내리기) 재생 시간(초).")]
        [SerializeField, Min(0.05f)] private float wasaBariAnimDuration = 0.9f;
        [Tooltip("동작 길이 대비 상대를 실제로 넘어뜨리는 판정 시점(0~1). 목을 감고 다리를 건 뒤라야 순서가 보인다.")]
        [SerializeField, Range(0.2f, 0.95f)] private float wasaBariImpactPhase = 0.55f;
        [Tooltip("동작 길이 대비 상체·골반을 앞·아래로 싣는 시점(0~1).")]
        [SerializeField, Range(0.2f, 0.98f)] private float wasaBariPullPhase = 0.68f;
        [Tooltip("목이 잡힌 상대가 잡은 쪽으로 끌려오는 시간(초).")]
        [SerializeField, Min(0f)] private float wasaBariDragDuration = 0.2f;
        [Tooltip("목이 잡힌 상대를 끌어오는 가속도(m/s²).")]
        [SerializeField, Min(0f)] private float wasaBariDragAcceleration = 16f;
        [Tooltip("끌어내릴 때 골반에 싣는 전진 충격량.")]
        [SerializeField, Min(0f)] private float wasaBariLungeForce = 18f;
        [Tooltip("끌어내릴 때 골반에 싣는 하강 충격량.")]
        [SerializeField, Min(0f)] private float wasaBariDropForce = 5f;
        [Tooltip("끌어내릴 때 몸을 회전시키는 토크.")]
        [SerializeField, Min(0f)] private float wasaBariTumbleTorque = 2.2f;
        [SerializeField, Range(0f, 1f)] private float wasaBariSelfFallChance = 0.14f;
        [SerializeField, Range(0f, 1f)] private float wasaBariSelfFallChanceAtMaxDrunk = 0.55f;
        [SerializeField] private LayerMask wasaBariMask = ~0;

        [Header("사람 들기 (업기)")]
        [Tooltip("G를 한 번 누르면 앞의 상대를 등에 업고, 다시 누르면 내려놓는다(토글). 업고 있는 중 좌클릭이면 등 뒤로 집어던진다.")]
        [SerializeField, Min(0f)] private float liftRange = 1.3f;
        [SerializeField, Min(0f)] private float liftRadius = 0.5f;
        [Tooltip("업힌 사람의 목/어깨 기준점을 운반자 몸통 기준 어디에 둘지. 살짝 등 뒤로 빼서 몸이 겹치지 않게 한다.")]
        [SerializeField] private Vector3 carryNeckOffset = new Vector3(0f, 0.98f, -0.5f);
        [Tooltip("업고 있을 때 이동속도 배율.")]
        [SerializeField, Range(0.1f, 1f)] private float carrySpeedMultiplier = 0.75f;
        [Tooltip("등 뒤로 집어던지는 힘.")]
        [SerializeField, Min(0f)] private float throwForce = 12f;
        [SerializeField, Min(0f)] private float throwLiftForce = 5.5f;
        [SerializeField] private LayerMask liftMask = ~0;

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

        /// <summary>0~1 질주 피로(휘청 게이지). 1이면 발이 꼬여 앞으로 자빠진다.</summary>
        public float SprintFatigue => sprintFatigue;

        public float PunchCooldownRemaining => _punchCooldownRemaining;
        public float PunchCooldownRatio => punchCooldown <= 0f ? 1f : 1f - Mathf.Clamp01(_punchCooldownRemaining / punchCooldown);
        public string LastFallReason => _lastFallReason;
        public float TimeSinceLastFall => Time.time - _lastFallTime;
        public int FallCount => _fallCount;

        /// <summary>와사바리(목감싸 다리걸기) 쿨다운 남은 시간.</summary>
        public float WasaBariCooldownRemaining => _wasaBariCooldownRemaining;

        /// <summary>지금 누군가를 등에 업고 있는지.</summary>
        public bool IsCarrying => _carriedBody != null;

        /// <summary>지금 업고 있는 몸의 루트(없으면 null). 카메라 벽 판정에서 업힌 몸을 무시하는 데 쓴다.</summary>
        public Transform CurrentCarryTransform => _carriedTransform;

        /// <summary>지금 다른 사람에게 업혀 있는지(조작 불가).</summary>
        public bool IsCarried => _isCarried;

        public Transform BodyTransform => transform;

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
        private bool _extWasaBari;
        private bool _extLiftPressed;
        private float _extCameraYaw;
        private bool _fatiguePumping;
        private float _sprintFatigueGraceTimer;

        public void SetSimulationEnabled(bool enabled)
        {
            _simulationEnabled = enabled;
        }

        public void SetExternalInput(float move, float strafe, bool sprint, bool center, bool grab, bool punch, bool kick, bool jump, bool throwUp, bool wasaBari, bool liftPressed, float cameraYaw)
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
            if (wasaBari) _extWasaBari = true;
            if (liftPressed) _extLiftPressed = true;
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
        private float _wasaBariCooldownRemaining;
        private float _wasaBariTimer;
        private bool _wasaBariActive;
        private IKnockdownable _wasaBariTarget;
        private Vector3 _wasaBariNeckPoint;
        private bool _wasaBariImpactPending;
        private bool _wasaBariPullPending;
        private IKnockdownable _wasaBariDragTarget;
        private Vector3 _wasaBariDragAnchor;
        private float _wasaBariDragRemaining;
        private IHeavyBody _carriedBody;
        private bool _isCarried;
        private Transform _carriedBy;
        private float _kickTimer;
        private bool _kickActive;
        private float _spinTimer;
        private bool _spinActive;
        private float _pendingSelfFall;
        private string _pendingSelfFallReason = "Punch recoil - went spinning";
        private float _stunRemaining;
        private float _taserRemaining;
        private Transform _grabAnchor;
        private Transform _carriedTransform;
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

            // 질주 피로는 상태와 무관하게 매 프레임 갱신한다(차는 조건은 TickWalking이 세운다).
            _fatiguePumping = false;

            // 누군가 등에 업고 있으면 조작은 막히고 운반자 등 위에 축 늘어져 따라간다.
            if (_isCarried)
            {
                TickBeingCarried();
                TickSprintFatigue(dt);
                UpdateVisual();
                return;
            }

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

            TickSprintFatigue(dt);
            UpdateVisual();
            RespawnIfOutOfBounds();
        }

        private void TickTimers(float dt)
        {
            if (_punchCooldownRemaining > 0f) _punchCooldownRemaining = Mathf.Max(0f, _punchCooldownRemaining - dt);
            if (_kickCooldownRemaining > 0f) _kickCooldownRemaining = Mathf.Max(0f, _kickCooldownRemaining - dt);
            if (_wasaBariCooldownRemaining > 0f) _wasaBariCooldownRemaining = Mathf.Max(0f, _wasaBariCooldownRemaining - dt);

            if (_wasaBariActive)
            {
                _wasaBariTimer -= dt;
                float elapsed = wasaBariAnimDuration - Mathf.Max(0f, _wasaBariTimer);

                // 목을 감고 다리를 건 뒤에야 상대가 넘어지므로, 모션 중반에 판정을 넣는다.
                if (_wasaBariImpactPending && elapsed >= wasaBariAnimDuration * wasaBariImpactPhase)
                {
                    ApplyWasaBariImpact();
                }

                // 마무리 단계에서 상체·골반을 앞·아래로 실어 끌어내리는 무게를 준다.
                if (_wasaBariPullPending && elapsed >= wasaBariAnimDuration * wasaBariPullPhase)
                {
                    _wasaBariPullPending = false;
                    if (visual != null && visual.IsActiveRagdollMode)
                    {
                        visual.AddPelvisImpulse(BodyForward * wasaBariLungeForce + Vector3.down * wasaBariDropForce);
                        visual.AddPelvisTorque(new Vector3(wasaBariTumbleTorque, UnityEngine.Random.Range(-0.6f, 0.6f), wasaBariTumbleTorque * 0.5f));
                    }
                }

                // 목이 잡힌 상대는 짧게 잡은 쪽으로 끌려온다.
                if (_wasaBariDragRemaining > 0f)
                {
                    _wasaBariDragRemaining -= dt;
                    if (_wasaBariDragTarget is IKnockdownPullable pullable && _wasaBariDragTarget is MonoBehaviour dragTarget && dragTarget != null)
                    {
                        pullable.PullToward(_wasaBariDragAnchor, dt);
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
            if (carrying) speed *= carrySpeedMultiplier;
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

        /// <summary>넘어진다. 사유는 UI에 표시된다.</summary>
        public void KnockDown(string reason, Vector3? hitImpulse = null)
        {
            if (_state == MotionState.Falling || _state == MotionState.RoundOver) return;

            Vector3 fallVelocity = _horizontalVelocity + Vector3.up * Mathf.Max(0f, _verticalVelocity);
            Vector3 tumbleTorque = hitImpulse.HasValue
                ? Vector3.Cross(Vector3.up, hitImpulse.Value) * 0.72f + new Vector3(
                    UnityEngine.Random.Range(-2.5f, 2.5f),
                    UnityEngine.Random.Range(-3.5f, 3.5f),
                    UnityEngine.Random.Range(-2.5f, 2.5f))
                : BodyForward * (-_balance * 4.5f) + Vector3.Cross(Vector3.up, BodyForward) * 3.2f;

            _state = MotionState.Falling;
            _stateTimer = 0f;
            _idleTimer = 0f;
            _balance = 0f;
            _pendingSelfFall = 0f;
            // 넘어지면 휘청 게이지를 크게 덜어 즉시 또 자빠지지 않게 한다.
            sprintFatigue = Mathf.Clamp01(sprintFatigueResetAfterFall);
            _sprintFatigueGraceTimer = sprintFatigueGrace;
            _fatiguePumping = false;
            _grabAnchor = null;
            ClearWasaBariState();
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
            sprintFatigue = 0f;
            _sprintFatigueGraceTimer = 0f;
            _grabAnchor = null;
            ClearWasaBariState();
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

        /// <summary>밀치기/차량 충돌 등 외부 힘. Phase 3 훅.</summary>
        public void AddShove(Vector3 impulse)
        {
            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.AddPelvisImpulse(impulse * 7.5f);
                return;
            }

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
                direction.y = Mathf.Max(direction.y, 0.58f);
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

        /// <summary>
        /// 와사바리(목감싸 다리걸기 = 밭다리). 전방의 상대 목을 한쪽 팔로 감아 잡아당기고
        /// 동시에 다리를 걸어 넘어뜨린다. 상대 판정은 호스트(시뮬레이션 켜진 쪽)에서만 일어난다.
        /// </summary>
        private void TryWasaBari()
        {
            if (_wasaBariCooldownRemaining > 0f) return;

            _wasaBariCooldownRemaining = wasaBariCooldown;
            _wasaBariTimer = wasaBariAnimDuration;
            _wasaBariActive = true;
            if (_audio != null) _audio.PlayWasaBari();

            // 판정은 동작 중반(목을 감고 다리를 건 뒤)에 들어간다 — 잡히고 나서 걸려 넘어지는 순서가 보이게.
            _wasaBariTarget = FindKnockdownTarget(out Vector3 neckPoint);
            _wasaBariNeckPoint = neckPoint;
            _wasaBariImpactPending = true;
            _wasaBariPullPending = true;
            _wasaBariDragTarget = null;
            _wasaBariDragRemaining = 0f;

            // 만취하면 목을 잡다가 자기 발에 걸려 같이 넘어진다(빗나가도 헛발질로 넘어질 수 있다).
            float selfFallChance = Mathf.Lerp(wasaBariSelfFallChance, wasaBariSelfFallChanceAtMaxDrunk, SwayScale);
            if (UnityEngine.Random.value < selfFallChance)
            {
                _pendingSelfFallReason = "Wasa-bari - tripped over own legs";
                _pendingSelfFall = wasaBariAnimDuration * 0.8f;
            }
        }

        /// <summary>목을 감고 다리를 건 시점 — 잡아당겨 넘어뜨리고, 잠깐 잡은 쪽으로 끌고 온다.</summary>
        private void ApplyWasaBariImpact()
        {
            _wasaBariImpactPending = false;

            IKnockdownable target = _wasaBariTarget;
            _wasaBariTarget = null;
            if (target is MonoBehaviour targetBehaviour && targetBehaviour == null) target = null;
            if (target == null)
            {
                target = FindKnockdownTarget(out Vector3 freshNeck);
                if (target != null) _wasaBariNeckPoint = freshNeck;
            }
            if (target == null) return;

            Vector3 neckPoint = _wasaBariNeckPoint;
            Vector3 towardSelf = BodyPosition - neckPoint;
            towardSelf.y = 0f;
            if (towardSelf.sqrMagnitude < 0.0001f) towardSelf = -BodyForward;
            Vector3 impulse = towardSelf.normalized * wasaBariPullForce + Vector3.up * wasaBariLiftForce;
            target.ReceiveKnockdown(impulse, neckPoint, gameObject, "Wasa-bari - neck clinch and leg hook");

            _wasaBariDragTarget = target;
            _wasaBariDragAnchor = BodyPosition;
            _wasaBariDragRemaining = wasaBariDragDuration;

            if (_audio != null) _audio.PlayImpact();
        }

        /// <summary>넘어지거나 체크포인트로 돌아갈 때 진행 중인 와사바리 상태를 지운다.</summary>
        private void ClearWasaBariState()
        {
            _wasaBariActive = false;
            _wasaBariTimer = 0f;
            _wasaBariTarget = null;
            _wasaBariImpactPending = false;
            _wasaBariPullPending = false;
            _wasaBariDragTarget = null;
            _wasaBariDragRemaining = 0f;
        }

        /// <summary>전방 와사바리 사거리 안에서 목을 잡을 수 있는 상대를 고른다.</summary>
        private IKnockdownable FindKnockdownTarget(out Vector3 neckPoint)
        {
            Vector3 chest = BodyPosition + Vector3.up * 1.15f;
            neckPoint = chest;

            Vector3 center = chest + BodyForward * (wasaBariRange * 0.5f);
            Collider[] hits = Physics.OverlapSphere(center, wasaBariRadius + wasaBariRange * 0.45f, wasaBariMask, QueryTriggerInteraction.Ignore);

            IKnockdownable best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hit = hits[i];
                if (hit == null || hit.transform.IsChildOf(transform)) continue;

                IKnockdownable candidate = hit.GetComponentInParent<IKnockdownable>();
                if (candidate == null || ReferenceEquals(candidate, this)) continue;

                IHeavyBody heavy = hit.GetComponentInParent<IHeavyBody>();
                if (heavy != null && heavy.IsCarried) continue;

                DrunkPlayerController other = candidate as DrunkPlayerController;
                if (other != null && (other._isCarried || other.IsFalling || other.CurrentState == MotionState.RoundOver || other.IsTased)) continue;

                Vector3 closest = hit.ClosestPoint(chest);
                Vector3 flat = closest - BodyPosition;
                flat.y = 0f;
                float distance = flat.magnitude;
                if (distance > wasaBariRange) continue;
                if (flat.sqrMagnitude > 0.0001f && Vector3.Dot(flat.normalized, BodyForward) < -0.1f) continue;

                if (distance < bestDistance)
                {
                    best = candidate;
                    bestDistance = distance;
                    neckPoint = closest + Vector3.up * 0.3f;
                }
            }

            return best;
        }

        /// <summary>G 입력(누름) 한 번으로 업기/내리기를 토글하는 업기 처리.</summary>
        private void UpdateCarry(bool liftPressed, bool vulnerable)
        {
            if (_carriedBody != null && _carriedTransform == null)
            {
                _carriedBody = null;
                _carriedTransform = null;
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
            target.BeginCarried(gameObject);
        }

        /// <summary>전방 liftRange 안에서 등에 업을 수 있는 상대를 고른다.</summary>
        private IHeavyBody FindHeavyBody()
        {
            Vector3 chest = BodyPosition + Vector3.up * 0.9f;
            Vector3 center = chest + BodyForward * (liftRange * 0.5f);
            Collider[] hits = Physics.OverlapSphere(center, liftRadius + liftRange * 0.45f, liftMask, QueryTriggerInteraction.Ignore);

            IHeavyBody best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hit = hits[i];
                if (hit == null || hit.transform.IsChildOf(transform)) continue;

                IHeavyBody candidate = hit.GetComponentInParent<IHeavyBody>();
                if (candidate == null || ReferenceEquals(candidate, this)) continue;
                if (candidate.IsCarried || candidate.BodyTransform == null) continue;

                DrunkPlayerController other = candidate as DrunkPlayerController;
                if (other != null && (other._isCarried || other.IsFalling || other.CurrentState == MotionState.RoundOver || other.IsTased)) continue;

                Vector3 flat = candidate.BodyTransform.position - BodyPosition;
                flat.y = 0f;
                float distance = flat.magnitude;
                if (distance > liftRange) continue;
                if (flat.sqrMagnitude > 0.0001f && Vector3.Dot(flat.normalized, BodyForward) < 0.1f) continue;

                if (distance < bestDistance)
                {
                    best = candidate;
                    bestDistance = distance;
                }
            }

            return best;
        }

        /// <summary>업힌 사람을 등 뒤 어깨 높이에 매 프레임 붙여 따라오게 한다.</summary>
        private void UpdateCarriedPose()
        {
            if (_carriedBody == null || _carriedTransform == null)
            {
                _carriedBody = null;
                _carriedTransform = null;
                return;
            }

            if (!_carriedBody.IsCarried)
            {
                _carriedBody = null;
                _carriedTransform = null;
                return;
            }

            _carriedBody.MoveCarried(CarryNeckPoint(), Quaternion.LookRotation(BodyForward, Vector3.up));
        }

        private Vector3 CarryNeckPoint()
        {
            return BodyPosition
                + Vector3.up * carryNeckOffset.y
                + BodyForward * carryNeckOffset.z;
        }

        /// <summary>G를 다시 눌러 업기를 풀었을 때 — 던지지 않고 가까운 바닥에 살짝 내려놓는다.</summary>
        private void DropCarriedBody()
        {
            IHeavyBody body = _carriedBody;
            _carriedBody = null;
            _carriedTransform = null;
            if (body == null) return;

            Vector3 neckPoint = BodyPosition + Vector3.up * 0.9f + BodyForward * 0.2f;
            body.DropCarried(neckPoint, Quaternion.LookRotation(BodyForward, Vector3.up));
        }

        /// <summary>업고 있는 중 좌클릭 — 등 뒤로 집어던진다.</summary>
        private void ThrowCarriedBody()
        {
            IHeavyBody body = _carriedBody;
            _carriedBody = null;
            _carriedTransform = null;
            if (body == null) return;

            Vector3 behind = -BodyForward;
            Vector3 neckPoint = BodyPosition + behind * 0.85f + Vector3.up * 1.0f;
            Vector3 impulse = behind * throwForce + Vector3.up * throwLiftForce;

            body.ThrowCarried(neckPoint, Quaternion.LookRotation(BodyForward, Vector3.up), impulse);
            if (_audio != null) _audio.PlayPunch();
        }

        /// <summary>업혀 있는 동안의 틱 — 조작 불가, 조인트를 풀어 축 늘어진 채 운반자를 따라간다.</summary>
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
            _wasaBariActive = false;

            if (visual != null && visual.IsActiveRagdollMode)
            {
                Vector3 face = _carriedBy != null ? _carriedBy.forward : transform.forward;
                face.y = 0f;
                visual.SetActiveControl(Vector3.zero, face.sqrMagnitude > 0.001f ? face.normalized : BodyForward, 0.04f, 0f);
            }
        }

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
            _pendingSelfFall = 0f;
            _balance = 0f;
            _idleTimer = 0f;
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _kickActive = false;
            _spinActive = false;

            if (visual != null && visual.IsActiveRagdollMode) visual.SetActiveControl(Vector3.zero, BodyForward, 0.04f, 0f);
        }

        void IHeavyBody.MoveCarried(Vector3 neckPoint, Quaternion worldRotation)
        {
            if (!_isCarried) return;
            if (visual != null && visual.IsActiveRagdollMode)
            {
                // 목/어께 기준점을 래그돌 피벗(골반) 위치로 환산해 붙인다.
                visual.TeleportRagdoll(neckPoint + Vector3.down * 0.42f);
            }
        }

        void IHeavyBody.DropCarried(Vector3 neckPoint, Quaternion worldRotation)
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

            if (visual != null && visual.IsActiveRagdollMode) visual.TeleportRagdoll(neckPoint + Vector3.down * 0.9f);
        }

        void IHeavyBody.ThrowCarried(Vector3 neckPoint, Quaternion worldRotation, Vector3 impulse)
        {
            if (!_isCarried) return;

            _isCarried = false;
            _carriedBy = null;

            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.TeleportRagdoll(neckPoint + Vector3.down * 0.42f);
            }

            KnockDown("Thrown over the shoulder", impulse);

            if (visual != null && visual.IsActiveRagdollMode)
            {
                visual.AddPelvisImpulse(impulse);
                visual.AddPelvisTorque(new Vector3(
                    UnityEngine.Random.Range(-6f, 6f),
                    UnityEngine.Random.Range(-4f, 4f),
                    UnityEngine.Random.Range(-6f, 6f)));
            }
        }

        void IKnockdownable.ReceiveKnockdown(Vector3 impulse, Vector3 hitPoint, GameObject source, string reason)
        {
            AddShove(impulse);
            KnockDown(string.IsNullOrEmpty(reason) ? "Wasa-bari" : reason, impulse);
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
                visual.AddPelvisAcceleration(direction * wasaBariDragAcceleration);
            }
            else
            {
                _horizontalVelocity += direction * (wasaBariDragAcceleration * deltaTime);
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
            visual.SpinAngle = _spinActive ? Mathf.Lerp(0f, punchSpinDegrees, 1f - Mathf.Clamp01(_spinTimer / Mathf.Max(0.01f, punchSpinDuration))) : 0f;
            visual.KickBlend = _kickActive ? Mathf.Sin(Mathf.Clamp01(1f - _kickTimer / Mathf.Max(0.01f, kickAnimDuration)) * Mathf.PI) : 0f;
            float wasaProgress = _wasaBariActive ? Mathf.Clamp01(1f - _wasaBariTimer / Mathf.Max(0.01f, wasaBariAnimDuration)) : 0f;
            visual.WasaBariPhase = wasaProgress;
            visual.WasaBariBlend = _wasaBariActive ? Mathf.Clamp01(wasaProgress * 10f) * Mathf.Clamp01((1f - wasaProgress) * 5f) : 0f;
            visual.CarryBlend = Mathf.MoveTowards(visual.CarryBlend, _carriedBody != null ? 1f : 0f, Time.deltaTime * 6f);
            visual.IdleUrgency = _state == MotionState.Walking && _idleTimer > 0f ? Mathf.Clamp01(_idleTimer / Mathf.Max(0.1f, idleFallDelay)) : 0f;
            visual.Stun = _state == MotionState.Stunned || _taserRemaining > 0f;
            visual.ThrowUp = drunkMeter != null && drunkMeter.IsVulnerable;
            if (_isCarried) visual.FallBlend = 0f;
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
            sprintFatigue = 0f;
            _sprintFatigueGraceTimer = 0f;
            DropCarriedBody();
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
            sprintFatigue = 0f;
            _sprintFatigueGraceTimer = 0f;
            DropCarriedBody();
            if (logStateChanges) Debug.Log("[DrunkPlayer] Round over - the door is locked", this);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.35f);
            Vector3 chest = transform.position + Vector3.up * 1.0f;
            Gizmos.DrawWireSphere(chest + transform.forward * (punchRange * 0.5f), punchRadius + punchRange * 0.35f);
            Gizmos.color = new Color(0.2f, 0.9f, 0.6f, 0.5f);
            Gizmos.DrawRay(chest + transform.forward * 0.2f, transform.forward * grabRange);
            Gizmos.color = new Color(0.95f, 0.85f, 0.2f, 0.4f);
            Gizmos.DrawWireSphere(chest + transform.forward * (wasaBariRange * 0.5f), wasaBariRange * 0.5f);
            Gizmos.color = new Color(0.4f, 0.6f, 1f, 0.4f);
            Gizmos.DrawWireSphere(chest + transform.forward * (liftRange * 0.5f), liftRange * 0.5f);
        }
    }
}
