using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using Velo.StumbleHome.Core;

namespace Velo.StumbleHome.Network
{
    /// <summary>
    /// Phase 2 인트로 타이틀 및 멀티플레이 부트스트랩.
    /// 로고, 방 만들기(방 설정), 참가하기, 혼자 연습, 설정(볼륨·마우스 감도)을 제공한다.
    /// </summary>
    public sealed class NetworkBootstrap : MonoBehaviour
    {
        private enum MenuPage
        {
            Main,
            HostSetup,
            JoinSetup,
            Settings
        }

        private string _address = "127.0.0.1";
        private string _portText = "7777";
        private string _joinCodeInput = "";
        private string _activeJoinCode = "";
        private bool _useDirectIp;
        private bool _busy;
        private int _maxPlayers = 4;
        private bool _started;
        private string _status = "";
        private MenuPage _page = MenuPage.Main;

        private float _volume = 0.85f;
        private float _mouseSens = 0.22f;

        private Action _onSoloRequested;
        private NetworkManager _networkManager;
        private UnityTransport _transport;
        private Texture2D _logoTexture;
        private Texture2D _pixelTex;
        private GUIStyle _titleStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _subStyle;
        private bool _stylesReady;

        public void Configure(Action onSoloRequested)
        {
            _onSoloRequested = onSoloRequested;
        }

        private void Awake()
        {
            _logoTexture = Resources.Load<Texture2D>("game_logo");
            _volume = PlayerPrefs.GetFloat("Stumble_Volume", 0.85f);
            _mouseSens = PlayerPrefs.GetFloat("Stumble_MouseSens", 0.22f);
            AudioListener.volume = _volume;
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
            if (_started)
            {
                if (!string.IsNullOrEmpty(_activeJoinCode))
                {
                    EnsureStyles();
                    float pillW = 240f;
                    float pillH = 34f;
                    float pillX = Screen.width - pillW - 16f;
                    float pillY = 14f;
                    GUI.color = new Color(0.08f, 0.10f, 0.15f, 0.85f);
                    GUI.DrawTexture(new Rect(pillX, pillY, pillW, pillH), _pixelTex);
                    GUI.color = Color.white;
                    GUI.Label(new Rect(pillX + 10f, pillY + 6f, pillW - 20f, pillH - 12f), $"방 코드: {_activeJoinCode} (복사됨)", _subStyle);
                }
                return;
            }
            EnsureStyles();

            float w = Screen.width;
            float h = Screen.height;

            // 반투명 어두운 배경 스크림
            GUI.color = new Color(0.03f, 0.04f, 0.07f, 0.68f);
            GUI.DrawTexture(new Rect(0f, 0f, w, h), _pixelTex);
            GUI.color = Color.white;

            // 상단 중앙 STUMBLE HOME 로고
            float logoW = Mathf.Min(460f, w * 0.45f);
            float logoH = logoW * 0.56f;
            float topY = Mathf.Max(24f, h * 0.08f);
            if (_logoTexture != null)
            {
                GUI.DrawTexture(new Rect((w - logoW) * 0.5f, topY, logoW, logoH), _logoTexture, ScaleMode.ScaleToFit);
            }
            else
            {
                GUI.Label(new Rect(0f, topY + 40f, w, 60f), "STUMBLE HOME", _titleStyle);
            }

            // 중앙 메뉴 카드
            float panelW = 340f;
            float panelH = _page == MenuPage.Main ? 245f : 265f;
            float panelX = (w - panelW) * 0.5f;
            float panelY = topY + logoH + 18f;

            GUI.color = new Color(0.08f, 0.10f, 0.15f, 0.92f);
            GUI.DrawTexture(new Rect(panelX - 16f, panelY - 14f, panelW + 32f, panelH + 28f), _pixelTex);
            GUI.color = Color.white;

            GUILayout.BeginArea(new Rect(panelX, panelY, panelW, panelH));
            switch (_page)
            {
                case MenuPage.Main:
                    DrawMainMenu();
                    break;
                case MenuPage.HostSetup:
                    DrawHostSetup();
                    break;
                case MenuPage.JoinSetup:
                    DrawJoinSetup();
                    break;
                case MenuPage.Settings:
                    DrawSettings();
                    break;
            }

            if (!string.IsNullOrEmpty(_status))
            {
                GUILayout.Space(6f);
                GUILayout.Label(_status, _subStyle);
            }
            GUILayout.EndArea();
        }

        private void DrawMainMenu()
        {
            if (GUILayout.Button("방 만들기 (Host)", _buttonStyle, GUILayout.Height(44f)))
            {
                _status = "";
                _page = MenuPage.HostSetup;
            }
            GUILayout.Space(8f);
            if (GUILayout.Button("참가하기 (Join)", _buttonStyle, GUILayout.Height(44f)))
            {
                _status = "";
                _page = MenuPage.JoinSetup;
            }
            GUILayout.Space(8f);
            if (GUILayout.Button("혼자 연습 (Solo)", _buttonStyle, GUILayout.Height(44f)))
            {
                StartSolo();
            }
            GUILayout.Space(8f);
            if (GUILayout.Button("설정 (Settings)", _buttonStyle, GUILayout.Height(40f)))
            {
                _status = "";
                _page = MenuPage.Settings;
            }
        }

