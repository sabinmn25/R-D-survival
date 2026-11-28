using UnityEngine;

namespace Skylash
{
    /// <summary>Movement gear: how you fly. Only these two.</summary>
    public enum GearId : byte
    {
        Anchor = 0, // twin anchor wires + gas thrust (blades only work with this gear)
        Web = 1,    // web lines: big pendulum swings, wall crawling, zip
    }

    /// <summary>All weapons. A loadout carries 5 of them (Loadout.Weapons); blades need the anchor gear.</summary>
    public enum WeaponId : byte
    {
        Blades = 0,         // anchor-gear blades: slashes, hold for a speed-driven spin
        Pistol = 1,         // auto pistol: full-auto sidearm
        Rifle = 2,          // AK-style assault rifle
        Shotgun = 3,        // 8 pellets, kicks you backwards (rocket-jump style)
        Railgun = 4,        // charge, then an instant piercing beam
        Rocket = 5,         // keep the target in the reticle to lock, then a homing rocket
        WaveCannon = 6,     // expanding shockwave: wide area, cuts wires
        GravityBlaster = 7, // energy blast that launches people into the air
    }

    /// <summary>Skills: two slots (Q, E), picked freely from this pool.</summary>
    public enum SkillId : byte
    {
        HookShot = 0,   // yank an enemy to you (or zip to a wall)
        Snare = 1,      // slow + lock their wires
        Overdrive = 2,  // short burst of extra speed and dash recharge
        Counter = 3,    // parry window: hits bounce off and stagger the attacker
        MeteorDive = 4, // dive from the air into an area impact
        ShockPulse = 5, // knock everyone around you away and cut their wires
    }

    public enum AttackStyle : byte
    {
        SlashRight, SlashLeft, SlashCross, Spin,
        Takedown, Guard, Shoot, ShootHeavy,
    }

    /// <summary>One melee attack. Damage is scaled at hit time by closing speed, angle and sweet spot.</summary>
    public struct AttackSpec
    {
        public AttackStyle Style;
        public float Windup, Active, Recovery;
        public float Damage;
        public float Reach, Radius;
        public float SweetMin, SweetMax;
        public float SpeedScale;
        public float KbForward, KbUp;
        public float HitStop, Shake;
        public float Lunge;
        public byte Fx;
        public float Total => Windup + Active + Recovery;
    }

    public enum FireMode : byte { Melee, Hitscan, Pellets, Beam, Homing, Wave, Cone }

    /// <summary>Gun stats.</summary>
    public struct GunSpec
    {
        public FireMode Mode;
        public bool Automatic;
        public float Interval;     // seconds between shots
        public float Damage;       // per bullet / pellet / blast
        public int Pellets;
        public float Spread;       // degrees
        public float Range;
        public int Magazine;
        public float Reload;
        public float Kick;         // camera recoil (degrees)
        public float SelfPush;     // m/s pushed backwards when firing
        public float Knockback;    // m/s applied to the target
        public float Assist;       // bullet magnetism cone (degrees)
    }

    public struct LoadoutInfo
    {
        public string Name, Short, Tagline;
        public string[] Lines;
        public Color Accent;
    }

    /// <summary>
    /// Gear + 5 carried weapons + 2 skills, packed into one uint for the network:
    /// bits 0-3 gear, 8-11 skill 1, 12-15 skill 2, 16-23 weapon mask (bit = WeaponId).
    /// The held weapon is replicated separately (PlayerNet.WeaponVar).
    /// </summary>
    public struct Loadout
    {
        public const int MaxCarried = 5;

        public GearId Gear;
        public SkillId Skill1, Skill2;
        public byte Weapons; // bit mask of carried WeaponIds

        public uint Pack() => (uint)Gear | ((uint)Skill1 << 8) | ((uint)Skill2 << 12) | ((uint)Weapons << 16);

        public static Loadout Unpack(uint v)
        {
            var l = new Loadout
            {
                Gear = (GearId)Mathf.Min(v & 0xF, 1),
                Skill1 = (SkillId)Mathf.Min((v >> 8) & 0xF, 5),
                Skill2 = (SkillId)Mathf.Min((v >> 12) & 0xF, 5),
                Weapons = (byte)((v >> 16) & 0xFF),
            };
            l.Sanitize();
            return l;
        }

