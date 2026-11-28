using UnityEngine;

namespace Skylash
{
    public enum KitId : byte
    {
        TwinAnchor = 0,    // dual grapple + gas + twin blades (3D maneuver style)
        WebSlinger = 1,    // web swing + wall climb + martial arts (swing-suit style)
        RocketBreaker = 2, // jetpack + harpoon + hammer (original heavy)
    }

    public enum AttackStyle : byte { SlashRight, SlashLeft, SlashDouble, Jab, Cross, Kick, HammerSide, HammerOver, Uppercut, Spin }

    /// <summary>Timing and power of one melee attack.</summary>
    public struct AttackSpec
    {
        public AttackStyle Style;
        public float Windup, Active, Recovery;
        public float Damage;
        public float Range, Radius;
        public float KbForward, KbUp;
        public float HitStop;
        public float Shake;
        public float Lunge;      // forward burst at strike start (m/s)
        public byte Fx;
        public float Total => Windup + Active + Recovery;

        public AttackSpec(AttackStyle style, float windup, float active, float recovery, float damage, float range, float radius,
            float kbForward, float kbUp, float hitStop, float shake, float lunge, byte fx = HitFx.None)
        {
            Style = style; Windup = windup; Active = active; Recovery = recovery; Damage = damage;
            Range = range; Radius = radius; KbForward = kbForward; KbUp = kbUp; HitStop = hitStop;
            Shake = shake; Lunge = lunge; Fx = fx;
        }
    }

    public struct KitInfo
    {
        public string Name;
        public string Tagline;
        public string[] Controls;
        public int Mobility, Power, Toughness; // 1..5, for the menu
        public Color Accent;
    }

    public static class Kits
    {
        public const int Count = 3;
        public const float MaxHealth = 100f;

        static readonly AttackSpec[] s_AnchorCombo =
        {
            new AttackSpec(AttackStyle.SlashRight, 0.05f, 0.10f, 0.16f, 9f, 2.6f, 1.5f, 6f, 2f, 0.06f, 0.25f, 7f),
            new AttackSpec(AttackStyle.SlashLeft, 0.05f, 0.10f, 0.16f, 9f, 2.6f, 1.5f, 6f, 2f, 0.06f, 0.25f, 7f),
            new AttackSpec(AttackStyle.SlashDouble, 0.10f, 0.12f, 0.30f, 14f, 2.9f, 1.7f, 13f, 7f, 0.11f, 0.5f, 10f, HitFx.Heavy),
        };

        static readonly AttackSpec[] s_WebCombo =
        {
            new AttackSpec(AttackStyle.Jab, 0.03f, 0.08f, 0.12f, 6f, 2.2f, 1.3f, 4f, 1.5f, 0.05f, 0.2f, 6f),
            new AttackSpec(AttackStyle.Cross, 0.04f, 0.08f, 0.14f, 7f, 2.3f, 1.3f, 5f, 1.5f, 0.06f, 0.25f, 6f),
            new AttackSpec(AttackStyle.Kick, 0.08f, 0.12f, 0.26f, 12f, 2.7f, 1.6f, 15f, 9f, 0.12f, 0.55f, 9f, HitFx.Heavy),
        };

        static readonly AttackSpec[] s_RocketCombo =
        {
            new AttackSpec(AttackStyle.HammerSide, 0.16f, 0.12f, 0.24f, 15f, 3.0f, 1.9f, 14f, 5f, 0.11f, 0.5f, 5f),
            new AttackSpec(AttackStyle.HammerOver, 0.22f, 0.12f, 0.36f, 23f, 3.2f, 2.1f, 9f, 16f, 0.16f, 0.8f, 6f, HitFx.Heavy | HitFx.CutRopes),
        };

        public static AttackSpec[] Combo(KitId kit)
        {
            switch (kit)
            {
                case KitId.WebSlinger: return s_WebCombo;
                case KitId.RocketBreaker: return s_RocketCombo;
                default: return s_AnchorCombo;
            }
        }

        public static readonly AttackSpec Uppercut =
            new AttackSpec(AttackStyle.Uppercut, 0.05f, 0.14f, 0.34f, 12f, 3.0f, 2.0f, 4f, 16f, 0.14f, 0.7f, 5f, HitFx.Heavy | HitFx.CutRopes);

