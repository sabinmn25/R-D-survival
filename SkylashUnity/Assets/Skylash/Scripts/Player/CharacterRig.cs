using System.Collections.Generic;
using UnityEngine;

namespace Skylash
{
    /// <summary>Joint angles for the procedural rig (degrees; shoulders are x swing, y, z raise).</summary>
    public struct Pose
    {
        public Vector3 ShL, ShR;
        public float ElL, ElR, HipL, HipR, KnL, KnR, Twist, Pitch, Crouch;

        public static Pose Lerp(Pose a, Pose b, float t)
        {
            return new Pose
            {
                ShL = Vector3.Lerp(a.ShL, b.ShL, t), ShR = Vector3.Lerp(a.ShR, b.ShR, t),
                ElL = Mathf.Lerp(a.ElL, b.ElL, t), ElR = Mathf.Lerp(a.ElR, b.ElR, t),
                HipL = Mathf.Lerp(a.HipL, b.HipL, t), HipR = Mathf.Lerp(a.HipR, b.HipR, t),
                KnL = Mathf.Lerp(a.KnL, b.KnL, t), KnR = Mathf.Lerp(a.KnR, b.KnR, t),
                Twist = Mathf.Lerp(a.Twist, b.Twist, t), Pitch = Mathf.Lerp(a.Pitch, b.Pitch, t),
                Crouch = Mathf.Lerp(a.Crouch, b.Crouch, t),
            };
        }

        /// <summary>Ready stance for a weapon (and gear) when standing still.</summary>
        public static Pose Stance(WeaponId weapon, GearId gear, float breath)
        {
            var p = new Pose
            {
                ShL = new Vector3(-14f, 0f, -14f), ShR = new Vector3(-14f, 0f, 14f),
                ElL = -40f, ElR = -40f, HipL = -10f, HipR = 8f, KnL = 16f, KnR = 10f, Crouch = 0.05f + breath * 0.012f, Pitch = 4f,
            };
            switch (weapon)
            {
                case WeaponId.Blades:
                    p.ShL = new Vector3(-22f, 0f, -28f); p.ShR = new Vector3(-22f, 0f, 28f); p.ElL = p.ElR = -34f; break;
                case WeaponId.Lance:
                    p.ShR = new Vector3(-8f, 0f, 12f); p.ElR = -78f;     // lance carried level, pointing ahead
                    p.ShL = new Vector3(-36f, 0f, -6f); p.ElL = -70f; p.Twist = 14f; break;
                case WeaponId.Hammer:
                    p.ShR = new Vector3(-22f, 0f, 16f); p.ElR = -78f;    // hammer held upright
                    p.ShL = new Vector3(-10f, 0f, -20f); p.ElL = -25f; p.HipL = -12f; p.HipR = 10f; break;
            }
            if (gear == GearId.Web) { p.Crouch += 0.03f; p.KnL += 8f; p.KnR += 8f; p.Pitch += 4f; }
            p.ShL.z -= breath * 2f;
            p.ShR.z += breath * 2f;
            return p;
        }
    }

    /// <summary>
    /// Stylized character built from procedural meshes (lofted torso, tapered limbs, rounded armor) for one
    /// gear outfit, weapon and player color. Used by PlayerVisual in game and by the title-screen showcase.
    /// Art notes: graphite base suit, one strong player color, one emissive accent line; silhouettes are what
    /// tell the gear apart at 50 m (coat tails + hip rig vs. sleek suit).
    /// </summary>
    public class CharacterRig
    {
        public Transform Model, Pelvis, Torso, Head;
        public Transform ShL, ShR, ElL, ElR, HandL, HandR, HipL, HipR, KnL, KnR;
        public Transform GearL, GearR;     // rope origins
        public Transform TipL, TipR;       // weapon tips (trails)
        public Transform Tails, Scarf;     // cloth that sways
        public TrailRenderer TrailL, TrailR;
        public readonly List<Renderer> Renderers = new List<Renderer>();
        public GearId Gear;
        public WeaponId Weapon;
        public Color Main, Light;

        static readonly Color Graphite = Util.Hex("#262A33");
        static readonly Color Graphite2 = Util.Hex("#3A404C");
        static readonly Color Steel = Util.Hex("#C9CFD8");
        static readonly Color Leather = Util.Hex("#4A3A30");
        static readonly Color Bone = Util.Hex("#E9E1D3");

