using UnityEngine;
using Velo.StumbleHome.Core;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 골목을 순찰하거나 모퉁이에 서 있는 불시 경찰.
    /// 두 가지 경우에 발동한다.
    ///  1) 플레이어가 경찰 몸에 닿거나 때렸을 때
    ///  2) 경찰의 시야(각도·거리·시야 차단 없음) 안에서 플레이어가 넘어지는 것을 목격했을 때
    /// 발동하면 "!" 표시와 경고음 뒤 테이저건을 쏜다. 테이저 레이저는 처음 맞는 대상에게 적중하므로
    /// 친구(더미)를 앞에 밀어 두면 친구가 대신 감전된다.
    /// </summary>
    public sealed class AlleyPolice : MonoBehaviour, IPunchable
    {
        private enum PoliceState
        {
            Patrol,
            Suspicious,
            Fire,
            Cooldown
        }

        [Header("순찰")]
        [Tooltip("왕복 이동 거리(m). 0이면 제자리에서 좌우를 살핀다.")]
        [SerializeField, Min(0f)] private float patrolDistance = 12f;
        [SerializeField, Min(0f)] private float patrolSpeed = 1.4f;
        [SerializeField, Min(0f)] private float patrolPause = 1.2f;

        [Header("시야")]
        [SerializeField, Range(20f, 220f)] private float viewAngle = 118f;
        [SerializeField, Min(1f)] private float viewRange = 15f;
        [SerializeField] private LayerMask sightMask = ~0;

        [Header("경고 · 테이저")]
        [SerializeField, Min(0.1f)] private float warningTime = 0.9f;
        [SerializeField, Min(1f)] private float taserRange = 18f;
        [SerializeField, Min(0f)] private float taserCooldown = 3.2f;
        [SerializeField, Min(0.1f)] private float shockDuration = 2.8f;
        [SerializeField, Min(0f)] private float touchRange = 1.35f;
        [SerializeField, Min(0.02f)] private float arcVisibleTime = 0.28f;

        private static int s_alerted;

        /// <summary>지금 플레이어를 쫓고 있는 경찰 수(경고·발사 상태).</summary>
        public static int AlertedCount => s_alerted;
        public static bool AnyAlerted => s_alerted > 0;

        private DrunkPlayerController _player;
        private PrototypeAudio _audio;
        private LineRenderer _arc;
        private GameObject _alertMark;

        private PoliceState _state = PoliceState.Patrol;
        private float _stateTimer;
        private float _cooldownTimer;
        private float _arcTimer;
        private float _pauseTimer;
        private float _scanPhase;
        private float _baseYaw;
        private Vector3 _patrolOrigin;
        private Vector3 _patrolAxis = Vector3.forward;
        private float _patrolOffset;
        private float _patrolDir = 1f;
        private bool _alertedTracked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_alerted = 0;
        }

        /// <summary>
        /// 순찰 거리와 바라보는 방향을 정한다. 순찰은 이 방향 축(_patrolAxis)을 따라 왕복하므로
        /// 90도로 꺾인 골목에서도 길을 벗어나지 않는다.
        /// </summary>
        public void Configure(float patrolLength, bool guardCorner, float facingYaw)
        {
            patrolDistance = guardCorner ? 0f : Mathf.Max(0f, patrolLength);
            transform.rotation = Quaternion.Euler(0f, facingYaw, 0f);
            _patrolAxis = Quaternion.Euler(0f, facingYaw, 0f) * Vector3.forward;
        }

        private void Awake()
        {
            _audio = PrototypeAudio.EnsureOn(gameObject);
            _audio.SetSpatialBlend(0.75f);

            _alertMark = BuildAlertMark();
            _arc = BuildArc();
        }

        private void Start()
        {
            _patrolOrigin = transform.position;
            _baseYaw = transform.eulerAngles.y;
            _patrolAxis = Quaternion.Euler(0f, _baseYaw, 0f) * Vector3.forward;
            _patrolOffset = 0f;
            _patrolDir = 1f;
            _player = Object.FindFirstObjectByType<DrunkPlayerController>();
        }

        private void Update()
        {
            if (_player == null) _player = Object.FindFirstObjectByType<DrunkPlayerController>();

            float dt = Time.deltaTime;
            if (_cooldownTimer > 0f) _cooldownTimer -= dt;
            if (_arcTimer > 0f)
            {
                _arcTimer -= dt;
                if (_arcTimer <= 0f && _arc != null) _arc.enabled = false;
            }

            TrackAlert(_state == PoliceState.Suspicious || _state == PoliceState.Fire);

            switch (_state)
            {
                case PoliceState.Suspicious:
                    _stateTimer -= dt;
                    FacePlayer(dt);
                    if (_stateTimer <= 0f) FireTaser();
                    return;

                case PoliceState.Fire:
                    _stateTimer -= dt;
                    if (_stateTimer <= 0f) EnterCooldown();
                    return;
            }

            Patrol(dt);

            if (_cooldownTimer > 0f) return;
            if (PlayerViolates()) EnterSuspicious();
        }

        private void Patrol(float dt)
        {
            if (patrolDistance <= 0.05f)
            {
                _scanPhase += dt * 0.9f;
                Quaternion look = Quaternion.Euler(0f, _baseYaw + Mathf.Sin(_scanPhase) * 40f, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, 1f - Mathf.Exp(-3f * dt));
                return;
            }

            if (_pauseTimer > 0f)
            {
                _pauseTimer -= dt;
                return;
            }

            float half = patrolDistance * 0.5f;
            _patrolOffset += _patrolDir * patrolSpeed * dt;

            if (_patrolOffset >= half)
            {
                _patrolOffset = half;
                _patrolDir = -1f;
                _pauseTimer = patrolPause;
            }
            else if (_patrolOffset <= -half)
            {
                _patrolOffset = -half;
                _patrolDir = 1f;
                _pauseTimer = patrolPause;
            }

            transform.position = _patrolOrigin + _patrolAxis * _patrolOffset;
            Quaternion facing = Quaternion.LookRotation(_patrolAxis * _patrolDir, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, facing, 1f - Mathf.Exp(-7f * dt));
        }

        private bool PlayerViolates()
        {
            if (_player == null || _player.IsRoundOver) return false;

            Vector3 body = _player.BodyPosition;
            Vector3 flat = body - transform.position;
            flat.y = 0f;
            if (flat.magnitude <= touchRange) return true;

            // 넘어지는 모습을 시야에 담았을 때만 발동한다.
            if (!_player.IsFalling) return false;
            return InSight(body);
        }

        private bool InSight(Vector3 target)
        {
            Vector3 eye = transform.position + Vector3.up * 1.55f;
            Vector3 toTarget = target + Vector3.up * 0.4f - eye;
            float distance = toTarget.magnitude;
            if (distance < 0.05f || distance > viewRange) return false;

            Vector3 direction = toTarget / distance;
            if (Vector3.Angle(transform.forward, direction) > viewAngle * 0.5f) return false;

            Transform blocker = FindFirstBlocker(eye, direction, distance + 0.4f);
            return blocker == null || blocker == _player.transform || blocker.IsChildOf(_player.transform);
        }

        private Transform FindFirstBlocker(Vector3 origin, Vector3 direction, float distance)
        {
            if (!FindFirstHit(origin, direction, distance, out RaycastHit hit)) return null;
            return hit.collider != null ? hit.collider.transform : null;
        }

        private bool FindFirstHit(Vector3 origin, Vector3 direction, float distance, out RaycastHit nearest)
        {
            nearest = default;
            bool found = false;
            float best = float.MaxValue;

            RaycastHit[] hits = Physics.RaycastAll(origin, direction, distance, sightMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider collider = hits[i].collider;
                if (collider == null) continue;
                Transform hitTransform = collider.transform;
                if (hitTransform == transform || hitTransform.IsChildOf(transform)) continue;
                if (hits[i].distance >= best) continue;
                best = hits[i].distance;
                nearest = hits[i];
                found = true;
            }

            return found;
        }

        private void EnterSuspicious()
        {
            _state = PoliceState.Suspicious;
            _stateTimer = warningTime;
            _pauseTimer = 0f;
            if (_alertMark != null) _alertMark.SetActive(true);
            if (_audio != null) _audio.PlayAlert();
        }

        private void EnterCooldown()
        {
            _state = PoliceState.Cooldown;
            _stateTimer = 0f;
            _cooldownTimer = taserCooldown;
            if (_alertMark != null) _alertMark.SetActive(false);
        }

        private void FacePlayer(float dt)
        {
            if (_player == null) return;
            Vector3 to = _player.BodyPosition - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude < 0.0001f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to.normalized, Vector3.up), 1f - Mathf.Exp(-9f * dt));
        }

        private void FireTaser()
        {
            _state = PoliceState.Fire;
            _stateTimer = 0.24f;
            _cooldownTimer = taserCooldown;
            if (_audio != null) _audio.PlayTaser();
            if (_alertMark != null) _alertMark.SetActive(true);

            Vector3 muzzle = transform.position + Vector3.up * 1.45f + transform.forward * 0.35f;
            Vector3 aim = _player != null ? _player.BodyPosition + Vector3.up * 0.45f : muzzle + transform.forward * taserRange;
            Vector3 to = aim - muzzle;
            float reach = Mathf.Min(to.magnitude, taserRange);
            Vector3 direction = to.sqrMagnitude > 0.0001f ? to.normalized : transform.forward;

            Vector3 endpoint = muzzle + direction * reach;
            if (FindFirstHit(muzzle, direction, reach, out RaycastHit hit))
            {
                endpoint = hit.point;
                EquipShock(hit.collider);
            }

            ShowArc(muzzle, endpoint);
        }

        private void EquipShock(Collider hit)
        {
            DrunkPlayerController victim = hit.GetComponentInParent<DrunkPlayerController>();
            if (victim != null)
            {
                victim.ApplyTaserShock(shockDuration);
                return;
            }

            PrototypeDummy dummy = hit.GetComponentInParent<PrototypeDummy>();
            if (dummy != null) dummy.ApplyTaserShock(shockDuration);
        }

        private void ShowArc(Vector3 from, Vector3 to)
        {
            if (_arc == null) return;
            _arc.SetPosition(0, from);
            _arc.SetPosition(1, to);
            _arc.enabled = true;
            _arcTimer = arcVisibleTime;
        }

        private void TrackAlert(bool alerted)
        {
            if (alerted == _alertedTracked) return;
            _alertedTracked = alerted;
            s_alerted += alerted ? 1 : -1;
            if (s_alerted < 0) s_alerted = 0;
        }

        private void OnDisable()
        {
            TrackAlert(false);
        }

        void IPunchable.ReceivePunch(Vector3 impulse, Vector3 hitPoint, GameObject source, float amount)
        {
            if (_state == PoliceState.Suspicious || _state == PoliceState.Fire) return;
            _cooldownTimer = 0f;
            EnterSuspicious();
        }

        private GameObject BuildAlertMark()
        {
            GameObject mark = new GameObject("AlertMark");
            mark.transform.SetParent(transform, false);
            mark.transform.localPosition = new Vector3(0f, 2.42f, 0f);

            Color red = new Color(1f, 0.25f, 0.2f);
            Part(mark.transform, PrimitiveType.Cube, new Vector3(0f, 0.16f, 0f), new Vector3(0.13f, 0.42f, 0.13f), red);
            Part(mark.transform, PrimitiveType.Sphere, new Vector3(0f, -0.16f, 0f), new Vector3(0.15f, 0.15f, 0.15f), red);
            mark.SetActive(false);
            return mark;
        }

        private LineRenderer BuildArc()
        {
            GameObject arcObject = new GameObject("TaserArc");
            arcObject.transform.SetParent(transform, false);
            LineRenderer line = arcObject.AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.startWidth = 0.075f;
            line.endWidth = 0.03f;
            line.numCapVertices = 2;
            line.sharedMaterial = PrototypeMaterials.GetEmissive("taser_arc", new Color(0.62f, 0.88f, 1f), 3.5f);
            line.enabled = false;
            return line;
        }

        public static GameObject SpawnVisual(Transform parent, Vector3 position, float facingYaw, float patrolLength, bool guardCorner)
        {
            GameObject root = new GameObject("Police");
            root.transform.SetParent(parent, false);
            root.transform.position = position;

            Color uniform = new Color(0.13f, 0.17f, 0.30f);
            Color vest = new Color(0.72f, 0.92f, 0.18f);
            Color skin = new Color(0.98f, 0.80f, 0.68f);
            Color dark = new Color(0.08f, 0.08f, 0.10f);
            Color belt = new Color(0.10f, 0.10f, 0.12f);

            Transform body = root.transform;

            Part(body, PrimitiveType.Capsule, new Vector3(-0.13f, 0.45f, 0f), new Vector3(0.22f, 0.32f, 0.22f), uniform);
            Part(body, PrimitiveType.Capsule, new Vector3(0.13f, 0.45f, 0f), new Vector3(0.22f, 0.32f, 0.22f), uniform);
            Part(body, PrimitiveType.Cube, new Vector3(-0.13f, 0.10f, 0.04f), new Vector3(0.24f, 0.12f, 0.34f), dark);
            Part(body, PrimitiveType.Cube, new Vector3(0.13f, 0.10f, 0.04f), new Vector3(0.24f, 0.12f, 0.34f), dark);

            Part(body, PrimitiveType.Capsule, new Vector3(0f, 1.02f, 0f), new Vector3(0.60f, 0.34f, 0.50f), uniform);
            Part(body, PrimitiveType.Cube, new Vector3(0f, 1.06f, 0f), new Vector3(0.66f, 0.48f, 0.56f), vest);
            Part(body, PrimitiveType.Cube, new Vector3(0f, 0.80f, 0f), new Vector3(0.64f, 0.10f, 0.54f), belt);

            Part(body, PrimitiveType.Capsule, new Vector3(-0.35f, 1.00f, 0f), new Vector3(0.17f, 0.30f, 0.17f), uniform);
            Part(body, PrimitiveType.Capsule, new Vector3(0.35f, 1.00f, 0f), new Vector3(0.17f, 0.30f, 0.17f), uniform);
            Part(body, PrimitiveType.Sphere, new Vector3(-0.35f, 0.70f, 0.02f), new Vector3(0.17f, 0.17f, 0.17f), skin);
            Part(body, PrimitiveType.Sphere, new Vector3(0.35f, 0.70f, 0.02f), new Vector3(0.17f, 0.17f, 0.17f), skin);

            Part(body, PrimitiveType.Sphere, new Vector3(0f, 1.52f, 0f), new Vector3(0.36f, 0.36f, 0.36f), skin);
            Part(body, PrimitiveType.Cylinder, new Vector3(0f, 1.73f, 0f), new Vector3(0.40f, 0.045f, 0.40f), uniform);
            Part(body, PrimitiveType.Cube, new Vector3(0f, 1.69f, 0.21f), new Vector3(0.36f, 0.04f, 0.20f), dark);

            Part(body, PrimitiveType.Cube, new Vector3(-0.12f, 1.14f, 0.29f), new Vector3(0.08f, 0.08f, 0.03f), new Color(0.95f, 0.85f, 0.35f));
            Part(body, PrimitiveType.Cube, new Vector3(0.10f, 1.22f, 0.29f), new Vector3(0.12f, 0.05f, 0.02f), new Color(0.92f, 0.92f, 0.95f));

            // 손에 든 테이저건
            Part(body, PrimitiveType.Cube, new Vector3(0.35f, 0.74f, 0.18f), new Vector3(0.14f, 0.12f, 0.30f), dark);
            Part(body, PrimitiveType.Cube, new Vector3(0.35f, 0.74f, 0.36f), new Vector3(0.10f, 0.07f, 0.06f), new Color(0.95f, 0.85f, 0.20f));

            // 손전등
            Part(body, PrimitiveType.Cylinder, new Vector3(-0.30f, 1.16f, 0.24f), new Vector3(0.09f, 0.12f, 0.09f), new Color(0.30f, 0.31f, 0.34f), Quaternion.Euler(90f, 0f, 0f));
            GameObject lampObject = new GameObject("Flashlight");
            lampObject.transform.SetParent(root.transform, false);
            lampObject.transform.localPosition = new Vector3(-0.30f, 1.18f, 0.34f);
            Light spot = lampObject.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.color = new Color(1f, 0.96f, 0.82f);
            spot.intensity = 6.5f;
            spot.range = 15f;
            spot.spotAngle = 52f;
            spot.shadows = LightShadows.None;

            AlleyPolice police = root.AddComponent<AlleyPolice>();
            police.Configure(patrolLength, guardCorner, facingYaw);

            // 때리기\u00b7발차기 판정과 몸 충돌을 위해 몸통 콜라이더를 남긴다.
            CapsuleCollider bodyCollider = root.AddComponent<CapsuleCollider>();
            bodyCollider.height = 1.8f;
            bodyCollider.radius = 0.34f;
            bodyCollider.center = new Vector3(0f, 0.9f, 0f);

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
            if (r != null) r.sharedMaterial = PrototypeMaterials.Get($"police_{ColorUtility.ToHtmlStringRGB(color)}", color);
        }
    }
}
