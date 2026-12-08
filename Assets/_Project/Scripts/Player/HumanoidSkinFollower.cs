using UnityEngine;

namespace Velo.StumbleHome.Player
{
    /// <summary>
    /// Meshy Humanoid FBX 모델(Normal / Buff)을 로드해
    /// Active Ragdoll(CharacterVisual)의 관절 움직임을 실시간으로 따라가게 하는 스킨 어댑터.
    /// </summary>
    public sealed class HumanoidSkinFollower : MonoBehaviour
    {
        public enum CharacterKind
        {
            Normal,
            Buff
        }

        private const string NormalPrefabPath = "Characters/Normal/Meshy_AI_Drowsy_Drooler_20261208_texture";
        private const string BuffPrefabPath = "Characters/Buff/Meshy_AI_Musclebound_Goofball_20261208_texture";
        private const string NormalTexPath = "Characters/Normal/Meshy_AI_Drowsy_Drooler_20261208_texture";
        private const string BuffTexPath = "Characters/Buff/Meshy_AI_Musclebound_Goofball_20261208_texture";

        /// <summary>프리미티브 래그돌에서 발바닥(캐릭터 루트)부터 골반까지의 높이. 모델 골반을 여기에 맞춘다.</summary>
        private const float VisualPelvisHeight = 0.585f;

        [Tooltip("자동으로 맞춘 골반 높이를 손으로 보정할 때 쓴다(m). 양수면 모델이 떠오르고 음수면 내려간다.")]
        [SerializeField] private float hipsHeightOffset;

        private Animator _animator;
        private Transform _hips;
        private Transform _head;
        private Transform _upperArmL;
        private Transform _lowerArmL;
        private Transform _upperArmR;
        private Transform _lowerArmR;
        private Transform _upperLegL;
        private Transform _lowerLegL;
        private Transform _upperLegR;
        private Transform _lowerLegR;

        private Transform _srcPelvis;
        private Transform _srcHead;
        private Transform _srcArmL;
        private Transform _srcElbowL;
        private Transform _srcArmR;
        private Transform _srcElbowR;
        private Transform _srcLegL;
        private Transform _srcKneeL;
        private Transform _srcLegR;
        private Transform _srcKneeR;

        private Quaternion _hipsOffset = Quaternion.identity;
        private Quaternion _headOffset = Quaternion.identity;
        private Quaternion _upperArmLOffset = Quaternion.identity;
        private Quaternion _lowerArmLOffset = Quaternion.identity;
        private Quaternion _upperArmROffset = Quaternion.identity;
        private Quaternion _lowerArmROffset = Quaternion.identity;
        private Quaternion _upperLegLOffset = Quaternion.identity;
        private Quaternion _lowerLegLOffset = Quaternion.identity;
        private Quaternion _upperLegROffset = Quaternion.identity;
        private Quaternion _lowerLegROffset = Quaternion.identity;
        private Vector3 _hipsLocalPosToPelvis;
        private bool _ready;

        public static bool TryAttach(
            CharacterVisual owner,
            CharacterKind kind,
            Transform srcPelvis,
            Transform srcHead,
            Transform srcArmL,
            Transform srcElbowL,
            Transform srcArmR,
            Transform srcElbowR,
            Transform srcLegL,
            Transform srcKneeL,
            Transform srcLegR,
            Transform srcKneeR)
        {
            string prefabPath = kind == CharacterKind.Buff ? BuffPrefabPath : NormalPrefabPath;
            GameObject prefab = Resources.Load<GameObject>(prefabPath);
            if (prefab == null) return false;

            GameObject instance = Instantiate(prefab, owner.transform, false);
            instance.name = kind == CharacterKind.Buff ? "HumanoidSkin_Buff" : "HumanoidSkin_Normal";

            Animator anim = instance.GetComponentInChildren<Animator>();
            if (anim == null || !anim.isHuman)
            {
                Destroy(instance);
                return false;
            }

            // 에디터에서 텍스처가 빠진 경우를 대비해 Resources의 2K 텍스처를 직접 연결해 준다.
            ApplyFallbackTextures(instance, kind);

            // 콜라이더가 중복 생성되어 있을 경우 제거해 물리 충돌을 막는다.
            Collider[] cols = instance.GetComponentsInChildren<Collider>();
            for (int i = 0; i < cols.Length; i++) Destroy(cols[i]);

            // 본이 루트에서 멀어져도 화면 밖 컬링으로 캐릭터가 사라지지 않게 한다.
            SkinnedMeshRenderer[] smrs = instance.GetComponentsInChildren<SkinnedMeshRenderer>();
            for (int i = 0; i < smrs.Length; i++) smrs[i].updateWhenOffscreen = true;

            HumanoidSkinFollower follower = instance.AddComponent<HumanoidSkinFollower>();
            follower.Init(
                anim,
                kind,
                srcPelvis,
                srcHead,
                srcArmL,
                srcElbowL,
                srcArmR,
                srcElbowR,
                srcLegL,
                srcKneeL,
                srcLegR,
                srcKneeR);

            // 기존 프리미티브 메시는 숨기되 Transform/Rigidbody/Joint 계층은 그대로 유지한다.
            Renderer[] srcRenderers = srcPelvis.GetComponentsInChildren<Renderer>();
            for (int i = 0; i < srcRenderers.Length; i++)
            {
                if (srcRenderers[i].gameObject.name.StartsWith("Soju")) continue;
                srcRenderers[i].enabled = false;
            }

            return true;
        }