        public static CharacterRig Build(Transform parent, GearId gear, WeaponId weapon, Color main)
        {
            var r = new CharacterRig { Gear = gear, Weapon = weapon, Main = main, Light = Color.Lerp(main, Color.white, 0.55f) };
            r.BuildBody();
            r.BuildWeapon();
            r.Model.SetParent(parent, false);
            foreach (var mr in r.Model.GetComponentsInChildren<MeshRenderer>(true))
            {
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.Renderers.Add(mr);
            }
            return r;
        }

        public void Destroy()
        {
            if (Model != null) Object.Destroy(Model.gameObject);
        }

        static Transform P(Transform parent, string n, Mesh m, Material mat, Vector3 pos, Vector3 scale, Vector3 euler = default)
            => MaterialLib.Part(parent, n, m, mat, pos, scale, euler);

        static readonly Vector3 One = Vector3.one;

        Material m_Main, m_MainDark, m_Base, m_Base2, m_Steel, m_Leather, m_Glow, m_White, m_Bone;

        void BuildBody()
        {
            bool anchor = Gear == GearId.Anchor;
            m_Main = MaterialLib.NewLit(Main, 0.4f);
            m_MainDark = MaterialLib.NewLit(new Color(Main.r * 0.62f, Main.g * 0.62f, Main.b * 0.62f), 0.35f);
            m_Base = MaterialLib.NewLit(Graphite, 0.45f);
            m_Base2 = MaterialLib.NewLit(Graphite2, 0.5f);
            m_Steel = MaterialLib.NewLit(Steel, 0.85f);
            m_Leather = MaterialLib.NewLit(Leather, 0.25f);
            m_Bone = MaterialLib.NewLit(Bone, 0.3f);
            m_Glow = MaterialLib.NewGlow(Color.Lerp(Main, Color.white, 0.4f), 2.8f);
            m_White = MaterialLib.NewGlow(Color.white, 2f);

            float slim = anchor ? 1f : 0.95f;
            Model = new GameObject("Model").transform;
            Pelvis = MaterialLib.Pivot(Model, "Pelvis", new Vector3(0, 0.96f, 0));

            // hips + torso: lofted, chest pushed forward, waist pinched
            P(Pelvis, "Hips", MeshGen.Loft(new[] { -0.13f, -0.06f, 0.04f, 0.12f }, new[] { 0.12f, 0.17f, 0.175f, 0.155f }, new[] { 0.1f, 0.125f, 0.13f, 0.115f }, new[] { 0f, 0f, 0.005f, 0.005f }), anchor ? m_Bone : m_Base, Vector3.zero, One * slim);
            Torso = MaterialLib.Pivot(Pelvis, "Torso", new Vector3(0, 0.08f, 0));
            Material torsoMat = m_Main;
            P(Torso, "Torso", MeshGen.Loft(
                new[] { 0f, 0.1f, 0.24f, 0.36f, 0.46f, 0.53f, 0.58f },
                new[] { 0.15f, 0.155f, 0.195f, 0.225f, 0.215f, 0.17f, 0.075f },
                new[] { 0.11f, 0.115f, 0.135f, 0.145f, 0.13f, 0.1f, 0.06f },
                new[] { 0f, 0.008f, 0.022f, 0.022f, 0.01f, -0.005f, -0.01f }), torsoMat, Vector3.zero, new Vector3(slim, 1f, slim));
            P(Torso, "Neck", MeshGen.Limb(0.1f, 0.055f, 0.06f), anchor ? m_Base : m_Main, new Vector3(0, 0.63f, 0), One);
            Head = MaterialLib.Pivot(Torso, "Head", new Vector3(0, 0.6f, 0));

            // arms
            for (int s = 0; s < 2; s++)
            {
                bool left = s == 0;
                float x = left ? -1f : 1f;
                Transform sh = MaterialLib.Pivot(Torso, left ? "ShoulderL" : "ShoulderR", new Vector3(0.215f * x * slim, 0.47f, 0));
                P(sh, "Delt", MeshGen.RoundedBox(new Vector3(0.15f, 0.13f, 0.15f), 0.065f), anchor ? m_Main : m_Main, new Vector3(0.012f * x, -0.02f, 0), One);
                P(sh, "Upper", MeshGen.Limb(0.29f, 0.06f, 0.05f), anchor ? m_Base : m_Base, Vector3.zero, One);
                Transform el = MaterialLib.Pivot(sh, "Elbow", new Vector3(0, -0.29f, 0));
                P(el, "Fore", MeshGen.Limb(0.26f, 0.052f, 0.042f), anchor ? m_Base2 : m_Main, Vector3.zero, One);
                Transform hand = MaterialLib.Pivot(el, "Hand", new Vector3(0, -0.28f, 0));
                P(hand, "Glove", MeshGen.RoundedBox(new Vector3(0.085f, 0.1f, 0.1f), 0.035f), anchor ? m_Leather : m_Base, new Vector3(0, -0.02f, 0.005f), One);
                if (!anchor)
                {
                    P(el, "Shooter", MeshGen.Limb(0.06f, 0.058f, 0.058f), m_Steel, new Vector3(0, -0.19f, 0), One);
                    P(el, "ShooterGlow", MeshGen.Limb(0.012f, 0.06f, 0.06f), m_White, new Vector3(0, -0.215f, 0), One);
                }
                else P(el, "Cuff", MeshGen.Limb(0.05f, 0.056f, 0.056f), m_Main, new Vector3(0, -0.2f, 0), One);
                if (left) { ShL = sh; ElL = el; HandL = hand; } else { ShR = sh; ElR = el; HandR = hand; }
            }

            // legs
            for (int s = 0; s < 2; s++)
            {
                bool left = s == 0;
                float x = left ? -1f : 1f;
                Transform hip = MaterialLib.Pivot(Pelvis, left ? "HipL" : "HipR", new Vector3(0.095f * x, -0.07f, 0));
                P(hip, "Thigh", MeshGen.Limb(0.43f, 0.083f, 0.058f), anchor ? m_Bone : m_Main, Vector3.zero, One);
                Transform kn = MaterialLib.Pivot(hip, "Knee", new Vector3(0, -0.43f, 0));
                P(kn, "Shin", MeshGen.Limb(0.41f, 0.06f, 0.045f), anchor ? m_Leather : m_Base, Vector3.zero, One);
                P(kn, "Boot", MeshGen.RoundedBox(new Vector3(0.11f, 0.1f, 0.27f), 0.045f), anchor ? m_Leather : m_Base, new Vector3(0, -0.44f, 0.045f), One);
                P(kn, "KneeGuard", MeshGen.RoundedBox(new Vector3(0.1f, 0.12f, 0.06f), 0.03f), anchor ? m_Base2 : m_Base2, new Vector3(0, -0.02f, 0.055f), One);
                if (anchor) P(hip, "ThighStrap", MeshGen.Limb(0.035f, 0.088f, 0.085f), m_Leather, new Vector3(0, -0.17f, 0), One);
                if (left) { HipL = hip; KnL = kn; } else { HipR = hip; KnR = kn; }
            }

            if (anchor) BuildAnchorOutfit();
            else BuildWebOutfit();
        }

