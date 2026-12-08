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
    /// 아무 씬(빈 씬 포함)에서 Play만 누르면 인계동 먹자골목을 옮긴 800m 밤골목 코스(약 7분),
    /// 3인칭 카메라, HUD, 플레이어, 경찰·차도·오토바이 장애물을 만든다.
    /// 코스는 CourseSegment 목록으로 정의하며, 바닥·건물·가로등·전봇대·체크포인트·횡단보도·
    /// 오토바이·경찰이 모두 구간 좌표계(Origin + Forward * 거리 + Right * 옆)로 배치되므로
    /// 90도로 꺾이거나 대각선으로 꺾인 구간에서도 진행 축을 벗어나지 않는다.
    /// 씬에 이미 DrunkPlayerController가 있으면 아무것도 만들지 않는다.
    /// 실제 씬·프리팹 작업이 시작되면 이 컴포넌트를 지우면 된다(Phase 2).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrototypeBootstrap : MonoBehaviour
    {
        // ── 코스 설계값 ─────────────────────────────────────────────────────
        private const float RoundMinutes = 7f;          // 제한시간 420초
        private const float CourseLength = 800f;
        private const float HomeDoorDistance = 795f;
        private const float Zone1End = 180f;            // 먹자골목
        private const float Zone2End = 360f;            // 인계동 대로변 횡단보도
        private const float Zone3End = 600f;            // S자 상가 골목
        private const float RampRise = 3.2f;            // 빌라촌 오르막 상승고

        private const float RoadBMouthWidth = 19f;
        private const float RoadDMouthWidth = 17f;

        // 골목 벽면 · 코너 바닥 · 차도 경계
        private const float CrosswalkBandWidth = 7.4f;    // 횡단보도 보행 띠 폭(가드레일 안쪽)
        private const float WallThickness = 0.55f;
        private const float WallSkirt = 1.4f;             // 벽 하단을 바닥 아래로 묻는 깊이
        private const float WallMaxChunk = 11f;           // 평지에서 한 토막 최대 길이
        private const float WallMaxChunkSlope = 6f;       // 오르막에서 한 토막 최대 길이
        private const float WallSampleStep = 0.12f;       // 통로 개구부 판정 간격
        private const float WallJointOverlap = 0.04f;
        private const float WallOpeningMargin = 0.04f;
        private const float RailHeight = 1.05f;
        private const float RailThickness = 0.16f;
        private const float CarLaneHalfWidth = 1.05f;     // 차체 폭 1.9m + 여유
        private const float CornerSlabMargin = 10f;
        private const float CornerSlabThickness = 0.4f;

        private static readonly float[] CheckpointDistances = { 84f, 220f, 350f, 480f, 620f, 760f };
        private static readonly float[] RoadBLanes = { -1.75f, 1.75f };
        private static readonly float[] RoadDLanes = { -6f, -2f, 2f, 6f };

        private static readonly Color[] ShopFacades =
        {
            new Color(0.17f, 0.17f, 0.21f),
            new Color(0.20f, 0.18f, 0.19f),
            new Color(0.15f, 0.18f, 0.22f),
            new Color(0.19f, 0.20f, 0.18f)
        };

        private static readonly Color[] VillaFacades =
        {
            new Color(0.22f, 0.21f, 0.20f),
            new Color(0.19f, 0.19f, 0.21f),
            new Color(0.24f, 0.22f, 0.19f)
        };

        private static readonly Color[] NeonPalette =
        {
            new Color(0.95f, 0.16f, 0.55f),
            new Color(0.25f, 0.95f, 0.90f),
            new Color(1f, 0.55f, 0.18f),
            new Color(0.55f, 0.35f, 1f),
            new Color(0.95f, 0.20f, 0.22f),
            new Color(0.35f, 1f, 0.55f)
        };

        private static readonly Color RailColor = new Color(0.33f, 0.35f, 0.39f);
        private static readonly Color TunnelColor = new Color(0.02f, 0.025f, 0.04f);
        private static readonly Color TunnelFrameColor = new Color(0.09f, 0.10f, 0.12f);
        private static readonly Color WallCapColor = new Color(0.10f, 0.11f, 0.13f);
        private static readonly Color BrickWallColor = new Color(0.27f, 0.21f, 0.18f);
        private static readonly Color StuccoWallColor = new Color(0.31f, 0.29f, 0.26f);
        private static readonly Color ConcreteWallColor = new Color(0.24f, 0.24f, 0.26f);
        private static readonly Color ShopDoorColor = new Color(0.13f, 0.14f, 0.16f);
        private static readonly Color WindowWarmColor = new Color(1f, 0.84f, 0.52f);
        private static readonly Color WindowCoolColor = new Color(0.22f, 0.28f, 0.36f);

        private static bool s_built;
        private bool _built;

        private GameTimer _timer;
        private Transform _homeMarker;
        private Transform _world;
        private StageCheckpoints _checkpoints;
        private CheckpointGate[] _gates;
        private HomeDoor _homeDoor;

        private CoursePath _path;
        private readonly List<CourseSegment> _corridors = new List<CourseSegment>();
        private readonly List<CourseSegment> _roads = new List<CourseSegment>();
        private readonly List<CourseSegment> _wallRuns = new List<CourseSegment>();    // 벽·바닥을 세울 보행 영역(차도 제외)
        private readonly List<CourseSegment> _crossings = new List<CourseSegment>();  // 횡단보도 보행 띠
        private readonly List<float[]> _roadLanes = new List<float[]>();              // 차도별 차로 오프셋
        private System.Random _rng = new System.Random(20261208);
        private int _groundIndex;
        private int _wallIndex;
        private int _railIndex;
        private int _panelIndex;
        private int _slabIndex;

        // 코스 구간 (메인 경로)
        private CourseSegment _a1, _a2, _a3, _roadB, _b1, _roadD, _b2;
        private CourseSegment _c1, _c2, _c3, _c4a, _c4b;
        private CourseSegment _e1, _e2, _e3;

        // 갈림길 샛길 (메인 경로 밖)
        private CourseSegment _fork1a, _fork1b, _fork1c, _fork2a, _fork2b;

        // 횡단보도 건너편 모퉁이
        private CourseSegment _landing;

        /// <summary>벽이 뻗는 한 줄. A→B는 벽 안쪽 면의 지면 선, Normal은 벽 두께가 향하는 바깥 방향이다.</summary>
        private struct WallLine
        {
            public Vector3 A;
            public Vector3 B;
            public Vector3 Normal;
            public float Length;
            public float Yaw;
            public float Rise;
            public Zone Area;
            public int Seed;
            public int Owner;
            public bool Rail;

            public Vector3 PointAt(float distance)
            {
                float t = Length <= 0.0001f ? 0f : Mathf.Clamp01(distance / Length);
                return Vector3.LerpUnclamped(A, B, t);
            }
        }

        private enum Zone
        {
            Market,
            Avenue,
            BackAlley,
            Villa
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

            Debug.Log($"[STUMBLE HOME] 7분(420초) 800m 밤골목 스테이지 준비 완료. 구간 {_path.Count}개, 벽면 {_wallIndex}개, 코너 바닥 {_slabIndex}개, 실시간 라이트 {CountRealtimeLights()}개. 좌상단에서 Host / Join / Solo를 선택하세요.", this);
        }

        /// <summary>달빛(디렉셔널)을 빼고 실제로 켜진 조명 수를 센다. 조명 예산(28개) 확인용.</summary>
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
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.12f, 0.14f, 0.20f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0075f;
            RenderSettings.fogColor = new Color(0.03f, 0.04f, 0.08f);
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

            directional.color = new Color(0.64f, 0.72f, 1f);
            directional.intensity = 0.62f;
            directional.shadows = LightShadows.Soft;
            directional.transform.rotation = Quaternion.Euler(38f, -32f, 0f);
        }

        private Zone ZoneAt(float distance)
        {
            if (distance < Zone1End) return Zone.Market;
            if (distance < Zone2End) return Zone.Avenue;
            if (distance < Zone3End) return Zone.BackAlley;
            return Zone.Villa;
        }

        // ─────────────────────────────────────────────────────────────────────
        // 코스 정의 (인계동 먹자골목 레퍼런스 · 800m)
        // ─────────────────────────────────────────────────────────────────────

        private void BuildCourse()
        {
            _path = new CoursePath();
            _corridors.Clear();
            _roads.Clear();
            _wallRuns.Clear();
            _crossings.Clear();
            _roadLanes.Clear();
            _rng = new System.Random(20261208);

            // 1구간 먹자골목 0~180m: 네온 골목 90m 직진 → 90도 우회전 → 대로변까지 90m
            _a1 = AddRoute(new Vector3(0f, 0f, 0f), Vector3.forward, 90f, 18f);
            _a2 = AddRoute(_a1.EndPoint, Vector3.right, 90f, 18f);

            // 2구간 대로변 180~360m: 인도 → 2차선 횡단 → 대로변 보도 100m → 4차선 횡단 → 건너편 40m
            _a3 = AddRoute(_a2.EndPoint, Vector3.right, 6f, 18f);
            _roadB = AddRoad(_a3.EndPoint, Vector3.right, 12f, 90f, RoadBLanes);
            _b1 = AddRoute(_roadB.EndPoint, Vector3.forward, 100f, 16f);
            _roadD = AddRoad(_b1.EndPoint, Vector3.forward, 22f, 110f, RoadDLanes);
            _b2 = AddRoute(_roadD.EndPoint, Vector3.forward, 40f, 16f);

            // 3구간 S자 상가 골목 360~600m: 첫 갈림길(큰길 vs 좁은 샛길) → 좌회전 → 두 번째 갈림길
            _c1 = AddRoute(_b2.EndPoint, Vector3.forward, 60f, 16f);
            _fork1a = AddBranch(_b2.EndPoint, Vector3.right, 26f, 8f);
            _fork1b = AddBranch(_fork1a.EndPoint, Vector3.forward, 60f, 8f);
            _fork1c = AddBranch(_fork1b.EndPoint, Vector3.left, 26f, 8f);

            _c2 = AddRoute(_c1.EndPoint, Vector3.forward, 40f, 16f);
            _c3 = AddRoute(_c2.EndPoint, Vector3.left, 50f, 16f);

            _c4a = AddRoute(_c3.EndPoint, Vector3.forward, 50f, 16f);
            _fork2a = AddBranch(_c3.EndPoint, new Vector3(-1f, 0f, 1f), 36f, 8f);
            _fork2b = AddBranch(_fork2a.EndPoint, Vector3.forward, 24.5f, 8f);
            _c4b = AddRoute(_c4a.EndPoint, Vector3.left, 40f, 16f);

            // 4구간 어두운 빌라촌 600~800m: 60m 직진 → 오르막 60m → 정상 80m 끝 현관문
            _e1 = AddRoute(_c4b.EndPoint, Vector3.forward, 60f, 14f);
            _e2 = AddRoute(_e1.EndPoint, Vector3.right, 60f, 14f, _e1.EndPoint.y + RampRise);
            _e3 = AddRoute(_e2.EndPoint, Vector3.forward, 80f, 14f);

            // 횡단보도 건너편 모퉁이: 4차선 로를 건넌 자리에서 바닥이 비어 허공으로 빠지던 곳
            _landing = AddBranch(new Vector3(108f, 0f, 82f), Vector3.forward, 8f, 8f);

            // 횡단보도 보행 띠: 차도 위에서 실제로 걸어 건너는 폭. 양옆은 가드레일로 막는다.
            AddCrossingBand(_roadB);
            AddCrossingBand(_roadD);

            if (Mathf.Abs(_path.TotalLength - CourseLength) > 0.5f)
            {
                Debug.LogWarning($"[STUMBLE HOME] 코스 길이가 {_path.TotalLength:0.0}m로 설계값 {CourseLength:0}m와 다릅니다.", this);
            }
        }

        private CourseSegment AddRoute(Vector3 origin, Vector3 forward, float length, float width)
        {
            return AddRoute(origin, forward, length, width, origin.y);
        }

        private CourseSegment AddRoute(Vector3 origin, Vector3 forward, float length, float width, float endGroundY)
        {
            CourseSegment segment = new CourseSegment(origin, forward, length, width, endGroundY);
            _corridors.Add(segment);
            _wallRuns.Add(segment);
            _path.Add(segment);
            return segment;
        }

        private CourseSegment AddRoad(Vector3 origin, Vector3 forward, float crossingWidth, float roadSpan, float[] lanes)
        {
            CourseSegment segment = new CourseSegment(origin, forward, crossingWidth, roadSpan, origin.y);
            _corridors.Add(segment);
            _roads.Add(segment);
            _roadLanes.Add(lanes);
            _path.Add(segment);
            return segment;
        }

        private CourseSegment AddBranch(Vector3 origin, Vector3 forward, float length, float width)
        {
            CourseSegment segment = new CourseSegment(origin, forward, length, width, origin.y);
            _corridors.Add(segment);
            _wallRuns.Add(segment);
            return segment;
        }

        /// <summary>차도 위 보행 띠. 바닥은 차도 바닥을 그대로 쓰고, 양옆 경계만 가드레일로 세운다.</summary>
        private CourseSegment AddCrossingBand(CourseSegment road)
        {
            CourseSegment band = new CourseSegment(road.Origin, road.Forward, road.Length, CrosswalkBandWidth, road.Origin.y);
            _wallRuns.Add(band);
            _crossings.Add(band);
            return band;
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
            BuildAlleyWalls();
            BuildBuildings();
            CreateCrosswalks();
            BuildStartArea();
            BuildMarketDressing();
            BuildAvenueDressing();
            BuildBackAlleyDressing();
            BuildVillaDressing();
            BuildWayfinding();
            BuildHomeEntrance();

            _gates = CreateCheckpoints();
        }

        private bool IsRoadSegment(CourseSegment segment)
        {
            for (int i = 0; i < _roads.Count; i++)
            {
                CourseSegment road = _roads[i];
                if ((road.Origin - segment.Origin).sqrMagnitude < 0.01f &&
                    (road.Forward - segment.Forward).sqrMagnitude < 0.001f)
                {
                    return true;
                }
            }

            return false;
        }

        private void CreateGround()
        {
            _groundIndex = 0;
            for (int i = 0; i < _corridors.Count; i++)
            {
                if (IsRoadSegment(_corridors[i])) continue;
                // 건너편 모퉁이는 코너 바닥 슬래브가 깔기 때문에 여기서는 생략한다(바닥 겹침 방지).
                if (IsLanding(_corridors[i])) continue;
                BuildAlleyFloor(_corridors[i]);
            }

            for (int i = 0; i < _roads.Count; i++)
            {
                BuildRoadBed(_roads[i], i == 0 ? RoadBMouthWidth : RoadDMouthWidth);
            }
        }

        private void BuildAlleyFloor(CourseSegment segment)
        {
            Color asphalt = new Color(0.16f, 0.17f, 0.20f);
            float slopeLength = Mathf.Sqrt(segment.Length * segment.Length + segment.Rise * segment.Rise);
            Quaternion rotation = segment.SlopeRotation;

            Vector3 middle = (segment.StartPoint + segment.EndPoint) * 0.5f;
            Vector3 center = middle - (rotation * Vector3.up) * 0.2f - Vector3.up * (0.002f * (_groundIndex % 8));

            GameObject ground = Spawn($"Ground_{_groundIndex}", PrimitiveType.Cube, _world, center,
                new Vector3(segment.Width + 3f, 0.4f, slopeLength), asphalt);
            ground.transform.rotation = rotation;
            _groundIndex++;
        }

        private void BuildRoadBed(CourseSegment road, float mouthWidth)
        {
            Color roadColor = new Color(0.09f, 0.09f, 0.11f);
            Color curbColor = new Color(0.24f, 0.25f, 0.28f);
            Color stripeColor = new Color(0.88f, 0.88f, 0.84f);

            float slopeLength = Mathf.Sqrt(road.Length * road.Length + road.Rise * road.Rise);
            Vector3 middle = (road.StartPoint + road.EndPoint) * 0.5f;
            Quaternion rotation = road.SlopeRotation;

            GameObject asphalt = Spawn($"Road_{_groundIndex}", PrimitiveType.Cube, _world,
                middle - (rotation * Vector3.up) * 0.2f - Vector3.up * (0.002f * (_groundIndex % 8)),
                new Vector3(road.Width, 0.4f, slopeLength), roadColor);
            asphalt.transform.rotation = rotation;
            _groundIndex++;

            // 횡단보도 흰 줄무늬: 진행 방향과 수직으로 깔린 가로 막대
            int stripes = Mathf.FloorToInt((road.Length - 1.4f) / 1.35f);
            for (int i = 0; i < stripes; i++)
            {
                float distance = 1.0f + i * 1.35f;
                Vector3 position = road.PointAt(distance) + Vector3.up * 0.031f;
                GameObject stripe = Spawn($"Road_{road.Length:0}_Stripe_{i}", PrimitiveType.Cube, _world, position,
                    new Vector3(7.4f, 0.04f, 0.58f), stripeColor, false);
                stripe.transform.rotation = road.Rotation;
            }

            // 골목 입구 쪽 보도 턱 (넘어짐 방지를 위해 콜라이더 없이 시각만)
            for (int end = 0; end <= 1; end++)
            {
                float distance = end == 0 ? 0f : road.Length;
                Vector3 position = road.PointAt(distance) + Vector3.up * 0.05f;
                GameObject curb = Spawn($"Road_{road.Length:0}_Curb_{end}", PrimitiveType.Cube, _world, position,
                    new Vector3(mouthWidth, 0.12f, 0.4f), curbColor, false);
                curb.transform.rotation = road.Rotation;
            }

            // 차도 양옆 경계는 BuildAlleyWalls가 가드레일로 세운다(예전의 투명 벽은 없앴다).

            // 차도 너머 배경 건물 실루엣
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 backdropPosition = road.PointAt(road.Length * 0.5f) + road.Right * (side * (road.Width * 0.5f + 6f)) + Vector3.up * 6f;
                GameObject backdrop = Spawn($"Road_{road.Length:0}_Backdrop_{side}", PrimitiveType.Cube, _world, backdropPosition,
                    new Vector3(12f, 12f, road.Length + 8f), new Color(0.13f, 0.14f, 0.18f));
                backdrop.transform.rotation = road.Rotation;
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // 골목 벽면 · 코너 바닥 · 차도 경계
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// 보행 영역(구간 사각형) 합집합의 경계에 벽을 연속으로 세운다.
        /// 사이드 벽 두 줄과 시작·끝 단면까지 모두 같은 규칙으로 세우기 때문에,
        /// 코너의 바깥 모퉁이도 계단 모양으로 자동으로 닫히고 다른 구간과 겹치는
        /// 자리(갈림길 입구·코너 연결부·횡단보도 진입부)만 정확히 터진다.
        /// </summary>
        private void BuildAlleyWalls()
        {
            _wallIndex = 0;
            _railIndex = 0;
            _panelIndex = 0;

            for (int i = 0; i < _wallRuns.Count; i++)
            {
                CourseSegment segment = _wallRuns[i];
                Zone zone = ZoneOf(segment);
                bool rail = IsCrossingBand(segment);

                for (int side = -1; side <= 1; side += 2)
                {
                    BuildWallLine(SideWallLine(segment, side, zone, i, rail));
                }

                BuildWallLine(CapWallLine(segment, true, zone, i, rail));
                BuildWallLine(CapWallLine(segment, false, zone, i, rail));
            }

            // 차도는 벽이 아니라 난간과 터널 입구로 막는다.
            for (int i = 0; i < _roads.Count; i++)
            {
                CourseSegment road = _roads[i];
                BuildWallLine(RoadCurbLine(road, true, i));
                BuildWallLine(RoadCurbLine(road, false, i));
                BuildRoadBarrier(road, -1);
                BuildRoadBarrier(road, 1);
            }
        }

        private WallLine SideWallLine(CourseSegment segment, int side, Zone zone, int owner, bool rail)
        {
            WallLine line;
            line.A = segment.SidePoint(0f, side * segment.Width * 0.5f);
            line.B = segment.SidePoint(segment.Length, side * segment.Width * 0.5f);
            line.Normal = segment.Right * side;
            line.Length = segment.Length;
            line.Yaw = segment.Yaw;
            line.Rise = line.B.y - line.A.y;
            line.Area = zone;
            line.Seed = owner * 8 + (side > 0 ? 3 : 5);
            line.Owner = owner;
            line.Rail = rail;
            return line;
        }

        private WallLine CapWallLine(CourseSegment segment, bool atStart, Zone zone, int owner, bool rail)
        {
            float distance = atStart ? 0f : segment.Length;

            WallLine line;
            line.A = segment.SidePoint(distance, -segment.Width * 0.5f);
            line.B = segment.SidePoint(distance, segment.Width * 0.5f);
            line.Normal = atStart ? -segment.Forward : segment.Forward;
            line.Length = segment.Width;
            line.Yaw = Mathf.Atan2(segment.Right.x, segment.Right.z) * Mathf.Rad2Deg;
            line.Rise = 0f;
            line.Area = zone;
            line.Seed = owner * 8 + (atStart ? 1 : 7);
            line.Owner = owner;
            line.Rail = rail;
            return line;
        }

        /// <summary>차도의 긴 변(보도 쪽 연석). 차가 지나가는 차도 끝은 BuildRoadBarrier가 막는다.</summary>
        private WallLine RoadCurbLine(CourseSegment road, bool atStart, int index)
        {
            float distance = atStart ? 0f : road.Length;

            WallLine line;
            line.A = road.SidePoint(distance, -road.Width * 0.5f);
            line.B = road.SidePoint(distance, road.Width * 0.5f);
            line.Normal = atStart ? -road.Forward : road.Forward;
            line.Length = road.Width;
            line.Yaw = Mathf.Atan2(road.Right.x, road.Right.z) * Mathf.Rad2Deg;
            line.Rise = 0f;
            line.Area = ZoneOf(road);
            line.Seed = 500 + index * 8 + (atStart ? 1 : 7);
            line.Owner = -1;
            line.Rail = true;
            return line;
        }

        private void BuildWallLine(WallLine line)
        {
            if (line.Length < 0.1f) return;

            int steps = Mathf.Max(1, Mathf.CeilToInt(line.Length / WallSampleStep));
            float step = line.Length / steps;
            int runStart = -1;

            for (int i = 0; i <= steps; i++)
            {
                bool opening = i < steps && IsPassageOpening(line, (i + 0.5f) * step);

                if (!opening)
                {
                    if (runStart < 0) runStart = i;
                    continue;
                }

                if (runStart >= 0)
                {
                    BuildWallSpan(line, runStart * step, i * step);
                    runStart = -1;
                }
            }

            if (runStart >= 0) BuildWallSpan(line, runStart * step, line.Length);
        }

        /// <summary>벽 두께 안쪽이 다른 보행 영역·차도와 겹치거나 차가 지나가는 차로면 그 자리는 뚫는다.</summary>
        private bool IsPassageOpening(WallLine line, float distance)
        {
            Vector3 inner = line.PointAt(distance);

            for (int t = 0; t <= 2; t++)
            {
                Vector3 point = inner + line.Normal * (WallThickness * 0.5f * t);
                if (InsideWalkable(point, WallOpeningMargin, line.Owner)) return true;
                if (!line.Rail && InsideRoad(point)) return true;
                if (line.Rail && IsCarLane(point)) return true;
            }

            return false;
        }

        /// <summary>차량이 지나가는 차로 띠 안인지. 난간이 차를 가로지르지 않게 띠마다 터 둔다.</summary>
        private bool IsCarLane(Vector3 point)
        {
            for (int i = 0; i < _roads.Count; i++)
            {
                CourseSegment road = _roads[i];
                float along = road.SignedDistance(point);
                if (along < -1.5f || along > road.Length + 1.5f) continue;

                float[] lanes = _roadLanes[i];
                for (int l = 0; l < lanes.Length; l++)
                {
                    if (Mathf.Abs(along - (road.Length * 0.5f + lanes[l])) <= CarLaneHalfWidth) return true;
                }
            }

            return false;
        }

        private bool InsideWalkable(Vector3 point, float expand, int skip)
        {
            for (int i = 0; i < _wallRuns.Count; i++)
            {
                if (i == skip) continue;
                if (_wallRuns[i].Contains(point, expand)) return true;
            }

            return false;
        }

        private bool InsideRoad(Vector3 point)
        {
            for (int i = 0; i < _roads.Count; i++)
            {
                if (_roads[i].Contains(point)) return true;
            }

            return false;
        }

        private void BuildWallSpan(WallLine line, float from, float to)
        {
            float length = to - from;
            if (length <= 0.02f) return;

            if (line.Rail)
            {
                BuildRailSpan(line, from, to);
                return;
            }

            float maxChunk = Mathf.Abs(line.Rise) > 0.01f ? WallMaxChunkSlope : WallMaxChunk;
            int chunks = Mathf.Max(1, Mathf.CeilToInt(length / maxChunk));
            float chunkLength = length / chunks;
            float pitch = -Mathf.Atan2(line.Rise, Mathf.Max(0.01f, line.Length)) * Mathf.Rad2Deg;
            Quaternion rotation = Quaternion.Euler(pitch, line.Yaw, 0f);
            Vector3 up = rotation * Vector3.up;

            for (int i = 0; i < chunks; i++)
            {
                float middle = from + chunkLength * (i + 0.5f);
                int key = Mathf.Abs(Mathf.RoundToInt(middle * 10f));
                float height = WallHeight(line.Area, line.Seed, key);
                float total = height + WallSkirt;
                Vector3 center = line.PointAt(middle) + up * (total * 0.5f - WallSkirt) + line.Normal * (WallThickness * 0.5f);

                GameObject wall = Spawn($"Wall_{_wallIndex}", PrimitiveType.Cube, _world, center,
                    new Vector3(WallThickness, total, chunkLength + WallJointOverlap),
                    WallColor(line.Area, line.Seed, key));
                wall.transform.rotation = rotation;
                _wallIndex++;

                if (height < 3.05f)
                {
                    GameObject cap = Spawn($"WallCap_{_wallIndex}", PrimitiveType.Cube, _world,
                        center + up * (total * 0.5f + 0.06f),
                        new Vector3(WallThickness + 0.18f, 0.12f, chunkLength + 0.10f), WallCapColor, false);
                    cap.transform.rotation = rotation;
                }

                DressWall(line, middle, chunkLength, height, key);
            }

            // 모퉁이에서 옆 벽과 만나는 자리. 0.55m 대각선 틈으로 허공이 보이지 않게 기둥으로 메운다.
            if (from <= 0.005f) BuildWallCorner(line, 0f);
            if (to >= line.Length - 0.005f) BuildWallCorner(line, line.Length);
        }

        private void BuildWallCorner(WallLine line, float distance)
        {
            int key = Mathf.Abs(Mathf.RoundToInt(distance * 10f));
            float height = WallHeight(line.Area, line.Seed, key);
            float total = height + WallSkirt;
            Vector3 center = line.PointAt(distance) + line.Normal * (WallThickness * 0.5f) + Vector3.up * (total * 0.5f - WallSkirt);

            GameObject post = Spawn($"WallCorner_{_wallIndex}", PrimitiveType.Cube, _world, center,
                new Vector3(WallThickness, total, WallThickness), WallColor(line.Area, line.Seed, key));
            post.transform.rotation = Quaternion.Euler(0f, line.Yaw, 0f);
            _wallIndex++;
        }

        /// <summary>구역마다 다른 얼굴을 붙인다. 먹자골목·이면도로는 네온 간판, 빌라촌은 창문과 대문.</summary>
        private void DressWall(WallLine line, float middle, float length, float height, int key)
        {
            if (length < 2.4f || height < 2.55f) return;

            float pick = Hash01(line.Seed, key);

            if (line.Area == Zone.Villa)
            {
                if (height > 4.4f)
                {
                    int windows = length > 7f ? 2 : 1;
                    for (int i = 0; i < windows; i++)
                    {
                        float offset = windows == 1 ? 0f : (i == 0 ? -length * 0.24f : length * 0.24f);
                        bool lit = Hash01(line.Seed + i * 3, key) > 0.4f;
                        WallPanel(line, middle + offset, 3.35f + (i % 2) * 1.55f, 1.2f, 0.95f,
                            lit ? WindowWarmColor : WindowCoolColor, lit ? 1.6f : 0f);
                    }
                }
                else if (pick > 0.5f)
                {
                    WallPanel(line, middle, 1.06f, 1.6f, 2.12f, ShopDoorColor, 0f);
                }

                return;
            }

            if (pick > 0.66f)
            {
                Color neon = NeonPalette[(line.Seed + key) % NeonPalette.Length];
                WallPanel(line, middle, height - 0.52f, Mathf.Min(length - 1.2f, 4.8f), 0.46f, neon, 2.4f);
            }
            else if (pick > 0.44f)
            {
                WallPanel(line, middle, 1.15f, Mathf.Min(length - 1.4f, 3.4f), 2.3f, ShopDoorColor, 0f);
            }

            if (line.Area == Zone.Avenue && pick < 0.2f)
            {
                WallPanel(line, middle, 3.9f, 0.5f, 2.1f, new Color(0.82f, 0.90f, 1f), 1.8f);
            }
        }

        /// <summary>벽면에 붙는 것(간판·창문·셔터). 벽 두께의 절반만큼만 골목 안쪽으로 나오게 붙인다.</summary>
        private void WallPanel(WallLine line, float distance, float centerY, float length, float height, Color color, float emission)
        {
            Vector3 position = line.PointAt(distance) - line.Normal * 0.03f + Vector3.up * centerY;
            GameObject panel = Spawn($"WallPanel_{_panelIndex}", PrimitiveType.Cube, _world, position,
                new Vector3(0.10f, height, Mathf.Max(0.3f, length)), color, false, emission);
            panel.transform.rotation = Quaternion.Euler(0f, line.Yaw, 0f);
            _panelIndex++;
        }

        /// <summary>횡단보도 양옆·차도 가장자리 가드레일. 콜라이더는 펜스 전체를 덮는 얇은 상자로 둔다.</summary>
        private void BuildRailSpan(WallLine line, float from, float to)
        {
            float length = to - from;
            if (length < 0.25f) return;

            float middle = (from + to) * 0.5f;
            Quaternion rotation = Quaternion.Euler(0f, line.Yaw, 0f);
            Vector3 basePoint = line.PointAt(middle) + line.Normal * (RailThickness * 0.5f);

            GameObject blocker = Spawn($"Rail_{_railIndex}", PrimitiveType.Cube, _world,
                basePoint + Vector3.up * (RailHeight * 0.5f),
                new Vector3(RailThickness, RailHeight, length), RailColor);
            blocker.transform.rotation = rotation;

            Renderer blockerRenderer = blocker.GetComponent<Renderer>();
            if (blockerRenderer != null) blockerRenderer.enabled = false;

            for (int bar = 0; bar < 2; bar++)
            {
                float height = bar == 0 ? 0.52f : 0.99f;
                GameObject rail = Spawn($"RailBar_{_railIndex}_{bar}", PrimitiveType.Cube, _world,
                    basePoint + Vector3.up * height, new Vector3(0.08f, 0.08f, length), RailColor, false);
                rail.transform.rotation = rotation;
            }

            int posts = Mathf.Max(2, Mathf.RoundToInt(length / 2.4f) + 1);
            for (int i = 0; i < posts; i++)
            {
                float t = posts <= 1 ? 0.5f : (float)i / (posts - 1);
                float distance = Mathf.Lerp(from + 0.08f, to - 0.08f, t);
                GameObject post = Spawn($"RailPost_{_railIndex}_{i}", PrimitiveType.Cube, _world,
                    line.PointAt(distance) + line.Normal * (RailThickness * 0.5f) + Vector3.up * (RailHeight * 0.5f),
                    new Vector3(0.10f, RailHeight, 0.10f), RailColor, false);
                post.transform.rotation = rotation;
            }

            _railIndex++;
        }

        /// <summary>차도 끝(차가 나타나고 사라지는 지점)의 터널 입구. 차는 그대로 지나가고 사람만 막힌다.</summary>
        private void BuildRoadBarrier(CourseSegment road, int end)
        {
            float half = road.Width * 0.5f;
            Vector3 center = road.PointAt(road.Length * 0.5f) + road.Right * (end * half);
            Quaternion rotation = Quaternion.Euler(0f, road.Yaw, 0f);
            float span = road.Length + 1f;
            string tag = $"{road.Length:0}_{(end > 0 ? "P" : "N")}";

            GameObject mouth = Spawn($"TunnelMouth_{tag}", PrimitiveType.Cube, _world,
                center + road.Right * (end * 0.32f) + Vector3.up * 1.7f,
                new Vector3(0.64f, 3.4f, span), TunnelColor);
            mouth.transform.rotation = rotation;

            for (int s = -1; s <= 1; s += 2)
            {
                GameObject post = Spawn($"TunnelPost_{tag}_{s}", PrimitiveType.Cube, _world,
                    center + road.Forward * (s * (road.Length * 0.5f + 0.45f)) + road.Right * (end * 0.45f) + Vector3.up * 2f,
                    new Vector3(0.9f, 4f, 0.9f), TunnelFrameColor);
                post.transform.rotation = rotation;
            }

            GameObject beam = Spawn($"TunnelBeam_{tag}", PrimitiveType.Cube, _world,
                center + road.Right * (end * 0.45f) + Vector3.up * 3.8f,
                new Vector3(0.9f, 0.5f, span + 1f), TunnelFrameColor, false);
            beam.transform.rotation = rotation;

            GameObject warning = Spawn($"TunnelStripe_{tag}", PrimitiveType.Cube, _world,
                center + road.Right * (end * 0.02f) + Vector3.up * 2.62f,
                new Vector3(0.08f, 0.2f, span - 1.6f), new Color(1f, 0.66f, 0.16f), false, 2.2f);
            warning.transform.rotation = rotation;
        }

        /// <summary>
        /// 구간이 끝나는 모든 지점에 정사각 코너 바닥을 깐다. L·S자 코너에서 두 바닥이
        /// 맞닿지 않아 생기던 삼각 틈을 덮어, 코너를 돌다 바닥 사이로 빠지는 곳을 없앤다.
        /// </summary>
        private void BuildCornerSlabs()
        {
            List<Vector3> points = new List<Vector3>();
            List<float> widths = new List<float>();

            for (int i = 0; i < _wallRuns.Count; i++)
            {
                CourseSegment segment = _wallRuns[i];
                AddCornerSlab(points, widths, segment.StartPoint, segment.Width);
                AddCornerSlab(points, widths, segment.EndPoint, segment.Width);
            }

            Color floorColor = new Color(0.16f, 0.17f, 0.20f);

            for (int i = 0; i < points.Count; i++)
            {
                float side = widths[i] + CornerSlabMargin;
                float top = SlabGround(points[i], side) - 0.02f;
                Vector3 center = new Vector3(points[i].x, top - CornerSlabThickness * 0.5f, points[i].z);
                Spawn($"CornerSlab_{_slabIndex}", PrimitiveType.Cube, _world, center,
                    new Vector3(side, CornerSlabThickness, side), floorColor);
                _slabIndex++;
            }
        }

        /// <summary>슬래브 발자국 아래 보행 영역의 가장 낮은 지면. 오르막 코너에서 슬래브가 길을 막지 않게 한다.</summary>
        private float SlabGround(Vector3 point, float side)
        {
            float lowest = point.y;
            bool found = false;
            float half = side * 0.5f;

            for (int i = 0; i < _wallRuns.Count; i++)
            {
                CourseSegment segment = _wallRuns[i];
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

        private Zone ZoneOf(CourseSegment segment)
        {
            return ZoneAt(_path.DistanceAt(segment.PointAt(segment.Length * 0.5f)));
        }

        private bool IsCrossingBand(CourseSegment segment)
        {
            for (int i = 0; i < _crossings.Count; i++)
            {
                if ((_crossings[i].Origin - segment.Origin).sqrMagnitude < 0.01f &&
                    (_crossings[i].Forward - segment.Forward).sqrMagnitude < 0.001f)
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsLanding(CourseSegment segment)
        {
            return (_landing.Origin - segment.Origin).sqrMagnitude < 0.01f &&
                   (_landing.Forward - segment.Forward).sqrMagnitude < 0.001f;
        }

        /// <summary>구역별 벽 높이. 2.6m 담벼락부터 7m 상가 벽면까지 이어 붙인다.</summary>
        private static float WallHeight(Zone zone, int seed, int key)
        {
            float h = Hash01(seed, key);

            switch (zone)
            {
                case Zone.Market:
                    return key % 4 == 0 ? 5.0f + h * 1.8f : 2.95f + h * 0.45f;
                case Zone.Avenue:
                    return 4.6f + h * 2.2f;
                case Zone.BackAlley:
                    return key % 3 == 0 ? 4.8f + h * 1.4f : 3.15f + h * 0.65f;
                default:
                    return key % 3 == 1 ? 5.6f + h * 1.6f : 2.6f + h * 0.25f;
            }
        }

        private static Color WallColor(Zone zone, int seed, int key)
        {
            int pick = Mathf.Abs(seed * 7 + key);

            switch (zone)
            {
                case Zone.Villa:
                    return pick % 3 == 0 ? BrickWallColor : pick % 3 == 1 ? ConcreteWallColor : StuccoWallColor;
                case Zone.Avenue:
                    return pick % 2 == 0 ? new Color(0.19f, 0.20f, 0.23f) : new Color(0.16f, 0.18f, 0.21f);
                default:
                    return ShopFacades[pick % ShopFacades.Length];
            }
        }

        /// <summary>구간·자리마다 같은 값이 나오는 0~1 해시. 맵 모양이 실행마다 달라지지 않게 쓴다.</summary>
        private static float Hash01(int a, int b)
        {
            unchecked
            {
                int h = a * 73856093 ^ b * 19349663 ^ 83492791;
                h ^= h >> 13;
                h *= 1274126177;
                h ^= h >> 16;
                return (h & 0x7fffffff) / 2147483647f;
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // 건물
        // ─────────────────────────────────────────────────────────────────────

        private void BuildBuildings()
        {
            for (int i = 0; i < _corridors.Count; i++)
            {
                CourseSegment segment = _corridors[i];
                if (IsRoadSegment(segment)) continue;

                float midDistance = _path.DistanceAt(segment.PointAt(segment.Length * 0.5f));
                BuildSegmentBuildings(segment, ZoneAt(midDistance), i);
            }
        }

        private void BuildSegmentBuildings(CourseSegment segment, Zone zone, int seed)
        {
            float cursor = 5f;
            int index = 0;

            while (cursor < segment.Length - 9f && index < 60)
            {
                float blockLength = Mathf.Min(Rng(9f, 15f), segment.Length - 6f - cursor);
                if (blockLength < 6f) break;

                for (int side = -1; side <= 1; side += 2)
                {
                    float depth = segment.Width < 10f ? Rng(7f, 9f) : Rng(9f, 11.5f);
                    float height = zone == Zone.Avenue ? Rng(10f, 15f) : zone == Zone.Villa ? Rng(9f, 13f) : Rng(7f, 12f);

                    float lateral = side * (0.5f * segment.Width + 1.2f + depth * 0.5f);
                    Vector3 center = segment.SidePoint(cursor + blockLength * 0.5f, lateral);
                    if (OverlapsCorridor(center, segment.Yaw, blockLength, depth, 0.6f)) continue;

                    SpawnBuilding(segment, zone, center, blockLength, depth, height, index, side, seed);
                }

                cursor += blockLength + Rng(1.1f, 2.4f);
                index++;
            }
        }

        private void SpawnBuilding(CourseSegment segment, Zone zone, Vector3 center, float length, float depth, float height,
            int index, int side, int seed)
        {
            float groundY = center.y;
            Color[] palette = zone == Zone.Villa ? VillaFacades : ShopFacades;
            Color facade = palette[(index + seed + (side > 0 ? 1 : 0)) % palette.Length];
            Quaternion rotation = Quaternion.Euler(0f, segment.Yaw, 0f);

            // 건물 하단을 지면 아래로 1m 묻어 오르막·모퉁이에서도 뜨지 않게 한다.
            GameObject body = Spawn($"Bld_{seed}_{index}_{side}", PrimitiveType.Cube, _world,
                new Vector3(center.x, groundY - 1f + (height + 2f) * 0.5f, center.z),
                new Vector3(depth, height + 2f, length), facade);
            body.transform.rotation = rotation;

            GameObject lip = Spawn($"Roof_{seed}_{index}_{side}", PrimitiveType.Cube, _world,
                new Vector3(center.x, groundY + height + 0.25f, center.z),
                new Vector3(depth + 0.5f, 0.5f, length + 0.5f), new Color(0.11f, 0.12f, 0.15f), false);
            lip.transform.rotation = rotation;

            Vector3 faceOffset = -side * segment.Right * (depth * 0.5f + 0.06f);
            int windows = 1 + (index + seed) % 3;

            for (int w = 0; w < windows; w++)
            {
                float windowY = groundY + 2.6f + w * 2.1f;
                if (windowY > groundY + height - 1.4f) break;

                float along = (w % 2 == 0 ? 0.22f : -0.24f) * length;
                Vector3 windowPosition = center + faceOffset + segment.Forward * along;
                windowPosition.y = windowY;

                bool lit = (index + w + seed) % 3 != 0;
                Color windowColor = lit ? new Color(1f, 0.84f, 0.52f) : new Color(0.30f, 0.40f, 0.60f);

                GameObject window = Spawn($"Win_{seed}_{index}_{side}_{w}", PrimitiveType.Cube, _world, windowPosition,
                    new Vector3(0.10f, 1.05f, 1.35f), windowColor, false, lit ? 1.7f : 0f);
                window.transform.rotation = rotation;
            }

            if ((zone == Zone.Market || zone == Zone.BackAlley) && (index + seed) % 2 == 0)
            {
                Color neon = NeonPalette[(index + seed) % NeonPalette.Length];
                Vector3 signPosition = center + faceOffset;
                signPosition.y = groundY + 3.0f;

                GameObject neonSign = Spawn($"Neon_{seed}_{index}_{side}", PrimitiveType.Cube, _world, signPosition,
                    new Vector3(0.12f, 0.55f, length * 0.72f), neon, false, 2.4f);
                neonSign.transform.rotation = rotation;
            }

            if (zone == Zone.Villa)
            {
                Vector3 unitPosition = center + faceOffset + segment.Forward * (length * 0.30f);
                unitPosition.y = groundY + 3.6f;
                GameObject airConditioner = Spawn($"AC_{seed}_{index}_{side}", PrimitiveType.Cube, _world, unitPosition,
                    new Vector3(0.46f, 0.52f, 0.72f), new Color(0.58f, 0.59f, 0.61f), false);
                airConditioner.transform.rotation = rotation;

                Vector3 railPosition = center + faceOffset + segment.Forward * (-length * 0.22f);
                railPosition.y = groundY + 4.6f;
                GameObject rail = Spawn($"Balcony_{seed}_{index}_{side}", PrimitiveType.Cube, _world, railPosition,
                    new Vector3(0.08f, 0.9f, 1.9f), new Color(0.36f, 0.37f, 0.39f), false);
                rail.transform.rotation = rotation;
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // 구간별 소품 · 조명
        // ─────────────────────────────────────────────────────────────────────

        private void BuildStartArea()
        {
            Color wallColor = new Color(0.13f, 0.14f, 0.17f);

            GameObject wall = Spawn("StartWall", PrimitiveType.Cube, _world, new Vector3(0f, 3.2f, -4.5f),
                new Vector3(20f, 6.4f, 1.2f), wallColor);
            wall.transform.rotation = Quaternion.identity;

            GameObject step = Spawn("StartStep", PrimitiveType.Cube, _world, new Vector3(0f, 0.04f, -1.4f),
                new Vector3(4.2f, 0.1f, 1.6f), new Color(0.30f, 0.31f, 0.34f), false);
            step.transform.rotation = Quaternion.identity;
        }

        private void BuildMarketDressing()
        {
            // 포차 (A1 왼쪽)
            BuildPocha(_a1.SidePoint(14f, -5.4f), _a1.Yaw);
            SpawnPointLight(_world, "PochaLight", _a1.SidePoint(14f, -4.2f) + Vector3.up * 2.3f,
                new Color(1f, 0.62f, 0.28f), 3.2f, 11f);

            // 술집 네온 (A1 오른쪽)
            SpawnNeonPanel("BarSign", _a1.SidePoint(26f, 8.9f), _a1.Yaw, new Color(0.95f, 0.16f, 0.55f), 0.25f, 1.4f, 3.6f);
            SpawnPointLight(_world, "BarSignLight", _a1.SidePoint(26f, 6.6f) + Vector3.up * 3.3f,
                new Color(1f, 0.30f, 0.65f), 3f, 10f);

            // 편의점 (A1 왼쪽)
            SpawnNeonPanel("Store_A", _a1.SidePoint(42f, -8.9f), _a1.Yaw, new Color(0.35f, 0.95f, 0.9f), 0.30f, 3.2f, 5.4f);
            SpawnPointLight(_world, "StoreLight_A", _a1.SidePoint(42f, -6.8f) + Vector3.up * 2.6f,
                new Color(0.4f, 1f, 0.92f), 3.2f, 12f);

            // 골목 네온 간판 줄
            BuildNeonRow(_a1, 34f, 84f, 11f, 1);
            BuildNeonRow(_a2, 8f, 84f, 11f, 2);

            // 코너 상가 불빛 (90도 우회전 지점)
            SpawnNeonPanel("CornerStore", _a2.SidePoint(4f, 8.9f), _a2.Yaw, new Color(1f, 0.55f, 0.18f), 0.30f, 3.0f, 5.0f);
            SpawnPointLight(_world, "CornerStoreLight", _a2.SidePoint(4f, 6.8f) + Vector3.up * 2.8f,
                new Color(1f, 0.72f, 0.42f), 3f, 11f);

            // 바닥 소품
            ScatterProps(_a1, 8f, 86f, 9f, 1);
            ScatterProps(_a2, 6f, 86f, 9f, 2);
            for (int i = 0; i < 6; i++)
            {
                float distance = 12f + i * 13f;
                PrototypeProps.Puddle(_world, _a1.SidePoint(distance, Rng(-3.4f, 3.4f)), Rng(0.9f, 1.6f));
            }

            // 출발 지점 근처 가로등 2개 (실제 조명은 1개만)
            SpawnStreetLamp(_a1, 30f, 1, true);
            SpawnStreetLamp(_a2, 24f, 1, false);
            SpawnStreetLamp(_a2, 62f, -1, false);
        }

        private void BuildAvenueDressing()
        {
            // 2차선 횡단보도 앞 인도
            SpawnStreetLamp(_a3, 3f, 1, true);
            SpawnCone(_a3.SidePoint(3f, 6.2f), _a3.Yaw);
            SpawnCone(_a3.SidePoint(3f, -6.4f), _a3.Yaw);

            // 대로변 보도 (B1)
            SpawnStreetLamp(_b1, 30f, 1, true);
            SpawnStreetLamp(_b1, 74f, -1, false);
            SpawnStreetLamp(_b1, 62f, -1, false);

            // 가로수 — 차도 쪽(서쪽)은 도로와 겹치므로 동쪽 보도에만 세운다.
            for (float distance = 12f; distance < _b1.Length - 8f; distance += 22f)
            {
                SpawnTree(_b1.SidePoint(distance, 6.4f));
            }

            // 4차선 횡단보도 앞 보도
            SpawnStreetLamp(_b2, 12f, 1, false);
            SpawnStreetLamp(_b2, 30f, 1, true);

            // 쓰레기·콘·웅덩이
            PrototypeProps.TrashPile(_world, _b1.SidePoint(58f, 6.2f), _b1.Yaw, 3);
            SpawnCone(_b2.SidePoint(4f, 6.0f), _b2.Yaw);
            for (int i = 0; i < 5; i++)
            {
                PrototypeProps.Puddle(_world, _b1.SidePoint(18f + i * 18f, Rng(-4f, 4f)), Rng(1.0f, 1.8f));
            }
        }

        private void BuildBackAlleyDressing()
        {
            // 첫 갈림길: 큰길(경찰 순찰) 쪽
            SpawnStreetLamp(_c1, 10f, 1, true);

            // 첫 갈림길: 좁은 샛길(고양이·쓰레기봉투) 쪽
            SpawnStreetLamp(_fork1b, 20f, 1, true);
            PrototypeProps.TrashPile(_world, _fork1a.SidePoint(12f, 2.4f), _fork1a.Yaw, 4);
            PrototypeProps.TrashPile(_world, _fork1b.SidePoint(34f, -2.4f), _fork1b.Yaw, 3);
            PrototypeProps.TrashPile(_world, _fork1c.SidePoint(8f, 2.2f), _fork1c.Yaw, 5);

            // S자 골목 상가
            BuildNeonRow(_c1, 10f, 52f, 12f, 3);
            BuildNeonRow(_c2, 6f, 34f, 11f, 4);
            BuildNeonRow(_c3, 10f, 44f, 12f, 5);

            SpawnNeonPanel("Store_C", _c2.SidePoint(20f, -7.9f), _c2.Yaw, new Color(0.35f, 0.95f, 0.9f), 0.30f, 3.2f, 5.2f);
            SpawnPointLight(_world, "StoreLight_C", _c2.SidePoint(20f, -5.8f) + Vector3.up * 2.6f,
                new Color(0.4f, 1f, 0.92f), 3f, 12f);

            SpawnStreetLamp(_c2, 30f, 1, false);
            SpawnStreetLamp(_c3, 24f, -1, true);
            SpawnStreetLamp(_c4a, 28f, 1, true);
            SpawnStreetLamp(_c4b, 20f, -1, false);

            // 꺾이는 모퉁이 볼록거울
            PrototypeProps.CornerMirror(_world, _c3.SidePoint(4f, 6.6f), _c3.Yaw - 90f);
            PrototypeProps.CornerMirror(_world, _c4a.SidePoint(4f, 6.6f), _c4a.Yaw + 90f);

            // 두 번째 갈림길 샛길(대각선 지름길)
            SpawnStreetLamp(_fork2b, 12f, 1, true);
            PrototypeProps.TrashPile(_world, _fork2a.SidePoint(20f, -2.2f), _fork2a.Yaw, 3);

            ScatterProps(_c1, 8f, 54f, 10f, 3);
            ScatterProps(_c2, 6f, 36f, 10f, 4);
            ScatterProps(_c3, 8f, 44f, 10f, 5);
            ScatterProps(_c4a, 8f, 42f, 10f, 6);

            for (int i = 0; i < 8; i++)
            {
                float distance = 10f + i * 12f;
                if (distance > _c2.Length - 6f) break;
                PrototypeProps.Puddle(_world, _c2.SidePoint(distance, Rng(-3.2f, 3.2f)), Rng(0.9f, 1.7f));
            }
        }

        private void BuildVillaDressing()
        {
            // 전봇대 + 전선 (빌라촌)
            BuildUtilityLine(_e1, 10f, _e1.Length - 8f);
            BuildUtilityLine(_e3, 10f, _e3.Length - 14f);

            SpawnStreetLamp(_e1, 18f, -1, true);
            SpawnStreetLamp(_e3, 50f, 1, false);

            // 분리수거함
            PrototypeProps.TrashPile(_world, _e1.SidePoint(46f, 5.4f), _e1.Yaw, 4);
            PrototypeProps.TrashPile(_world, _e3.SidePoint(26f, -5.0f), _e3.Yaw, 3);

            // 오르막 난간
            for (float distance = 4f; distance < _e2.Length; distance += 6f)
            {
                Vector3 postPosition = _e2.SidePoint(distance, 6.2f);
                GameObject post = Spawn($"RampRail_{distance:0}", PrimitiveType.Cylinder, _world,
                    postPosition + Vector3.up * 0.5f, new Vector3(0.10f, 0.5f, 0.10f), new Color(0.32f, 0.33f, 0.36f), false);
                post.transform.rotation = Quaternion.identity;
            }

            Vector3 railStart = _e2.SidePoint(4f, 6.2f) + Vector3.up * 0.95f;
            Vector3 railEnd = _e2.SidePoint(_e2.Length, 6.2f) + Vector3.up * 0.95f;
            PrototypeProps.Wire(_world, railStart, railEnd, 0f);

            // 어두운 골목의 희미한 간판 2개
            SpawnNeonPanel("VillaSign_A", _e1.SidePoint(30f, 6.9f), _e1.Yaw, new Color(0.95f, 0.55f, 0.25f), 0.14f, 0.7f, 2.2f);
            SpawnNeonPanel("VillaSign_B", _e3.SidePoint(36f, -6.9f), _e3.Yaw, new Color(0.55f, 0.75f, 1f), 0.14f, 0.6f, 2.0f);

            ScatterProps(_e1, 10f, 52f, 12f, 7);
            ScatterProps(_e3, 12f, 72f, 12f, 8);
        }

        private void BuildUtilityLine(CourseSegment segment, float from, float to)
        {
            float step = Mathf.Max(8f, to - from) / Mathf.Max(1, Mathf.RoundToInt((to - from) / 16f));
            Vector3 previousTop = Vector3.zero;
            bool hasPrevious = false;

            for (float distance = from; distance <= to + 0.01f; distance += step)
            {
                float side = ((int)(distance / step) % 2 == 0) ? 1f : -1f;
                Vector3 poleBase = segment.SidePoint(distance, side * (segment.Width * 0.5f - 0.9f));
                PrototypeProps.UtilityPole(_world, poleBase, segment.Yaw, 6.6f);

                Vector3 top = poleBase + Vector3.up * 6.25f;
                if (hasPrevious) PrototypeProps.Wire(_world, previousTop, top, 0.55f);
                previousTop = top;
                hasPrevious = true;
            }
        }

        private void BuildPocha(Vector3 position, float yaw)
        {
            GameObject root = new GameObject("Pocha");
            root.transform.SetParent(_world, false);
            root.transform.position = position;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            Color wood = new Color(0.34f, 0.24f, 0.18f);
            Color tarp = new Color(0.80f, 0.33f, 0.10f);
            Color tarpBack = new Color(0.46f, 0.20f, 0.10f);
            Color stool = new Color(0.72f, 0.26f, 0.12f);

            PrototypeProps.Part(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.55f, 0f), new Vector3(2.8f, 1.1f, 6.2f), wood, null, false, 2.4f, 0.15f, true);
            PrototypeProps.Part(root.transform, PrimitiveType.Cube, new Vector3(0f, 2.42f, 0f), new Vector3(3.6f, 0.18f, 6.8f), tarp);
            PrototypeProps.Part(root.transform, PrimitiveType.Cube, new Vector3(-1.85f, 1.35f, 0f), new Vector3(0.22f, 2.2f, 6.6f), tarpBack);

            for (int i = 0; i < 4; i++)
            {
                GameObject seat = Spawn($"PochaStool_{i}", PrimitiveType.Cylinder, _world,
                    position + root.transform.right * 2.1f + root.transform.forward * (-2.4f + i * 1.7f) + Vector3.up * 0.22f,
                    new Vector3(0.42f, 0.22f, 0.42f), stool);
                seat.transform.rotation = Quaternion.identity;
            }

            GameObject stove = Spawn("PochaStove", PrimitiveType.Cylinder, _world,
                position + root.transform.forward * (-2.2f) + Vector3.up * 1.25f,
                new Vector3(0.7f, 0.16f, 0.7f), new Color(0.22f, 0.22f, 0.24f), false);
            stove.transform.rotation = Quaternion.identity;
        }

        private void SpawnNeonPanel(string name, Vector3 position, float yaw, Color color, float thickness, float height, float length)
        {
            GameObject panel = Spawn(name, PrimitiveType.Cube, _world, position + Vector3.up * (height * 0.5f + 1.6f),
                new Vector3(thickness, height, length), color, false, 2.6f);
            panel.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        private void BuildNeonRow(CourseSegment segment, float from, float to, float spacing, int seed)
        {
            int index = 0;
            for (float distance = from; distance <= to; distance += spacing)
            {
                int side = (index + seed) % 2 == 0 ? 1 : -1;
                float lateral = side * (segment.Width * 0.5f - 0.03f);
                Vector3 position = segment.SidePoint(distance, lateral);
                Color color = NeonPalette[(index + seed) % NeonPalette.Length];

                bool vertical = (index + seed) % 3 == 0;
                Vector3 size = vertical
                    ? new Vector3(0.12f, Rng(1.0f, 1.6f), 0.55f)
                    : new Vector3(0.12f, 0.45f, Rng(1.8f, 3.4f));

                Vector3 center = position + Vector3.up * (vertical ? 2.4f : 2.55f);
                GameObject sign = Spawn($"NeonRow_{seed}_{index}", PrimitiveType.Cube, _world, center, size, color, false, 2.5f);
                sign.transform.rotation = Quaternion.Euler(0f, segment.Yaw, 0f);

                index++;
            }
        }

        private void ScatterProps(CourseSegment segment, float from, float to, float spacing, int seed)
        {
            int index = 0;
            for (float distance = from; distance <= to; distance += spacing)
            {
                int side = (index + seed) % 2 == 0 ? -1 : 1;
                float lateral = side * Rng(segment.Width * 0.34f, segment.Width * 0.5f - 0.4f);
                Vector3 position = segment.SidePoint(distance, lateral);

                switch ((index + seed) % 3)
                {
                    case 0:
                        SpawnBin(position, segment.Yaw);
                        break;
                    case 1:
                        SpawnCrate(position, segment.Yaw);
                        break;
                    default:
                        for (int b = 0; b < 3; b++)
                        {
                            Vector3 bottlePosition = position + segment.Forward * (b * 0.26f) + segment.Right * (b * 0.12f);
                            GameObject bottle = Spawn($"Bottle_{seed}_{index}_{b}", PrimitiveType.Cylinder, _world,
                                bottlePosition + Vector3.up * 0.16f, new Vector3(0.09f, 0.16f, 0.09f),
                                new Color(0.12f, 0.52f, 0.22f), false);
                            bottle.transform.rotation = Quaternion.identity;
                        }
                        break;
                }

                index++;
            }
        }

        private void SpawnBin(Vector3 position, float yaw)
        {
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
            GameObject bin = Spawn("Bin", PrimitiveType.Cube, _world, position + Vector3.up * 0.45f,
                new Vector3(0.9f, 0.9f, 0.7f), new Color(0.18f, 0.42f, 0.28f));
            bin.transform.rotation = rotation;

            GameObject lid = Spawn("BinLid", PrimitiveType.Cube, _world, position + Vector3.up * 0.95f,
                new Vector3(0.96f, 0.08f, 0.76f), new Color(0.14f, 0.30f, 0.22f), false);
            lid.transform.rotation = rotation;
        }

        private void SpawnCrate(Vector3 position, float yaw)
        {
            GameObject crate = Spawn("Crate", PrimitiveType.Cube, _world, position + Vector3.up * 0.32f,
                new Vector3(0.9f, 0.64f, 0.9f), new Color(0.42f, 0.32f, 0.22f));
            crate.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        private void SpawnCone(Vector3 position, float yaw)
        {
            GameObject cone = Spawn("Cone", PrimitiveType.Cylinder, _world, position + Vector3.up * 0.32f,
                new Vector3(0.5f, 0.32f, 0.5f), new Color(0.95f, 0.32f, 0.18f));
            cone.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        private void SpawnTree(Vector3 position)
        {
            GameObject trunk = Spawn("TreeTrunk", PrimitiveType.Cylinder, _world, position + Vector3.up * 1.1f,
                new Vector3(0.24f, 1.1f, 0.24f), new Color(0.24f, 0.19f, 0.14f));
            trunk.transform.rotation = Quaternion.identity;

            GameObject crown = Spawn("TreeCrown", PrimitiveType.Sphere, _world, position + Vector3.up * 2.9f,
                new Vector3(2.0f, 1.7f, 2.0f), new Color(0.13f, 0.26f, 0.16f), false);
            crown.transform.rotation = Quaternion.identity;
        }

        private void SpawnStreetLamp(CourseSegment segment, float distance, int side, bool withLight)
        {
            float lateral = side * (segment.Width * 0.5f - 0.7f);
            Vector3 position = segment.SidePoint(distance, lateral);
            Vector3 armDirection = -side * segment.Right;
            float yaw = Mathf.Atan2(armDirection.x, armDirection.z) * Mathf.Rad2Deg;

            GameObject lamp = PrototypeProps.StreetLamp(_world, position, yaw, withLight, 3.9f, out _);

            CapsuleCollider collider = lamp.AddComponent<CapsuleCollider>();
            collider.center = new Vector3(0f, 1.95f, 0f);
            collider.radius = 0.16f;
            collider.height = 3.9f;
            lamp.AddComponent<PrototypePole>();
        }

        // ─────────────────────────────────────────────────────────────────────
        // 방향 표지판 · 랜드마크
        // ─────────────────────────────────────────────────────────────────────

        private void BuildWayfinding()
        {
            // 1구간: 90도 우회전 코너
            SpawnTurnSign(_a2.SidePoint(3f, -6.0f), Vector3.forward, Vector3.right);
            PrototypeProps.HomeBeacon(_world, _a1.SidePoint(56f, 7.4f), 13f);

            // 2구간: 2차선 횡단 후 왼쪽으로 꺾여 대로변 보도로
            SpawnTurnSign(_b1.SidePoint(4f, 5.2f), Vector3.right, Vector3.forward);

            // 4차선 건너편 첫 갈림길: 큰길(직진) vs 좁은 샛길(오른쪽)
            SpawnTurnSign(_c1.SidePoint(4f, -6.4f), Vector3.forward, Vector3.forward);
            PrototypeProps.Signpost(_world, _fork1a.SidePoint(4f, -2.6f), _fork1a.Yaw + 90f, PrototypeProps.SignKind.SideAlleyCat, 0.85f);
            SpawnTurnSign(_fork1a.SidePoint(7f, 2.4f), Vector3.right, Vector3.forward);
            PrototypeProps.HomeBeacon(_world, _b2.SidePoint(18f, -6.2f), 13f);

            // 3구간: 좌회전 코너 (C2 → C3)
            SpawnTurnSign(_c3.SidePoint(5f, -6.2f), Vector3.forward, Vector3.left);

            // 3구간: 왼쪽으로 꺾이는 코너 (C4a → C4b)
            SpawnTurnSign(_c4b.SidePoint(5f, 6.2f), Vector3.forward, Vector3.left);

            // 두 번째 갈림길: 오른쪽 큰길 vs 왼쪽 대각선 샛길
            SpawnTurnSign(_c4a.SidePoint(4f, 6.2f), Vector3.left, Vector3.forward);
            PrototypeProps.Signpost(_world, _fork2a.SidePoint(5f, 2.6f), -90f, PrototypeProps.SignKind.SideAlleyCat, 0.85f);
            PrototypeProps.HomeBeacon(_world, _c4b.SidePoint(30f, -6.0f), 13f);

            // 4구간: 빌라촌 코너와 오르막
            SpawnTurnSign(_e1.SidePoint(5f, -5.6f), Vector3.left, Vector3.forward);
            SpawnTurnSign(_e2.SidePoint(6f, 5.4f), Vector3.forward, Vector3.right);
            SpawnTurnSign(_e3.SidePoint(6f, 4.8f), Vector3.right, Vector3.forward);

            // 멀리서 보이는 집 방향 불빛
            PrototypeProps.HomeBeacon(_world, _e3.SidePoint(58f, -5.2f), 15f);
        }

        /// <summary>플레이어가 진행하는 방향과 집 방향을 비교해 화살표가 알맞은 표지판을 세운다.</summary>
        private void SpawnTurnSign(Vector3 position, Vector3 playerForward, Vector3 homeDirection)
        {
            Vector3 facing = -playerForward.normalized;
            float yaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
            Vector3 right = Vector3.Cross(Vector3.up, playerForward.normalized);
            float side = Vector3.Dot(homeDirection.normalized, right);

            PrototypeProps.SignKind kind;
            if (Mathf.Abs(side) < 0.4f) kind = PrototypeProps.SignKind.HomeStraight;
            else if (side > 0f) kind = PrototypeProps.SignKind.HomeRight;
            else kind = PrototypeProps.SignKind.HomeLeft;

            PrototypeProps.Signpost(_world, position, yaw, kind);
        }

        // ─────────────────────────────────────────────────────────────────────
        // 현관문
        // ─────────────────────────────────────────────────────────────────────

        private void BuildHomeEntrance()
        {
            CourseSegment segment = _e3;
            float distance = HomeDoorDistance - (_path.TotalLength - segment.Length);
            if (distance < 4f) distance = segment.Length - 5f;

            Vector3 doorPosition = segment.PointAt(distance);
            float facingYaw = segment.Yaw + 180f;
            Quaternion rotation = Quaternion.Euler(0f, facingYaw, 0f);
            Vector3 forward = rotation * Vector3.forward;

            // 건물 벽은 문 뒤(집 안쪽)에 세운다.
            Vector3 wallPosition = doorPosition - forward * 0.9f + Vector3.up * 4.2f;
            GameObject wall = Spawn("HomeWall", PrimitiveType.Cube, _world, wallPosition,
                new Vector3(20f, 8.4f, 1.4f), new Color(0.15f, 0.16f, 0.20f));
            wall.transform.rotation = rotation;

            GameObject door = Spawn("HomeDoor", PrimitiveType.Cube, _world, doorPosition + Vector3.up * 1.15f,
                new Vector3(2.4f, 2.3f, 0.35f), new Color(0.12f, 0.38f, 0.24f));
            door.transform.rotation = rotation;

            GameObject step = Spawn("HomeDoorStep", PrimitiveType.Cube, _world,
                doorPosition + forward * 1.1f + Vector3.up * 0.06f, new Vector3(3.4f, 0.12f, 1.5f),
                new Color(0.30f, 0.31f, 0.34f), false);
            step.transform.rotation = rotation;

            GameObject sign = Spawn("HomeSign", PrimitiveType.Cube, _world, doorPosition + Vector3.up * 2.75f,
                new Vector3(1.5f, 0.45f, 0.08f), new Color(0.3f, 0.95f, 0.45f), false, 2.4f);
            sign.transform.rotation = rotation;

            GameObject doorLock = Spawn("DoorLock", PrimitiveType.Cube, _world,
                doorPosition + forward * 0.22f + Vector3.up * 1.35f, new Vector3(0.34f, 0.5f, 0.12f),
                new Color(0.10f, 0.12f, 0.14f), false);
            doorLock.transform.rotation = rotation;

            GameObject doorNumber = Spawn("DoorNumber", PrimitiveType.Cube, _world,
                doorPosition + forward * 0.22f + Vector3.up * 1.9f, new Vector3(0.34f, 0.22f, 0.08f),
                new Color(0.92f, 0.92f, 0.88f), false);
            doorNumber.transform.rotation = rotation;

            SpawnPointLight(_world, "PorchLight", doorPosition + forward * 0.9f + Vector3.up * 2.6f,
                new Color(0.35f, 1f, 0.55f), 3.4f, 11f);

            PrototypeProps.HomeBeacon(_world, doorPosition + forward * 2.6f + Vector3.right * 3.4f, 15f);

            _homeMarker = door.transform;
            _homeDoor = door.AddComponent<HomeDoor>();
        }

        // ─────────────────────────────────────────────────────────────────────
        // 횡단보도 · 체크포인트
        // ─────────────────────────────────────────────────────────────────────

        private void CreateCrosswalks()
        {
            CreateCrosswalk("B", _roadB, RoadBLanes, 0f, false);
            CreateCrosswalk("D", _roadD, RoadDLanes, 6.5f, true);
        }

        private void CreateCrosswalk(string suffix, CourseSegment road, float[] lanes, float phase, bool denseTraffic)
        {
            GameObject roadObject = new GameObject($"Crosswalk_{suffix}");
            roadObject.transform.SetParent(_world, false);

            CrosswalkRoad crosswalk = roadObject.AddComponent<CrosswalkRoad>();
            crosswalk.Configure(road.Origin, road.Forward, road.Length, road.Width, lanes, phase);

            // 4차선 큰 교차로는 차가 더 많고 더 빠르게 지나간다.
            if (denseTraffic) crosswalk.SetTraffic(16f, 25f, 0.22f, 0.6f, 34f);
        }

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
            player.transform.position = new Vector3(0f, 0.15f, 6f);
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
            camera.backgroundColor = new Color(0.02f, 0.03f, 0.06f);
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
            CreateDummy("Dummy_Student", _a1.SidePoint(12f, -2.4f), CharacterVisual.Palette.Student, 0.5f);
            CreateDummy("Dummy_Ajusshi", _a1.SidePoint(20f, 2.6f), CharacterVisual.Palette.Ajusshi, 2.1f);
            CreateDummy("Dummy_Night", _a2.SidePoint(30f, 1.8f), CharacterVisual.Palette.Ajusshi, 4.3f);
            CreateDummy("Dummy_Alley", _c2.SidePoint(18f, -2.2f), CharacterVisual.Palette.Student, 1.4f);
            CreateDummy("Dummy_Villa", _e3.SidePoint(24f, 2.0f), CharacterVisual.Palette.Ajusshi, 3.2f);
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
            AlleyScooter.SpawnPatrol(_world, _a1, -2.4f, 12f);
            AlleyScooter.SpawnPatrol(_world, _a2, 3.4f, 10.6f);
            AlleyScooter.SpawnPatrol(_world, _b1, 1.6f, 12.6f);
            AlleyScooter.SpawnPatrol(_world, _c1, -3.2f, 11.8f);
            AlleyScooter.SpawnPatrol(_world, _c4a, 2.6f, 11.2f);
            AlleyScooter.SpawnPatrol(_world, _e1, -2.2f, 10.2f);

            // 길고양이 — 큰길보다 샛길에 많다.
            AlleyCat.SpawnVisual(_world, _a1.SidePoint(30f, -5.2f), new Color(0.92f, 0.54f, 0.18f));
            AlleyCat.SpawnVisual(_world, _a2.SidePoint(44f, 5.0f), new Color(0.18f, 0.18f, 0.22f));
            AlleyCat.SpawnVisual(_world, _a1.SidePoint(58f, 5.6f), new Color(0.86f, 0.84f, 0.80f));
            AlleyCat.SpawnVisual(_world, _fork1b.SidePoint(18f, -2.2f), new Color(0.14f, 0.14f, 0.16f));
            AlleyCat.SpawnVisual(_world, _fork1b.SidePoint(44f, 2.4f), new Color(0.92f, 0.54f, 0.18f));
            AlleyCat.SpawnVisual(_world, _fork2b.SidePoint(12f, -2.0f), new Color(0.18f, 0.18f, 0.24f));
            AlleyCat.SpawnVisual(_world, _c3.SidePoint(24f, 5.2f), new Color(0.86f, 0.84f, 0.80f));
            AlleyCat.SpawnVisual(_world, _e1.SidePoint(40f, -4.8f), new Color(0.92f, 0.54f, 0.18f));

            // 불시 경찰 4명 — 먹자골목 1, 큰길 2, 빌라촌 1
            AlleyPolice.SpawnVisual(_world, _a1.SidePoint(62f, 3.6f), _a1.Yaw + 180f, 14f, false);
            AlleyPolice.SpawnVisual(_world, _c1.SidePoint(18f, -3.0f), _c1.Yaw + 90f, 8f, false);
            AlleyPolice.SpawnVisual(_world, _c1.SidePoint(50f, 3.6f), _c1.Yaw, 0f, true);
            AlleyPolice.SpawnVisual(_world, _e1.SidePoint(34f, -3.2f), _e1.Yaw + 160f, 10f, false);
        }

        // ─────────────────────────────────────────────────────────────────────
        // 유틸
        // ─────────────────────────────────────────────────────────────────────

        private float Rng(float min, float max)
        {
            return min + (float)_rng.NextDouble() * (max - min);
        }

        private bool OverlapsCorridor(Vector3 center, float yaw, float length, float depth, float margin)
        {
            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

            for (int i = 0; i < _corridors.Count; i++)
            {
                CourseSegment corridor = _corridors[i];
                Vector3 corridorCenter = corridor.PointAt(corridor.Length * 0.5f);

                if (RectsOverlap(center, forward, length * 0.5f, depth * 0.5f,
                        corridorCenter, corridor.Forward, corridor.Length * 0.5f, corridor.Width * 0.5f, margin))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool RectsOverlap(Vector3 aCenter, Vector3 aForward, float aHalfLength, float aHalfDepth,
            Vector3 bCenter, Vector3 bForward, float bHalfLength, float bHalfDepth, float margin)
        {
            Vector3 aRight = Vector3.Cross(Vector3.up, aForward);
            Vector3 bRight = Vector3.Cross(Vector3.up, bForward);
            Vector3 delta = new Vector3(bCenter.x - aCenter.x, 0f, bCenter.z - aCenter.z);

            // margin은 두 사각형을 동시에 키우지 않고 구간(코스) 쪽에만 더한다.
            // 필요한 여유(간격)를 그대로 뜻하게 하기 위함이다.
            bHalfLength += margin;
            bHalfDepth += margin;

            if (Separated(delta, aForward, aForward, aRight, aHalfLength, aHalfDepth, bForward, bRight, bHalfLength, bHalfDepth)) return false;
            if (Separated(delta, aRight, aForward, aRight, aHalfLength, aHalfDepth, bForward, bRight, bHalfLength, bHalfDepth)) return false;
            if (Separated(delta, bForward, aForward, aRight, aHalfLength, aHalfDepth, bForward, bRight, bHalfLength, bHalfDepth)) return false;
            if (Separated(delta, bRight, aForward, aRight, aHalfLength, aHalfDepth, bForward, bRight, bHalfLength, bHalfDepth)) return false;

            return true;
        }

        private static bool Separated(Vector3 delta, Vector3 axis, Vector3 aForward, Vector3 aRight, float aHalfLength, float aHalfDepth,
            Vector3 bForward, Vector3 bRight, float bHalfLength, float bHalfDepth)
        {
            float distance = Mathf.Abs(Vector3.Dot(delta, axis));
            float radiusA = aHalfLength * Mathf.Abs(Vector3.Dot(aForward, axis)) + aHalfDepth * Mathf.Abs(Vector3.Dot(aRight, axis));
            float radiusB = bHalfLength * Mathf.Abs(Vector3.Dot(bForward, axis)) + bHalfDepth * Mathf.Abs(Vector3.Dot(bRight, axis));
            return distance > radiusA + radiusB;
        }

        private Light SpawnPointLight(Transform parent, string name, Vector3 position, Color color, float intensity, float range)
        {
            GameObject lightObject = new GameObject(name);
            lightObject.transform.SetParent(parent, false);
            lightObject.transform.position = position;

            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            return light;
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
