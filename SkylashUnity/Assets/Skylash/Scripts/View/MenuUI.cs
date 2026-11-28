using Unity.Netcode;
using UnityEngine;

namespace Skylash
{
    /// <summary>Title screen (name, kit, how to connect) and the in-game pause menu.</summary>
    public class MenuUI : MonoBehaviour
    {
        public static bool PauseOpen;

        string m_Code = "";
        string m_Ip = "127.0.0.1";
        string m_Port = "7777";
        string m_Name = "";
        bool m_ShowDirect;

        void Start()
        {
            GameSettings.Load();
            m_Name = GameSettings.PlayerName;
            m_Ip = GameSettings.LastIp;
            m_Port = GameSettings.LastPort;
            m_Code = GameSettings.LastCode;
        }

        public static void SelectKit(KitId kit)
        {
            GameSettings.Kit = kit;
            GameSettings.Save();
            var me = PlayerNet.Local;
            if (me != null && me.IsSpawned)
            {
                me.PendingKit = kit;
                if (me.Dead.Value) me.Kit.Value = (byte)kit;
            }
            Sfx.Play2D(SfxId.Click, 0.7f);
        }

        void Update()
        {
            var nl = NetLauncher.Instance;
            bool inGame = nl != null && nl.InGame && PlayerNet.Local != null;

            if (inGame && InputReader.Down(GameKey.Menu)) PauseOpen = !PauseOpen;
            if (!inGame) PauseOpen = false;

            bool wantCursor = !inGame || PauseOpen;
            LocalInput.Blocked = wantCursor;
            Cursor.lockState = wantCursor ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = wantCursor;
        }

        void OnGUI()
        {
            UIStyle.Begin();
            var nl = NetLauncher.Instance;
            bool inGame = nl != null && nl.InGame && PlayerNet.Local != null;
            if (!inGame) DrawMain(nl);
            else if (PauseOpen) DrawPause(nl);
        }

        // ------------------------------------------------------------------ title screen

        void DrawMain(NetLauncher nl)
        {
            float W = UIStyle.W, H = UIStyle.H;
            UIStyle.Rect(new Rect(0, 0, W, H), new Color(0.02f, 0.03f, 0.06f, 0.45f));
            UIStyle.Rect(new Rect(0, 0, 820f, H), new Color(0.02f, 0.03f, 0.06f, 0.55f));

            float x = 70f;
            UIStyle.Label(new Rect(x, 50f, 800f, 110f), "SKYLASH", UIStyle.Title, Color.white);
            UIStyle.Rect(new Rect(x + 4f, 158f, 150f, 6f), UIStyle.Accent);
            UIStyle.Label(new Rect(x, 172f, 760f, 34f), "와이어 액션 PvP 아레나 — 날아다니며 베고, 걸고, 내려찍어라", UIStyle.H2, UIStyle.Muted);

            // name
            UIStyle.Label(new Rect(x, 236f, 200f, 30f), "닉네임", UIStyle.Small, UIStyle.Muted);
            GUI.backgroundColor = new Color(0.12f, 0.14f, 0.2f);
            string newName = GUI.TextField(new Rect(x, 264f, 360f, 46f), m_Name, 16, UIStyle.Field);
            GUI.backgroundColor = Color.white;
            if (newName != m_Name)
            {
                m_Name = newName;
                GameSettings.PlayerName = m_Name;
                GameSettings.Save();
            }

            // kit cards
            UIStyle.Label(new Rect(x, 330f, 400f, 30f), "장비 선택", UIStyle.Small, UIStyle.Muted);
            float cw = 236f, ch = 330f, gap = 14f;
            for (int i = 0; i < Kits.Count; i++)
            {
                KitId k = (KitId)i;
                KitInfo info = Kits.Info(k);
                Rect r = new Rect(x + i * (cw + gap), 360f, cw, ch);
                bool sel = GameSettings.Kit == k;
                bool hover = r.Contains(Event.current.mousePosition);
                UIStyle.PanelRect(r, sel ? new Color(info.Accent.r * 0.35f, info.Accent.g * 0.35f, info.Accent.b * 0.35f, 0.95f) : new Color(0.07f, 0.08f, 0.12f, hover ? 0.95f : 0.85f));
                if (sel) UIStyle.Outline(r, info.Accent);
                UIStyle.Rect(new Rect(r.x + 16f, r.y + 18f, 40f, 6f), info.Accent);
                UIStyle.Label(new Rect(r.x + 16f, r.y + 30f, cw - 24f, 34f), info.Name, UIStyle.H2, Color.white);
                UIStyle.Label(new Rect(r.x + 16f, r.y + 70f, cw - 28f, 60f), info.Tagline, UIStyle.Tiny, UIStyle.Muted);
                StatRow(r.x + 16f, r.y + 128f, "기동", info.Mobility, info.Accent);
                StatRow(r.x + 16f, r.y + 156f, "공격", info.Power, info.Accent);
                StatRow(r.x + 16f, r.y + 184f, "맷집", info.Toughness, info.Accent);
                float ly = r.y + 218f;
                for (int c = 0; c < 3 && c < info.Controls.Length; c++)
                {
                    UIStyle.Label(new Rect(r.x + 16f, ly, cw - 26f, 34f), info.Controls[c], UIStyle.Tiny, new Color(0.85f, 0.88f, 0.93f));
                    ly += 36f;
                }
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) SelectKit(k);
            }

