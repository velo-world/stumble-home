using System.Collections.Generic;
using UnityEngine;
using Velo.StumbleHome.Core;

namespace Velo.StumbleHome.Player
{
    /// <summary>
    /// 프리미티브를 조합해 만드는 2.5~3등신 통통 캐릭터 비주얼(Gang Beasts 톤).
    /// 넘어짐·기울기·휘청임·펀치 회전·발차기·와사바리·업히기 같은 몸의 연출은 이 컴포넌트가 담당하고,
    /// 컨트롤러는 값만 넘겨준다.
    ///
    /// 접촉 판정에 쓰는 실제 뼈 위치도 여기서 알려준다(컨트롤러는 그 위치로만 히트를 정한다):
    ///   TryGetSweepSegment  와사바리 정강이(무릎~발)와 그 속도
    ///   TryGetKickFoot      발차기 발 위치와 속도
    ///   GetBodyAxis         몸의 세로 축(발바닥 → 머리) — 접촉 높이 판정
    /// </summary>
    public sealed class CharacterVisual : MonoBehaviour
    {
        public struct Palette
        {
            public Color Shirt;
            public Color Pants;
            public Color Skin;
            public Color Shoe;
            public Color Tie;

            public static Palette Salaryman => new Palette
            {
                Shirt = new Color(0.93f, 0.93f, 0.90f),
                Pants = new Color(0.16f, 0.18f, 0.24f),
                Skin = new Color(1.00f, 0.83f, 0.72f),
                Shoe = new Color(0.10f, 0.10f, 0.12f),
                Tie = new Color(0.75f, 0.12f, 0.14f)
            };

            public static Palette Student => new Palette
            {
                Shirt = new Color(0.16f, 0.24f, 0.45f),
                Pants = new Color(0.22f, 0.22f, 0.24f),
                Skin = new Color(0.98f, 0.80f, 0.68f),
                Shoe = new Color(0.92f, 0.92f, 0.94f),
                Tie = new Color(0.35f, 0.60f, 0.95f)
            };

            public static Palette Ajusshi => new Palette
            {
                Shirt = new Color(0.95f, 0.45f, 0.12f),
                Pants = new Color(0.30f, 0.32f, 0.36f),
                Skin = new Color(0.95f, 0.76f, 0.62f),
                Shoe = new Color(0.20f, 0.20f, 0.22f),
                Tie = new Color(0.20f, 0.55f, 0.35f)
            };
        }

        // 뼈대 순서 — ConfigurableJoint의 부모 사슬과 같다. 로컬 FK로 자세를 세울 때 쓴다.
        private const int BonePelvis = 0;
        private const int BoneHead = 1;
        private const int BoneArmL = 2;
        private const int BoneElbowL = 3;
        private const int BoneArmR = 4;
        private const int BoneElbowR = 5;
        private const int BoneLegL = 6;
        private const int BoneKneeL = 7;
        private const int BoneLegR = 8;
        private const int BoneKneeR = 9;
        private const int BoneCount = 10;

        private static readonly int[] BoneParents = { -1, BonePelvis, BonePelvis, BoneArmL, BonePelvis, BoneArmR, BonePelvis, BoneLegL, BonePelvis, BoneLegR };

        /// <summary>골반 기준 발(신발) 중심의 로컬 위치. 정강이·발 접촉점.</summary>
        private static readonly Vector3 FootLocalOffset = new Vector3(0f, -0.225f, 0.06f);

        /// <summary>업혀 있을 때 몸을 앞으로 기울이는 각도(도). 운반자 등에 엎드린 모양.</summary>
        private const float CarriedPitch = 14f;

        /// <summary>-1(왼쪽 쏠림) ~ 1(오른쪽 쏠림).</summary>
        public float Balance { get; set; }

        /// <summary>0 서 있음 ~ 1 완전히 넘어짐.</summary>
        public float FallBlend { get; set; }

        /// <summary>0~1 이동 속도 비율(걷기 사이클용).</summary>
        public float Locomotion { get; set; }

        /// <summary>0 걷기 ~ 1 완전 질주. 달릴 때만 상체를 앞으로 폭 숙이고 팔을 뒤로 날린다.</summary>
        public float SprintAmount { get; set; }

        /// <summary>0~1 질주 피로. 높을수록 숨이 차 허덕이는 자세(상체 앞숙·어깨 들썩임·팔 흔들림·고개 끄덕임)가 된다.</summary>
        public float SprintFatigue { get; set; }

        /// <summary>펀치 반작용 회전각(도).</summary>
        public float SpinAngle { get; set; }

        /// <summary>0~1 발로 까기 동작 세기(양 끝이 0인 봉우리).</summary>
        public float KickBlend { get; set; }

        /// <summary>0~1 발차기 진행도. 0.3까지 무릎 들기, 0.5 부근에서 뻗기, 뒤로 갈수록 거두기.</summary>
        public float KickPhase { get; set; }

        /// <summary>0~1 와사바리(목감싸 다리걸기 = 밭다리) 동작 세기.</summary>
        public float WasaBariBlend { get; set; }

        /// <summary>0~1 와사바리 동작 진행도(0 목 감기 → 1 상대를 끌어내려 넘어뜨리기).</summary>
        public float WasaBariPhase { get; set; }

        /// <summary>0~1 업기 자세(어께 뒤로 팔을 올려 업힌 사람을 받치는 정도).</summary>
        public float CarryBlend { get; set; }

        /// <summary>0~1 가만히 서 있어서 넘어지기 직전까지의 위태로운 정도.</summary>
        public float IdleUrgency { get; set; }

        /// <summary>넘어지는 중인지(기상 중과 구분).</summary>
        public bool IsGettingUp { get; set; }
        public bool Stun { get; set; }
        public bool ThrowUp { get; set; }

        /// <summary>업혀서 운반자에게 붙어 있는 동안(물리 정지, 자세 고정).</summary>
        public bool CarriedHold { get; private set; }

        /// <summary>골반(피벗)의 원래 로컬 높이. 업힌 몸을 운반자 쪽에서 붙일 때 쓴다.</summary>
        public Vector3 PivotHomeLocal => _pivotHome;

        private Transform _pivot;
        private Transform _head;
        private Transform _armLeft;
        private Transform _armRight;
        private Transform _elbowLeft;
        private Transform _elbowRight;
        private Transform _legLeft;
        private Transform _legRight;
        private Transform _kneeLeft;
        private Transform _kneeRight;
        private Transform _tie;
        private Vector3 _pivotHome;
        private Vector3 _headHome;

        private bool _ragdollActive;
        private bool _activeRagdollMode;
        private bool _networkReplayMode;
        private readonly List<Rigidbody> _ragdollBodies = new List<Rigidbody>();
        private readonly List<Collider> _ragdollColliders = new List<Collider>();
        private readonly List<ConfigurableJoint> _limbJoints = new List<ConfigurableJoint>();
        private readonly List<float> _limbBaseSprings = new List<float>();
        private Rigidbody _pelvisBody;
        private ConfigurableJoint _headJoint;
        private ConfigurableJoint _armLJoint;
        private ConfigurableJoint _armRJoint;
        private ConfigurableJoint _elbowLJoint;
        private ConfigurableJoint _elbowRJoint;
        private ConfigurableJoint _legLJoint;
        private ConfigurableJoint _legRJoint;
        private ConfigurableJoint _kneeLJoint;
        private ConfigurableJoint _kneeRJoint;

        private readonly Rigidbody[] _boneBodies = new Rigidbody[BoneCount];
        private readonly Transform[] _boneTransforms = new Transform[BoneCount];
        private readonly Vector3[] _boneRestOffsets = new Vector3[BoneCount];
        private readonly Vector3[] _posePositions = new Vector3[BoneCount];
        private readonly Quaternion[] _poseRotations = new Quaternion[BoneCount];
        private readonly Quaternion[] _carryLocals = new Quaternion[BoneCount];
        private readonly Quaternion[] _replayLocals = new Quaternion[BoneCount];

        private Vector3 _desiredVelocity;
        private Vector3 _desiredFacing = Vector3.forward;
        private float _activeStrength = 1f;
        private float _activeMoveAccel = 16f;
        private bool _activeGrounded;
        private float _jumpGraceTimer;
        private PhysicsMaterial _zeroFrictionMat;
        private PhysicsMaterial _fallFrictionMat;
        private bool _usingFallFriction;

        private bool _carryHoldPrevRagdoll;
        private Vector3 _carrySmoothPos;
        private bool _carryHasAnchor;
        private Vector3 _carryRootPos;
        private bool _carryRootSet;

        private Vector3 _footTrailPrev;
        private Vector3 _footTrailVelocity;
        private bool _footTrailValid;

        private struct IgnoredPair
        {
            public CharacterVisual Other;
            public Collider A;
            public Collider B;
        }

        private readonly List<IgnoredPair> _ignoredPairs = new List<IgnoredPair>();

        public bool IsRagdollActive => _ragdollActive;
        public bool IsActiveRagdollMode => _activeRagdollMode;
        public Transform RagdollPivot => _pivot;
        public Vector3 RagdollWorldPosition => _pivot != null ? _pivot.position : transform.position;
        public Vector3 RagdollForward => _pivot != null ? Vector3.ProjectOnPlane(_pivot.forward, Vector3.up).normalized : transform.forward;
        public Vector3 RagdollVelocity => _pelvisBody != null ? _pelvisBody.linearVelocity : Vector3.zero;
        public bool IsGrounded => _activeGrounded;
        private float _time;
        private float _wobbleSeed;
        private float _smoothedBalance;
        private float _smoothedFall;
        private float _fallVelocity;
        private float _fallRollSign = 1f;
        private float _impactTimer = 99f;
        private float _walkCycle;
        private float _pantCycle;

        private void Awake()
        {
            _wobbleSeed = Random.Range(0f, 100f);
        }

        /// <summary>비주얼을 만들고 호스트 오브젝트의 자식으로 붙인다.</summary>
        public static CharacterVisual Build(
            GameObject host,
            Palette palette,
            HumanoidSkinFollower.CharacterKind skinKind = HumanoidSkinFollower.CharacterKind.Normal)
        {
            GameObject visualRoot = new GameObject("Visual");
            visualRoot.transform.SetParent(host.transform, false);
            CharacterVisual visual = visualRoot.AddComponent<CharacterVisual>();
            visual.Construct(palette, skinKind);
            return visual;
        }

