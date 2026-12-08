using UnityEngine;
using Velo.StumbleHome.Obstacles;

namespace Velo.StumbleHome.Core
{
    /// <summary>
    /// 런타임 프로토타입 소품 생성기. 골목 방향 표지판, 가로등, 전봇대, 전선,
    /// 쓰레기봉투 더미, 물웅덩이, 코너 거울처럼 여러 구간에서 다시 쓰는 것만 모아 둔다.
    /// 표지판은 폰트 없이 도형(화살표·집·고양이·경광등)으로만 만들어 한글 두부 문제를 피한다.
    /// </summary>
    public static class PrototypeProps
    {
        public enum SignKind
        {
            HomeRight,
            HomeLeft,
            HomeStraight,
            SideAlleyCat,
            PoliceWatch
        }

        private static readonly Color BoardColor = new Color(0.05f, 0.06f, 0.08f);
        private static readonly Color FrameColor = new Color(0.24f, 0.26f, 0.30f);
        private static readonly Color HomeGreen = new Color(0.24f, 1f, 0.55f);
        private static readonly Color WarnAmber = new Color(1f, 0.70f, 0.16f);
        private static readonly Color CatEye = new Color(1f, 0.90f, 0.20f);
        private static readonly Color PoliceBlue = new Color(0.24f, 0.46f, 1f);
        private static readonly Color PoliceRed = new Color(1f, 0.20f, 0.22f);
        private static readonly Color PoleColor = new Color(0.30f, 0.31f, 0.33f);
        private static readonly Color LampGlow = new Color(1f, 0.80f, 0.52f);

        /// <summary>
        /// 골목 방향 표지판. 루트는 지면에 서고, 판은 local +Z(정면)를 바라본다.
        /// 판이 플레이어를 향하므로 화살표는 판의 local X 기준으로 그린다.
        /// (판을 마주 본 사람의 오른쪽 = 판의 local -X)
        /// </summary>
        public static GameObject Signpost(Transform parent, Vector3 groundPosition, float yaw, SignKind kind, float scale = 1f)
        {
            GameObject root = new GameObject($"Signpost_{kind}");
            root.transform.SetParent(parent, false);
            root.transform.position = groundPosition;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            root.transform.localScale = Vector3.one * Mathf.Max(0.3f, scale);

            Transform board = root.transform;
            Part(board, PrimitiveType.Cylinder, new Vector3(0f, 1.45f, 0f), new Vector3(0.10f, 1.45f, 0.10f), FrameColor);
            Part(board, PrimitiveType.Cube, new Vector3(0f, 2.35f, 0f), new Vector3(1.75f, 0.95f, 0.10f), BoardColor);
            Part(board, PrimitiveType.Cube, new Vector3(0f, 2.35f, 0.052f), new Vector3(1.60f, 0.80f, 0.02f), new Color(0.10f, 0.12f, 0.15f));

            switch (kind)
            {
                case SignKind.HomeRight:
                    // 판이 플레이어를 향하므로 판의 local +X는 보는 사람 기준 왼쪽이다.
                    BuildHomeGlyph(board, 0.52f);
                    BuildArrow(board, -1f, HomeGreen);
                    break;
                case SignKind.HomeLeft:
                    BuildHomeGlyph(board, -0.52f);
                    BuildArrow(board, 1f, HomeGreen);
                    break;
                case SignKind.HomeStraight:
                    BuildHomeGlyph(board, 0.52f);
                    BuildStraightArrow(board, HomeGreen);
                    break;
                case SignKind.SideAlleyCat:
                    BuildCatFace(board);
                    break;
                case SignKind.PoliceWatch:
                    BuildPoliceBeacon(board);
                    break;
            }

            return root;
        }

