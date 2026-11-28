using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// Starting and stopping games:
    ///  - Online with a join code (Unity Relay through Multiplayer Sessions): works through home routers, no port forwarding.
    ///  - Direct IP (LAN, VPN like Radmin/ZeroTier/Tailscale, or a forwarded port).
    ///  - Offline practice against bots.
    /// </summary>
    [RequireComponent(typeof(NetworkManager))]
    public class NetLauncher : MonoBehaviour
    {
        public static NetLauncher Instance;
        public const int MaxPlayers = 8;
        public const ushort DefaultPort = 7777;

        public enum Mode { None, CodeHost, CodeClient, DirectHost, DirectClient, Practice }

        public string Status = "";
        public bool StatusIsError;
        public bool Busy { get; private set; }
        public string JoinCode { get; private set; } = "";
        public Mode CurrentMode { get; private set; } = Mode.None;

        ISession m_Session;
        bool m_ServicesReady;
        float m_ConnectDeadline = -1f;
        int m_BotsToAdd;

        NetworkManager Nm => NetworkManager.Singleton;
        UnityTransport Transport => Nm != null ? Nm.GetComponent<UnityTransport>() : null;

        public bool InGame => Nm != null && Nm.IsListening && (Nm.IsServer || Nm.IsConnectedClient);
        public bool Connecting => Nm != null && Nm.IsListening && !Nm.IsServer && !Nm.IsConnectedClient;

        void Awake()
        {
            Instance = this;
        }

        void Start()
        {
            if (Nm == null) return;
            Nm.OnServerStarted += OnServerStarted;
            Nm.OnClientDisconnectCallback += OnClientDisconnect;
            Nm.OnClientStopped += OnClientStopped;
            Nm.OnTransportFailure += OnTransportFailure;
        }

        void OnDestroy()
        {
            if (Nm == null) return;
            Nm.OnServerStarted -= OnServerStarted;
            Nm.OnClientDisconnectCallback -= OnClientDisconnect;
            Nm.OnClientStopped -= OnClientStopped;
            Nm.OnTransportFailure -= OnTransportFailure;
        }

        void SetStatus(string s, bool error = false)
        {
            Status = s;
            StatusIsError = error;
            if (error) Debug.LogWarning("[Skylash] " + s);
        }

        void Update()
        {
            if (m_ConnectDeadline > 0f && Time.unscaledTime > m_ConnectDeadline)
            {
                m_ConnectDeadline = -1f;
                if (Connecting)
                {
                    SetStatus("접속 시간 초과 — IP/포트, 방화벽, 호스트가 켜져 있는지 확인하세요.", true);
                    Leave();
                }
            }
            if (InGame) m_ConnectDeadline = -1f;

            if (m_BotsToAdd > 0 && Nm != null && Nm.IsServer && MatchDirector.Instance != null && PlayerNet.Local != null)
            {
                m_BotsToAdd--;
                MatchDirector.Instance.AddBot();
            }
        }

        // ------------------------------------------------------------------ Unity services (join code)

        async Task<bool> EnsureServices()
        {
            if (m_ServicesReady) return true;
            try
            {
                SetStatus("Unity 온라인 서비스에 연결하는 중...");
                if (UnityServices.State != ServicesInitializationState.Initialized)
                {
                    var options = new InitializationOptions();
                    // a fresh anonymous profile per launch, so two copies of the game on one PC are different players
                    options.SetProfile("p" + Guid.NewGuid().ToString("N").Substring(0, 12));
                    await UnityServices.InitializeAsync(options);
                }
                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                m_ServicesReady = true;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                SetStatus("온라인 서비스 연결 실패: " + Short(e.Message) +
                          "\n→ 유니티에서 Project Settings > Services 로 Unity Cloud 프로젝트를 연결했는지 확인하세요 (README 참고). 또는 'IP로 직접 연결'을 쓰세요.", true);
                return false;
            }
        }

        public async void HostWithCode()
        {
            if (Busy || Nm == null || Nm.IsListening) return;
            Busy = true;
            try
            {
                if (!await EnsureServices()) return;
                SetStatus("방을 만드는 중...");
                var options = new SessionOptions { MaxPlayers = MaxPlayers, IsPrivate = true }.WithRelayNetwork();
                IHostSession session = await MultiplayerService.Instance.CreateSessionAsync(options);
                m_Session = session;
                JoinCode = session.Code ?? "";
                CurrentMode = Mode.CodeHost;
                SetStatus("방 생성 완료! 참가 코드: " + JoinCode);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                SetStatus("방 만들기 실패: " + Short(e.Message), true);
                await CleanupAfterFailure();
            }
            finally
            {
                Busy = false;
            }
        }

        public async void JoinWithCode(string code)
        {
            if (Busy || Nm == null || Nm.IsListening) return;
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length < 4)
            {
                SetStatus("참가 코드를 입력하세요.", true);
                return;
            }
            Busy = true;
            try
            {
                if (!await EnsureServices()) return;
                SetStatus("코드 " + code + " 방에 참가하는 중...");
                m_Session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
                JoinCode = code;
                CurrentMode = Mode.CodeClient;
                m_ConnectDeadline = Time.unscaledTime + 15f;
                SetStatus("접속 중...");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                SetStatus("참가 실패: " + Short(e.Message) + "\n→ 코드가 맞는지, 호스트가 방을 열어 두었는지 확인하세요.", true);
                await CleanupAfterFailure();
            }
            finally
            {
                Busy = false;
            }
        }

        // ------------------------------------------------------------------ direct IP

        public void HostDirect(ushort port)
        {
            if (Busy || Nm == null || Nm.IsListening) return;
            Transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
            if (Nm.StartHost())
            {
                CurrentMode = Mode.DirectHost;
                JoinCode = "";
                SetStatus("IP 호스트 시작 (포트 " + port + "). 친구는 당신의 IP로 접속하세요: " + LocalIpHint());
            }
            else SetStatus("호스트 시작 실패 — 포트 " + port + "가 이미 사용 중일 수 있습니다.", true);
        }

        public void JoinDirect(string host, ushort port)
        {
            if (Busy || Nm == null || Nm.IsListening) return;
            string ip = ResolveIPv4(host);
            if (ip == null)
            {
                SetStatus("주소를 이해할 수 없습니다: " + host, true);
                return;
            }
            Transport.SetConnectionData(ip, port);
            if (Nm.StartClient())
            {
                CurrentMode = Mode.DirectClient;
                JoinCode = "";
                m_ConnectDeadline = Time.unscaledTime + 12f;
                SetStatus(ip + ":" + port + " 에 접속 중...");
            }
            else SetStatus("접속 시작 실패.", true);
        }

        public void StartPractice(int bots)
        {
            if (Busy || Nm == null || Nm.IsListening) return;
            // loopback only: no firewall prompt, nobody else can join
            Transport.SetConnectionData("127.0.0.1", (ushort)(DefaultPort + 11), "127.0.0.1");
            if (Nm.StartHost())
            {
                CurrentMode = Mode.Practice;
                JoinCode = "";
                m_BotsToAdd = bots;
                SetStatus("연습 모드");
            }
            else SetStatus("연습 모드 시작 실패.", true);
        }

        // ------------------------------------------------------------------ leaving

        public async void Leave()
        {
            var session = m_Session;
            m_Session = null;
            m_BotsToAdd = 0;
            if (session != null)
            {
                try { await session.LeaveAsync(); }
                catch (Exception e) { Debug.LogWarning("[Skylash] LeaveAsync: " + e.Message); }
            }
            if (Nm != null && Nm.IsListening) Nm.Shutdown();
            ResetState();
        }

        async Task CleanupAfterFailure()
        {
            var session = m_Session;
            m_Session = null;
            if (session != null)
            {
                try { await session.LeaveAsync(); } catch (Exception) { }
            }
            if (Nm != null && Nm.IsListening) Nm.Shutdown();
            CurrentMode = Mode.None;
            JoinCode = "";
        }

        void ResetState()
        {
            CurrentMode = Mode.None;
            JoinCode = "";
            m_ConnectDeadline = -1f;
            var md = GetComponent<MatchDirector>();
            if (md != null)
            {
                if (MatchDirector.Instance == md) MatchDirector.Instance = null;
                Destroy(md);
            }
        }

        // ------------------------------------------------------------------ callbacks

        void OnServerStarted()
        {
            MatchDirector.Ensure();
        }

        void OnClientDisconnect(ulong clientId)
        {
            if (Nm == null || Nm.IsServer) return;
            if (clientId != Nm.LocalClientId) return;
            string reason = Nm.DisconnectReason;
            SetStatus(string.IsNullOrEmpty(reason) ? "서버와의 연결이 끊어졌습니다." : "연결 끊김: " + reason, true);
            Leave();
        }

        void OnClientStopped(bool wasHost)
        {
            if (m_Session == null) ResetState();
        }

        void OnTransportFailure()
        {
            SetStatus("네트워크 전송 오류가 발생했습니다.", true);
            Leave();
        }

        void OnApplicationQuit()
        {
            if (Nm != null && Nm.IsListening) Nm.Shutdown();
        }

        // ------------------------------------------------------------------ helpers

        static string Short(string s)
        {
            if (string.IsNullOrEmpty(s)) return "알 수 없는 오류";
            s = s.Replace('\n', ' ');
            return s.Length > 140 ? s.Substring(0, 140) + "..." : s;
        }

        static string ResolveIPv4(string host)
        {
            host = (host ?? "").Trim();
            if (host.Length == 0) return null;
            if (host == "localhost") return "127.0.0.1";
            if (IPAddress.TryParse(host, out var addr) && addr.AddressFamily == AddressFamily.InterNetwork) return addr.ToString();
            try
            {
                foreach (var a in Dns.GetHostAddresses(host))
                    if (a.AddressFamily == AddressFamily.InterNetwork) return a.ToString();
            }
            catch (Exception) { }
            return null;
        }

        public static string LocalIpHint()
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                foreach (var a in Dns.GetHostAddresses(Dns.GetHostName()))
                {
                    if (a.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(a)) continue;
                    if (sb.Length > 0) sb.Append(", ");
                    sb.Append(a);
                }
                return sb.Length > 0 ? sb.ToString() : "(확인 불가)";
            }
            catch (Exception)
            {
                return "(확인 불가)";
            }
        }

        public int PlayerCount
        {
            get
            {
                int n = 0;
                foreach (var p in PlayerNet.All) if (p != null && !p.IsBot) n++;
                return n;
            }
        }
    }
}
