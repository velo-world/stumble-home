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
    /// Phase 1 플레이어블 프로토타입 자동 생성기.
    /// 아무 씬(빈 씬 포함)에서 Play만 누르면 카카오맵 도보 817m 실제 동선
    /// (강남역 먹자골목 → 역삼동 빌라촌)을 순수 회색 박스 블록아웃으로 세운다.
    /// 남기는 것은 바닥·경사로, 골목 벽면, 체크포인트 게이트,
    /// 마지막 빌라촌 골목의 현관문 4개(가짜 3 + 진짜 1), 테스트 더미·오토바이·경찰뿐이다.
    /// 포장마차·쓰레기봉투·간판·가로등 같은 거리 소품은 틀 단계라 넣지 않는다.
    /// 코스는 CourseSegment 목록으로 정의하며, 바닥·벽·게이트·문이 모두 구간 좌표계
    /// (Origin + Forward * 거리 + Right * 옆)로 배치되므로 45도 대각선 구간에서도 진행 축을 벗어나지 않는다.
    /// 벽은 전 구간 같은 높이의 단색 블록이고, 꺾임마다 두 벽을 마이터로 정확히 맞물려
    /// 겹친 벽이나 튀어나온 기둥 없이 한 줄로 이어진다.
    /// 주요 교차로 꺾임 바깥쪽에는 15~19m짜리 '뻗은 길'(Stub) 9개를 붙인다. 입구는 뚫려 있어
    /// 시야가 이어지고, 안쪽 4.5m에 StubBlocker 앵커를 두어 공사 펜스·트럭·포차 같은 차단
    /// 오브젝트나 취중 환각 연출을 벽을 뜯지 않고 갈아끼울 수 있게 한다.
    /// 씬에 이미 DrunkPlayerController가 있으면 아무것도 만들지 않는다.
    /// 실제 씬·프리팹 작업이 시작되면 이 컴포넌트를 지우면 된다(Phase 2, 실제 씬/프리팹 전환 시).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrototypeBootstrap : MonoBehaviour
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

        // ─────────────────────────────────────────────────────────────────────
        // 환경
        // ─────────────────────────────────────────────────────────────────────

        private static void ConfigureEnvironment()
        {
            // 지형·경사 확인용 블록아웃 단계라 낮처럼 밝고 선명하게 비춘다(나중에 밤거리 조명으로 전환).
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.68f, 0.72f, 0.78f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0012f;
            RenderSettings.fogColor = new Color(0.72f, 0.80f, 0.90f);
            RenderSettings.skybox = null;

            Light directional = null;
            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional)
                {
                    directional = lights[i];
                    break;
                }
            }

            if (directional == null)
            {
                GameObject lightObject = new GameObject("Moonlight");
                directional = lightObject.AddComponent<Light>();
                directional.type = LightType.Directional;
            }

            directional.color = new Color(1.0f, 0.96f, 0.88f);
            directional.intensity = 1.4f;
            directional.shadows = LightShadows.Soft;
            directional.transform.rotation = Quaternion.Euler(46f, -32f, 0f);
        }

        // ─────────────────────────────────────────────────────────────────────
        // 코스 정의 — 카카오맵 실제 궤적을 px로 그대로 옮긴 817m 동선
        //
        // 고도만 게임 체감용으로 실사의 2.5배다. 실사 로드뷰 8%짜리 언덕은 3인칭
        // 화면에서 오르는 느낌이 거의 없어서, 같은 X/Z·폭·방향 위에서 y만 키워
        // 최대 ±20%(정상 48m)로 잡았다. 구간 길이·꺾임·바닥 마이터는 그대로다.
        // ─────────────────────────────────────────────────────────────────────

        private void BuildCourse()
        {
            _path = new CoursePath();
            _corridorList.Clear();

            // 1. 출발(강남역 먹자골목) → 북북서 39m — 테헤란로1길 입구, 가벼운 출발(+5.1%)
            _l1 = AddRoute(new Vector3(0f, 0f, 0f), new Vector3(-0.43f, 0f, 0.90f), 39.3f, 7.5f, 2.0f);

            // 2. 동쪽 75m — 강남대로100길, 앞으로 확 치고 올라가는 급오르막(+20.1%)
            _l2 = AddRoute(_l1.EndPoint, new Vector3(1f, 0f, 0.01f), 74.8f, 7.5f, 17.0f);

            // 3. 북동 83m — 언덕 진입, 뚜렷한 오르막(+15.0%)
            _l3 = AddRoute(_l2.EndPoint, new Vector3(0.55f, 0f, 0.83f), 83.2f, 7.5f, 29.5f);

            // 4. 북동 26m — 봉은사로18길 스위치백 위, 오르막(+13.3%)
            _l4 = AddRoute(_l3.EndPoint, new Vector3(0.71f, 0f, 0.71f), 26.3f, 8f, 33.0f);

            // 5. 남동 26m — 스위치백, 높이를 그대로 두고 방향만 꺾는 평지
            _l5 = AddRoute(_l4.EndPoint, new Vector3(0.85f, 0f, -0.52f), 26.2f, 8f, 33.0f);

            // 6. 동북동 89m — 봉은사로6길, 숨 고르는 완만한 쉼터 구간(+5.1%)
            _l6 = AddRoute(_l5.EndPoint, new Vector3(0.93f, 0f, 0.37f), 88.7f, 8f, 37.5f);

            // 7. 북동 76m — 언덕 중턱, 다시 오르막(+10.6%)
            _l7 = AddRoute(_l6.EndPoint, new Vector3(0.57f, 0f, 0.82f), 75.8f, 8f, 45.5f);

            // 8. 북동 29m — 정상(가장 높은 골목, 48.0m), 완만히 오른 뒤 교차로(+8.7%)
            _l8 = AddRoute(_l7.EndPoint, new Vector3(0.71f, 0f, 0.71f), 28.6f, 8f, 48.0f);

            // 9. 남동 65m — 강남대로110길, 내리막 시작(-9.2%)
            _l9 = AddRoute(_l8.EndPoint, new Vector3(0.84f, 0f, -0.54f), 65.1f, 8f, 42.0f);

            // 10. 동쪽 117m — 동쪽 횡단, 뚜렷한 내리막(-13.7%)
            _l10 = AddRoute(_l9.EndPoint, new Vector3(0.99f, 0f, 0.15f), 117.1f, 7.5f, 26.0f);

            // 11. 남남동 102m — 봉은사로24길 남하, 앞 건물이 아래로 내려다보이는 급내리막(-20.1%)
            _l11 = AddRoute(_l10.EndPoint, new Vector3(0.39f, 0f, -0.92f), 102.1f, 7.5f, 5.5f);

            // 12. 동쪽 40m — 테헤란로19길 빌라촌 진입, 평지
            _l12 = AddRoute(_l11.EndPoint, new Vector3(1f, 0f, 0.01f), 39.9f, 6.5f, 5.5f);

            // 13. 남동 14m — 빌라 골목 한 번 꺾임, 살짝 오름(+6.9%)
            _l13 = AddRoute(_l12.EndPoint, new Vector3(0.49f, 0f, -0.87f), 14.4f, 6f, 6.5f);

            // 14. 동쪽 36m — 도착 골목, 현관문 4개, 빌라 입구로 살짝 오름(9.0m, +7.0%)
            _l14 = AddRoute(_l13.EndPoint, new Vector3(1f, 0f, 0f), 35.5f, 6f, 9.0f);

            _legs = _corridorList.ToArray();

            if (Mathf.Abs(_path.TotalLength - CourseLength) > 0.5f)
            {
                Debug.LogWarning($"[STUMBLE HOME] 코스 길이가 {_path.TotalLength:0.0}m로 설계값 {CourseLength:0}m와 다릅니다.", this);
            }
        }

        private CourseSegment AddRoute(Vector3 origin, Vector3 forward, float length, float width, float endGroundY)
        {
            CourseSegment segment = new CourseSegment(origin, forward, length, width, endGroundY);
            _corridorList.Add(segment);
            _path.Add(segment);
            return segment;
        }

        // ─────────────────────────────────────────────────────────────────────
        // 월드
        // ─────────────────────────────────────────────────────────────────────

        private void BuildWorld()
        {
            GameObject root = new GameObject("PrototypeWorld");
            _world = root.transform;

            CreateGround();
            BuildCornerSlabs();
            BuildStubLayouts();
            BuildAlleyWalls();
            BuildStubRoads();
            BuildHomeEntrance();

            _gates = CreateCheckpoints();
        }

        private void CreateGround()
        {
            _groundIndex = 0;
            for (int i = 0; i < _legs.Length; i++)
            {
                BuildAlleyFloor(i);
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // 바닥 — 꺾임 마이터를 그대로 따라가는 판
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// 구간 바닥을 꺾임 마이터 모양 그대로(사각형이 아닌 사변형) 깐다.
        /// 이웃 구간과 마이터 선을 공유하므로 바닥 틈·단차 없이 한 면으로 이어진다.
        /// </summary>
        private void BuildAlleyFloor(int index)
        {
            Vector3 a = LegCornerPoint(index, -1, false);
            Vector3 b = LegCornerPoint(index, 1, false);
            Vector3 c = LegCornerPoint(index, 1, true);
            Vector3 d = LegCornerPoint(index, -1, true);

            Vector3 drop = Vector3.down * FloorThickness;
            Vector3 ad = a + drop;
            Vector3 bd = b + drop;
            Vector3 cd = c + drop;
            Vector3 dd = d + drop;

            List<Vector3> vertices = new List<Vector3>(24);
            List<int> triangles = new List<int>(30);

            // 면마다 꼭짓점을 따로 둬서 모서리가 둥글게 섞이지 않고 각지게 보이게 한다.
            AddQuad(vertices, triangles, a, d, c, b);       // 윗면
            AddQuad(vertices, triangles, ad, bd, cd, dd);   // 아랫면
            AddQuad(vertices, triangles, a, b, bd, ad);     // 시작 단면
            AddQuad(vertices, triangles, c, d, dd, cd);     // 끝 단면
            AddQuad(vertices, triangles, b, c, cd, bd);     // 오른쪽 변
            AddQuad(vertices, triangles, d, a, ad, dd);     // 왼쪽 변

            Mesh mesh = new Mesh { name = $"AlleyFloor_{index}" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            SpawnMesh($"Ground_{_groundIndex}", _world, mesh, FloorColor);
            _groundIndex++;
        }

        /// <summary>사각 면 하나를 앞면에서 봤을 때 시계 방향 순서로 더한다.</summary>
        private static void AddQuad(List<Vector3> vertices, List<int> triangles,
            Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3)
        {
            int start = vertices.Count;
            vertices.Add(v0);
            vertices.Add(v1);
            vertices.Add(v2);
            vertices.Add(v3);
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
            triangles.Add(start);
            triangles.Add(start + 2);
            triangles.Add(start + 3);
        }

        /// <summary>
        /// 구간 모서리(시작·끝 × 좌·우)의 월드 좌표. 꺾임에서 이웃 구간과 만나는 모서리는
        /// 두 구간 지면 높이의 평균을 써서 이웃 바닥과 정확히 같은 높이로 맞물린다.
        /// </summary>
        private Vector3 LegCornerPoint(int index, int side, bool atEnd)
        {
            CourseSegment segment = _legs[index];
            LegCorners(index, out float startLeft, out float startRight, out float endLeft, out float endRight);

            float distance = atEnd
                ? (side < 0 ? endLeft : endRight)
                : (side < 0 ? startLeft : startRight);

            Vector3 point = segment.Origin + segment.Forward * distance + segment.Right * (side * segment.Width * 0.5f);
            point.y = CornerHeight(index, side, atEnd, distance);
            return point;
        }

        /// <summary>모서리 지면 높이. 이웃 구간과 마이터로 만나는 모서리는 두 높이의 평균.</summary>
        private float CornerHeight(int index, int side, bool atEnd, float distance)
        {
            CourseSegment segment = _legs[index];
            float own = segment.HeightAt(Mathf.Clamp(distance, 0f, segment.Length));

            int neighbour = atEnd ? index + 1 : index - 1;
            if (neighbour < 0 || neighbour >= _legs.Length) return own;

            float ownDistance;
            float neighbourDistance;
            bool found;
            if (atEnd)
            {
                found = TryMiterSide(index, neighbour, side, out ownDistance, out neighbourDistance);
            }
            else
            {
                found = TryMiterSide(neighbour, index, side, out neighbourDistance, out ownDistance);
            }

            if (!found) return own;

            CourseSegment other = _legs[neighbour];
            float otherHeight = other.HeightAt(Mathf.Clamp(neighbourDistance, 0f, other.Length));
            return (own + otherHeight) * 0.5f;
        }

        // ─────────────────────────────────────────────────────────────────────
        // 골목 벽면 — 전 구간 한 높이, 꺾임은 마이터로 맞물린 단색 벽
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// 구간 양옆에 같은 높이의 단색 벽을 세운다. 꺾이는 지점에서는 앞뒤 구간의 같은 쪽
        /// 벽선이 만나는 점까지 벽을 늘리거나 줄여서, 두 벽이 정확히 한 점에서 만난다.
        /// 그래서 벽이 두 겹으로 겹치거나 안쪽으로 튀어나오는 곳이 없다.
        /// 코스 시작과 끝만 단면 벽으로 막는다.
        /// </summary>
        private void BuildAlleyWalls()
        {
            _wallIndex = 0;

            for (int i = 0; i < _legs.Length; i++)
            {
                CourseSegment segment = _legs[i];

                LegCorners(i, out float startLeft, out float startRight, out float endLeft, out float endRight);

                for (int side = -1; side <= 1; side += 2)
                {
                    float d0 = side < 0 ? startLeft : startRight;
                    float d1 = side < 0 ? endLeft : endRight;

                    if (i < _legs.Length - 1 && d1 > segment.Length) d1 += WallThickness * 0.5f;

                    if (TryGetStubOpening(i, side, out float mouthStart, out float mouthEnd))
                    {
                        // 꺾임 모퉁이 기둥은 그대로 두고, 입구 구간만 비운 뒤 뒤쪽 벽을 이어 세운다.
                        // 두 벽 끝이 모퉁이 기둥·입구 벽과 두께만큼 겹쳐 벽 사이에 실틈이 생기지 않는다.
                        if (i > 0 && d0 < 0f) d0 -= WallThickness * 0.5f;
                        BuildSideWall(i, side, d0, mouthStart);
                        BuildSideWall(i, side, mouthEnd, d1);
                    }
                    else
                    {
                        // 바깥으로 벌어지는 꺾임은 벽을 조금 겹쳐 세워 실틈을 막는다.
                        if (i > 0 && d0 < 0f) d0 -= WallThickness * 0.5f;
                        BuildSideWall(i, side, d0, d1);
                    }
                }
            }

            BuildCourseCaps();
        }

        /// <summary>구간 한 쪽 벽을 진행 거리 [d0, d1] 구간에 세운다.</summary>
        private void BuildSideWall(int index, int side, float d0, float d1)
        {
            if (d1 - d0 < 0.05f) return;

            CourseSegment segment = _legs[index];
            float slope = segment.Length > 0.01f ? segment.Rise / segment.Length : 0f;

            BuildWallRun(new WallLine
            {
                Origin = segment.SidePoint(0f, side * segment.Width * 0.5f),
                Direction = segment.Forward,
                Normal = segment.Right * side,
                Rise = slope,
                D0 = d0,
                D1 = d1
            });
        }

        /// <summary>코스 시작·끝 단면. 폭보다 두께만큼 넓게 세워 모퉁이 실틈까지 덮는다.</summary>
        private void BuildCourseCaps()
        {
            CourseSegment first = _legs[0];
            float firstHalf = first.Width * 0.5f;
            BuildWallRun(new WallLine
            {
                Origin = first.SidePoint(0f, -firstHalf - WallThickness),
                Direction = first.Right,
                Normal = -first.Forward,
                Rise = 0f,
                D0 = 0f,
                D1 = first.Width + WallThickness * 2f
            });

            CourseSegment last = _legs[_legs.Length - 1];
            float lastHalf = last.Width * 0.5f;
            BuildWallRun(new WallLine
            {
                Origin = last.SidePoint(last.Length, -lastHalf - WallThickness),
                Direction = last.Right,
                Normal = last.Forward,
                Rise = 0f,
                D0 = 0f,
                D1 = last.Width + WallThickness * 2f
            });
        }

        private void BuildWallRun(WallLine line)
        {
            float length = line.D1 - line.D0;
            if (length < 0.05f) return;

            Vector3 a = line.PointAt(line.D0);
            Vector3 b = line.PointAt(line.D1);
            float rise = b.y - a.y;
            float pitch = -Mathf.Atan2(rise, length) * Mathf.Rad2Deg;
            Quaternion rotation = Quaternion.Euler(pitch, line.Yaw, 0f);
            Vector3 up = rotation * Vector3.up;
            float slopeLength = Mathf.Sqrt(length * length + rise * rise);
            float total = WallHeight + WallSkirt;
            Vector3 center = (a + b) * 0.5f + up * (total * 0.5f - WallSkirt) + line.Normal * (WallThickness * 0.5f);

            GameObject wall = Spawn($"Wall_{_wallIndex}", PrimitiveType.Cube, _world, center,
                new Vector3(WallThickness, total, slopeLength + WallSeam), WallColor);
            wall.transform.rotation = rotation;
            _wallIndex++;
        }

        /// <summary>
        /// 구간 양옆 벽선과 앞뒤 구간 벽선이 만나는 지점(마이터)을 구간 진행 거리로 돌려준다.
        /// 마이터를 못 구하면(거의 나란한 곧은 길) 구간 끝단을 그대로 쓴다.
        /// </summary>
        private void LegCorners(int index, out float startLeft, out float startRight, out float endLeft, out float endRight)
        {
            CourseSegment segment = _legs[index];
            startLeft = 0f;
            startRight = 0f;
            endLeft = segment.Length;
            endRight = segment.Length;

            if (index > 0)
            {
                if (TryMiterSide(index - 1, index, -1, out float previousEnd, out float startPoint))
                {
                    startLeft = startPoint;
                }

                if (TryMiterSide(index - 1, index, 1, out previousEnd, out startPoint))
                {
                    startRight = startPoint;
                }
            }

            if (index < _legs.Length - 1)
            {
                if (TryMiterSide(index, index + 1, -1, out float endPoint, out float nextStart))
                {
                    endLeft = endPoint;
                }

                if (TryMiterSide(index, index + 1, 1, out endPoint, out nextStart))
                {
                    endRight = endPoint;
                }
            }
        }

        /// <summary>
        /// a구간과 b구간의 같은 쪽(side) 벽선이 만나는 점을 각 구간의 진행 거리로 푼다.
        /// 두 벽선이 거의 나란하거나(곧은 길) 교점이 너무 멀면 실패로 본다.
        /// </summary>
        private bool TryMiterSide(int a, int b, int side, out float distanceOnA, out float distanceOnB)
        {
            distanceOnA = _legs[a].Length;
            distanceOnB = 0f;

            CourseSegment sa = _legs[a];
            CourseSegment sb = _legs[b];
            Vector3 originA = sa.SidePoint(0f, side * sa.Width * 0.5f);
            Vector3 originB = sb.SidePoint(0f, side * sb.Width * 0.5f);

            float denominator = sa.Forward.x * sb.Forward.z - sa.Forward.z * sb.Forward.x;
            if (Mathf.Abs(denominator) < 1e-5f) return false;

            float wx = originB.x - originA.x;
            float wz = originB.z - originA.z;
            distanceOnA = (wx * sb.Forward.z - wz * sb.Forward.x) / denominator;
            distanceOnB = (wx * sa.Forward.z - wz * sa.Forward.x) / denominator;

            if (Mathf.Abs(distanceOnA - sa.Length) > MaxWallMiter) return false;
            if (Mathf.Abs(distanceOnB) > MaxWallMiter) return false;
            return true;
        }

        /// <summary>
        /// 구간이 끝나는 모든 지점에 정사각 코너 바닥을 깐다. 꺾임 바닥 아래를 받쳐
        /// 경사가 섞인 모퉁이에서도 발밑이 비지 않게 하는 보험용 판이다.
        /// </summary>
        private void BuildCornerSlabs()
        {
            List<Vector3> points = new List<Vector3>();
            List<float> widths = new List<float>();

            for (int i = 0; i < _legs.Length; i++)
            {
                CourseSegment segment = _legs[i];
                AddCornerSlab(points, widths, segment.StartPoint, segment.Width);
                AddCornerSlab(points, widths, segment.EndPoint, segment.Width);
            }

            for (int i = 0; i < points.Count; i++)
            {
                float side = widths[i] + CornerSlabMargin;
                float top = SlabGround(points[i], side) - 0.02f;
                Vector3 center = new Vector3(points[i].x, top - CornerSlabThickness * 0.5f, points[i].z);
                Spawn($"CornerSlab_{_slabIndex}", PrimitiveType.Cube, _world, center,
                    new Vector3(side, CornerSlabThickness, side), FloorColor);
                _slabIndex++;
            }
        }

        /// <summary>슬래브 발자국 아래 보행 영역의 가장 낮은 지면. 오르막 코너에서 슬래브가 길을 막지 않게 한다.</summary>
        private float SlabGround(Vector3 point, float side)
        {
            float lowest = point.y;
            bool found = false;
            float half = side * 0.5f;

            for (int i = 0; i < _legs.Length; i++)
            {
                CourseSegment segment = _legs[i];
                for (int cx = -1; cx <= 1; cx++)
                {
                    for (int cz = -1; cz <= 1; cz++)
                    {
                        Vector3 sample = new Vector3(point.x + cx * half, 0f, point.z + cz * half);
                        if (!segment.Contains(sample)) continue;

                        float height = segment.HeightAt(segment.ProjectDistance(sample));
                        lowest = found ? Mathf.Min(lowest, height) : height;
                        found = true;
                    }
                }
            }

            return found ? lowest : point.y;
        }

        private static void AddCornerSlab(List<Vector3> points, List<float> widths, Vector3 point, float width)
        {
            for (int i = 0; i < points.Count; i++)
            {
                if ((points[i] - point).sqrMagnitude < 0.25f)
                {
                    widths[i] = Mathf.Max(widths[i], width);
                    return;
                }
            }

            points.Add(point);
            widths.Add(width);
        }

        // ─────────────────────────────────────────────────────────────────────
        // 교차로 '뻗은 길'(Stub) — 꺾임 바깥쪽으로 갈라지는 막다른 가지
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>StubRoads 표를 실제 좌표로 바꿔 둔다. 벽 개구부·바닥·차단 앵커가 모두 이 값을 쓴다.</summary>
        private void BuildStubLayouts()
        {
            _stubLayouts.Clear();

            for (int i = 0; i < StubRoads.Length; i++)
            {
                StubSpec spec = StubRoads[i];
                if (spec.Corner < 0 || spec.Corner >= _legs.Length - 1) continue;

                CourseSegment incoming = _legs[spec.Corner];
                CourseSegment outgoing = _legs[spec.Corner + 1];
                float turn = incoming.Forward.x * outgoing.Forward.z - incoming.Forward.z * outgoing.Forward.x;
                int side = turn > 0f ? 1 : -1;      // 왼쪽으로 꺾으면 오른쪽, 오른쪽으로 꺾으면 왼쪽이 바깥쪽

                LegCorners(spec.Corner + 1, out float startLeft, out float startRight, out float endLeft, out float endRight);
                float miter = side < 0 ? startLeft : startRight;
                float mouthStart = miter + StubCornerPier;

                _stubLayouts.Add(new StubLayout
                {
                    Spec = spec,
                    Leg = spec.Corner + 1,
                    Side = side,
                    MouthStart = mouthStart,
                    Width = outgoing.Width,
                    Length = spec.Length,
                    Outward = outgoing.Right * side,
                    BlockerName = $"StubBlocker_{i + 1:00}_{spec.Name}"
                });
            }
        }

        /// <summary>이 구간·이 쪽에 뻗은 길 입구가 있으면 그 구간(진행 거리)을 돌려준다.</summary>
        private bool TryGetStubOpening(int leg, int side, out float mouthStart, out float mouthEnd)
        {
            for (int i = 0; i < _stubLayouts.Count; i++)
            {
                StubLayout stub = _stubLayouts[i];
                if (stub.Leg != leg || stub.Side != side) continue;

                mouthStart = stub.MouthStart;
                mouthEnd = stub.MouthEnd;
                return true;
            }

            mouthStart = 0f;
            mouthEnd = 0f;
            return false;
        }

        private void BuildStubRoads()
        {
            if (_stubLayouts.Count == 0) return;

            GameObject root = new GameObject("StubRoads");
            root.transform.SetParent(_world, false);

            for (int i = 0; i < _stubLayouts.Count; i++)
            {
                StubLayout stub = _stubLayouts[i];
                BuildStubFloor(i, stub, root.transform);
                BuildStubWalls(stub, root.transform);
                BuildStubBlocker(stub, root.transform);
            }
        }

        /// <summary>
        /// 가지 바닥. 본선 바닥과 같은 높이·두께로 이어 붙이고, 입구 선을 그대로 쓴다.
        /// 가지 길이 방향으로는 평평하고(입구 폭 방향으로만 본선 경사를 따라간다) 단차가 없다.
        /// </summary>
        private void BuildStubFloor(int index, StubLayout stub, Transform parent)
        {
            CourseSegment outgoing = _legs[stub.Leg];
            float half = stub.Width * 0.5f;

            Vector3 a = HeldPoint(outgoing, stub.MouthStart, stub.Side * half);
            Vector3 b = HeldPoint(outgoing, stub.MouthEnd, stub.Side * half);
            a.y = FloorEdgeHeight(stub.Leg, stub.Side, stub.MouthStart);
            b.y = FloorEdgeHeight(stub.Leg, stub.Side, stub.MouthEnd);

            Vector3 c = b + stub.Outward * stub.Length;
            Vector3 d = a + stub.Outward * stub.Length;
            c.y = b.y;
            d.y = a.y;

            BuildFloorPrism($"StubFloor_{index + 1:00}_{stub.Spec.Name}", parent, a, b, c, d);
        }

        /// <summary>
        /// 구간 바닥 그 쪽 변의 높이. 바닥 판은 두 모서리를 잇는 직선면이므로,
        /// 입구 선이 본선 바닥과 단차 없이 만나도록 같은 규칙(마이터 평균 → 직선 보간)을 쓴다.
        /// </summary>
        private float FloorEdgeHeight(int index, int side, float distance)
        {
            LegCorners(index, out float startLeft, out float startRight, out float endLeft, out float endRight);
            float dStart = side < 0 ? startLeft : startRight;
            float dEnd = side < 0 ? endLeft : endRight;
            float hStart = CornerHeight(index, side, false, dStart);
            float hEnd = CornerHeight(index, side, true, dEnd);

            if (Mathf.Abs(dEnd - dStart) < 1e-4f) return hStart;
            return Mathf.Lerp(hStart, hEnd, (distance - dStart) / (dEnd - dStart));
        }

        private static void BuildFloorPrism(string name, Transform parent, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3 drop = Vector3.down * FloorThickness;
            Vector3 ad = a + drop;
            Vector3 bd = b + drop;
            Vector3 cd = c + drop;
            Vector3 dd = d + drop;

            List<Vector3> vertices = new List<Vector3>(24);
            List<int> triangles = new List<int>(30);

            AddQuad(vertices, triangles, a, d, c, b);       // 윗면
            AddQuad(vertices, triangles, ad, bd, cd, dd);   // 아랫면
            AddQuad(vertices, triangles, a, b, bd, ad);     // 입구 단면
            AddQuad(vertices, triangles, c, d, dd, cd);     // 끝 단면
            AddQuad(vertices, triangles, b, c, cd, bd);     // 오른쪽 변
            AddQuad(vertices, triangles, d, a, ad, dd);     // 왼쪽 변

            Mesh mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            SpawnMesh(name, parent, mesh, FloorColor);
        }

        /// <summary>
        /// 가지의 양옆 벽과 끝 막음 벽. 본선과 같은 3.8m 높이의 단일 벽이고,
        /// 입구 쪽은 비워 두어 교차로에서 안이 그대로 보인다.
        /// </summary>
        private void BuildStubWalls(StubLayout stub, Transform parent)
        {
            CourseSegment outgoing = _legs[stub.Leg];
            float half = stub.Width * 0.5f;

            Vector3 a = HeldPoint(outgoing, stub.MouthStart, stub.Side * half);
            Vector3 b = HeldPoint(outgoing, stub.MouthEnd, stub.Side * half);
            a.y = FloorEdgeHeight(stub.Leg, stub.Side, stub.MouthStart);
            b.y = FloorEdgeHeight(stub.Leg, stub.Side, stub.MouthEnd);
            float rise = stub.Width > 0.01f ? (b.y - a.y) / stub.Width : 0f;

            // 입구 쪽 벽 — 교차로 모퉁이 벽에서 이어진다. 끝에서는 막음 벽과 두께만큼 겹쳐 실틈을 막는다.
            BuildWallRun(new WallLine
            {
                Origin = a,
                Direction = stub.Outward,
                Normal = -outgoing.Forward,
                Rise = 0f,
                D0 = 0f,
                D1 = stub.Length + WallThickness
            });

            // 안쪽 벽
            BuildWallRun(new WallLine
            {
                Origin = b,
                Direction = stub.Outward,
                Normal = outgoing.Forward,
                Rise = 0f,
                D0 = 0f,
                D1 = stub.Length + WallThickness
            });

            // 끝 막음 벽
            BuildWallRun(new WallLine
            {
                Origin = a + stub.Outward * stub.Length,
                Direction = outgoing.Forward,
                Normal = stub.Outward,
                Rise = rise,
                D0 = -WallSeam,
                D1 = stub.Width + WallSeam
            });
        }

        /// <summary>
        /// 입구 안쪽 4~5m에 두는 교체용 차단 앵커. 빈 오브젝트(StubBlocker_...)에
        /// 높이 3.8m BoxCollider를 달아 플레이어가 빠져나가지 못하게 하고,
        /// 보이는 것은 낮은 임시 바리케이드 블록 하나뿐이다.
        /// 나중에 공사 펜스·트럭·포차·환각 연출은 이 앵커의 자식만 갈아끼우면 된다.
        /// </summary>
        private void BuildStubBlocker(StubLayout stub, Transform parent)
        {
            CourseSegment outgoing = _legs[stub.Leg];
            float half = stub.Width * 0.5f;

            Vector3 mouth = HeldPoint(outgoing, stub.MouthStart, stub.Side * half);
            mouth.y = FloorEdgeHeight(stub.Leg, stub.Side, stub.MouthStart + stub.Width * 0.5f);
            Vector3 center = mouth + outgoing.Forward * (stub.Width * 0.5f) + stub.Outward * stub.Spec.BlockerDistance;

            GameObject anchor = new GameObject(stub.BlockerName);
            anchor.transform.SetParent(parent, false);
            anchor.transform.position = center;
            anchor.transform.rotation = Quaternion.Euler(0f, Mathf.Atan2(stub.Outward.x, stub.Outward.z) * Mathf.Rad2Deg, 0f);

            BoxCollider block = anchor.AddComponent<BoxCollider>();
            block.size = new Vector3(stub.Width - StubBlockerInset * 2f, StubBlockerHeight, StubBarrierDepth);
            block.center = new Vector3(0f, StubBlockerHeight * 0.5f, 0f);

            SpawnBlockerChild("Barrier", anchor.transform,
                new Vector3(0f, 0.06f + StubBarrierHeight * 0.5f, 0f),
                new Vector3(stub.Width - 0.9f, StubBarrierHeight, StubBarrierDepth), StubBarrierColor);

            SpawnBlockerChild("BarrierBand", anchor.transform,
                new Vector3(0f, 0.06f + StubBarrierHeight * 0.62f, 0f),
                new Vector3(stub.Width - 0.9f, 0.18f, StubBarrierDepth + 0.06f), StubBarrierBandColor);
        }

        private static GameObject SpawnBlockerChild(string name, Transform parent, Vector3 localPosition, Vector3 scale, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = scale;

            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                string hex = ColorUtility.ToHtmlStringRGB(color);
                renderer.sharedMaterial = PrototypeMaterials.Get($"world_{hex}", color);
            }

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                UnityEngine.Object.Destroy(collider);
            }

            return go;
        }

        /// <summary>구간 진행 거리가 0 밖으로 나가도(마이터 점) 그 자리를 그대로 쓰는 지면 좌표.</summary>
        private static Vector3 HeldPoint(CourseSegment segment, float distance, float lateral)
        {
            Vector3 point = segment.Origin + segment.Forward * distance + segment.Right * lateral;
            point.y = segment.HeightAt(distance);
            return point;
        }

        // ─────────────────────────────────────────────────────────────────────
        // 마지막 빌라촌 현관문 4개 (가짜 3 + 진짜 1)
        // ─────────────────────────────────────────────────────────────────────

        private void BuildHomeEntrance()
        {
            // 테헤란로19길 끝: 똑같이 생긴 현관문 4개를 좌우로 번갈아 세운다.
            // 가장 안쪽(마지막) 문이 우리 집이고, 나머지 3개는 다가가면 튕겨 나오는 남의 집이다.
            for (int i = 0; i < VillaDoorCount; i++)
            {
                BuildVillaDoor(_l14, VillaDoorDistances[i], VillaDoorSides[i], i == RealDoorIndex, i);
            }
        }

        private void BuildVillaDoor(CourseSegment segment, float distance, int side, bool real, int index)
        {
            Vector3 facing = segment.Right * -side;      // 문이 바라보는 쪽 = 골목 안쪽
            float yaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);

            Vector3 face = segment.SidePoint(distance, side * segment.Width * 0.5f);
            Vector3 doorCenter = face + facing * 0.09f + Vector3.up * (DoorHeight * 0.5f);

            Spawn($"DoorFrame_{index}", PrimitiveType.Cube, _world, face + facing * 0.04f + Vector3.up * 1.32f,
                new Vector3(DoorWidth + 0.40f, DoorHeight + 0.40f, 0.10f), DoorFrameColor, false).transform.rotation = rotation;

            GameObject door = Spawn($"HomeDoor_{index}", PrimitiveType.Cube, _world, doorCenter,
                new Vector3(DoorWidth, DoorHeight, 0.18f), DoorColor);
            door.transform.rotation = rotation;

            Spawn($"DoorLock_{index}", PrimitiveType.Cube, _world, doorCenter + facing * 0.13f + Vector3.up * 0.18f,
                new Vector3(0.24f, 0.36f, 0.08f), DoorLockColor, false).transform.rotation = rotation;

            Spawn($"DoorPlate_{index}", PrimitiveType.Cube, _world, face + facing * 0.12f + Vector3.up * 1.98f,
                new Vector3(0.34f, 0.22f, 0.05f), DoorPlateColor, false).transform.rotation = rotation;

            Spawn($"DoorStep_{index}", PrimitiveType.Cube, _world, face + facing * 0.62f + Vector3.up * 0.05f,
                new Vector3(2.90f, 0.10f, 1.10f), DoorStepColor, false).transform.rotation = rotation;

            if (!real)
            {
                door.AddComponent<FakeHomeDoor>();
                return;
            }

            _homeMarker = door.transform;
            _homeDoor = door.AddComponent<HomeDoor>();
        }

        // ─────────────────────────────────────────────────────────────────────
        // 체크포인트
        // ─────────────────────────────────────────────────────────────────────

        private CheckpointGate[] CreateCheckpoints()
        {
            CheckpointGate[] gates = new CheckpointGate[CheckpointDistances.Length];

            for (int i = 0; i < CheckpointDistances.Length; i++)
            {
                if (!_path.TryLocate(CheckpointDistances[i], out CourseSegment segment, out float local)) continue;
                gates[i] = CheckpointGate.Spawn(_world, segment.PointAt(local), segment.Yaw, segment.Width, i + 1, 1.4f);
            }

            GameObject trackerObject = new GameObject("[StageCheckpoints]");
            trackerObject.transform.SetParent(_world, false);
            _checkpoints = trackerObject.AddComponent<StageCheckpoints>();
            return gates;
        }

        // ─────────────────────────────────────────────────────────────────────
        // 타이머 · 플레이어 · HUD
        // ─────────────────────────────────────────────────────────────────────

        private void CreateTimer()
        {
            GameObject timerObject = new GameObject("[GameTimer]");
            _timer = timerObject.AddComponent<GameTimer>();
            _timer.SetDuration(RoundMinutes);
        }

        private GameObject CreatePlayer()
        {
            GameObject player = new GameObject("Player");
            player.transform.position = _l1.PointAt(8f) + Vector3.up * 0.15f;
            player.transform.rotation = Quaternion.Euler(0f, _l1.Yaw, 0f);
            player.tag = "Player";

            CharacterController controller = player.AddComponent<CharacterController>();
            controller.height = 1.7f;
            controller.radius = 0.34f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            controller.slopeLimit = 55f;
            controller.stepOffset = 0.45f;
            controller.skinWidth = 0.04f;

            DrunkMeter meter = player.AddComponent<DrunkMeter>();
            CharacterVisual visual = CharacterVisual.Build(player, CharacterVisual.Palette.Salaryman);
            DrunkPlayerController drunk = player.AddComponent<DrunkPlayerController>();
            drunk.Configure(meter, _timer, null, visual, player.transform.position);

            return player;
        }

        private void CreateCamera(Transform target)
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                GameObject cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                camera = cameraObject.AddComponent<Camera>();
                cameraObject.AddComponent<AudioListener>();
            }

            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.66f, 0.78f, 0.90f);
            camera.nearClipPlane = 0.08f;
            camera.farClipPlane = 480f;
            camera.fieldOfView = 62f;
            camera.transform.position = (target != null ? target.position : Vector3.zero) + new Vector3(0f, 2.2f, -4f);

            ThirdPersonCamera follow = camera.GetComponent<ThirdPersonCamera>();
            if (follow == null) follow = camera.gameObject.AddComponent<ThirdPersonCamera>();
            if (target != null) follow.Configure(target, target.GetComponent<DrunkMeter>());
        }

        private void CreateHud(GameObject player)
        {
            GameObject hudObject = new GameObject("[PrototypeHUD]");
            PrototypeHUD hud = hudObject.AddComponent<PrototypeHUD>();
            hud.Configure(player.GetComponent<DrunkPlayerController>(), _timer, _homeMarker, _checkpoints, _path);
        }

        // ─────────────────────────────────────────────────────────────────────
        // 장애물
        // ─────────────────────────────────────────────────────────────────────

        private void CreateDummies()
        {
            CreateDummy("Dummy_Student", _l1.SidePoint(18f, -2.2f), CharacterVisual.Palette.Student, 0.5f);
            CreateDummy("Dummy_Ajusshi", _l2.SidePoint(34f, 2.0f), CharacterVisual.Palette.Ajusshi, 2.1f);
            CreateDummy("Dummy_Night", _l3.SidePoint(60f, -2.2f), CharacterVisual.Palette.Ajusshi, 4.3f);
            CreateDummy("Dummy_Alley", _l6.SidePoint(50f, 2.4f), CharacterVisual.Palette.Student, 1.4f);
            CreateDummy("Dummy_Villa", _l12.SidePoint(24f, 1.8f), CharacterVisual.Palette.Ajusshi, 3.2f);
        }

        private void CreateDummy(string name, Vector3 position, CharacterVisual.Palette palette, float phase)
        {
            GameObject dummy = new GameObject(name);
            dummy.transform.position = position + Vector3.up * 0.05f;

            CapsuleCollider capsule = dummy.AddComponent<CapsuleCollider>();
            capsule.height = 1.7f;
            capsule.radius = 0.34f;
            capsule.center = new Vector3(0f, 0.9f, 0f);

            Rigidbody body = dummy.AddComponent<Rigidbody>();
            body.mass = 3f;
            body.linearDamping = 1.2f;
            body.angularDamping = 1.4f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

            CharacterVisual visual = CharacterVisual.Build(dummy, palette);
            PrototypeDummy dummyBehaviour = dummy.AddComponent<PrototypeDummy>();
            dummyBehaviour.Configure(visual, phase);
        }

        private void CreateStageObstacles()
        {
            // 배달 오토바이 6대 — 각자 맡은 구간의 진행 축을 따라 왕복 순환한다.
            AlleyScooter.SpawnPatrol(_world, _l2, -1.9f, 12f);
            AlleyScooter.SpawnPatrol(_world, _l3, 1.9f, 10.6f);
            AlleyScooter.SpawnPatrol(_world, _l6, -2.0f, 12.6f);
            AlleyScooter.SpawnPatrol(_world, _l9, 2.0f, 11.8f);
            AlleyScooter.SpawnPatrol(_world, _l10, -1.8f, 11.2f);
            AlleyScooter.SpawnPatrol(_world, _l12, 1.4f, 10.2f);

            // 길고양이 — 큰길보다 좁은 골목에 많다.
            AlleyCat.SpawnVisual(_world, _l1.SidePoint(30f, -2.6f), new Color(0.92f, 0.54f, 0.18f));
            AlleyCat.SpawnVisual(_world, _l3.SidePoint(74f, 2.6f), new Color(0.86f, 0.84f, 0.80f));
            AlleyCat.SpawnVisual(_world, _l4.SidePoint(12f, 2.2f), new Color(0.18f, 0.18f, 0.22f));
            AlleyCat.SpawnVisual(_world, _l5.SidePoint(13f, -2.2f), new Color(0.14f, 0.14f, 0.16f));
            AlleyCat.SpawnVisual(_world, _l8.SidePoint(15f, 2.4f), new Color(0.92f, 0.54f, 0.18f));
            AlleyCat.SpawnVisual(_world, _l11.SidePoint(52f, -2.0f), new Color(0.18f, 0.18f, 0.24f));
            AlleyCat.SpawnVisual(_world, _l13.SidePoint(7f, -1.8f), new Color(0.86f, 0.84f, 0.80f));

            // 불시 경찰 4명 — 먹자골목 1, 언덕 상권 2, 전환 골목 1
            AlleyPolice.SpawnVisual(_world, _l2.SidePoint(56f, 1.8f), _l2.Yaw + 180f, 12f, false);
            AlleyPolice.SpawnVisual(_world, _l6.SidePoint(40f, -2.0f), _l6.Yaw + 90f, 8f, false);
            AlleyPolice.SpawnVisual(_world, _l7.SidePoint(52f, 2.2f), _l7.Yaw, 0f, true);
            AlleyPolice.SpawnVisual(_world, _l11.SidePoint(60f, -1.8f), _l11.Yaw + 160f, 9f, false);
        }

        // ─────────────────────────────────────────────────────────────────────
        // 유틸
        // ─────────────────────────────────────────────────────────────────────

        private static GameObject SpawnMesh(string name, Transform parent, Mesh mesh, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);

            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            string hex = ColorUtility.ToHtmlStringRGB(color);
            renderer.sharedMaterial = PrototypeMaterials.Get($"world_{hex}", color);

            MeshCollider collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;

            return go;
        }

        private static GameObject Spawn(string name, PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Color color,
            bool withCollider = true, float emission = 0f)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = scale;

            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                string hex = ColorUtility.ToHtmlStringRGB(color);
                renderer.sharedMaterial = emission > 0f
                    ? PrototypeMaterials.GetEmissive($"world_{hex}_{emission:0.0}", color, emission)
                    : PrototypeMaterials.Get($"world_{hex}", color);
            }

            if (!withCollider)
            {
                Collider collider = go.GetComponent<Collider>();
                if (collider != null)
                {
                    collider.enabled = false;
                    UnityEngine.Object.Destroy(collider);
                }
            }

            return go;
        }
    }
}
