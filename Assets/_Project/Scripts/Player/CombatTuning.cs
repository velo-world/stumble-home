using System;
using UnityEngine;

namespace Velo.StumbleHome.Player
{
    /// <summary>
    /// 때리기 수치. DrunkPlayerController 인스펙터에 이 블록 하나로 접혀서 보인다.
    /// </summary>
    [Serializable]
    public struct PunchTuning
    {
        [Tooltip("쿨다운(초).")]
        [Min(0f)] public float cooldown;
        [Tooltip("어깨에서 주먹이 닿는 거리(m).")]
        [Min(0f)] public float range;
        [Tooltip("주먹 판정 반지름(m).")]
        [Min(0f)] public float radius;
        [Tooltip("맞은 쪽에 싣는 충격량.")]
        [Min(0f)] public float force;
        [Tooltip("기획상 피해량(밀치기 세기 계산용).")]
        [Min(0f)] public float amount;
        [Tooltip("때린 본인이 반작용으로 도는 각도.")]
        [Min(0f)] public float spinDegrees;
        [Tooltip("반작용 회전 시간(초).")]
        [Min(0.05f)] public float spinDuration;
        [Tooltip("때린 본인이 넘어질 확률(멀쩡할 때).")]
        [Range(0f, 1f)] public float selfFallChance;
        [Tooltip("때린 본인이 넘어질 확률(만취).")]
        [Range(0f, 1f)] public float selfFallChanceAtMaxDrunk;
        public LayerMask mask;

        public static PunchTuning Default => new PunchTuning
        {
            cooldown = 5f,
            range = 1.45f,
            radius = 0.5f,
            force = 9f,
            amount = 12f,
            spinDegrees = 360f,
            spinDuration = 0.45f,
            selfFallChance = 0.2f,
            selfFallChanceAtMaxDrunk = 0.65f,
            mask = ~0
        };
    }

    /// <summary>
    /// 발차기 수치. 발이 실제로 뻗어 나간 위치에서 판정한다.
    /// </summary>
    [Serializable]
    public struct KickTuning
    {
        [Tooltip("쿨다운(초).")]
        [Min(0f)] public float cooldown;
        [Tooltip("동작 전체 길이(초). 무릎 들기 → 뻗기 → 거두기의 합.")]
        [Min(0.1f)] public float duration;
        [Tooltip("동작 길이 대비 발이 가장 멀리 뻗는 순간(0~1). 이때 판정이 들어간다.")]
        [Range(0.2f, 0.9f)] public float impactPhase;
        [Tooltip("차는 발 앞 판정 반지름(m).")]
        [Min(0f)] public float footRadius;
        [Tooltip("맞은 쪽에 싣는 충격량.")]
        [Min(0f)] public float force;
        [Tooltip("충격량 중 위로 뜨는 성분(골반을 살짝 들어 올린다).")]
        [Min(0f)] public float lift;
        [Tooltip("기획상 피해량.")]
        [Min(0f)] public float amount;
        [Tooltip("찬 쪽 골반에 뒤로 실리는 반작용.")]
        [Min(0f)] public float recoil;
        [Tooltip("찬 본인이 미끄러져 넘어질 확률(멀쩡할 때).")]
        [Range(0f, 1f)] public float selfFallChance;
        [Tooltip("찬 본인이 미끄러져 넘어질 확률(만취).")]
        [Range(0f, 1f)] public float selfFallChanceAtMaxDrunk;
        public LayerMask mask;

        public static KickTuning Default => new KickTuning
        {
            cooldown = 3.5f,
            duration = 0.52f,
            impactPhase = 0.48f,
            footRadius = 0.30f,
            force = 12f,
            lift = 1.6f,
            amount = 16f,
            recoil = 1.8f,
            selfFallChance = 0.18f,
            selfFallChanceAtMaxDrunk = 0.55f,
            mask = ~0
        };
    }