            // settings
            float sy = 712f;
            UIStyle.Label(new Rect(x, sy, 200f, 28f), "마우스 감도  " + GameSettings.Sensitivity.ToString("0.00"), UIStyle.Small, UIStyle.Muted);
            float sens = GUI.HorizontalSlider(new Rect(x + 220f, sy + 10f, 260f, 20f), GameSettings.Sensitivity, 0.2f, 3f);
            UIStyle.Label(new Rect(x, sy + 36f, 200f, 28f), "볼륨  " + Mathf.RoundToInt(GameSettings.Volume * 100f) + "%", UIStyle.Small, UIStyle.Muted);
            float vol = GUI.HorizontalSlider(new Rect(x + 220f, sy + 46f, 260f, 20f), GameSettings.Volume, 0f, 1f);
            bool inv = GUI.Toggle(new Rect(x + 520f, sy + 4f, 200f, 28f), GameSettings.InvertY, " 상하 반전", UIStyle.Toggle);
            if (!Mathf.Approximately(sens, GameSettings.Sensitivity) || !Mathf.Approximately(vol, GameSettings.Volume) || inv != GameSettings.InvertY)
            {
                GameSettings.Sensitivity = sens;
                GameSettings.Volume = vol;
                GameSettings.InvertY = inv;
                GameSettings.Save();
            }

            UIStyle.Label(new Rect(x, H - 64f, 760f, 30f), "친구와 하기: 한 명이 '방 만들기' → 화면의 참가 코드를 친구에게 → 친구는 코드 입력 후 '참가'", UIStyle.Tiny, UIStyle.Muted);

            // ---- connect panel
            float px = W - 640f, py = 90f, pw = 570f;
            UIStyle.PanelRect(new Rect(px, py, pw, 700f), new Color(0.05f, 0.06f, 0.1f, 0.9f));
            float cx = px + 32f, cy = py + 26f, iw = pw - 64f;
            bool busy = nl == null || nl.Busy || nl.Connecting;
            GUI.enabled = !busy;

            UIStyle.Label(new Rect(cx, cy, iw, 40f), "온라인 대전", UIStyle.H1, Color.white);
            cy += 58f;
            if (UIStyle.Btn(new Rect(cx, cy, iw, 64f), "방 만들기  (참가 코드 발급)", UIStyle.Accent, UIStyle.ButtonBig)) nl.HostWithCode();
            cy += 82f;
            UIStyle.Label(new Rect(cx, cy, iw, 26f), "친구의 참가 코드", UIStyle.Small, UIStyle.Muted);
            cy += 28f;
            GUI.backgroundColor = new Color(0.12f, 0.14f, 0.2f);
            m_Code = GUI.TextField(new Rect(cx, cy, iw - 170f, 56f), m_Code, 12, UIStyle.Field).ToUpperInvariant();
            GUI.backgroundColor = Color.white;
            if (UIStyle.Btn(new Rect(cx + iw - 158f, cy, 158f, 56f), "참가", UIStyle.Accent2))
            {
                GameSettings.LastCode = m_Code;
                GameSettings.Save();
                nl.JoinWithCode(m_Code);
            }
            cy += 80f;

            if (UIStyle.Btn(new Rect(cx, cy, iw, 52f), "혼자 연습 (봇 3명과 대전)", new Color(0.25f, 0.3f, 0.42f))) nl.StartPractice(3);
            cy += 70f;

