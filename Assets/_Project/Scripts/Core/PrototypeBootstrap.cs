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
        private System.Random _rng = new System.Random(20261208);
        private int _groundIndex;

        // 코스 구간 (메인 경로)
        private CourseSegment _a1, _a2, _a3, _roadB, _b1, _roadD, _b2;
        private CourseSegment _c1, _c2, _c3, _c4a, _c4b;
        private CourseSegment _e1, _e2, _e3;

        // 갈림길 샛길 (메인 경로 밖)
        private CourseSegment _fork1a, _fork1b, _fork1c, _fork2a, _fork2b;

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

            Debug.Log($"[STUMBLE HOME] 7분(420초) 800m 밤골목 스테이지 준비 완료. 구간 {_path.Count}개, 실시간 라이트 {CountRealtimeLights()}개. 좌상단에서 Host / Join / Solo를 선택하세요.", this);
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
            _rng = new System.Random(20261208);

            // 1구간 먹자골목 0~180m: 네온 골목 90m 직진 → 90도 우회전 → 대로변까지 90m
            _a1 = AddRoute(new Vector3(0f, 0f, 0f), Vector3.forward, 90f, 18f);
            _a2 = AddRoute(_a1.EndPoint, Vector3.right, 90f, 18f);

            // 2구간 대로변 180~360m: 인도 → 2차선 횡단 → 대로변 보도 100m → 4차선 횡단 → 건너편 40m
            _a3 = AddRoute(_a2.EndPoint, Vector3.right, 6f, 18f);
            _roadB = AddRoad(_a3.EndPoint, Vector3.right, 12f, 90f);
            _b1 = AddRoute(_roadB.EndPoint, Vector3.forward, 100f, 16f);
            _roadD = AddRoad(_b1.EndPoint, Vector3.forward, 22f, 110f);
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
            _path.Add(segment);
            return segment;
        }

        private CourseSegment AddRoad(Vector3 origin, Vector3 forward, float crossingWidth, float roadSpan)
        {
            CourseSegment segment = new CourseSegment(origin, forward, crossingWidth, roadSpan, origin.y);
            _corridors.Add(segment);
            _roads.Add(segment);
            _path.Add(segment);
            return segment;
        }

        private CourseSegment AddBranch(Vector3 origin, Vector3 forward, float length, float width)
        {
            CourseSegment segment = new CourseSegment(origin, forward, length, width, origin.y);
            _corridors.Add(segment);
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

            // 차도로 빠져나가지 못하게 막는 투명 벽 (횡단보도 폭만 열어 둔다)
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 blockerPosition = road.PointAt(road.Length * 0.5f) + road.Right * (side * 8f) + Vector3.up * 2.6f;
                GameObject blocker = Spawn($"Road_{road.Length:0}_Blocker_{side}", PrimitiveType.Cube, _world, blockerPosition,
                    new Vector3(0.5f, 5.2f, road.Length + 12f), new Color(0.1f, 0.1f, 0.1f));
                blocker.transform.rotation = road.Rotation;
                Renderer blockerRenderer = blocker.GetComponent<Renderer>();
                if (blockerRenderer != null) blockerRenderer.enabled = false;
            }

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
            SpawnNeonPanel("BarSign", _a1.SidePoint(26f, 10.3f), _a1.Yaw, new Color(0.95f, 0.16f, 0.55f), 0.25f, 1.4f, 3.6f);
            SpawnPointLight(_world, "BarSignLight", _a1.SidePoint(26f, 6.6f) + Vector3.up * 3.3f,
                new Color(1f, 0.30f, 0.65f), 3f, 10f);

            // 편의점 (A1 왼쪽)
            SpawnNeonPanel("Store_A", _a1.SidePoint(42f, -10.3f), _a1.Yaw, new Color(0.35f, 0.95f, 0.9f), 0.30f, 3.2f, 5.4f);
            SpawnPointLight(_world, "StoreLight_A", _a1.SidePoint(42f, -6.8f) + Vector3.up * 2.6f,
                new Color(0.4f, 1f, 0.92f), 3.2f, 12f);

            // 골목 네온 간판 줄
            BuildNeonRow(_a1, 34f, 84f, 11f, 1);
            BuildNeonRow(_a2, 8f, 84f, 11f, 2);

            // 코너 상가 불빛 (90도 우회전 지점)
            SpawnNeonPanel("CornerStore", _a2.SidePoint(4f, 10.3f), _a2.Yaw, new Color(1f, 0.55f, 0.18f), 0.30f, 3.0f, 5.0f);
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

            SpawnNeonPanel("Store_C", _c2.SidePoint(20f, -9.3f), _c2.Yaw, new Color(0.35f, 0.95f, 0.9f), 0.30f, 3.2f, 5.2f);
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
            SpawnNeonPanel("VillaSign_A", _e1.SidePoint(30f, 8.3f), _e1.Yaw, new Color(0.95f, 0.55f, 0.25f), 0.14f, 0.7f, 2.2f);
            SpawnNeonPanel("VillaSign_B", _e3.SidePoint(36f, -8.3f), _e3.Yaw, new Color(0.55f, 0.75f, 1f), 0.14f, 0.6f, 2.0f);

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
                float lateral = side * (segment.Width * 0.5f + 1.30f);
                Vector3 position = segment.SidePoint(distance, lateral);
                Color color = NeonPalette[(index + seed) % NeonPalette.Length];

                bool vertical = (index + seed) % 3 == 0;
                Vector3 size = vertical
                    ? new Vector3(0.12f, Rng(1.6f, 2.6f), 0.55f)
                    : new Vector3(0.12f, 0.5f, Rng(1.8f, 3.4f));

                Vector3 center = position + Vector3.up * (vertical ? 3.3f : 2.9f);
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
            player.transform.position = new Vector3(0f, 0.15f, 0f);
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