        public bool Has(WeaponId w) => (Weapons & (1 << (int)w)) != 0;

        public int Count
        {
            get { int n = 0; for (int i = 0; i < Arsenal.WeaponCount; i++) if ((Weapons & (1 << i)) != 0) n++; return n; }
        }

        /// <summary>Carried weapons in wheel order (enum order), at most MaxCarried.</summary>
        public WeaponId[] Carried()
        {
            var list = new System.Collections.Generic.List<WeaponId>(MaxCarried);
            for (int i = 0; i < Arsenal.WeaponCount; i++) if ((Weapons & (1 << i)) != 0) list.Add((WeaponId)i);
            return list.ToArray();
        }

        /// <summary>Weapon in wheel slot (0-based), or the first carried weapon if the slot is empty.</summary>
        public WeaponId InSlot(int slot)
        {
            var c = Carried();
            if (c.Length == 0) return WeaponId.Pistol;
            return c[Mathf.Clamp(slot, 0, c.Length - 1)];
        }

        public WeaponId First => InSlot(0);

        /// <summary>Menu toggle: adds/removes a weapon while respecting the gear rule and the 5-weapon cap. Returns false if refused.</summary>
        public bool Toggle(WeaponId w)
        {
            if (Has(w)) { if (Count <= 1) return false; Weapons &= (byte)~(1 << (int)w); return true; }
            if (!Arsenal.Usable(w, Gear) || Count >= MaxCarried) return false;
            Weapons |= (byte)(1 << (int)w);
            return true;
        }

        /// <summary>Drops weapons the gear can't use, trims to MaxCarried, refills from the defaults if empty.</summary>
        public void Sanitize()
        {
            if (Gear != GearId.Anchor) Weapons &= unchecked((byte)~(1 << (int)WeaponId.Blades));
            int n = 0;
            for (int i = 0; i < Arsenal.WeaponCount; i++)
            {
                if ((Weapons & (1 << i)) == 0) continue;
                if (++n > MaxCarried) Weapons &= (byte)~(1 << i);
            }
            if (Weapons == 0) Weapons = DefaultWeapons(Gear);
            if (Skill2 == Skill1) Skill2 = (SkillId)(((int)Skill1 + 1) % Arsenal.SkillCount);
        }

        public static byte DefaultWeapons(GearId g)
        {
            int m = g == GearId.Anchor
                ? (1 << (int)WeaponId.Blades) | (1 << (int)WeaponId.Pistol) | (1 << (int)WeaponId.Rifle) | (1 << (int)WeaponId.Shotgun) | (1 << (int)WeaponId.Rocket)
                : (1 << (int)WeaponId.Pistol) | (1 << (int)WeaponId.Rifle) | (1 << (int)WeaponId.Shotgun) | (1 << (int)WeaponId.Railgun) | (1 << (int)WeaponId.Rocket);
            return (byte)m;
        }

        public static Loadout Default => new Loadout { Gear = GearId.Anchor, Skill1 = SkillId.HookShot, Skill2 = SkillId.Counter, Weapons = DefaultWeapons(GearId.Anchor) };

        public static Loadout Random()
        {
            var l = new Loadout { Gear = (GearId)UnityEngine.Random.Range(0, 2), Skill1 = (SkillId)UnityEngine.Random.Range(0, 6) };
            do l.Skill2 = (SkillId)UnityEngine.Random.Range(0, 6); while (l.Skill2 == l.Skill1);
            // bots carry their gear's blades (if any) plus random guns
            if (l.Gear == GearId.Anchor) l.Weapons = 1 << (int)WeaponId.Blades;
            while (l.Count < MaxCarried) l.Weapons |= (byte)(1 << UnityEngine.Random.Range(1, Arsenal.WeaponCount));
            return l;
        }

        public SkillId SkillInSlot(int slot) => slot == 0 ? Skill1 : Skill2;
    }

    public static class Arsenal
    {
        public const float MaxHealth = 100f;
        public const int GearCount = 2, WeaponCount = 8, SkillCount = 6;