        private void Construct(Palette palette, HumanoidSkinFollower.CharacterKind skinKind)
        {
            _pivot = new GameObject("Pivot").transform;
            _pivot.SetParent(transform, false);
            _pivotHome = new Vector3(0f, 0.585f, 0f);
            _pivot.localPosition = _pivotHome;

            // 2.5등신 통통 몸통 — 짧은 셔츠 위로 뱃살이 삐져나온 직장인 비율 + 옷깃·주머니
            Part("ShirtTorso", PrimitiveType.Capsule, _pivot, new Vector3(0f, 0.28f, 0f), new Vector3(0.56f, 0.22f, 0.48f), palette.Shirt);
            Part("Neck", PrimitiveType.Cylinder, _pivot, new Vector3(0f, 0.48f, 0f), new Vector3(0.24f, 0.09f, 0.22f), palette.Skin);
            GameObject collarL = Part("CollarL", PrimitiveType.Cube, _pivot, new Vector3(-0.08f, 0.41f, 0.17f), new Vector3(0.14f, 0.06f, 0.12f), palette.Shirt);
            collarL.transform.localRotation = Quaternion.Euler(22f, -15f, -24f);
            GameObject collarR = Part("CollarR", PrimitiveType.Cube, _pivot, new Vector3(0.08f, 0.41f, 0.17f), new Vector3(0.14f, 0.06f, 0.12f), palette.Shirt);
            collarR.transform.localRotation = Quaternion.Euler(22f, 15f, 24f);
            Part("ShirtPocket", PrimitiveType.Cube, _pivot, new Vector3(0.15f, 0.26f, 0.22f), new Vector3(0.10f, 0.11f, 0.03f), new Color(0.86f, 0.86f, 0.84f));

            Part("Belly", PrimitiveType.Sphere, _pivot, new Vector3(0f, 0.08f, 0.05f), new Vector3(0.56f, 0.34f, 0.50f), palette.Skin);
            Part("BellyButton", PrimitiveType.Sphere, _pivot, new Vector3(0f, 0.06f, 0.29f), new Vector3(0.04f, 0.04f, 0.03f), new Color(0.75f, 0.55f, 0.46f));
            Part("PantsPelvis", PrimitiveType.Capsule, _pivot, new Vector3(0f, -0.05f, 0f), new Vector3(0.53f, 0.15f, 0.47f), palette.Pants);
            Part("Belt", PrimitiveType.Cylinder, _pivot, new Vector3(0f, 0.01f, 0f), new Vector3(0.54f, 0.03f, 0.48f), new Color(0.12f, 0.12f, 0.14f));
            Part("BeltBuckle", PrimitiveType.Cube, _pivot, new Vector3(0f, 0.01f, 0.24f), new Vector3(0.11f, 0.07f, 0.03f), new Color(0.72f, 0.74f, 0.78f));

            // 다리가 짧으면 발을 빨리굴려야 해서 종종걸음이 된다. 허벅지·종아리를 길게 빼서 성큼성큼 걷는다.
            _legLeft = LimbPivot("LegPivotL", _pivot, new Vector3(-0.13f, -0.08f, 0f));
            _legRight = LimbPivot("LegPivotR", _pivot, new Vector3(0.13f, -0.08f, 0f));
            Part("HipCapL", PrimitiveType.Sphere, _legLeft, Vector3.zero, new Vector3(0.205f, 0.205f, 0.205f), palette.Pants);
            Part("HipCapR", PrimitiveType.Sphere, _legRight, Vector3.zero, new Vector3(0.205f, 0.205f, 0.205f), palette.Pants);
            Part("ThighL", PrimitiveType.Capsule, _legLeft, new Vector3(0f, -0.115f, 0f), new Vector3(0.205f, 0.185f, 0.205f), palette.Pants);
            Part("ThighR", PrimitiveType.Capsule, _legRight, new Vector3(0f, -0.115f, 0f), new Vector3(0.205f, 0.185f, 0.205f), palette.Pants);

            _kneeLeft = LimbPivot("KneeL", _legLeft, new Vector3(0f, -0.235f, 0f));
            _kneeRight = LimbPivot("KneeR", _legRight, new Vector3(0f, -0.235f, 0f));
            Part("KneeCapL", PrimitiveType.Sphere, _kneeLeft, Vector3.zero, new Vector3(0.195f, 0.195f, 0.195f), palette.Pants);
            Part("KneeCapR", PrimitiveType.Sphere, _kneeRight, Vector3.zero, new Vector3(0.195f, 0.195f, 0.195f), palette.Pants);
            Part("ShinL", PrimitiveType.Capsule, _kneeLeft, new Vector3(0f, -0.115f, 0f), new Vector3(0.195f, 0.17f, 0.195f), palette.Pants);
            Part("ShinR", PrimitiveType.Capsule, _kneeRight, new Vector3(0f, -0.115f, 0f), new Vector3(0.195f, 0.17f, 0.195f), palette.Pants);
            Part("PantCuffL", PrimitiveType.Cylinder, _kneeLeft, new Vector3(0f, -0.19f, 0f), new Vector3(0.20f, 0.02f, 0.20f), new Color(0.12f, 0.13f, 0.18f));
            Part("PantCuffR", PrimitiveType.Cylinder, _kneeRight, new Vector3(0f, -0.19f, 0f), new Vector3(0.20f, 0.02f, 0.20f), new Color(0.12f, 0.13f, 0.18f));
            Part("ShoeL", PrimitiveType.Sphere, _kneeLeft, new Vector3(0f, -0.225f, 0.06f), new Vector3(0.22f, 0.11f, 0.31f), palette.Shoe);
            Part("ShoeR", PrimitiveType.Sphere, _kneeRight, new Vector3(0f, -0.225f, 0.06f), new Vector3(0.22f, 0.11f, 0.31f), palette.Shoe);
            Part("ShoeSoleL", PrimitiveType.Cube, _kneeLeft, new Vector3(0f, -0.265f, 0.06f), new Vector3(0.20f, 0.03f, 0.29f), new Color(0.06f, 0.06f, 0.07f));
            Part("ShoeSoleR", PrimitiveType.Cube, _kneeRight, new Vector3(0f, -0.265f, 0.06f), new Vector3(0.20f, 0.03f, 0.29f), new Color(0.06f, 0.06f, 0.07f));

            // 짧은 팔 (몸통 안쪽으로 깊게 연결 + 팔꿈치 이음새를 전완과 동일 반경으로 매끈하게)
            _armLeft = LimbPivot("ArmPivotL", _pivot, new Vector3(-0.24f, 0.33f, 0f));
            _armRight = LimbPivot("ArmPivotR", _pivot, new Vector3(0.24f, 0.33f, 0f));
            Part("ShoulderCapL", PrimitiveType.Sphere, _armLeft, Vector3.zero, new Vector3(0.175f, 0.175f, 0.175f), palette.Shirt);
            Part("ShoulderCapR", PrimitiveType.Sphere, _armRight, Vector3.zero, new Vector3(0.175f, 0.175f, 0.175f), palette.Shirt);
            Part("UpperArmL", PrimitiveType.Capsule, _armLeft, new Vector3(0f, -0.085f, 0f), new Vector3(0.17f, 0.12f, 0.17f), palette.Shirt);
            Part("UpperArmR", PrimitiveType.Capsule, _armRight, new Vector3(0f, -0.085f, 0f), new Vector3(0.17f, 0.12f, 0.17f), palette.Shirt);
            Part("SleeveCuffL", PrimitiveType.Cylinder, _armLeft, new Vector3(0f, -0.155f, 0f), new Vector3(0.178f, 0.02f, 0.178f), new Color(0.86f, 0.86f, 0.84f));
            Part("SleeveCuffR", PrimitiveType.Cylinder, _armRight, new Vector3(0f, -0.155f, 0f), new Vector3(0.178f, 0.02f, 0.178f), new Color(0.86f, 0.86f, 0.84f));

            _elbowLeft = LimbPivot("ElbowL", _armLeft, new Vector3(0f, -0.17f, 0f));
            _elbowRight = LimbPivot("ElbowR", _armRight, new Vector3(0f, -0.17f, 0f));
            Part("ElbowCapL", PrimitiveType.Sphere, _elbowLeft, Vector3.zero, new Vector3(0.145f, 0.145f, 0.145f), palette.Skin);
            Part("ElbowCapR", PrimitiveType.Sphere, _elbowRight, Vector3.zero, new Vector3(0.145f, 0.145f, 0.145f), palette.Skin);
            Part("ForeArmL", PrimitiveType.Capsule, _elbowLeft, new Vector3(0f, -0.08f, 0f), new Vector3(0.145f, 0.11f, 0.145f), palette.Skin);
            Part("ForeArmR", PrimitiveType.Capsule, _elbowRight, new Vector3(0f, -0.08f, 0f), new Vector3(0.145f, 0.11f, 0.145f), palette.Skin);
            Part("HandL", PrimitiveType.Sphere, _elbowLeft, new Vector3(0f, -0.17f, 0f), new Vector3(0.16f, 0.16f, 0.16f), palette.Skin);
            Part("HandR", PrimitiveType.Sphere, _elbowRight, new Vector3(0f, -0.17f, 0f), new Vector3(0.16f, 0.16f, 0.16f), palette.Skin);

            GameObject bottle = Part("SojuBottle", PrimitiveType.Cylinder, _elbowRight, new Vector3(0.03f, -0.16f, 0.12f), new Vector3(0.09f, 0.15f, 0.09f), new Color(0.12f, 0.52f, 0.22f));
            bottle.transform.localRotation = Quaternion.Euler(72f, 0f, -12f);
            Part("SojuNeck", PrimitiveType.Cylinder, bottle.transform, new Vector3(0f, 1.15f, 0f), new Vector3(0.45f, 0.45f, 0.45f), new Color(0.12f, 0.52f, 0.22f));

            // 마시멜로 네모 머리 (귀·코 없는 둥근 네모 장난감 스타일)
            GameObject head = RoundedBoxPart("Head", _pivot, new Vector3(0f, 0.78f, 0f), new Vector3(0.76f, 0.64f, 0.64f), 0.18f, palette.Skin);
            _head = head.transform;
            _headHome = _head.localPosition;

            // 이마에 두른 빨간 넥타이 머리띠 + 늘어뜨린 꼬리
            GameObject headband = RoundedBoxPart("Headband", _head, new Vector3(0f, 0.15f, 0f), new Vector3(0.79f, 0.085f, 0.67f), 0.025f, palette.Tie);
            headband.transform.localRotation = Quaternion.Euler(0f, 0f, 7f);
            Part("HeadbandKnot", PrimitiveType.Sphere, _head, new Vector3(-0.37f, 0.11f, 0.14f), new Vector3(0.10f, 0.10f, 0.10f), palette.Tie);
            GameObject bandTail = Part("HeadbandTail", PrimitiveType.Cube, _head, new Vector3(-0.40f, -0.02f, 0.13f), new Vector3(0.08f, 0.22f, 0.03f), palette.Tie);
            bandTail.transform.localRotation = Quaternion.Euler(0f, 15f, -10f);

            // 큰 사시 눈알 + 반쯤 감긴 눈꺼풀
            Part("EyeL", PrimitiveType.Sphere, _head, new Vector3(-0.17f, 0.03f, 0.30f), new Vector3(0.20f, 0.21f, 0.12f), Color.white);
            Part("EyeR", PrimitiveType.Sphere, _head, new Vector3(0.17f, 0.03f, 0.30f), new Vector3(0.20f, 0.21f, 0.12f), Color.white);
            Part("EyelidL", PrimitiveType.Sphere, _head, new Vector3(-0.17f, 0.08f, 0.31f), new Vector3(0.21f, 0.12f, 0.12f), palette.Skin);
            Part("EyelidR", PrimitiveType.Sphere, _head, new Vector3(0.17f, 0.08f, 0.31f), new Vector3(0.21f, 0.12f, 0.12f), palette.Skin);
            Part("PupilL", PrimitiveType.Sphere, _head, new Vector3(-0.21f, 0.01f, 0.35f), new Vector3(0.055f, 0.055f, 0.04f), new Color(0.08f, 0.08f, 0.10f));
            Part("PupilR", PrimitiveType.Sphere, _head, new Vector3(0.20f, 0.05f, 0.35f), new Vector3(0.055f, 0.055f, 0.04f), new Color(0.08f, 0.08f, 0.10f));

            // 취한 홍조 + 헤벌레 입 + 분홍 혀 + 침
            Part("CheekL", PrimitiveType.Sphere, _head, new Vector3(-0.24f, -0.09f, 0.29f), new Vector3(0.22f, 0.14f, 0.09f), new Color(0.95f, 0.42f, 0.42f));
            Part("CheekR", PrimitiveType.Sphere, _head, new Vector3(0.24f, -0.09f, 0.29f), new Vector3(0.22f, 0.14f, 0.09f), new Color(0.95f, 0.42f, 0.42f));
            Part("Mouth", PrimitiveType.Sphere, _head, new Vector3(0f, -0.14f, 0.30f), new Vector3(0.22f, 0.11f, 0.07f), new Color(0.22f, 0.07f, 0.08f));
            GameObject tongue = Part("Tongue", PrimitiveType.Sphere, _head, new Vector3(0.05f, -0.18f, 0.33f), new Vector3(0.07f, 0.09f, 0.05f), new Color(0.96f, 0.48f, 0.58f));
            tongue.transform.localRotation = Quaternion.Euler(22f, 0f, -15f);
            Part("Drool", PrimitiveType.Capsule, _head, new Vector3(0.06f, -0.24f, 0.34f), new Vector3(0.03f, 0.05f, 0.03f), new Color(0.75f, 0.90f, 0.98f));

            // 비뚤어진 빨간 넥타이
            GameObject tie = Part("Tie", PrimitiveType.Cube, _pivot, new Vector3(0.03f, 0.20f, 0.25f), new Vector3(0.09f, 0.26f, 0.04f), palette.Tie);
            tie.transform.localRotation = Quaternion.Euler(0f, 0f, 16f);
            _tie = tie.transform;
            Part("TieKnot", PrimitiveType.Cube, _pivot, new Vector3(0.01f, 0.34f, 0.25f), new Vector3(0.10f, 0.07f, 0.06f), palette.Tie);

            BuildRagdoll();

            // Meshy Humanoid FBX가 Resources/Characters/에 있으면 프리미티브 대신 입힌다.
            HumanoidSkinFollower.TryAttach(
                this,
                skinKind,
                _pivot,
                _head,
                _armLeft,
                _elbowLeft,
                _armRight,
                _elbowRight,
                _legLeft,
                _kneeLeft,
                _legRight,
                _kneeRight);
        }

