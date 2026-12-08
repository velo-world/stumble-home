using System;
using UnityEngine;
using Velo.StumbleHome.Obstacles;
using Velo.StumbleHome.Player;

namespace Velo.StumbleHome.Core
{
    /// <summary>
    /// 플레이어가 체크포인트 게이트를 지나갈 때마다 부활 지점을 갱신한다.
    /// 차에 치여 날아가거나 넘어져 맵 밖으로 떨어져도 마지막 체크포인트에서 다시 일어난다.
    /// 판정은 z 좌표가 아니라 각 게이트가 향한 방향(CheckpointGate.HasPassed)으로 하므로
    /// 코스가 90도로 꺾이거나 대각선으로 꺾여도 순서대로 통과된다.
    /// </summary>
    public sealed class StageCheckpoints : MonoBehaviour
    {
        [SerializeField] private DrunkPlayerController player;

        private CheckpointGate[] _gates = new CheckpointGate[0];
        private int _reached;
        private float _messageTime = -99f;

        /// <summary>통과 시 (지난 게이트 수, 전체 게이트 수).</summary>
        public event Action<int, int> Reached;

        public int ReachedCount => _reached;
        public int TotalCount => _gates != null ? _gates.Length : 0;
        public string LastMessage { get; private set; } = string.Empty;
        public float TimeSinceLastMessage => Time.time - _messageTime;

        public void Configure(DrunkPlayerController playerRef, CheckpointGate[] gates)
        {
            player = playerRef;
            _gates = gates ?? new CheckpointGate[0];
            _reached = 0;
        }

        private void Update()
        {
            if (player == null || _gates == null) return;

            Vector3 body = player.BodyPosition;
            while (_reached < _gates.Length)
            {
                CheckpointGate gate = _gates[_reached];
                if (gate == null)
                {
                    _reached++;
                    continue;
                }

                if (!gate.HasPassed(body)) break;

                gate.Activate();
                player.SetCheckpoint(gate.SpawnPoint);
                _reached++;
                LastMessage = $"CHECKPOINT {_reached}/{_gates.Length}";
                _messageTime = Time.time;
                Reached?.Invoke(_reached, _gates.Length);
                PrototypeAudio.EnsureOn(player.gameObject).PlayCheckpoint();
            }
        }
    }
}