    /// <summary>
    /// 와사바리(목감싸 다리걸기 = 밭다리) 수치.
    /// ① 목 감싸기 → ② 정강이로 다리 걸기(이때 판정) → ③ 끌어내리기 순서다.
    /// 판정은 화면에 보이는 실제 정강이·발 궤적과 상대 다리 축으로 한다.
    /// </summary>
    [Serializable]
    public struct SweepTuning
    {
        [Tooltip("쿨다운(초).")]
        [Min(0f)] public float cooldown;
        [Tooltip("동작 전체 길이(초).")]
        [Min(0.1f)] public float duration;
        [Tooltip("동작 길이 대비 목을 잡는 순간(0~1). 여기서 못 잡으면 다리도 못 건다.")]
        [Range(0.05f, 0.6f)] public float clinchPhase;
        [Tooltip("동작 길이 대비 정강이가 상대 다리에 닿는 순간(0~1). 여기서 넘어뜨린다.")]
        [Range(0.2f, 0.95f)] public float impactPhase;
        [Tooltip("동작 길이 대비 상체를 아래로 실어 끌어내리는 순간(0~1).")]
        [Range(0.2f, 0.98f)] public float pullPhase;
        [Tooltip("목을 감을 수 있는 거리(m).")]
        [Min(0f)] public float clinchReach;
        [Tooltip("목 감기 판정 반지름(m).")]
        [Min(0f)] public float clinchRadius;
        [Tooltip("정강이 접촉 판정 반지름(m). 정강이 두께 + 상대 다리 두께 + 여유.")]
        [Min(0f)] public float shinRadius;
        [Tooltip("상대 다리 축으로 볼 높이(m). 발목에서 이 높이까지가 걸리는 부위다.")]
        [Min(0.1f)] public float legHeight;
        [Tooltip("접촉으로 인정하는 가장 낮은 높이(m, 상대 발바닥 기준).")]
        [Min(0f)] public float ankleMin;
        [Tooltip("접촉으로 인정하는 가장 높은 높이(m, 상대 발바닥 기준).")]
        [Min(0f)] public float ankleMax;
        [Tooltip("목을 잡아 끌어오는 힘.")]
        [Min(0f)] public float pullForce;
        [Tooltip("끌어올리며 발목을 걷어차는 위쪽 성분.")]
        [Min(0f)] public float liftForce;
        [Tooltip("정강이가 지나간 방향으로 실리는 충격량.")]
        [Min(0f)] public float sweepForce;
        [Tooltip("걸린 다리 쪽에 실리는 위쪽 성분.")]
        [Min(0f)] public float sweepLift;
        [Tooltip("목을 잡은 뒤 상대가 끌려오는 시간(초).")]
        [Min(0f)] public float dragDuration;
        [Tooltip("끌려오는 가속도(m/s²).")]
        [Min(0f)] public float dragAcceleration;
        [Tooltip("끌어내릴 때 내 골반에 싣는 전진 충격량.")]
        [Min(0f)] public float lungeForce;
        [Tooltip("끌어내릴 때 내 골반에 싣는 하강 충격량.")]
        [Min(0f)] public float dropForce;
        [Tooltip("끌어내릴 때 내 몸을 굴리는 토크.")]
        [Min(0f)] public float tumbleTorque;
        [Tooltip("내가 발에 걸려 같이 넘어질 확률(멀쩡할 때).")]
        [Range(0f, 1f)] public float selfFallChance;
        [Tooltip("내가 발에 걸려 같이 넘어질 확률(만취).")]
        [Range(0f, 1f)] public float selfFallChanceAtMaxDrunk;
        public LayerMask mask;

        public static SweepTuning Default => new SweepTuning
        {
            cooldown = 6f,
            duration = 0.95f,
            clinchPhase = 0.26f,
            impactPhase = 0.56f,
            pullPhase = 0.74f,
            clinchReach = 1.2f,
            clinchRadius = 0.40f,
            shinRadius = 0.28f,
            legHeight = 0.62f,
            ankleMin = 0.02f,
            ankleMax = 0.62f,
            pullForce = 8f,
            liftForce = 1.4f,
            sweepForce = 6f,
            sweepLift = 1.0f,
            dragDuration = 0.24f,
            dragAcceleration = 16f,
            lungeForce = 14f,
            dropForce = 4f,
            tumbleTorque = 2.2f,
            selfFallChance = 0.14f,
            selfFallChanceAtMaxDrunk = 0.55f,
            mask = ~0
        };
    }

