using UnityEngine;

namespace Velo.StumbleHome.Core
{
    /// <summary>
    /// 코스 한 구간. 시작점·진행 방향·길이·폭·지면 높이 변화만으로 정의한다.
    /// 바닥, 건물, 가로등, 전봇대, 체크포인트, 횡단보도, 오토바이, 경찰이
    /// 모두 이 좌표계(Origin + Forward * 거리 + Right * 옆)를 기준으로 배치된다.
    /// 구간은 수직·수평뿐 아니라 45도 대각선도 될 수 있다.
    /// </summary>
    public struct CourseSegment
    {
        /// <summary>구간 시작점. y는 시작 지면 높이.</summary>
        public Vector3 Origin;

        /// <summary>진행 방향(수평 단위 벡터).</summary>
        public Vector3 Forward;

        /// <summary>구간 길이(m).</summary>
        public float Length;

        /// <summary>걸어 다니는 폭(m). 건물은 이 폭 바깥에 세운다.</summary>
        public float Width;

        /// <summary>구간 끝의 지면 높이. 오르막은 시작보다 크다.</summary>
        public float EndGroundY;

        public CourseSegment(Vector3 origin, Vector3 forward, float length, float width, float endGroundY)
        {
            Vector3 flatForward = new Vector3(forward.x, 0f, forward.z);
            if (flatForward.sqrMagnitude < 0.0001f) flatForward = Vector3.forward;

            Origin = new Vector3(origin.x, origin.y, origin.z);
            Forward = flatForward.normalized;
            Length = Mathf.Max(0.1f, length);
            Width = Mathf.Max(0.5f, width);
            EndGroundY = endGroundY;
        }

        /// <summary>진행 방향 기준 오른쪽(수평 단위 벡터).</summary>
        public Vector3 Right => Vector3.Cross(Vector3.up, Forward);

        /// <summary>구간이 향한 방향의 Y 회전(도).</summary>
        public float Yaw => Mathf.Atan2(Forward.x, Forward.z) * Mathf.Rad2Deg;

        public Quaternion Rotation => Quaternion.Euler(0f, Yaw, 0f);

        /// <summary>시작 지면에서 끝 지면까지의 높이 차.</summary>
        public float Rise => EndGroundY - Origin.y;

        /// <summary>구간 시작점의 지면(높이 포함).</summary>
        public Vector3 StartPoint => new Vector3(Origin.x, Origin.y, Origin.z);

        /// <summary>구간 끝점의 지면(높이 포함).</summary>
        public Vector3 EndPoint => PointAt(Length);

        /// <summary>시작으로부터 distance(m) 지점의 지면 좌표.</summary>
        public Vector3 PointAt(float distance)
        {
            float clamped = Mathf.Clamp(distance, 0f, Length);
            Vector3 flat = Origin + Forward * clamped;
            flat.y = HeightAt(clamped);
            return flat;
        }

        /// <summary>시작으로부터 distance(m) 지점의 지면 높이.</summary>
        public float HeightAt(float distance)
        {
            float t = Length <= 0.0001f ? 0f : Mathf.Clamp01(distance / Length);
            return Mathf.Lerp(Origin.y, EndGroundY, t);
        }

        /// <summary>distance 지점에서 옆으로 lateral(m) 떨어진 지면 좌표.</summary>
        public Vector3 SidePoint(float distance, float lateral)
        {
            return PointAt(distance) + Right * lateral;
        }

        /// <summary>월드 좌표를 이 구간의 진행 거리로 투영한다(0~Length).</summary>
        public float ProjectDistance(Vector3 world)
        {
            Vector3 flat = new Vector3(world.x - Origin.x, 0f, world.z - Origin.z);
            return Mathf.Clamp(Vector3.Dot(flat, Forward), 0f, Length);
        }

        /// <summary>월드 좌표를 진행 축에 투영한 거리. 구간 밖은 음수나 Length보다 큰 값이 나온다.</summary>
        public float SignedDistance(Vector3 world)
        {
            Vector3 flat = new Vector3(world.x - Origin.x, 0f, world.z - Origin.z);
            return Vector3.Dot(flat, Forward);
        }

        /// <summary>월드 좌표가 이 구간의 사각형 안(경계 포함)에 있는지. expand는 사방 여유(m).</summary>
        public bool Contains(Vector3 world, float expand = 0f)
        {
            float along = SignedDistance(world);
            if (along < -expand || along > Length + expand) return false;
            return Mathf.Abs(LateralOffset(world)) <= Width * 0.5f + expand;
        }

        /// <summary>월드 좌표의 진행 축 기준 옆 방향 오프셋(m). 오른쪽이 양수.</summary>
        public float LateralOffset(Vector3 world)
        {
            Vector3 flat = new Vector3(world.x - Origin.x, 0f, world.z - Origin.z);
            return Vector3.Dot(flat, Right);
        }

        /// <summary>이 구간에 붙은 회전·경사를 그대로 쓰는 오브젝트 배치용 회전.</summary>
        public Quaternion SlopeRotation
        {
            get
            {
                float slope = Mathf.Atan2(Rise, Length) * Mathf.Rad2Deg;
                return Quaternion.Euler(-slope, Yaw, 0f);
            }
        }
    }
}
