using UnityEngine;
using Velo.StumbleHome.Core;

namespace Velo.StumbleHome.Player
{
    /// <summary>
    /// 프리미티브를 조합해 만드는 2.5~3등신 통통 캐릭터 비주얼(Gang Beasts 톤).
    /// 넘어짐·기울기·휘청임·펀치 회전 같은 몸의 연출은 이 컴포넌트가 담당하고,
    /// 컨트롤러는 값만 넘겨준다.
    /// </summary>
    public sealed class CharacterVisual : MonoBehaviour
    {
        public struct Palette
        {
            public Color Shirt;
            public Color Pants;
            public Color Skin;
            public Color Shoe;
            public Color Tie;

            public static Palette Salaryman => new Palette
            {
                Shirt = new Color(0.93f, 0.93f, 0.90f),
                Pants = new Color(0.16f, 0.18f, 0.24f),
                Skin = new Color(1.00f, 0.83f, 0.72f),
                Shoe = new Color(0.10f, 0.10f, 0.12f),
                Tie = new Color(0.75f, 0.12f, 0.14f)
            };

            public static Palette Student => new Palette
            {
                Shirt = new Color(0.16f, 0.24f, 0.45f),
                Pants = new Color(0.22f, 0.22f, 0.24f),
                Skin = new Color(0.98f, 0.80f, 0.68f),
                Shoe = new Color(0.92f, 0.92f, 0.94f),
                Tie = new Color(0.35f, 0.60f, 0.95f)
            };

            public static Palette Ajusshi => new Palette
            {
                Shirt = new Color(0.95f, 0.45f, 0.12f),
                Pants = new Color(0.30f, 0.32f, 0.36f),
                Skin = new Color(0.95f, 0.76f, 0.62f),
                Shoe = new Color(0.20f, 0.20f, 0.22f),
                Tie = new Color(0.20f, 0.55f, 0.35f)
            };
        }

        /// <summary>-1(왼쪽 쏠림) ~ 1(오른쪽 쏠림).</summary>
        public float Balance { get; set; }

        /// <summary>0 서 있음 ~ 1 완전히 넘어짐.</summary>
        public float FallBlend { get; set; }

        /// <summary>0~1 이동 속도 비율(걷기 사이클용).</summary>
        public float Locomotion { get; set; }

        /// <summary>펀치 반작용 회전각(도).</summary>
        public float SpinAngle { get; set; }

        /// <summary>0~1 발로 까기 동작 블렌드.</summary>
        public float KickBlend { get; set; }

        /// <summary>0~1 가만히 서 있어서 넘어지기 직전까지의 위태로운 정도.</summary>
        public float IdleUrgency { get; set; }

        /// <summary>넘어지는 중인지(기상 중과 구분).</summary>
        public bool IsGettingUp { get; set; }
        public bool Stun { get; set; }
        public bool ThrowUp { get; set; }

        private Transform _pivot;
        private Transform _head;
        private Transform _armLeft;
        private Transform _armRight;
        private Transform _elbowLeft;
        private Transform _elbowRight;
        private Transform _legLeft;
        private Transform _legRight;
        private Transform _kneeLeft;
        private Transform _kneeRight;
        private Transform _tie;
        private Vector3 _pivotHome;
        private Vector3 _headHome;

        private float _time;
        private float _wobbleSeed;
        private float _smoothedBalance;
        private float _smoothedFall;
        private float _fallRollSign = 1f;
        private float _walkCycle;

        private void Awake()
        {
            _wobbleSeed = Random.Range(0f, 100f);
        }

        /// <summary>비주얼을 만들고 호스트 오브젝트의 자식으로 붙인다.</summary>
        public static CharacterVisual Build(GameObject host, Palette palette)
        {
            GameObject visualRoot = new GameObject("Visual");
            visualRoot.transform.SetParent(host.transform, false);
            CharacterVisual visual = visualRoot.AddComponent<CharacterVisual>();
            visual.Construct(palette);
            return visual;
        }

