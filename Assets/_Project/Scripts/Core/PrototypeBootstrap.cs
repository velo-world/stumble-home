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
    /// 아무 씬(빈 씬 포함)에서 Play만 누르면 회색 박스 골목, 3인칭 카메라, HUD, 플레이어, 더미 취객을 만든다.
    /// 씬에 이미 DrunkPlayerController가 있으면 아무것도 만들지 않는다.
    /// 실제 씬·프리팹 작업이 시작되면 이 컴포넌트를 지우면 된다(Phase 2).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PrototypeBootstrap : MonoBehaviour
    {
        private static bool s_built;
        private bool _built;

        private GameTimer _timer;
        private Transform _homeMarker;
        private Transform _world;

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
            CreateTestStageObstacles();

            NetworkBootstrap net = gameObject.AddComponent<NetworkBootstrap>();
            net.Configure(() =>
            {
                GameObject player = CreatePlayer();
                ThirdPersonCamera cam = Object.FindFirstObjectByType<ThirdPersonCamera>();
                if (cam != null) cam.Configure(player.transform, player.GetComponent<DrunkMeter>());
                CreateHud(player);
            });

            Debug.Log("[STUMBLE HOME] Phase 2 테스트 준비 완료. 좌상단에서 Host / Join / Solo를 선택하세요.", this);
        }

        private void CreateTestStageObstacles()
        {
            AlleyScooter.SpawnVisual(_world, new Vector3(3.4f, 0f, 76f), 76f, -8f, 11.5f);
            AlleyScooter.SpawnVisual(_world, new Vector3(-3.2f, 0f, -8f), -8f, 76f, 10.2f);
            AlleyCat.SpawnVisual(_world, new Vector3(-5.2f, 0f, 20f), new Color(0.92f, 0.54f, 0.18f));
            AlleyCat.SpawnVisual(_world, new Vector3(5.0f, 0f, 44f), new Color(0.18f, 0.18f, 0.22f));
        }

        private static void ConfigureEnvironment()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.11f, 0.13f, 0.19f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.016f;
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

        private void BuildWorld()
        {
            GameObject root = new GameObject("PrototypeWorld");
            _world = root.transform;

            Color asphalt = new Color(0.16f, 0.17f, 0.20f);
            Color concrete = new Color(0.30f, 0.31f, 0.34f);
            Color roadColor = new Color(0.09f, 0.09f, 0.11f);

            // 골목 바닥과 차도
            Spawn("Ground", PrimitiveType.Cube, _world, new Vector3(0f, -0.2f, 30f), new Vector3(18f, 0.4f, 110f), asphalt);
            Spawn("Road", PrimitiveType.Cube, _world, new Vector3(16.5f, -0.2f, 30f), new Vector3(15f, 0.4f, 110f), roadColor);
            Spawn("Curb", PrimitiveType.Cube, _world, new Vector3(9.4f, 0.05f, 30f), new Vector3(0.7f, 0.5f, 110f), concrete);

            for (int i = 0; i < 12; i++)
            {
                Spawn($"Lane_{i}", PrimitiveType.Cube, _world, new Vector3(17f, 0.02f, i * 9f), new Vector3(0.22f, 0.02f, 4f), new Color(0.72f, 0.68f, 0.45f), false);
            }

            // 빌라/상가 — 왼쪽 골목, 오른쪽 큰길 건너
            for (int i = 0; i < 6; i++)
            {
                float z = -6f + i * 16f;
                float height = 9f + (i % 3) * 3f;
                Color facade = new Color(0.17f + 0.015f * (i % 3), 0.17f, 0.21f);

                Spawn($"BuildingL_{i}", PrimitiveType.Cube, _world, new Vector3(-13f, height * 0.5f, z), new Vector3(11f, height, 15f), facade);
                Spawn($"WindowL_{i}", PrimitiveType.Cube, _world, new Vector3(-7.4f, 2.4f + (i % 2) * 3f, z), new Vector3(0.12f, 1.1f, 1.4f), new Color(1f, 0.84f, 0.52f), false);

                Spawn($"BuildingR_{i}", PrimitiveType.Cube, _world, new Vector3(29f, height * 0.5f, z), new Vector3(11f, height, 15f), facade);
            }

            // 편의점 불빛
            Spawn("StoreFront", PrimitiveType.Cube, _world, new Vector3(-7.2f, 1.6f, 14f), new Vector3(0.3f, 3.2f, 5f), new Color(0.35f, 0.95f, 0.9f), false);
            SpawnPointLight("StoreLight", new Vector3(-5.6f, 2.6f, 14f), new Color(0.4f, 1f, 0.92f), 3.2f, 11f);

            // 전봇대(붙잡기) + 가로등
            float[] poleZ = { 6f, 18f, 30f, 42f, 54f, 66f };
            for (int i = 0; i < poleZ.Length; i++)
            {
                GameObject pole = Spawn($"Pole_{i}", PrimitiveType.Cylinder, _world, new Vector3(7.4f, 1.7f, poleZ[i]), new Vector3(0.3f, 1.7f, 0.3f), new Color(0.34f, 0.33f, 0.30f));
                pole.AddComponent<PrototypePole>();
                SpawnPointLight($"Lamp_{i}", new Vector3(6.7f, 3.3f, poleZ[i]), new Color(1f, 0.66f, 0.34f), 2.6f, 9f);
            }

            // 소품
            Spawn($"Crate_0", PrimitiveType.Cube, _world, new Vector3(-6.2f, 0.35f, 7f), new Vector3(1f, 0.7f, 1f), new Color(0.42f, 0.32f, 0.22f));
            Spawn($"Crate_1", PrimitiveType.Cube, _world, new Vector3(6.1f, 0.3f, 22f), new Vector3(0.9f, 0.6f, 0.9f), new Color(0.42f, 0.32f, 0.22f));
            Spawn($"BinBag_0", PrimitiveType.Sphere, _world, new Vector3(-6.6f, 0.32f, 19f), new Vector3(0.8f, 0.7f, 0.8f), new Color(0.14f, 0.20f, 0.16f));
            Spawn($"BinBag_1", PrimitiveType.Sphere, _world, new Vector3(-6.1f, 0.28f, 20.2f), new Vector3(0.7f, 0.6f, 0.7f), new Color(0.14f, 0.20f, 0.16f));
            Spawn("Cone_0", PrimitiveType.Cylinder, _world, new Vector3(10.2f, 0.28f, 12f), new Vector3(0.5f, 0.28f, 0.5f), new Color(0.95f, 0.32f, 0.18f));
            Spawn("Cone_1", PrimitiveType.Cylinder, _world, new Vector3(10.4f, 0.28f, 40f), new Vector3(0.5f, 0.28f, 0.5f), new Color(0.95f, 0.32f, 0.18f));

            // 길 건너 주차된 차
            Spawn("CarBody", PrimitiveType.Cube, _world, new Vector3(14.5f, 0.65f, 26f), new Vector3(2f, 1.1f, 4.4f), new Color(0.22f, 0.26f, 0.35f));
            Spawn("CarCabin", PrimitiveType.Cube, _world, new Vector3(14.5f, 1.45f, 26.4f), new Vector3(1.8f, 0.7f, 2.2f), new Color(0.16f, 0.2f, 0.28f));

            // 골목 끝 벽과 집 현관문
            Spawn("BackWall", PrimitiveType.Cube, _world, new Vector3(0f, 3f, -7f), new Vector3(18f, 6f, 1f), new Color(0.14f, 0.15f, 0.18f));
            Spawn("EndWall", PrimitiveType.Cube, _world, new Vector3(0f, 5f, 79f), new Vector3(20f, 10f, 2f), new Color(0.16f, 0.17f, 0.20f));
            GameObject door = Spawn("HomeDoor", PrimitiveType.Cube, _world, new Vector3(0f, 1.15f, 74f), new Vector3(2.4f, 2.3f, 0.35f), new Color(0.12f, 0.38f, 0.24f));
            Spawn("HomeDoorStep", PrimitiveType.Cube, _world, new Vector3(0f, 0.09f, 72.9f), new Vector3(3.4f, 0.18f, 1.4f), concrete);
            Spawn("HomeSign", PrimitiveType.Cube, _world, new Vector3(0f, 2.75f, 74f), new Vector3(1.5f, 0.45f, 0.08f), new Color(0.3f, 0.95f, 0.45f), false);
            SpawnPointLight("PorchLight", new Vector3(0f, 2.6f, 73.2f), new Color(0.35f, 1f, 0.55f), 3.4f, 10f);

            _homeMarker = door.transform;
        }

        private void CreateTimer()
        {
            GameObject timerObject = new GameObject("[GameTimer]");
            _timer = timerObject.AddComponent<GameTimer>();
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
            camera.farClipPlane = 240f;
            camera.fieldOfView = 62f;
            camera.transform.position = (target != null ? target.position : Vector3.zero) + new Vector3(0f, 2.2f, -4f);

            ThirdPersonCamera follow = camera.GetComponent<ThirdPersonCamera>();
            if (follow == null) follow = camera.gameObject.AddComponent<ThirdPersonCamera>();
            if (target != null) follow.Configure(target, target.GetComponent<DrunkMeter>());
        }

        private void CreateDummies()
        {
            CreateDummy("Dummy_Student", new Vector3(-2.4f, 0.05f, 9f), CharacterVisual.Palette.Student, 0.5f);
            CreateDummy("Dummy_Ajusshi", new Vector3(2.6f, 0.05f, 15f), CharacterVisual.Palette.Ajusshi, 2.1f);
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

        private void CreateHud(GameObject player)
        {
            GameObject hudObject = new GameObject("[PrototypeHUD]");
            PrototypeHUD hud = hudObject.AddComponent<PrototypeHUD>();
            hud.Configure(player.GetComponent<DrunkPlayerController>(), _timer, _homeMarker);
        }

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