        private void BuildRagdoll()
        {
            _zeroFrictionMat = new PhysicsMaterial("ActiveRagdollLimb")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounciness = 0.05f
            };
            _fallFrictionMat = new PhysicsMaterial("ActiveRagdollFallen")
            {
                dynamicFriction = 0.75f,
                staticFriction = 0.75f,
                frictionCombine = PhysicsMaterialCombine.Average,
                bounciness = 0.05f
            };
            PhysicsMaterial zeroFriction = _zeroFrictionMat;

            _pelvisBody = AddRagdollCapsule(_pivot.gameObject, new Vector3(0f, 0.14f, 0f), 0.23f, 0.56f, 1, 18f, zeroFriction);
            Rigidbody headRb = AddRagdollSphere(_head.gameObject, Vector3.zero, 0.30f, 5f, zeroFriction);
            _headJoint = AttachJoint(_head.gameObject, _pelvisBody, Vector3.right, Vector3.forward, -40f, 40f, 38f, 35f, 320f, 16f);

            Rigidbody armLRb = AddRagdollCapsule(_armLeft.gameObject, new Vector3(0f, -0.09f, 0f), 0.07f, 0.20f, 1, 2.5f, zeroFriction);
            _armLJoint = AttachJoint(_armLeft.gameObject, _pelvisBody, Vector3.right, Vector3.forward, -110f, 75f, 25f, 75f, 520f, 22f);
            AddRagdollCapsule(_elbowLeft.gameObject, new Vector3(0f, -0.08f, 0f), 0.065f, 0.18f, 1, 1.8f, zeroFriction);
            _elbowLJoint = AttachJoint(_elbowLeft.gameObject, armLRb, Vector3.right, Vector3.forward, -120f, 5f, 10f, 8f, 620f, 22f);

            Rigidbody armRRb = AddRagdollCapsule(_armRight.gameObject, new Vector3(0f, -0.09f, 0f), 0.07f, 0.20f, 1, 2.5f, zeroFriction);
            _armRJoint = AttachJoint(_armRight.gameObject, _pelvisBody, Vector3.right, Vector3.forward, -110f, 75f, 25f, 75f, 520f, 22f);
            AddRagdollCapsule(_elbowRight.gameObject, new Vector3(0f, -0.08f, 0f), 0.065f, 0.18f, 1, 1.8f, zeroFriction);
            _elbowRJoint = AttachJoint(_elbowRight.gameObject, armRRb, Vector3.right, Vector3.forward, -120f, 5f, 10f, 8f, 620f, 22f);

            Rigidbody legLRb = AddRagdollCapsule(_legLeft.gameObject, new Vector3(0f, -0.115f, 0f), 0.09f, 0.34f, 1, 4.5f, zeroFriction);
            _legLJoint = AttachJoint(_legLeft.gameObject, _pelvisBody, Vector3.right, Vector3.forward, -85f, 65f, 15f, 25f, 950f, 35f);
            AddRagdollCapsule(_kneeLeft.gameObject, new Vector3(0f, -0.115f, 0f), 0.085f, 0.32f, 1, 3.0f, zeroFriction);
            _kneeLJoint = AttachJoint(_kneeLeft.gameObject, legLRb, Vector3.right, Vector3.forward, -5f, 120f, 5f, 5f, 800f, 28f);

            Rigidbody legRRb = AddRagdollCapsule(_legRight.gameObject, new Vector3(0f, -0.115f, 0f), 0.09f, 0.34f, 1, 4.5f, zeroFriction);
            _legRJoint = AttachJoint(_legRight.gameObject, _pelvisBody, Vector3.right, Vector3.forward, -85f, 65f, 15f, 25f, 950f, 35f);
            AddRagdollCapsule(_kneeRight.gameObject, new Vector3(0f, -0.115f, 0f), 0.085f, 0.32f, 1, 3.0f, zeroFriction);
            _kneeRJoint = AttachJoint(_kneeRight.gameObject, legRRb, Vector3.right, Vector3.forward, -5f, 120f, 5f, 5f, 800f, 28f);

            // 자기 신체 부위끼리 겹쳐서 튀지 않도록 내부 충돌 전부 무시
            for (int i = 0; i < _ragdollColliders.Count; i++)
            {
                for (int j = i + 1; j < _ragdollColliders.Count; j++)
                {
                    Physics.IgnoreCollision(_ragdollColliders[i], _ragdollColliders[j], true);
                }
            }

            CacheBoneRig();
            SetRagdollState(false);
        }

        /// <summary>로컬 FK로 자세를 세울 수 있게 뼈대 사슬과 시작 오프셋을 기록한다.</summary>
        private void CacheBoneRig()
        {
            _boneTransforms[BonePelvis] = _pivot;
            _boneTransforms[BoneHead] = _head;
            _boneTransforms[BoneArmL] = _armLeft;
            _boneTransforms[BoneElbowL] = _elbowLeft;
            _boneTransforms[BoneArmR] = _armRight;
            _boneTransforms[BoneElbowR] = _elbowRight;
            _boneTransforms[BoneLegL] = _legLeft;
            _boneTransforms[BoneKneeL] = _kneeLeft;
            _boneTransforms[BoneLegR] = _legRight;
            _boneTransforms[BoneKneeR] = _kneeRight;

            _boneBodies[BonePelvis] = _pelvisBody;
            for (int i = 0; i < BoneCount; i++)
            {
                if (_boneTransforms[i] == null) continue;
                _boneRestOffsets[i] = _boneTransforms[i].localPosition;
                if (i != BonePelvis) _boneBodies[i] = _boneTransforms[i].GetComponent<Rigidbody>();
            }
        }