        public static readonly Color AnchorColor = Util.Hex("#FF8A3D");
        public static readonly Color WebColor = Util.Hex("#4FC3F7");

        public static bool Usable(WeaponId w, GearId g) => w != WeaponId.Blades || g == GearId.Anchor;

        // ------------------------------------------------------------------ gear

        public static LoadoutInfo Gear(GearId g)
        {
            if (g == GearId.Web)
                return new LoadoutInfo
                {
                    Name = "웹 슈트", Short = "WEB", Tagline = "큰 진자 스윙 · 벽 타기 · 웹 집",
                    Lines = new[]
                    {
                        "우클릭 : 거미줄 발사 (허공을 조준해도 앞쪽 위 건물을 자동 탐색) · 한 번 더 = 다른 손",
                        "R : 거미줄 끊기 — 스윙 속도와 회전이 그대로 남아 날아감",
                        "스윙 중 Space : 웹 점프 · 벽에 붙어 W : 벽 타기",
                        "Shift : 웹 집 (조준한 곳으로 순간 돌진, 회피 무적)",
                    },
                    Accent = WebColor,
                };
            return new LoadoutInfo
            {
                Name = "앵커 기어", Short = "ANCHOR", Tagline = "양손 와이어 · 가스 분사 · 블레이드 전용",
                Lines = new[]
                {
                    "우클릭 : 앵커 발사 (왼쪽→오른쪽 번갈아) — 와이어가 감기며 당겨짐",
                    "R : 앵커 해제 — 관성·회전을 유지한 채 이탈",
                    "앵커 연결 중 Space : 가스 분사 가속 · 옆으로 누르면 앵커 축 급선회",
                    "Shift : 가스 대시 · 적 처치 시 가스·대시 완충 + 가속",
                },
                Accent = AnchorColor,
            };
        }

        public static float RunSpeed(GearId g) => 9.5f;

        // ------------------------------------------------------------------ weapons

        public static LoadoutInfo Weapon(WeaponId w)
        {
            switch (w)
            {
                case WeaponId.Pistol: return new LoadoutInfo { Name = "오토 피스톨", Short = "PISTOL", Tagline = "연사 권총 · 가볍고 빠름", Accent = Util.Hex("#E8E3D6") };
                case WeaponId.Rifle: return new LoadoutInfo { Name = "AK 돌격소총", Short = "AK", Tagline = "연사 · 반동 큼 · 중거리", Accent = Util.Hex("#D9A066") };
                case WeaponId.Shotgun: return new LoadoutInfo { Name = "산탄총", Short = "SHOTGUN", Tagline = "근거리 한 방 · 쏘면 뒤로 튕겨남", Accent = Util.Hex("#FF8A5B") };
                case WeaponId.Railgun: return new LoadoutInfo { Name = "레일건", Short = "RAIL", Tagline = "충전 후 관통 광선 · 초고속 · 고데미지", Accent = Util.Hex("#6FE3FF") };
                case WeaponId.Rocket: return new LoadoutInfo { Name = "유도 로켓", Short = "ROCKET", Tagline = "조준 유지로 락온 → 유도탄", Accent = Util.Hex("#FF5A4A") };
                case WeaponId.WaveCannon: return new LoadoutInfo { Name = "파동포", Short = "WAVE", Tagline = "넓게 퍼지는 충격파 · 와이어 절단", Accent = Util.Hex("#9B8CFF") };
                case WeaponId.GravityBlaster: return new LoadoutInfo { Name = "그래비티 블래스터", Short = "GRAVITY", Tagline = "맞으면 하늘로 날아감", Accent = Util.Hex("#FF5FD2") };
                default: return new LoadoutInfo { Name = "앵커 블레이드", Short = "BLADES", Tagline = "앵커 기어 전용 · 빠를수록 강함 · 누르고 있으면 회전 베기", Accent = Util.Hex("#FFD166") };
            }
        }

