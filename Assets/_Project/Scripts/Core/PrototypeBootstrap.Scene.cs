using UnityEngine;
using Velo.StumbleHome.Obstacles;
using Velo.StumbleHome.Player;
using Velo.StumbleHome.UI;

namespace Velo.StumbleHome.Core
{
    /// <summary>플레이어 · 카메라 · HUD · 타이머 · 테스트 더미 · 길 장애물 · 스폰 유틸.</summary>
    public sealed partial class PrototypeBootstrap
    {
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