        private void DrawHostSetup()
        {
            GUILayout.Label("방 설정", _labelStyle);
            GUILayout.Space(8f);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"최대 인원: {_maxPlayers}명", _subStyle, GUILayout.Width(130f));
            if (GUILayout.Button("-", GUILayout.Width(36f))) _maxPlayers = Mathf.Max(2, _maxPlayers - 1);
            if (GUILayout.Button("+", GUILayout.Width(36f))) _maxPlayers = Mathf.Min(4, _maxPlayers + 1);
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);

            _useDirectIp = GUILayout.Toggle(_useDirectIp, " 직접 IP로 열기 (로컬 테스트)");
            if (_useDirectIp)
            {
                GUILayout.Space(4f);
                GUILayout.BeginHorizontal();
                GUILayout.Label("포트", _subStyle, GUILayout.Width(70f));
                _portText = GUILayout.TextField(_portText);
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(12f);
            GUI.enabled = !_busy;
            string hostLabel = _busy ? "방 코드 생성 중..." : (_useDirectIp ? "방 열고 시작하기" : "방 코드 만들고 시작하기");
            if (GUILayout.Button(hostLabel, _buttonStyle, GUILayout.Height(44f)))
            {
                if (_useDirectIp) StartHostDirect();
                else _ = StartRelayHostAsync();
            }
            GUI.enabled = true;
            GUILayout.Space(8f);
            if (GUILayout.Button("뒤로", _buttonStyle, GUILayout.Height(36f)))
            {
                _status = "";
                _page = MenuPage.Main;
            }
        }

        private void DrawJoinSetup()
        {
            GUILayout.Label("방 참가하기", _labelStyle);
            GUILayout.Space(8f);

            _useDirectIp = GUILayout.Toggle(_useDirectIp, " 직접 IP로 접속 (로컬 테스트)");
            GUILayout.Space(6f);

            if (!_useDirectIp)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("방 코드", _subStyle, GUILayout.Width(75f));
                _joinCodeInput = GUILayout.TextField(_joinCodeInput, 12).ToUpperInvariant();
                GUILayout.EndHorizontal();
            }
            else
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("호스트 IP", _subStyle, GUILayout.Width(75f));
                _address = GUILayout.TextField(_address);
                GUILayout.EndHorizontal();
                GUILayout.Space(6f);

