using UnityEngine;
using Velo.StumbleHome.Core;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 골목을 가로지르는 체크포인트 게이트. 통과하면 바닥 띠가 켜지고
    /// 이 위치가 플레이어의 새 부활 지점이 된다.
    /// 게이트는 설치할 때 받은 방향(transform.forward)의 평면으로 판정하므로
    /// 90도로 꺾인 코스에서도 z 좌표가 아니라 진행 방향 기준으로 통과를 가른다.
    /// </summary>
    public sealed class CheckpointGate : MonoBehaviour
    {
        [SerializeField] private int index;
        [Tooltip("부활할 때 게이트 앞쪽으로 얼마나 지난 지점에 세운다.")]
        [SerializeField] private float respawnOffset = 1.4f;

        [Tooltip("부활 지점을 지면에서 띄우는 높이(m). 경사 ±20%에서 1.4m 앞 지면이 최대 0.3m 솟는다.")]
        [SerializeField] private float respawnLift = 0.35f;
        [Tooltip("게이트 판정 좌우 반폭(m). 골목 폭의 절반을 넣는다.")]
        [SerializeField] private float halfWidth = 4f;

        /// <summary>
        /// 기둥을 지면 아래로 묻는 깊이. 코스 경사가 ±20%까지 올라가면서 꺾임 근처 바닥이
        /// 비스듬히 기울어도 기둥 밑동이 공중에 뜨지 않게 한다(통과 판정은 그대로).
        /// </summary>
        private const float GroundSink = 0.8f;

        /// <summary>기둥이 지면 위로 보이는 높이. 묻는 깊이와 별개로 화면상 높이는 그대로 둔다.</summary>
        private const float PostHeight = 2.6f;

        private static Material _idleMaterial;
        private static Material _activeMaterial;

        private Renderer _strip;
        private bool _active;

        public int Index => index;
        public bool IsActive => _active;
        public float HalfWidth => halfWidth;
        public Vector3 Forward => transform.forward;
        public Vector3 SpawnPoint => transform.position + transform.forward * respawnOffset + Vector3.up * respawnLift;

        public void Configure(int gateIndex, float width, float offset)
        {
            index = gateIndex;
            halfWidth = Mathf.Max(1f, width * 0.5f);
            respawnOffset = offset;
            if (_strip != null) ApplyMaterial(false);
        }

        public void Activate()
        {
            if (_active) return;
            _active = true;
            ApplyMaterial(true);
        }

        /// <summary>이 월드 좌표가 게이트 평면을 지나 게이트 폭 안에 들어왔는지.</summary>
        public bool HasPassed(Vector3 world)
        {
            Vector3 relative = world - transform.position;
            relative.y = 0f;
            if (Vector3.Dot(relative, transform.forward) < 0f) return false;
            return Mathf.Abs(Vector3.Dot(relative, transform.right)) <= halfWidth;
        }

        private void ApplyMaterial(bool on)
        {
            if (_idleMaterial == null) _idleMaterial = PrototypeMaterials.Get("checkpoint_idle", new Color(0.20f, 0.24f, 0.30f));
            if (_activeMaterial == null) _activeMaterial = PrototypeMaterials.GetEmissive("checkpoint_active", new Color(0.30f, 1f, 0.62f), 2.6f);
            if (_strip != null) _strip.sharedMaterial = on ? _activeMaterial : _idleMaterial;
        }

        public static CheckpointGate Spawn(Transform parent, Vector3 position, float yaw, float width, int gateIndex, float offset = 1.4f)
        {
            GameObject root = new GameObject($"Checkpoint_{gateIndex}");
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            float span = Mathf.Max(2f, width);
            float postX = Mathf.Max(1.4f, span * 0.5f - 0.7f);

            Color postColor = new Color(0.22f, 0.26f, 0.32f);
            Color capColor = new Color(0.10f, 0.13f, 0.17f);

            // 기둥 밑동을 지면 아래 GroundSink만큼 묻는다. 기둥 머리는 PostHeight에 그대로 둔다.
            // (Unity Cylinder 프리미티브는 높이 2라서 scale.y = 높이 / 2)
            float postHeight = PostHeight + GroundSink;
            float postScaleY = postHeight * 0.5f;
            float postCenter = PostHeight - postHeight * 0.5f;

            GameObject strip = Part(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.03f, 0f), new Vector3(span - 1.2f, 0.05f, 0.5f), new Color(0.20f, 0.24f, 0.30f));
            Collider stripCollider = strip.GetComponent<Collider>();
            if (stripCollider != null) Object.Destroy(stripCollider);

            Part(root.transform, PrimitiveType.Cylinder, new Vector3(-postX, postCenter, 0f), new Vector3(0.22f, postScaleY, 0.22f), postColor);
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(postX, postCenter, 0f), new Vector3(0.22f, postScaleY, 0.22f), postColor);
            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, 2.55f, 0f), new Vector3(span + 0.7f, 0.22f, 0.26f), capColor);
            Part(root.transform, PrimitiveType.Cube, new Vector3(-postX, 2.70f, 0f), new Vector3(0.32f, 0.18f, 0.32f), capColor);
            Part(root.transform, PrimitiveType.Cube, new Vector3(postX, 2.70f, 0f), new Vector3(0.32f, 0.18f, 0.32f), capColor);

            CheckpointGate gate = root.AddComponent<CheckpointGate>();
            gate._strip = strip.GetComponent<Renderer>();
            gate.Configure(gateIndex, width, offset);
            return gate;
        }

        private static GameObject Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null) renderer.sharedMaterial = PrototypeMaterials.Get($"checkpoint_{ColorUtility.ToHtmlStringRGB(color)}", color);
            return go;
        }
    }
}