        /// <summary>Scout coat with tails, cross harness, hip-mounted anchor rig and gas cylinders, pilot helmet.</summary>
        void BuildAnchorOutfit()
        {
            // helmet + visor + short crest
            P(Head, "Helmet", MeshGen.Loft(new[] { -0.02f, 0.06f, 0.15f, 0.22f, 0.27f }, new[] { 0.085f, 0.112f, 0.118f, 0.1f, 0.05f }, new[] { 0.1f, 0.125f, 0.13f, 0.11f, 0.055f }, new[] { 0.01f, 0.012f, 0.005f, -0.005f, -0.012f }), m_Base, new Vector3(0, 0.02f, 0), One);
            P(Head, "Visor", MeshGen.RoundedBox(new Vector3(0.2f, 0.05f, 0.06f), 0.022f), m_Glow, new Vector3(0, 0.15f, 0.105f), One);
            P(Head, "Jaw", MeshGen.RoundedBox(new Vector3(0.15f, 0.07f, 0.07f), 0.03f), m_MainDark, new Vector3(0, 0.05f, 0.095f), One);
            P(Head, "Crest", MeshGen.RoundedBox(new Vector3(0.025f, 0.06f, 0.18f), 0.012f), m_Main, new Vector3(0, 0.27f, -0.02f), One);
            // collar + scarf
            P(Torso, "Collar", MeshGen.Limb(0.07f, 0.11f, 0.09f), m_MainDark, new Vector3(0, 0.62f, -0.005f), One);
            Scarf = MaterialLib.Pivot(Torso, "Scarf", new Vector3(0.03f, 0.58f, -0.1f));
            P(Scarf, "ScarfA", MeshGen.RoundedBox(new Vector3(0.09f, 0.22f, 0.02f), 0.008f), m_MainDark, new Vector3(0, -0.1f, 0), One);
            P(Scarf, "ScarfB", MeshGen.RoundedBox(new Vector3(0.075f, 0.2f, 0.018f), 0.008f), m_MainDark, new Vector3(0.02f, -0.28f, -0.01f), One, new Vector3(8f, 0, 6f));
            // harness
            P(Torso, "StrapL", MeshGen.RoundedBox(new Vector3(0.04f, 0.46f, 0.018f), 0.008f), m_Leather, new Vector3(-0.05f, 0.3f, 0.152f), One, new Vector3(0, 0, 27f));
            P(Torso, "StrapR", MeshGen.RoundedBox(new Vector3(0.04f, 0.46f, 0.018f), 0.008f), m_Leather, new Vector3(0.05f, 0.3f, 0.152f), One, new Vector3(0, 0, -27f));
            P(Torso, "Buckle", MeshGen.RoundedBox(new Vector3(0.06f, 0.06f, 0.025f), 0.01f), m_Steel, new Vector3(0, 0.3f, 0.16f), One);
            P(Pelvis, "Belt", MeshGen.Limb(0.05f, 0.18f, 0.18f), m_Leather, new Vector3(0, 0.09f, 0), new Vector3(1f, 1f, 0.75f));
            // coat tails
            Tails = MaterialLib.Pivot(Pelvis, "Tails", new Vector3(0, 0.08f, -0.12f));
            P(Tails, "TailL", MeshGen.RoundedBox(new Vector3(0.15f, 0.46f, 0.02f), 0.01f), m_Main, new Vector3(-0.08f, -0.23f, 0), One, new Vector3(0, 0, -5f));
            P(Tails, "TailR", MeshGen.RoundedBox(new Vector3(0.15f, 0.46f, 0.02f), 0.01f), m_Main, new Vector3(0.08f, -0.23f, 0), One, new Vector3(0, 0, 5f));
            // anchor rig: hip units, cylinders, launch nozzles
            for (int s = 0; s < 2; s++)
            {
                float x = s == 0 ? -1f : 1f;
                P(Pelvis, "RigUnit", MeshGen.RoundedBox(new Vector3(0.09f, 0.15f, 0.24f), 0.03f), m_Base2, new Vector3(0.23f * x, -0.01f, 0.02f), One);
                P(Pelvis, "RigStripe", MeshGen.RoundedBox(new Vector3(0.092f, 0.02f, 0.2f), 0.008f), m_Glow, new Vector3(0.235f * x, 0.035f, 0.02f), One);
                P(Pelvis, "Cylinder", MeshGen.Limb(0.42f, 0.045f, 0.045f), m_Steel, new Vector3(0.2f * x, 0.1f, -0.12f), One, new Vector3(-62f, 0, 0));
                P(Pelvis, "Nozzle", MeshGen.Limb(0.08f, 0.03f, 0.04f), m_Base, new Vector3(0.24f * x, -0.02f, 0.15f), One, new Vector3(-90f, 0, 0));
                var g = MaterialLib.Pivot(Pelvis, "AnchorOut", new Vector3(0.24f * x, -0.02f, 0.2f));
                if (s == 0) GearL = g; else GearR = g;
            }
        }