        private void Construct(Palette palette)
        {
            _pivot = new GameObject("Pivot").transform;
            _pivot.SetParent(transform, false);
            _pivotHome = new Vector3(0f, 0.44f, 0f);
            _pivot.localPosition = _pivotHome;

            // 2.5등신 통통 몸통 — 짧은 셔츠 위로 뱃살이 삐져나온 직장인 비율
            Part("ShirtTorso", PrimitiveType.Capsule, _pivot, new Vector3(0f, 0.28f, 0f), new Vector3(0.56f, 0.22f, 0.48f), palette.Shirt);
            Part("Belly", PrimitiveType.Sphere, _pivot, new Vector3(0f, 0.08f, 0.05f), new Vector3(0.56f, 0.34f, 0.50f), palette.Skin);
            Part("BellyButton", PrimitiveType.Sphere, _pivot, new Vector3(0f, 0.06f, 0.29f), new Vector3(0.04f, 0.04f, 0.03f), new Color(0.75f, 0.55f, 0.46f));
            Part("PantsPelvis", PrimitiveType.Cylinder, _pivot, new Vector3(0f, -0.05f, 0f), new Vector3(0.52f, 0.11f, 0.46f), palette.Pants);
            Part("Belt", PrimitiveType.Cylinder, _pivot, new Vector3(0f, 0.01f, 0f), new Vector3(0.54f, 0.03f, 0.48f), new Color(0.12f, 0.12f, 0.14f));
            Part("BeltBuckle", PrimitiveType.Cube, _pivot, new Vector3(0f, 0.01f, 0.24f), new Vector3(0.11f, 0.07f, 0.03f), new Color(0.72f, 0.74f, 0.78f));

            // 짧은 다리 (고관절 → 허벅지 → 무릎 관절 → 종아리 + 신발)
            _legLeft = LimbPivot("LegPivotL", _pivot, new Vector3(-0.15f, -0.10f, 0f));
            _legRight = LimbPivot("LegPivotR", _pivot, new Vector3(0.15f, -0.10f, 0f));
            Part("ThighL", PrimitiveType.Capsule, _legLeft, new Vector3(0f, -0.09f, 0f), new Vector3(0.20f, 0.10f, 0.20f), palette.Pants);
            Part("ThighR", PrimitiveType.Capsule, _legRight, new Vector3(0f, -0.09f, 0f), new Vector3(0.20f, 0.10f, 0.20f), palette.Pants);

            _kneeLeft = LimbPivot("KneeL", _legLeft, new Vector3(0f, -0.17f, 0f));
            _kneeRight = LimbPivot("KneeR", _legRight, new Vector3(0f, -0.17f, 0f));
            Part("ShinL", PrimitiveType.Capsule, _kneeLeft, new Vector3(0f, -0.08f, 0f), new Vector3(0.18f, 0.09f, 0.18f), palette.Pants);
            Part("ShinR", PrimitiveType.Capsule, _kneeRight, new Vector3(0f, -0.08f, 0f), new Vector3(0.18f, 0.09f, 0.18f), palette.Pants);
            Part("ShoeL", PrimitiveType.Sphere, _kneeLeft, new Vector3(0f, -0.15f, 0.06f), new Vector3(0.22f, 0.12f, 0.32f), palette.Shoe);
            Part("ShoeR", PrimitiveType.Sphere, _kneeRight, new Vector3(0f, -0.15f, 0.06f), new Vector3(0.22f, 0.12f, 0.32f), palette.Shoe);

            // 짧은 팔 (어깨 → 상완 → 팔꿈치 관절 → 전완 + 손 + 오른손 소주병)
            _armLeft = LimbPivot("ArmPivotL", _pivot, new Vector3(-0.32f, 0.34f, 0f));
            _armRight = LimbPivot("ArmPivotR", _pivot, new Vector3(0.32f, 0.34f, 0f));
            Part("UpperArmL", PrimitiveType.Capsule, _armLeft, new Vector3(0f, -0.09f, 0f), new Vector3(0.15f, 0.10f, 0.15f), palette.Shirt);
            Part("UpperArmR", PrimitiveType.Capsule, _armRight, new Vector3(0f, -0.09f, 0f), new Vector3(0.15f, 0.10f, 0.15f), palette.Shirt);

            _elbowLeft = LimbPivot("ElbowL", _armLeft, new Vector3(0f, -0.18f, 0f));
            _elbowRight = LimbPivot("ElbowR", _armRight, new Vector3(0f, -0.18f, 0f));
            Part("ForeArmL", PrimitiveType.Capsule, _elbowLeft, new Vector3(0f, -0.08f, 0f), new Vector3(0.13f, 0.09f, 0.13f), palette.Shirt);
            Part("ForeArmR", PrimitiveType.Capsule, _elbowRight, new Vector3(0f, -0.08f, 0f), new Vector3(0.13f, 0.09f, 0.13f), palette.Shirt);
            Part("HandL", PrimitiveType.Sphere, _elbowLeft, new Vector3(0f, -0.17f, 0f), new Vector3(0.16f, 0.16f, 0.16f), palette.Skin);
            Part("HandR", PrimitiveType.Sphere, _elbowRight, new Vector3(0f, -0.17f, 0f), new Vector3(0.16f, 0.16f, 0.16f), palette.Skin);

            GameObject bottle = Part("SojuBottle", PrimitiveType.Cylinder, _elbowRight, new Vector3(0.03f, -0.16f, 0.12f), new Vector3(0.09f, 0.15f, 0.09f), new Color(0.12f, 0.52f, 0.22f));
            bottle.transform.localRotation = Quaternion.Euler(72f, 0f, -12f);
            Part("SojuNeck", PrimitiveType.Cylinder, bottle.transform, new Vector3(0f, 1.15f, 0f), new Vector3(0.45f, 0.45f, 0.45f), new Color(0.12f, 0.52f, 0.22f));

            // 마시멜로 네모 머리 (귀·코 없는 둥근 네모 장난감 스타일)
            GameObject head = RoundedBoxPart("Head", _pivot, new Vector3(0f, 0.78f, 0f), new Vector3(0.76f, 0.64f, 0.64f), 0.18f, palette.Skin);
            _head = head.transform;
            _headHome = _head.localPosition;

            // 이마에 두른 빨간 넥타이 머리띠 + 늘어뜨린 꼬리
            GameObject headband = RoundedBoxPart("Headband", _head, new Vector3(0f, 0.15f, 0f), new Vector3(0.79f, 0.085f, 0.67f), 0.025f, palette.Tie);
            headband.transform.localRotation = Quaternion.Euler(0f, 0f, 7f);
            Part("HeadbandKnot", PrimitiveType.Sphere, _head, new Vector3(-0.37f, 0.11f, 0.14f), new Vector3(0.10f, 0.10f, 0.10f), palette.Tie);
            GameObject bandTail = Part("HeadbandTail", PrimitiveType.Cube, _head, new Vector3(-0.40f, -0.02f, 0.13f), new Vector3(0.08f, 0.22f, 0.03f), palette.Tie);
            bandTail.transform.localRotation = Quaternion.Euler(0f, 15f, -10f);

            // 큰 사시 눈알 + 반쯤 감긴 눈꺼풀
            Part("EyeL", PrimitiveType.Sphere, _head, new Vector3(-0.17f, 0.03f, 0.30f), new Vector3(0.20f, 0.21f, 0.12f), Color.white);
            Part("EyeR", PrimitiveType.Sphere, _head, new Vector3(0.17f, 0.03f, 0.30f), new Vector3(0.20f, 0.21f, 0.12f), Color.white);
            Part("EyelidL", PrimitiveType.Sphere, _head, new Vector3(-0.17f, 0.08f, 0.31f), new Vector3(0.21f, 0.12f, 0.12f), palette.Skin);
            Part("EyelidR", PrimitiveType.Sphere, _head, new Vector3(0.17f, 0.08f, 0.31f), new Vector3(0.21f, 0.12f, 0.12f), palette.Skin);
            Part("PupilL", PrimitiveType.Sphere, _head, new Vector3(-0.21f, 0.01f, 0.35f), new Vector3(0.055f, 0.055f, 0.04f), new Color(0.08f, 0.08f, 0.10f));
            Part("PupilR", PrimitiveType.Sphere, _head, new Vector3(0.20f, 0.05f, 0.35f), new Vector3(0.055f, 0.055f, 0.04f), new Color(0.08f, 0.08f, 0.10f));

            // 취한 홍조 + 헤벌레 입 + 분홍 혀 + 침
            Part("CheekL", PrimitiveType.Sphere, _head, new Vector3(-0.24f, -0.09f, 0.29f), new Vector3(0.22f, 0.14f, 0.09f), new Color(0.95f, 0.42f, 0.42f));
            Part("CheekR", PrimitiveType.Sphere, _head, new Vector3(0.24f, -0.09f, 0.29f), new Vector3(0.22f, 0.14f, 0.09f), new Color(0.95f, 0.42f, 0.42f));
            Part("Mouth", PrimitiveType.Sphere, _head, new Vector3(0f, -0.14f, 0.30f), new Vector3(0.22f, 0.11f, 0.07f), new Color(0.22f, 0.07f, 0.08f));
            GameObject tongue = Part("Tongue", PrimitiveType.Sphere, _head, new Vector3(0.05f, -0.18f, 0.33f), new Vector3(0.07f, 0.09f, 0.05f), new Color(0.96f, 0.48f, 0.58f));
            tongue.transform.localRotation = Quaternion.Euler(22f, 0f, -15f);
            Part("Drool", PrimitiveType.Capsule, _head, new Vector3(0.06f, -0.24f, 0.34f), new Vector3(0.03f, 0.05f, 0.03f), new Color(0.75f, 0.90f, 0.98f));

            // 비뚤어진 빨간 넥타이
            GameObject tie = Part("Tie", PrimitiveType.Cube, _pivot, new Vector3(0.03f, 0.20f, 0.25f), new Vector3(0.09f, 0.26f, 0.04f), palette.Tie);
            tie.transform.localRotation = Quaternion.Euler(0f, 0f, 16f);
            _tie = tie.transform;
            Part("TieKnot", PrimitiveType.Cube, _pivot, new Vector3(0.01f, 0.34f, 0.25f), new Vector3(0.10f, 0.07f, 0.06f), palette.Tie);
        }