        /// <summary>Twin Anchor blades hit harder the faster you move: x1 at 8 m/s, up to x3 at ~52 m/s.</summary>
        public static float SpeedMultiplier(KitId kit, float speed)
        {
            switch (kit)
            {
                case KitId.TwinAnchor: return 1f + Mathf.Clamp((speed - 8f) / 22f, 0f, 2f);
                case KitId.WebSlinger: return 1f + Mathf.Clamp((speed - 10f) / 40f, 0f, 0.6f);
                default: return 1f + Mathf.Clamp((speed - 12f) / 50f, 0f, 0.4f);
            }
        }

        /// <summary>Damage taken multiplier (the heavy kit is armored).</summary>
        public static float DamageTaken(KitId kit) => kit == KitId.RocketBreaker ? 0.8f : 1f;

        public static float RunSpeed(KitId kit) => kit == KitId.RocketBreaker ? 8.5f : 9.5f;

        public static KitInfo Info(KitId kit)
        {
            switch (kit)
            {
                case KitId.WebSlinger:
                    return new KitInfo
                    {
                        Name = "웹 슬링어 슈트",
                        Tagline = "거미줄 스윙 · 벽 타기 · 격투 콤보",
                        Controls = new[]
                        {
                            "Q / E (누르고 있기) : 거미줄 스윙 — 놓으면 반동 점프",
                            "Space : 2단 점프 / 벽에서 벽점프",
                            "W로 벽에 붙으면 : 벽 타고 오르기",
                            "Shift : 웹 집(순간 돌진, 회피 무적)",
                            "좌클릭 : 잽-스트레이트-킥 콤보",
                            "우클릭 : 거미줄 사격 — 맞으면 끌어오고 둔화",
                        },
                        Mobility = 5, Power = 3, Toughness = 3,
                        Accent = Util.Hex("#E8344E"),
                    };
                case KitId.RocketBreaker:
                    return new KitInfo
                    {
                        Name = "로켓 브레이커",
                        Tagline = "제트팩 · 작살 · 대형 해머 (받는 피해 -20%)",
                        Controls = new[]
                        {
                            "Space (공중에서 누르고 있기) : 제트팩 비행",
                            "Q / E : 작살 — 벽이면 끌려가고, 적이면 끌어옴",
                            "Shift : 로켓 돌진 (부딪힌 적 날려버림)",
                            "좌클릭 : 해머 2연타",
                            "우클릭 (공중) : 내려찍기 — 높을수록 강함",
                            "우클릭 (지상, 누르고 떼기) : 차지 어퍼컷",
                        },
                        Mobility = 3, Power = 5, Toughness = 5,
                        Accent = Util.Hex("#FF9F1C"),
                    };
                default:
                    return new KitInfo
                    {
                        Name = "트윈 앵커 기어",
                        Tagline = "양손 와이어 · 가스 분사 · 쌍검 (속도 = 데미지)",
                        Controls = new[]
                        {
                            "Q / E (누르고 있기) : 왼쪽/오른쪽 앵커 발사, 와이어로 당겨짐",
                            "앵커 연결 중 Space : 가스 분사 가속",
                            "Shift : 가스 대시 (회피 무적)",
                            "좌클릭 : 쌍검 3연격 — 빠를수록 데미지 증가",
                            "우클릭 : 회전 베기 (가스 소모, 고속 돌진 공격)",
                            "가스는 땅에 있으면 빠르게 충전",
                        },
                        Mobility = 5, Power = 4, Toughness = 2,
                        Accent = Util.Hex("#2EC4B6"),
                    };
            }
        }

        static readonly Color[] s_PlayerColors =
        {
            Util.Hex("#2EC4B6"), Util.Hex("#E8344E"), Util.Hex("#FFBF1F"), Util.Hex("#7B5CFF"),
            Util.Hex("#4CD964"), Util.Hex("#FF6FB5"), Util.Hex("#3A86FF"), Util.Hex("#FF7A2F"),
        };

        public static Color PlayerColor(int index) => s_PlayerColors[((index % s_PlayerColors.Length) + s_PlayerColors.Length) % s_PlayerColors.Length];
    }
}