        /// <summary>Sleek two-tone suit, visor slits, glowing chest chevron, wrist web shooters.</summary>
        void BuildWebOutfit()
        {
            P(Head, "Mask", MeshGen.Loft(new[] { -0.02f, 0.06f, 0.15f, 0.22f, 0.26f }, new[] { 0.08f, 0.105f, 0.112f, 0.095f, 0.04f }, new[] { 0.095f, 0.12f, 0.125f, 0.105f, 0.045f }, new[] { 0.012f, 0.014f, 0.006f, -0.004f, -0.01f }), m_Main, new Vector3(0, 0.02f, 0), One);
            for (int s = 0; s < 2; s++)
            {
                float x = s == 0 ? -1f : 1f;
                P(Head, "EyeRim", MeshGen.RoundedBox(new Vector3(0.09f, 0.04f, 0.03f), 0.012f), m_Base, new Vector3(0.05f * x, 0.15f, 0.108f), One, new Vector3(0, -16f * x, 12f * x));
                P(Head, "Eye", MeshGen.RoundedBox(new Vector3(0.075f, 0.016f, 0.03f), 0.006f), m_White, new Vector3(0.05f * x, 0.15f, 0.116f), One, new Vector3(0, -16f * x, 12f * x));
                P(Torso, "Chevron", MeshGen.RoundedBox(new Vector3(0.14f, 0.022f, 0.02f), 0.008f), m_White, new Vector3(0.048f * x, 0.4f, 0.148f), One, new Vector3(0, 0, 30f * x));
                P(Torso, "SidePanel", MeshGen.RoundedBox(new Vector3(0.05f, 0.36f, 0.2f), 0.02f), m_Base, new Vector3(0.19f * x, 0.24f, 0f), One, new Vector3(0, 0, -6f * x));
            }
            P(Torso, "Spine", MeshGen.RoundedBox(new Vector3(0.05f, 0.46f, 0.03f), 0.012f), m_Base, new Vector3(0, 0.3f, -0.125f), One);
            P(Torso, "SpineGlow", MeshGen.RoundedBox(new Vector3(0.012f, 0.4f, 0.012f), 0.005f), m_Glow, new Vector3(0, 0.3f, -0.142f), One);
            P(Pelvis, "Belt", MeshGen.Limb(0.04f, 0.175f, 0.175f), m_Base2, new Vector3(0, 0.09f, 0), new Vector3(1f, 1f, 0.74f));
            GearL = HandL; GearR = HandR;
        }