        public static GunSpec Gun(WeaponId w)
        {
            switch (w)
            {
                case WeaponId.Pistol: return new GunSpec { Mode = FireMode.Hitscan, Automatic = true, Interval = 0.085f, Damage = 5f, Pellets = 1, Spread = 1.6f, Range = 140f, Magazine = 24, Reload = 1.2f, Kick = 0.6f, Knockback = 1.5f, Assist = 3.5f };
                case WeaponId.Rifle: return new GunSpec { Mode = FireMode.Hitscan, Automatic = true, Interval = 0.105f, Damage = 7.5f, Pellets = 1, Spread = 1.1f, Range = 220f, Magazine = 30, Reload = 1.8f, Kick = 1.3f, Knockback = 2.5f, Assist = 2.5f };
                case WeaponId.Shotgun: return new GunSpec { Mode = FireMode.Pellets, Interval = 0.8f, Damage = 6.5f, Pellets = 8, Spread = 7f, Range = 45f, Magazine = 6, Reload = 2.2f, Kick = 5f, SelfPush = 10f, Knockback = 2.5f, Assist = 4f };
                case WeaponId.Railgun: return new GunSpec { Mode = FireMode.Beam, Interval = 1.6f, Damage = 55f, Pellets = 1, Spread = 0f, Range = 320f, Magazine = 4, Reload = 2.4f, Kick = 6f, SelfPush = 5f, Knockback = 14f, Assist = 1.5f };
                case WeaponId.Rocket: return new GunSpec { Mode = FireMode.Homing, Interval = 1.2f, Damage = 44f, Pellets = 1, Spread = 0f, Range = 260f, Magazine = 2, Reload = 2.6f, Kick = 4f, SelfPush = 3f, Knockback = 18f, Assist = 0f };
                case WeaponId.WaveCannon: return new GunSpec { Mode = FireMode.Wave, Interval = 1.4f, Damage = 15f, Pellets = 1, Spread = 0f, Range = 60f, Magazine = 3, Reload = 2.2f, Kick = 3f, SelfPush = 4f, Knockback = 22f, Assist = 0f };
                case WeaponId.GravityBlaster: return new GunSpec { Mode = FireMode.Cone, Interval = 1.1f, Damage = 6f, Pellets = 1, Spread = 26f, Range = 24f, Magazine = 4, Reload = 2f, Kick = 3f, SelfPush = 2f, Knockback = 32f, Assist = 0f };
                default: return new GunSpec { Mode = FireMode.Melee };
            }
        }

        static readonly AttackSpec[] s_Blades =
        {
            new AttackSpec { Style = AttackStyle.SlashRight, Windup = 0.05f, Active = 0.11f, Recovery = 0.15f, Damage = 9f, Reach = 2.7f, Radius = 1.5f, SweetMin = 0.8f, SweetMax = 2.5f, SpeedScale = 1.7f, KbForward = 7f, KbUp = 2.5f, HitStop = 0.05f, Shake = 0.25f, Lunge = 9f },
            new AttackSpec { Style = AttackStyle.SlashLeft, Windup = 0.05f, Active = 0.11f, Recovery = 0.15f, Damage = 9f, Reach = 2.7f, Radius = 1.5f, SweetMin = 0.8f, SweetMax = 2.5f, SpeedScale = 1.7f, KbForward = 7f, KbUp = 2.5f, HitStop = 0.05f, Shake = 0.25f, Lunge = 9f },
            new AttackSpec { Style = AttackStyle.SlashCross, Windup = 0.09f, Active = 0.13f, Recovery = 0.28f, Damage = 14f, Reach = 3.0f, Radius = 1.7f, SweetMin = 0.8f, SweetMax = 2.7f, SpeedScale = 1.9f, KbForward = 14f, KbUp = 6f, HitStop = 0.08f, Shake = 0.45f, Lunge = 12f, Fx = HitFx.Heavy },
        };

        public static AttackSpec[] BladeCombo => s_Blades;

        /// <summary>Held spin: one revolution's worth of hits, damage driven by speed.</summary>
        public static readonly AttackSpec SpinCut = new AttackSpec
        {
            Style = AttackStyle.Spin, Windup = 0.02f, Active = 0.36f, Recovery = 0.05f, Damage = 9f, Reach = 0f, Radius = 2.2f,
            SweetMin = 0f, SweetMax = 2.4f, SpeedScale = 2.4f, KbForward = 10f, KbUp = 5f, HitStop = 0.06f, Shake = 0.35f, Lunge = 0f, Fx = HitFx.CutRopes,
        };

