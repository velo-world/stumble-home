using UnityEngine;
using Velo.StumbleHome.Core;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 횡단보도 차도를 좌우로 가로지르는 차량. 신호가 빨간불일 때 끊임없이 지나간다.
    /// 치면 큰 충격량으로 날아가 넘어지고, 화면에 사유가 뜬다(즉사가 아니라 리스폰으로 이어진다).
    /// 스폰할 때 받은 방향(transform.forward)으로만 달리므로 어느 방향으로 꺾인 차도에서도
    /// 차체가 차로를 따라가고, 충돌 판정도 차체 로컬 좌표로 계산한다.
    /// </summary>
    public sealed class AlleyCar : MonoBehaviour
    {
        [Header("주행")]
        [SerializeField, Min(1f)] private float speed = 14f;
        [Tooltip("스폰 지점에서 이 거리만큼 달리면 사라진다.")]
        [SerializeField, Min(1f)] private float travelDistance = 60f;

        [Header("충돌")]
        [SerializeField, Min(1f)] private float launchForce = 26f;
        [SerializeField, Min(0f)] private float upwardForce = 9f;
        [SerializeField, Min(0f)] private float sideScatter = 3.5f;
        [SerializeField, Min(0.2f)] private float hitCooldown = 1.2f;

        private float _travelled;
        private float _cooldown;
        private DrunkPlayerController _player;

        public void Configure(float moveSpeed, float distance)
        {
            speed = Mathf.Max(1f, moveSpeed);
            travelDistance = Mathf.Max(1f, distance);
            _travelled = 0f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_cooldown > 0f) _cooldown -= dt;

            float step = speed * dt;
            transform.position += transform.forward * step;
            _travelled += step;

            CheckPlayerHit();

            if (_travelled >= travelDistance) Destroy(gameObject);
        }

        private void CheckPlayerHit()
        {
            if (_cooldown > 0f) return;
            if (_player == null) _player = Object.FindFirstObjectByType<DrunkPlayerController>();
            if (_player == null || _player.IsRoundOver) return;

            // 이미 나가떨어진 사람을 다시 치면 핀볼처럼 튕겨 나가므로 한 번만 충격을 준다.
            if (_player.IsFalling || _player.CurrentState == DrunkPlayerController.MotionState.Stunned) return;

            Vector3 local = transform.InverseTransformPoint(_player.BodyPosition);
            if (Mathf.Abs(local.z) > 2.6f) return;
            if (Mathf.Abs(local.x) > 1.7f) return;
            if (Mathf.Abs(local.y) > 1.9f) return;

            _cooldown = hitCooldown;

            Vector3 impulse = transform.forward * launchForce
                + transform.right * Random.Range(-sideScatter, sideScatter)
                + Vector3.up * upwardForce;
            _player.ApplyImpactKnockback(impulse, "Hit by a car!");
        }

        public static AlleyCar Create(Transform parent, Vector3 position, Vector3 forward, float speed, float travelDistance)
        {
            GameObject root = new GameObject("Car");
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            root.transform.rotation = Quaternion.LookRotation(forward.sqrMagnitude < 0.0001f ? Vector3.forward : forward.normalized, Vector3.up);

            Color bodyColor = Random.value < 0.5f
                ? new Color(0.20f, 0.24f, 0.33f)
                : new Color(0.48f, 0.47f, 0.45f);
            Color glass = new Color(0.10f, 0.13f, 0.19f);
            Color dark = new Color(0.08f, 0.08f, 0.10f);
            Color headLamp = new Color(1f, 0.95f, 0.72f);
            Color tailLamp = new Color(0.95f, 0.16f, 0.12f);

            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.62f, 0f), new Vector3(1.9f, 0.78f, 4.3f), bodyColor);
            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, 1.24f, -0.15f), new Vector3(1.72f, 0.6f, 2.2f), glass);
            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, 1.03f, 0.05f), new Vector3(1.8f, 0.12f, 2.4f), bodyColor);

            Part(root.transform, PrimitiveType.Cube, new Vector3(-0.62f, 0.62f, 2.17f), new Vector3(0.42f, 0.22f, 0.08f), headLamp);
            Part(root.transform, PrimitiveType.Cube, new Vector3(0.62f, 0.62f, 2.17f), new Vector3(0.42f, 0.22f, 0.08f), headLamp);
            Part(root.transform, PrimitiveType.Cube, new Vector3(-0.62f, 0.66f, -2.17f), new Vector3(0.4f, 0.18f, 0.08f), tailLamp);
            Part(root.transform, PrimitiveType.Cube, new Vector3(0.62f, 0.66f, -2.17f), new Vector3(0.4f, 0.18f, 0.08f), tailLamp);

            Part(root.transform, PrimitiveType.Cylinder, new Vector3(-0.92f, 0.34f, 1.42f), new Vector3(0.68f, 0.12f, 0.68f), dark, Quaternion.Euler(0f, 0f, 90f));
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0.92f, 0.34f, 1.42f), new Vector3(0.68f, 0.12f, 0.68f), dark, Quaternion.Euler(0f, 0f, 90f));
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(-0.92f, 0.34f, -1.42f), new Vector3(0.68f, 0.12f, 0.68f), dark, Quaternion.Euler(0f, 0f, 90f));
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0.92f, 0.34f, -1.42f), new Vector3(0.68f, 0.12f, 0.68f), dark, Quaternion.Euler(0f, 0f, 90f));

            AlleyCar car = root.AddComponent<AlleyCar>();
            car.Configure(speed, travelDistance);
            return car;
        }

        private static void Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Color color, Quaternion? rot = null)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (rot.HasValue) go.transform.localRotation = rot.Value;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = PrototypeMaterials.Get($"car_{ColorUtility.ToHtmlStringRGB(color)}", color);
        }
    }
}
