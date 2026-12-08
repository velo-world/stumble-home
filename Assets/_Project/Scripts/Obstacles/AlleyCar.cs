using UnityEngine;
using Velo.StumbleHome.Core;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 횡단보도 차도를 좌우로 가로지르는 차량. 신호가 빨간불일 때 끊임없이 지나간다.
    /// 치면 큰 충격량으로 날아가 넘어지고, 화면에 사유가 뜬다(즉사가 아니라 리스폰으로 이어진다).
    /// </summary>
    public sealed class AlleyCar : MonoBehaviour
    {
        [Header("주행")]
        [Tooltip("+1이면 +x, -1이면 -x 방향으로 달린다.")]
        [SerializeField] private float direction = 1f;
        [SerializeField, Min(1f)] private float speed = 14f;
        [SerializeField] private float despawnX = 30f;

        [Header("충돌")]
        [SerializeField, Min(1f)] private float launchForce = 26f;
        [SerializeField, Min(0f)] private float upwardForce = 9f;
        [SerializeField, Min(0f)] private float sideScatter = 3.5f;
        [SerializeField, Min(0.2f)] private float hitCooldown = 1.2f;

        private float _cooldown;
        private DrunkPlayerController _player;

        public void Configure(float moveDirection, float moveSpeed, float despawn)
        {
            direction = moveDirection >= 0f ? 1f : -1f;
            speed = Mathf.Max(1f, moveSpeed);
            despawnX = despawn;
            transform.rotation = Quaternion.LookRotation(new Vector3(direction, 0f, 0f), Vector3.up);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_cooldown > 0f) _cooldown -= dt;

            transform.position += new Vector3(direction, 0f, 0f) * (speed * dt);

            CheckPlayerHit();

            bool passed = direction > 0f ? transform.position.x >= despawnX : transform.position.x <= despawnX;
            if (passed) Destroy(gameObject);
        }

        private void CheckPlayerHit()
        {
            if (_cooldown > 0f) return;
            if (_player == null) _player = Object.FindFirstObjectByType<DrunkPlayerController>();
            if (_player == null || _player.IsRoundOver) return;

            // 이미 나가떨어진 사람을 다시 치면 핀볼처럼 튕겨 나가므로 한 번만 충격을 준다.
            if (_player.IsFalling || _player.CurrentState == DrunkPlayerController.MotionState.Stunned) return;

            Vector3 to = _player.BodyPosition - transform.position;
            if (Mathf.Abs(to.z) > 2.1f || Mathf.Abs(to.y) > 1.9f) return;
            if (Mathf.Abs(to.x) > 2.9f) return;

            _cooldown = hitCooldown;

            Vector3 impulse = new Vector3(direction * launchForce, upwardForce, Random.Range(-sideScatter, sideScatter));
            _player.ApplyImpactKnockback(impulse, "Hit by a car!");
        }

        public static AlleyCar Create(Transform parent, float startX, float z, float direction, float speed, float despawnX)
        {
            GameObject root = new GameObject("Car");
            root.transform.SetParent(parent, false);
            root.transform.position = new Vector3(startX, 0f, z);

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
            car.Configure(direction, speed, despawnX);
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
