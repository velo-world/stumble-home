using UnityEngine;
using Velo.StumbleHome.Core;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 횡단보도 차도의 보행자 신호등과 차량 흐름을 관리한다.
    /// 초록불 8초 → 점멸 경고 2초 → 빨간불 10초를 반복하며,
    /// 빨간불(과 점멸이 끝난 뒤)에는 차로에서 차량이 연속으로 쏟아진다.
    /// 초록불에는 새 차를 내보내지 않아 건널 수 있는 틈이 생긴다.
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
        [SerializeField] private float roadStartZ = 75f;
        [SerializeField] private float roadEndZ = 95f;
        [Tooltip("차로별 z 위치. 짝수 인덱스는 +x, 홀수 인덱스는 -x 방향으로 달린다.")]
        [SerializeField] private float[] laneZ = { 80f, 90f };

        [Header("차량")]
        [SerializeField, Min(1f)] private float minCarSpeed = 12f;
        [SerializeField, Min(1f)] private float maxCarSpeed = 20f;
        [SerializeField, Min(0.05f)] private float minSpawnGap = 0.35f;
        [SerializeField, Min(0.05f)] private float maxSpawnGap = 0.9f;
        [Tooltip("차량이 나타나 사라지는 x 좌표(노면 폭의 절반).")]
        [SerializeField, Min(1f)] private float carSpawnX = 30f;
        [SerializeField, Min(1f)] private float maxActiveCars = 26f;

        [Header("신호등 모양")]
        [SerializeField, Min(0.5f)] private float lampHeight = 3.1f;
        [SerializeField] private float lampX = 5.6f;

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

        public void Configure(float zStart, float zEnd, float[] lanes, float phase)
        {
            roadStartZ = Mathf.Min(zStart, zEnd);
            roadEndZ = Mathf.Max(zStart, zEnd);
            if (lanes != null && lanes.Length > 0) laneZ = lanes;
            phaseOffset = phase;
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
            if (laneZ == null || laneZ.Length == 0) return;

            int laneIndex = Random.Range(0, laneZ.Length);
            float z = laneZ[laneIndex];
            float dir = laneIndex % 2 == 0 ? 1f : -1f;
            float speed = Random.Range(minCarSpeed, maxCarSpeed);

            AlleyCar.Create(_carRoot, -carSpawnX * dir, z, dir, speed, carSpawnX * dir);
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

            BuildOneSignal($"{roadStartZ:0}_Near", new Vector3(lampX, 0f, roadStartZ - 1.4f), 180f, 0);
            BuildOneSignal($"{roadEndZ:0}_Far", new Vector3(-lampX, 0f, roadEndZ + 1.4f), 0f, 1);
        }

        private void BuildOneSignal(string suffix, Vector3 basePosition, float yaw, int slot)
        {
            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.name = $"SignalPost_{suffix}";
            post.transform.SetParent(transform, false);
            post.transform.position = basePosition + new Vector3(0f, lampHeight * 0.5f, 0f);
            post.transform.localScale = new Vector3(0.18f, lampHeight * 0.5f, 0.18f);
            Renderer postRenderer = post.GetComponent<Renderer>();
            if (postRenderer != null) postRenderer.sharedMaterial = PrototypeMaterials.Get("signal_post", new Color(0.22f, 0.23f, 0.25f));

            GameObject housing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            housing.name = $"SignalBox_{suffix}";
            housing.transform.SetParent(transform, false);
            housing.transform.position = basePosition + new Vector3(0f, lampHeight + 0.35f, 0f);
            housing.transform.localScale = new Vector3(0.62f, 1.05f, 0.34f);
            Renderer housingRenderer = housing.GetComponent<Renderer>();
            if (housingRenderer != null) housingRenderer.sharedMaterial = PrototypeMaterials.Get("signal_housing", new Color(0.10f, 0.10f, 0.12f));

            Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
            _redLamps[slot] = BuildLamp(suffix + "_Red", basePosition + new Vector3(0f, lampHeight + 0.65f, 0f), facing);
            _greenLamps[slot] = BuildLamp(suffix + "_Green", basePosition + new Vector3(0f, lampHeight + 0.08f, 0f), facing);
        }

        private Renderer BuildLamp(string name, Vector3 position, Quaternion facing)
        {
            GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            lamp.name = $"SignalLamp_{name}";
            lamp.transform.SetParent(transform, false);
            lamp.transform.position = position + facing * new Vector3(0f, 0f, 0.22f);
            lamp.transform.rotation = facing * Quaternion.Euler(90f, 0f, 0f);
            lamp.transform.localScale = new Vector3(0.52f, 0.05f, 0.52f);

            Collider collider = lamp.GetComponent<Collider>();
            if (collider != null) Destroy(collider);

            return lamp.GetComponent<Renderer>();
        }
    }
}