        void BuildWeapon()
        {
            switch (Weapon)
            {
                case WeaponId.Blades:
                {
                    var edge = MaterialLib.NewGlow(Color.Lerp(Arsenal.Weapon(WeaponId.Blades).Accent, Color.white, 0.35f), 2.6f);
                    TipL = BuildBlade(HandL, edge);
                    TipR = BuildBlade(HandR, edge);
                    TrailL = MakeTrail(TipL, Arsenal.Weapon(WeaponId.Blades).Accent, 0.18f, 0.12f);
                    TrailR = MakeTrail(TipR, Arsenal.Weapon(WeaponId.Blades).Accent, 0.18f, 0.12f);
                    break;
                }
                case WeaponId.Lance:
                {
                    var glow = MaterialLib.NewGlow(Color.Lerp(Arsenal.Weapon(WeaponId.Lance).Accent, Color.white, 0.3f), 2.6f);
                    var grip = MaterialLib.Pivot(HandR, "LanceGrip", Vector3.zero);
                    P(grip, "Shaft", MeshGen.Limb(2.1f, 0.028f, 0.024f), m_Base2, new Vector3(0, 0.45f, 0), One);
                    P(grip, "Vamplate", MeshGen.Cone(0.16f, 0.095f), m_Steel, new Vector3(0, -0.12f, 0), new Vector3(1f, -1f, 1f));
                    P(grip, "Tip", MeshGen.Cone(0.62f, 0.05f), m_Steel, new Vector3(0, -1.62f, 0), One);
                    P(grip, "TipGlow", MeshGen.Limb(0.5f, 0.012f, 0.004f), glow, new Vector3(0, -1.66f, 0.04f), One);
                    P(grip, "Ring", MeshGen.Limb(0.03f, 0.036f, 0.036f), glow, new Vector3(0, -1.6f, 0), One);
                    TipR = MaterialLib.Pivot(grip, "Tip", new Vector3(0, -2.2f, 0));
                    TipL = HandL;
                    TrailR = MakeTrail(TipR, Arsenal.Weapon(WeaponId.Lance).Accent, 0.22f, 0.14f);
                    break;
                }
                default:
                {
                    var glow = MaterialLib.NewGlow(Color.Lerp(Arsenal.Weapon(WeaponId.Hammer).Accent, Color.white, 0.2f), 2.8f);
                    var grip = MaterialLib.Pivot(HandR, "HammerGrip", Vector3.zero);
                    grip.localRotation = Quaternion.Euler(-70f, 0, 0);
                    P(grip, "Handle", MeshGen.Limb(1.05f, 0.032f, 0.03f), m_Base2, new Vector3(0, 0.14f, 0), One);
                    P(grip, "Wrap", MeshGen.Limb(0.16f, 0.038f, 0.038f), m_Leather, new Vector3(0, 0.08f, 0), One);
                    P(grip, "Head", MeshGen.RoundedBox(new Vector3(0.6f, 0.3f, 0.3f), 0.07f), m_Steel, new Vector3(0, -0.92f, 0), One);
                    P(grip, "Core", MeshGen.RoundedBox(new Vector3(0.18f, 0.31f, 0.31f), 0.04f), glow, new Vector3(0, -0.92f, 0), One);
                    P(grip, "FaceL", MeshGen.RoundedBox(new Vector3(0.05f, 0.34f, 0.34f), 0.02f), m_Base, new Vector3(-0.3f, -0.92f, 0), One);
                    P(grip, "FaceR", MeshGen.RoundedBox(new Vector3(0.05f, 0.34f, 0.34f), 0.02f), m_Base, new Vector3(0.3f, -0.92f, 0), One);
                    TipR = MaterialLib.Pivot(grip, "Tip", new Vector3(0, -0.92f, 0));
                    TipL = HandL;
                    TrailR = MakeTrail(TipR, Arsenal.Weapon(WeaponId.Hammer).Accent, 0.55f, 0.16f);
                    break;
                }
            }
        }

