using UnityEngine;
using Velo.StumbleHome.Core;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 골목길을 빠르게 지나가는 배달 오토바이.
    /// 부딪히면 플레이어를 크게 날려 보내거나(기본) 즉사 처리한다.
    /// 맡은 구간(CourseSegment)의 진행 축을 따라 방향·차선·속도를 계속 바꿔가며 항시 순환하므로,
    /// 90도로 꺾이거나 대각선으로 꺾인 골목에서도 도로 밖으로 뚫고 나가지 않는다.
    /// </summary>
    public sealed class AlleyScooter : MonoBehaviour
    {
        [Header("주행 · 랜덤 스폰")]
        [SerializeField, Min(1f)] private float minSpeed = 9.5f;
        [SerializeField, Min(1f)] private float maxSpeed = 14.5f;
        [SerializeField] private float minLaneOffset = -5.5f;
        [SerializeField] private float maxLaneOffset = 5.5f;
        [SerializeField, Min(0f)] private float respawnDelay = 0.8f;

        [Header("충돌")]
        [SerializeField] private bool lethalOnHit = false;
        [SerializeField, Min(1f)] private float launchForce = 18f;
        [SerializeField, Min(1f)] private float upwardForce = 8.5f;
        [SerializeField, Min(0.2f)] private float hitCooldown = 1.5f;

        private CourseSegment _route;
        private bool _hasRoute;
        private float _speed;
        private float _laneOffset;
        private float _direction = 1f;
        private float _travelled;
        private float _cooldown;
        private float _waitTimer;
        private DrunkPlayerController _player;

        /// <summary>순환할 구간과 첫 차선·속도를 정한다. 생성 직후 호출한다.</summary>
        public void ConfigureRoute(CourseSegment route, float laneOffset, float moveSpeed)
        {
            _route = route;
            _hasRoute = true;
            _speed = moveSpeed > 0f ? moveSpeed : Random.Range(minSpeed, maxSpeed);
            _laneOffset = ClampLane(laneOffset);
            _direction = Random.value < 0.5f ? 1f : -1f;
            _travelled = Mathf.Lerp(0.05f, 0.95f, Random.value) * _route.Length;
            PlaceOnRoute();
        }

        private float ClampLane(float value)
        {
            float limit = Mathf.Max(0.5f, _route.Width * 0.5f - 1.6f);
            return Mathf.Clamp(value, -limit, limit);
        }

        private void Start()
        {
            if (_speed <= 0f) _speed = Random.Range(minSpeed, maxSpeed);
            _player = Object.FindFirstObjectByType<DrunkPlayerController>();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_cooldown > 0f) _cooldown -= dt;
            if (!_hasRoute) return;

            if (_waitTimer > 0f)
            {
                _waitTimer -= dt;
                if (_waitTimer <= 0f) RespawnRandom();
                return;
            }

            _travelled += _direction * _speed * dt;

            if (_travelled >= _route.Length || _travelled <= 0f)
            {
                _travelled = Mathf.Clamp(_travelled, 0f, _route.Length);
                PlaceOnRoute();
                _waitTimer = Random.Range(respawnDelay * 0.4f, respawnDelay * 1.6f);
                return;
            }

            PlaceOnRoute();
            CheckPlayerHit();
        }

        private void PlaceOnRoute()
        {
            transform.position = _route.PointAt(_travelled) + _route.Right * _laneOffset;
            transform.rotation = Quaternion.LookRotation(_route.Forward * _direction, Vector3.up);
        }

        private void RespawnRandom()
        {
            if (_player == null) _player = Object.FindFirstObjectByType<DrunkPlayerController>();

            bool forward = Random.value < 0.5f;
            _direction = forward ? 1f : -1f;
            _speed = Random.Range(minSpeed, maxSpeed);
            _laneOffset = ClampLane(Random.Range(minLaneOffset, maxLaneOffset));

            float span = Mathf.Max(10f, _route.Length);
            float anchor = _player != null ? _route.ProjectDistance(_player.BodyPosition) : span * 0.5f;
            float gap = Random.Range(18f, Mathf.Max(20f, span * 0.6f));

            // 플레이어 뒤쪽(진행 반대편)에서 나타난다.
            _travelled = forward
                ? Mathf.Clamp(anchor - gap, 1f, span - 4f)
                : Mathf.Clamp(anchor + gap, 4f, span - 1f);

            PlaceOnRoute();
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

            Vector3 forward = transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float lateralSign = Vector3.Dot(toPlayer, right) >= 0f ? 1f : -1f;
            Vector3 impulse = (forward * 0.7f + right * (0.55f * lateralSign)).normalized * launchForce + Vector3.up * upwardForce;

            _player.KnockDown("Hit by delivery scooter!", impulse);
            CharacterVisual visual = _player.GetComponentInChildren<CharacterVisual>();
            if (visual != null) visual.AddPelvisImpulse(impulse);
        }

        public static GameObject SpawnPatrol(Transform parent, CourseSegment route, float laneOffset, float speed)
        {
            GameObject root = new GameObject("DeliveryScooter");
            root.transform.SetParent(parent, false);
            root.transform.position = route.PointAt(route.Length * 0.5f);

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
            spot.shadows = LightShadows.None;

            AlleyScooter scooter = root.AddComponent<AlleyScooter>();
            scooter.ConfigureRoute(route, laneOffset, speed);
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
