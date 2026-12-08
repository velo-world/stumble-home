using UnityEngine;
using Velo.StumbleHome.Core;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 골목길 구석에서 어슬렁거리다 건드리거나 가까이 다가오면 달려들어 물어뜯는 길고양이.
    /// 다리에 매달려 흔들다가 넘어뜨린 뒤 골목으로 도망친다.
    /// </summary>
    public sealed class AlleyCat : MonoBehaviour, IPunchable
    {
        private enum CatState
        {
            Idle,
            Chasing,
            Latched,
            Fleeing
        }

        [Header("추격 · 물기")]
        [SerializeField, Min(1f)] private float triggerRange = 2.1f;
        [SerializeField, Min(1f)] private float chaseSpeed = 13.5f;
        [SerializeField, Min(0.5f)] private float latchDuration = 1.6f;
        [SerializeField, Min(1f)] private float fleeSpeed = 14f;
        [SerializeField, Min(1f)] private float fleeDuration = 2.0f;
        [SerializeField, Min(1f)] private float biteImpulse = 13f;

        private Vector3 _homePos;
        private Vector3 _fleeDir;
        private CatState _state = CatState.Idle;
        private float _stateTimer;
        private float _biteTickTimer;
        private float _pouncePhase;
        private DrunkPlayerController _player;
        private PrototypeAudio _audio;

        private void Start()
        {
            _homePos = transform.position;
            _player = Object.FindFirstObjectByType<DrunkPlayerController>();
            _audio = PrototypeAudio.EnsureOn(gameObject);
            _audio.SetSpatialBlend(1f);
        }

        public void ReceivePunch(Vector3 impulse, Vector3 hitPoint, GameObject source, float amount)
        {
            if (_state == CatState.Fleeing) return;

            if (source != null)
            {
                DrunkPlayerController ctrl = source.GetComponent<DrunkPlayerController>();
                if (ctrl != null) _player = ctrl;
            }

            if (_state == CatState.Latched)
            {
                // 매달려 있을 때 때리면 떼어져서 도망간다.
                StartFlee();
                return;
            }

            TriggerAggro();
        }

        private void TriggerAggro()
        {
            if (_state == CatState.Chasing || _state == CatState.Latched) return;
            _state = CatState.Chasing;
            _stateTimer = 0f;
            _audio?.PlayCatHiss();
        }

        private void StartFlee()
        {
            _state = CatState.Fleeing;
            _stateTimer = 0f;
            float sideSign = transform.position.x >= 0f ? 1f : -1f;
            _fleeDir = new Vector3(sideSign * 0.85f, 0f, Random.value < 0.5f ? 0.52f : -0.52f).normalized;
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            if (_state == CatState.Fleeing)
            {
                _stateTimer += dt;
                _pouncePhase += dt * 24f;
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(_fleeDir, Vector3.up), 1f - Mathf.Exp(-14f * dt));
                Vector3 next = transform.position + _fleeDir * (fleeSpeed * dt);
                next.y = _homePos.y + Mathf.Abs(Mathf.Sin(_pouncePhase)) * 0.25f;
                transform.position = next;
                if (_stateTimer >= fleeDuration) Destroy(gameObject);
                return;
            }

            if (_player == null) _player = Object.FindFirstObjectByType<DrunkPlayerController>();
            if (_player == null || _player.IsRoundOver)
            {
                IdleLook(dt);
                return;
            }

            Vector3 pPos = _player.BodyPosition;

            if (_state == CatState.Idle)
            {
                IdleLook(dt);
                Vector3 flat = pPos - transform.position;
                flat.y = 0f;
                if (!_player.IsFalling && flat.magnitude <= triggerRange)
                {
                    TriggerAggro();
                }
                return;
            }

            if (_state == CatState.Chasing)
            {
                if (_player.IsFalling)
                {
                    StartFlee();
                    return;
                }

                Vector3 toPlayer = pPos - transform.position;
                toPlayer.y = 0f;
                float dist = toPlayer.magnitude;
                if (dist > 0.05f)
                {
                    Vector3 dir = toPlayer.normalized;
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), 1f - Mathf.Exp(-18f * dt));
                    _pouncePhase += dt * 22f;
                    Vector3 nextPos = transform.position + dir * (chaseSpeed * dt);
                    nextPos.y = _homePos.y + Mathf.Abs(Mathf.Sin(_pouncePhase)) * 0.36f;
                    transform.position = nextPos;
                }

                if (dist < 0.85f)
                {
                    _state = CatState.Latched;
                    _stateTimer = 0f;
                    _biteTickTimer = 0f;
                    _audio?.PlayCatHiss();
                }
                return;
            }

            if (_state == CatState.Latched)
            {
                _stateTimer += dt;
                _biteTickTimer += dt;

                // 플레이어 다리에 매달려 바둥거린다.
                float wiggle = Mathf.Sin(_stateTimer * 28f) * 0.22f;
                Vector3 legAnchor = pPos + new Vector3(wiggle, -0.18f, 0.18f);
                transform.position = Vector3.Lerp(transform.position, legAnchor, 1f - Mathf.Exp(-24f * dt));
                transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(pPos - transform.position, Vector3.up) + Vector3.forward * 0.01f, Vector3.up);

                if (_biteTickTimer >= 0.35f)
                {
                    _biteTickTimer = 0f;
                    CharacterVisual visual = _player.GetComponentInChildren<CharacterVisual>();
                    if (visual != null)
                    {
                        Vector3 jerk = new Vector3(Random.Range(-4.5f, 4.5f), 2.5f, Random.Range(-4.5f, 4.5f));
                        visual.AddPelvisImpulse(jerk);
                    }
                }

                if (_stateTimer >= latchDuration || _player.IsFalling)
                {
                    Vector3 shove = (pPos - _homePos).normalized;
                    shove.y = 0f;
                    if (shove.sqrMagnitude < 0.01f) shove = Vector3.forward;
                    Vector3 finalBite = shove.normalized * biteImpulse + Vector3.up * 4.5f;
                    _player.KnockDown("Bitten by alley cat!", finalBite);
                    StartFlee();
                }
            }
        }

        private void IdleLook(float dt)
        {
            float patrolOffset = Mathf.Sin(Time.time * 1.4f + _homePos.z) * 0.85f;
            Vector3 target = _homePos + new Vector3(patrolOffset, 0f, 0f);
            Vector3 diff = target - transform.position;
            diff.y = 0f;
            if (diff.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(diff.normalized, Vector3.up), 1f - Mathf.Exp(-6f * dt));
            }
            Vector3 next = Vector3.MoveTowards(transform.position, target, 1.5f * dt);
            next.y = _homePos.y;
            transform.position = next;
        }

        public static GameObject SpawnVisual(Transform parent, Vector3 position, Color furColor)
        {
            GameObject root = new GameObject("AlleyCat");
            root.transform.SetParent(parent, false);
            root.transform.position = position;

            CapsuleCollider hitCol = root.AddComponent<CapsuleCollider>();
            hitCol.center = new Vector3(0f, 0.3f, 0f);
            hitCol.radius = 0.4f;
            hitCol.height = 0.8f;
            hitCol.isTrigger = true;

            Color eyeYellow = new Color(1f, 0.88f, 0.2f);
            Part(root.transform, PrimitiveType.Capsule, new Vector3(0f, 0.22f, 0f), new Vector3(0.24f, 0.24f, 0.24f), furColor, Quaternion.Euler(90f, 0f, 0f));
            Part(root.transform, PrimitiveType.Sphere, new Vector3(0f, 0.34f, 0.24f), new Vector3(0.24f, 0.22f, 0.24f), furColor);
            Part(root.transform, PrimitiveType.Cube, new Vector3(-0.08f, 0.47f, 0.24f), new Vector3(0.06f, 0.10f, 0.05f), furColor, Quaternion.Euler(0f, 0f, 18f));
            Part(root.transform, PrimitiveType.Cube, new Vector3(0.08f, 0.47f, 0.24f), new Vector3(0.06f, 0.10f, 0.05f), furColor, Quaternion.Euler(0f, 0f, -18f));
            Part(root.transform, PrimitiveType.Sphere, new Vector3(-0.06f, 0.36f, 0.35f), new Vector3(0.045f, 0.045f, 0.03f), eyeYellow);
            Part(root.transform, PrimitiveType.Sphere, new Vector3(0.06f, 0.36f, 0.35f), new Vector3(0.045f, 0.045f, 0.03f), eyeYellow);
            Part(root.transform, PrimitiveType.Capsule, new Vector3(0f, 0.34f, -0.26f), new Vector3(0.06f, 0.18f, 0.06f), furColor, Quaternion.Euler(-45f, 0f, 0f));

            root.AddComponent<AlleyCat>();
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

            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = PrototypeMaterials.Get($"cat_{ColorUtility.ToHtmlStringRGB(color)}", color);
            }
        }
    }
}