        Transform BuildBlade(Transform hand, Material edge)
        {
            var grip = MaterialLib.Pivot(hand, "BladeGrip", Vector3.zero);
            grip.localRotation = Quaternion.Euler(-60f, 0, 0);
            P(grip, "Hilt", MeshGen.Limb(0.16f, 0.022f, 0.02f), m_Leather, new Vector3(0, 0.05f, 0), One);
            P(grip, "Guard", MeshGen.RoundedBox(new Vector3(0.09f, 0.025f, 0.04f), 0.01f), m_Steel, new Vector3(0, -0.11f, 0), One);
            P(grip, "Blade", MeshGen.Blade(0.95f, 0.075f, 0.014f), m_Steel, new Vector3(0, -0.12f, 0), One);
            P(grip, "Edge", MeshGen.RoundedBox(new Vector3(0.008f, 0.72f, 0.016f), 0.003f), edge, new Vector3(0.036f, -0.48f, 0), One);
            return MaterialLib.Pivot(grip, "Tip", new Vector3(0, -1.04f, 0));
        }

        static TrailRenderer MakeTrail(Transform at, Color c, float width, float time)
        {
            var go = new GameObject("Trail");
            go.transform.SetParent(at, false);
            var t = go.AddComponent<TrailRenderer>();
            t.sharedMaterial = MaterialLib.NewAdditive(MaterialLib.White);
            t.time = time;
            t.widthMultiplier = width;
            t.widthCurve = AnimationCurve.Linear(0, 1, 1, 0.1f);
            t.minVertexDistance = 0.04f;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(c, 0.4f), new GradientColorKey(c, 1) },
                      new[] { new GradientAlphaKey(0.95f, 0), new GradientAlphaKey(0f, 1) });
            t.colorGradient = g;
            t.emitting = false;
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return t;
        }

        public void ApplyPose(Pose p)
        {
            Pelvis.localPosition = new Vector3(0f, 0.96f - p.Crouch, 0f);
            Torso.localRotation = Quaternion.Euler(p.Pitch * 0.4f, p.Twist, 0f);
            Head.localRotation = Quaternion.Euler(-p.Pitch * 0.3f, -p.Twist * 0.5f, 0f);
            ShL.localRotation = Quaternion.Euler(p.ShL);
            ShR.localRotation = Quaternion.Euler(p.ShR);
            ElL.localRotation = Quaternion.Euler(p.ElL, 0f, 0f);
            ElR.localRotation = Quaternion.Euler(p.ElR, 0f, 0f);
            HipL.localRotation = Quaternion.Euler(p.HipL, 0f, 0f);
            HipR.localRotation = Quaternion.Euler(p.HipR, 0f, 0f);
            KnL.localRotation = Quaternion.Euler(p.KnL, 0f, 0f);
            KnR.localRotation = Quaternion.Euler(p.KnR, 0f, 0f);
        }

        /// <summary>Cloth sway for coat tails and scarf (0 = hanging, 1 = streaming behind).</summary>
        public void ApplyCloth(float stream, float flutter)
        {
            if (Tails != null) Tails.localRotation = Quaternion.Euler(Mathf.Lerp(6f, 72f, stream) + flutter * 6f, 0f, 0f);
            if (Scarf != null) Scarf.localRotation = Quaternion.Euler(Mathf.Lerp(12f, 86f, stream) + flutter * 10f, flutter * 8f, 0f);
        }
    }
}