            if (UIStyle.Btn(new Rect(cx, cy, iw, 44f), m_ShowDirect ? "▲ IP로 직접 연결 닫기" : "▼ IP로 직접 연결 (같은 와이파이 / VPN)", new Color(0.16f, 0.18f, 0.25f), UIStyle.Button))
                m_ShowDirect = !m_ShowDirect;
            cy += 54f;
            if (m_ShowDirect)
            {
                UIStyle.Label(new Rect(cx, cy, 200f, 26f), "IP 주소", UIStyle.Small, UIStyle.Muted);
                UIStyle.Label(new Rect(cx + iw - 140f, cy, 140f, 26f), "포트", UIStyle.Small, UIStyle.Muted);
                cy += 26f;
                GUI.backgroundColor = new Color(0.12f, 0.14f, 0.2f);
                m_Ip = GUI.TextField(new Rect(cx, cy, iw - 156f, 48f), m_Ip, 64, UIStyle.Field);
                m_Port = GUI.TextField(new Rect(cx + iw - 140f, cy, 140f, 48f), m_Port, 5, UIStyle.Field);
                GUI.backgroundColor = Color.white;
                cy += 60f;
                ushort port = ParsePort(m_Port);
                if (UIStyle.Btn(new Rect(cx, cy, iw * 0.5f - 6f, 48f), "IP로 호스트", new Color(0.3f, 0.36f, 0.5f)))
                {
                    SaveAddr();
                    nl.HostDirect(port);
                }
                if (UIStyle.Btn(new Rect(cx + iw * 0.5f + 6f, cy, iw * 0.5f - 6f, 48f), "IP로 참가", new Color(0.3f, 0.36f, 0.5f)))
                {
                    SaveAddr();
                    nl.JoinDirect(m_Ip, port);
                }
                cy += 58f;
                UIStyle.Label(new Rect(cx, cy, iw, 50f), "내 IP: " + NetLauncher.LocalIpHint(), UIStyle.Tiny, UIStyle.Muted);
                cy += 30f;
            }
            GUI.enabled = true;

            // status
            if (nl != null && !string.IsNullOrEmpty(nl.Status))
            {
                Rect sr = new Rect(cx, py + 700f - 130f, iw, 110f);
                UIStyle.Label(sr, nl.Status, UIStyle.Small, nl.StatusIsError ? new Color(1f, 0.55f, 0.55f) : new Color(0.8f, 0.95f, 1f));
            }
            if (nl != null && (nl.Busy || nl.Connecting))
            {
                string dots = new string('.', 1 + (int)(Time.unscaledTime * 3f) % 3);
                UIStyle.Label(new Rect(px, py + 700f + 10f, pw, 30f), "연결 중" + dots, UIStyle.Center, Color.white);
                if (nl.Connecting && UIStyle.Btn(new Rect(px + pw * 0.5f - 80f, py + 700f + 46f, 160f, 40f), "취소", UIStyle.Danger)) nl.Leave();
            }

            if (UIStyle.Btn(new Rect(W - 190f, H - 70f, 150f, 44f), "게임 종료", new Color(0.3f, 0.12f, 0.15f)))
            {
                GameSettings.Save();
                Application.Quit();
            }
        }

        static void StatRow(float x, float y, string label, int value, Color c)
        {
            UIStyle.Label(new Rect(x, y, 60f, 24f), label, UIStyle.Tiny, UIStyle.Muted, false);
            for (int i = 0; i < 5; i++)
                UIStyle.Rect(new Rect(x + 52f + i * 30f, y + 7f, 24f, 9f), i < value ? c : new Color(1f, 1f, 1f, 0.12f));
        }

        void SaveAddr()
        {
            GameSettings.LastIp = m_Ip;
            GameSettings.LastPort = m_Port;
            GameSettings.Save();
        }

        static ushort ParsePort(string s)
        {
            return ushort.TryParse(s, out ushort p) && p > 0 ? p : NetLauncher.DefaultPort;
        }

        // ------------------------------------------------------------------ pause menu

