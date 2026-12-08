using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Velo.StumbleHome.Core
{
    /// <summary>코스 골조: 환경 조명, 14구간 바닥(마이터 사변형), 골목 벽(마이터), 코너 슬래브.</summary>
    public sealed partial class PrototypeBootstrap
    {
        private static void ConfigureEnvironment()
        {
            // 지형·경사 확인용 블록아웃 단계라 낮처럼 밝고 선명하게 비춘다(나중에 밤거리 조명으로 전환).
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.68f, 0.72f, 0.78f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0012f;
            RenderSettings.fogColor = new Color(0.72f, 0.80f, 0.90f);
            RenderSettings.skybox = null;

            Light directional = null;
            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional)
                {
                    directional = lights[i];
                    break;
                }
            }

            if (directional == null)
            {
                GameObject lightObject = new GameObject("Moonlight");
                directional = lightObject.AddComponent<Light>();
                directional.type = LightType.Directional;
            }

            directional.color = new Color(1.0f, 0.96f, 0.88f);
            directional.intensity = 1.4f;
            directional.shadows = LightShadows.Soft;
            directional.transform.rotation = Quaternion.Euler(46f, -32f, 0f);
        }

        private void BuildCourse()
        {
            _path = new CoursePath();
            _corridorList.Clear();

            // 1. 출발(강남역 먹자골목) → 북북서 39m — 테헤란로1길 입구, 가벼운 출발(+5.1%)
            _l1 = AddRoute(new Vector3(0f, 0f, 0f), new Vector3(-0.43f, 0f, 0.90f), 39.3f, 7.5f, 2.0f);

            // 2. 동쪽 75m — 강남대로100길, 앞으로 확 치고 올라가는 급오르막(+20.1%)
            _l2 = AddRoute(_l1.EndPoint, new Vector3(1f, 0f, 0.01f), 74.8f, 7.5f, 17.0f);

            // 3. 북동 83m — 언덕 진입, 뚜렷한 오르막(+15.0%)
            _l3 = AddRoute(_l2.EndPoint, new Vector3(0.55f, 0f, 0.83f), 83.2f, 7.5f, 29.5f);

            // 4. 북동 26m — 봉은사로18길 스위치백 위, 오르막(+13.3%)
            _l4 = AddRoute(_l3.EndPoint, new Vector3(0.71f, 0f, 0.71f), 26.3f, 8f, 33.0f);

            // 5. 남동 26m — 스위치백, 높이를 그대로 두고 방향만 꺾는 평지
            _l5 = AddRoute(_l4.EndPoint, new Vector3(0.85f, 0f, -0.52f), 26.2f, 8f, 33.0f);

            // 6. 동북동 89m — 봉은사로6길, 숨 고르는 완만한 쉼터 구간(+5.1%)
            _l6 = AddRoute(_l5.EndPoint, new Vector3(0.93f, 0f, 0.37f), 88.7f, 8f, 37.5f);

            // 7. 북동 76m — 언덕 중턱, 다시 오르막(+10.6%)
            _l7 = AddRoute(_l6.EndPoint, new Vector3(0.57f, 0f, 0.82f), 75.8f, 8f, 45.5f);

            // 8. 북동 29m — 정상(가장 높은 골목, 48.0m), 완만히 오른 뒤 교차로(+8.7%)
            _l8 = AddRoute(_l7.EndPoint, new Vector3(0.71f, 0f, 0.71f), 28.6f, 8f, 48.0f);

            // 9. 남동 65m — 강남대로110길, 내리막 시작(-9.2%)
            _l9 = AddRoute(_l8.EndPoint, new Vector3(0.84f, 0f, -0.54f), 65.1f, 8f, 42.0f);

            // 10. 동쪽 117m — 동쪽 횡단, 뚜렷한 내리막(-13.7%)
            _l10 = AddRoute(_l9.EndPoint, new Vector3(0.99f, 0f, 0.15f), 117.1f, 7.5f, 26.0f);

            // 11. 남남동 102m — 봉은사로24길 남하, 앞 건물이 아래로 내려다보이는 급내리막(-20.1%)
            _l11 = AddRoute(_l10.EndPoint, new Vector3(0.39f, 0f, -0.92f), 102.1f, 7.5f, 5.5f);

            // 12. 동쪽 40m — 테헤란로19길 빌라촌 진입, 평지
            _l12 = AddRoute(_l11.EndPoint, new Vector3(1f, 0f, 0.01f), 39.9f, 6.5f, 5.5f);

            // 13. 남동 14m — 빌라 골목 한 번 꺾임, 살짝 오름(+6.9%)
            _l13 = AddRoute(_l12.EndPoint, new Vector3(0.49f, 0f, -0.87f), 14.4f, 6f, 6.5f);

            // 14. 동쪽 36m — 도착 골목, 현관문 4개, 빌라 입구로 살짝 오름(9.0m, +7.0%)
            _l14 = AddRoute(_l13.EndPoint, new Vector3(1f, 0f, 0f), 35.5f, 6f, 9.0f);

            _legs = _corridorList.ToArray();

            if (Mathf.Abs(_path.TotalLength - CourseLength) > 0.5f)
            {
                Debug.LogWarning($"[STUMBLE HOME] 코스 길이가 {_path.TotalLength:0.0}m로 설계값 {CourseLength:0}m와 다릅니다.", this);
            }
        }

        private CourseSegment AddRoute(Vector3 origin, Vector3 forward, float length, float width, float endGroundY)
        {
            CourseSegment segment = new CourseSegment(origin, forward, length, width, endGroundY);
            _corridorList.Add(segment);
            _path.Add(segment);
            return segment;
        }

        private void BuildWorld()
        {
            GameObject root = new GameObject("PrototypeWorld");
            _world = root.transform;

            CreateGround();
            BuildCornerSlabs();
            BuildStubLayouts();
            BuildAlleyWalls();
            BuildStubRoads();
            BuildHomeEntrance();

            _gates = CreateCheckpoints();
        }

        private void CreateGround()
        {
            _groundIndex = 0;
            for (int i = 0; i < _legs.Length; i++)
            {
                BuildAlleyFloor(i);
            }
        }

        /// <summary>
        /// 구간 바닥을 꺾임 마이터 모양 그대로(사각형이 아닌 사변형) 깐다.
        /// 이웃 구간과 마이터 선을 공유하므로 바닥 틈·단차 없이 한 면으로 이어진다.
        /// </summary>
        private void BuildAlleyFloor(int index)
        {
            Vector3 a = LegCornerPoint(index, -1, false);
            Vector3 b = LegCornerPoint(index, 1, false);
            Vector3 c = LegCornerPoint(index, 1, true);
            Vector3 d = LegCornerPoint(index, -1, true);

            Vector3 drop = Vector3.down * FloorThickness;
            Vector3 ad = a + drop;
            Vector3 bd = b + drop;
            Vector3 cd = c + drop;
            Vector3 dd = d + drop;

            List<Vector3> vertices = new List<Vector3>(24);
            List<int> triangles = new List<int>(30);

            // 면마다 꼭짓점을 따로 둬서 모서리가 둥글게 섞이지 않고 각지게 보이게 한다.
            AddQuad(vertices, triangles, a, d, c, b);       // 윗면
            AddQuad(vertices, triangles, ad, bd, cd, dd);   // 아랫면
            AddQuad(vertices, triangles, a, b, bd, ad);     // 시작 단면
            AddQuad(vertices, triangles, c, d, dd, cd);     // 끝 단면
            AddQuad(vertices, triangles, b, c, cd, bd);     // 오른쪽 변
            AddQuad(vertices, triangles, d, a, ad, dd);     // 왼쪽 변

            Mesh mesh = new Mesh { name = $"AlleyFloor_{index}" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            SpawnMesh($"Ground_{_groundIndex}", _world, mesh, FloorColor);
            _groundIndex++;
        }

        /// <summary>사각 면 하나를 앞면에서 봤을 때 시계 방향 순서로 더한다.</summary>
        private static void AddQuad(List<Vector3> vertices, List<int> triangles,
            Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3)
        {
            int start = vertices.Count;
            vertices.Add(v0);
            vertices.Add(v1);
            vertices.Add(v2);
            vertices.Add(v3);
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
            triangles.Add(start);
            triangles.Add(start + 2);
            triangles.Add(start + 3);
        }

        /// <summary>
        /// 구간 모서리(시작·끝 × 좌·우)의 월드 좌표. 꺾임에서 이웃 구간과 만나는 모서리는
        /// 두 구간 지면 높이의 평균을 써서 이웃 바닥과 정확히 같은 높이로 맞물린다.
        /// </summary>
        private Vector3 LegCornerPoint(int index, int side, bool atEnd)
        {
            CourseSegment segment = _legs[index];
            LegCorners(index, out float startLeft, out float startRight, out float endLeft, out float endRight);

            float distance = atEnd
                ? (side < 0 ? endLeft : endRight)
                : (side < 0 ? startLeft : startRight);

            Vector3 point = segment.Origin + segment.Forward * distance + segment.Right * (side * segment.Width * 0.5f);
            point.y = CornerHeight(index, side, atEnd, distance);
            return point;
        }

        /// <summary>모서리 지면 높이. 이웃 구간과 마이터로 만나는 모서리는 두 높이의 평균.</summary>
        private float CornerHeight(int index, int side, bool atEnd, float distance)
        {
            CourseSegment segment = _legs[index];
            float own = segment.HeightAt(Mathf.Clamp(distance, 0f, segment.Length));

            int neighbour = atEnd ? index + 1 : index - 1;
            if (neighbour < 0 || neighbour >= _legs.Length) return own;

            float ownDistance;
            float neighbourDistance;
            bool found;
            if (atEnd)
            {
                found = TryMiterSide(index, neighbour, side, out ownDistance, out neighbourDistance);
            }
            else
            {
                found = TryMiterSide(neighbour, index, side, out neighbourDistance, out ownDistance);
            }

            if (!found) return own;

            CourseSegment other = _legs[neighbour];
            float otherHeight = other.HeightAt(Mathf.Clamp(neighbourDistance, 0f, other.Length));
            return (own + otherHeight) * 0.5f;
        }

        /// <summary>
        /// 구간 양옆에 같은 높이의 단색 벽을 세운다. 꺾이는 지점에서는 앞뒤 구간의 같은 쪽
        /// 벽선이 만나는 점까지 벽을 늘리거나 줄여서, 두 벽이 정확히 한 점에서 만난다.
        /// 그래서 벽이 두 겹으로 겹치거나 안쪽으로 튀어나오는 곳이 없다.
        /// 코스 시작과 끝만 단면 벽으로 막는다.
        /// </summary>
        private void BuildAlleyWalls()
        {
            _wallIndex = 0;

            for (int i = 0; i < _legs.Length; i++)
            {
                CourseSegment segment = _legs[i];

                LegCorners(i, out float startLeft, out float startRight, out float endLeft, out float endRight);

                for (int side = -1; side <= 1; side += 2)
                {
                    float d0 = side < 0 ? startLeft : startRight;
                    float d1 = side < 0 ? endLeft : endRight;

                    if (i < _legs.Length - 1 && d1 > segment.Length) d1 += WallThickness * 0.5f;

                    if (TryGetStubOpening(i, side, out float mouthStart, out float mouthEnd))
                    {
                        // 꺾임 모퉁이 기둥은 그대로 두고, 입구 구간만 비운 뒤 뒤쪽 벽을 이어 세운다.
                        // 두 벽 끝이 모퉁이 기둥·입구 벽과 두께만큼 겹쳐 벽 사이에 실틈이 생기지 않는다.
                        if (i > 0 && d0 < 0f) d0 -= WallThickness * 0.5f;
                        BuildSideWall(i, side, d0, mouthStart);
                        BuildSideWall(i, side, mouthEnd, d1);
                    }
                    else
                    {
                        // 바깥으로 벌어지는 꺾임은 벽을 조금 겹쳐 세워 실틈을 막는다.
                        if (i > 0 && d0 < 0f) d0 -= WallThickness * 0.5f;
                        BuildSideWall(i, side, d0, d1);
                    }
                }
            }

            BuildCourseCaps();
        }

        /// <summary>구간 한 쪽 벽을 진행 거리 [d0, d1] 구간에 세운다.</summary>
        private void BuildSideWall(int index, int side, float d0, float d1)
        {
            if (d1 - d0 < 0.05f) return;

            CourseSegment segment = _legs[index];
            float slope = segment.Length > 0.01f ? segment.Rise / segment.Length : 0f;

            BuildWallRun(new WallLine
            {
                Origin = segment.SidePoint(0f, side * segment.Width * 0.5f),
                Direction = segment.Forward,
                Normal = segment.Right * side,
                Rise = slope,
                D0 = d0,
                D1 = d1
            });
        }

        /// <summary>코스 시작·끝 단면. 폭보다 두께만큼 넓게 세워 모퉁이 실틈까지 덮는다.</summary>
        private void BuildCourseCaps()
        {
            CourseSegment first = _legs[0];
            float firstHalf = first.Width * 0.5f;
            BuildWallRun(new WallLine
            {
                Origin = first.SidePoint(0f, -firstHalf - WallThickness),
                Direction = first.Right,
                Normal = -first.Forward,
                Rise = 0f,
                D0 = 0f,
                D1 = first.Width + WallThickness * 2f
            });

            CourseSegment last = _legs[_legs.Length - 1];
            float lastHalf = last.Width * 0.5f;
            BuildWallRun(new WallLine
            {
                Origin = last.SidePoint(last.Length, -lastHalf - WallThickness),
                Direction = last.Right,
                Normal = last.Forward,
                Rise = 0f,
                D0 = 0f,
                D1 = last.Width + WallThickness * 2f
            });
        }

        private void BuildWallRun(WallLine line)
        {
            float length = line.D1 - line.D0;
            if (length < 0.05f) return;

            Vector3 a = line.PointAt(line.D0);
            Vector3 b = line.PointAt(line.D1);
            float rise = b.y - a.y;
            float pitch = -Mathf.Atan2(rise, length) * Mathf.Rad2Deg;
            Quaternion rotation = Quaternion.Euler(pitch, line.Yaw, 0f);
            Vector3 up = rotation * Vector3.up;
            float slopeLength = Mathf.Sqrt(length * length + rise * rise);
            float total = WallHeight + WallSkirt;
            Vector3 center = (a + b) * 0.5f + up * (total * 0.5f - WallSkirt) + line.Normal * (WallThickness * 0.5f);

            GameObject wall = Spawn($"Wall_{_wallIndex}", PrimitiveType.Cube, _world, center,
                new Vector3(WallThickness, total, slopeLength + WallSeam), WallColor);
            wall.transform.rotation = rotation;
            _wallIndex++;
        }

        /// <summary>
        /// 구간 양옆 벽선과 앞뒤 구간 벽선이 만나는 지점(마이터)을 구간 진행 거리로 돌려준다.
        /// 마이터를 못 구하면(거의 나란한 곧은 길) 구간 끝단을 그대로 쓴다.
        /// </summary>
        private void LegCorners(int index, out float startLeft, out float startRight, out float endLeft, out float endRight)
        {
            CourseSegment segment = _legs[index];
            startLeft = 0f;
            startRight = 0f;
            endLeft = segment.Length;
            endRight = segment.Length;

            if (index > 0)
            {
                if (TryMiterSide(index - 1, index, -1, out float previousEnd, out float startPoint))
                {
                    startLeft = startPoint;
                }

                if (TryMiterSide(index - 1, index, 1, out previousEnd, out startPoint))
                {
                    startRight = startPoint;
                }
            }

            if (index < _legs.Length - 1)
            {
                if (TryMiterSide(index, index + 1, -1, out float endPoint, out float nextStart))
                {
                    endLeft = endPoint;
                }

                if (TryMiterSide(index, index + 1, 1, out endPoint, out nextStart))
                {
                    endRight = endPoint;
                }
            }
        }

        /// <summary>
        /// a구간과 b구간의 같은 쪽(side) 벽선이 만나는 점을 각 구간의 진행 거리로 푼다.
        /// 두 벽선이 거의 나란하거나(곧은 길) 교점이 너무 멀면 실패로 본다.
        /// </summary>
        private bool TryMiterSide(int a, int b, int side, out float distanceOnA, out float distanceOnB)
        {
            distanceOnA = _legs[a].Length;
            distanceOnB = 0f;

            CourseSegment sa = _legs[a];
            CourseSegment sb = _legs[b];
            Vector3 originA = sa.SidePoint(0f, side * sa.Width * 0.5f);
            Vector3 originB = sb.SidePoint(0f, side * sb.Width * 0.5f);

            float denominator = sa.Forward.x * sb.Forward.z - sa.Forward.z * sb.Forward.x;
            if (Mathf.Abs(denominator) < 1e-5f) return false;

            float wx = originB.x - originA.x;
            float wz = originB.z - originA.z;
            distanceOnA = (wx * sb.Forward.z - wz * sb.Forward.x) / denominator;
            distanceOnB = (wx * sa.Forward.z - wz * sa.Forward.x) / denominator;

            if (Mathf.Abs(distanceOnA - sa.Length) > MaxWallMiter) return false;
            if (Mathf.Abs(distanceOnB) > MaxWallMiter) return false;
            return true;
        }

        /// <summary>
        /// 구간이 끝나는 모든 지점에 정사각 코너 바닥을 깐다. 꺾임 바닥 아래를 받쳐
        /// 경사가 섞인 모퉁이에서도 발밑이 비지 않게 하는 보험용 판이다.
        /// </summary>
        private void BuildCornerSlabs()
        {
            List<Vector3> points = new List<Vector3>();
            List<float> widths = new List<float>();

            for (int i = 0; i < _legs.Length; i++)
            {
                CourseSegment segment = _legs[i];
                AddCornerSlab(points, widths, segment.StartPoint, segment.Width);
                AddCornerSlab(points, widths, segment.EndPoint, segment.Width);
            }

            for (int i = 0; i < points.Count; i++)
            {
                float side = widths[i] + CornerSlabMargin;
                float top = SlabGround(points[i], side) - 0.02f;
                Vector3 center = new Vector3(points[i].x, top - CornerSlabThickness * 0.5f, points[i].z);
                Spawn($"CornerSlab_{_slabIndex}", PrimitiveType.Cube, _world, center,
                    new Vector3(side, CornerSlabThickness, side), FloorColor);
                _slabIndex++;
            }
        }

        /// <summary>슬래브 발자국 아래 보행 영역의 가장 낮은 지면. 오르막 코너에서 슬래브가 길을 막지 않게 한다.</summary>
        private float SlabGround(Vector3 point, float side)
        {
            float lowest = point.y;
            bool found = false;
            float half = side * 0.5f;

            for (int i = 0; i < _legs.Length; i++)
            {
                CourseSegment segment = _legs[i];
                for (int cx = -1; cx <= 1; cx++)
                {
                    for (int cz = -1; cz <= 1; cz++)
                    {
                        Vector3 sample = new Vector3(point.x + cx * half, 0f, point.z + cz * half);
                        if (!segment.Contains(sample)) continue;

                        float height = segment.HeightAt(segment.ProjectDistance(sample));
                        lowest = found ? Mathf.Min(lowest, height) : height;
                        found = true;
                    }
                }
            }

            return found ? lowest : point.y;
        }

        private static void AddCornerSlab(List<Vector3> points, List<float> widths, Vector3 point, float width)
        {
            for (int i = 0; i < points.Count; i++)
            {
                if ((points[i] - point).sqrMagnitude < 0.25f)
                {
                    widths[i] = Mathf.Max(widths[i], width);
                    return;
                }
            }

            points.Add(point);
            widths.Add(width);
        }
    }
}