        public static readonly AttackSpec Takedown = new AttackSpec
        {
            Style = AttackStyle.Takedown, Windup = 0.08f, Active = 0.14f, Recovery = 0.4f, Damage = 30f, Reach = 2.8f, Radius = 1.6f,
            SweetMin = 0f, SweetMax = 3f, SpeedScale = 0.3f, KbForward = 6f, KbUp = 9f, HitStop = 0.16f, Shake = 0.9f, Lunge = 10f, Fx = HitFx.Heavy | HitFx.Knockdown | HitFx.CutRopes,
        };

        // ------------------------------------------------------------------ skills

        public static LoadoutInfo Skill(SkillId s)
        {
            switch (s)
            {
                case SkillId.Snare: return new LoadoutInfo { Name = "포박탄", Short = "SNARE", Tagline = "맞은 적을 1.6초간 둔화 · 와이어 봉인", Accent = Util.Hex("#B7F0FF") };
                case SkillId.Overdrive: return new LoadoutInfo { Name = "오버드라이브", Short = "OVERDRIVE", Tagline = "3.5초간 가속·최고속도·대시 충전 상승", Accent = Util.Hex("#FFB547") };
                case SkillId.Counter: return new LoadoutInfo { Name = "카운터", Short = "COUNTER", Tagline = "0.4초 패링 — 막으면 상대 경직 + 내가 돌진", Accent = Util.Hex("#FFFFFF") };
                case SkillId.MeteorDive: return new LoadoutInfo { Name = "메테오 다이브", Short = "METEOR", Tagline = "공중에서 조준점으로 급강하 — 높을수록 강함", Accent = Util.Hex("#FF7A45") };
                case SkillId.ShockPulse: return new LoadoutInfo { Name = "쇼크 펄스", Short = "PULSE", Tagline = "주변 적을 밀어내고 와이어 절단 (탈출용)", Accent = Util.Hex("#9B8CFF") };
                default: return new LoadoutInfo { Name = "훅샷", Short = "HOOK", Tagline = "적을 낚아채 끌어옴 · 벽에 맞으면 내가 날아감", Accent = Util.Hex("#FF5D73") };
            }
        }

        public static float SkillCooldown(SkillId s)
        {
            switch (s)
            {
                case SkillId.Snare: return 9f;
                case SkillId.Overdrive: return 16f;
                case SkillId.Counter: return 8f;
                case SkillId.MeteorDive: return 9f;
                case SkillId.ShockPulse: return 11f;
                default: return 7f;
            }
        }

        // ------------------------------------------------------------------ player colors

        static readonly Color[] s_PlayerColors =
        {
            Util.Hex("#FF8A3D"), Util.Hex("#4FC3F7"), Util.Hex("#FF4F6D"), Util.Hex("#9B8CFF"),
            Util.Hex("#5BE37D"), Util.Hex("#FFD166"), Util.Hex("#3A86FF"), Util.Hex("#FF6FB5"),
        };

        public static Color PlayerColor(int index) => s_PlayerColors[((index % s_PlayerColors.Length) + s_PlayerColors.Length) % s_PlayerColors.Length];
    }

    /// <summary>How a hit was earned (shown as tags): speed, angle, spacing, timing and more.</summary>
    public static class HitTags
    {
        public const byte Fast = 1;
        public const byte Sweet = 2;
        public const byte Back = 4;
        public const byte Dive = 8;
        public const byte Counter = 16;
        public const byte Head = 32;
        public const byte Launch = 64;
        public const byte Follow = 128;

        public static string Describe(byte t)
        {
            var sb = new System.Text.StringBuilder();
            if ((t & Counter) != 0) sb.Append("카운터 ");
            if ((t & Head) != 0) sb.Append("헤드샷 ");
            if ((t & Sweet) != 0) sb.Append("정타 ");
            if ((t & Fast) != 0) sb.Append("고속 ");
            if ((t & Back) != 0) sb.Append("후방 ");
            if ((t & Dive) != 0) sb.Append("급강하 ");
            if ((t & Follow) != 0) sb.Append("연계 ");
            if ((t & Launch) != 0) sb.Append("날려버림 ");
            return sb.ToString().Trim();
        }
    }
}
