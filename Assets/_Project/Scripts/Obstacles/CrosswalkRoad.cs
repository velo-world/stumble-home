using UnityEngine;
using Velo.StumbleHome.Core;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 횡단보도 차도의 보행자 신호등과 차량 흐름을 관리한다.
    /// 초록불 8초 → 점멸 경고 2초 → 빨간불 10초를 반복하며,
    /// 빨간불(과 점멸이 끝난 뒤)에는 차로에서 차량이 연속으로 쏟아진다.
    /// 초록불에는 새 차를 내보내지 않아 건널 수 있는 틈이 생긴다.
    /// 차도는 원점(건너기 시작하는 쪽)과 진행 방향(건너는 방향)을 받아 통째로 회전하므로,
    /// 꺾인 코스 어디에 놓아도 차량이 차도의 로컬 좌우 축(transform.right)으로 지나간다.
    /// </summary>
    public sealed class CrosswalkRoad : MonoBehaviour
    {
        public enum SignalState
        {
            Green,
            Warning,
            Red
        }

        [Header("신호 주기(초)")]
        [SerializeField, Min(1f)] private float greenSeconds = 8f;
        [SerializeField, Min(0f)] private float warningSeconds = 2f;
        [SerializeField, Min(1f)] private float redSeconds = 10f;
        [Tooltip("여러 횡단보도의 신호를 서로 어긋나게 하는 시작 위상(초).")]
        [SerializeField] private float phaseOffset;

        [Header("차도 범위")]
        [Tooltip("건너는 폭(m). 이 거리만큼 진행 방향으로 걸어야 반대편에 닿는다.")]
        [SerializeField, Min(2f)] private float crossingWidth = 12f;
        [Tooltip("차도가 뻗은 길이(m). 차량은 이 축(로컬 x)으로 달린다.")]
        [SerializeField, Min(8f)] private float roadSpan = 90f;
        [Tooltip("차로 위치. 건너는 방향 기준 옆 오프셋이며, 0보다 작으면 로컬 +x, 크면 -x로 달린다.")]
        [SerializeField] private float[] laneOffsets = { -1.75f, 1.75f };

        [Header("차량")]
        [SerializeField, Min(1f)] private float minCarSpeed = 12f;
        [SerializeField, Min(1f)] private float maxCarSpeed = 20f;
        [SerializeField, Min(0.05f)] private float minSpawnGap = 0.35f;
        [SerializeField, Min(0.05f)] private float maxSpawnGap = 0.9f;
        [SerializeField, Min(1f)] private float maxActiveCars = 26f;
        [Tooltip("차량이 나타나 사라지는 차도 끝 여유(m).")]
        [SerializeField, Min(1f)] private float edgeMargin = 6f;

        [Header("신호등 모양")]
        [SerializeField, Min(0.5f)] private float lampHeight = 3.1f;
        [SerializeField] private float lampSideOffset = 5.6f;

        private static Material _redOn;
        private static Material _greenOn;
        private static Material _redOff;
        private static Material _greenOff;

        private Renderer[] _redLamps;
        private Renderer[] _greenLamps;
        private Transform _carRoot;
        private float _cycleTimer;
        private float _spawnTimer;
        private float _blinkTimer = 0.25f;
        private bool _blinkOn = true;
        private SignalState _state = SignalState.Red;
        private bool _initialised;

        public SignalState State => _state;
        public float CycleLength => greenSeconds + warningSeconds + redSeconds;
        public float CrossingWidth => crossingWidth;

        /// <summary>다음 초록불까지 남은 시간(초).</summary>
        public float TimeUntilWalk
        {
            get
            {
                float t = Mathf.Repeat(_cycleTimer + phaseOffset, CycleLength);
                float greenEnd = greenSeconds;
                return t <= greenEnd ? 0f : CycleLength - t;
            }
        }

        /// <summary>
        /// 차도를 배치한다. origin은 건너기 시작하는 쪽 지면, forward는 건너는 방향이다.
        /// lanes는 차로 중심에서의 오프셋(로컬 z)이며, 0보다 작으면 로컬 +x, 크면 -x로 달린다.
        /// </summary>
        public void Configure(Vector3 origin, Vector3 forward, float crossWidth, float span, float[] lanes, float phase)
        {
            crossingWidth = Mathf.Max(2f, crossWidth);
            roadSpan = Mathf.Max(8f, span);
            if (lanes != null && lanes.Length > 0) laneOffsets = lanes;
            phaseOffset = phase;

            Vector3 flat = new Vector3(forward.x, 0f, forward.z);
            transform.position = origin;
            transform.rotation = Quaternion.LookRotation(flat.sqrMagnitude < 0.0001f ? Vector3.forward : flat.normalized, Vector3.up);
        }

        /// <summary>차량 밀도와 속도를 바꾼다. 더 큰 교차로는 더 세게 설정한다.</summary>
        public void SetTraffic(float minSpeed, float maxSpeed, float minGap, float maxGap, float maxCars)
        {
            minCarSpeed = Mathf.Max(1f, minSpeed);
            maxCarSpeed = Mathf.Max(minCarSpeed, maxSpeed);
            minSpawnGap = Mathf.Max(0.05f, minGap);
            maxSpawnGap = Mathf.Max(minSpawnGap, maxGap);
            maxActiveCars = Mathf.Max(1f, maxCars);
        }

        private void Start()
        {
            BuildSignalLamps();

            GameObject carRoot = new GameObject("Cars");
            carRoot.transform.SetParent(transform, false);
            _carRoot = carRoot.transform;

            _cycleTimer = 0f;
            _state = Evaluate(_cycleTimer);
            ApplyLampMaterials();
            _initialised = true;
        }

        private void Update()
        {
            if (!_initialised) return;

            float dt = Time.deltaTime;
            _cycleTimer += dt;

            SignalState next = Evaluate(_cycleTimer);
            if (next != _state)
            {
                _state = next;
                if (_state == SignalState.Red) _spawnTimer = 0f;
            }

            UpdateBlink(dt);
            ApplyLampMaterials();

            if (_state == SignalState.Red) SpawnTraffic(dt);
        }

        private SignalState Evaluate(float time)
        {
            float t = Mathf.Repeat(time + phaseOffset, CycleLength);
            if (t < greenSeconds) return SignalState.Green;
            if (t < greenSeconds + warningSeconds) return SignalState.Warning;
            return SignalState.Red;
        }

        private void UpdateBlink(float dt)
        {
            if (_state != SignalState.Warning) return;
            _blinkTimer -= dt;
            if (_blinkTimer <= 0f)
            {
                _blinkTimer = 0.25f;
                _blinkOn = !_blinkOn;
            }
        }

        private void SpawnTraffic(float dt)
        {
            _spawnTimer -= dt;
            if (_spawnTimer > 0f) return;
            _spawnTimer = Random.Range(minSpawnGap, maxSpawnGap);

            int active = _carRoot != null ? _carRoot.childCount : 0;
            if (active >= Mathf.RoundToInt(maxActiveCars)) return;
            if (laneOffsets == null || laneOffsets.Length == 0) return;

            int laneIndex = Random.Range(0, laneOffsets.Length);
            float lane = laneOffsets[laneIndex];
            float direction = lane <= 0f ? 1f : -1f;
            float speed = Random.Range(minCarSpeed, maxCarSpeed);

            float travel = roadSpan + edgeMargin * 2f;
            float laneZ = crossingWidth * 0.5f + lane;
            Vector3 localPosition = new Vector3(-direction * (roadSpan * 0.5f + edgeMargin), 0f, laneZ);
            Vector3 worldPosition = transform.TransformPoint(localPosition);
            Vector3 worldForward = transform.TransformDirection(new Vector3(direction, 0f, 0f));

            AlleyCar.Create(_carRoot, worldPosition, worldForward, speed, travel);
        }

        private void ApplyLampMaterials()
        {
            if (_redLamps == null || _greenLamps == null) return;

            bool redLit = _state == SignalState.Red;
            bool greenLit = _state == SignalState.Green || (_state == SignalState.Warning && _blinkOn);

            for (int i = 0; i < _redLamps.Length; i++)
            {
                if (_redLamps[i] != null) _redLamps[i].sharedMaterial = redLit ? _redOn : _redOff;
            }

            for (int i = 0; i < _greenLamps.Length; i++)
            {
                if (_greenLamps[i] != null) _greenLamps[i].sharedMaterial = greenLit ? _greenOn : _greenOff;
            }
        }

        private void BuildSignalLamps()
        {
            if (_redOn == null) _redOn = PrototypeMaterials.GetEmissive("signal_red_on", new Color(1f, 0.17f, 0.13f), 2.6f);
            if (_redOff == null) _redOff = PrototypeMaterials.Get("signal_red_off", new Color(0.20f, 0.07f, 0.06f));
            if (_greenOn == null) _greenOn = PrototypeMaterials.GetEmissive("signal_green_on", new Color(0.20f, 1f, 0.52f), 2.6f);
            if (_greenOff == null) _greenOff = PrototypeMaterials.Get("signal_green_off", new Color(0.06f, 0.20f, 0.12f));

            _redLamps = new Renderer[2];
            _greenLamps = new Renderer[2];

            float nearZ = -1.4f;
            float farZ = crossingWidth + 1.4f;

            BuildOneSignal("Near", new Vector3(lampSideOffset, 0f, nearZ), 180f, 0);
            BuildOneSignal("Far", new Vector3(-lampSideOffset, 0f, farZ), 0f, 1);
        }

        private void BuildOneSignal(string suffix, Vector3 localBase, float yaw, int slot)
        {
            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.name = $"SignalPost_{suffix}";
            post.transform.SetParent(transform, false);
            post.transform.localPosition = localBase + new Vector3(0f, lampHeight * 0.5f, 0f);
            post.transform.localRotation = Quaternion.identity;
            post.transform.localScale = new Vector3(0.18f, lampHeight * 0.5f, 0.18f);
            Renderer postRenderer = post.GetComponent<Renderer>();
            if (postRenderer != null) postRenderer.sharedMaterial = PrototypeMaterials.Get("signal_post", new Color(0.22f, 0.23f, 0.25f));

            GameObject housing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            housing.name = $"SignalBox_{suffix}";
            housing.transform.SetParent(transform, false);
            housing.transform.localPosition = localBase + new Vector3(0f, lampHeight + 0.35f, 0f);
            housing.transform.localRotation = Quaternion.identity;
            housing.transform.localScale = new Vector3(0.62f, 1.05f, 0.34f);
            Renderer housingRenderer = housing.GetComponent<Renderer>();
            if (housingRenderer != null) housingRenderer.sharedMaterial = PrototypeMaterials.Get("signal_housing", new Color(0.10f, 0.10f, 0.12f));

            Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
            _redLamps[slot] = BuildLamp(suffix + "_Red", localBase + new Vector3(0f, lampHeight + 0.65f, 0f), facing);
            _greenLamps[slot] = BuildLamp(suffix + "_Green", localBase + new Vector3(0f, lampHeight + 0.08f, 0f), facing);
        }

        private Renderer BuildLamp(string name, Vector3 localPosition, Quaternion facing)
        {
            GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            lamp.name = $"SignalLamp_{name}";
            lamp.transform.SetParent(transform, false);
            lamp.transform.localPosition = localPosition + facing * new Vector3(0f, 0f, 0.22f);
            lamp.transform.localRotation = facing * Quaternion.Euler(90f, 0f, 0f);
            lamp.transform.localScale = new Vector3(0.52f, 0.05f, 0.52f);

            Collider collider = lamp.GetComponent<Collider>();
            if (collider != null) Destroy(collider);

            return lamp.GetComponent<Renderer>();
        }
    }
}
