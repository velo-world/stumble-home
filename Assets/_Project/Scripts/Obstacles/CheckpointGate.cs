using UnityEngine;
using Velo.StumbleHome.Core;

namespace Velo.StumbleHome.Obstacles
{
    /// <summary>
    /// 골목을 가로지르는 체크포인트 게이트. 통과하면 바닥 띠가 켜지고
    /// 이 위치가 플레이어의 새 부활 지점이 된다.
    /// </summary>
    public sealed class CheckpointGate : MonoBehaviour
    {
        [SerializeField] private int index;
        [Tooltip("부활할 때 게이트에서 조금 지난 지점에 세운다.")]
        [SerializeField] private float respawnOffsetZ = 0.6f;

        private static Material _idleMaterial;
        private static Material _activeMaterial;

        private Renderer _strip;
        private bool _active;

        public int Index => index;
        public bool IsActive => _active;
        public float Z => transform.position.z;
        public Vector3 SpawnPoint => transform.position + new Vector3(0f, 0f, respawnOffsetZ);

        public void Configure(int gateIndex, float offsetZ)
        {
            index = gateIndex;
            respawnOffsetZ = offsetZ;
            if (_strip != null) ApplyMaterial(false);
        }

        public void Activate()
        {
            if (_active) return;
            _active = true;
            ApplyMaterial(true);
        }

        private void ApplyMaterial(bool on)
        {
            if (_idleMaterial == null) _idleMaterial = PrototypeMaterials.Get("checkpoint_idle", new Color(0.20f, 0.24f, 0.30f));
            if (_activeMaterial == null) _activeMaterial = PrototypeMaterials.GetEmissive("checkpoint_active", new Color(0.30f, 1f, 0.62f), 2.6f);
            if (_strip != null) _strip.sharedMaterial = on ? _activeMaterial : _idleMaterial;
        }

        public static CheckpointGate Spawn(Transform parent, Vector3 position, int gateIndex, float offsetZ = 0.6f)
        {
            GameObject root = new GameObject($"Checkpoint_{gateIndex}");
            root.transform.SetParent(parent, false);
            root.transform.position = position;

            Color postColor = new Color(0.22f, 0.26f, 0.32f);
            Color capColor = new Color(0.10f, 0.13f, 0.17f);

            GameObject strip = Part(root.transform, PrimitiveType.Cube, new Vector3(0f, 0.03f, 0f), new Vector3(7.4f, 0.05f, 0.5f), new Color(0.20f, 0.24f, 0.30f));
            Collider stripCollider = strip.GetComponent<Collider>();
            if (stripCollider != null) Object.Destroy(stripCollider);

            Part(root.transform, PrimitiveType.Cylinder, new Vector3(-3.9f, 1.30f, 0f), new Vector3(0.22f, 1.30f, 0.22f), postColor);
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(3.9f, 1.30f, 0f), new Vector3(0.22f, 1.30f, 0.22f), postColor);
            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, 2.55f, 0f), new Vector3(8.1f, 0.22f, 0.26f), capColor);
            Part(root.transform, PrimitiveType.Cube, new Vector3(-3.9f, 2.70f, 0f), new Vector3(0.32f, 0.18f, 0.32f), capColor);
            Part(root.transform, PrimitiveType.Cube, new Vector3(3.9f, 2.70f, 0f), new Vector3(0.32f, 0.18f, 0.32f), capColor);

            CheckpointGate gate = root.AddComponent<CheckpointGate>();
            gate._strip = strip.GetComponent<Renderer>();
            gate.Configure(gateIndex, offsetZ);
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
