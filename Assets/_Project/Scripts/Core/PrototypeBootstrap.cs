using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Velo.StumbleHome.Network;
using Velo.StumbleHome.Obstacles;
using Velo.StumbleHome.Player;
using Velo.StumbleHome.UI;

namespace Velo.StumbleHome.Core
{
    /// <summary>
    /// Phase 1 플레이어블 프로토타입 자동 생성기 — 창구 · 상수 · 코스 표 · 조립 순서.
    /// 아무 씬(빈 씬 포함)에서 Play만 누르면 카카오맵 도보 817m 실제 동선
    /// (강남역 먹자골목 → 역삼동 빌라촌)을 순수 회색 박스 블록아웃으로 세운다.
    ///
    /// 파일 나눔(모두 같은 클래스의 partial — 메서드는 이름으로 찾아 읽는다):
    ///   PrototypeBootstrap.cs            상수 · 코스 표(StubRoads) · 필드 · AutoBuild · Build(조립 순서)
    ///   PrototypeBootstrap.Course.cs     환경 조명 · 14구간 · 바닥 마이터 · 골목 벽 마이터 · 코너 슬래브
    ///   PrototypeBootstrap.Stubs.cs      교차로 뻗은 길 9곳(바닥 · 벽 · 차단 앵커)
    ///   PrototypeBootstrap.Entrance.cs   도착 골목 현관문 4개(가짜 3 + 진짜 1) · 체크포인트 게이트
    ///   PrototypeBootstrap.Scene.cs      타이머 · 플레이어 · 카메라 · HUD · 더미 · 길 장애물 · 스폰 유틸
    ///
    /// 코스 배치는 반드시 CourseSegment 좌표계(PointAt · SidePoint · Yaw · Right)를 거친다.
    /// 씬에 이미 DrunkPlayerController가 있으면 아무것도 만들지 않는다.
    /// 실제 씬·프리팹 작업이 시작되면 이 컴포넌트를 지우면 된다(Phase 2).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class PrototypeBootstrap : MonoBehaviour
    {
        // ── 코스 설계값 (카카오맵 도보 817m: 강남역 먹자골목 → 역삼동 빌라촌) ──
        private const float RoundMinutes = 7f;          // 제한시간 420초
        private const float CourseLength = 817f;

        // 골목 벽면 — 전 구간 같은 높이의 단색 벽
        private const float WallThickness = 0.55f;
        private const float WallHeight = 3.8f;            // 골목 담장·상가 벽면 공통 높이
        private const float WallSkirt = 1.4f;             // 벽 하단을 바닥 아래로 묻는 깊이
        private const float WallSeam = 0.01f;             // 이어진 벽끼리 생기는 실틈 방지
        private const float MaxWallMiter = 12f;           // 꺾임에서 벽 끝을 늘릴 수 있는 최대 거리
        private const float FloorThickness = 0.6f;
        private const float CornerSlabMargin = 4f;
        private const float CornerSlabThickness = 0.4f;

        // 마지막 빌라촌 현관문 4개 (가짜 3 + 진짜 1)
        private const int VillaDoorCount = 4;
        private const int RealDoorIndex = 3;
        private const float DoorWidth = 2.15f;
        private const float DoorHeight = 2.24f;

        // 교차로 '뻗은 길'(Stub) — 꺾임 바깥쪽으로 갈라지는 막다른 가지
        private const float StubBlockerHeight = WallHeight;
        private const float StubBarrierHeight = 1.05f;
        private const float StubBarrierDepth = 0.36f;
        private const float StubBlockerInset = 0.3f;      // 차단면을 가지 벽에서 살짝 떼는 여유
        private const float StubCornerPier = 0.6f;        // 교차로 모퉁이에서 입구가 시작하는 거리
        private static readonly float[] CheckpointDistances = { 20f, 75f, 160f, 300f, 430f, 570f, 700f };
        private static readonly float[] VillaDoorDistances = { 6f, 13f, 20f, 27f };
        private static readonly int[] VillaDoorSides = { -1, 1, -1, 1 };
        private static readonly Color FloorColor = new Color(0.16f, 0.17f, 0.20f);
        private static readonly Color WallColor = new Color(0.31f, 0.30f, 0.29f);
        private static readonly Color DoorColor = new Color(0.20f, 0.24f, 0.21f);
        private static readonly Color DoorFrameColor = new Color(0.11f, 0.12f, 0.14f);
        private static readonly Color DoorLockColor = new Color(0.38f, 0.39f, 0.42f);
        private static readonly Color DoorPlateColor = new Color(0.86f, 0.86f, 0.82f);
        private static readonly Color DoorStepColor = new Color(0.29f, 0.30f, 0.33f);
        private static readonly Color StubBarrierColor = new Color(0.95f, 0.76f, 0.16f);
        private static readonly Color StubBarrierBandColor = new Color(0.13f, 0.13f, 0.15f);

        /// <summary>
        /// 교차로 가지 하나. Corner는 _l{Corner+1} → _l{Corner+2} 꺾임이고,
        /// 그 꺾임 바깥쪽에 Length만큼 뻗는 막다른 길을 붙인다.
        /// BlockerDistance는 입구 안쪽에서 차단 앵커까지의 거리다.
        /// </summary>
        private struct StubSpec
        {
            public string Name;
            public int Corner;
            public float Length;
            public float BlockerDistance;

            public StubSpec(string name, int corner, float length, float blockerDistance)
            {
                Name = name;
                Corner = corner;
                Length = length;
                BlockerDistance = blockerDistance;
            }
        }

        // 카카오맵에서 길이 갈라지는 주요 꺾임 9곳 (강남역 먹자골목 → 역삼동 빌라촌 순서)
        private static readonly StubSpec[] StubRoads =
        {
            new StubSpec("Momstouch", 0, 17f, 4.5f),           // 맘스터치 사거리 — 북쪽
            new StubSpec("VivienAndStanley", 1, 16f, 4.5f),    // 비비안앤스탠리 앞 — 남동쪽
            new StubSpec("LabriqueSeoul", 2, 18f, 4.5f),       // 라브리크서울 사거리 — 북서쪽
            new StubSpec("Bongeunsa6Gil", 4, 17.5f, 4.5f),     // 봉은사로6길 진입 — 남남동쪽
            new StubSpec("BobosHill", 7, 16f, 4.5f),           // 보보스힐 큰 사거리 — 북동쪽
            new StubSpec("TheCafe", 8, 16.5f, 4.5f),           // 더까페 앞 사거리 — 남쪽
            new StubSpec("LarivVillion", 9, 17f, 4.5f),        // 라리브빌리온 앞 — 동북동쪽
            new StubSpec("Wonz", 10, 16f, 4.5f),               // 원츠 사거리 — 남쪽
            new StubSpec("VillaT", 12, 15f, 4.5f)              // 빌라촌 T자 골목 — 남쪽
        };
        private static bool s_built;
        private bool _built;
        private GameTimer _timer;
        private Transform _homeMarker;
        private Transform _world;
        private StageCheckpoints _checkpoints;
        private CheckpointGate[] _gates;
        private HomeDoor _homeDoor;
        private CoursePath _path;
        private readonly List<CourseSegment> _corridorList = new List<CourseSegment>();
        private readonly List<StubLayout> _stubLayouts = new List<StubLayout>();
        private CourseSegment[] _legs = new CourseSegment[0];
        private int _groundIndex;
        private int _wallIndex;
        private int _slabIndex;

        // 코스 구간 — 카카오맵 도보 817m 순서 그대로
        private CourseSegment _l1, _l2, _l3, _l4, _l5, _l6, _l7, _l8;
        private CourseSegment _l9, _l10, _l11, _l12, _l13, _l14;

        /// <summary>벽 한 줄. 안쪽 면이 지나는 선과 두께가 향하는 바깥 방향, 그 위의 구간을 담는다.</summary>
        private struct WallLine
        {
            public Vector3 Origin;      // d = 0 지점의 안쪽 면 좌표(지면 높이 포함)
            public Vector3 Direction;   // 선을 따라가는 수평 단위 벡터
            public Vector3 Normal;      // 두께가 향하는 바깥 수평 단위 벡터
            public float Rise;          // 이 선을 따라 1m 갈 때 지면이 오르는 높이
            public float D0;
            public float D1;

            public Vector3 PointAt(float distance)
            {
                return Origin + Direction * distance + Vector3.up * (Rise * distance);
            }

            public float Yaw => Mathf.Atan2(Direction.x, Direction.z) * Mathf.Rad2Deg;
        }

        /// <summary>계산이 끝난 뻗은 길 하나. 벽 개구부·바닥·차단 앵커가 모두 이 값을 쓴다.</summary>
        private struct StubLayout
        {
            public StubSpec Spec;
            public int Leg;                 // 가지가 붙는 구간(0부터)
            public int Side;                // +1 오른쪽, -1 왼쪽 (꺾임 바깥쪽)
            public float MouthStart;        // 그 구간 진행 거리에서 입구가 시작하는 곳
            public float Width;             // 입구 폭 = 구간 폭
            public float Length;            // 입구 벽 안쪽 면에서 끝 벽까지
            public Vector3 Outward;         // 가지가 뻗는 수평 단위 벡터
            public string BlockerName;

            public float MouthEnd => MouthStart + Width;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_built = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBuild()
        {
            if (!Application.isPlaying || s_built) return;
            if (UnityEngine.Object.FindFirstObjectByType<DrunkPlayerController>() != null) return;
            if (UnityEngine.Object.FindFirstObjectByType<PrototypeBootstrap>() != null) return;

            GameObject host = new GameObject("[PrototypeBootstrap]");
            host.AddComponent<PrototypeBootstrap>();
        }

        private void Awake()
        {
            if (_built || s_built) return;
            s_built = true;
            _built = true;
            Build();
        }

        private void Build()
        {
            ConfigureEnvironment();
            BuildCourse();
            BuildWorld();
            CreateTimer();
            CreateCamera(null);
            CreateDummies();
            CreateStageObstacles();

            NetworkBootstrap net = gameObject.AddComponent<NetworkBootstrap>();
            net.Configure(() =>
            {
                GameObject player = CreatePlayer();
                DrunkPlayerController drunk = player.GetComponent<DrunkPlayerController>();

                if (_checkpoints != null) _checkpoints.Configure(drunk, _gates);
                if (_homeDoor != null) _homeDoor.Configure(drunk);

                ThirdPersonCamera cam = Object.FindFirstObjectByType<ThirdPersonCamera>();
                if (cam != null) cam.Configure(player.transform, player.GetComponent<DrunkMeter>());
                CreateHud(player);
            });

            Debug.Log($"[STUMBLE HOME] 7분(420초) 817m 밤골목 블록아웃 준비 완료. 구간 {_path.Count}개, 벽면 {_wallIndex}개, 코너 바닥 {_slabIndex}개, 뻗은 길 {_stubLayouts.Count}개, 현관문 {VillaDoorCount}개(진짜 1), 실시간 라이트 {CountRealtimeLights()}개. 좌상단에서 Host / Join / Solo를 선택하세요.", this);
        }

        /// <summary>달빛(디렉셔널)을 빼고 실제로 켜진 조명 수를 센다. 조명 예산 확인용.</summary>
        private static int CountRealtimeLights()
        {
            int count = 0;
            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type != LightType.Directional) count++;
            }

            return count;
        }
    }
}
