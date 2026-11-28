using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Skylash
{
    /// <summary>In-game HUD (IMGUI): crosshair + hit markers, HP with damage ghost, resources, combo counter,
    /// damage numbers, name tags, kill feed, scoreboard, death and match banners.</summary>
    public class HUD : MonoBehaviour
    {
        public static HUD Instance;

        struct FeedEntry { public string Killer, Victim; public HitKind Kind; public Color KC, VC; public float Time; }
        struct Banner { public string Text, Sub; public Color Color; public float Time, Duration; }
        struct HurtDir { public Vector3 From; public float Time; }

        static readonly List<FeedEntry> s_Feed = new List<FeedEntry>();
        static readonly List<HurtDir> s_Hurt = new List<HurtDir>();
        static Banner s_Banner;
        static float s_HitMarker = -9f, s_KillMarker = -9f, s_HurtFlash = -9f;
        static bool s_HitHeavy;
        static int s_Combo;
        static float s_ComboTime = -9f;
        static string s_KilledBy = "";
        static float s_DeathTime = -9f;
        static float s_GhostHp = 100f, s_GhostHoldUntil;
        static int s_MatchTarget = MatchDirector.KillTarget;
        static float s_MatchEndTime = -99f;
        static string s_Winner = "";
        public static bool ShowHelp;
        static float s_SpawnTime = -99f;
        static float s_CopiedTime = -9f;

        void Awake() => Instance = this;

        // ------------------------------------------------------------------ events from gameplay

        public static void OnLocalHitConfirm(float damage, bool heavy)
        {
            s_HitMarker = Time.time;
            s_HitHeavy = heavy;
            s_Combo = Time.time - s_ComboTime < 1.6f ? s_Combo + 1 : 1;
            s_ComboTime = Time.time;
            Sfx.Play2D(SfxId.Tick, 0.5f, heavy ? 0.8f : 1f);
        }

        public static void OnLocalKill(string victim)
        {
            s_KillMarker = Time.time;
            Sfx.Play2D(SfxId.Kill, 0.7f);
            HitStop.Trigger(0.12f);
            Show("처치!", victim, UIStyle.Accent, 1.6f);
        }

        public static void OnLocalHurt(float damage, Vector3 from)
        {
            s_HurtFlash = Time.time;
            s_Hurt.Add(new HurtDir { From = from, Time = Time.time });
            if (s_Hurt.Count > 6) s_Hurt.RemoveAt(0);
        }

        public static void OnLocalDied(string killer)
        {
            s_KilledBy = killer;
            s_DeathTime = Time.time;
            s_Combo = 0;
        }

        public static void AddKill(string killer, string victim, HitKind kind, Color kc, Color vc)
        {
            s_Feed.Add(new FeedEntry { Killer = killer, Victim = victim, Kind = kind, KC = kc, VC = vc, Time = Time.time });
            if (s_Feed.Count > 6) s_Feed.RemoveAt(0);
        }

        public static void OnMatchEvent(byte ev, string name, int target)
        {
            s_MatchTarget = target;
            if (ev == PlayerNet.MatchEnd)
            {
                s_Winner = name;
                s_MatchEndTime = Time.time;
                Show(name + " 승리!", "8초 후 새 라운드가 시작됩니다", Util.Hex("#FFD166"), 7.5f);
                Sfx.Play2D(SfxId.Kill, 0.9f, 0.75f);
            }
            else if (ev == PlayerNet.MatchStart)
            {
                Show("새 라운드 시작", "먼저 " + target + "킬을 달성하면 승리", UIStyle.Accent2, 2.5f);
            }
        }

        public static void OnLocalSpawned() => s_SpawnTime = Time.time;

        static void Show(string text, string sub, Color c, float duration)
        {
            s_Banner = new Banner { Text = text, Sub = sub, Color = c, Time = Time.time, Duration = duration };
        }

        public static void Clear()
        {
            s_Feed.Clear();
            s_Hurt.Clear();
            s_Banner = default;
            s_Combo = 0;
            FX.Numbers.Clear();
        }

        // ------------------------------------------------------------------ drawing

        void Update()
        {
            var me = PlayerNet.Local;
            if (me == null || !me.IsSpawned) return;
            if (InputReader.Down(GameKey.Help) && !MenuUI.PauseOpen) ShowHelp = !ShowHelp;
            if (InputReader.Down(GameKey.CopyCode) && !MenuUI.PauseOpen && NetLauncher.Instance != null && NetLauncher.Instance.JoinCode.Length > 0)
            {
                GUIUtility.systemCopyBuffer = NetLauncher.Instance.JoinCode;
                s_CopiedTime = Time.time;
            }
            if (!MenuUI.PauseOpen)
            {
                if (InputReader.Down(GameKey.Kit1)) MenuUI.SelectKit(KitId.TwinAnchor);
                if (InputReader.Down(GameKey.Kit2)) MenuUI.SelectKit(KitId.WebSlinger);
                if (InputReader.Down(GameKey.Kit3)) MenuUI.SelectKit(KitId.RocketBreaker);
            }

            // HP ghost bar: hold, then drain toward the real value
            float hp = me.Health.Value;
            if (hp > s_GhostHp) s_GhostHp = hp;
            else if (hp < s_GhostHp && Time.time > s_GhostHoldUntil) s_GhostHp = Mathf.MoveTowards(s_GhostHp, hp, Time.deltaTime * 60f);
            if (Time.time - me.LastHitTime < 0.05f) s_GhostHoldUntil = Time.time + 0.45f;
        }

        void OnGUI()
        {
            var me = PlayerNet.Local;
            if (me == null || !me.IsSpawned) return;
            UIStyle.Begin();
            float W = UIStyle.W, H = UIStyle.H;

            DrawNameTags(me);
            DrawDamageNumbers();

            if (!me.Dead.Value)
            {
                DrawVignettes(me, W, H);
                DrawCrosshair(me, W, H);
                DrawBottom(me, W, H);
                DrawHurtArrows(me, W, H);
            }
            else
            {
                DrawDeath(me, W, H);
            }

            DrawTop(me, W, H);
            DrawFeed(W);
            DrawBanner(W, H);
            if (InputReader.Held(GameKey.Scoreboard) || Time.time - s_MatchEndTime < 7.5f) DrawScoreboard(W, H);
            if (ShowHelp) DrawHelp(me, W, H);
            else if (Time.time - s_SpawnTime < 6f && !me.Dead.Value)
                UIStyle.Label(new Rect(W * 0.5f - 400f, H - 255f, 800f, 30f), "F1 : 조작법   ·   Tab : 점수판   ·   1/2/3 : 장비 변경   ·   Esc : 메뉴", UIStyle.Center, new Color(1f, 1f, 1f, 0.75f));
        }

        void DrawVignettes(PlayerNet me, float W, float H)
        {
            float hurt = Mathf.Clamp01(1f - (Time.time - s_HurtFlash) / 0.35f);
            float low = me.Health.Value < 35f ? (0.35f + 0.15f * Mathf.Sin(Time.time * 6f)) * (1f - me.Health.Value / 35f) : 0f;
            float a = Mathf.Max(hurt * 0.75f, low);
            if (a > 0.01f)
            {
                var old = GUI.color;
                GUI.color = new Color(0.9f, 0.05f, 0.08f, a);
                GUI.DrawTexture(new Rect(0, 0, W, H), UIStyle.Vignette, ScaleMode.StretchToFill);
                GUI.color = old;
            }
            float kill = Mathf.Clamp01(1f - (Time.time - s_KillMarker) / 0.25f);
            if (kill > 0f)
            {
                var old = GUI.color;
                GUI.color = new Color(1f, 0.85f, 0.4f, kill * 0.45f);
                GUI.DrawTexture(new Rect(0, 0, W, H), UIStyle.Vignette, ScaleMode.StretchToFill);
                GUI.color = old;
            }
        }

        void DrawCrosshair(PlayerNet me, float W, float H)
        {
            Vector2 c = new Vector2(W * 0.5f, H * 0.5f);
            float spread = 6f + Mathf.Clamp(me.Motor.Speed * 0.2f, 0f, 10f);
            Color col = new Color(1f, 1f, 1f, 0.9f);
            UIStyle.Rect(new Rect(c.x - 2f, c.y - 2f, 4f, 4f), col);
            UIStyle.Rect(new Rect(c.x - spread - 10f, c.y - 1f, 10f, 2f), col);
            UIStyle.Rect(new Rect(c.x + spread, c.y - 1f, 10f, 2f), col);
            UIStyle.Rect(new Rect(c.x - 1f, c.y + spread, 2f, 10f), col);
            UIStyle.Rect(new Rect(c.x - 1f, c.y - spread - 10f, 2f, 10f), col);

            float hm = 1f - (Time.time - s_HitMarker) / 0.18f;
            float km = 1f - (Time.time - s_KillMarker) / 0.4f;
            if (hm > 0f || km > 0f)
            {
                bool kill = km > 0f;
                float k = kill ? km : hm;
                float size = (kill ? 22f : s_HitHeavy ? 17f : 13f) * (1f + (1f - k) * 0.3f);
                Color mc = kill ? new Color(1f, 0.3f, 0.25f, k) : new Color(1f, 1f, 1f, k);
                float w = kill ? 4f : 3f;
                UIStyle.Line(c + new Vector2(-size, -size), c + new Vector2(-size * 0.35f, -size * 0.35f), w, mc);
                UIStyle.Line(c + new Vector2(size, -size), c + new Vector2(size * 0.35f, -size * 0.35f), w, mc);
                UIStyle.Line(c + new Vector2(-size, size), c + new Vector2(-size * 0.35f, size * 0.35f), w, mc);
                UIStyle.Line(c + new Vector2(size, size), c + new Vector2(size * 0.35f, size * 0.35f), w, mc);
            }

            // combo counter
            float since = Time.time - s_ComboTime;
            if (s_Combo >= 2 && since < 1.6f)
            {
                float pop = 1f + Mathf.Clamp01(1f - since / 0.15f) * 0.5f;
                float a = Mathf.Clamp01((1.6f - since) / 0.4f);
                var style = UIStyle.H1;
                int oldSize = style.fontSize;
                style.fontSize = Mathf.RoundToInt(44 * pop);
                UIStyle.Label(new Rect(c.x + 70f, c.y - 80f, 300f, 60f), s_Combo + " HIT", style, new Color(1f, 0.8f, 0.25f, a));
                style.fontSize = oldSize;
            }

            // speed + speed damage
            float speed = me.Motor.Speed;
            string sp = Mathf.RoundToInt(speed) + " m/s";
            if (me.KitValue == KitId.TwinAnchor)
            {
                float mult = Kits.SpeedMultiplier(KitId.TwinAnchor, speed);
                if (mult > 1.05f) sp += "   <color=#FFD166>데미지 x" + mult.ToString("0.0") + "</color>";
            }
            UIStyle.Label(new Rect(c.x + 40f, c.y + 26f, 400f, 30f), sp, UIStyle.Small, new Color(1f, 1f, 1f, Mathf.Clamp01((speed - 4f) / 10f)));

            if (me.Combat.ChargingUppercut)
            {
                UIStyle.Bar(new Rect(c.x - 60f, c.y + 40f, 120f, 8f), me.Combat.UppercutCharge01, UIStyle.Accent, new Color(0, 0, 0, 0.5f));
            }
            if (me.Motor.Snared)
                UIStyle.Label(new Rect(c.x - 200f, c.y + 60f, 400f, 30f), "거미줄에 걸림! (둔화 · 와이어 봉인)", UIStyle.Center, new Color(1f, 1f, 1f, 0.9f));
        }

        void DrawBottom(PlayerNet me, float W, float H)
        {
            float bw = 560f;
            float x = W * 0.5f - bw * 0.5f;
            float y = H - 120f;
            UIStyle.PanelRect(new Rect(x - 16f, y - 46f, bw + 32f, 130f), UIStyle.PanelColor);

            KitInfo info = Kits.Info(me.KitValue);
            UIStyle.Label(new Rect(x, y - 40f, 360f, 32f), info.Name, UIStyle.H2, info.Accent);
            float hp = me.Health.Value;
            UIStyle.Label(new Rect(x + bw - 200f, y - 40f, 200f, 32f), Mathf.CeilToInt(hp) + " / " + Mathf.RoundToInt(Kits.MaxHealth), UIStyle.H2, Color.white);
            if (me.PendingKit != me.KitValue)
                UIStyle.Label(new Rect(x + 230f, y - 34f, 300f, 26f), "다음 부활: " + Kits.Info(me.PendingKit).Name, UIStyle.Small, UIStyle.Muted);

            Rect hpRect = new Rect(x, y, bw, 24f);
            UIStyle.Rect(hpRect, new Color(0f, 0f, 0f, 0.6f));
            UIStyle.Rect(new Rect(x, y, bw * Mathf.Clamp01(s_GhostHp / Kits.MaxHealth), 24f), new Color(1f, 1f, 1f, 0.85f));
            Color hpCol = Color.Lerp(UIStyle.Danger, Util.Hex("#4CD964"), Mathf.Clamp01((hp - 20f) / 60f));
            UIStyle.Rect(new Rect(x, y, bw * Mathf.Clamp01(hp / Kits.MaxHealth), 24f), hpCol);
            for (int i = 1; i < 10; i++) UIStyle.Rect(new Rect(x + bw * i / 10f, y, 2f, 24f), new Color(0f, 0f, 0f, 0.35f));

            string resName = me.KitValue == KitId.TwinAnchor ? "가스" : me.KitValue == KitId.RocketBreaker ? "연료" : "웹 집";
            float res = me.Motor.Resource / PlayerMotor.MaxResource;
            UIStyle.Label(new Rect(x, y + 30f, 80f, 24f), resName, UIStyle.Small, UIStyle.Muted, false);
            UIStyle.Bar(new Rect(x + 80f, y + 37f, bw - 80f, 12f), res, me.KitValue == KitId.RocketBreaker ? UIStyle.Accent : UIStyle.Accent2, new Color(0f, 0f, 0f, 0.55f));

            // cooldown chips
            float cy = y + 56f;
            Chip(new Rect(x, cy, 130f, 22f), "Shift 대시", me.Motor.DashCooldown01);
            string special = me.KitValue == KitId.TwinAnchor ? "우클릭 회전베기" : me.KitValue == KitId.WebSlinger ? "우클릭 거미줄" : "우클릭 내려찍기";
            Chip(new Rect(x + 140f, cy, 170f, 22f), special, me.Combat.SpecialCooldown01);
            if (me.KitValue == KitId.RocketBreaker) Chip(new Rect(x + 320f, cy, 130f, 22f), "Q/E 작살", me.Combat.HookCooldown01);
        }

        static void Chip(Rect r, string label, float cd01)
        {
            UIStyle.Rect(r, new Color(1f, 1f, 1f, 0.08f));
            if (cd01 > 0f) UIStyle.Rect(new Rect(r.x, r.y, r.width * cd01, r.height), new Color(0f, 0f, 0f, 0.55f));
            UIStyle.Label(new Rect(r.x + 6f, r.y + 1f, r.width, r.height), label, UIStyle.Tiny, cd01 > 0f ? UIStyle.Muted : Color.white, false);
        }

        void DrawHurtArrows(PlayerNet me, float W, float H)
        {
            var cam = CameraRig.Instance;
            if (cam == null) return;
            Vector2 c = new Vector2(W * 0.5f, H * 0.5f);
            foreach (var h in s_Hurt)
            {
                float k = 1f - (Time.time - h.Time) / 0.9f;
                if (k <= 0f) continue;
                Vector3 to = cam.transform.InverseTransformPoint(h.From);
                float ang = Mathf.Atan2(to.x, to.z);
                Vector2 dir = new Vector2(Mathf.Sin(ang), -Mathf.Cos(ang));
                Vector2 p = c + dir * 170f;
                Vector2 side = new Vector2(-dir.y, dir.x) * 22f;
                Color col = new Color(1f, 0.2f, 0.2f, k * 0.9f);
                UIStyle.Line(p + side, p + dir * 26f, 5f, col);
                UIStyle.Line(p - side, p + dir * 26f, 5f, col);
            }
        }

        void DrawDeath(PlayerNet me, float W, float H)
        {
            UIStyle.Rect(new Rect(0, 0, W, H), new Color(0.05f, 0f, 0f, 0.25f));
            string who = string.IsNullOrEmpty(s_KilledBy) ? "추락했습니다" : s_KilledBy + "에게 당했습니다";
            UIStyle.Label(new Rect(0, H * 0.32f, W, 80f), "쓰러짐", UIStyle.CenterBig, UIStyle.Danger);
            UIStyle.Label(new Rect(0, H * 0.32f + 80f, W, 40f), who, UIStyle.Center, Color.white);
            float left = Mathf.Max(0f, 3.2f - (Time.time - s_DeathTime));
            UIStyle.Label(new Rect(0, H * 0.32f + 125f, W, 40f), left > 0.05f ? left.ToString("0.0") + "초 후 부활" : "부활 중...", UIStyle.Center, UIStyle.Muted);

            float cw = 300f, gap = 20f;
            float x0 = W * 0.5f - (cw * 3f + gap * 2f) * 0.5f;
            float y = H * 0.32f + 190f;
            UIStyle.Label(new Rect(0, y - 40f, W, 30f), "다음 장비 선택 (1 / 2 / 3)", UIStyle.Center, Color.white);
            for (int i = 0; i < Kits.Count; i++)
            {
                KitId k = (KitId)i;
                KitInfo info = Kits.Info(k);
                Rect r = new Rect(x0 + i * (cw + gap), y, cw, 74f);
                bool sel = me.PendingKit == k;
                UIStyle.PanelRect(r, sel ? new Color(info.Accent.r * 0.5f, info.Accent.g * 0.5f, info.Accent.b * 0.5f, 0.9f) : UIStyle.PanelColor);
                if (sel) UIStyle.Outline(r, info.Accent);
                UIStyle.Label(new Rect(r.x + 14f, r.y + 6f, r.width - 20f, 30f), (i + 1) + ". " + info.Name, UIStyle.H2, sel ? Color.white : info.Accent);
                UIStyle.Label(new Rect(r.x + 14f, r.y + 42f, r.width - 20f, 26f), info.Tagline, UIStyle.Tiny, UIStyle.Muted);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) MenuUI.SelectKit(k);
            }
        }

        void DrawTop(PlayerNet me, float W, float H)
        {
            // match status
            PlayerNet leader = null;
            foreach (var p in PlayerNet.All) if (p != null && p.IsSpawned && (leader == null || p.Kills.Value > leader.Kills.Value)) leader = p;
            string lead = leader != null && leader.Kills.Value > 0 ? "선두 " + leader.DisplayName + " (" + leader.Kills.Value + ")" : "선두 없음";
            Rect top = new Rect(W * 0.5f - 260f, 14f, 520f, 64f);
            UIStyle.PanelRect(top, UIStyle.PanelColor);
            UIStyle.Label(new Rect(top.x, top.y + 4f, top.width, 30f), "내 킬 " + me.Kills.Value + " / " + s_MatchTarget + "   ·   데스 " + me.Deaths.Value, UIStyle.Center, Color.white);
            UIStyle.Label(new Rect(top.x, top.y + 34f, top.width, 26f), lead, UIStyle.Center, UIStyle.Muted, false);

            // connection info
            var nl = NetLauncher.Instance;
            var nm = NetworkManager.Singleton;
            if (nl != null && nm != null)
            {
                string line;
                switch (nl.CurrentMode)
                {
                    case NetLauncher.Mode.CodeHost:
                    case NetLauncher.Mode.CodeClient:
                        line = "참가 코드  <b><color=#FFD166>" + nl.JoinCode + "</color></b>   (C: 복사" + (Time.time - s_CopiedTime < 1.5f ? " — 복사됨!" : "") + ")";
                        break;
                    case NetLauncher.Mode.DirectHost:
                        line = "IP 호스트 · 내 IP: " + NetLauncher.LocalIpHint();
                        break;
                    case NetLauncher.Mode.Practice:
                        line = "연습 모드 (Esc → 봇 추가/제거)";
                        break;
                    default:
                        line = "IP 접속";
                        break;
                }
                string ping = "";
                if (!nm.IsServer && nm.NetworkConfig.NetworkTransport != null)
                {
                    try { ping = "   ·   핑 " + nm.NetworkConfig.NetworkTransport.GetCurrentRtt(NetworkManager.ServerClientId) + "ms"; }
                    catch (System.Exception) { ping = ""; }
                }
                Rect r = new Rect(14f, 14f, 620f, 62f);
                UIStyle.PanelRect(r, UIStyle.PanelColor);
                UIStyle.Label(new Rect(r.x + 14f, r.y + 6f, r.width - 20f, 28f), line, UIStyle.Small, Color.white, false);
                UIStyle.Label(new Rect(r.x + 14f, r.y + 32f, r.width - 20f, 26f), "플레이어 " + nl.PlayerCount + "명" + (MatchDirector.Instance != null && MatchDirector.Instance.BotCount > 0 ? " + 봇 " + MatchDirector.Instance.BotCount : "") + ping, UIStyle.Tiny, UIStyle.Muted, false);
            }
        }

        void DrawFeed(float W)
        {
            float y = 96f;
            for (int i = s_Feed.Count - 1; i >= 0; i--)
            {
                var e = s_Feed[i];
                float age = Time.time - e.Time;
                if (age > 7f) continue;
                float a = Mathf.Clamp01((7f - age) / 1f);
                string verb = KindVerb(e.Kind);
                string text = string.IsNullOrEmpty(e.Killer)
                    ? "<color=#" + ColorUtility.ToHtmlStringRGB(e.VC) + ">" + e.Victim + "</color>  " + verb
                    : "<color=#" + ColorUtility.ToHtmlStringRGB(e.KC) + ">" + e.Killer + "</color>  " + verb + "  <color=#" + ColorUtility.ToHtmlStringRGB(e.VC) + ">" + e.Victim + "</color>";
                Rect r = new Rect(W - 470f, y, 456f, 34f);
                UIStyle.PanelRect(r, new Color(0.05f, 0.06f, 0.09f, 0.7f * a));
                UIStyle.Label(new Rect(r.x + 12f, r.y + 5f, r.width - 16f, 26f), text, UIStyle.Small, new Color(1f, 1f, 1f, a), false);
                y += 40f;
            }
        }

        static string KindVerb(HitKind k)
        {
            switch (k)
            {
                case HitKind.Spin: return "─회전베기→";
                case HitKind.WebShot: return "─거미줄→";
                case HitKind.Harpoon: return "─작살→";
                case HitKind.Slam: return "─내려찍기→";
                case HitKind.Charge: return "─로켓 돌진→";
                case HitKind.Splat: return "─벽꿍→";
                case HitKind.Uppercut: return "─어퍼컷→";
                case HitKind.Fall: return "추락";
                default: return "─처치→";
            }
        }

        void DrawBanner(float W, float H)
        {
            float age = Time.time - s_Banner.Time;
            if (string.IsNullOrEmpty(s_Banner.Text) || age > s_Banner.Duration) return;
            float a = Mathf.Clamp01(age / 0.08f) * Mathf.Clamp01((s_Banner.Duration - age) / 0.4f);
            float pop = 1f + Mathf.Clamp01(1f - age / 0.15f) * 0.35f;
            var style = UIStyle.CenterBig;
            int old = style.fontSize;
            style.fontSize = Mathf.RoundToInt(64 * pop);
            UIStyle.Label(new Rect(0, H * 0.2f, W, 90f), s_Banner.Text, style, new Color(s_Banner.Color.r, s_Banner.Color.g, s_Banner.Color.b, a));
            style.fontSize = old;
            if (!string.IsNullOrEmpty(s_Banner.Sub))
                UIStyle.Label(new Rect(0, H * 0.2f + 86f, W, 36f), s_Banner.Sub, UIStyle.Center, new Color(1f, 1f, 1f, a));
        }

        void DrawScoreboard(float W, float H)
        {
            var list = new List<PlayerNet>();
            foreach (var p in PlayerNet.All) if (p != null && p.IsSpawned) list.Add(p);
            list.Sort((a, b) => b.Kills.Value != a.Kills.Value ? b.Kills.Value.CompareTo(a.Kills.Value) : a.Deaths.Value.CompareTo(b.Deaths.Value));
            float w = 760f, rowH = 40f;
            float h = 90f + rowH * list.Count;
            Rect r = new Rect(W * 0.5f - w * 0.5f, H * 0.5f - h * 0.5f, w, h);
            UIStyle.PanelRect(r, new Color(0.04f, 0.05f, 0.08f, 0.92f));
            UIStyle.Label(new Rect(r.x + 24f, r.y + 12f, 400f, 40f), "점수판", UIStyle.H1, Color.white);
            UIStyle.Label(new Rect(r.x + w - 330f, r.y + 22f, 300f, 30f), "목표 " + s_MatchTarget + "킬", UIStyle.H2, UIStyle.Muted);
            float y = r.y + 70f;
            UIStyle.Label(new Rect(r.x + 24f, y - 4f, 300f, 24f), "이름", UIStyle.Tiny, UIStyle.Muted, false);
            UIStyle.Label(new Rect(r.x + 360f, y - 4f, 200f, 24f), "장비", UIStyle.Tiny, UIStyle.Muted, false);
            UIStyle.Label(new Rect(r.x + 580f, y - 4f, 80f, 24f), "킬", UIStyle.Tiny, UIStyle.Muted, false);
            UIStyle.Label(new Rect(r.x + 660f, y - 4f, 80f, 24f), "데스", UIStyle.Tiny, UIStyle.Muted, false);
            y += 18f;
            foreach (var p in list)
            {
                bool me = p == PlayerNet.Local;
                if (me) UIStyle.Rect(new Rect(r.x + 10f, y, w - 20f, rowH - 4f), new Color(1f, 1f, 1f, 0.08f));
                UIStyle.Rect(new Rect(r.x + 16f, y + 8f, 6f, rowH - 20f), p.PlayerColor);
                UIStyle.Label(new Rect(r.x + 32f, y + 5f, 320f, 30f), p.DisplayName + (p.IsBot ? "  <size=14><color=#9AA3AE>BOT</color></size>" : ""), UIStyle.H2, Color.white, false);
                UIStyle.Label(new Rect(r.x + 360f, y + 9f, 220f, 28f), Kits.Info(p.KitValue).Name, UIStyle.Small, Kits.Info(p.KitValue).Accent, false);
                UIStyle.Label(new Rect(r.x + 580f, y + 5f, 80f, 30f), p.Kills.Value.ToString(), UIStyle.H2, Color.white, false);
                UIStyle.Label(new Rect(r.x + 660f, y + 5f, 80f, 30f), p.Deaths.Value.ToString(), UIStyle.H2, UIStyle.Muted, false);
                y += rowH;
            }
        }

        void DrawHelp(PlayerNet me, float W, float H)
        {
            KitInfo info = Kits.Info(me.KitValue);
            Rect r = new Rect(W - 600f, H * 0.5f - 230f, 580f, 420f);
            UIStyle.PanelRect(r, new Color(0.04f, 0.05f, 0.08f, 0.9f));
            UIStyle.Label(new Rect(r.x + 20f, r.y + 12f, 540f, 40f), "조작법 — " + info.Name, UIStyle.H2, info.Accent);
            float y = r.y + 60f;
            string[] common = { "WASD 이동 · 마우스 시점 · Space 점프", "좌클릭 연타: 콤보 (적 근처에서 자동으로 달려듦)" };
            foreach (var line in common) { UIStyle.Label(new Rect(r.x + 20f, y, 540f, 28f), line, UIStyle.Small, Color.white, false); y += 30f; }
            y += 6f;
            foreach (var line in info.Controls) { UIStyle.Label(new Rect(r.x + 20f, y, 540f, 28f), "· " + line, UIStyle.Small, UIStyle.Text, false); y += 32f; }
            y += 8f;
            UIStyle.Label(new Rect(r.x + 20f, y, 540f, 60f), "강하게 맞고 벽에 부딪히면 추가 피해(벽꿍). 대시 직후 잠깐 무적.", UIStyle.Tiny, UIStyle.Muted, false);
            UIStyle.Label(new Rect(r.x + 20f, r.yMax - 34f, 540f, 26f), "F1로 닫기", UIStyle.Tiny, UIStyle.Muted, false);
        }

        void DrawNameTags(PlayerNet me)
        {
            var cam = CameraRig.Instance != null ? CameraRig.Instance.Cam : Camera.main;
            if (cam == null) return;
            foreach (var p in PlayerNet.All)
            {
                if (p == null || p == me || !p.IsAlive) continue;
                Vector3 head = p.Visual.HeadPosition;
                float dist = Vector3.Distance(cam.transform.position, head);
                if (dist > 160f) continue;
                Vector3 sp = cam.WorldToScreenPoint(head);
                if (sp.z <= 0f) continue;
                Vector2 g = UIStyle.ScreenToGui(sp);
                float a = Mathf.Clamp01((160f - dist) / 40f);
                float w = 120f;
                UIStyle.Label(new Rect(g.x - 150f, g.y - 40f, 300f, 26f), p.DisplayName, UIStyle.Center, new Color(p.PlayerColor.r, p.PlayerColor.g, p.PlayerColor.b, a));
                UIStyle.Bar(new Rect(g.x - w * 0.5f, g.y - 10f, w, 7f), p.Health.Value / Kits.MaxHealth, new Color(1f, 0.3f, 0.3f, a), new Color(0f, 0f, 0f, 0.5f * a));
            }
        }

        void DrawDamageNumbers()
        {
            var cam = CameraRig.Instance != null ? CameraRig.Instance.Cam : Camera.main;
            if (cam == null) return;
            var style = UIStyle.Num;
            int oldSize = style.fontSize;
            foreach (var n in FX.Numbers)
            {
                float age = Time.time - n.Time;
                Vector3 world = n.Pos + Vector3.up * (age * 1.6f);
                Vector3 sp = cam.WorldToScreenPoint(world);
                if (sp.z <= 0f) continue;
                Vector2 g = UIStyle.ScreenToGui(sp);
                float pop = 1f + Mathf.Clamp01(1f - age / 0.12f) * 0.8f;
                float a = Mathf.Clamp01((1.1f - age) / 0.35f);
                style.fontSize = Mathf.RoundToInt((n.Big ? 44f : 30f) * pop);
                UIStyle.Label(new Rect(g.x - 100f, g.y - 30f, 200f, 60f), Mathf.RoundToInt(n.Value).ToString(), style, new Color(n.Color.r, n.Color.g, n.Color.b, a));
            }
            style.fontSize = oldSize;
        }
    }
}
