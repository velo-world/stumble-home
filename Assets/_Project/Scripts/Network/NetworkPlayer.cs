using Unity.Netcode;
using UnityEngine;
using Velo.StumbleHome.Core;
using Velo.StumbleHome.Player;
using Velo.StumbleHome.UI;

namespace Velo.StumbleHome.Network
{
    /// <summary>
    /// 호스트 권한 Active Ragdoll 네트워크 플레이어.
    /// 호스트(Server)가 모든 플레이어의 물리를 시뮬레이션하고, 클라이언트는 입력만 서버로 보낸 뒤
    /// 호스트가 25Hz로 쏘는 골반 위치/회전 + 9개 관절 회전을 부드럽게 보간해 그린다.
    /// 판정(때리기·발차기·와사바리·업기)은 전부 호스트에서만 일어난다 — 클라이언트의 컨트롤러는 시뮬레이션이 꺼져 있다.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public sealed class NetworkPlayer : NetworkBehaviour
    {
        private const float SendRate = 25f;
        private const float PoseBlendSpeed = 20f;

        private DrunkMeter _meter;
        private CharacterVisual _visual;
        private DrunkPlayerController _controller;

        private readonly Quaternion[] _sendLimbs = new Quaternion[9];
        private readonly Quaternion[] _recvLimbs = new Quaternion[9];
        private Vector3 _recvPelvisPos;
        private Quaternion _recvPelvisRot = Quaternion.identity;
        private bool _hasRecvPose;

        private float _inputTimer;
        private float _poseTimer;

        private bool _pendingPunch;
        private bool _pendingKick;
        private bool _pendingJump;
        private bool _pendingThrowUp;
        private bool _pendingWasaBari;
        private bool _pendingLift;

        public override void OnNetworkSpawn()
        {
            int slot = (int)(OwnerClientId % 4);
            CharacterVisual.Palette palette = slot switch
            {
                1 => CharacterVisual.Palette.Student,
                2 => CharacterVisual.Palette.Ajusshi,
                _ => CharacterVisual.Palette.Salaryman
            };
            HumanoidSkinFollower.CharacterKind skinKind = (slot % 2 == 1)
                ? HumanoidSkinFollower.CharacterKind.Buff
                : HumanoidSkinFollower.CharacterKind.Normal;

            Vector3 spawnPos = new Vector3((slot - 0.5f) * 1.4f, 0.15f, 0f);
            transform.position = spawnPos;

            _meter = gameObject.GetComponent<DrunkMeter>() ?? gameObject.AddComponent<DrunkMeter>();
            _visual = gameObject.GetComponentInChildren<CharacterVisual>() ?? CharacterVisual.Build(gameObject, palette, skinKind);
            _controller = gameObject.GetComponent<DrunkPlayerController>() ?? gameObject.AddComponent<DrunkPlayerController>();

            GameTimer timer = Object.FindFirstObjectByType<GameTimer>();
            _controller.Configure(_meter, timer, null, _visual, spawnPos);

            if (IsServer)
            {
                // 호스트가 모든 플레이어의 물리를 시뮬레이션한다.
                _controller.SetSimulationEnabled(true);
                _visual.EnableActiveRagdollMode();
                if (!IsOwner)
                {
                    _controller.SetExternalInput(0f, 0f, false, false, false, false, false, false, false, false, false, 0f);
                }
            }
            else
            {
                // 클라이언트는 물리 시뮬레이션을 끄고 호스트가 보내주는 관절 포즈만 보간 재생한다.
                _controller.SetSimulationEnabled(false);
                _visual.EnableNetworkReplayMode();
            }

            if (!IsOwner) return;

            gameObject.tag = "Player";
            ThirdPersonCamera cam = Object.FindFirstObjectByType<ThirdPersonCamera>();
            if (cam != null) cam.Configure(transform, _meter);

            PrototypeHUD hud = Object.FindFirstObjectByType<PrototypeHUD>();
            if (hud != null)
            {
                GameObject door = GameObject.Find("HomeDoor");
                hud.Configure(_controller, timer, door != null ? door.transform : null);
            }
        }

        private void Update()
        {
            if (!IsSpawned) return;

            if (IsOwner && !IsServer)
            {
                TickLocalInput();
            }

            if (IsServer)
            {
                TickPoseBroadcast();
            }
            else if (_hasRecvPose && _visual != null)
            {
                float blend = 1f - Mathf.Exp(-PoseBlendSpeed * Time.deltaTime);
                _visual.ApplyNetworkPose(_recvPelvisPos, _recvPelvisRot, _recvLimbs, blend);
            }
        }

        /// <summary>내 입력을 모아 25Hz로 서버에 보낸다. 누름 이벤트는 다음 전송까지 쌓아 둔다.</summary>
        private void TickLocalInput()
        {
            if (StumbleInput.PunchPressed) _pendingPunch = true;
            if (StumbleInput.KickPressed) _pendingKick = true;
            if (StumbleInput.JumpPressed) _pendingJump = true;
            if (StumbleInput.ThrowUpPressed) _pendingThrowUp = true;
            if (StumbleInput.WasaBariPressed) _pendingWasaBari = true;
            if (StumbleInput.LiftPressed) _pendingLift = true;

            _inputTimer += Time.deltaTime;
            if (_inputTimer < 1f / SendRate) return;
            _inputTimer = 0f;

            float camYaw = Camera.main != null ? Camera.main.transform.eulerAngles.y : 0f;
            SendInputServerRpc(
                StumbleInput.MoveAxis,
                StumbleInput.CounterAxis,
                StumbleInput.SprintHeld,
                StumbleInput.CenterHeld,
                StumbleInput.GrabHeld,
                _pendingPunch,
                _pendingKick,
                _pendingJump,
                _pendingThrowUp,
                _pendingWasaBari,
                _pendingLift,
                camYaw);

            _pendingPunch = false;
            _pendingKick = false;
            _pendingJump = false;
            _pendingThrowUp = false;
            _pendingWasaBari = false;
            _pendingLift = false;
        }

        /// <summary>호스트가 계산한 골반·관절 포즈를 25Hz로 방송한다.</summary>
        private void TickPoseBroadcast()
        {
            if (_visual == null) return;

            _poseTimer += Time.deltaTime;
            if (_poseTimer < 1f / SendRate) return;
            _poseTimer = 0f;

            _visual.CapturePose(out Vector3 pos, out Quaternion rot, _sendLimbs);
            SyncPoseClientRpc(
                pos, rot,
                _sendLimbs[0], _sendLimbs[1], _sendLimbs[2],
                _sendLimbs[3], _sendLimbs[4], _sendLimbs[5],
                _sendLimbs[6], _sendLimbs[7], _sendLimbs[8]);
        }

        [ServerRpc]
        private void SendInputServerRpc(
            float move, float strafe, bool sprint, bool center, bool grab,
            bool punch, bool kick, bool jump, bool throwUp, bool wasaBari, bool liftPressed, float cameraYaw)
        {
            if (_controller == null) return;
            _controller.SetExternalInput(move, strafe, sprint, center, grab, punch, kick, jump, throwUp, wasaBari, liftPressed, cameraYaw);
        }

        [ClientRpc]
        private void SyncPoseClientRpc(
            Vector3 pelvisPos, Quaternion pelvisRot,
            Quaternion head, Quaternion armL, Quaternion elbowL,
            Quaternion armR, Quaternion elbowR, Quaternion legL,
            Quaternion kneeL, Quaternion legR, Quaternion kneeR)
        {
            if (IsServer) return;
            _recvPelvisPos = pelvisPos;
            _recvPelvisRot = pelvisRot;
            _recvLimbs[0] = head;
            _recvLimbs[1] = armL;
            _recvLimbs[2] = elbowL;
            _recvLimbs[3] = armR;
            _recvLimbs[4] = elbowR;
            _recvLimbs[5] = legL;
            _recvLimbs[6] = kneeL;
            _recvLimbs[7] = legR;
            _recvLimbs[8] = kneeR;
            _hasRecvPose = true;
        }
    }
}
