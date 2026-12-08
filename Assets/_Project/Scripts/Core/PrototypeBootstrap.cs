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
    /// 아무 씬(빈 씬 포함)에서 Play만 누르면 5분짜리 한국 밤골목 코스(약 250m),
    /// 3인칭 카메라, HUD, 플레이어, 경찰·차도·오토바이 장애물을 만든다.
    /// 씬에 이미 DrunkPlayerController가 있으면 아무것도 만들지 않는다.
    /// 실제 씬·프리팹 작업이 시작되면 이 컴포넌트를 지우면 된다(Phase 2).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrototypeBootstrap : MonoBehaviour
    {
        // ── 코스 구간 (z축 = 집으로 가는 방향) ──────────────────────────────
        private const float CourseLength = 250f;
        private const float HomeDoorZ = 248f;
        private const float HomePlatformZ = 243f;

        private const float ZoneAEnd = 75f;      // 먹자골목
        private const float RoadBStart = 75f;    // 첫 번째 횡단보도(왕복 2차선)
        private const float RoadBEnd = 95f;
        private const float ZoneCEnd = 175f;     // 빌라촌 골목
        private const float RoadDStart = 175f;   // 두 번째 횡단보도(왕복 4차선)
        private const float RoadDEnd = 195f;
        private const float RampStartZ = 195f;   // 마지막 오르막
        private const float RampEndZ = HomePlatformZ;
        private const float RampRise = 3f;

        private static readonly float[] CheckpointZs = { 72f, 100f, 172f, 200f };
        private static readonly float[] RoadBLanes = { 79.5f, 90.5f };
        private static readonly float[] RoadDLanes = { 177.5f, 181.5f, 188.5f, 192.5f };

        private static bool s_built;
        private bool _built;

        private GameTimer _timer;
        private Transform _homeMarker;
        private Transform _world;
        private StageCheckpoints _checkpoints;
        private CheckpointGate[] _gates;
        private HomeDoor _homeDoor;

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

            Debug.Log("[STUMBLE HOME] 5분 밤골목 스테이지 준비 완료. 좌상단에서 Host / Join / Solo를 선택하세요.", this);
        }

        // ─────────────────────────────────────────────────────────────────────
        // 환경
        // ─────────────────────────────────────────────────────────────────────

        private static void ConfigureEnvironment()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.11f, 0.13f, 0.19f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0085f;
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
            directional.intensity = 0.6f;
            directional.shadows = LightShadows.Soft;
            directional.transform.rotation = Quaternion.Euler(38f, -32f, 0f);
        }

        private static float GroundHeightAt(float z)
        {
            if (z <= RampStartZ) return 0f;
            if (z >= RampEndZ) return RampRise;
            return (z - RampStartZ) / (RampEndZ - RampStartZ) * RampRise;
        }

        private static bool IsOnRoad(float z)
        {
            if (z > RoadBStart - 3f && z < RoadBEnd + 3f) return true;
            if (z > RoadDStart - 3f && z < RoadDEnd + 3f) return true;
            return false;
        }

        // ─────────────────────────────────────────────────────────────────────
        // 월드
        // ─────────────────────────────────────────────────────────────────────

        private void BuildWorld()
        {
            GameObject root = new GameObject("PrototypeWorld");
            _world = root.transform;

            Color asphalt = new Color(0.16f, 0.17f, 0.20f);
            Color concrete = new Color(0.30f, 0.31f, 0.34f);
            Color roadColor = new Color(0.09f, 0.09f, 0.11f);
            Color curbColor = new Color(0.24f, 0.25f, 0.28f);
            Color buildingColor = new Color(0.17f, 0.17f, 0.21f);

            // 바닥: A(입구~75) · C(95~175) · E(195~250 오르막)
            Spawn("Ground_A", PrimitiveType.Cube, _world, new Vector3(0f, -0.2f, 34.5f), new Vector3(18f, 0.4f, 81f), asphalt);
            Spawn("Ground_C", PrimitiveType.Cube, _world, new Vector3(0f, -0.2f, (RoadBEnd + ZoneCEnd) * 0.5f), new Vector3(18f, 0.4f, ZoneCEnd - RoadBEnd), asphalt);
            BuildRamp(asphalt);

            // 횡단보도 차도 2곳
            BuildRoadBed("RoadB", RoadBStart, RoadBEnd, roadColor, curbColor);
            BuildRoadBed("RoadD", RoadDStart, RoadDEnd, roadColor, curbColor);

            // 건물 (골목 양쪽 벽)
            BuildBuildings(0f, ZoneAEnd, 0, buildingColor);
            BuildBuildings(RoadBEnd, RoadDStart, 1, buildingColor);
            BuildBuildings(RoadDEnd, CourseLength, 2, buildingColor);

            // 구간별 소품과 조명
            BuildStartArea(concrete);
            BuildCornerStores();
            BuildStreetLights();
            ScatterAlleyProps();
            BuildPuddles();
            BuildHomeEntrance(concrete);

            // 신호등 + 차량
            CreateCrosswalk(RoadBStart, RoadBEnd, RoadBLanes, 0f, "B", false);
            CreateCrosswalk(RoadDStart, RoadDEnd, RoadDLanes, 6.5f, "D", true);

            // 체크포인트
            _gates = CreateCheckpoints();
        }

        private void BuildRamp(Color asphalt)
        {
            float length = RampEndZ - RampStartZ;
            float angle = Mathf.Atan2(RampRise, length) * Mathf.Rad2Deg;
            float slopeLength = Mathf.Sqrt(length * length + RampRise * RampRise);
            float cosA = Mathf.Cos(angle * Mathf.Deg2Rad);
            float sinA = Mathf.Sin(angle * Mathf.Deg2Rad);

            Vector3 topMiddle = new Vector3(0f, RampRise * 0.5f, (RampStartZ + RampEndZ) * 0.5f);
            Vector3 center = topMiddle - new Vector3(0f, cosA, -sinA) * 0.2f;

            GameObject ramp = Spawn("Ground_E_Ramp", PrimitiveType.Cube, _world, center, new Vector3(18f, 0.4f, slopeLength), asphalt);
            ramp.transform.rotation = Quaternion.Euler(-angle, 0f, 0f);

            Spawn("Ground_E_Top", PrimitiveType.Cube, _world, new Vector3(0f, RampRise - 0.2f, (RampEndZ + CourseLength + 2f) * 0.5f), new Vector3(18f, 0.4f, CourseLength + 2f - RampEndZ), asphalt);
        }

        private void BuildRoadBed(string prefix, float zStart, float zEnd, Color roadColor, Color curbColor)
        {
            float centerZ = (zStart + zEnd) * 0.5f;
            float length = zEnd - zStart;

            Spawn(prefix + "_Asphalt", PrimitiveType.Cube, _world, new Vector3(0f, -0.2f, centerZ), new Vector3(64f, 0.4f, length), roadColor);

            // 횡단보도 흰 줄무늬 — 보행 방향과 수직으로 깔린 가로 막대
            int stripes = Mathf.FloorToInt((length - 1.4f) / 1.35f);
            for (int i = 0; i < stripes; i++)
            {
                float z = zStart + 1.0f + i * 1.35f;
                Spawn($"{prefix}_Stripe_{i}", PrimitiveType.Cube, _world, new Vector3(0f, 0.03f, z), new Vector3(7.4f, 0.04f, 0.58f), new Color(0.88f, 0.88f, 0.84f), false);
            }

            // 도로 중앙 점선
            Color lineColor = new Color(0.72f, 0.68f, 0.45f);
            for (int i = -7; i <= 7; i++)
            {
                float x = i * 4.2f;
                if (Mathf.Abs(x) < 9f) continue;
                Spawn($"{prefix}_Lane_{i}", PrimitiveType.Cube, _world, new Vector3(x, 0.03f, centerZ), new Vector3(2.2f, 0.04f, 0.22f), lineColor, false);
            }

            // 보도 경계 턱(넘어짐 방지를 위해 콜라이더 없이 시각만)
            Spawn(prefix + "_CurbNear", PrimitiveType.Cube, _world, new Vector3(0f, 0.05f, zStart - 0.2f), new Vector3(19f, 0.12f, 0.4f), curbColor, false);
            Spawn(prefix + "_CurbFar", PrimitiveType.Cube, _world, new Vector3(0f, 0.05f, zEnd + 0.2f), new Vector3(19f, 0.12f, 0.4f), curbColor, false);

            // 차도 좌우로는 더 나가지 못하게 막는 투명 벽
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject blocker = Spawn($"{prefix}_Blocker_{side}", PrimitiveType.Cube, _world,
                    new Vector3(side * 9.6f, 2.6f, centerZ), new Vector3(0.6f, 5.2f, length), new Color(0.1f, 0.1f, 0.1f));
                Renderer blockerRenderer = blocker.GetComponent<Renderer>();
                if (blockerRenderer != null) blockerRenderer.enabled = false;
            }

            // 차도 너머 배경 건물 실루엣
            for (int side = -1; side <= 1; side += 2)
            {
                Spawn($"{prefix}_Backdrop_{side}", PrimitiveType.Cube, _world,
                    new Vector3(side * 44f, 6f, centerZ), new Vector3(12f, 12f, length + 6f), new Color(0.13f, 0.14f, 0.18f));
            }
        }

        private void BuildBuildings(float zStart, float zEnd, int seed, Color baseColor)
        {
            int count = Mathf.FloorToInt((zEnd - zStart) / 12f);
            for (int i = 0; i <= count; i++)
            {
                float z = zStart + 6f + i * 12f;
                if (z > zEnd - 5f) break;

                float groundY = GroundHeightAt(z);
                float height = 8f + ((i + seed) % 3) * 3.2f;
                Color facade = new Color(baseColor.r + 0.02f * ((i + seed) % 3), baseColor.g, baseColor.b);

                // 건물 하단을 지면 아래로 1m 묻어 경사 구간에서도 뜨지 않게 한다.
                Spawn($"BldL_{seed}_{i}", PrimitiveType.Cube, _world, new Vector3(-14f, groundY - 1f + (height + 2f) * 0.5f, z), new Vector3(10f, height + 2f, 11f), facade);
                Spawn($"BldR_{seed}_{i}", PrimitiveType.Cube, _world, new Vector3(14f, groundY - 1f + (height + 2f) * 0.5f, z), new Vector3(10f, height + 2f, 11f), facade);

                if ((i + seed) % 2 == 0)
                {
                    Spawn($"WinL_{seed}_{i}", PrimitiveType.Cube, _world, new Vector3(-8.92f, groundY + 2.6f + ((i + seed) % 3) * 1.4f, z + 1.5f), new Vector3(0.1f, 1.2f, 1.6f), new Color(1f, 0.84f, 0.52f), false);
                }

                if ((i + seed) % 3 != 0)
                {
                    Spawn($"WinR_{seed}_{i}", PrimitiveType.Cube, _world, new Vector3(8.92f, groundY + 3.2f, z - 1.8f), new Vector3(0.1f, 1.1f, 1.4f), new Color(0.68f, 0.82f, 1f), false);
                }

                if ((i + seed) % 4 == 0)
                {
                    Spawn($"Roof_{seed}_{i}", PrimitiveType.Cube, _world, new Vector3(-14f, groundY + height + 0.3f, z), new Vector3(10.4f, 0.6f, 11.4f), new Color(0.12f, 0.13f, 0.16f), false);
                }
            }
        }

        private void BuildStartArea(Color concrete)
        {
            // 출발지 뒤 골목 입구 벽
            Spawn("BackWall", PrimitiveType.Cube, _world, new Vector3(0f, 3.2f, -5.5f), new Vector3(20f, 6.4f, 1.2f), new Color(0.13f, 0.14f, 0.17f));

            // 왼쪽 포장마차 (주황 천막 + 좌판 + 스툴)
            Spawn("PochaCounter", PrimitiveType.Cube, _world, new Vector3(-5.6f, 0.55f, 6f), new Vector3(3.0f, 1.1f, 7.2f), new Color(0.34f, 0.24f, 0.18f));
            Spawn("PochaTop", PrimitiveType.Cube, _world, new Vector3(-5.6f, 2.42f, 6f), new Vector3(3.8f, 0.18f, 7.8f), new Color(0.80f, 0.33f, 0.10f));
            Spawn("PochaBack", PrimitiveType.Cube, _world, new Vector3(-7.5f, 1.35f, 6f), new Vector3(0.25f, 2.2f, 7.6f), new Color(0.46f, 0.20f, 0.10f), false);
            for (int i = 0; i < 4; i++)
            {
                Spawn($"Stool_{i}", PrimitiveType.Cylinder, _world, new Vector3(-3.5f, 0.22f, 3.2f + i * 1.9f), new Vector3(0.42f, 0.22f, 0.42f), new Color(0.72f, 0.26f, 0.12f));
            }
            Spawn("PochaStove", PrimitiveType.Cylinder, _world, new Vector3(-5.9f, 1.25f, 2.8f), new Vector3(0.7f, 0.16f, 0.7f), new Color(0.22f, 0.22f, 0.24f), false);
            SpawnPointLight("PochaLightA", new Vector3(-5.2f, 2.3f, 3.6f), new Color(1f, 0.62f, 0.28f), 3.4f, 11f);
            SpawnPointLight("PochaLightB", new Vector3(-5.2f, 2.3f, 8.4f), new Color(1f, 0.62f, 0.28f), 3.0f, 10f);

            // 오른쪽 술집 간판 (마젠타 네온)
            Spawn("BarSign", PrimitiveType.Cube, _world, new Vector3(8.4f, 3.4f, 3f), new Vector3(0.2f, 1.4f, 3.6f), new Color(0.95f, 0.16f, 0.55f), false);
            Spawn("BarWindow", PrimitiveType.Cube, _world, new Vector3(8.88f, 1.6f, 3f), new Vector3(0.1f, 1.8f, 3.2f), new Color(0.95f, 0.42f, 0.24f), false);
            SpawnPointLight("BarSignLight", new Vector3(6.6f, 3.3f, 3f), new Color(1f, 0.30f, 0.65f), 3.0f, 10f);

            // 출발 지점 표시
            Spawn("StartStep", PrimitiveType.Cube, _world, new Vector3(0f, 0.04f, -1.5f), new Vector3(4.2f, 0.1f, 1.6f), concrete, false);
        }

        private void BuildCornerStores()
        {
            // 편의점 불빛 (구간 A)
            Spawn("StoreFront", PrimitiveType.Cube, _world, new Vector3(-8.6f, 1.7f, 22f), new Vector3(0.3f, 3.2f, 5.4f), new Color(0.35f, 0.95f, 0.9f), false);
            SpawnPointLight("StoreLight", new Vector3(-7.0f, 2.6f, 22f), new Color(0.4f, 1f, 0.92f), 3.2f, 12f);

            // 구간 C 편의점
            Spawn("StoreFront_C", PrimitiveType.Cube, _world, new Vector3(8.6f, 1.7f, 132f), new Vector3(0.3f, 3.2f, 5.4f), new Color(0.35f, 0.95f, 0.9f), false);
            SpawnPointLight("StoreLight_C", new Vector3(7.0f, 2.6f, 132f), new Color(0.4f, 1f, 0.92f), 3.0f, 12f);

            // 구간 E 슈퍼 (오르막)
            float groundY = GroundHeightAt(224f);
            Spawn("StoreFront_E", PrimitiveType.Cube, _world, new Vector3(-8.6f, groundY + 1.7f, 224f), new Vector3(0.3f, 3.2f, 4.6f), new Color(0.95f, 0.55f, 0.25f), false);
            SpawnPointLight("StoreLight_E", new Vector3(-7.0f, groundY + 2.6f, 224f), new Color(1f, 0.72f, 0.42f), 3.0f, 11f);
        }

        private void BuildStreetLights()
        {
            Color poleColor = new Color(0.34f, 0.33f, 0.30f);
            int index = 0;

            for (float z = 8f; z < CourseLength - 4f; z += 16f)
            {
                if (IsOnRoad(z)) continue;

                float groundY = GroundHeightAt(z);
                float side = index % 2 == 0 ? 1f : -1f;
                float x = side * 7.4f;

                GameObject pole = Spawn($"Pole_{index}", PrimitiveType.Cylinder, _world, new Vector3(x, groundY + 1.75f, z), new Vector3(0.3f, 1.75f, 0.3f), poleColor);
                pole.AddComponent<PrototypePole>();

                SpawnPointLight($"Lamp_{index}", new Vector3(x - side * 0.7f, groundY + 3.4f, z), new Color(1f, 0.66f, 0.34f), 2.7f, 11f);
                index++;
            }
        }

        private void ScatterAlleyProps()
        {
            for (float z = 10f; z < CourseLength - 8f; z += 11f)
            {
                if (IsOnRoad(z)) continue;

                float groundY = GroundHeightAt(z);
                float side = Random.value < 0.5f ? -1f : 1f;
                float x = side * Random.Range(5.8f, 7.8f);

                switch (Random.Range(0, 4))
                {
                    case 0:
                        Spawn($"Bin_{z:0}", PrimitiveType.Cube, _world, new Vector3(x, groundY + 0.45f, z), new Vector3(0.9f, 0.9f, 0.7f), new Color(0.18f, 0.42f, 0.28f));
                        Spawn($"BinLid_{z:0}", PrimitiveType.Cube, _world, new Vector3(x, groundY + 0.95f, z), new Vector3(0.96f, 0.08f, 0.76f), new Color(0.14f, 0.30f, 0.22f), false);
                        break;
                    case 1:
                        Spawn($"Crate_{z:0}", PrimitiveType.Cube, _world, new Vector3(x, groundY + 0.32f, z), new Vector3(0.9f, 0.64f, 0.9f), new Color(0.42f, 0.32f, 0.22f));
                        break;
                    case 2:
                        Spawn($"BagA_{z:0}", PrimitiveType.Sphere, _world, new Vector3(x, groundY + 0.30f, z), new Vector3(0.8f, 0.66f, 0.8f), new Color(0.14f, 0.20f, 0.16f));
                        Spawn($"BagB_{z:0}", PrimitiveType.Sphere, _world, new Vector3(x - side * 0.5f, groundY + 0.26f, z + 1.1f), new Vector3(0.68f, 0.56f, 0.68f), new Color(0.16f, 0.22f, 0.18f));
                        break;
                    default:
                        for (int b = 0; b < 3; b++)
                        {
                            Spawn($"Bottle_{z:0}_{b}", PrimitiveType.Cylinder, _world, new Vector3(x + b * 0.26f - 0.26f, groundY + 0.16f, z + b * 0.2f), new Vector3(0.09f, 0.16f, 0.09f), new Color(0.12f, 0.52f, 0.22f), false);
                        }
                        break;
                }
            }

            // 차도 앞 콘
            Spawn("Cone_0", PrimitiveType.Cylinder, _world, new Vector3(8.2f, 0.32f, RoadBStart - 2.5f), new Vector3(0.5f, 0.32f, 0.5f), new Color(0.95f, 0.32f, 0.18f));
            Spawn("Cone_1", PrimitiveType.Cylinder, _world, new Vector3(-8.0f, 0.32f, RoadDEnd + 2.5f), new Vector3(0.5f, 0.32f, 0.5f), new Color(0.95f, 0.32f, 0.18f));
        }

        private void BuildPuddles()
        {
            for (int i = 0; i < 12; i++)
            {
                float z = Random.Range(12f, CourseLength - 14f);
                if (IsOnRoad(z)) continue;

                Spawn($"Puddle_{i}", PrimitiveType.Cylinder, _world,
                    new Vector3(Random.Range(-4.2f, 4.2f), GroundHeightAt(z) + 0.012f, z),
                    new Vector3(Random.Range(1.6f, 3.4f), 0.01f, Random.Range(1.6f, 3.4f)),
                    new Color(0.10f, 0.13f, 0.18f), false);
            }
        }

        private void BuildHomeEntrance(Color concrete)
        {
            float groundY = RampRise;

            Spawn("HomeWall", PrimitiveType.Cube, _world, new Vector3(0f, groundY + 4.2f, HomeDoorZ + 0.85f), new Vector3(20f, 8.4f, 1.4f), new Color(0.15f, 0.16f, 0.20f));

            GameObject door = Spawn("HomeDoor", PrimitiveType.Cube, _world, new Vector3(0f, groundY + 1.15f, HomeDoorZ), new Vector3(2.4f, 2.3f, 0.35f), new Color(0.12f, 0.38f, 0.24f));
            Spawn("HomeDoorStep", PrimitiveType.Cube, _world, new Vector3(0f, groundY + 0.06f, HomeDoorZ - 1.1f), new Vector3(3.4f, 0.12f, 1.5f), concrete, false);
            Spawn("HomeSign", PrimitiveType.Cube, _world, new Vector3(0f, groundY + 2.75f, HomeDoorZ), new Vector3(1.5f, 0.45f, 0.08f), new Color(0.3f, 0.95f, 0.45f), false);
            Spawn("DoorLock", PrimitiveType.Cube, _world, new Vector3(1.45f, groundY + 1.35f, HomeDoorZ - 0.2f), new Vector3(0.34f, 0.5f, 0.12f), new Color(0.10f, 0.12f, 0.14f), false);
            Spawn("DoorNumber", PrimitiveType.Cube, _world, new Vector3(1.45f, groundY + 1.85f, HomeDoorZ - 0.2f), new Vector3(0.34f, 0.22f, 0.08f), new Color(0.92f, 0.92f, 0.88f), false);
            SpawnPointLight("PorchLight", new Vector3(0f, groundY + 2.6f, HomeDoorZ - 0.9f), new Color(0.35f, 1f, 0.55f), 3.4f, 11f);

            // 마지막 전봇대에 붙은 관리사무소 메모(도어락 비번 힌트)
            float noteGroundY = GroundHeightAt(232f);
            Spawn("PoleNote", PrimitiveType.Cube, _world, new Vector3(7.05f, noteGroundY + 1.58f, 232f), new Vector3(0.05f, 0.24f, 0.32f), new Color(0.95f, 0.92f, 0.62f), false);

            _homeMarker = door.transform;
            _homeDoor = door.AddComponent<HomeDoor>();
        }

        private void CreateCrosswalk(float zStart, float zEnd, float[] lanes, float phase, string suffix, bool denseTraffic)
        {
            GameObject roadObject = new GameObject($"Crosswalk_{suffix}");
            roadObject.transform.SetParent(_world, false);
            CrosswalkRoad road = roadObject.AddComponent<CrosswalkRoad>();
            road.Configure(zStart, zEnd, lanes, phase);

            // 4차선 큰 교차로는 차가 더 많고 더 빠르게 지나간다.
            if (denseTraffic) road.SetTraffic(16f, 25f, 0.22f, 0.6f, 34f);
        }

        private CheckpointGate[] CreateCheckpoints()
        {
            CheckpointGate[] gates = new CheckpointGate[CheckpointZs.Length];
            for (int i = 0; i < CheckpointZs.Length; i++)
            {
                float z = CheckpointZs[i];
                gates[i] = CheckpointGate.Spawn(_world, new Vector3(0f, GroundHeightAt(z), z), i + 1);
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
            _timer.SetDuration(5f);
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
            controller.slopeLimit = 50f;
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
            camera.farClipPlane = 420f;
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
            hud.Configure(player.GetComponent<DrunkPlayerController>(), _timer, _homeMarker, _checkpoints);
        }

        // ─────────────────────────────────────────────────────────────────────
        // 장애물
        // ─────────────────────────────────────────────────────────────────────

        private void CreateDummies()
        {
            CreateDummy("Dummy_Student", new Vector3(-2.4f, 0.05f, 9f), CharacterVisual.Palette.Student, 0.5f);
            CreateDummy("Dummy_Ajusshi", new Vector3(2.6f, 0.05f, 15f), CharacterVisual.Palette.Ajusshi, 2.1f);
            CreateDummy("Dummy_Night", new Vector3(1.8f, 0.05f, 116f), CharacterVisual.Palette.Ajusshi, 4.3f);
        }

        private void CreateDummy(string name, Vector3 position, CharacterVisual.Palette palette, float phase)
        {
            GameObject dummy = new GameObject(name);
            dummy.transform.position = position;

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
            // 구간 A · C: 배달 오토바이 4대가 항시 차선·방향·속도를 바꿔가며 순환
            AlleyScooter.SpawnPatrol(_world, 2f, 70f, -2.4f, 12f);
            AlleyScooter.SpawnPatrol(_world, 4f, 73f, 3.6f, 10.4f);
            AlleyScooter.SpawnPatrol(_world, 96f, 172f, 1.6f, 12.6f);
            AlleyScooter.SpawnPatrol(_world, 98f, 170f, -3.4f, 9.8f);

            // 길고양이
            AlleyCat.SpawnVisual(_world, new Vector3(-5.2f, 0f, 20f), new Color(0.92f, 0.54f, 0.18f));
            AlleyCat.SpawnVisual(_world, new Vector3(5.0f, 0f, 44f), new Color(0.18f, 0.18f, 0.22f));
            AlleyCat.SpawnVisual(_world, new Vector3(-5.6f, 0f, 118f), new Color(0.86f, 0.84f, 0.80f));
            AlleyCat.SpawnVisual(_world, new Vector3(5.2f, 0f, 152f), new Color(0.14f, 0.14f, 0.16f));
            AlleyCat.SpawnVisual(_world, new Vector3(-4.8f, GroundHeightAt(214f), 214f), new Color(0.92f, 0.54f, 0.18f));

            // 불시 경찰 4명 — 구간 A 1, 구간 C 2, 구간 E 1
            AlleyPolice.SpawnVisual(_world, new Vector3(3.8f, 0f, 52f), 180f, 14f, false);
            AlleyPolice.SpawnVisual(_world, new Vector3(-3.2f, 0f, 122f), 0f, 16f, false);
            AlleyPolice.SpawnVisual(_world, new Vector3(5.6f, 0f, 156f), 200f, 0f, true);
            AlleyPolice.SpawnVisual(_world, new Vector3(-3.4f, GroundHeightAt(216f), 216f), 20f, 0f, true);
        }

        // ─────────────────────────────────────────────────────────────────────
        // 유틸
        // ─────────────────────────────────────────────────────────────────────

        private static GameObject Spawn(string name, PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Color color, bool withCollider = true)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = scale;

            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = PrototypeMaterials.Get($"world_{ColorUtility.ToHtmlStringRGB(color)}", color);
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

        private static Light SpawnPointLight(string name, Vector3 position, Color color, float intensity, float range)
        {
            GameObject lightObject = new GameObject(name);
            lightObject.transform.position = position;

            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            return light;
        }
    }
}
