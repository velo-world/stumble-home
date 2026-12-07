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
}
