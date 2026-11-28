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
        static float s_ImpactTime = -9f;

        void Awake() => Instance = this;

        // ------------------------------------------------------------------ events from gameplay

        public static void OnLocalHitConfirm(float damage, bool heavy)
        {
            s_HitMarker = Time.time;
            s_HitHeavy = heavy;
            s_Combo = Time.time - s_ComboTime < 1.6f ? s_Combo + 1 : 1;
            s_ComboTime = Time.time;
            if (heavy) s_ImpactTime = Time.time;
            Sfx.Play2D(SfxId.Tick, 0.5f, heavy ? 0.8f : 1f);
        }

        public static void OnLocalKill(string victim)
        {
            s_KillMarker = Time.time;
            s_ImpactTime = Time.time;
            Sfx.Play2D(SfxId.Kill, 0.7f);
            HitStop.Trigger(0.12f);
            Show("처치!", victim, UIStyle.Accent, 1.6f);
        }

        public static void OnLocalHurt(float damage, Vector3 from)
        {
            s_HurtFlash = Time.time;
            if (damage >= 18f) s_ImpactTime = Time.time;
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
                UIStyle.Outlined(new Rect(W * 0.5f - 400f, H - 80f, 800f, 30f), "F1 : 조작법   ·   Tab : 점수판   ·   1/2/3 : 장비 변경   ·   Esc : 메뉴", UIStyle.Center, new Color(1f, 1f, 1f, 0.8f));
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
            float speed = me.Motor.Speed;
            float spread = 7f + Mathf.Clamp(speed * 0.2f, 0f, 10f);
            Color col = new Color(1f, 1f, 1f, 0.92f);
            Color shadow = new Color(0f, 0f, 0f, 0.45f);
            // ticks with a soft dark backing so they read on bright sky
            for (int pass = 0; pass < 2; pass++)
            {
                Color k = pass == 0 ? shadow : col;
                float g = pass == 0 ? 1f : 0f;
                UIStyle.Rect(new Rect(c.x - 2f - g, c.y - 2f - g, 4f + g * 2f, 4f + g * 2f), k);
                UIStyle.Rect(new Rect(c.x - spread - 11f - g, c.y - 1f - g, 11f + g * 2f, 2f + g * 2f), k);
                UIStyle.Rect(new Rect(c.x + spread - g, c.y - 1f - g, 11f + g * 2f, 2f + g * 2f), k);
                UIStyle.Rect(new Rect(c.x - 1f - g, c.y + spread - g, 2f + g * 2f, 11f + g * 2f), k);
            }

            float hm = 1f - (Time.time - s_HitMarker) / 0.2f;
            float km = 1f - (Time.time - s_KillMarker) / 0.45f;
            if (hm > 0f || km > 0f)
            {
                bool kill = km > 0f;
                float k = kill ? km : hm;
                float size = (kill ? 24f : s_HitHeavy ? 19f : 14f) * (1f + (1f - k) * 0.35f);
                Color mc = kill ? new Color(1f, 0.28f, 0.22f, k) : new Color(1f, 1f, 1f, k);
                float w = kill ? 4.5f : 3f;
                for (int i = 0; i < 4; i++)
                {
                    float sx = (i & 1) == 0 ? -1f : 1f, sy = (i & 2) == 0 ? -1f : 1f;
                    UIStyle.Line(c + new Vector2(sx, sy) * size, c + new Vector2(sx, sy) * size * 0.38f, w + 2f, new Color(0f, 0f, 0f, k * 0.4f));
                    UIStyle.Line(c + new Vector2(sx, sy) * size, c + new Vector2(sx, sy) * size * 0.38f, w, mc);
                }
            }

            // impact lines on heavy hits / kills (manga-style focus lines)
            float il = 1f - (Time.time - s_ImpactTime) / 0.16f;
            if (il > 0f)
            {
                var rng = new System.Random(Mathf.FloorToInt(s_ImpactTime * 1000f));
                for (int i = 0; i < 26; i++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                    Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    float r0 = Mathf.Lerp(300f, 420f, (float)rng.NextDouble());
                    Vector2 p0 = c + new Vector2(d.x * r0 * 1.6f, d.y * r0);
                    Vector2 p1 = c + new Vector2(d.x * 1300f, d.y * 800f);
                    UIStyle.Line(p0, p1, 2f + (float)rng.NextDouble() * 5f, new Color(1f, 1f, 1f, il * 0.55f));
                }
            }

            // combo counter
            float since = Time.time - s_ComboTime;
            if (s_Combo >= 2 && since < 1.6f)
            {
                float pop = 1f + Mathf.Clamp01(1f - since / 0.15f) * 0.5f;
                float a = Mathf.Clamp01((1.6f - since) / 0.4f);
                var style = UIStyle.H1;
                int oldSize = style.fontSize;
                style.fontSize = Mathf.RoundToInt(52 * pop);
                UIStyle.Outlined(new Rect(c.x + 80f, c.y - 104f, 360f, 70f), s_Combo + " HIT", style, new Color(1f, 0.82f, 0.28f, a), 3f);
                style.fontSize = oldSize;
                UIStyle.Outlined(new Rect(c.x + 84f, c.y - 44f, 200f, 24f), "COMBO", UIStyle.Small, new Color(1f, 1f, 1f, a * 0.85f));
                UIStyle.Rect(new Rect(c.x + 84f, c.y - 18f, 120f * Mathf.Clamp01(1f - since / 1.6f), 3f), new Color(1f, 0.82f, 0.28f, a));
            }

            // speed readout + speed damage
            float sa = Mathf.Clamp01((speed - 4f) / 10f);
            if (sa > 0f)
            {
                UIStyle.Outlined(new Rect(c.x + 36f, c.y + 22f, 200f, 30f), Mathf.RoundToInt(speed) + " m/s", UIStyle.Small, new Color(1f, 1f, 1f, sa));
                if (me.KitValue == KitId.TwinAnchor)
                {
                    float mult = Kits.SpeedMultiplier(KitId.TwinAnchor, speed);
                    if (mult > 1.05f) UIStyle.Outlined(new Rect(c.x + 36f, c.y + 46f, 260f, 30f), "데미지 x" + mult.ToString("0.0"), UIStyle.Small, new Color(1f, 0.82f, 0.4f, sa));
                }
            }

            if (me.Combat.ChargingUppercut)
            {
                UIStyle.Bar(new Rect(c.x - 60f, c.y + 40f, 120f, 8f), me.Combat.UppercutCharge01, UIStyle.Accent, new Color(0, 0, 0, 0.5f));
            }
            if (me.Motor.Snared)
                UIStyle.Outlined(new Rect(c.x - 250f, c.y + 64f, 500f, 30f), "거미줄에 걸림! (둔화 · 와이어 봉인)", UIStyle.Center, new Color(1f, 1f, 1f, 0.95f));
        }

        void DrawBottom(PlayerNet me, float W, float H)
        {
            KitId kit = me.KitValue;
            KitInfo info = Kits.Info(kit);
            float hp = me.Health.Value;

            // ---- left: kit badge + health
            float x = 40f, y = H - 156f;
            UIStyle.PanelRect(new Rect(x - 12f, y - 14f, 620f, 142f), new Color(0.04f, 0.05f, 0.08f, 0.62f));
            Rect badge = new Rect(x, y, 96f, 96f);
            UIStyle.PanelRect(badge, new Color(info.Accent.r * 0.32f, info.Accent.g * 0.32f, info.Accent.b * 0.32f, 0.95f));
            UIStyle.Outline(badge, info.Accent);
            UIStyle.KitGlyph(new Rect(x + 14f, y + 14f, 68f, 68f), kit, info.Accent);

            float bx = x + 116f, bw = 470f;
            UIStyle.Label(new Rect(bx, y - 4f, 320f, 34f), info.Name, UIStyle.H2, info.Accent);
            var big = UIStyle.H1;
            UIStyle.Label(new Rect(bx + bw - 170f, y - 14f, 110f, 50f), Mathf.CeilToInt(hp).ToString(), big, Color.white);
            UIStyle.Label(new Rect(bx + bw - 66f, y + 2f, 80f, 30f), "/ " + Mathf.RoundToInt(Kits.MaxHealth), UIStyle.Small, UIStyle.Muted);

            // segmented HP bar with damage ghost
            float hy = y + 40f, hh = 22f;
            int segs = 10;
            float gap = 3f, sw = (bw - gap * (segs - 1)) / segs;
            Color hpCol = Color.Lerp(UIStyle.Danger, Util.Hex("#5BE37D"), Mathf.Clamp01((hp - 20f) / 60f));
            for (int i = 0; i < segs; i++)
            {
                float sx = bx + i * (sw + gap);
                float segMin = Kits.MaxHealth * i / segs, segMax = Kits.MaxHealth * (i + 1) / segs;
                float fill = Mathf.Clamp01((hp - segMin) / (segMax - segMin));
                float ghost = Mathf.Clamp01((s_GhostHp - segMin) / (segMax - segMin));
                UIStyle.Rect(new Rect(sx, hy, sw, hh), new Color(0f, 0f, 0f, 0.55f));
                if (ghost > 0f) UIStyle.Rect(new Rect(sx, hy, sw * ghost, hh), new Color(1f, 0.95f, 0.85f, 0.9f));
                if (fill > 0f)
                {
                    UIStyle.Rect(new Rect(sx, hy, sw * fill, hh), hpCol);
                    UIStyle.Rect(new Rect(sx, hy, sw * fill, 5f), new Color(1f, 1f, 1f, 0.25f));
                }
            }

            string resName = kit == KitId.TwinAnchor ? "가스" : kit == KitId.RocketBreaker ? "연료" : "웹 집";
            float res = me.Motor.Resource / PlayerMotor.MaxResource;
            UIStyle.Label(new Rect(bx, hy + 30f, 70f, 24f), resName, UIStyle.Small, UIStyle.Muted, false);
            UIStyle.Rect(new Rect(bx + 66f, hy + 38f, bw - 66f, 10f), new Color(0f, 0f, 0f, 0.55f));
            Color resCol = kit == KitId.RocketBreaker ? UIStyle.Accent : UIStyle.Accent2;
            if (res < 0.2f && kit != KitId.WebSlinger) resCol = Color.Lerp(resCol, UIStyle.Danger, 0.5f + 0.5f * Mathf.Sin(Time.time * 10f));
            UIStyle.Rect(new Rect(bx + 66f, hy + 38f, (bw - 66f) * res, 10f), resCol);

            if (me.PendingKit != kit)
                UIStyle.Outlined(new Rect(x, y - 46f, 600f, 28f), "다음 부활 때 장비: " + Kits.Info(me.PendingKit).Name, UIStyle.Small, new Color(1f, 1f, 1f, 0.9f));

            // ---- right: ability slots
            var slots = new List<(string key, string name, float left, float max)>();
            slots.Add(("Shift", kit == KitId.TwinAnchor ? "가스 대시" : kit == KitId.WebSlinger ? "웹 집" : "로켓 돌진", me.Motor.DashCooldownLeft, PlayerMotor.DashCooldownFor(kit)));
            slots.Add(("우클릭", kit == KitId.TwinAnchor ? "회전 베기" : kit == KitId.WebSlinger ? "거미줄 사격" : "내려찍기", me.Combat.SpecialCooldownLeft, kit == KitId.TwinAnchor ? 1.1f : kit == KitId.WebSlinger ? 2.2f : 1f));
            slots.Add(("Q / E", kit == KitId.TwinAnchor ? "앵커" : kit == KitId.WebSlinger ? "스윙" : "작살", kit == KitId.RocketBreaker ? me.Combat.HookCooldownLeft : 0f, 3f));
            float size = 92f, sg = 14f;
            float sx0 = W - 40f - slots.Count * size - (slots.Count - 1) * sg;
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                Rect r = new Rect(sx0 + i * (size + sg), H - 40f - size, size, size);
                bool ready = s.left <= 0.01f;
                UIStyle.PanelRect(r, new Color(0.04f, 0.05f, 0.08f, 0.72f));
                if (!ready)
                {
                    float f = Mathf.Clamp01(s.left / s.max);
                    UIStyle.Rect(new Rect(r.x + 3f, r.y + 3f + (r.height - 6f) * (1f - f), r.width - 6f, (r.height - 6f) * f), new Color(0f, 0f, 0f, 0.55f));
                    UIStyle.Outlined(new Rect(r.x, r.y + 18f, r.width, 40f), s.left.ToString("0.0"), UIStyle.Center, Color.white);
                }
                else UIStyle.Outline(r, new Color(info.Accent.r, info.Accent.g, info.Accent.b, 0.9f));
                UIStyle.Label(new Rect(r.x + 8f, r.y + 4f, r.width, 20f), s.key, UIStyle.Tiny, ready ? info.Accent : UIStyle.Muted, false);
                UIStyle.Label(new Rect(r.x, r.y + r.height - 32f, r.width, 26f), s.name, UIStyle.Center, ready ? Color.white : UIStyle.Muted);
            }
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
            // score
            PlayerNet leader = null;
            foreach (var p in PlayerNet.All) if (p != null && p.IsSpawned && (leader == null || p.Kills.Value > leader.Kills.Value)) leader = p;
            Rect top = new Rect(W * 0.5f - 170f, 16f, 340f, 84f);
            UIStyle.PanelRect(top, new Color(0.04f, 0.05f, 0.08f, 0.66f));
            UIStyle.Label(new Rect(top.x, top.y + 2f, top.width, 50f), me.Kills.Value + "<size=26><color=#9AA3B5>  /  " + s_MatchTarget + " 킬</color></size>", Big40(), Color.white);
            float prog = Mathf.Clamp01(me.Kills.Value / (float)s_MatchTarget);
            UIStyle.Rect(new Rect(top.x + 20f, top.y + 54f, top.width - 40f, 5f), new Color(1f, 1f, 1f, 0.12f));
            UIStyle.Rect(new Rect(top.x + 20f, top.y + 54f, (top.width - 40f) * prog, 5f), UIStyle.Accent);
            string lead = leader != null && leader.Kills.Value > 0 ? (leader == me ? "현재 1위!" : "1위  " + leader.DisplayName + " · " + leader.Kills.Value + "킬") : "데스 " + me.Deaths.Value;
            UIStyle.Label(new Rect(top.x, top.y + 60f, top.width, 22f), lead, UIStyle.Tiny, UIStyle.Muted, false);

            // connection info (compact chip)
            var nl = NetLauncher.Instance;
            var nm = NetworkManager.Singleton;
            if (nl != null && nm != null)
            {
                string line;
                switch (nl.CurrentMode)
                {
                    case NetLauncher.Mode.CodeHost:
                    case NetLauncher.Mode.CodeClient:
                        line = "참가 코드 <b><color=#FFD166>" + nl.JoinCode + "</color></b>" + (Time.time - s_CopiedTime < 1.5f ? "  복사됨!" : "  <color=#9AA3B5>(C 복사)</color>");
                        break;
                    case NetLauncher.Mode.DirectHost:
                        line = "IP 호스트 · " + NetLauncher.LocalIpHint();
                        break;
                    case NetLauncher.Mode.Practice:
                        line = "연습 모드 <color=#9AA3B5>(Esc → 봇 추가/제거)</color>";
                        break;
                    default:
                        line = "IP 접속";
                        break;
                }
                string ping = "";
                if (!nm.IsServer && nm.NetworkConfig.NetworkTransport != null)
                {
                    try { ping = " · 핑 " + nm.NetworkConfig.NetworkTransport.GetCurrentRtt(NetworkManager.ServerClientId) + "ms"; }
                    catch (System.Exception) { ping = ""; }
                }
                Rect r = new Rect(20f, 18f, 470f, 56f);
                UIStyle.PanelRect(r, new Color(0.04f, 0.05f, 0.08f, 0.62f));
                UIStyle.Label(new Rect(r.x + 14f, r.y + 5f, r.width - 20f, 26f), line, UIStyle.Small, Color.white, false);
                UIStyle.Label(new Rect(r.x + 14f, r.y + 30f, r.width - 20f, 22f), "플레이어 " + nl.PlayerCount + "명" + (MatchDirector.Instance != null && MatchDirector.Instance.BotCount > 0 ? " + 봇 " + MatchDirector.Instance.BotCount : "") + ping, UIStyle.Tiny, UIStyle.Muted, false);
            }
        }

        static GUIStyle s_Big40;
        static GUIStyle Big40()
        {
            if (s_Big40 == null) s_Big40 = new GUIStyle(UIStyle.CenterBig) { fontSize = 42 };
            return s_Big40;
        }

        void DrawFeed(float W)
        {
            float y = 18f;
            for (int i = s_Feed.Count - 1; i >= 0; i--)
            {
                var e = s_Feed[i];
                float age = Time.time - e.Time;
                if (age > 7f) continue;
                float a = Mathf.Clamp01((7f - age) / 1f);
                float slide = Mathf.Clamp01(age / 0.15f);
                string verb = KindVerb(e.Kind);
                string text = string.IsNullOrEmpty(e.Killer)
                    ? "<color=#" + ColorUtility.ToHtmlStringRGB(e.VC) + ">" + e.Victim + "</color>  <color=#9AA3B5>" + verb + "</color>"
                    : "<b><color=#" + ColorUtility.ToHtmlStringRGB(e.KC) + ">" + e.Killer + "</color></b>  <color=#9AA3B5>" + verb + "</color>  <color=#" + ColorUtility.ToHtmlStringRGB(e.VC) + ">" + e.Victim + "</color>";
                Rect r = new Rect(W - 450f + (1f - slide) * 60f, y, 430f, 34f);
                UIStyle.PanelRect(r, new Color(0.04f, 0.05f, 0.08f, 0.66f * a));
                UIStyle.Rect(new Rect(r.x, r.y + 6f, 4f, r.height - 12f), new Color(e.KC.r, e.KC.g, e.KC.b, a));
                UIStyle.Label(new Rect(r.x + 14f, r.y + 6f, r.width - 18f, 26f), text, UIStyle.Small, new Color(1f, 1f, 1f, a), false);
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
                if (dist > 170f) continue;
                Vector3 sp = cam.WorldToScreenPoint(head);
                if (sp.z <= 0f) continue;
                Vector2 g = UIStyle.ScreenToGui(sp);
                float a = Mathf.Clamp01((170f - dist) / 40f);
                float w = 110f;
                Color pc = p.PlayerColor;
                UIStyle.Outlined(new Rect(g.x - 150f, g.y - 44f, 300f, 26f), p.DisplayName, UIStyle.Center, new Color(pc.r, pc.g, pc.b, a), 1.5f);
                UIStyle.Rect(new Rect(g.x - w * 0.5f - 1f, g.y - 15f, w + 2f, 8f), new Color(0f, 0f, 0f, 0.6f * a));
                UIStyle.Rect(new Rect(g.x - w * 0.5f, g.y - 14f, w * Mathf.Clamp01(p.Health.Value / Kits.MaxHealth), 6f), new Color(1f, 0.32f, 0.3f, a));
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
                style.fontSize = Mathf.RoundToInt((n.Big ? 46f : 32f) * pop);
                UIStyle.Outlined(new Rect(g.x - 100f, g.y - 30f, 200f, 60f), Mathf.RoundToInt(n.Value).ToString(), style, new Color(n.Color.r, n.Color.g, n.Color.b, a), n.Big ? 3f : 2f);
            }
            style.fontSize = oldSize;
        }
    }
}
