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

        /// <summary>0~1 가만히 서 있어서 넘어지기 직전까지의 위태로운 정도.</summary>
        public float IdleUrgency { get; set; }

        public bool Stun { get; set; }
        public bool ThrowUp { get; set; }

        private Transform _pivot;
        private Transform _head;
        private Transform _armLeft;
        private Transform _armRight;
        private Transform _legLeft;
        private Transform _legRight;
        private Transform _tie;
        private Vector3 _headHome;

        private float _time;
        private float _smoothedBalance;
        private float _smoothedFall;
        private float _walkCycle;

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
            _pivot.localPosition = new Vector3(0f, 0.55f, 0f);

            // 몸통(배 포함) — 2.5등신의 큰 몸
            Part("Torso", PrimitiveType.Capsule, _pivot, new Vector3(0f, 0.22f, 0f), new Vector3(0.52f, 0.34f, 0.46f), palette.Shirt);
            Part("Belly", PrimitiveType.Sphere, _pivot, new Vector3(0f, 0.04f, 0.02f), new Vector3(0.54f, 0.46f, 0.50f), palette.Shirt);

            // 다리
            _legLeft = LimbPivot("LegPivotL", new Vector3(-0.15f, -0.03f, 0f));
            _legRight = LimbPivot("LegPivotR", new Vector3(0.15f, -0.03f, 0f));
            Part("LegL", PrimitiveType.Capsule, _legLeft, new Vector3(0f, -0.26f, 0f), new Vector3(0.19f, 0.26f, 0.19f), palette.Pants);
            Part("LegR", PrimitiveType.Capsule, _legRight, new Vector3(0f, -0.26f, 0f), new Vector3(0.19f, 0.26f, 0.19f), palette.Pants);
            Part("ShoeL", PrimitiveType.Cube, _legLeft, new Vector3(0f, -0.5f, 0.07f), new Vector3(0.22f, 0.1f, 0.36f), palette.Shoe);
            Part("ShoeR", PrimitiveType.Cube, _legRight, new Vector3(0f, -0.5f, 0.07f), new Vector3(0.22f, 0.1f, 0.36f), palette.Shoe);

            // 팔
            _armLeft = LimbPivot("ArmPivotL", new Vector3(-0.31f, 0.3f, 0f));
            _armRight = LimbPivot("ArmPivotR", new Vector3(0.31f, 0.3f, 0f));
            Part("ArmL", PrimitiveType.Capsule, _armLeft, new Vector3(0f, -0.24f, 0f), new Vector3(0.15f, 0.28f, 0.15f), palette.Shirt);
            Part("ArmR", PrimitiveType.Capsule, _armRight, new Vector3(0f, -0.24f, 0f), new Vector3(0.15f, 0.28f, 0.15f), palette.Shirt);
            Part("HandL", PrimitiveType.Sphere, _armLeft, new Vector3(0f, -0.48f, 0f), new Vector3(0.18f, 0.18f, 0.18f), palette.Skin);
            Part("HandR", PrimitiveType.Sphere, _armRight, new Vector3(0f, -0.48f, 0f), new Vector3(0.18f, 0.18f, 0.18f), palette.Skin);

            // 머리
            GameObject head = Part("Head", PrimitiveType.Sphere, _pivot, new Vector3(0f, 0.72f, 0f), new Vector3(0.62f, 0.62f, 0.60f), palette.Skin);
            _head = head.transform;
            _headHome = _head.localPosition;

            Part("Hair", PrimitiveType.Sphere, _head, new Vector3(0f, 0.22f, -0.03f), new Vector3(0.98f, 0.42f, 0.92f), new Color(0.09f, 0.08f, 0.10f));
            Part("EyeL", PrimitiveType.Sphere, _head, new Vector3(-0.17f, 0.05f, 0.42f), new Vector3(0.16f, 0.18f, 0.12f), Color.white);
            Part("EyeR", PrimitiveType.Sphere, _head, new Vector3(0.17f, 0.05f, 0.42f), new Vector3(0.16f, 0.18f, 0.12f), Color.white);
            Part("PupilL", PrimitiveType.Sphere, _head, new Vector3(-0.17f, 0.04f, 0.48f), new Vector3(0.07f, 0.08f, 0.05f), new Color(0.08f, 0.08f, 0.10f));
            Part("PupilR", PrimitiveType.Sphere, _head, new Vector3(0.17f, 0.04f, 0.48f), new Vector3(0.07f, 0.08f, 0.05f), new Color(0.08f, 0.08f, 0.10f));

            // 취한 볼 + 입
            Part("CheekL", PrimitiveType.Sphere, _head, new Vector3(-0.30f, -0.12f, 0.34f), new Vector3(0.22f, 0.16f, 0.12f), new Color(0.95f, 0.45f, 0.45f));
            Part("CheekR", PrimitiveType.Sphere, _head, new Vector3(0.30f, -0.12f, 0.34f), new Vector3(0.22f, 0.16f, 0.12f), new Color(0.95f, 0.45f, 0.45f));
            Part("Mouth", PrimitiveType.Cube, _head, new Vector3(0f, -0.24f, 0.44f), new Vector3(0.16f, 0.05f, 0.04f), new Color(0.35f, 0.12f, 0.14f));

            // 비뚤어진 넥타이
            GameObject tie = Part("Tie", PrimitiveType.Cube, _pivot, new Vector3(0.02f, 0.16f, 0.24f), new Vector3(0.1f, 0.34f, 0.05f), palette.Tie);
            tie.transform.localRotation = Quaternion.Euler(0f, 0f, 14f);
            _tie = tie.transform;
            Part("TieKnot", PrimitiveType.Cube, _pivot, new Vector3(0.02f, 0.36f, 0.23f), new Vector3(0.11f, 0.08f, 0.07f), palette.Tie);
        }

        private Transform LimbPivot(string name, Vector3 localPosition)
        {
            Transform pivot = new GameObject(name).transform;
            pivot.SetParent(_pivot, false);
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

            _smoothedBalance = Mathf.Lerp(_smoothedBalance, Mathf.Clamp(Balance, -1f, 1f), 1f - Mathf.Exp(-8f * dt));
            _smoothedFall = Mathf.MoveTowards(_smoothedFall, Mathf.Clamp01(FallBlend), dt * 2.5f);
            _walkCycle += Mathf.Clamp01(Locomotion) * dt * 9f;

            float standing = (1f - Mathf.Clamp01(Locomotion)) * (1f - _smoothedFall);
            float urgency = Mathf.Clamp01(IdleUrgency) * standing;
            float idleSideSway = (Mathf.Sin(_time * 2.6f) * 7f + Mathf.Sin(_time * 5.1f) * 3.5f) * (1f + urgency * 1.6f);
            float idleFrontSway = (Mathf.Cos(_time * 2.1f) * 4.5f + Mathf.Sin(_time * 4.3f) * 2.5f) * (1f + urgency * 1.8f) * standing;

            float tilt = _smoothedBalance * 26f + idleSideSway * (1f - _smoothedFall);
            if (Stun) tilt += Mathf.Sin(_time * 48f) * 6f;

            float fallPitch = _smoothedFall * 82f + idleFrontSway;
            _pivot.localRotation = Quaternion.Slerp(
                _pivot.localRotation,
                Quaternion.Euler(fallPitch, SpinAngle, tilt),
                1f - Mathf.Exp(-14f * dt));

            // 걷기 사이클 + 서 있을 때 중심 잡으려는 잔발·팔 휘저음
            float swing = Mathf.Sin(_walkCycle) * 34f * Mathf.Clamp01(Locomotion);
            float shuffle = Mathf.Sin(_time * 7.5f) * 12f * urgency;
            float armFlail = Mathf.Sin(_time * 8.5f) * (10f + urgency * 28f) * standing;
            float panicLift = (Mathf.Abs(_smoothedBalance) * 22f + urgency * 32f) * (1f - _smoothedFall);

            _legLeft.localRotation = Quaternion.Euler(swing + shuffle, 0f, 3f + urgency * 5f);
            _legRight.localRotation = Quaternion.Euler(-swing - shuffle, 0f, -3f - urgency * 5f);
            _armLeft.localRotation = Quaternion.Euler(-swing * 0.8f + armFlail, 0f, 18f + _smoothedBalance * 22f + panicLift);
            _armRight.localRotation = Quaternion.Euler(swing * 0.8f - armFlail, 0f, -18f + _smoothedBalance * 22f - panicLift);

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