    /// <summary>
    /// 사람 들기·업기·던지기 수치. 기준점은 모두 '업힌 사람의 골반'이다.
    /// </summary>
    [Serializable]
    public struct CarryTuning
    {
        [Tooltip("앞에서 업을 수 있는 거리(m).")]
        [Min(0f)] public float liftRange;
        [Tooltip("업기 판정 반지름(m).")]
        [Min(0f)] public float liftRadius;
        [Tooltip("운반자 골반 기준 업힌 사람 골반의 위치. x 옆, y 위, z 앞(음수면 등 뒤).")]
        public Vector3 anchorOffset;
        [Tooltip("업고 있을 때 이동속도 배율.")]
        [Range(0.1f, 1f)] public float speedMultiplier;
        [Tooltip("골반이 기준점을 따라가는 정도(1/초). 낮추면 업힌 사람이 살짝 처진다.")]
        [Min(1f)] public float followStiffness;
        [Tooltip("등 뒤로 집어던지는 힘.")]
        [Min(0f)] public float throwForce;
        [Tooltip("던질 때 위로 뜨는 힘.")]
        [Min(0f)] public float throwLift;
        [Tooltip("던질 때 잡고 있던 자리에서 몸을 빼는 뒤쪽 거리(m).")]
        [Min(0f)] public float throwBack;
        [Tooltip("내려놓을 때 앞으로 놓는 거리(m).")]
        [Min(0f)] public float dropForward;
        [Tooltip("업기·내리기 뒤 서로 몸이 부딪히지 않게 무시하는 시간(초).")]
        [Min(0f)] public float collisionGrace;
        public LayerMask mask;

        public static CarryTuning Default => new CarryTuning
        {
            liftRange = 1.35f,
            liftRadius = 0.5f,
            anchorOffset = new Vector3(0f, 0.52f, -0.34f),
            speedMultiplier = 0.75f,
            followStiffness = 26f,
            throwForce = 12f,
            throwLift = 5.5f,
            throwBack = 0.35f,
            dropForward = 0.55f,
            collisionGrace = 0.35f,
            mask = ~0
        };
    }

    /// <summary>
    /// 접촉 판정 기하 헬퍼. 실제 뼈 위치로 잰 거리만 쓴다.
    /// </summary>
    public static class ContactGeometry
    {
        /// <summary>점 p에서 선분 a-b까지 가장 가까운 점.</summary>
        public static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a;
            float lengthSq = ab.sqrMagnitude;
            if (lengthSq < 1e-6f) return a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lengthSq);
            return a + ab * t;
        }

        /// <summary>
        /// 두 선분 사이의 가장 가까운 두 점. 다리·정강이처럼 가는 부위의 접촉을 볼 때 쓴다.
        /// </summary>
        public static float SegmentDistance(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, out Vector3 onA, out Vector3 onB)
        {
            Vector3 u = a1 - a0;
            Vector3 v = b1 - b0;
            Vector3 w = a0 - b0;
            float aa = Vector3.Dot(u, u);
            float bb = Vector3.Dot(u, v);
            float cc = Vector3.Dot(v, v);
            float dd = Vector3.Dot(u, w);
            float ee = Vector3.Dot(v, w);
            float denominator = aa * cc - bb * bb;

            float s;
            float t;
            if (denominator < 1e-6f || aa < 1e-6f || cc < 1e-6f)
            {
                s = 0f;
                t = cc > 1e-6f ? Mathf.Clamp01(ee / cc) : 0f;
            }
            else
            {
                s = Mathf.Clamp01((bb * ee - cc * dd) / denominator);
                t = (bb * s + ee) / cc;
                if (t < 0f)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-dd / aa);
                }
                else if (t > 1f)
                {
                    t = 1f;
                    s = Mathf.Clamp01((bb - dd) / aa);
                }
            }

            onA = a0 + u * s;
            onB = b0 + v * t;
            return Vector3.Distance(onA, onB);
        }
    }
}