        /// <summary>지붕 위로 솟는 집 방향 초록 불빛 기둥. 멀리서 방향을 잡는 랜드마크.</summary>
        public static void HomeBeacon(Transform parent, Vector3 groundPosition, float height)
        {
            GameObject root = new GameObject("HomeBeacon");
            root.transform.SetParent(parent, false);
            root.transform.position = groundPosition;

            float poleHeight = Mathf.Max(3f, height);
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, poleHeight * 0.5f, 0f), new Vector3(0.16f, poleHeight * 0.5f, 0.16f), FrameColor);
            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, poleHeight + 0.30f, 0f), new Vector3(0.90f, 0.60f, 0.90f), HomeGreen, null, true, 3.2f);
            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, poleHeight - 0.35f, 0f), new Vector3(1.70f, 0.10f, 0.10f), HomeGreen, null, true, 2.2f);
        }

        /// <summary>
        /// 가로등. 갓은 항상 발광 머티리얼이고, withLight가 참일 때만 실제 Point Light를 붙인다.
        /// 팔은 local +Z로 뻗으므로 골목 안쪽을 향하도록 yaw를 정해 호출한다.
        /// </summary>
        public static GameObject StreetLamp(Transform parent, Vector3 groundPosition, float yaw, bool withLight, float height = 3.9f, out Light light)
        {
            GameObject root = new GameObject("StreetLamp");
            root.transform.SetParent(parent, false);
            root.transform.position = groundPosition;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, height * 0.5f, 0f), new Vector3(0.13f, height * 0.5f, 0.13f), PoleColor);
            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, height - 0.10f, 0.42f), new Vector3(0.07f, 0.07f, 0.92f), PoleColor);
            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, height - 0.24f, 0.84f), new Vector3(0.46f, 0.14f, 0.34f), LampGlow, null, true, 2.8f);

            light = null;
            if (!withLight) return root;

            GameObject lightObject = new GameObject("LampLight");
            lightObject.transform.SetParent(root.transform, false);
            lightObject.transform.localPosition = new Vector3(0f, height - 0.34f, 0.86f);
            light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.74f, 0.46f);
            light.intensity = 3.1f;
            light.range = 13f;
            light.shadows = LightShadows.None;
            return root;
        }

        /// <summary>전봇대. 전선은 Wire로 따로 잇고, E로 붙잡을 수 있게 콜라이더를 남긴다.</summary>
        public static GameObject UtilityPole(Transform parent, Vector3 groundPosition, float yaw, float height = 6.6f)
        {
            GameObject root = new GameObject("UtilityPole");
            root.transform.SetParent(parent, false);
            root.transform.position = groundPosition;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, height * 0.5f, 0f), new Vector3(0.22f, height * 0.5f, 0.22f), new Color(0.28f, 0.26f, 0.24f));
            Part(root.transform, PrimitiveType.Cube, new Vector3(0f, height - 0.35f, 0f), new Vector3(1.60f, 0.10f, 0.10f), new Color(0.22f, 0.21f, 0.20f));
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(-0.62f, height - 0.22f, 0f), new Vector3(0.09f, 0.12f, 0.09f), new Color(0.16f, 0.16f, 0.18f));
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0.62f, height - 0.22f, 0f), new Vector3(0.09f, 0.12f, 0.09f), new Color(0.16f, 0.16f, 0.18f));

            CapsuleCollider collider = root.AddComponent<CapsuleCollider>();
            collider.center = new Vector3(0f, height * 0.5f, 0f);
            collider.radius = 0.24f;
            collider.height = height;
            root.AddComponent<PrototypePole>();
            return root;
        }

        /// <summary>두 점을 잇는 축 처진 전선. 한 번에 두 토막으로 늘어뜨린다.</summary>
        public static void Wire(Transform parent, Vector3 from, Vector3 to, float sag)
        {
            Vector3 middle = (from + to) * 0.5f - Vector3.up * Mathf.Max(0f, sag);
            Beam(parent, from, middle, 0.045f, new Color(0.09f, 0.09f, 0.11f));
            Beam(parent, middle, to, 0.045f, new Color(0.09f, 0.09f, 0.11f));
        }

        /// <summary>길가에 쌓인 쓰레기봉투 더미(검은 봉투 + 상자).</summary>
        public static GameObject TrashPile(Transform parent, Vector3 groundPosition, float yaw, int bags = 3)
        {
            GameObject root = new GameObject("TrashPile");
            root.transform.SetParent(parent, false);
            root.transform.position = groundPosition;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            Color bagColor = new Color(0.13f, 0.15f, 0.14f);
            Color bagColorB = new Color(0.17f, 0.19f, 0.17f);
            Color boxColor = new Color(0.44f, 0.34f, 0.22f);

            int count = Mathf.Clamp(bags, 1, 6);
            for (int i = 0; i < count; i++)
            {
                float x = Mathf.Sin(i * 2.1f) * 0.55f;
                float z = Mathf.Cos(i * 1.7f) * 0.45f;
                float size = 0.62f + (i % 3) * 0.10f;
                Color color = i % 2 == 0 ? bagColor : bagColorB;
                Part(root.transform, PrimitiveType.Sphere, new Vector3(x, size * 0.42f, z), new Vector3(size, size * 0.82f, size), color);
            }

            Part(root.transform, PrimitiveType.Cube, new Vector3(0.72f, 0.22f, 0.18f), new Vector3(0.62f, 0.44f, 0.52f), boxColor);
            Part(root.transform, PrimitiveType.Cube, new Vector3(0.72f, 0.45f, 0.18f), new Vector3(0.60f, 0.05f, 0.50f), new Color(0.52f, 0.41f, 0.27f));
            Part(root.transform, PrimitiveType.Cube, new Vector3(0.66f, 0.05f, 0.18f), new Vector3(0.70f, 0.10f, 0.60f), new Color(0.20f, 0.16f, 0.12f));
            return root;
        }

        /// <summary>젖은 아스팔트 웅덩이(충돌 없는 얇은 원판).</summary>
        public static void Puddle(Transform parent, Vector3 groundPosition, float radius)
        {
            GameObject root = new GameObject("Puddle");
            root.transform.SetParent(parent, false);
            root.transform.position = groundPosition + Vector3.up * 0.012f;

            Part(root.transform, PrimitiveType.Cylinder, Vector3.zero,
                new Vector3(radius * 2f, 0.01f, radius * 2f), new Color(0.10f, 0.14f, 0.20f), null, false, 1f, 0.62f);
        }

        /// <summary>꺾이는 모퉁이에 세우는 볼록거울. 골목이 꺾여 시야가 가릴 때 방향을 잡아 준다.</summary>
        public static void CornerMirror(Transform parent, Vector3 groundPosition, float yaw)
        {
            GameObject root = new GameObject("CornerMirror");
            root.transform.SetParent(parent, false);
            root.transform.position = groundPosition;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 1.35f, 0f), new Vector3(0.08f, 1.35f, 0.08f), FrameColor);
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 2.80f, 0f), new Vector3(0.78f, 0.035f, 0.78f),
                new Color(0.72f, 0.84f, 0.92f), Quaternion.Euler(90f, 0f, 0f), false, 1f, 0.85f);
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 2.80f, -0.04f), new Vector3(0.86f, 0.03f, 0.86f),
                new Color(0.18f, 0.20f, 0.24f), Quaternion.Euler(90f, 0f, 0f));
        }

        // ── 표지판 그림 ──────────────────────────────────────────────────────

        private static void BuildHomeGlyph(Transform board, float x)
        {
            Part(board, PrimitiveType.Cube, new Vector3(x, 2.24f, 0.075f), new Vector3(0.34f, 0.26f, 0.05f), HomeGreen, null, true, 2.6f);
            Part(board, PrimitiveType.Cube, new Vector3(x, 2.41f, 0.065f), new Vector3(0.42f, 0.42f, 0.05f), HomeGreen, Quaternion.Euler(0f, 0f, 45f), true, 2.6f);
        }

        private static void BuildArrow(Transform board, float sign, Color color)
        {
            Part(board, PrimitiveType.Cube, new Vector3(0.16f * sign, 2.35f, 0.075f), new Vector3(0.62f, 0.13f, 0.05f), color, null, true, 3f);
            Part(board, PrimitiveType.Cube, new Vector3(0.50f * sign, 2.45f, 0.075f), new Vector3(0.30f, 0.09f, 0.05f), color, Quaternion.Euler(0f, 0f, -42f * sign), true, 3f);
            Part(board, PrimitiveType.Cube, new Vector3(0.50f * sign, 2.25f, 0.075f), new Vector3(0.30f, 0.09f, 0.05f), color, Quaternion.Euler(0f, 0f, 42f * sign), true, 3f);
        }

        private static void BuildStraightArrow(Transform board, Color color)
        {
            Part(board, PrimitiveType.Cube, new Vector3(0.22f, 2.20f, 0.075f), new Vector3(0.13f, 0.58f, 0.05f), color, null, true, 3f);
            Part(board, PrimitiveType.Cube, new Vector3(0.10f, 2.50f, 0.075f), new Vector3(0.30f, 0.09f, 0.05f), color, Quaternion.Euler(0f, 0f, 42f), true, 3f);
            Part(board, PrimitiveType.Cube, new Vector3(0.34f, 2.50f, 0.075f), new Vector3(0.30f, 0.09f, 0.05f), color, Quaternion.Euler(0f, 0f, -42f), true, 3f);
        }

        private static void BuildCatFace(Transform board)
        {
            Part(board, PrimitiveType.Cube, new Vector3(-0.30f, 2.56f, 0.075f), new Vector3(0.13f, 0.13f, 0.05f), WarnAmber, Quaternion.Euler(0f, 0f, 45f), true, 2.4f);
            Part(board, PrimitiveType.Cube, new Vector3(0.14f, 2.56f, 0.075f), new Vector3(0.13f, 0.13f, 0.05f), WarnAmber, Quaternion.Euler(0f, 0f, 45f), true, 2.4f);
            Part(board, PrimitiveType.Cube, new Vector3(-0.26f, 2.40f, 0.075f), new Vector3(0.11f, 0.14f, 0.05f), CatEye, null, true, 3.2f);
            Part(board, PrimitiveType.Cube, new Vector3(0.10f, 2.40f, 0.075f), new Vector3(0.11f, 0.14f, 0.05f), CatEye, null, true, 3.2f);
            Part(board, PrimitiveType.Cube, new Vector3(-0.08f, 2.16f, 0.075f), new Vector3(0.44f, 0.10f, 0.05f), WarnAmber, null, true, 2.2f);
            Part(board, PrimitiveType.Cube, new Vector3(0.32f, 2.62f, 0.075f), new Vector3(0.05f, 0.30f, 0.05f), WarnAmber, Quaternion.Euler(0f, 0f, -18f), true, 2.2f);
            Part(board, PrimitiveType.Cube, new Vector3(0.44f, 2.62f, 0.075f), new Vector3(0.05f, 0.30f, 0.05f), WarnAmber, Quaternion.Euler(0f, 0f, -18f), true, 2.2f);
        }

        private static void BuildPoliceBeacon(Transform board)
        {
            Part(board, PrimitiveType.Cube, new Vector3(-0.24f, 2.48f, 0.075f), new Vector3(0.44f, 0.16f, 0.06f), PoliceBlue, null, true, 3f);
            Part(board, PrimitiveType.Cube, new Vector3(0.26f, 2.48f, 0.075f), new Vector3(0.44f, 0.16f, 0.06f), PoliceRed, null, true, 3f);
            Part(board, PrimitiveType.Cube, new Vector3(0.01f, 2.20f, 0.075f), new Vector3(0.86f, 0.10f, 0.05f), new Color(0.85f, 0.88f, 0.92f), null, false, 1f);
            Part(board, PrimitiveType.Cube, new Vector3(-0.26f, 2.32f, 0.075f), new Vector3(0.10f, 0.16f, 0.05f), new Color(0.85f, 0.88f, 0.92f), null, false, 1f);
        }

        // ── 유틸 ─────────────────────────────────────────────────────────────

        /// <summary>부모의 로컬 좌표에 도형 하나를 붙인다. keepCollider가 아니면 콜라이더를 지운다.</summary>
        public static GameObject Part(Transform parent, PrimitiveType type, Vector3 localPosition, Vector3 localScale, Color color,
            Quaternion? localRotation = null, bool emissive = false, float emission = 2.4f, float smoothness = 0.15f, bool keepCollider = false)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;
            if (localRotation.HasValue) go.transform.localRotation = localRotation.Value;

            if (!keepCollider)
            {
                Collider collider = go.GetComponent<Collider>();
                if (collider != null) Object.Destroy(collider);
            }

            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                string hex = ColorUtility.ToHtmlStringRGB(color);
                renderer.sharedMaterial = emissive
                    ? PrototypeMaterials.GetEmissive($"prop_{hex}_{emission:0.0}", color, emission)
                    : PrototypeMaterials.Get($"prop_{hex}_{smoothness:0.00}", color, smoothness);
            }

            return go;
        }

        private static void Beam(Transform parent, Vector3 from, Vector3 to, float thickness, Color color)
        {
            Vector3 delta = to - from;
            if (delta.sqrMagnitude < 0.0001f) return;

            GameObject beam = Part(parent, PrimitiveType.Cube, Vector3.zero, new Vector3(thickness, thickness, delta.magnitude), color);
            beam.transform.position = from + delta * 0.5f;
            beam.transform.rotation = Quaternion.LookRotation(delta.normalized, Vector3.up);
        }
    }
}
