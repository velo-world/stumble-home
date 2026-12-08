using System.Collections.Generic;
using UnityEngine;

namespace Velo.StumbleHome.Core
{
    /// <summary>
    /// 꺾이는 코스의 누적 경로. 구간을 순서대로 이어 붙여 전체 길이를 알고,
    /// 플레이어가 코스 위 어디쯤인지(누적 거리)를 계산한다.
    /// HUD의 남은 거리와 코스 검증에 쓴다.
    /// </summary>
    public sealed class CoursePath
    {
        private readonly List<CourseSegment> _segments = new List<CourseSegment>();
        private readonly List<float> _startDistances = new List<float>();

        public int Count => _segments.Count;
        public float TotalLength { get; private set; }

        public CourseSegment this[int index] => _segments[index];

        /// <summary>index번 구간이 시작하는 누적 거리(m).</summary>
        public float StartDistanceOf(int index)
        {
            return index >= 0 && index < _startDistances.Count ? _startDistances[index] : 0f;
        }

        /// <summary>경로 끝에 구간을 이어 붙인다.</summary>
        public void Add(CourseSegment segment)
        {
            _startDistances.Add(TotalLength);
            _segments.Add(segment);
            TotalLength += segment.Length;
        }

        public void Clear()
        {
            _segments.Clear();
            _startDistances.Clear();
            TotalLength = 0f;
        }

        /// <summary>누적 거리 distance 지점의 구간과 그 구간 안에서의 위치를 돌려준다.</summary>
        public bool TryLocate(float distance, out CourseSegment segment, out float localDistance)
        {
            segment = default;
            localDistance = 0f;
            if (_segments.Count == 0) return false;

            float clamped = Mathf.Clamp(distance, 0f, TotalLength);
            for (int i = _segments.Count - 1; i >= 0; i--)
            {
                float start = _startDistances[i];
                if (clamped < start && i > 0) continue;

                segment = _segments[i];
                localDistance = Mathf.Clamp(clamped - start, 0f, segment.Length);
                return true;
            }

            return false;
        }

        /// <summary>누적 거리 distance 지점의 월드 좌표.</summary>
        public Vector3 PointAt(float distance)
        {
            if (!TryLocate(distance, out CourseSegment segment, out float local)) return Vector3.zero;
            return segment.PointAt(local);
        }

        /// <summary>월드 좌표가 코스 위 어디쯤인지 누적 거리로 돌려준다.</summary>
        public float DistanceAt(Vector3 world)
        {
            if (_segments.Count == 0) return 0f;

            float bestProgress = 0f;
            float bestLateral = float.MaxValue;

            for (int i = 0; i < _segments.Count; i++)
            {
                CourseSegment segment = _segments[i];
                float local = segment.ProjectDistance(world);
                Vector3 onPath = segment.PointAt(local);
                Vector3 offset = new Vector3(world.x - onPath.x, 0f, world.z - onPath.z);
                float lateral = offset.sqrMagnitude;

                if (lateral < bestLateral)
                {
                    bestLateral = lateral;
                    bestProgress = _startDistances[i] + local;
                }
            }

            return bestProgress;
        }

        /// <summary>월드 좌표에서 코스 끝(현관문)까지 남은 거리(m).</summary>
        public float RemainingFrom(Vector3 world)
        {
            return Mathf.Max(0f, TotalLength - DistanceAt(world));
        }
    }
}