        /// <summary>뼈대 로컬 회전만으로 골반 위치·회전에 맞춰 몸 전체를 세운다(물리 없이 자세 고정).</summary>
        private void PoseFromLocals(Vector3 rootPosition, Quaternion rootRotation, Quaternion[] locals)
        {
            if (locals == null) return;

            _posePositions[BonePelvis] = rootPosition;
            _poseRotations[BonePelvis] = rootRotation;
            for (int i = 1; i < BoneCount; i++)
            {
                int parent = BoneParents[i];
                _posePositions[i] = _posePositions[parent] + _poseRotations[parent] * _boneRestOffsets[i];
                _poseRotations[i] = _poseRotations[parent] * locals[i];
            }

            for (int i = 0; i < BoneCount; i++)
            {
                Rigidbody body = _boneBodies[i];
                if (body == null) continue;
                body.position = _posePositions[i];
                body.rotation = _poseRotations[i];
            }
        }

        private Rigidbody AddRagdollCapsule(GameObject host, Vector3 center, float radius, float height, int direction, float mass, PhysicsMaterial mat)
        {
            CapsuleCollider col = host.AddComponent<CapsuleCollider>();
            col.center = center;
            col.radius = radius;
            col.height = height;
            col.direction = direction;
            col.sharedMaterial = mat;
            _ragdollColliders.Add(col);
            return AddRagdollBody(host, mass);
        }

        private Rigidbody AddRagdollSphere(GameObject host, Vector3 center, float radius, float mass, PhysicsMaterial mat)
        {
            SphereCollider col = host.AddComponent<SphereCollider>();
            col.center = center;
            col.radius = radius;
            col.sharedMaterial = mat;
            _ragdollColliders.Add(col);
            return AddRagdollBody(host, mass);
        }

        private Rigidbody AddRagdollBody(GameObject host, float mass)
        {
            Rigidbody rb = host.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.55f;
            rb.angularDamping = 0.75f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            _ragdollBodies.Add(rb);
            return rb;
        }

        private ConfigurableJoint AttachJoint(GameObject host, Rigidbody connectedBody, Vector3 axis, Vector3 swingAxis, float lowTwist, float highTwist, float swing1, float swing2, float spring, float damper)
        {
            ConfigurableJoint joint = host.AddComponent<ConfigurableJoint>();
            joint.connectedBody = connectedBody;
            joint.axis = axis;
            joint.secondaryAxis = swingAxis;
            joint.xMotion = ConfigurableJointMotion.Locked;
            joint.yMotion = ConfigurableJointMotion.Locked;
            joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = ConfigurableJointMotion.Limited;
            joint.angularYMotion = ConfigurableJointMotion.Limited;
            joint.angularZMotion = ConfigurableJointMotion.Limited;
            joint.lowAngularXLimit = new SoftJointLimit { limit = lowTwist };
            joint.highAngularXLimit = new SoftJointLimit { limit = highTwist };
            joint.angularYLimit = new SoftJointLimit { limit = swing1 };
            joint.angularZLimit = new SoftJointLimit { limit = swing2 };
            joint.rotationDriveMode = RotationDriveMode.Slerp;
            joint.slerpDrive = new JointDrive
            {
                positionSpring = spring,
                positionDamper = damper,
                maximumForce = float.MaxValue
            };
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.projectionDistance = 0.05f;
            joint.projectionAngle = 10f;
            joint.enableCollision = false;

            _limbJoints.Add(joint);
            _limbBaseSprings.Add(spring);
            return joint;
        }

        public void EnableActiveRagdollMode()
        {
            if (_activeRagdollMode) return;
            _activeRagdollMode = true;
            _networkReplayMode = false;
            SetRagdollState(true);
        }

        public void EnableNetworkReplayMode()
        {
            _activeRagdollMode = false;
            _networkReplayMode = true;
            SetRagdollState(false);
        }

        // ─────────────────────────────────────────────────────────────────────
        // 접촉 판정용 실제 뼈 위치
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>발(신발) 중심의 월드 좌표.</summary>
        private static Vector3 FootPoint(Transform knee)
        {
            return knee != null ? knee.TransformPoint(FootLocalOffset) : Vector3.zero;
        }

        /// <summary>
        /// 와사바리 정강이: 무릎에서 발까지의 실제 월드 두 점과 발이 움직인 속도.
        /// 모션과 판정이 같은 다리를 보게 하려고 화면에 보이는 뼈 위치를 그대로 돌려준다.
        /// </summary>
        public bool TryGetSweepSegment(out Vector3 knee, out Vector3 foot, out Vector3 velocity)
        {
            knee = _kneeRight != null ? _kneeRight.position : transform.position;
            foot = FootPoint(_kneeRight);
            velocity = _footTrailVelocity;
            return _kneeRight != null;
        }

        /// <summary>직전에 잡아 둔 발 위치. 발이 한 프레임에 지나간 자리까지 접촉으로 본다.</summary>
        public Vector3 SweepFootPrevious => _footTrailPrev;

        /// <summary>발차기 발 위치와 속도. 발이 가장 멀리 뻗는 순간의 실제 좌표다.</summary>
        public bool TryGetKickFoot(out Vector3 foot, out Vector3 velocity)
        {
            foot = FootPoint(_kneeRight);
            velocity = _footTrailVelocity;
            return _kneeRight != null;
        }

        /// <summary>몸의 세로 축 — 가장 낮은 발(발바닥)과 머리. 접촉 높이를 잴 때 쓴다.</summary>
        public void GetBodyAxis(out Vector3 bottom, out Vector3 top)
        {
            if (_ragdollActive || _activeRagdollMode || _networkReplayMode || CarriedHold)
            {
                Vector3 left = FootPoint(_kneeLeft);
                Vector3 right = FootPoint(_kneeRight);
                bottom = left.y <= right.y ? left : right;
                top = _head != null ? _head.position : bottom + Vector3.up * 1.4f;
                return;
            }

            bottom = transform.position;
            top = transform.position + Vector3.up * 1.5f;
        }

        /// <summary>맞은 지점과 가장 가까운 뼈(관절)에 그대로 힘을 준다 — 걸린 다리·맞은 어깨가 실제로 반응한다.</summary>
        public void ApplyImpulseAt(Vector3 worldPoint, Vector3 impulse)
        {
            if (impulse.sqrMagnitude < 0.000001f) return;
            if (_pelvisBody == null) return;

            if (!_ragdollActive && !_activeRagdollMode)
            {
                _pelvisBody.AddForce(impulse, ForceMode.Impulse);
                return;
            }

            Rigidbody nearest = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < _ragdollBodies.Count; i++)
            {
                Rigidbody body = _ragdollBodies[i];
                if (body == null || body.isKinematic) continue;
                float distance = (body.worldCenterOfMass - worldPoint).sqrMagnitude;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                nearest = body;
            }

            if (nearest == null)
            {
                _pelvisBody.AddForce(impulse, ForceMode.Impulse);
                return;
            }

