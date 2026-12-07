using UnityEngine;
using Velo.StumbleHome.Core;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 골목길을 빠르게 지나가는 배달 오토바이.
    /// 부딪히면 플레이어를 크게 날려 보내거나(기본) 즉사 처리한다.
    /// </summary>
    public sealed class AlleyScooter : MonoBehaviour
    {
        [Header("주행")]
        [SerializeField, Min(1f)] private float speed = 11.5f;
        [SerializeField] private float startZ = 76f;
        [SerializeField] private float endZ = -8f;

        [Header("충돌")]
        [SerializeField] private bool lethalOnHit = false;
        [SerializeField, Min(1f)] private float launchForce = 18f;
        [SerializeField, Min(1f)] private float upwardForce = 8.5f;
        [SerializeField, Min(0.2f)] private float hitCooldown = 1.5f;

        private float _cooldown;
        private Vector3 _travelDir;
        private DrunkPlayerController _player;

        public void Configure(float zStart, float zEnd, float moveSpeed)
        {
            startZ = zStart;
            endZ = zEnd;
            speed = moveSpeed;
            _travelDir = (endZ >= startZ ? Vector3.forward : Vector3.back);
            transform.rotation = Quaternion.LookRotation(_travelDir, Vector3.up);
        }

        private void Start()
        {
            if (_travelDir == Vector3.zero)
            {
                _travelDir = (endZ >= startZ ? Vector3.forward : Vector3.back);
                transform.rotation = Quaternion.LookRotation(_travelDir, Vector3.up);
            }
            _player = Object.FindFirstObjectByType<DrunkPlayerController>();
        }

        private void Update()
        {
            if (_cooldown > 0f) _cooldown -= Time.deltaTime;

            transform.position += _travelDir * (speed * Time.deltaTime);

            bool passedEnd = _travelDir.z < 0f ? transform.position.z <= endZ : transform.position.z >= endZ;
            if (passedEnd)
            {
                Vector3 pos = transform.position;
                pos.z = startZ;
                transform.position = pos;
            }

            CheckPlayerHit();
        }

        private void CheckPlayerHit()
        {
            if (_cooldown > 0f) return;
            if (_player == null) _player = Object.FindFirstObjectByType<DrunkPlayerController>();
            if (_player == null || _player.IsRoundOver) return;

            Vector3 pPos = _player.BodyPosition;
            Vector3 toPlayer = pPos - transform.position;
            float horizDist = new Vector2(toPlayer.x, toPlayer.z).magnitude;
            if (horizDist > 1.15f || Mathf.Abs(toPlayer.y) > 1.5f) return;

            _cooldown = hitCooldown;

            if (lethalOnHit)
            {
                _player.EndRound(false, "Hit by delivery scooter!");
                return;
            }

            Vector3 sideBounce = Vector3.Cross(Vector3.up, _travelDir).normalized * (toPlayer.x >= 0f ? 1f : -1f);
            Vector3 impulse = (_travelDir * 0.7f + sideBounce * 0.55f).normalized * launchForce + Vector3.up * upwardForce;

            _player.KnockDown("Hit by delivery scooter!", impulse);
            CharacterVisual visual = _player.GetComponentInChildren<CharacterVisual>();
            if (visual != null) visual.AddPelvisImpulse(impulse);
        }

        public static GameObject SpawnVisual(Transform parent, Vector3 position, float zStart, float zEnd, float moveSpeed)
        {
            GameObject root = new GameObject("DeliveryScooter");
            root.transform.SetParent(parent, false);
            root.transform.position = position;

            Color bodyRed = new Color(0.84f, 0.16f, 0.16f);
            Color dark = new Color(0.12f, 0.12f, 0.14f);
            Color boxWhite = new Color(0.92f, 0.92f, 0.90f);

            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.42f, 0f), new Vector3(0.55f, 0.38f, 1.45f), bodyRed);
            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.78f, 0.42f), new Vector3(0.58f, 0.50f, 0.25f), bodyRed);
            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.98f, -0.42f), new Vector3(0.56f, 0.50f, 0.56f), boxWhite);
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.24f, 0.54f), new Vector3(0.46f, 0.10f, 0.46f), dark, Quaternion.Euler(0f, 0f, 90f));
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.24f, -0.54f), new Vector3(0.46f, 0.10f, 0.46f), dark, Quaternion.Euler(0f, 0f, 90f));

            GameObject lightHost = new GameObject("Headlight");
            lightHost.transform.SetParent(root.transform, false);
            lightHost.transform.localPosition = new Vector3(0f, 0.75f, 0.75f);
            Light spot = lightHost.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.color = new Color(1f, 0.94f, 0.72f);
            spot.intensity = 5.5f;
            spot.range = 14f;
            spot.spotAngle = 48f;

            AlleyScooter scooter = root.AddComponent<AlleyScooter>();
            scooter.Configure(zStart, zEnd, moveSpeed);
            return root;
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
            if (r != null) r.sharedMaterial = PrototypeMaterials.Get($"scooter_{ColorUtility.ToHtmlStringRGB(color)}", color);
        }
    }
}
