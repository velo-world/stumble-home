using System;
using UnityEngine;
using Velo.StumbleHome.Core;

namespace Velo.StumbleHome.Player
{
    /// <summary>
    /// 취중귀가 조작 프로토타입. 기획 v0.2 4.2~4.5.
    /// CharacterController + 절차적 상체 기울기만 쓴다(풀 래그돌 금지 — 네트워크 동기화와 복구가 지옥이 된다).
    /// 입력은 StumbleInput을 거치므로 Input System / Legacy 어느 설정에서도 동작한다.
    ///
    /// 파일 나눔:
    ///   DrunkPlayerController.cs          상태·참조·입력·공용 틱·라운드 종료
    ///   DrunkPlayerController.Movement.cs 걷기·중심·넘어짐·기상·감전·질주 피로·비주얼 값 전달
    ///   DrunkPlayerController.Combat.cs   때리기·발차기·와사바리·피격 반응
    ///   DrunkPlayerController.Carry.cs    업기·내리기·던지기·순간이동
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [DisallowMultipleComponent]
    public sealed partial class DrunkPlayerController : MonoBehaviour, IPunchable, IKnockdownable, IHeavyBody, IKnockdownPullable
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

        [Tooltip("맞은 부위와 골반 사이 거리로 만드는 회전량(1/m). 클수록 발목을 걷어차면 크게 돈다.")]
        [SerializeField, Min(0f)] private float contactTumbleScale = 0.22f;
        [Tooltip("접촉 회전으로 생기는 각속도의 상한(rad/s). 너무 크면 인형이 튄다.")]
        [SerializeField, Min(0f)] private float contactTumbleMax = 5.5f;
        [Tooltip("몸 전체가 굴러 넘어갈 때 쓰는 기본 토크(접촉점이 없을 때).")]
        [SerializeField, Min(0f)] private float swayTumbleTorque = 3.2f;

        [Header("때리기")]
        [SerializeField] private PunchTuning punch = PunchTuning.Default;

        [Header("발차기")]
        [SerializeField] private KickTuning kick = KickTuning.Default;

        [Header("잡기")]
        [SerializeField, Min(0f)] private float grabRange = 1.6f;
        [SerializeField] private LayerMask grabMask = ~0;
        [Tooltip("붙잡고 있을 때 흔들림 배율.")]
        [SerializeField, Range(0.05f, 1f)] private float grabSwayFactor = 0.35f;

        [Header("와사바리 (목감싸 다리걸기 = 밭다리)")]
        [SerializeField] private SweepTuning sweep = SweepTuning.Default;

        [Header("사람 들기 (업기)")]
        [SerializeField] private CarryTuning carry = CarryTuning.Default;

        [Header("디버그")]
        [SerializeField] private bool logStateChanges;
        [Tooltip("접촉 판정(정강이·발·목)을 기즈모로 그린다.")]
        [SerializeField] private bool drawContactGizmos;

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
        public Vector3 BodyPosition => visual != null && (visual.IsActiveRagdollMode || visual.IsRagdollActive) ? visual.RagdollWorldPosition : transform.position;
        public Vector3 BodyForward => visual != null && (visual.IsActiveRagdollMode || visual.IsRagdollActive) ? visual.RagdollForward : transform.forward;

        /// <summary>-1(왼쪽) ~ 1(오른쪽) 중심 쏠림.</summary>
        public float Balance => _balance;

        /// <summary>0~1 질주 피로(휘청 게이지). 1이면 발이 꼬여 앞으로 자빠진다.</summary>
        public float SprintFatigue => sprintFatigue;

        public float PunchCooldownRemaining => _punchCooldownRemaining;
        public float PunchCooldownRatio => punch.cooldown <= 0f ? 1f : 1f - Mathf.Clamp01(_punchCooldownRemaining / punch.cooldown);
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

        /// <summary>업기·던지기 거리 계산에 쓰는 몸의 대표 위치. 래그돌이면 골반이다.</summary>
        public Transform BodyTransform => visual != null && (visual.IsActiveRagdollMode || visual.IsRagdollActive) ? visual.RagdollPivot : transform;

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
        private bool _wasaBariClinchPending;
        private Vector3 _wasaBariClinchPoint;
        private bool _wasaBariImpactPending;
        private bool _wasaBariPullPending;
        private IKnockdownable _wasaBariDragTarget;
        private Vector3 _wasaBariDragAnchor;
        private float _wasaBariDragRemaining;
        private IHeavyBody _carriedBody;
        private CharacterVisual _carriedVisual;
        private bool _isCarried;
        private Transform _carriedBy;
        private float _kickTimer;
        private bool _kickActive;
        private bool _kickImpactPending;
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
        private readonly Collider[] _contactHits = new Collider[48];
        private readonly IPunchable[] _struckBuffer = new IPunchable[4];
        private Vector3 _lastSweepContactPoint;
        private Vector3 _lastKickContactPoint;
        private float _lastContactTime = -99f;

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

            TickSweep(dt);
            TickKick(dt);
            TickCarry(dt);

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
            ClearCombatState();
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
            ClearCombatState();
            DropCarriedBody();
            if (logStateChanges) Debug.Log("[DrunkPlayer] Round over - the door is locked", this);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.35f);
            Vector3 chest = transform.position + Vector3.up * 1.0f;
            Gizmos.DrawWireSphere(chest + transform.forward * (punch.range * 0.5f), punch.radius + punch.range * 0.35f);
            Gizmos.color = new Color(0.2f, 0.9f, 0.6f, 0.5f);
            Gizmos.DrawRay(chest + transform.forward * 0.2f, transform.forward * grabRange);
            Gizmos.color = new Color(0.95f, 0.85f, 0.2f, 0.4f);
            Gizmos.DrawWireSphere(chest + transform.forward * (sweep.clinchReach * 0.5f), sweep.clinchReach * 0.5f);
            Gizmos.color = new Color(0.4f, 0.6f, 1f, 0.4f);
            Gizmos.DrawWireSphere(chest + transform.forward * (carry.liftRange * 0.5f), carry.liftRange * 0.5f);

            if (!drawContactGizmos) return;
            Gizmos.color = new Color(1f, 0.1f, 0.1f, 0.9f);
            if (Time.time - _lastContactTime < 1.5f)
            {
                Gizmos.DrawSphere(_lastSweepContactPoint, 0.07f);
                Gizmos.DrawLine(_lastSweepContactPoint, _lastSweepContactPoint + Vector3.up * 0.6f);
                Gizmos.DrawSphere(_lastKickContactPoint, 0.07f);
            }

            Gizmos.color = new Color(0.9f, 0.3f, 0.9f, 0.8f);
            if (_wasaBariClinchPoint.sqrMagnitude > 0.0001f) Gizmos.DrawWireSphere(_wasaBariClinchPoint, sweep.clinchRadius);

            if (visual != null && visual.TryGetSweepSegment(out Vector3 knee, out Vector3 foot, out Vector3 shinVelocity))
            {
                Gizmos.DrawLine(knee, foot);
                Gizmos.DrawWireSphere(foot, sweep.shinRadius);
                Gizmos.DrawRay(foot, shinVelocity * 0.15f);
            }
        }
    }
}
