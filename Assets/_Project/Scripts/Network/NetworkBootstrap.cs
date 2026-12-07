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
        private string _status = "";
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

        private void Update()
        {
            if (!_started)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private void EnsureNetworkManager()
        {
            _networkManager = NetworkManager.Singleton;
            if (_networkManager == null)
            {
                GameObject nmHost = new GameObject("[NetworkManager]");
                nmHost.SetActive(false);

                _networkManager = nmHost.AddComponent<NetworkManager>();
                _transport = nmHost.AddComponent<UnityTransport>();
                _networkManager.NetworkConfig = new NetworkConfig
                {
                    NetworkTransport = _transport,
                    EnableSceneManagement = false
                };

                GameObject playerPrefab = Resources.Load<GameObject>("NetworkPlayer");
                if (playerPrefab != null)
                {
                    _networkManager.NetworkConfig.PlayerPrefab = playerPrefab;
                    _networkManager.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = playerPrefab });
                }
                else
                {
                    _status = "Resources/NetworkPlayer 프리팹 없음 (상단 VELO > Rebuild Network Prefab 실행 필요)";
                    Debug.LogWarning("[NetworkBootstrap] " + _status);
                }

                nmHost.SetActive(true);
            }
            else
            {
                _transport = _networkManager.GetComponent<UnityTransport>();
                if (_networkManager.NetworkConfig.PlayerPrefab == null)
                {
                    GameObject playerPrefab = Resources.Load<GameObject>("NetworkPlayer");
                    if (playerPrefab != null)
                    {
                        _networkManager.NetworkConfig.PlayerPrefab = playerPrefab;
                        _networkManager.AddNetworkPrefab(playerPrefab);
                    }
                }
            }
        }

        private void OnGUI()
        {
            if (_started) return;

            GUILayout.BeginArea(new Rect(18f, 18f, 280f, 230f), GUI.skin.box);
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

            if (!string.IsNullOrEmpty(_status))
            {
                GUILayout.Space(4f);
                GUILayout.Label(_status);
            }

            GUILayout.EndArea();
        }

        private void StartHost()
        {
            if (_networkManager == null) EnsureNetworkManager();
            if (_networkManager.NetworkConfig.PlayerPrefab == null)
            {
                _status = "PlayerPrefab 없음! 상단 VELO > Rebuild Network Prefab 클릭";
                Debug.LogError("[NetworkBootstrap] " + _status);
                return;
            }

            if (_transport != null) _transport.SetConnectionData(_address, _port, "0.0.0.0");
            if (_networkManager.StartHost())
            {
                _started = true;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            else
            {
                _status = "StartHost 실패 (포트 7777 충돌 또는 콘솔 확인)";
            }
        }

        private void StartClient()
        {
            if (_networkManager == null) EnsureNetworkManager();
            if (_networkManager.NetworkConfig.PlayerPrefab == null)
            {
                _status = "PlayerPrefab 없음! 상단 VELO > Rebuild Network Prefab 클릭";
                Debug.LogError("[NetworkBootstrap] " + _status);
                return;
            }

            if (_transport != null) _transport.SetConnectionData(_address, _port);
            if (_networkManager.StartClient())
            {
                _started = true;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            else
            {
                _status = "StartClient 실패 (Host가 먼저 켜져 있는지 확인)";
            }
        }

        private void StartSolo()
        {
            _started = true;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _onSoloRequested?.Invoke();
        }
    }
}