        private static GameObject RoundedBoxPart(string name, Transform parent, Vector3 localPosition, Vector3 size, float radius, Color color)
        {
            GameObject part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;

            MeshFilter filter = part.AddComponent<MeshFilter>();
            filter.sharedMesh = CreateRoundedBoxMesh(size, radius, 6);

            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = PrototypeMaterials.Get($"char_{ColorUtility.ToHtmlStringRGB(color)}", color);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return part;
        }

        private static Mesh CreateRoundedBoxMesh(Vector3 size, float radius, int segments)
        {
            float r = Mathf.Min(radius, Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * 0.45f);
            Vector3 half = size * 0.5f;
            Vector3 inner = new Vector3(Mathf.Max(0.001f, half.x - r), Mathf.Max(0.001f, half.y - r), Mathf.Max(0.001f, half.z - r));

            int grid = segments + 1;
            int vertsPerFace = grid * grid;
            Vector3[] vertices = new Vector3[vertsPerFace * 6];
            Vector3[] normals = new Vector3[vertsPerFace * 6];
            int[] triangles = new int[segments * segments * 6 * 6];

            Vector3[] faceNormals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            Vector3[] faceTangents = { Vector3.forward, Vector3.back, Vector3.right, Vector3.right, Vector3.left, Vector3.right };
            Vector3[] faceBitangents = { Vector3.up, Vector3.up, Vector3.forward, Vector3.back, Vector3.up, Vector3.up };

            int vOffset = 0;
            int tOffset = 0;

            for (int f = 0; f < 6; f++)
            {
                Vector3 n = faceNormals[f];
                Vector3 uAxis = faceTangents[f];
                Vector3 vAxis = faceBitangents[f];

                for (int y = 0; y < grid; y++)
                {
                    float v = (float)y / segments * 2f - 1f;
                    for (int x = 0; x < grid; x++)
                    {
                        float u = (float)x / segments * 2f - 1f;
                        Vector3 raw = Vector3.Scale(n + uAxis * u + vAxis * v, half);
                        Vector3 clamped = new Vector3(
                            Mathf.Clamp(raw.x, -inner.x, inner.x),
                            Mathf.Clamp(raw.y, -inner.y, inner.y),
                            Mathf.Clamp(raw.z, -inner.z, inner.z));

                        Vector3 dir = raw - clamped;
                        Vector3 normal = dir.sqrMagnitude > 0.000001f ? dir.normalized : n;

                        int idx = vOffset + y * grid + x;
                        vertices[idx] = clamped + normal * r;
                        normals[idx] = normal;
                    }
                }

                for (int y = 0; y < segments; y++)
                {
                    for (int x = 0; x < segments; x++)
                    {
                        int a = vOffset + y * grid + x;
                        int b = a + 1;
                        int c = a + grid;
                        int d = c + 1;

                        triangles[tOffset++] = a;
                        triangles[tOffset++] = c;
                        triangles[tOffset++] = b;
                        triangles[tOffset++] = b;
                        triangles[tOffset++] = c;
                        triangles[tOffset++] = d;
                    }
                }

                vOffset += vertsPerFace;
            }

            Mesh mesh = new Mesh { name = "RoundedBox" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Transform LimbPivot(string name, Transform parent, Vector3 localPosition)
        {
            Transform pivot = new GameObject(name).transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = localPosition;
            return pivot;
        }

        private static GameObject Part(string name, PrimitiveType type, Transform parent, Vector3 localPosition, Vector3 localScale, Color color)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;

            Collider collider = part.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }

            Renderer renderer = part.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = PrototypeMaterials.Get($"char_{ColorUtility.ToHtmlStringRGB(color)}", color);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            return part;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _time += dt;

            float targetFall = Mathf.Clamp01(FallBlend);
            if (_smoothedFall < 0.05f && targetFall > 0.05f)
            {
                _fallRollSign = Mathf.Abs(Balance) > 0.05f ? Mathf.Sign(Balance) : (Random.value < 0.5f ? -1f : 1f);
            }

            _smoothedBalance = Mathf.Lerp(_smoothedBalance, Mathf.Clamp(Balance, -1f, 1f), 1f - Mathf.Exp(-8f * dt));
            // 넘어질 때는 중력처럼 가속하고, 일어날 때는 부드럽게 감속
            float fallSpeed = targetFall > _smoothedFall ? 5.5f : 3.2f;
            _smoothedFall = Mathf.Lerp(_smoothedFall, targetFall, 1f - Mathf.Exp(-fallSpeed * dt));

            float loco = Mathf.Clamp01(Locomotion);
            _walkCycle += loco * dt * 8.5f;

            float standing = (1f - loco) * (1f - _smoothedFall);
            float urgency = Mathf.Clamp01(IdleUrgency) * standing;

            // Perlin 노이즈 기반의 불규칙한 비틀거림 (매번 다른 패턴)
            float nSide = Mathf.PerlinNoise(_time * 1.9f + _wobbleSeed, 0.31f) * 2f - 1f;
            float nFront = Mathf.PerlinNoise(0.73f, _time * 1.7f + _wobbleSeed) * 2f - 1f;
            float idleSideSway = (nSide * 11f + Mathf.Sin(_time * 3.4f + _wobbleSeed) * 3.5f) * (1f + urgency * 1.5f);
            float idleFrontSway = (nFront * 8.5f + Mathf.Cos(_time * 2.9f + _wobbleSeed) * 2.5f) * (1f + urgency * 1.6f) * standing;

            // 넘어질수록 몸통이 바닥으로 내려오고, 걸을 때는 살짝 통통 튄다
            float walkBob = Mathf.Abs(Mathf.Sin(_walkCycle)) * 0.045f * loco * (1f - _smoothedFall);
            float fallDrop = Mathf.Lerp(0f, -0.25f, Mathf.SmoothStep(0f, 1f, _smoothedFall));
            float getUpDip = IsGettingUp ? -Mathf.Sin(_smoothedFall * Mathf.PI) * 0.06f : 0f;
            _pivot.localPosition = _pivotHome + new Vector3(0f, walkBob + fallDrop + getUpDip, 0f);

            float fallRoll = _smoothedFall * 22f * _fallRollSign;
            float tilt = _smoothedBalance * 26f + idleSideSway * (1f - _smoothedFall) + fallRoll;
            if (Stun) tilt += Mathf.Sin(_time * 48f) * 6f;

            float walkYawTwist = Mathf.Sin(_walkCycle) * 7f * loco * (1f - _smoothedFall);
            float fallPitch = Mathf.SmoothStep(0f, 84f, _smoothedFall) + idleFrontSway - KickBlend * 18f;
            _pivot.localRotation = Quaternion.Slerp(
                _pivot.localRotation,
                Quaternion.Euler(fallPitch, SpinAngle + walkYawTwist, tilt),
                1f - Mathf.Exp(-14f * dt));

            // 걷기·비틀거림·발차기·넘어짐/기상 관절 애니메이션
            float swing = Mathf.Sin(_walkCycle) * 36f * loco;
            float shuffle = (Mathf.PerlinNoise(_time * 4.5f + _wobbleSeed, 1.9f) * 2f - 1f) * 18f * (0.25f + urgency);
            float armFlail = (Mathf.PerlinNoise(2.3f, _time * 5.2f + _wobbleSeed) * 2f - 1f) * (14f + urgency * 32f) * standing;
            float panicLift = (Mathf.Abs(_smoothedBalance) * 22f + urgency * 32f) * (1f - _smoothedFall);
            float kickAngle = KickBlend * -82f;

            float legPitchL = swing + shuffle + KickBlend * 18f;
            float legPitchR = Mathf.Lerp(-swing - shuffle, kickAngle, KickBlend);
            // 넘어졌을 때는 다리가 살짝 구부러지고 벌어짐
            legPitchL = Mathf.Lerp(legPitchL, -16f, _smoothedFall);
            legPitchR = Mathf.Lerp(legPitchR, -12f, _smoothedFall);
            _legLeft.localRotation = Quaternion.Euler(legPitchL, 0f, 3f + urgency * 5f + _smoothedFall * 10f);
            _legRight.localRotation = Quaternion.Euler(legPitchR, 0f, -3f - urgency * 5f - _smoothedFall * 10f);

            // 무릎 굽힘: 다리를 뒤로/위로 들 때 무릎이 굽혀지고, 킥 정점에선 쭉 뻗음
            float kneeBendL = Mathf.Clamp01(Mathf.Sin(_walkCycle + 0.8f)) * 42f * loco + _smoothedFall * 34f;
            float kneeBendR = Mathf.Clamp01(Mathf.Sin(-_walkCycle + 0.8f)) * 42f * loco + _smoothedFall * 28f;
            kneeBendR = Mathf.Lerp(kneeBendR, 8f, KickBlend);
            _kneeLeft.localRotation = Quaternion.Euler(kneeBendL, 0f, 0f);
            _kneeRight.localRotation = Quaternion.Euler(kneeBendR, 0f, 0f);

            // 팔 + 팔꿈치: 기상 중에는 팔을 앞으로 뻗어 바닥을 짚는 느낌
            float pushUpReach = IsGettingUp ? Mathf.Sin(_smoothedFall * Mathf.PI) * -65f : _smoothedFall * -35f;
            float armPitchL = -swing * 0.8f + armFlail + pushUpReach;
            float armPitchR = swing * 0.8f - armFlail + pushUpReach;
            _armLeft.localRotation = Quaternion.Euler(armPitchL, 0f, 18f + _smoothedBalance * 22f + panicLift + _smoothedFall * 24f);
            _armRight.localRotation = Quaternion.Euler(armPitchR, 0f, -18f + _smoothedBalance * 22f - panicLift - _smoothedFall * 24f);

            float elbowBendL = -22f - Mathf.Clamp01(Mathf.Cos(_walkCycle)) * 28f * loco - _smoothedFall * 25f;
            float elbowBendR = -22f - Mathf.Clamp01(-Mathf.Cos(_walkCycle)) * 28f * loco - _smoothedFall * 25f;
            _elbowLeft.localRotation = Quaternion.Euler(elbowBendL, 0f, 0f);
            _elbowRight.localRotation = Quaternion.Euler(elbowBendR, 0f, 0f);

            // 술 취한 고개 흔들림 + 토할 때 숙이기
            float headRoll = Mathf.Sin(_time * 1.9f) * (6f + urgency * 10f) + _smoothedBalance * 14f;
            float headPitch = ThrowUp ? 32f : Mathf.Sin(_time * 2.6f) * (5f + urgency * 8f);
            _head.localRotation = Quaternion.Euler(headPitch, Mathf.Sin(_time * 1.5f) * (8f + urgency * 8f), headRoll);
            _head.localPosition = _headHome + new Vector3(0f, Mathf.Sin(_time * 2.4f + 0.6f) * 0.016f, 0f);

            if (_tie != null)
            {
                _tie.localRotation = Quaternion.Euler(_smoothedBalance * -18f, 0f, 14f + Mathf.Sin(_time * 3f) * 6f);
            }
        }
    }
}