                GUILayout.BeginHorizontal();
                GUILayout.Label("포트", _subStyle, GUILayout.Width(75f));
                _portText = GUILayout.TextField(_portText);
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(12f);
            GUI.enabled = !_busy;
            string joinLabel = _busy ? "방 접속 중..." : (_useDirectIp ? "접속하기" : "방 코드로 입장하기");
            if (GUILayout.Button(joinLabel, _buttonStyle, GUILayout.Height(44f)))
            {
                if (_useDirectIp) StartClientDirect();
                else _ = StartRelayClientAsync();
            }
            GUI.enabled = true;
            GUILayout.Space(8f);
            if (GUILayout.Button("뒤로", _buttonStyle, GUILayout.Height(36f)))
            {
                _status = "";
                _page = MenuPage.Main;
            }
        }

        private void DrawSettings()
        {
            GUILayout.Label("설정", _labelStyle);
            GUILayout.Space(10f);

            GUILayout.Label($"전체 볼륨: {Mathf.RoundToInt(_volume * 100f)}%", _subStyle);
            float nextVol = GUILayout.HorizontalSlider(_volume, 0f, 1f);
            if (!Mathf.Approximately(nextVol, _volume))
            {
                _volume = nextVol;
                AudioListener.volume = _volume;
                PlayerPrefs.SetFloat("Stumble_Volume", _volume);
            }

            GUILayout.Space(10f);
            GUILayout.Label($"마우스 감도: {_mouseSens:F2}", _subStyle);
            float nextSens = GUILayout.HorizontalSlider(_mouseSens, 0.05f, 0.80f);
            if (!Mathf.Approximately(nextSens, _mouseSens))
            {
                _mouseSens = nextSens;
                ThirdPersonCamera cam = UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>();
                if (cam != null) cam.MouseSensitivity = _mouseSens;
                else PlayerPrefs.SetFloat("Stumble_MouseSens", _mouseSens);
            }

            GUILayout.Space(18f);
            if (GUILayout.Button("저장 후 뒤로", _buttonStyle, GUILayout.Height(40f)))
            {
                PlayerPrefs.Save();
                _page = MenuPage.Main;
            }
        }

        private ushort ParsePort()
        {
            return ushort.TryParse(_portText, out ushort p) && p > 0 ? p : (ushort)7777;
        }

        private async Task EnsureUnityServicesAsync()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                await UnityServices.InitializeAsync();
            }

            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }
        }

        private async Task StartRelayHostAsync()
        {
            if (_busy) return;
            if (_networkManager == null) EnsureNetworkManager();
            if (_networkManager.NetworkConfig.PlayerPrefab == null)
            {
                _status = "PlayerPrefab 없음! 상단 VELO > Rebuild Network Prefab 클릭";
                Debug.LogError("[NetworkBootstrap] " + _status);
                return;
            }

            _busy = true;
            _status = "Unity Relay 방 생성 중...";
            try
            {
                await EnsureUnityServicesAsync();
                Allocation allocation = await RelayService.Instance.CreateAllocationAsync(Mathf.Max(1, _maxPlayers - 1));
                string joinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);

                if (_transport != null)
                {
                    _transport.SetRelayServerData(new RelayServerData(allocation, "dtls"));
                }

                if (_networkManager.StartHost())
                {
                    _activeJoinCode = joinCode;
                    GUIUtility.systemCopyBuffer = joinCode;
                    _started = true;
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                    Debug.Log($"[NetworkBootstrap] Relay Host started. JoinCode = {joinCode}");
                }
                else
                {
                    _status = "Host 시작 실패 (콘솔 확인)";
                }
            }
            catch (Exception ex)
            {
                _status = $"Relay 실패: Project Settings > Services 연결 확인 필요 ({ex.Message})";
                Debug.LogError("[NetworkBootstrap] Relay Host failed: " + ex);
            }
            finally
            {
                _busy = false;
            }
        }

        private async Task StartRelayClientAsync()
        {
            if (_busy) return;
            string code = (_joinCodeInput ?? "").Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(code))
            {
                _status = "방 코드를 입력해 주세요.";
                return;
            }

            if (_networkManager == null) EnsureNetworkManager();
            if (_networkManager.NetworkConfig.PlayerPrefab == null)
            {
                _status = "PlayerPrefab 없음! 상단 VELO > Rebuild Network Prefab 클릭";
                Debug.LogError("[NetworkBootstrap] " + _status);
                return;
            }

            _busy = true;
            _status = $"방({code}) 접속 중...";
            try
            {
                await EnsureUnityServicesAsync();
                JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync(code);

                if (_transport != null)
                {
                    _transport.SetRelayServerData(new RelayServerData(allocation, "dtls"));
                }

                if (_networkManager.StartClient())
                {
                    _started = true;
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
                else
                {
                    _status = "클라이언트 접속 실패 (방 코드 확인)";
                }
            }
            catch (Exception ex)
            {
                _status = $"입장 실패: 코드가 틀렸거나 방이 닫혔어요 ({ex.Message})";
                Debug.LogError("[NetworkBootstrap] Relay Client failed: " + ex);
            }
            finally
            {
                _busy = false;
            }
        }

        private void StartHostDirect()
        {
            if (_networkManager == null) EnsureNetworkManager();
            if (_networkManager.NetworkConfig.PlayerPrefab == null)
            {
                _status = "PlayerPrefab 없음! 상단 VELO > Rebuild Network Prefab 클릭";
                Debug.LogError("[NetworkBootstrap] " + _status);
                return;
            }

            if (_transport != null) _transport.SetConnectionData(_address, ParsePort(), "0.0.0.0");
            if (_networkManager.StartHost())
            {
                _activeJoinCode = "";
                _started = true;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            else
            {
                _status = "방 열기 실패 (포트 충돌 또는 콘솔 확인)";
            }
        }

        private void StartClientDirect()
        {
            if (_networkManager == null) EnsureNetworkManager();
            if (_networkManager.NetworkConfig.PlayerPrefab == null)
            {
                _status = "PlayerPrefab 없음! 상단 VELO > Rebuild Network Prefab 클릭";
                Debug.LogError("[NetworkBootstrap] " + _status);
                return;
            }

            if (_transport != null) _transport.SetConnectionData(_address, ParsePort());
            if (_networkManager.StartClient())
            {
                _started = true;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            else
            {
                _status = "접속 실패 (Host가 먼저 열려 있는지 확인)";
            }
        }

        private void StartSolo()
        {
            _started = true;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _onSoloRequested?.Invoke();
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            _pixelTex = new Texture2D(1, 1);
            _pixelTex.SetPixel(0, 0, Color.white);
            _pixelTex.Apply();

            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 40,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _titleStyle.normal.textColor = new Color(1f, 0.85f, 0.25f);

            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold
            };
            _labelStyle.normal.textColor = Color.white;

            _subStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                wordWrap = true
            };
            _subStyle.normal.textColor = new Color(0.82f, 0.86f, 0.94f);

            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold
            };
        }
    }
}
