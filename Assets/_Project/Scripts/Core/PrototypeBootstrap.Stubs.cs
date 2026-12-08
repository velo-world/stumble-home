using System.Collections.Generic;
using UnityEngine;

namespace Velo.StumbleHome.Core
{
    /// <summary>교차로 뻗은 길(Stub): 입구 폭 · 바닥 단차 · 3.8m 벽 · 차단 앵커(StubBlocker_*).</summary>
    public sealed partial class PrototypeBootstrap
    {
        /// <summary>StubRoads 표를 실제 좌표로 바꿔 둔다. 벽 개구부·바닥·차단 앵커가 모두 이 값을 쓴다.</summary>
        private void BuildStubLayouts()
        {
            _stubLayouts.Clear();

            for (int i = 0; i < StubRoads.Length; i++)
            {
                StubSpec spec = StubRoads[i];
                if (spec.Corner < 0 || spec.Corner >= _legs.Length - 1) continue;

                CourseSegment incoming = _legs[spec.Corner];
                CourseSegment outgoing = _legs[spec.Corner + 1];
                float turn = incoming.Forward.x * outgoing.Forward.z - incoming.Forward.z * outgoing.Forward.x;
                int side = turn > 0f ? 1 : -1;      // 왼쪽으로 꺾으면 오른쪽, 오른쪽으로 꺾으면 왼쪽이 바깥쪽

                LegCorners(spec.Corner + 1, out float startLeft, out float startRight, out float endLeft, out float endRight);
                float miter = side < 0 ? startLeft : startRight;
                float mouthStart = miter + StubCornerPier;

                _stubLayouts.Add(new StubLayout
                {
                    Spec = spec,
                    Leg = spec.Corner + 1,
                    Side = side,
                    MouthStart = mouthStart,
                    Width = outgoing.Width,
                    Length = spec.Length,
                    Outward = outgoing.Right * side,
                    BlockerName = $"StubBlocker_{i + 1:00}_{spec.Name}"
                });
            }
        }

        /// <summary>이 구간·이 쪽에 뻗은 길 입구가 있으면 그 구간(진행 거리)을 돌려준다.</summary>
        private bool TryGetStubOpening(int leg, int side, out float mouthStart, out float mouthEnd)
        {
            for (int i = 0; i < _stubLayouts.Count; i++)
            {
                StubLayout stub = _stubLayouts[i];
                if (stub.Leg != leg || stub.Side != side) continue;

                mouthStart = stub.MouthStart;
                mouthEnd = stub.MouthEnd;
                return true;
            }

            mouthStart = 0f;
            mouthEnd = 0f;
            return false;
        }

        private void BuildStubRoads()
        {
            if (_stubLayouts.Count == 0) return;

            GameObject root = new GameObject("StubRoads");
            root.transform.SetParent(_world, false);

            for (int i = 0; i < _stubLayouts.Count; i++)
            {
                StubLayout stub = _stubLayouts[i];
                BuildStubFloor(i, stub, root.transform);
                BuildStubWalls(stub, root.transform);
                BuildStubBlocker(stub, root.transform);
            }
        }

        /// <summary>
        /// 가지 바닥. 본선 바닥과 같은 높이·두께로 이어 붙이고, 입구 선을 그대로 쓴다.
        /// 가지 길이 방향으로는 평평하고(입구 폭 방향으로만 본선 경사를 따라간다) 단차가 없다.
        /// </summary>
        private void BuildStubFloor(int index, StubLayout stub, Transform parent)
        {
            CourseSegment outgoing = _legs[stub.Leg];
            float half = stub.Width * 0.5f;

            Vector3 a = HeldPoint(outgoing, stub.MouthStart, stub.Side * half);
            Vector3 b = HeldPoint(outgoing, stub.MouthEnd, stub.Side * half);
            a.y = FloorEdgeHeight(stub.Leg, stub.Side, stub.MouthStart);
            b.y = FloorEdgeHeight(stub.Leg, stub.Side, stub.MouthEnd);

            Vector3 c = b + stub.Outward * stub.Length;
            Vector3 d = a + stub.Outward * stub.Length;
            c.y = b.y;
            d.y = a.y;

            BuildFloorPrism($"StubFloor_{index + 1:00}_{stub.Spec.Name}", parent, a, b, c, d);
        }

        /// <summary>
        /// 구간 바닥 그 쪽 변의 높이. 바닥 판은 두 모서리를 잇는 직선면이므로,
        /// 입구 선이 본선 바닥과 단차 없이 만나도록 같은 규칙(마이터 평균 → 직선 보간)을 쓴다.
        /// </summary>
        private float FloorEdgeHeight(int index, int side, float distance)
        {
            LegCorners(index, out float startLeft, out float startRight, out float endLeft, out float endRight);
            float dStart = side < 0 ? startLeft : startRight;
            float dEnd = side < 0 ? endLeft : endRight;
            float hStart = CornerHeight(index, side, false, dStart);
            float hEnd = CornerHeight(index, side, true, dEnd);

            if (Mathf.Abs(dEnd - dStart) < 1e-4f) return hStart;
            return Mathf.Lerp(hStart, hEnd, (distance - dStart) / (dEnd - dStart));
        }