        void DrawPause(NetLauncher nl)
        {
            float W = UIStyle.W, H = UIStyle.H;
            UIStyle.Rect(new Rect(0, 0, W, H), new Color(0f, 0f, 0f, 0.5f));
            float pw = 560f;
            var nm = NetworkManager.Singleton;
            bool host = nm != null && nm.IsServer;
            float ph = host ? 720f : 600f;
            Rect r = new Rect(W * 0.5f - pw * 0.5f, H * 0.5f - ph * 0.5f, pw, ph);
            UIStyle.PanelRect(r, new Color(0.05f, 0.06f, 0.1f, 0.95f));
            float x = r.x + 30f, y = r.y + 24f, w = pw - 60f;
            UIStyle.Label(new Rect(x, y, w, 44f), "일시정지", UIStyle.H1, Color.white);
            UIStyle.Label(new Rect(x, y + 48f, w, 26f), "온라인 게임이라 시간은 멈추지 않습니다", UIStyle.Tiny, UIStyle.Muted);
            y += 90f;

            if (UIStyle.Btn(new Rect(x, y, w, 52f), "계속하기", UIStyle.Accent2)) PauseOpen = false;
            y += 66f;

            UIStyle.Label(new Rect(x, y, w, 28f), "장비 (다음 부활 시 적용)", UIStyle.Small, UIStyle.Muted);
            y += 30f;
            var me = PlayerNet.Local;
            float bw = (w - 20f) / 3f;
            for (int i = 0; i < Kits.Count; i++)
            {
                KitId k = (KitId)i;
                KitInfo info = Kits.Info(k);
                bool sel = me != null && me.PendingKit == k;
                if (UIStyle.Btn(new Rect(x + i * (bw + 10f), y, bw, 48f), info.Name, sel ? info.Accent * 0.8f : new Color(0.18f, 0.2f, 0.28f), UIStyle.Button))
                    SelectKit(k);
            }
            y += 66f;

            UIStyle.Label(new Rect(x, y, 260f, 28f), "마우스 감도  " + GameSettings.Sensitivity.ToString("0.00"), UIStyle.Small, UIStyle.Muted);
            float sens = GUI.HorizontalSlider(new Rect(x + 250f, y + 10f, w - 250f, 20f), GameSettings.Sensitivity, 0.2f, 3f);
            y += 36f;
            UIStyle.Label(new Rect(x, y, 260f, 28f), "볼륨  " + Mathf.RoundToInt(GameSettings.Volume * 100f) + "%", UIStyle.Small, UIStyle.Muted);
            float vol = GUI.HorizontalSlider(new Rect(x + 250f, y + 10f, w - 250f, 20f), GameSettings.Volume, 0f, 1f);
            y += 36f;
            bool inv = GUI.Toggle(new Rect(x, y, 300f, 28f), GameSettings.InvertY, " 마우스 상하 반전", UIStyle.Toggle);
            y += 44f;
            if (!Mathf.Approximately(sens, GameSettings.Sensitivity) || !Mathf.Approximately(vol, GameSettings.Volume) || inv != GameSettings.InvertY)
            {
                GameSettings.Sensitivity = sens;
                GameSettings.Volume = vol;
                GameSettings.InvertY = inv;
                GameSettings.Save();
            }

            if (host && MatchDirector.Instance != null)
            {
                UIStyle.Label(new Rect(x, y, w, 28f), "호스트 메뉴  ·  봇 " + MatchDirector.Instance.BotCount + "명", UIStyle.Small, UIStyle.Muted);
                y += 32f;
                if (UIStyle.Btn(new Rect(x, y, w * 0.5f - 6f, 48f), "봇 추가", new Color(0.25f, 0.3f, 0.42f))) MatchDirector.Instance.AddBot();
                if (UIStyle.Btn(new Rect(x + w * 0.5f + 6f, y, w * 0.5f - 6f, 48f), "봇 모두 제거", new Color(0.25f, 0.3f, 0.42f))) MatchDirector.Instance.RemoveBots();
                y += 66f;
            }

            if (nl != null && nl.JoinCode.Length > 0)
            {
                if (UIStyle.Btn(new Rect(x, y, w, 44f), "참가 코드 복사: " + nl.JoinCode, new Color(0.2f, 0.24f, 0.33f)))
                    GUIUtility.systemCopyBuffer = nl.JoinCode;
                y += 56f;
            }

            if (UIStyle.Btn(new Rect(x, r.yMax - 76f, w, 52f), host ? "방 닫고 나가기" : "나가기", new Color(0.45f, 0.14f, 0.18f)))
            {
                PauseOpen = false;
                HUD.Clear();
                if (nl != null) nl.Leave();
            }
        }
    }
}