            nearest.AddForceAtPosition(impulse, worldPoint, ForceMode.Impulse);
        }

        /// <summary>업기·놓기 전환에서 서로 몸이 밀어내지 않게 콜라이더 짝을 무시하거나 되돌린다.</summary>
        public void IgnoreCollisionsWith(CharacterVisual other, bool ignore)
        {
            if (other == null || ReferenceEquals(other, this)) return;

            for (int i = _ignoredPairs.Count - 1; i >= 0; i--)
            {
                IgnoredPair pair = _ignoredPairs[i];
                if (!ReferenceEquals(pair.Other, other)) continue;

                if (pair.A != null && pair.B != null) Physics.IgnoreCollision(pair.A, pair.B, false);
                _ignoredPairs.RemoveAt(i);
            }

            if (!ignore) return;

            for (int i = 0; i < _ragdollColliders.Count; i++)
            {
                Collider a = _ragdollColliders[i];
                if (a == null) continue;
                for (int j = 0; j < other._ragdollColliders.Count; j++)
                {
                    Collider b = other._ragdollColliders[j];
                    if (b == null) continue;
                    Physics.IgnoreCollision(a, b, true);
                    _ignoredPairs.Add(new IgnoredPair { Other = other, A = a, B = b });
                }
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // 업혀 있는 동안 — 물리를 멈추고 운반자에게 단단히 붙인다
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>업히기 시작. 콜라이더를 끄고 뼈대를 시작 자리로 돌려 물리를 멈춘다(겹침·부들거림 없음).</summary>
        public void BeginCarriedHold()
        {
            if (CarriedHold) return;

            _carryHoldPrevRagdoll = _ragdollActive;
            CarriedHold = true;
            _carryHasAnchor = false;
            _carryRootSet = false;
            _carrySmoothPos = _pelvisBody != null ? _pelvisBody.position : transform.position;

            SetRagdollState(false);
            for (int i = 0; i < BoneCount; i++)
            {
                if (_boneTransforms[i] == null) continue;
                _boneTransforms[i].localPosition = _boneRestOffsets[i];
            }
        }

        /// <summary>운반자가 부르는 목표 골반 위치를 부드럽게 따라간다(급회전에도 살짝 처지는 느낌).</summary>
        public Vector3 SmoothCarryAnchor(Vector3 anchor, float stiffness)
        {
            float dt = Mathf.Max(0.0001f, Time.deltaTime);
            if (!_carryHasAnchor)
            {
                _carrySmoothPos = anchor;
                _carryHasAnchor = true;
            }
            else
            {
                _carrySmoothPos = Vector3.Lerp(_carrySmoothPos, anchor, 1f - Mathf.Exp(-Mathf.Max(1f, stiffness) * dt));
            }

            _carryRootPos = _carrySmoothPos;
            _carryRootSet = true;
            return _carrySmoothPos;
        }

        /// <summary>업힌 몸의 골반을 운반자가 준 자리에 둔다.</summary>
        public void MoveRagdollRoot(Vector3 pivotPosition, Quaternion pivotRotation)
        {
            _carryRootPos = pivotPosition;
            _carryRootSet = true;
        }

        /// <summary>축 늘어진 업힌 자세 — 어깨에 엎드려 팔·다리가 처진 채로 운반자를 따라간다.</summary>
        public void ApplyCarriedPose(Quaternion bodyRotation)
        {
            if (_boneTransforms[BonePelvis] == null) return;
            if (!_carryRootSet)
            {
                _carryRootPos = _pivot != null ? _pivot.position : transform.position;
                _carryRootSet = true;
            }

            _carryLocals[BonePelvis] = Quaternion.identity;
            _carryLocals[BoneHead] = Quaternion.Euler(26f, 8f, 14f);
            _carryLocals[BoneArmL] = Quaternion.Euler(-58f, 0f, 16f);
            _carryLocals[BoneElbowL] = Quaternion.Euler(-32f, 0f, 0f);
            _carryLocals[BoneArmR] = Quaternion.Euler(-58f, 0f, -16f);
            _carryLocals[BoneElbowR] = Quaternion.Euler(-32f, 0f, 0f);
            _carryLocals[BoneLegL] = Quaternion.Euler(10f, 0f, 8f);
            _carryLocals[BoneKneeL] = Quaternion.Euler(22f, 0f, 0f);
            _carryLocals[BoneLegR] = Quaternion.Euler(6f, 0f, -10f);
            _carryLocals[BoneKneeR] = Quaternion.Euler(30f, 0f, 0f);

            Quaternion rootRotation = bodyRotation * Quaternion.Euler(CarriedPitch, 0f, 0f);
            PoseFromLocals(_carryRootPos, rootRotation, _carryLocals);
        }

        /// <summary>내려놓기·던지기 — 물리를 되살리고 넘겨받은 속도로 이어 간다.</summary>
        public void EndCarriedHold(Vector3 releaseVelocity)
        {
            if (!CarriedHold) return;

            CarriedHold = false;

            // 몸통을 다시 시뮬레이션으로 돌린다. 활성 래그돌은 관절 구동으로 서 있어야 하므로
            // 넘어짐 플래그(IsRagdollActive)는 캐리 전 상태 그대로 둔다.
            if (_activeRagdollMode)
            {
                SetRagdollState(true);
                _ragdollActive = false;
            }
            else
            {
                SetRagdollState(_carryHoldPrevRagdoll);
            }

            for (int i = 0; i < _ragdollBodies.Count; i++)
            {
                Rigidbody body = _ragdollBodies[i];
                if (body == null || body.isKinematic) continue;
                body.linearVelocity = releaseVelocity;
                body.angularVelocity = Vector3.zero;
            }

            _carryHasAnchor = false;
            _carryRootSet = false;
        }

        // ─────────────────────────────────────────────────────────────────────
        // 네트워크 포즈
        // ─────────────────────────────────────────────────────────────────────

        public void CapturePose(out Vector3 pelvisWorldPos, out Quaternion pelvisWorldRot, Quaternion[] limbLocals)
        {
            pelvisWorldPos = _pivot != null ? _pivot.position : transform.position;
            pelvisWorldRot = _pivot != null ? _pivot.rotation : transform.rotation;
            if (limbLocals == null || limbLocals.Length < 9) return;
            limbLocals[0] = _head != null ? _head.localRotation : Quaternion.identity;
            limbLocals[1] = _armLeft != null ? _armLeft.localRotation : Quaternion.identity;
            limbLocals[2] = _elbowLeft != null ? _elbowLeft.localRotation : Quaternion.identity;
            limbLocals[3] = _armRight != null ? _armRight.localRotation : Quaternion.identity;
            limbLocals[4] = _elbowRight != null ? _elbowRight.localRotation : Quaternion.identity;
            limbLocals[5] = _legLeft != null ? _legLeft.localRotation : Quaternion.identity;
            limbLocals[6] = _kneeLeft != null ? _kneeLeft.localRotation : Quaternion.identity;
            limbLocals[7] = _legRight != null ? _legRight.localRotation : Quaternion.identity;
            limbLocals[8] = _kneeRight != null ? _kneeRight.localRotation : Quaternion.identity;
        }

        /// <summary>
        /// 호스트가 보낸 골반·관절 포즈로 클라이언트 화면을 맞춘다.
        /// 골반만 옮기면 팔·다리가 떨어져 보이므로 뼈대 사슬을 따라 위치까지 다시 세운다.
        /// </summary>
        public void ApplyNetworkPose(Vector3 pelvisWorldPos, Quaternion pelvisWorldRot, Quaternion[] limbLocals, float blend)
        {
            if (_pivot == null || limbLocals == null || limbLocals.Length < 9) return;

            Vector3 position = Vector3.Lerp(_pivot.position, pelvisWorldPos, blend);
            Quaternion rotation = Quaternion.Slerp(_pivot.rotation, pelvisWorldRot, blend);

            _replayLocals[BonePelvis] = Quaternion.identity;
            for (int i = 0; i < 9; i++)
            {
                int bone = i + 1;
                Transform target = _boneTransforms[bone];
                _replayLocals[bone] = target != null ? Quaternion.Slerp(target.localRotation, limbLocals[i], blend) : limbLocals[i];
            }

            PoseFromLocals(position, rotation, _replayLocals);
        }

        public void SetActiveControl(Vector3 desiredVelocity, Vector3 desiredFacing, float strength, float moveAccel)
        {
            _desiredVelocity = desiredVelocity;
            if (desiredFacing.sqrMagnitude > 0.001f) _desiredFacing = desiredFacing.normalized;
            _activeStrength = Mathf.Clamp01(strength);
            _activeMoveAccel = moveAccel;
        }

        public void AddPelvisImpulse(Vector3 impulse)
        {
            if (_pelvisBody == null) return;
            _pelvisBody.AddForce(impulse, ForceMode.Impulse);
        }

        public void AddPelvisTorque(Vector3 torque)
        {
            if (_pelvisBody == null) return;
            _pelvisBody.AddTorque(torque, ForceMode.VelocityChange);
        }

        /// <summary>골반에 가속도(m/s²)로 힘을 준다 — 질량과 상관없이 세기를 정할 때 쓴다.</summary>
        public void AddPelvisAcceleration(Vector3 acceleration)
        {
            if (_pelvisBody == null) return;
            _pelvisBody.AddForce(acceleration, ForceMode.Acceleration);
        }

        public void Jump(float jumpVelocity)
        {
            if (_pelvisBody == null || !_activeGrounded || _jumpGraceTimer > 0f) return;
            _jumpGraceTimer = 0.28f;
            for (int i = 0; i < _ragdollBodies.Count; i++)
            {
                Vector3 v = _ragdollBodies[i].linearVelocity;
                v.y = jumpVelocity;
                _ragdollBodies[i].linearVelocity = v;
            }
        }

        public void TeleportRagdoll(Vector3 worldPosition)
        {
            if (_pelvisBody == null) return;
            Vector3 delta = worldPosition - _pelvisBody.position;
            for (int i = 0; i < _ragdollBodies.Count; i++)
            {
                _ragdollBodies[i].position += delta;
                _ragdollBodies[i].linearVelocity = Vector3.zero;
                _ragdollBodies[i].angularVelocity = Vector3.zero;
            }
        }

        private void SetRagdollState(bool active)
        {
            _ragdollActive = active;
            for (int i = 0; i < _ragdollColliders.Count; i++) _ragdollColliders[i].enabled = active;
            for (int i = 0; i < _ragdollBodies.Count; i++)
            {
                Rigidbody rb = _ragdollBodies[i];
                if (rb == null) continue;
                if (!active && !rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.isKinematic = !active;
            }
        }

        public void EnableRagdoll(Vector3 inheritVelocity, Vector3 tumbleTorque)
        {
            if (_ragdollBodies.Count == 0) return;

            SetRagdollState(true);
            for (int i = 0; i < _ragdollBodies.Count; i++)
            {
                _ragdollBodies[i].linearVelocity = inheritVelocity;
            }

            if (_pelvisBody != null)
            {
                _pelvisBody.AddTorque(tumbleTorque, ForceMode.VelocityChange);
            }
        }

        public void DisableRagdoll(out Vector3 landedWorldPos)
        {
            landedWorldPos = _pivot != null ? _pivot.position : transform.position;
            SetRagdollState(false);

            if (_pivot != null)
            {
                _pivot.localPosition = _pivotHome;
                _pivot.localRotation = Quaternion.Euler(70f, 0f, 0f);
            }
            _smoothedFall = 0.85f;
        }

        public void CrawlPush(Vector3 worldForce)
        {
            if (!_ragdollActive || _pelvisBody == null) return;
            _pelvisBody.AddForce(worldForce, ForceMode.Acceleration);
        }

        private static GameObject RoundedBoxPart(string name, Transform parent, Vector3 localPosition, Vector3 size, float radius, Color color)
        {
            GameObject part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;

            MeshFilter filter = part.AddComponent<MeshFilter>();
            filter.sharedMesh = CreateRoundedBoxMesh(size, radius, 6);

            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = PrototypeMaterials.Get($"char_{ColorUtility.ToHtmlStringRGB(color)}", color);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return part;
        }

        private static Mesh CreateRoundedBoxMesh(Vector3 size, float radius, int segments)
        {
            float r = Mathf.Min(radius, Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * 0.45f);
            Vector3 half = size * 0.5f;
            Vector3 inner = new Vector3(Mathf.Max(0.001f, half.x - r), Mathf.Max(0.001f, half.y - r), Mathf.Max(0.001f, half.z - r));

            int grid = segments + 1;
            int vertsPerFace = grid * grid;
            Vector3[] vertices = new Vector3[vertsPerFace * 6];
            Vector3[] normals = new Vector3[vertsPerFace * 6];
            int[] triangles = new int[segments * segments * 6 * 6];

            Vector3[] faceNormals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            Vector3[] faceTangents = { Vector3.forward, Vector3.back, Vector3.right, Vector3.right, Vector3.left, Vector3.right };
            Vector3[] faceBitangents = { Vector3.up, Vector3.up, Vector3.forward, Vector3.back, Vector3.up, Vector3.up };

            int vOffset = 0;
            int tOffset = 0;

            for (int f = 0; f < 6; f++)
            {
                Vector3 n = faceNormals[f];
                Vector3 uAxis = faceTangents[f];
                Vector3 vAxis = faceBitangents[f];

                for (int y = 0; y < grid; y++)
                {
                    float v = (float)y / segments * 2f - 1f;
                    for (int x = 0; x < grid; x++)
                    {
                        float u = (float)x / segments * 2f - 1f;
                        Vector3 raw = Vector3.Scale(n + uAxis * u + vAxis * v, half);
                        Vector3 clamped = new Vector3(
                            Mathf.Clamp(raw.x, -inner.x, inner.x),
                            Mathf.Clamp(raw.y, -inner.y, inner.y),
                            Mathf.Clamp(raw.z, -inner.z, inner.z));

                        Vector3 dir = raw - clamped;
                        Vector3 normal = dir.sqrMagnitude > 0.000001f ? dir.normalized : n;

                        int idx = vOffset + y * grid + x;
                        vertices[idx] = clamped + normal * r;
                        normals[idx] = normal;
                    }
                }

                for (int y = 0; y < segments; y++)
                {
                    for (int x = 0; x < segments; x++)
                    {
                        int a = vOffset + y * grid + x;
                        int b = a + 1;
                        int c = a + grid;
                        int d = c + 1;

                        triangles[tOffset++] = a;
                        triangles[tOffset++] = c;
                        triangles[tOffset++] = b;
                        triangles[tOffset++] = b;
                        triangles[tOffset++] = c;
                        triangles[tOffset++] = d;
                    }
                }

                vOffset += vertsPerFace;
            }

            Mesh mesh = new Mesh { name = "RoundedBox" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Transform LimbPivot(string name, Transform parent, Vector3 localPosition)
        {
            Transform pivot = new GameObject(name).transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = localPosition;
            return pivot;
        }

        private static GameObject Part(string name, PrimitiveType type, Transform parent, Vector3 localPosition, Vector3 localScale, Color color)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;

            Collider collider = part.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }

            Renderer renderer = part.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = PrototypeMaterials.Get($"char_{ColorUtility.ToHtmlStringRGB(color)}", color);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            return part;
        }

        /// <summary>발 위치를 기록해 두면 판정 순간에 "어느 방향으로 얼마나 빠르게 지나갔는지"를 쓸 수 있다.</summary>
        private void SampleFootTrail()
        {
            Vector3 foot = FootPoint(_kneeRight);
            if (_footTrailValid)
            {
                float dt = Mathf.Max(0.0001f, Time.deltaTime);
                _footTrailVelocity = (foot - _footTrailPrev) / dt;
            }

            _footTrailPrev = foot;
            _footTrailValid = true;
        }

        private void FixedUpdate()
        {
            // 업혀 있는 동안에는 물리를 멈춰 두고 운반자가 부르는 자세만 쓴다.
            if (!_activeRagdollMode || _pelvisBody == null || CarriedHold) return;

            float dt = Time.fixedDeltaTime;
            _time += dt;
            SampleFootTrail();
            if (_jumpGraceTimer > 0f) _jumpGraceTimer -= dt;
            _smoothedBalance = Mathf.Lerp(_smoothedBalance, Mathf.Clamp(Balance, -1f, 1f), 1f - Mathf.Exp(-8f * dt));

            float loco = Mathf.Clamp01(Locomotion);
            float sprint = Mathf.Clamp01(SprintAmount);
            // 숨이 차면 숨소리 없이도 보이게 — 어깨와 고개가 빨라진 박자로 들썩이고 팔이 더 흔들린다.
            float fatigue = Mathf.Clamp01(SprintFatigue);
            _pantCycle += dt * Mathf.Lerp(2.1f, 5.6f, fatigue);
            float pantHeave = Mathf.Sin(_pantCycle) * fatigue;
            float pantNod = Mathf.Sin(_pantCycle * 2f) * fatigue;
            float horizSpeed = new Vector3(_pelvisBody.linearVelocity.x, 0f, _pelvisBody.linearVelocity.z).magnitude;
            // 술 취한 엇박자 보폭: 일정한 행진이 아니라 Perlin 노이즈로 보폭 리듬이 들쭉날쭉하다.
            float drunkGaitJitter = Mathf.Lerp(0.72f, 1.35f, Mathf.PerlinNoise(_time * 2.4f + _wobbleSeed, 3.7f));
            float cycleRate = loco > 0.05f ? Mathf.Max(4.4f, horizSpeed * 2.2f) * drunkGaitJitter * Mathf.Lerp(1f, 1.06f, sprint) : 0f;
            _walkCycle += cycleRate * dt;

            // 1) 관절 스프링 강도 및 바닥 마찰력 조절 — 넘어지면 마찰력을 켜서 미끄러지지 않게 한다.
            bool fallen = _activeStrength <= 0.01f;
            if (fallen != _usingFallFriction)
            {
                _usingFallFriction = fallen;
                PhysicsMaterial mat = fallen ? _fallFrictionMat : _zeroFrictionMat;
                for (int i = 0; i < _ragdollColliders.Count; i++) _ragdollColliders[i].sharedMaterial = mat;
                for (int i = 0; i < _ragdollBodies.Count; i++) _ragdollBodies[i].linearDamping = fallen ? 2.2f : 0.55f;
            }

            float jointScale = fallen ? 0.02f : Mathf.Lerp(0.38f, 0.92f, _activeStrength);
            for (int i = 0; i < _limbJoints.Count; i++)
            {
                JointDrive drive = _limbJoints[i].slerpDrive;
                drive.positionSpring = _limbBaseSprings[i] * jointScale;
                _limbJoints[i].slerpDrive = drive;
            }

            // 2) 목표 자세 계산 후 각 ConfigurableJoint에 타겟 회전 전달
            float standing = (1f - loco) * _activeStrength;
            float urgency = Mathf.Clamp01(IdleUrgency) * standing;
            float walkWobble = Mathf.PerlinNoise(_time * 2.6f + _wobbleSeed, 5.1f) * 2f - 1f;
            // 주기적으로 터지는 술취한 변주(팔 번쩍 휘청, 엇박자 헛발질, 고개 젖힘)
            float panicWave = Mathf.Clamp01((Mathf.Sin(_time * 1.45f + _wobbleSeed) - 0.35f) * 1.8f);
            float hopStumble = Mathf.Clamp01((Mathf.PerlinNoise(_time * 3.1f + _wobbleSeed, 9.4f) - 0.52f) * 3.2f) * loco;

            float swing = Mathf.Sin(_walkCycle) * (82f + walkWobble * 20f) * loco * Mathf.Lerp(1f, 1.55f, sprint);
            float shuffle = (Mathf.PerlinNoise(_time * 4.5f + _wobbleSeed, 1.9f) * 2f - 1f) * 26f * (0.25f + urgency + loco * 0.3f);
            // 질주 중에는 좌우로 더 크게 쏠리며 휘청인다(직진보다 옆으로 튀는 맛).
            float sprintWobble = (Mathf.PerlinNoise(_time * 2.8f + _wobbleSeed, 6.6f) * 2f - 1f) * 46f * sprint * loco;
            float armFlail = (Mathf.PerlinNoise(2.3f, _time * 5.8f + _wobbleSeed) * 2f - 1f) * (28f + urgency * 40f + panicWave * 28f) * (standing + loco * 0.8f) * (1f + fatigue * 0.55f);
            float panicLift = (Mathf.Abs(_smoothedBalance) * 28f + urgency * 34f + panicWave * 26f * loco) * _activeStrength;

            // 발차기 — 무릎을 들어올린 뒤(elapsed 30%) 발을 뻗고(50% 부근) 다시 거둔다.
            float kickAmount = Mathf.Clamp01(KickBlend);
            float kickT = Mathf.Clamp01(KickPhase);
            float kickWindup = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(kickT / 0.30f));
            float kickSnap = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((kickT - 0.30f) / 0.18f));
            float kickRecover = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((kickT - 0.58f) / 0.42f));
            float kickLift = kickWindup * (1f - kickSnap) * kickAmount;
            float kickExtend = kickSnap * (1f - kickRecover * 0.9f) * kickAmount;
            float kickBack = kickRecover * kickAmount;

            // 와사바리(목감싸 다리걸기)와 업기 자세 — 기존 걷기/휘청 타깃에 블렌드만 더한다.
            // 한 동작을 세 단계로 나눈다: ① 목 감싸기(0~0.33) ② 다리 걸기(0.33~0.67) ③ 끌어내리기(0.67~1).
            float wasa = Mathf.Clamp01(WasaBariBlend);
            float wasaPhase = Mathf.Clamp01(WasaBariPhase);
            float wasaReach = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(wasaPhase / 0.24f));
            float wasaClinch = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((wasaPhase - 0.10f) / 0.20f));
            float wasaHook = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((wasaPhase - 0.28f) / 0.22f));
            float wasaPull = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((wasaPhase - 0.58f) / 0.26f));
            float carry = Mathf.Clamp01(CarryBlend);

            // 딛는 발(뒤로 가는 다리)은 펴고, 앞으로 내딛는 발은 무릎을 굽혀 들어 올린다(가끔 엇박자 헛발질).
            Quaternion targetLegL = Quaternion.Euler(swing + shuffle + sprintWobble * 0.35f - hopStumble * 24f, 0f, 7f + urgency * 6f + walkWobble * 10f * loco);
            Quaternion targetLegR = Quaternion.Euler(-swing - shuffle + hopStumble * 16f - sprintWobble * 0.35f, 0f, -7f - urgency * 6f + walkWobble * 10f * loco);
            Quaternion targetKneeL = Quaternion.Euler(Mathf.Clamp01(-Mathf.Sin(_walkCycle + 0.5f)) * (88f + 26f * sprint) * loco + hopStumble * 28f, 0f, 0f);
            Quaternion targetKneeR = Quaternion.Euler(Mathf.Clamp01(Mathf.Sin(_walkCycle + 0.5f)) * (88f + 26f * sprint) * loco, 0f, 0f);

            // 왼팔은 자연스럽게 팔꿈치를 굽혀 흔들고, 오른팔은 소주병을 앞으로 쥐고 비틀거린다.
            float pushUpReach = IsGettingUp ? -65f : 0f;
            // 팔을 옆으로 쭉 벌리지 않고 몸 옆으로 내린 채 팔꿈치를 굽혀 앞뒤로 흔든다.
            float sprintArmSweep = sprint * loco;
            Quaternion targetArmL = Quaternion.Euler(-swing * 1.15f + armFlail - panicWave * 34f * loco + pushUpReach + sprintArmSweep * 12f + pantHeave * 7f, 0f, 10f + _smoothedBalance * 18f + panicLift * 0.45f + loco * 6f - sprintArmSweep * 4f + pantHeave * 10f);
            Quaternion targetArmR = Quaternion.Euler(swing * 0.70f - armFlail * 0.75f - 30f - panicWave * 18f * loco + pushUpReach + sprintArmSweep * 10f + pantHeave * 7f, 0f, -10f + _smoothedBalance * 16f - panicLift * 0.45f - loco * 6f + sprintArmSweep * 4f - pantHeave * 10f);
            Quaternion targetElbowL = Quaternion.Euler(-48f - Mathf.Clamp01(Mathf.Cos(_walkCycle)) * (42f + 26f * sprint) * loco - sprint * 28f - panicWave * 16f, 0f, 0f);
            Quaternion targetElbowR = Quaternion.Euler(-58f - Mathf.Clamp01(-Mathf.Cos(_walkCycle)) * (32f + 26f * sprint) * loco - sprint * 24f, 0f, 0f);

            float sprintDrunkSway = (Mathf.PerlinNoise(_time * 2.9f + _wobbleSeed, 8.13f) * 2f - 1f) * 0.34f * sprint * loco;
            float sprintDrunkTwist = (Mathf.PerlinNoise(_time * 2.5f + _wobbleSeed, 2.77f) * 2f - 1f) * 24f * sprint * loco;

            float headRoll = Mathf.Sin(_time * 2.3f) * (11f + urgency * 14f + loco * 12f) + _smoothedBalance * 22f + pantNod * 5f + sprintDrunkSway * 38f;
            float headPitch = ThrowUp ? 32f : Mathf.Sin(_time * 2.9f) * (9f + urgency * 10f + loco * 11f) - panicWave * 18f * loco + sprintArmSweep * 9f + pantNod * 8f;
            Quaternion targetHead = Quaternion.Euler(headPitch, Mathf.Sin(_time * 1.8f) * (12f + urgency * 12f + loco * 10f), headRoll);

            if (kickAmount > 0.001f)
            {
                // 차는 오른다리: 무릎 들어올리기 → 발 뻗기 → 거두기. 모션이 곧 판정 거리다.
                targetLegR *= Quaternion.Euler(-56f * kickLift - 74f * kickExtend + 16f * kickBack, -10f * (kickLift + kickExtend), -12f * (kickLift + kickExtend));
                targetKneeR *= Quaternion.Euler(94f * kickLift + 6f * kickExtend + 30f * kickBack, 0f, 0f);
                // 상체 반동 — 들 때 젖히고 뻗을 때 반대로 틀며, 왼팔은 뒤로 날린다.
                targetArmL *= Quaternion.Euler(30f * kickExtend - 12f * kickLift, 0f, 0f);
                targetArmR *= Quaternion.Euler(-22f * kickExtend, 0f, 0f);
                targetHead *= Quaternion.Euler(-10f * kickExtend + 6f * kickLift, -12f * kickExtend, 0f);
            }

            if (wasa > 0.001f || carry > 0.001f)
            {
                // ① 상체를 상대 쪽으로 숙이며 오른팔을 앞·위로 크게 뻗어 상대 목을 감싼다. 팔꿈치는 목을 감을 수 있게 굽힌다.
                targetArmR *= Quaternion.Euler(-112f * wasaReach * wasa, 0f, (32f * wasaReach - 18f * wasaPull) * wasa);
                targetElbowR *= Quaternion.Euler(-70f * wasaClinch * wasa, 0f, 0f);
                // 왼팔은 상대 어께·옷깃으로 뻗어 잡아 고정한다.
                targetArmL *= Quaternion.Euler(-92f * wasaClinch * wasa, 0f, -32f * wasaClinch * wasa);
                targetElbowL *= Quaternion.Euler(-64f * wasaClinch * wasa, 0f, 0f);
                // ② 골반을 틀면서 오른다리를 상대 다리 뒤로 걸어 넣는다(허벅지를 앞·옆으로, 무릎은 살짝 굽혀 발목 높이로).
                targetLegR *= Quaternion.Euler(-50f * wasaHook * wasa, -22f * wasaHook * wasa, -50f * wasaHook * wasa);
                targetKneeR *= Quaternion.Euler(34f * wasaHook * wasa, 0f, 0f);
                // ③ 걸어 넣은 다리를 뒤로 끌어와 상대 발목을 걷어낸다(발이 지나간 자리가 접촉 판정이 된다).
                targetLegR *= Quaternion.Euler(18f * wasaPull * wasa, 26f * wasaPull * wasa, 14f * wasaPull * wasa);
                // ③ 상체를 아래로 숙이고 두 팔로 목을 감아 당긴다.
                targetHead *= Quaternion.Euler(24f * wasaClinch * wasa + 22f * wasaPull * wasa, 0f, 0f);
                targetArmR *= Quaternion.Euler(28f * wasaPull * wasa, 0f, 0f);
                targetArmL *= Quaternion.Euler(26f * wasaPull * wasa, 0f, 0f);

                // 업힌 사람을 어께 뒤로 받치는 두 팔 — 팔꿈치를 굽혀 허벅지를 감싼다.
                targetArmR *= Quaternion.Euler(54f * carry, 0f, -16f * carry);
                targetElbowR *= Quaternion.Euler(46f * carry, 0f, 0f);
                targetArmL *= Quaternion.Euler(54f * carry, 0f, 16f * carry);
                targetElbowL *= Quaternion.Euler(46f * carry, 0f, 0f);
            }

            _legLJoint.targetRotation = Quaternion.Inverse(targetLegL);
            _legRJoint.targetRotation = Quaternion.Inverse(targetLegR);
            _kneeLJoint.targetRotation = Quaternion.Inverse(targetKneeL);
            _kneeRJoint.targetRotation = Quaternion.Inverse(targetKneeR);
            _armLJoint.targetRotation = Quaternion.Inverse(targetArmL);
            _armRJoint.targetRotation = Quaternion.Inverse(targetArmR);
            _elbowLJoint.targetRotation = Quaternion.Inverse(targetElbowL);
            _elbowRJoint.targetRotation = Quaternion.Inverse(targetElbowR);
            _headJoint.targetRotation = Quaternion.Inverse(targetHead);

            // 3) 지면 높이 측정 (자기 콜라이더 제외)
            float groundY = _pelvisBody.position.y - 0.70f;
            _activeGrounded = false;
            RaycastHit[] hits = Physics.RaycastAll(_pelvisBody.position + Vector3.up * 0.25f, Vector3.down, 1.55f, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null || hits[i].collider.transform.IsChildOf(transform)) continue;
                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    groundY = hits[i].point.y;
                    _activeGrounded = true;
                }
            }

            if (_activeStrength <= 0.01f)
            {
                // 넘어진 상태: 물리 관성으로만 굴러가고 조작 이동은 막는다.
                return;
            }

            // 4) 서 있기 호버 스프링(점프 직후 0.28초는 끔) + 수직 세우기 토크 + 시선 회전 토크
            float stancePhase = Mathf.Abs(Mathf.Cos(_walkCycle));
            if (_activeGrounded && _jumpGraceTimer <= 0f)
            {
                float walkStepDip = (stancePhase - 0.5f) * 0.085f * loco;
                float targetPelvisY = groundY + 0.675f - walkStepDip;
                float heightError = targetPelvisY - _pelvisBody.position.y;
                float hoverForce = Mathf.Clamp(heightError * 190f * _activeStrength - _pelvisBody.linearVelocity.y * 20f, -35f, 80f);
                _pelvisBody.AddForce(Vector3.up * hoverForce, ForceMode.Acceleration);
            }

            Vector3 leanSide = Vector3.Cross(Vector3.up, _desiredFacing).normalized;
            float nSide = Mathf.PerlinNoise(_time * 1.9f + _wobbleSeed, 0.31f) * 2f - 1f;
            float nFront = Mathf.PerlinNoise(0.73f, _time * 1.7f + _wobbleSeed) * 2f - 1f;
            float swayAmount = 0.14f + urgency * 0.20f + loco * 0.11f;
            // 왼발/오른발을 번갈아 디딜 때 좌우 체중 이동 + 달릴 때 랜덤 좌우 비틀거림과 상체 앞숙임
            float stepWeightShift = Mathf.Cos(_walkCycle) * 0.22f * loco;
            // 차는 동안은 딛는 발(왼발) 위로 무게가 실린다 — 발차기 반동으로 몸이 뒤로 젖혀진다.
            float kickLean = kickLift + kickExtend;
            Vector3 targetUp = (Vector3.up
                + leanSide * (_smoothedBalance * 0.28f + nSide * swayAmount + stepWeightShift + sprintDrunkSway - 0.10f * kickLean - wasaHook * wasa * 0.12f)
                + _desiredFacing * (nFront * swayAmount * 0.45f - 0.20f * loco + 0.26f * sprint * loco + 0.10f * fatigue * loco - 0.16f * kickLean - wasaClinch * wasa * 0.14f - wasaHook * wasa * 0.10f - wasaPull * wasa * 0.42f + carry * 0.10f)).normalized;

            Vector3 uprightAxis = Vector3.Cross(_pelvisBody.transform.up, targetUp);
            _pelvisBody.AddTorque(uprightAxis * (340f * _activeStrength) - _pelvisBody.angularVelocity * 20f, ForceMode.Acceleration);

            Vector3 currentFwd = Vector3.ProjectOnPlane(_pelvisBody.transform.forward, Vector3.up);
            if (currentFwd.sqrMagnitude > 0.001f)
            {
                float walkTwist = Mathf.Sin(_walkCycle) * 26f * loco + (Mathf.PerlinNoise(_time * 1.5f + _wobbleSeed, 4.2f) * 2f - 1f) * 14f * loco + sprintDrunkTwist;
                float kickTwist = -18f * kickExtend + 8f * kickLift;
                float yawError = Vector3.SignedAngle(currentFwd.normalized, _desiredFacing, Vector3.up) + walkTwist + kickTwist - wasaHook * wasa * 46f - wasaPull * wasa * 30f;
                _pelvisBody.AddTorque(Vector3.up * (yawError * Mathf.Deg2Rad * 95f * _activeStrength + SpinAngle * 0.05f), ForceMode.Acceleration);
            }

            // 5) 발 디딤에 맞춘 추진력: 시원하게 달려나가되 발 박자에 맞춰 탄력이 실린다.
            float stepPushScale = loco > 0.05f ? Mathf.Lerp(0.45f, 1.45f, stancePhase * stancePhase) : 1f;
            Vector3 steppedDesiredVel = _desiredVelocity * stepPushScale;
            Vector3 currentHoriz = new Vector3(_pelvisBody.linearVelocity.x, 0f, _pelvisBody.linearVelocity.z);
            Vector3 velocityDiff = steppedDesiredVel - currentHoriz;
            _pelvisBody.AddForce(velocityDiff * _activeMoveAccel, ForceMode.Acceleration);
        }

        private void Update()
        {
            if (CarriedHold) return;
            if (_activeRagdollMode || _ragdollActive || _networkReplayMode) return;

            float dt = Time.deltaTime;
            _time += dt;
            SampleFootTrail();

            float targetFall = Mathf.Clamp01(FallBlend);
            if (_smoothedFall < 0.05f && targetFall > 0.05f)
            {
                _fallRollSign = Mathf.Abs(Balance) > 0.05f ? Mathf.Sign(Balance) : (Random.value < 0.5f ? -1f : 1f);
                _fallVelocity = 0f;
            }

            _smoothedBalance = Mathf.Lerp(_smoothedBalance, Mathf.Clamp(Balance, -1f, 1f), 1f - Mathf.Exp(-8f * dt));

            // 넘어질 때는 중력 가속(처음엔 천천히 휘청이다가 바닥에 쿵), 일어날 때는 천천히 짚고 일어남
            float prevFall = _smoothedFall;
            if (targetFall > _smoothedFall)
            {
                _fallVelocity += 7.5f * dt;
                _smoothedFall = Mathf.Min(targetFall, _smoothedFall + _fallVelocity * dt);
                if (prevFall < 0.92f && _smoothedFall >= 0.92f) _impactTimer = 0f;
            }
            else
            {
                _fallVelocity = 0f;
                _smoothedFall = Mathf.Lerp(_smoothedFall, targetFall, 1f - Mathf.Exp(-3.4f * dt));
            }
            _impactTimer += dt;
            float impactBounce = _impactTimer < 0.6f ? Mathf.Exp(-_impactTimer * 7f) * Mathf.Sin(_impactTimer * 26f) : 0f;

            float loco = Mathf.Clamp01(Locomotion);
            _walkCycle += loco * dt * 8.5f;

            float standing = (1f - loco) * (1f - _smoothedFall);
            float urgency = Mathf.Clamp01(IdleUrgency) * standing;

            // Perlin 노이즈 기반의 불규칙한 비틀거림 (매번 다른 패턴)
            float nSide = Mathf.PerlinNoise(_time * 1.9f + _wobbleSeed, 0.31f) * 2f - 1f;
            float nFront = Mathf.PerlinNoise(0.73f, _time * 1.7f + _wobbleSeed) * 2f - 1f;
            float idleSideSway = (nSide * 11f + Mathf.Sin(_time * 3.4f + _wobbleSeed) * 3.5f) * (1f + urgency * 1.5f);
            float idleFrontSway = (nFront * 8.5f + Mathf.Cos(_time * 2.9f + _wobbleSeed) * 2.5f) * (1f + urgency * 1.6f) * standing;

            // 넘어질 때 0~0.35 구간에선 무릎이 먼저 꺾여 내려앉고, 이후 바닥으로 쿵 떨어진 뒤 살짝 튕김
            float buckle = Mathf.Sin(Mathf.Clamp01(_smoothedFall / 0.55f) * Mathf.PI);
            float walkBob = Mathf.Abs(Mathf.Sin(_walkCycle)) * 0.045f * loco * (1f - _smoothedFall);
            float fallDrop = Mathf.Lerp(0f, -0.26f, Mathf.Pow(_smoothedFall, 1.35f)) + Mathf.Abs(impactBounce) * 0.045f;
            float getUpDip = IsGettingUp ? -Mathf.Sin(_smoothedFall * Mathf.PI) * 0.08f : 0f;
            _pivot.localPosition = _pivotHome + new Vector3(0f, walkBob + fallDrop + getUpDip, 0f);

            float fallRoll = Mathf.Pow(_smoothedFall, 1.2f) * 28f * _fallRollSign + impactBounce * 8f * _fallRollSign;
            float tilt = _smoothedBalance * 26f + idleSideSway * (1f - _smoothedFall) + fallRoll;
            if (Stun) tilt += Mathf.Sin(_time * 48f) * 6f;

            float walkYawTwist = Mathf.Sin(_walkCycle) * 7f * loco * (1f - _smoothedFall);
            float fallPitch = Mathf.Pow(_smoothedFall, 1.45f) * 86f - impactBounce * 9f + idleFrontSway;
            _pivot.localRotation = Quaternion.Slerp(
                _pivot.localRotation,
                Quaternion.Euler(fallPitch, SpinAngle + walkYawTwist + _smoothedFall * 14f * _fallRollSign, tilt),
                1f - Mathf.Exp(-16f * dt));

            // 걷기·비틀거림·발차기·넘어짐/기상 관절 애니메이션
            float swing = Mathf.Sin(_walkCycle) * 36f * loco;
            float shuffle = (Mathf.PerlinNoise(_time * 4.5f + _wobbleSeed, 1.9f) * 2f - 1f) * 18f * (0.25f + urgency);
            float armFlail = (Mathf.PerlinNoise(2.3f, _time * 5.2f + _wobbleSeed) * 2f - 1f) * (14f + urgency * 32f) * standing;
            float panicLift = (Mathf.Abs(_smoothedBalance) * 22f + urgency * 32f) * (1f - _smoothedFall);
            float kickAngle = KickBlend * -82f;

            // 넘어질 땐 좌우 다리가 비대칭으로 꺾여 널브러지고, 일어날 땐 한쪽 무릎을 세움
            float fallLegL = IsGettingUp ? -48f : -12f + buckle * -24f;
            float fallLegR = IsGettingUp ? -22f : -28f + buckle * -18f;
            float legPitchL = Mathf.Lerp(swing + shuffle, fallLegL, _smoothedFall);
            float legPitchR = Mathf.Lerp(Mathf.Lerp(-swing - shuffle, kickAngle, KickBlend), fallLegR, _smoothedFall);
            _legLeft.localRotation = Quaternion.Euler(legPitchL, _smoothedFall * -12f, 3f + urgency * 5f + _smoothedFall * 16f);
            _legRight.localRotation = Quaternion.Euler(legPitchR, _smoothedFall * 18f, -3f - urgency * 5f - _smoothedFall * 22f);

            // 무릎 굽힘: 넘어지는 초반(buckle)에 무릎이 크게 꺾였다가 바닥에선 비대칭으로 풀림
            float kneeBendL = Mathf.Clamp01(Mathf.Sin(_walkCycle + 0.8f)) * 42f * loco + buckle * 58f + _smoothedFall * (IsGettingUp ? 78f : 42f);
            float kneeBendR = Mathf.Clamp01(Mathf.Sin(-_walkCycle + 0.8f)) * 42f * loco + buckle * 44f + _smoothedFall * (IsGettingUp ? 35f : 18f);
            kneeBendR = Mathf.Lerp(kneeBendR, 8f, KickBlend);
            _kneeLeft.localRotation = Quaternion.Euler(kneeBendL, 0f, 0f);
            _kneeRight.localRotation = Quaternion.Euler(kneeBendR, 0f, 0f);

            // 팔 + 팔꿈치: 넘어질 땐 허우적대며 벌어지고 바닥에 닿을 때 튕김, 기상 땐 바닥 짚고 밀어 올림
            float fallArmL = IsGettingUp ? -Mathf.Sin(_smoothedFall * Mathf.PI) * 75f : buckle * -55f + _smoothedFall * (-25f + impactBounce * 18f);
            float fallArmR = IsGettingUp ? -Mathf.Sin(_smoothedFall * Mathf.PI) * 65f : buckle * -40f + _smoothedFall * (-48f - impactBounce * 18f);
            float armPitchL = Mathf.Lerp(-swing * 0.8f + armFlail, fallArmL, _smoothedFall);
            float armPitchR = Mathf.Lerp(swing * 0.8f - armFlail, fallArmR, _smoothedFall);
            _armLeft.localRotation = Quaternion.Euler(armPitchL, 0f, 18f + _smoothedBalance * 22f + panicLift + buckle * 35f + _smoothedFall * 46f);
            _armRight.localRotation = Quaternion.Euler(armPitchR, 0f, -18f + _smoothedBalance * 22f - panicLift - buckle * 30f - _smoothedFall * 54f);

            float elbowBendL = -22f - Mathf.Clamp01(Mathf.Cos(_walkCycle)) * 28f * loco - buckle * 35f - _smoothedFall * (IsGettingUp ? 45f : 18f);
            float elbowBendR = -22f - Mathf.Clamp01(-Mathf.Cos(_walkCycle)) * 28f * loco - buckle * 25f - _smoothedFall * (IsGettingUp ? 40f : 32f);
            _elbowLeft.localRotation = Quaternion.Euler(elbowBendL, 0f, 0f);
            _elbowRight.localRotation = Quaternion.Euler(elbowBendR, 0f, 0f);

            // 술 취한 고개 흔들림 + 넘어질 때 관성으로 고개가 뒤/옆으로 젖혀졌다가 바닥에서 튕김
            float headRoll = Mathf.Sin(_time * 1.9f) * (6f + urgency * 10f) + _smoothedBalance * 14f + _smoothedFall * 22f * _fallRollSign;
            float fallHeadPitch = buckle * -28f + _smoothedFall * 18f + impactBounce * 22f;
            float headPitch = ThrowUp ? 32f : Mathf.Sin(_time * 2.6f) * (5f + urgency * 8f) + fallHeadPitch;
            _head.localRotation = Quaternion.Euler(headPitch, Mathf.Sin(_time * 1.5f) * (8f + urgency * 8f), headRoll);
            _head.localPosition = _headHome + new Vector3(0f, Mathf.Sin(_time * 2.4f + 0.6f) * 0.016f, 0f);

            if (_tie != null)
            {
                _tie.localRotation = Quaternion.Euler(_smoothedBalance * -18f, 0f, 14f + Mathf.Sin(_time * 3f) * 6f);
            }
        }
    }
}