        private static void BuildFloorPrism(string name, Transform parent, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3 drop = Vector3.down * FloorThickness;
            Vector3 ad = a + drop;
            Vector3 bd = b + drop;
            Vector3 cd = c + drop;
            Vector3 dd = d + drop;

            List<Vector3> vertices = new List<Vector3>(24);
            List<int> triangles = new List<int>(30);

            AddQuad(vertices, triangles, a, d, c, b);       // 윗면
            AddQuad(vertices, triangles, ad, bd, cd, dd);   // 아랫면
            AddQuad(vertices, triangles, a, b, bd, ad);     // 입구 단면
            AddQuad(vertices, triangles, c, d, dd, cd);     // 끝 단면
            AddQuad(vertices, triangles, b, c, cd, bd);     // 오른쪽 변
            AddQuad(vertices, triangles, d, a, ad, dd);     // 왼쪽 변

            Mesh mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            SpawnMesh(name, parent, mesh, FloorColor);
        }

        /// <summary>
        /// 가지의 양옆 벽과 끝 막음 벽. 본선과 같은 3.8m 높이의 단일 벽이고,
        /// 입구 쪽은 비워 두어 교차로에서 안이 그대로 보인다.
        /// </summary>
        private void BuildStubWalls(StubLayout stub, Transform parent)
        {
            CourseSegment outgoing = _legs[stub.Leg];
            float half = stub.Width * 0.5f;

            Vector3 a = HeldPoint(outgoing, stub.MouthStart, stub.Side * half);
            Vector3 b = HeldPoint(outgoing, stub.MouthEnd, stub.Side * half);
            a.y = FloorEdgeHeight(stub.Leg, stub.Side, stub.MouthStart);
            b.y = FloorEdgeHeight(stub.Leg, stub.Side, stub.MouthEnd);
            float rise = stub.Width > 0.01f ? (b.y - a.y) / stub.Width : 0f;

            // 입구 쪽 벽 — 교차로 모퉁이 벽에서 이어진다. 끝에서는 막음 벽과 두께만큼 겹쳐 실틈을 막는다.
            BuildWallRun(new WallLine
            {
                Origin = a,
                Direction = stub.Outward,
                Normal = -outgoing.Forward,
                Rise = 0f,
                D0 = 0f,
                D1 = stub.Length + WallThickness
            });

            // 안쪽 벽
            BuildWallRun(new WallLine
            {
                Origin = b,
                Direction = stub.Outward,
                Normal = outgoing.Forward,
                Rise = 0f,
                D0 = 0f,
                D1 = stub.Length + WallThickness
            });

            // 끝 막음 벽
            BuildWallRun(new WallLine
            {
                Origin = a + stub.Outward * stub.Length,
                Direction = outgoing.Forward,
                Normal = stub.Outward,
                Rise = rise,
                D0 = -WallSeam,
                D1 = stub.Width + WallSeam
            });
        }

        /// <summary>
        /// 입구 안쪽 4~5m에 두는 교체용 차단 앵커. 빈 오브젝트(StubBlocker_...)에
        /// 높이 3.8m BoxCollider를 달아 플레이어가 빠져나가지 못하게 하고,
        /// 보이는 것은 낮은 임시 바리케이드 블록 하나뿐이다.
        /// 나중에 공사 펜스·트럭·포차·환각 연출은 이 앵커의 자식만 갈아끼우면 된다.
        /// </summary>
        private void BuildStubBlocker(StubLayout stub, Transform parent)
        {
            CourseSegment outgoing = _legs[stub.Leg];
            float half = stub.Width * 0.5f;

            Vector3 mouth = HeldPoint(outgoing, stub.MouthStart, stub.Side * half);
            mouth.y = FloorEdgeHeight(stub.Leg, stub.Side, stub.MouthStart + stub.Width * 0.5f);
            Vector3 center = mouth + outgoing.Forward * (stub.Width * 0.5f) + stub.Outward * stub.Spec.BlockerDistance;

            GameObject anchor = new GameObject(stub.BlockerName);
            anchor.transform.SetParent(parent, false);
            anchor.transform.position = center;
            anchor.transform.rotation = Quaternion.Euler(0f, Mathf.Atan2(stub.Outward.x, stub.Outward.z) * Mathf.Rad2Deg, 0f);

            BoxCollider block = anchor.AddComponent<BoxCollider>();
            block.size = new Vector3(stub.Width - StubBlockerInset * 2f, StubBlockerHeight, StubBarrierDepth);
            block.center = new Vector3(0f, StubBlockerHeight * 0.5f, 0f);

            SpawnBlockerChild("Barrier", anchor.transform,
                new Vector3(0f, 0.06f + StubBarrierHeight * 0.5f, 0f),
                new Vector3(stub.Width - 0.9f, StubBarrierHeight, StubBarrierDepth), StubBarrierColor);

            SpawnBlockerChild("BarrierBand", anchor.transform,
                new Vector3(0f, 0.06f + StubBarrierHeight * 0.62f, 0f),
                new Vector3(stub.Width - 0.9f, 0.18f, StubBarrierDepth + 0.06f), StubBarrierBandColor);
        }

        private static GameObject SpawnBlockerChild(string name, Transform parent, Vector3 localPosition, Vector3 scale, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = scale;

            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                string hex = ColorUtility.ToHtmlStringRGB(color);
                renderer.sharedMaterial = PrototypeMaterials.Get($"world_{hex}", color);
            }

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                UnityEngine.Object.Destroy(collider);
            }

            return go;
        }

        /// <summary>구간 진행 거리가 0 밖으로 나가도(마이터 점) 그 자리를 그대로 쓰는 지면 좌표.</summary>
        private static Vector3 HeldPoint(CourseSegment segment, float distance, float lateral)
        {
            Vector3 point = segment.Origin + segment.Forward * distance + segment.Right * lateral;
            point.y = segment.HeightAt(distance);
            return point;
        }
    }
}
