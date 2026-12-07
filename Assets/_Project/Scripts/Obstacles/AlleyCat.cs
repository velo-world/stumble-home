using UnityEngine;
using Velo.StumbleHome.Core;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 골목길 구석에 숨어 있다가 플레이어가 다가오면 발목으로 달려드는 길고양이.
    /// </summary>
    public sealed class AlleyCat : MonoBehaviour
    {
        [Header("추격 · 공격")]
        [SerializeField, Min(1f)] private float aggroRange = 5.5f;
        [SerializeField, Min(1f)] private float dashSpeed = 8.2f;
        [SerializeField, Min(0.5f)] private float hitCooldown = 4.2f;
        [SerializeField, Min(1f)] private float tripImpulse = 9.5f;

        private Vector3 _homePos;
        private float _cooldown;
        private float _pouncePhase;
        private DrunkPlayerController _player;

        private void Start()
        {
            _homePos = transform.position;
            _player = Object.FindFirstObjectByType<DrunkPlayerController>();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_cooldown > 0f)
            {
                _cooldown -= dt;
                ReturnHome(dt);
                return;
            }

            if (_player == null) _player = Object.FindFirstObjectByType<DrunkPlayerController>();
            if (_player == null || _player.IsRoundOver || _player.IsFalling)
            {
                ReturnHome(dt);
                return;
            }

            Vector3 pPos = _player.BodyPosition;
            Vector3 toPlayer = pPos - transform.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;

            if (dist > aggroRange)
            {
                ReturnHome(dt);
                return;
            }

            Vector3 dir = toPlayer.normalized;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), 1f - Mathf.Exp(-14f * dt));

            _pouncePhase += dt * 16f;
            float hopY = Mathf.Abs(Mathf.Sin(_pouncePhase)) * 0.28f;
            Vector3 nextPos = transform.position + dir * (dashSpeed * dt);
            nextPos.y = _homePos.y + hopY;
            transform.position = nextPos;

            if (dist < 0.72f)
            {
                _cooldown = hitCooldown;
                Vector3 shove = dir * tripImpulse + Vector3.up * 3.5f;
                _player.KnockDown("Tripped by stray cat!", shove);
                CharacterVisual visual = _player.GetComponentInChildren<CharacterVisual>();
                if (visual != null) visual.AddPelvisImpulse(shove);
            }
        }

        private void ReturnHome(float dt)
        {
            Vector3 toHome = _homePos - transform.position;
            toHome.y = 0f;
            if (toHome.magnitude > 0.15f)
            {
                Vector3 dir = toHome.normalized;
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), 1f - Mathf.Exp(-8f * dt));
                Vector3 next = Vector3.MoveTowards(transform.position, _homePos, 3.8f * dt);
                next.y = _homePos.y;
                transform.position = next;
            }
            else
            {
                Vector3 pos = transform.position;
                pos.y = _homePos.y;
                transform.position = pos;
            }
        }

        public static GameObject SpawnVisual(Transform parent, Vector3 position, Color furColor)
        {
            GameObject root = new GameObject("AlleyCat");
            root.transform.SetParent(parent, false);
            root.transform.position = position;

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
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = PrototypeMaterials.Get($"cat_{ColorUtility.ToHtmlStringRGB(color)}", color);
        }
    }
}
