using System;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using Velo.StumbleHome.Core;

namespace Velo.StumbleHome.Network
{
    /// <summary>
    /// Phase 2 멀티플레이 부트스트랩.
    /// Solo(로컬 1인), Host(방장), Join(참가) 버튼을 제공해 MPPM 창 2개에서 바로 2인 테스트가 가능하다.
    /// </summary>
    public sealed class NetworkBootstrap : MonoBehaviour
    {
        private string _address = "127.0.0.1";
        private ushort _port = 7777;
        private bool _started;
        private Action _onSoloRequested;
        private NetworkManager _networkManager;
        private UnityTransport _transport;

        public void Configure(Action onSoloRequested)
        {
            _onSoloRequested = onSoloRequested;
        }

        private void Awake()
        {
            EnsureNetworkManager();
        }

        private void EnsureNetworkManager()
        {
            _networkManager = NetworkManager.Singleton;
            if (_networkManager == null)
            {
                GameObject nmHost = new GameObject("[NetworkManager]");
                _networkManager = nmHost.AddComponent<NetworkManager>();
                _transport = nmHost.AddComponent<UnityTransport>();
                _networkManager.NetworkConfig = new NetworkConfig
                {
                    NetworkTransport = _transport,
                    EnableSceneManagement = false
                };
            }
            else
            {
                _transport = _networkManager.GetComponent<UnityTransport>();
            }

            GameObject playerPrefab = Resources.Load<GameObject>("NetworkPlayer");
            if (playerPrefab != null)
            {
                _networkManager.NetworkConfig.PlayerPrefab = playerPrefab;
            }
            else
            {
                Debug.LogWarning("[NetworkBootstrap] Resources/NetworkPlayer 프리팹이 아직 생성되지 않았습니다. Unity 메뉴 VELO > Rebuild Network Prefab을 실행하거나 도메인 리로드를 기다려 주세요.");
            }
        }

        private void OnGUI()
        {
            if (_started) return;

            GUILayout.BeginArea(new Rect(18f, 18f, 260f, 195f), GUI.skin.box);
            GUILayout.Label("STUMBLE HOME · Phase 2 테스트");
            GUILayout.Space(4f);

            GUILayout.BeginHorizontal();
            GUILayout.Label("IP", GUILayout.Width(28f));
            _address = GUILayout.TextField(_address);
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            if (GUILayout.Button("방 만들기 (Host)", GUILayout.Height(32f)))
            {
                StartHost();
            }

            if (GUILayout.Button("참가하기 (Join)", GUILayout.Height(32f)))
            {
                StartClient();
            }

            GUILayout.Space(4f);
            if (GUILayout.Button("혼자 테스트 (Solo)", GUILayout.Height(28f)))
            {
                StartSolo();
            }

            GUILayout.EndArea();
        }

        private void StartHost()
        {
            if (_networkManager == null) EnsureNetworkManager();
            if (_networkManager.NetworkConfig.PlayerPrefab == null)
            {
                Debug.LogError("[NetworkBootstrap] PlayerPrefab이 없어 Host를 시작할 수 없습니다.");
                return;
            }

            if (_transport != null) _transport.SetConnectionData(_address, _port, "0.0.0.0");
            if (_networkManager.StartHost())
            {
                _started = true;
            }
        }

        private void StartClient()
        {
            if (_networkManager == null) EnsureNetworkManager();
            if (_networkManager.NetworkConfig.PlayerPrefab == null)
            {
                Debug.LogError("[NetworkBootstrap] PlayerPrefab이 없어 Client를 시작할 수 없습니다.");
                return;
            }

            if (_transport != null) _transport.SetConnectionData(_address, _port);
            if (_networkManager.StartClient())
            {
                _started = true;
            }
        }

        private void StartSolo()
        {
            _started = true;
            _onSoloRequested?.Invoke();
        }
    }
}