        private static void ApplyFallbackTextures(GameObject root, CharacterKind kind)
        {
            string basePath = kind == CharacterKind.Buff ? BuffTexPath : NormalTexPath;
            Texture2D albedo = Resources.Load<Texture2D>(basePath);
            Texture2D normal = Resources.Load<Texture2D>(basePath + "_normal");
            Texture2D metallic = Resources.Load<Texture2D>(basePath + "_metallic");
            if (albedo == null) return;

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null) continue;
                    if (mats[m].mainTexture == null)
                    {
                        mats[m].mainTexture = albedo;
                        if (mats[m].HasProperty("_BaseMap")) mats[m].SetTexture("_BaseMap", albedo);
                    }
                    if (normal != null && mats[m].HasProperty("_BumpMap") && mats[m].GetTexture("_BumpMap") == null)
                    {
                        mats[m].SetTexture("_BumpMap", normal);
                    }
                    if (metallic != null && mats[m].HasProperty("_MetallicGlossMap") && mats[m].GetTexture("_MetallicGlossMap") == null)
                    {
                        mats[m].SetTexture("_MetallicGlossMap", metallic);
                    }
                }
            }
        }

        private void Init(
            Animator anim,
            CharacterKind kind,
            Transform srcPelvis,
            Transform srcHead,
            Transform srcArmL,
            Transform srcElbowL,
            Transform srcArmR,
            Transform srcElbowR,
            Transform srcLegL,
            Transform srcKneeL,
            Transform srcLegR,
            Transform srcKneeR)
        {
            _animator = anim;
            _animator.applyRootMotion = false;
            _animator.enabled = false;

            _srcPelvis = srcPelvis;
            _srcHead = srcHead;
            _srcArmL = srcArmL;
            _srcElbowL = srcElbowL;
            _srcArmR = srcArmR;
            _srcElbowR = srcElbowR;
            _srcLegL = srcLegL;
            _srcKneeL = srcKneeL;
            _srcLegR = srcLegR;
            _srcKneeR = srcKneeR;

            _hips = _animator.GetBoneTransform(HumanBodyBones.Hips);
            _head = _animator.GetBoneTransform(HumanBodyBones.Head);
            _upperArmL = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _lowerArmL = _animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _upperArmR = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            _lowerArmR = _animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            _upperLegL = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            _lowerLegL = _animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            _upperLegR = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            _lowerLegR = _animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);

            if (_hips == null) return;

            // 모델 높이를 기존 캐릭터(~1.55m, 헬창은 약간 더 크게 ~1.72m)에 맞춘다.
            float targetHeight = kind == CharacterKind.Buff ? 1.72f : 1.55f;
            Bounds bounds = CalculateWorldBounds(gameObject);
            if (bounds.size.y > 0.05f)
            {
                float scale = targetHeight / bounds.size.y;
                transform.localScale = Vector3.one * scale;
            }

            // 바인드 포즈(A-포즈) 기준으로 각 본의 월드 회전 오프셋을 기록한다.
            // 주의: Meshy 모델이 T/A 포즈로 서 있을 때 팔은 옆으로 뻗어 있으므로(좌: -X, 우: +X),
            // 물리 본(차렷: -Y)과의 초기 각도 차이를 오프셋으로 저장해 두면 자연스럽게 따라간다.
            _hipsOffset = Quaternion.Inverse(srcPelvis.rotation) * _hips.rotation;
            if (_head != null && srcHead != null) _headOffset = Quaternion.Inverse(srcHead.rotation) * _head.rotation;
            if (_upperArmL != null && srcArmL != null) _upperArmLOffset = Quaternion.Inverse(srcArmL.rotation) * _upperArmL.rotation;
            if (_lowerArmL != null && srcElbowL != null) _lowerArmLOffset = Quaternion.Inverse(srcElbowL.rotation) * _lowerArmL.rotation;
            if (_upperArmR != null && srcArmR != null) _upperArmROffset = Quaternion.Inverse(srcArmR.rotation) * _upperArmR.rotation;
            if (_lowerArmR != null && srcElbowR != null) _lowerArmROffset = Quaternion.Inverse(srcElbowR.rotation) * _lowerArmR.rotation;
            if (_upperLegL != null && srcLegL != null) _upperLegLOffset = Quaternion.Inverse(srcLegL.rotation) * _upperLegL.rotation;
            if (_lowerLegL != null && srcKneeL != null) _lowerLegLOffset = Quaternion.Inverse(srcKneeL.rotation) * _lowerLegL.rotation;
            if (_upperLegR != null && srcLegR != null) _upperLegROffset = Quaternion.Inverse(srcLegR.rotation) * _upperLegR.rotation;
            if (_lowerLegR != null && srcKneeR != null) _lowerLegROffset = Quaternion.Inverse(srcKneeR.rotation) * _lowerLegR.rotation;

            _hipsLocalPosToPelvis = new Vector3(0f, MeasureHipsHeight(_hips, kind) + hipsHeightOffset, 0f);

            // 소주병은 구형 팔꿈치 대신 실제 Humanoid 오른손 본에 붙여 둥둥 뜨지 않게 한다.
            Transform rightHand = _animator.GetBoneTransform(HumanBodyBones.RightHand);
            Transform soju = srcElbowR != null ? srcElbowR.Find("SojuBottle") : null;
            if (soju != null)
            {
                if (rightHand != null)
                {
                    float handWorldScale = Mathf.Max(0.0001f, rightHand.lossyScale.x);
                    float invScale = 1f / handWorldScale;
                    soju.SetParent(rightHand, false);
                    soju.localPosition = new Vector3(0f, 0.04f, 0.03f) * invScale;
                    soju.localRotation = Quaternion.Euler(80f, 0f, -10f);
                    soju.localScale = new Vector3(0.09f, 0.15f, 0.09f) * invScale;
                }
                else
                {
                    Renderer[] sojuRenderers = soju.GetComponentsInChildren<Renderer>();
                    for (int i = 0; i < sojuRenderers.Length; i++) sojuRenderers[i].enabled = false;
                }
            }

            _ready = true;
        }

        /// <summary>
        /// 모델 골반이 프리미티브 래그돌의 골반 높이(0.585m)에 오도록 오프셋을 잰다.
        /// 이렇게 하면 바인드 포즈에서 발바닥이 지면에 닿고, 다리가 꺾이면 발도 같이 따라간다.
        /// </summary>
        private float MeasureHipsHeight(Transform hips, CharacterKind kind)
        {
            Transform leftFoot = _animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform rightFoot = _animator.GetBoneTransform(HumanBodyBones.RightFoot);
            Transform leftToes = _animator.GetBoneTransform(HumanBodyBones.LeftToes);
            Transform rightToes = _animator.GetBoneTransform(HumanBodyBones.RightToes);

            float lowest = float.MaxValue;
            lowest = Mathf.Min(lowest, leftToes != null ? leftToes.position.y : float.MaxValue);
            lowest = Mathf.Min(lowest, rightToes != null ? rightToes.position.y : float.MaxValue);
            if (lowest >= float.MaxValue - 1f)
            {
                lowest = Mathf.Min(leftFoot != null ? leftFoot.position.y : float.MaxValue, rightFoot != null ? rightFoot.position.y : float.MaxValue);
            }
            if (lowest >= float.MaxValue - 1f) return 0.06f;

            float hipsAboveFeet = hips.position.y - lowest;
            if (hipsAboveFeet <= 0.05f || hipsAboveFeet > 2.5f) return 0.06f;

            // 목표: 모델 골반 = 래그돌 골반(발바닥에서 0.585m). 헬창은 몸이 커서 살짝 더 올린다.
            float targetPelvis = VisualPelvisHeight + (kind == CharacterKind.Buff ? 0.04f : 0f);
            return hipsAboveFeet - targetPelvis;
        }

        private static Bounds CalculateWorldBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(root.transform.position, Vector3.zero);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        private void LateUpdate()
        {
            if (!_ready || _srcPelvis == null || _hips == null) return;

            _hips.position = _srcPelvis.TransformPoint(_hipsLocalPosToPelvis);
            _hips.rotation = _srcPelvis.rotation * _hipsOffset;

            if (_head != null && _srcHead != null) _head.rotation = _srcHead.rotation * _headOffset;
            if (_upperArmL != null && _srcArmL != null) _upperArmL.rotation = _srcArmL.rotation * _upperArmLOffset;
            if (_lowerArmL != null && _srcElbowL != null) _lowerArmL.rotation = _srcElbowL.rotation * _lowerArmLOffset;
            if (_upperArmR != null && _srcArmR != null) _upperArmR.rotation = _srcArmR.rotation * _upperArmROffset;
            if (_lowerArmR != null && _srcElbowR != null) _lowerArmR.rotation = _srcElbowR.rotation * _lowerArmROffset;
            if (_upperLegL != null && _srcLegL != null) _upperLegL.rotation = _srcLegL.rotation * _upperLegLOffset;
            if (_lowerLegL != null && _srcKneeL != null) _lowerLegL.rotation = _srcKneeL.rotation * _lowerLegLOffset;
            if (_upperLegR != null && _srcLegR != null) _upperLegR.rotation = _srcLegR.rotation * _upperLegROffset;
            if (_lowerLegR != null && _srcKneeR != null) _lowerLegR.rotation = _srcKneeR.rotation * _lowerLegROffset;
        }
    }
}
