using UnityEngine;
using Velo.StumbleHome.Obstacles;

namespace Velo.StumbleHome.Core
{
    /// <summary>도착 골목의 현관문 4개(가짜 3 + 진짜 1)와 체크포인트 게이트.</summary>
    public sealed partial class PrototypeBootstrap
    {
        private void BuildHomeEntrance()
        {
            // 테헤란로19길 끝: 똑같이 생긴 현관문 4개를 좌우로 번갈아 세운다.
            // 가장 안쪽(마지막) 문이 우리 집이고, 나머지 3개는 다가가면 튕겨 나오는 남의 집이다.
            for (int i = 0; i < VillaDoorCount; i++)
            {
                BuildVillaDoor(_l14, VillaDoorDistances[i], VillaDoorSides[i], i == RealDoorIndex, i);
            }
        }

        private void BuildVillaDoor(CourseSegment segment, float distance, int side, bool real, int index)
        {
            Vector3 facing = segment.Right * -side;      // 문이 바라보는 쪽 = 골목 안쪽
            float yaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);

            Vector3 face = segment.SidePoint(distance, side * segment.Width * 0.5f);
            Vector3 doorCenter = face + facing * 0.09f + Vector3.up * (DoorHeight * 0.5f);

            Spawn($"DoorFrame_{index}", PrimitiveType.Cube, _world, face + facing * 0.04f + Vector3.up * 1.32f,
                new Vector3(DoorWidth + 0.40f, DoorHeight + 0.40f, 0.10f), DoorFrameColor, false).transform.rotation = rotation;

            GameObject door = Spawn($"HomeDoor_{index}", PrimitiveType.Cube, _world, doorCenter,
                new Vector3(DoorWidth, DoorHeight, 0.18f), DoorColor);
            door.transform.rotation = rotation;

            Spawn($"DoorLock_{index}", PrimitiveType.Cube, _world, doorCenter + facing * 0.13f + Vector3.up * 0.18f,
                new Vector3(0.24f, 0.36f, 0.08f), DoorLockColor, false).transform.rotation = rotation;

            Spawn($"DoorPlate_{index}", PrimitiveType.Cube, _world, face + facing * 0.12f + Vector3.up * 1.98f,
                new Vector3(0.34f, 0.22f, 0.05f), DoorPlateColor, false).transform.rotation = rotation;

            Spawn($"DoorStep_{index}", PrimitiveType.Cube, _world, face + facing * 0.62f + Vector3.up * 0.05f,
                new Vector3(2.90f, 0.10f, 1.10f), DoorStepColor, false).transform.rotation = rotation;

            if (!real)
            {
                door.AddComponent<FakeHomeDoor>();
                return;
            }

            _homeMarker = door.transform;
            _homeDoor = door.AddComponent<HomeDoor>();
        }

        private CheckpointGate[] CreateCheckpoints()
        {
            CheckpointGate[] gates = new CheckpointGate[CheckpointDistances.Length];

            for (int i = 0; i < CheckpointDistances.Length; i++)
            {
                if (!_path.TryLocate(CheckpointDistances[i], out CourseSegment segment, out float local)) continue;
                gates[i] = CheckpointGate.Spawn(_world, segment.PointAt(local), segment.Yaw, segment.Width, i + 1, 1.4f);
            }

            GameObject trackerObject = new GameObject("[StageCheckpoints]");
            trackerObject.transform.SetParent(_world, false);
            _checkpoints = trackerObject.AddComponent<StageCheckpoints>();
            return gates;
        }
    }
}
