using UnityEngine;

namespace Velo.StumbleHome.Core
{
    /// <summary>때리기/밀치기를 받을 수 있는 대상(플레이어, 취객, 소품).</summary>
    public interface IPunchable
    {
        /// <param name="impulse">맞은 방향의 힘(세기 포함).</param>
        /// <param name="hitPoint">맞은 위치.</param>
        /// <param name="source">때린 쪽.</param>
        /// <param name="amount">기획상 피해량(밀치기 세기 계산용).</param>
        void ReceivePunch(Vector3 impulse, Vector3 hitPoint, GameObject source, float amount);
    }

    /// <summary>E로 붙잡을 수 있는 대상(전봇대, 팀원, 카트).</summary>
    public interface IGrabbable
    {
        /// <summary>붙잡았을 때 플레이어가 향할 지점.</summary>
        Transform GrabPoint { get; }
    }

    /// <summary>와사바리(목감싸 다리걸기 = 밭다리)처럼 잡아끌어 넘어뜨릴 수 있는 대상.</summary>
    public interface IKnockdownable
    {
        /// <param name="impulse">넘어지는 방향의 힘(목을 감아 당긴 쪽).</param>
        /// <param name="hitPoint">잡힌 목/머리 위치.</param>
        /// <param name="source">기술을 건 쪽.</param>
        /// <param name="reason">HUD에 표시할 넘어짐 사유.</param>
        void ReceiveKnockdown(Vector3 impulse, Vector3 hitPoint, GameObject source, string reason);
    }

    /// <summary>
    /// 와사바리로 목이 잡힌 뒤 잡은 쪽으로 잠깐 끌려오는 몸(플레이어, 취객 더미).
    /// 넘어뜨리는 판정 직후 짧은 시간에만 호출된다.
    /// </summary>
    public interface IKnockdownPullable
    {
        /// <param name="worldPoint">끌려갈 방향의 기준점(잡은 쪽 몸 위치).</param>
        /// <param name="deltaTime">이번 프레임 시간(초).</param>
        void PullToward(Vector3 worldPoint, float deltaTime);
    }

    /// <summary>
    /// G로 등에 업고(사람 들기) 던질 수 있는 몸. 플레이어와 취객 더미가 구현한다.
    /// 위치는 모두 '업힌 사람의 골반' 월드 좌표로 주고받는다.
    /// </summary>
    public interface IHeavyBody
    {
        /// <summary>몸의 대표 위치(업혀 있는지 판정·거리 계산용).</summary>
        Transform BodyTransform { get; }

        /// <summary>지금 누군가에게 업혀 있는지.</summary>
        bool IsCarried { get; }

        /// <summary>업히기 시작. 상대 조작을 막고 몸을 축 늘어진 자세로 고정한다.</summary>
        void BeginCarried(GameObject carrier);

        /// <summary>업힌 동안 매 프레임 — 골반을 운반자가 준 자리·방향에 붙인다.</summary>
        /// <param name="anchor">업힌 사람의 골반이 놓일 월드 좌표(운반자가 계산한다).</param>
        /// <param name="worldRotation">업힌 사람의 몸이 향할 월드 회전.</param>
        void MoveCarried(Vector3 anchor, Quaternion worldRotation);

        /// <summary>업기 입력(누름)으로 내려놓을 때. 던지지 않고 발이 땅에 닿는 자리에 살짝 내려놓는다.</summary>
        void DropCarried(Vector3 anchor, Quaternion worldRotation);

        /// <summary>업고 있는 중 좌클릭. 등 뒤로 집어던진다.</summary>
        void ThrowCarried(Vector3 anchor, Quaternion worldRotation, Vector3 impulse);
    }
}
