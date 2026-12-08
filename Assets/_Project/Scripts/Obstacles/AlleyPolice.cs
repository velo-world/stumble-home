using UnityEngine;
using Velo.StumbleHome.Core;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 골목을 순찰하는 불시 경찰.
    /// 손전등(스포트라이트)을 앞으로 비추며 제자리나 순찰 경로에서 좌우로 천천히 훑고,
    /// 그 빛에 플레이어가 들어오면 짧은 경고(노랑→빨강) 뒤 테이저건을 쏜다.
    /// 발동 조건
    ///  1) 스포트라이트 원뿔(사거리·각도·차폐) 안에 플레이어가 들어올 때
    ///  2) 플레이어가 경찰 몸에 닿거나 때렸을 때
    ///  3) 경찰의 시야 안에서 플레이어가 넘어지는 것을 목격했을 때
    /// 콘 메시·Spot Light·감지 판정이 모두 spotRange/spotAngle/spotPitch를 그대로 쓰므로
    /// "빛에 안 닿았는데 맞는다"거나 "빛 안에 있는데 안 쏜다"는 어긋남이 없다.
    /// 테이저 레이저는 처음 맞는 대상에게 적중하므로 친구(더미)를 앞에 밀어 두면 친구가 대신 감전된다.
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

        /// <summary>손전등이 붙은 손의 위치(경찰 로컬 좌표).</summary>
        private static readonly Vector3 LampLocalPosition = new Vector3(-0.30f, 1.18f, 0.34f);

        [Header("순찰")]
        [Tooltip("왕복 이동 거리(m). 0이면 제자리에서 좌우를 살핀다.")]
        [SerializeField, Min(0f)] private float patrolDistance = 12f;
        [SerializeField, Min(0f)] private float patrolSpeed = 1.4f;
        [SerializeField, Min(0f)] private float patrolPause = 1.2f;

        [Header("스포트라이트")]
        [Tooltip("빛이 닿는 거리(m). 콘 메시·Spot Light·감지 판정이 같은 값을 쓴다.")]
        [SerializeField, Min(2f)] private float spotRange = 11f;
        [Tooltip("빛 원뿔의 전체 각도(도).")]
        [SerializeField, Range(10f, 120f)] private float spotAngle = 42f;
        [Tooltip("손전등을 아래로 숙이는 각도(도). 바닥에 비치는 자리가 정해진다.")]
        [SerializeField, Range(2f, 30f)] private float spotPitch = 10f;
        [SerializeField, Min(0f)] private float spotIntensity = 6.5f;
        [Tooltip("제자리에서 좌우로 훑는 폭(도).")]
        [SerializeField, Range(0f, 85f)] private float scanAngle = 46f;
        [Tooltip("빛을 한 번 좌우로 훑는 데 걸리는 시간(초).")]
        [SerializeField, Min(0.5f)] private float scanPeriod = 6.5f;
        [SerializeField] private Color spotColor = new Color(1f, 0.96f, 0.82f);
        [SerializeField] private Color warningColor = new Color(1f, 0.78f, 0.16f);
        [SerializeField] private Color hostileColor = new Color(1f, 0.16f, 0.12f);
        [SerializeField, Range(0f, 1f)] private float spotBaseAlpha = 0.30f;
        [SerializeField, Range(0f, 1f)] private float spotAlertAlpha = 0.70f;

        [Header("시야")]
        [SerializeField, Range(20f, 220f)] private float viewAngle = 118f;
        [SerializeField, Min(1f)] private float viewRange = 15f;
        [SerializeField] private LayerMask sightMask = ~0;

        [Header("경고 · 테이저")]
        [Tooltip("플레이어가 빛에 잡혔을 때 쏘기까지의 유예(초). 노랑→빨강으로 변한다.")]
        [SerializeField, Min(0.05f)] private float spotWarningTime = 0.3f;
        [Tooltip("몸에 닿거나 때렸을 때, 넘어지는 것을 목격했을 때의 경고 시간(초).")]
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

        private Transform _lampPivot;
        private Light _spotLight;
        private Transform _pool;
        private Material _glowMaterial;
        private Vector3 _poolLocalPosition;
        private Color _beamTint = Color.white;
        private float _beamAlpha;

        private PoliceState _state = PoliceState.Patrol;
        private float _stateTimer;
        private float _warnDuration = 1f;
        private float _cooldownTimer;
        private float _arcTimer;
        private float _pauseTimer;
        private float _scanPhase;
        private float _baseYaw;
        private Vector3 _patrolOrigin;
        private Vector3 _patrolAxis = Vector3.forward;
        private float _patrolOffset;
        private float _patrolDir = 1f;
        private bool _aimAtPlayer;
        private bool _alertedTracked;
        private readonly RaycastHit[] _groundHits = new RaycastHit[12];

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
            BuildSpotlight();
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
            UpdateSpotlightColor(dt);
            UpdateSpotlightPool();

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

            if (PlayerViolates())
            {
                EnterSuspicious(warningTime, true);
                return;
            }

            if (PlayerInSpotlight()) EnterSuspicious(spotWarningTime, false);
        }

        private void Patrol(float dt)
        {
            // 걷든 서 있든 빛은 쉬지 않고 좌우로 훑는다. 이 틈으로 지나가거나 앞사람 뒤에 숨는 것이 회피 타이밍이 된다.
            _scanPhase += dt * (Mathf.PI * 2f / Mathf.Max(0.5f, scanPeriod));
            float scanYaw = Mathf.Sin(_scanPhase) * scanAngle;

            float walkYaw = _baseYaw;
            if (patrolDistance > 0.05f) walkYaw = WalkStep(dt);

            Quaternion look = Quaternion.Euler(0f, walkYaw + scanYaw, 0f);
            transform.rotation = Quaternion.Slerp(transform.rotation, look, 1f - Mathf.Exp(-3.2f * dt));
        }

        /// <summary>순찰 축을 따라 왕복하며, 지금 걷는 방향의 yaw를 돌려준다.</summary>
        private float WalkStep(float dt)
        {
            if (_pauseTimer > 0f)
            {
                _pauseTimer -= dt;
            }
            else
            {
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
            }

            Vector3 axis = _patrolAxis * _patrolDir;
            return Mathf.Atan2(axis.x, axis.z) * Mathf.Rad2Deg;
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

        /// <summary>지금 빛에 잡혀도 되는 상태인지. 테이저에 맞아 쓰러져 있거나 일어나는 중이면 잡지 않는다.</summary>
        private bool PlayerCatchable()
        {
            if (_player == null || _player.IsRoundOver) return false;
            if (_player.IsTased) return false;
            return _player.CurrentState != DrunkPlayerController.MotionState.GettingUp;
        }

        /// <summary>플레이어 몸이 스포트라이트 원뿔 안에 있고, 그 사이를 벽·장애물·앞사람이 가리지 않았는지.</summary>
        private bool PlayerInSpotlight()
        {
            if (_lampPivot == null || !PlayerCatchable()) return false;

            Vector3 body = _player.BodyPosition;
            return IsLit(body + Vector3.up * 0.30f) || IsLit(body + Vector3.up * 1.00f);
        }

        private bool IsLit(Vector3 point)
        {
            Vector3 origin = _lampPivot.position;
            Vector3 to = point - origin;
            float distance = to.magnitude;
            if (distance < 0.05f || distance > spotRange) return false;

            Vector3 direction = to / distance;
            if (Vector3.Angle(_lampPivot.forward, direction) > spotAngle * 0.5f) return false;

            if (!FindFirstHit(origin, direction, distance + 0.3f, out RaycastHit hit)) return false;
            Transform hitTransform = hit.collider.transform;
            return hitTransform == _player.transform || hitTransform.IsChildOf(_player.transform);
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

        private void EnterSuspicious(float duration, bool aimAtPlayer)
        {
            _state = PoliceState.Suspicious;
            _stateTimer = Mathf.Max(0.02f, duration);
            _warnDuration = _stateTimer;
            _aimAtPlayer = aimAtPlayer;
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
            Vector3 beam = _lampPivot != null ? _lampPivot.forward : transform.forward;

            // 빛에 잡힌 채 아직 빛 안에 있으면 그 몸을 노리고, 이미 빛을 벗어났으면 빛이 향한 쪽으로 쏜다.
            bool chase = _player != null && (_aimAtPlayer || PlayerInSpotlight());

            Vector3 direction;
            float reach;
            if (chase)
            {
                Vector3 to = _player.BodyPosition + Vector3.up * 0.45f - muzzle;
                reach = Mathf.Min(to.magnitude, taserRange);
                direction = to.sqrMagnitude > 0.0001f ? to.normalized : beam;
            }
            else
            {
                reach = Mathf.Min(taserRange, spotRange);
                direction = beam;
            }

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
            EnterSuspicious(warningTime, true);
        }

        // ─────────────────────────────────────────────────────────────────────
        // 스포트라이트: 손전등 손 위치에 피벗을 두고 빛·콘 메시·바닥 조명을 모두 여기서 만든다.
        // ─────────────────────────────────────────────────────────────────────

        private void BuildSpotlight()
        {
            _lampPivot = new GameObject("SpotlightPivot").transform;
            _lampPivot.SetParent(transform, false);
            _lampPivot.localPosition = LampLocalPosition;
            _lampPivot.localRotation = Quaternion.Euler(spotPitch, 0f, 0f);

            GameObject lightObject = new GameObject("Spotlight");
            lightObject.transform.SetParent(_lampPivot, false);
            lightObject.transform.localPosition = Vector3.zero;
            _spotLight = lightObject.AddComponent<Light>();
            _spotLight.type = LightType.Spot;
            _spotLight.color = spotColor;
            _spotLight.intensity = spotIntensity;
            _spotLight.range = spotRange;
            _spotLight.spotAngle = spotAngle;
            _spotLight.shadows = LightShadows.None;

            Shader glowShader = PrototypeMaterials.GetGlowShader();
            if (glowShader == null) return;

            _glowMaterial = new Material(glowShader) { name = "Prototype_PoliceSpotlight" };
            // 스프라이트용 셰이더를 3D 빛줄기에 쓰므로 깊이 판정을 일반 불투명 물체와 같게 고정한다.
            _glowMaterial.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
            _beamTint = spotColor;
            _beamAlpha = spotBaseAlpha;
            SetGlowColor(_beamTint, _beamAlpha);

            GameObject beamObject = new GameObject("SpotlightBeam");
            beamObject.transform.SetParent(_lampPivot, false);
            MeshFilter beamFilter = beamObject.AddComponent<MeshFilter>();
            beamFilter.sharedMesh = BuildConeMesh();
            MeshRenderer beamRenderer = beamObject.AddComponent<MeshRenderer>();
            beamRenderer.sharedMaterial = _glowMaterial;
            beamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            beamRenderer.receiveShadows = false;

            float halfAngle = spotAngle * 0.5f * Mathf.Deg2Rad;
            float pitch = Mathf.Max(2f, spotPitch) * Mathf.Deg2Rad;
            float groundDistance = Mathf.Clamp(LampLocalPosition.y / Mathf.Tan(pitch), 2f, spotRange);
            float poolWidth = Mathf.Max(0.6f, Mathf.Tan(halfAngle) * groundDistance);

            GameObject poolObject = new GameObject("SpotlightPool");
            poolObject.transform.SetParent(transform, false);
            _pool = poolObject.transform;
            _poolLocalPosition = new Vector3(0f, 0.03f, groundDistance);
            _pool.localPosition = _poolLocalPosition;
            _pool.localRotation = Quaternion.identity;
            _pool.localScale = new Vector3(poolWidth, 1f, poolWidth * 1.7f);

            MeshFilter poolFilter = poolObject.AddComponent<MeshFilter>();
            poolFilter.sharedMesh = BuildPoolMesh();
            MeshRenderer poolRenderer = poolObject.AddComponent<MeshRenderer>();
            poolRenderer.sharedMaterial = _glowMaterial;
            poolRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            poolRenderer.receiveShadows = false;
        }

        /// <summary>바닥 조명이 계단·오르막에서도 지면에 붙어 있도록 매 프레임 아래로 쏘아 높이를 맞춘다.</summary>
        private void UpdateSpotlightPool()
        {
            if (_pool == null) return;

            Vector3 world = transform.TransformPoint(_poolLocalPosition);
            int count = Physics.RaycastNonAlloc(world + Vector3.up * 2.5f, Vector3.down, _groundHits, 7f, sightMask, QueryTriggerInteraction.Ignore);

            float best = float.MaxValue;
            float groundY = 0f;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                Collider collider = _groundHits[i].collider;
                if (collider == null) continue;
                Transform hitTransform = collider.transform;
                if (hitTransform == transform || hitTransform.IsChildOf(transform)) continue;
                if (_groundHits[i].distance >= best) continue;
                best = _groundHits[i].distance;
                groundY = _groundHits[i].point.y;
                found = true;
            }

            if (found) world.y = groundY + 0.03f;
            _pool.position = world;
        }

        private void UpdateSpotlightColor(float dt)
        {
            Color tint;
            float alpha;

            switch (_state)
            {
                case PoliceState.Suspicious:
                {
                    float progress = 1f - Mathf.Clamp01(_stateTimer / Mathf.Max(0.01f, _warnDuration));
                    tint = Color.Lerp(warningColor, hostileColor, progress);
                    alpha = Mathf.Lerp(spotBaseAlpha, spotAlertAlpha, progress);
                    break;
                }
                case PoliceState.Fire:
                    tint = hostileColor;
                    alpha = spotAlertAlpha;
                    break;
                default:
                    tint = spotColor;
                    alpha = spotBaseAlpha;
                    break;
            }

            float k = _state == PoliceState.Suspicious || _state == PoliceState.Fire
                ? 1f
                : 1f - Mathf.Exp(-8f * dt);
            _beamTint = Color.Lerp(_beamTint, tint, k);
            _beamAlpha = Mathf.Lerp(_beamAlpha, alpha, k);

            SetGlowColor(_beamTint, _beamAlpha);
            if (_spotLight != null) _spotLight.color = Color.Lerp(_spotLight.color, tint, k);
        }

        private void SetGlowColor(Color tint, float alpha)
        {
            if (_glowMaterial == null) return;
            _glowMaterial.SetColor("_Color", new Color(tint.r, tint.g, tint.b, Mathf.Clamp01(alpha)));
        }

        /// <summary>손전등 빛줄기. 손 위치에서 spotRange까지 spotAngle 각도로 퍼지는 반투명 원뿔.</summary>
        private Mesh BuildConeMesh()
        {
            const int segments = 20;
            float[] ringDistances = { 0.32f, 0.64f, 1f };
            float[] ringAlphas = { 0.46f, 0.22f, 0.05f };
            const float apexAlpha = 0.85f;

            float radius = Mathf.Tan(spotAngle * 0.5f * Mathf.Deg2Rad) * spotRange;
            int ringCount = ringDistances.Length;
            int vertexCount = 1 + ringCount * segments;

            Vector3[] vertices = new Vector3[vertexCount];
            Color[] colors = new Color[vertexCount];
            Vector2[] uvs = new Vector2[vertexCount];

            vertices[0] = Vector3.zero;
            colors[0] = new Color(1f, 1f, 1f, apexAlpha);
            uvs[0] = new Vector2(0.5f, 0.5f);

            for (int ring = 0; ring < ringCount; ring++)
            {
                float distance = ringDistances[ring] * spotRange;
                float ringRadius = radius * ringDistances[ring];
                float alpha = ringAlphas[ring];

                for (int i = 0; i < segments; i++)
                {
                    float angle = (i / (float)segments) * Mathf.PI * 2f;
                    int index = 1 + ring * segments + i;
                    vertices[index] = new Vector3(Mathf.Cos(angle) * ringRadius, Mathf.Sin(angle) * ringRadius, distance);
                    colors[index] = new Color(1f, 1f, 1f, alpha);
                    uvs[index] = new Vector2(0.5f, 0.5f);
                }
            }

            int[] triangles = new int[(segments + (ringCount - 1) * segments * 2) * 3];
            int t = 0;

            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                triangles[t++] = 0;
                triangles[t++] = 1 + i;
                triangles[t++] = 1 + next;
            }

            for (int ring = 0; ring < ringCount - 1; ring++)
            {
                int startA = 1 + ring * segments;
                int startB = 1 + (ring + 1) * segments;

                for (int i = 0; i < segments; i++)
                {
                    int next = (i + 1) % segments;
                    triangles[t++] = startA + i;
                    triangles[t++] = startB + i;
                    triangles[t++] = startB + next;

                    triangles[t++] = startA + i;
                    triangles[t++] = startB + next;
                    triangles[t++] = startA + next;
                }
            }

            Mesh mesh = new Mesh { name = "PoliceSpotlightCone" };
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>바닥에 비치는 타원. 가운데가 밝고 가장자리로 갈수록 사라진다.</summary>
        private static Mesh BuildPoolMesh()
        {
            const int segments = 24;
            float[] ringRadii = { 0.5f, 0.78f, 1f };
            float[] ringAlphas = { 0.5f, 0.24f, 0f };
            const float centerAlpha = 0.9f;

            int ringCount = ringRadii.Length;
            int vertexCount = 1 + ringCount * segments;

            Vector3[] vertices = new Vector3[vertexCount];
            Color[] colors = new Color[vertexCount];
            Vector2[] uvs = new Vector2[vertexCount];

            vertices[0] = Vector3.zero;
            colors[0] = new Color(1f, 1f, 1f, centerAlpha);
            uvs[0] = new Vector2(0.5f, 0.5f);

            for (int ring = 0; ring < ringCount; ring++)
            {
                for (int i = 0; i < segments; i++)
                {
                    float angle = (i / (float)segments) * Mathf.PI * 2f;
                    int index = 1 + ring * segments + i;
                    vertices[index] = new Vector3(Mathf.Cos(angle) * ringRadii[ring], 0f, Mathf.Sin(angle) * ringRadii[ring]);
                    colors[index] = new Color(1f, 1f, 1f, ringAlphas[ring]);
                    uvs[index] = new Vector2(0.5f, 0.5f);
                }
            }

            int[] triangles = new int[(segments + (ringCount - 1) * segments * 2) * 3];
            int t = 0;

            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                triangles[t++] = 0;
                triangles[t++] = 1 + i;
                triangles[t++] = 1 + next;
            }

            for (int ring = 0; ring < ringCount - 1; ring++)
            {
                int startA = 1 + ring * segments;
                int startB = 1 + (ring + 1) * segments;

                for (int i = 0; i < segments; i++)
                {
                    int next = (i + 1) % segments;
                    triangles[t++] = startA + i;
                    triangles[t++] = startB + i;
                    triangles[t++] = startB + next;

                    triangles[t++] = startA + i;
                    triangles[t++] = startB + next;
                    triangles[t++] = startA + next;
                }
            }

            Mesh mesh = new Mesh { name = "PoliceSpotlightPool" };
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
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

            // 손전등 몸체. 빛과 원뿔은 AlleyPolice가 손 위치에 따로 붙인다.
            Part(body, PrimitiveType.Cylinder, new Vector3(-0.30f, 1.16f, 0.24f), new Vector3(0.09f, 0.12f, 0.09f), new Color(0.30f, 0.31f, 0.34f), Quaternion.Euler(90f, 0f, 0f));

            AlleyPolice police = root.AddComponent<AlleyPolice>();
            police.Configure(patrolLength, guardCorner, facingYaw);

            // 때리기·발차기 판정과 몸 충돌을 위해 몸통 콜라이더를 남긴다.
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
