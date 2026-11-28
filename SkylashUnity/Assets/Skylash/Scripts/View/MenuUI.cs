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
            if (!inGame && GUIUtility.keyboardControl == 0)
            {
                // kit hotkeys on the title screen (not while typing in a text field)
                if (InputReader.Down(GameKey.Kit1)) SelectKit(KitId.TwinAnchor);
                if (InputReader.Down(GameKey.Kit2)) SelectKit(KitId.WebSlinger);
                if (InputReader.Down(GameKey.Kit3)) SelectKit(KitId.RocketBreaker);
            }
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
            // side shades leave the centre clear for the 3D character
            UIStyle.Fade(new Rect(0, 0, 900f, H), new Color(0.02f, 0.03f, 0.06f, 0.82f), true);
            UIStyle.Fade(new Rect(W - 820f, 0, 820f, H), new Color(0.02f, 0.03f, 0.06f, 0.82f), false);
            UIStyle.Rect(new Rect(0, H - 6f, W, 6f), UIStyle.Accent);

            float x = 60f;
            // ---- logo
            var title = UIStyle.Title;
            UIStyle.Label(new Rect(x - 4f, 34f, 820f, 120f), "SKYLASH", title, Color.white);
            UIStyle.Line(new Vector2(x + 2f, 150f), new Vector2(x + 210f, 150f), 7f, UIStyle.Accent);
            UIStyle.Line(new Vector2(x + 222f, 150f), new Vector2(x + 262f, 150f), 7f, UIStyle.Accent2);
            UIStyle.Label(new Rect(x, 162f, 760f, 34f), "와이어 액션 PvP 아레나", UIStyle.H2, new Color(1f, 1f, 1f, 0.92f));
            UIStyle.Label(new Rect(x, 198f, 760f, 28f), "날아다니며 베고, 걸고, 내려찍어라 — 최대 8인 온라인 대전", UIStyle.Small, UIStyle.Muted, false);

            // ---- nickname
            UIStyle.Label(new Rect(x, 246f, 200f, 24f), "닉네임", UIStyle.Tiny, UIStyle.Muted, false);
            GUI.backgroundColor = new Color(0.1f, 0.12f, 0.18f);
            string newName = GUI.TextField(new Rect(x, 270f, 400f, 48f), m_Name, 16, UIStyle.Field);
            GUI.backgroundColor = Color.white;
            if (newName != m_Name)
            {
                m_Name = newName;
                GameSettings.PlayerName = m_Name;
                GameSettings.Save();
            }

            // ---- kit list
            UIStyle.Label(new Rect(x, 338f, 400f, 24f), "장비 선택  (1 / 2 / 3)", UIStyle.Tiny, UIStyle.Muted, false);
            float ry = 362f, rw = 620f, rh = 92f;
            for (int i = 0; i < Kits.Count; i++)
            {
                KitId k = (KitId)i;
                KitInfo info = Kits.Info(k);
                Rect r = new Rect(x, ry + i * (rh + 10f), rw, rh);
                bool sel = GameSettings.Kit == k;
                bool hover = r.Contains(Event.current.mousePosition);
                UIStyle.PanelRect(r, sel ? new Color(info.Accent.r * 0.3f, info.Accent.g * 0.3f, info.Accent.b * 0.3f, 0.95f) : new Color(0.06f, 0.07f, 0.11f, hover ? 0.95f : 0.8f));
                if (sel) UIStyle.Outline(r, info.Accent);
                UIStyle.Rect(new Rect(r.x, r.y + 12f, 5f, r.height - 24f), info.Accent);
                UIStyle.KitGlyph(new Rect(r.x + 22f, r.y + 16f, 60f, 60f), k, sel ? Color.white : info.Accent);
                UIStyle.Label(new Rect(r.x + 100f, r.y + 12f, 330f, 34f), info.Name, UIStyle.H2, sel ? Color.white : new Color(0.9f, 0.92f, 0.96f));
                UIStyle.Label(new Rect(r.x + 100f, r.y + 52f, 330f, 26f), info.Tagline, UIStyle.Tiny, UIStyle.Muted, false);
                StatRow(r.x + 444f, r.y + 14f, "기동", info.Mobility, info.Accent);
                StatRow(r.x + 444f, r.y + 38f, "공격", info.Power, info.Accent);
                StatRow(r.x + 444f, r.y + 62f, "맷집", info.Toughness, info.Accent);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) SelectKit(k);
            }

            // ---- controls of the selected kit
            KitInfo cur = Kits.Info(GameSettings.Kit);
            float cy0 = ry + 3f * (rh + 10f) + 6f;
            Rect cr = new Rect(x, cy0, rw, 226f);
            UIStyle.PanelRect(cr, new Color(0.05f, 0.06f, 0.1f, 0.85f));
            UIStyle.Label(new Rect(cr.x + 20f, cr.y + 12f, 400f, 28f), "조작법", UIStyle.Small, cur.Accent, false);
            UIStyle.Label(new Rect(cr.x + 120f, cr.y + 14f, 480f, 26f), "WASD 이동 · Space 점프 · 좌클릭 콤보", UIStyle.Tiny, UIStyle.Muted, false);
            for (int c = 0; c < cur.Controls.Length; c++)
                UIStyle.Label(new Rect(cr.x + 20f, cr.y + 46f + c * 29f, rw - 36f, 28f), "· " + cur.Controls[c], UIStyle.Small, new Color(0.9f, 0.92f, 0.96f), false);

            // ---- centre caption under the character
            UIStyle.Outlined(new Rect(W * 0.5f - 400f, H - 150f, 800f, 56f), cur.Name, UIStyle.CenterBig, Color.white, 3f);
            UIStyle.Rect(new Rect(W * 0.5f - 60f, H - 90f, 120f, 5f), cur.Accent);
            UIStyle.Outlined(new Rect(W * 0.5f - 400f, H - 80f, 800f, 30f), cur.Tagline, UIStyle.Center, new Color(1f, 1f, 1f, 0.9f));

            // ---- connect panel
            float pw = 560f, px = W - pw - 60f, py = 70f, ph = 780f;
            UIStyle.PanelRect(new Rect(px, py, pw, ph), new Color(0.05f, 0.06f, 0.1f, 0.9f));
            UIStyle.Rect(new Rect(px, py, pw, 5f), UIStyle.Accent);
            float cx = px + 32f, cy = py + 26f, iw = pw - 64f;
            bool busy = nl == null || nl.Busy || nl.Connecting;
            GUI.enabled = !busy;

            UIStyle.Label(new Rect(cx, cy, iw, 44f), "온라인 대전", UIStyle.H1, Color.white);
            cy += 62f;
            if (UIStyle.Btn(new Rect(cx, cy, iw, 70f), "방 만들기  ·  참가 코드 발급", UIStyle.Accent, UIStyle.ButtonBig)) nl.HostWithCode();
            cy += 90f;
            UIStyle.Label(new Rect(cx, cy, iw, 24f), "친구의 참가 코드로 들어가기", UIStyle.Tiny, UIStyle.Muted, false);
            cy += 26f;
            GUI.backgroundColor = new Color(0.1f, 0.12f, 0.18f);
            m_Code = GUI.TextField(new Rect(cx, cy, iw - 170f, 58f), m_Code, 12, UIStyle.Field).ToUpperInvariant();
            GUI.backgroundColor = Color.white;
            if (UIStyle.Btn(new Rect(cx + iw - 158f, cy, 158f, 58f), "참가", UIStyle.Accent2))
            {
                GameSettings.LastCode = m_Code;
                GameSettings.Save();
                nl.JoinWithCode(m_Code);
            }
            cy += 82f;

            if (UIStyle.Btn(new Rect(cx, cy, iw, 54f), "혼자 연습  (봇 3명과 대전)", new Color(0.22f, 0.27f, 0.38f))) nl.StartPractice(3);
            cy += 70f;

            if (UIStyle.Btn(new Rect(cx, cy, iw, 44f), m_ShowDirect ? "▲  IP로 직접 연결 닫기" : "▼  IP로 직접 연결  (같은 와이파이 / VPN)", new Color(0.13f, 0.15f, 0.21f), UIStyle.Button))
                m_ShowDirect = !m_ShowDirect;
            cy += 56f;
            if (m_ShowDirect)
            {
                UIStyle.Label(new Rect(cx, cy, 200f, 22f), "IP 주소", UIStyle.Tiny, UIStyle.Muted, false);
                UIStyle.Label(new Rect(cx + iw - 140f, cy, 140f, 22f), "포트", UIStyle.Tiny, UIStyle.Muted, false);
                cy += 24f;
                GUI.backgroundColor = new Color(0.1f, 0.12f, 0.18f);
                m_Ip = GUI.TextField(new Rect(cx, cy, iw - 156f, 48f), m_Ip, 64, UIStyle.Field);
                m_Port = GUI.TextField(new Rect(cx + iw - 140f, cy, 140f, 48f), m_Port, 5, UIStyle.Field);
                GUI.backgroundColor = Color.white;
                cy += 58f;
                ushort port = ParsePort(m_Port);
                if (UIStyle.Btn(new Rect(cx, cy, iw * 0.5f - 6f, 48f), "IP로 호스트", new Color(0.26f, 0.31f, 0.44f)))
                {
                    SaveAddr();
                    nl.HostDirect(port);
                }
                if (UIStyle.Btn(new Rect(cx + iw * 0.5f + 6f, cy, iw * 0.5f - 6f, 48f), "IP로 참가", new Color(0.26f, 0.31f, 0.44f)))
                {
                    SaveAddr();
                    nl.JoinDirect(m_Ip, port);
                }
                cy += 56f;
                UIStyle.Label(new Rect(cx, cy, iw, 24f), "내 IP: " + NetLauncher.LocalIpHint(), UIStyle.Tiny, UIStyle.Muted, false);
                cy += 28f;
            }
            GUI.enabled = true;

            // settings at the bottom of the panel
            float sy = py + ph - 132f;
            UIStyle.Rect(new Rect(cx, sy - 12f, iw, 1f), new Color(1f, 1f, 1f, 0.1f));
            UIStyle.Label(new Rect(cx, sy, 200f, 26f), "마우스 감도  " + GameSettings.Sensitivity.ToString("0.00"), UIStyle.Tiny, UIStyle.Muted, false);
            float sens = GUI.HorizontalSlider(new Rect(cx + 190f, sy + 8f, iw - 190f, 20f), GameSettings.Sensitivity, 0.2f, 3f);
            UIStyle.Label(new Rect(cx, sy + 34f, 200f, 26f), "볼륨  " + Mathf.RoundToInt(GameSettings.Volume * 100f) + "%", UIStyle.Tiny, UIStyle.Muted, false);
            float vol = GUI.HorizontalSlider(new Rect(cx + 190f, sy + 42f, iw - 190f, 20f), GameSettings.Volume, 0f, 1f);
            bool inv = GUI.Toggle(new Rect(cx, sy + 70f, 260f, 28f), GameSettings.InvertY, " 마우스 상하 반전", UIStyle.Toggle);
            if (!Mathf.Approximately(sens, GameSettings.Sensitivity) || !Mathf.Approximately(vol, GameSettings.Volume) || inv != GameSettings.InvertY)
            {
                GameSettings.Sensitivity = sens;
                GameSettings.Volume = vol;
                GameSettings.InvertY = inv;
                GameSettings.Save();
            }

            // status
            if (nl != null && !string.IsNullOrEmpty(nl.Status))
            {
                Rect sr = new Rect(px, py + ph + 14f, pw, 110f);
                UIStyle.PanelRect(sr, new Color(0.05f, 0.06f, 0.1f, 0.85f));
                UIStyle.Label(new Rect(sr.x + 20f, sr.y + 12f, sr.width - 40f, sr.height - 20f), nl.Status, UIStyle.Small, nl.StatusIsError ? new Color(1f, 0.6f, 0.6f) : new Color(0.8f, 0.95f, 1f));
            }
            if (nl != null && (nl.Busy || nl.Connecting))
            {
                string dots = new string('.', 1 + (int)(Time.unscaledTime * 3f) % 3);
                UIStyle.Outlined(new Rect(W * 0.5f - 300f, H * 0.5f - 20f, 600f, 40f), "연결 중" + dots, UIStyle.Center, Color.white);
                if (nl.Connecting && UIStyle.Btn(new Rect(W * 0.5f - 80f, H * 0.5f + 30f, 160f, 44f), "취소", UIStyle.Danger)) nl.Leave();
            }

            UIStyle.Label(new Rect(x, H - 52f, 760f, 26f), "친구와 하기: 한 명이 '방 만들기' → 참가 코드를 친구에게 → 친구는 코드 입력 후 '참가'", UIStyle.Tiny, UIStyle.Muted, false);
            if (UIStyle.Btn(new Rect(W - 210f, H - 70f, 150f, 44f), "게임 종료", new Color(0.32f, 0.12f, 0.16f)))
            {
                GameSettings.Save();
                Application.Quit();
            }
        }

        static void StatRow(float x, float y, string label, int value, Color c)
        {
            UIStyle.Label(new Rect(x, y - 3f, 50f, 22f), label, UIStyle.Tiny, UIStyle.Muted, false);
            for (int i = 0; i < 5; i++)
                UIStyle.Rect(new Rect(x + 44f + i * 26f, y + 5f, 21f, 8f), i < value ? c : new Color(1f, 1f, 1f, 0.12f));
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
