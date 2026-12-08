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
    /// 남기는 것은 바닥·경사로·코너 슬래브, 연속 골목 벽면, 건물 매스, 체크포인트 게이트,
    /// 마지막 빌라촌 골목의 현관문 4개(가짜 3 + 진짜 1), 테스트 더미·오토바이·경찰뿐이다.
    /// 포장마차·쓰레기봉투·간판·가로등 같은 거리 소품은 틀 단계라 넣지 않는다.
    /// 코스는 CourseSegment 목록으로 정의하며, 바닥·벽·건물·게이트·문이 모두 구간 좌표계
    /// (Origin + Forward * 거리 + Right * 옆)로 배치되므로 90도로 꺾인 구간에서도 진행 축을 벗어나지 않는다.
    /// 씬에 이미 DrunkPlayerController가 있으면 아무것도 만들지 않는다.
    /// 실제 씬·프리팹 작업이 시작되면 이 컴포넌트를 지우면 된다(Phase 2).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrototypeBootstrap : MonoBehaviour
    {
        // ── 코스 설계값 (카카오맵 도보 817m: 강남역 먹자골목 → 역삼동 빌라촌) ──
        private const float RoundMinutes = 7f;          // 제한시간 420초
        private const float CourseLength = 817f;
        private const float Zone1End = 118f;            // 테헤란로1길 + 강남대로100길 — 네온 먹자골목
        private const float Zone2End = 413f;            // 봉은사로18길 + 봉은사로6길 — 언덕 상권 골목
        private const float Zone3End = 684f;            // 강남대로110길 + 봉은사로24길 — 불빛이 빠지는 전환

        // 골목 벽면 · 코너 바닥
        private const float WallThickness = 0.55f;
        private const float WallSkirt = 1.4f;             // 벽 하단을 바닥 아래로 묻는 깊이
        private const float WallMaxChunk = 11f;           // 평지에서 한 토막 최대 길이
        private const float WallMaxChunkSlope = 6f;       // 오르막에서 한 토막 최대 길이
        private const float WallSampleStep = 0.12f;       // 통로 개구부 판정 간격
        private const float WallJointOverlap = 0.04f;
        private const float WallOpeningMargin = 0.04f;
        private const float CornerSlabMargin = 10f;
        private const float CornerSlabThickness = 0.4f;

        // 마지막 빌라촌 현관문 4개 (가짜 3 + 진짜 1)
        private const int CourseSeed = 20261208;
        private const int VillaDoorCount = 4;
        private const int RealDoorIndex = 3;
        private const float DoorWidth = 2.15f;
        private const float DoorHeight = 2.24f;

        private static readonly float[] CheckpointDistances = { 35f, 100f, 185f, 330f, 500f, 640f, 745f };
        private static readonly float[] VillaDoorDistances = { 14f, 21f, 28f, 37f };
        private static readonly int[] VillaDoorSides = { -1, 1, -1, 1 };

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

        private static readonly Color WallCapColor = new Color(0.10f, 0.11f, 0.13f);
        private static readonly Color BrickWallColor = new Color(0.27f, 0.21f, 0.18f);
        private static readonly Color StuccoWallColor = new Color(0.31f, 0.29f, 0.26f);
        private static readonly Color ConcreteWallColor = new Color(0.24f, 0.24f, 0.26f);
        private static readonly Color DoorColor = new Color(0.20f, 0.24f, 0.21f);
        private static readonly Color DoorFrameColor = new Color(0.11f, 0.12f, 0.14f);
        private static readonly Color DoorLockColor = new Color(0.38f, 0.39f, 0.42f);
        private static readonly Color DoorPlateColor = new Color(0.86f, 0.86f, 0.82f);
        private static readonly Color DoorStepColor = new Color(0.29f, 0.30f, 0.33f);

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
        private readonly List<CourseSegment> _wallRuns = new List<CourseSegment>();
        private readonly List<BuildingRect> _buildings = new List<BuildingRect>();
        private int _rngCounter;
        private int _groundIndex;
        private int _wallIndex;
        private int _slabIndex;

        // 코스 구간 (메인 경로) — 카카오맵 도보 817m 순서 그대로
        private CourseSegment _s1, _s2, _s3, _s4, _s5, _s6, _s7, _s8;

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

        /// <summary>세워 둔 건물의 발자국. 코너에서 다른 구간 건물과 겹치는 자리를 건너뛰는 데 쓴다.</summary>
        private struct BuildingRect
        {
            public Vector3 Center;
            public Vector3 Forward;
            public float HalfLength;
            public float HalfDepth;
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

            Debug.Log($"[STUMBLE HOME] 7분(420초) 817m 밤골목 블록아웃 준비 완료. 구간 {_path.Count}개, 벽면 {_wallIndex}개, 코너 바닥 {_slabIndex}개, 현관문 {VillaDoorCount}개(진짜 1), 실시간 라이트 {CountRealtimeLights()}개. 좌상단에서 Host / Join / Solo를 선택하세요.", this);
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

        private Zone ZoneAt(float distance)
        {
            if (distance < Zone1End) return Zone.Market;
            if (distance < Zone2End) return Zone.Avenue;
            if (distance < Zone3End) return Zone.BackAlley;
            return Zone.Villa;
        }

        // ─────────────────────────────────────────────────────────────────────
        // 코스 정의 (강남역 먹자골목 → 역삼동 빌라촌 · 817m)
        // ─────────────────────────────────────────────────────────────────────

        private void BuildCourse()
        {
            _path = new CoursePath();
            _corridors.Clear();
            _wallRuns.Clear();
            _buildings.Clear();
            _rngCounter = 0;

            // 1구간 테헤란로1길 50m — 강남역 11번 출구 뒤 먹자골목 입구, 평지 · 폭 7.5m → 우회전
            _s1 = AddRoute(new Vector3(0f, 0f, 0f), Vector3.right, 50f, 7.5f, 0f);

            // 2구간 강남대로100길 68m — 완만한 오르막 시작 (+2.5m) · 폭 7.5m → 좌회전
            _s2 = AddRoute(_s1.EndPoint, Vector3.back, 68f, 7.5f, 2.5f);

            // 3구간 봉은사로18길 96m — CGV 뒤 진짜 언덕 오르막 (+9m, 약 9.4% 경사) · 폭 8m → 우회전
            _s3 = AddRoute(_s2.EndPoint, Vector3.right, 96f, 8f, 11.5f);

            // 4구간 봉은사로6길 199m — 긴 언덕 오르막 (+10.5m) · 폭 8m → 우회전
            _s4 = AddRoute(_s3.EndPoint, Vector3.back, 199f, 8f, 22.0f);

            // 5구간 강남대로110길 172m — 완만한 내리막 (-4m) · 폭 7.5m → 우회전
            _s5 = AddRoute(_s4.EndPoint, Vector3.left, 172f, 7.5f, 18.0f);

            // 6구간 봉은사로24길 99m — 다시 오르막 (+4.5m) · 폭 6.5m → 좌회전
            _s6 = AddRoute(_s5.EndPoint, Vector3.forward, 99f, 6.5f, 22.5f);

            // 7구간 골목 진입 88m — 좁은 빌라촌 오르막 (+5m) · 폭 6m → 우회전
            _s7 = AddRoute(_s6.EndPoint, Vector3.left, 88f, 6f, 27.5f);

            // 8구간 테헤란로19길 45m — 마지막 빌라촌 골목 (+2m), 현관문 4개 · 폭 6m
            _s8 = AddRoute(_s7.EndPoint, Vector3.forward, 45f, 6f, 29.5f);

            if (Mathf.Abs(_path.TotalLength - CourseLength) > 0.5f)
            {
                Debug.LogWarning($"[STUMBLE HOME] 코스 길이가 {_path.TotalLength:0.0}m로 설계값 {CourseLength:0}m와 다릅니다.", this);
            }
        }

        private CourseSegment AddRoute(Vector3 origin, Vector3 forward, float length, float width, float endGroundY)
        {
            CourseSegment segment = new CourseSegment(origin, forward, length, width, endGroundY);
            _corridors.Add(segment);
            _wallRuns.Add(segment);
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
            BuildAlleyWalls();
            BuildHomeEntrance();

            _gates = CreateCheckpoints();
        }

        private void CreateGround()
        {
            _groundIndex = 0;
            for (int i = 0; i < _corridors.Count; i++)
            {
                BuildAlleyFloor(_corridors[i]);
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

        // ─────────────────────────────────────────────────────────────────────
        // 골목 벽면 · 코너 바닥
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// 보행 영역(구간 사각형) 합집합의 경계에 순수 단색 블록 벽을 연속으로 세운다.
        /// 사이드 벽 두 줄과 시작·끝 단면까지 모두 같은 규칙으로 처리하기 때문에,
        /// 코너의 바깥 모퉁이도 계단 모양으로 자동으로 닫히고 다른 구간과 겹치는
        /// 자리(코너 연결부)만 정확히 터진다.
        /// </summary>
        private void BuildAlleyWalls()
        {
            _wallIndex = 0;

            for (int i = 0; i < _wallRuns.Count; i++)
            {
                CourseSegment segment = _wallRuns[i];
                Zone zone = ZoneOf(segment);

                for (int side = -1; side <= 1; side += 2)
                {
                    BuildWallLine(SideWallLine(segment, side, zone, i));
                }

                BuildWallLine(CapWallLine(segment, true, zone, i));
                BuildWallLine(CapWallLine(segment, false, zone, i));
            }
        }

        private WallLine SideWallLine(CourseSegment segment, int side, Zone zone, int owner)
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
            return line;
        }

        private WallLine CapWallLine(CourseSegment segment, bool atStart, Zone zone, int owner)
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

        /// <summary>벽 두께 안쪽이 다른 보행 영역과 겹치면 그 자리는 뚫는다(코너 연결부).</summary>
        private bool IsPassageOpening(WallLine line, float distance)
        {
            Vector3 inner = line.PointAt(distance);

            for (int t = 0; t <= 2; t++)
            {
                Vector3 point = inner + line.Normal * (WallThickness * 0.5f * t);
                if (InsideWalkable(point, WallOpeningMargin, line.Owner)) return true;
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

        private void BuildWallSpan(WallLine line, float from, float to)
        {
            float length = to - from;
            if (length <= 0.02f) return;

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

        /// <summary>
        /// 구간이 끝나는 모든 지점에 정사각 코너 바닥을 깐다. L자 코너에서 두 바닥이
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
        // 건물 (단색 박스 매스만)
        // ─────────────────────────────────────────────────────────────────────

        private void BuildBuildings()
        {
            for (int i = 0; i < _corridors.Count; i++)
            {
                CourseSegment segment = _corridors[i];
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
                    if (OverlapsPlacedBuilding(center, segment.Yaw, blockLength, depth, 0.4f)) continue;

                    _buildings.Add(new BuildingRect
                    {
                        Center = center,
                        Forward = segment.Forward,
                        HalfLength = blockLength * 0.5f,
                        HalfDepth = depth * 0.5f
                    });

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
                BuildVillaDoor(_s8, VillaDoorDistances[i], VillaDoorSides[i], i == RealDoorIndex, i);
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
            player.transform.position = _s1.PointAt(8f) + Vector3.up * 0.15f;
            player.transform.rotation = Quaternion.Euler(0f, _s1.Yaw, 0f);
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
            CreateDummy("Dummy_Student", _s1.SidePoint(18f, -2.2f), CharacterVisual.Palette.Student, 0.5f);
            CreateDummy("Dummy_Ajusshi", _s2.SidePoint(34f, 2.0f), CharacterVisual.Palette.Ajusshi, 2.1f);
            CreateDummy("Dummy_Night", _s3.SidePoint(60f, -2.2f), CharacterVisual.Palette.Ajusshi, 4.3f);
            CreateDummy("Dummy_Alley", _s4.SidePoint(90f, 2.4f), CharacterVisual.Palette.Student, 1.4f);
            CreateDummy("Dummy_Villa", _s7.SidePoint(40f, 1.8f), CharacterVisual.Palette.Ajusshi, 3.2f);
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
            AlleyScooter.SpawnPatrol(_world, _s1, -1.9f, 12f);
            AlleyScooter.SpawnPatrol(_world, _s2, 1.9f, 10.6f);
            AlleyScooter.SpawnPatrol(_world, _s3, -2.0f, 12.6f);
            AlleyScooter.SpawnPatrol(_world, _s4, 2.0f, 11.8f);
            AlleyScooter.SpawnPatrol(_world, _s5, -1.8f, 11.2f);
            AlleyScooter.SpawnPatrol(_world, _s7, 1.4f, 10.2f);

            // 길고양이 — 큰길보다 좁은 골목에 많다.
            AlleyCat.SpawnVisual(_world, _s1.SidePoint(30f, -2.6f), new Color(0.92f, 0.54f, 0.18f));
            AlleyCat.SpawnVisual(_world, _s2.SidePoint(44f, 2.4f), new Color(0.18f, 0.18f, 0.22f));
            AlleyCat.SpawnVisual(_world, _s3.SidePoint(74f, 2.6f), new Color(0.86f, 0.84f, 0.80f));
            AlleyCat.SpawnVisual(_world, _s4.SidePoint(60f, -2.8f), new Color(0.14f, 0.14f, 0.16f));
            AlleyCat.SpawnVisual(_world, _s5.SidePoint(96f, 2.4f), new Color(0.92f, 0.54f, 0.18f));
            AlleyCat.SpawnVisual(_world, _s6.SidePoint(52f, -2.0f), new Color(0.18f, 0.18f, 0.24f));
            AlleyCat.SpawnVisual(_world, _s7.SidePoint(24f, -1.8f), new Color(0.86f, 0.84f, 0.80f));

            // 불시 경찰 4명 — 먹자골목 1, 언덕 상권 2, 전환 골목 1
            AlleyPolice.SpawnVisual(_world, _s1.SidePoint(42f, 1.8f), _s1.Yaw + 180f, 12f, false);
            AlleyPolice.SpawnVisual(_world, _s3.SidePoint(70f, -2.0f), _s3.Yaw + 90f, 8f, false);
            AlleyPolice.SpawnVisual(_world, _s4.SidePoint(120f, 2.2f), _s4.Yaw, 0f, true);
            AlleyPolice.SpawnVisual(_world, _s6.SidePoint(54f, -1.8f), _s6.Yaw + 160f, 9f, false);
        }

        // ─────────────────────────────────────────────────────────────────────
        // 유틸
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// 코스·건물 배치용 난수. 시드와 호출 순번만으로 값이 정해지는 해시라
        /// 맵 모양이 실행마다 달라지지 않고, 같은 순서를 재현하면 배치를 그대로 검산할 수 있다.
        /// </summary>
        private float Rng(float min, float max)
        {
            return min + Hash01(CourseSeed, _rngCounter++) * (max - min);
        }

        /// <summary>이미 세운 건물과 겹치는 발자국인지.</summary>
        private bool OverlapsPlacedBuilding(Vector3 center, float yaw, float length, float depth, float margin)
        {
            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

            for (int i = 0; i < _buildings.Count; i++)
            {
                BuildingRect other = _buildings[i];
                if (RectsOverlap(center, forward, length * 0.5f, depth * 0.5f,
                        other.Center, other.Forward, other.HalfLength, other.HalfDepth, margin))
                {
                    return true;
                }
            }

            return false;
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

        /// <summary>2D OBB SAT. margin은 b 쪽 사각형에만 더한다.</summary>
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
