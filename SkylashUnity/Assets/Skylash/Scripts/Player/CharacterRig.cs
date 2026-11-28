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

        /// <summary>Relaxed ready stance used when standing still.</summary>
        public static Pose Stance(KitId kit, float breath)
        {
            var p = new Pose
            {
                ShL = new Vector3(-12f, 0f, -12f), ShR = new Vector3(-12f, 0f, 12f),
                ElL = -35f, ElR = -35f, HipL = -6f, HipR = 4f, KnL = 10f, KnR = 6f, Crouch = 0.03f + breath * 0.01f,
            };
            switch (kit)
            {
                case KitId.TwinAnchor:
                    p.ShL = new Vector3(-20f, 0f, -24f); p.ShR = new Vector3(-20f, 0f, 24f); p.ElL = p.ElR = -30f; break;
                case KitId.WebSlinger:
                    p.ShL = new Vector3(-35f, 0f, -14f); p.ShR = new Vector3(-30f, 0f, 14f); p.ElL = p.ElR = -80f;
                    p.HipL = -14f; p.HipR = 10f; p.KnL = 24f; p.KnR = 18f; p.Crouch = 0.07f; p.Pitch = 6f; break;
                case KitId.RocketBreaker:
                    p.ShR = new Vector3(-22f, 0f, 16f); p.ElR = -78f; // hammer held upright in front
                    p.ShL = new Vector3(-10f, 0f, -20f); p.ElL = -25f; p.HipL = -8f; p.HipR = 8f; p.KnL = 12f; p.KnR = 10f; break;
            }
            p.ShL.z -= breath * 2f;
            p.ShR.z += breath * 2f;
            return p;
        }
    }

    /// <summary>
    /// Builds a stylized character from primitives (no assets) for one kit and player color. Used by
    /// PlayerVisual in game and by the title-screen showcase.
    /// </summary>
    public class CharacterRig
    {
        public Transform Model, Pelvis, Torso, Head;
        public Transform ShL, ShR, ElL, ElR, HandL, HandR, HipL, HipR, KnL, KnR;
        public Transform GearL, GearR;     // rope origins / jet nozzles
        public Transform TipL, TipR;       // weapon tips (trails)
        public Transform Tails, Scarf;     // cloth that sways (twin anchor)
        public TrailRenderer TrailL, TrailR;
        public readonly List<Renderer> Renderers = new List<Renderer>();
        public KitId Kit;
        public Color Main, Light;

        static readonly Color Steel = new Color(0.74f, 0.78f, 0.84f);
        static readonly Color DarkSteel = Util.Hex("#3A3F4A");
        static readonly Color Leather = Util.Hex("#4E3A2E");
        static readonly Color Khaki = Util.Hex("#D9CCB2");
        static readonly Color SuitDark = Util.Hex("#1C1D26");
        static readonly Color Helmet = Util.Hex("#2E323C");

        public static CharacterRig Build(Transform parent, KitId kit, Color main)
        {
            var r = new CharacterRig { Kit = kit, Main = main, Light = Color.Lerp(main, Color.white, 0.55f) };
            r.BuildBody();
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

        Mesh Cube => MaterialLib.CubeMesh;
        Mesh Sph => MaterialLib.SphereMesh;
        Mesh Cap => MaterialLib.CapsuleMesh;
        Mesh Cyl => MaterialLib.CylinderMesh;

        static Transform P(Transform parent, string n, Mesh m, Material mat, Vector3 pos, Vector3 scale, Vector3 euler = default)
            => MaterialLib.Part(parent, n, m, mat, pos, scale, euler);

        void BuildBody()
        {
            bool anchor = Kit == KitId.TwinAnchor, web = Kit == KitId.WebSlinger, heavy = Kit == KitId.RocketBreaker;
            Color main = Main;
            Color mainDark = new Color(main.r * 0.7f, main.g * 0.7f, main.b * 0.7f);
            var mMain = MaterialLib.NewLit(main, 0.45f);
            var mMainDark = MaterialLib.NewLit(mainDark, 0.4f);
            var mSteel = MaterialLib.NewLit(Steel, 0.8f);
            var mDarkSteel = MaterialLib.NewLit(DarkSteel, 0.55f);
            var mLeather = MaterialLib.NewLit(Leather, 0.25f);
            var mKhaki = MaterialLib.NewLit(Khaki, 0.15f);
            var mSuit = MaterialLib.NewLit(SuitDark, 0.5f);
            var mHelmet = MaterialLib.NewLit(Helmet, 0.6f);
            var mGlow = MaterialLib.NewGlow(Color.Lerp(main, Color.white, 0.45f), 2.6f);
            var mWhite = MaterialLib.NewGlow(Color.white, 1.8f);
            var mAmber = MaterialLib.NewGlow(Util.Hex("#FFB547"), 2.6f);

            Material chest = heavy ? mDarkSteel : mMain;
            Material belly = anchor ? mMainDark : web ? mSuit : mDarkSteel;
            Material upperArm = web ? mSuit : heavy ? mDarkSteel : mMain;
            Material foreArm = web ? mMain : heavy ? mMain : mMain;
            Material glove = web ? mMain : heavy ? mMain : mLeather;
            Material thigh = anchor ? mKhaki : web ? mSuit : mDarkSteel;
            Material shin = anchor ? mKhaki : web ? mMain : mDarkSteel;
            Material boot = anchor ? mLeather : web ? mMain : mDarkSteel;
            float bulk = heavy ? 1.22f : web ? 0.94f : 1f;

            Model = new GameObject("Model").transform;
            Pelvis = MaterialLib.Pivot(Model, "Pelvis", new Vector3(0, 0.95f, 0));
            P(Pelvis, "Hips", Cap, belly, new Vector3(0, 0.02f, 0), new Vector3(0.34f * bulk, 0.13f, 0.24f * bulk));
            P(Pelvis, "Belt", Cyl, anchor ? mLeather : heavy ? mSteel : mSuit, new Vector3(0, 0.07f, 0), new Vector3(0.38f * bulk, 0.035f, 0.28f * bulk));
            Torso = MaterialLib.Pivot(Pelvis, "Torso", new Vector3(0, 0.08f, 0));
            P(Torso, "Abdomen", Cap, belly, new Vector3(0, 0.14f, 0), new Vector3(0.33f * bulk, 0.16f, 0.24f * bulk));
            P(Torso, "Chest", Cap, chest, new Vector3(0, 0.38f, 0.01f), new Vector3(0.47f * bulk, 0.25f, 0.3f * bulk));
            P(Torso, "Neck", Cyl, web ? mMain : mHelmet, new Vector3(0, 0.57f, 0), new Vector3(0.12f, 0.05f, 0.12f));
            Head = MaterialLib.Pivot(Torso, "Head", new Vector3(0, 0.63f, 0));

            // ---- arms
            for (int s = 0; s < 2; s++)
            {
                bool left = s == 0;
                float x = left ? -1f : 1f;
                Transform sh = MaterialLib.Pivot(Torso, left ? "ShoulderL" : "ShoulderR", new Vector3(0.26f * x * bulk, 0.5f, 0));
                P(sh, "Delt", Sph, heavy ? mMain : chest, new Vector3(0, -0.02f, 0), Vector3.one * 0.17f * bulk);
                P(sh, "Upper", Cap, upperArm, new Vector3(0, -0.15f, 0), new Vector3(0.12f, 0.15f, 0.12f) * (heavy ? 1.15f : 1f));
                Transform el = MaterialLib.Pivot(sh, "Elbow", new Vector3(0, -0.3f, 0));
                P(el, "Fore", Cap, foreArm, new Vector3(0, -0.13f, 0), new Vector3(0.11f, 0.14f, 0.11f) * (heavy ? 1.15f : 1f));
                Transform hand = MaterialLib.Pivot(el, "Hand", new Vector3(0, -0.29f, 0));
                P(hand, "Glove", Cube, glove, Vector3.zero, new Vector3(0.1f, 0.11f, 0.11f) * (heavy ? 1.3f : 1f));
                if (heavy) P(el, "Gauntlet", Cube, mMain, new Vector3(0, -0.17f, 0), new Vector3(0.17f, 0.2f, 0.17f));
                if (web)
                {
                    P(el, "Shooter", Cyl, mSteel, new Vector3(0, -0.24f, 0), new Vector3(0.13f, 0.035f, 0.13f));
                    P(el, "ShooterGlow", Cyl, mWhite, new Vector3(0, -0.27f, 0), new Vector3(0.135f, 0.008f, 0.135f));
                }
                if (left) { ShL = sh; ElL = el; HandL = hand; } else { ShR = sh; ElR = el; HandR = hand; }
            }

            // ---- legs
            for (int s = 0; s < 2; s++)
            {
                bool left = s == 0;
                float x = left ? -1f : 1f;
                Transform hip = MaterialLib.Pivot(Pelvis, left ? "HipL" : "HipR", new Vector3(0.11f * x * bulk, -0.06f, 0));
                P(hip, "Thigh", Cap, thigh, new Vector3(0, -0.21f, 0), new Vector3(0.15f, 0.22f, 0.15f) * (heavy ? 1.12f : 1f));
                Transform kn = MaterialLib.Pivot(hip, "Knee", new Vector3(0, -0.43f, 0));
                P(kn, "Shin", Cap, shin, new Vector3(0, -0.19f, 0), new Vector3(0.13f, 0.2f, 0.13f) * (heavy ? 1.12f : 1f));
                P(kn, "Boot", Cube, boot, new Vector3(0, -0.37f, 0.04f), new Vector3(0.14f, 0.15f, 0.28f) * (heavy ? 1.15f : 1f));
                if (anchor) P(hip, "ThighStrap", Cyl, mLeather, new Vector3(0, -0.2f, 0), new Vector3(0.17f, 0.02f, 0.17f));
                if (heavy) P(kn, "KneePad", Cube, mMain, new Vector3(0, 0.02f, 0.07f), new Vector3(0.14f, 0.13f, 0.08f));
                if (left) { HipL = hip; KnL = kn; } else { HipR = hip; KnR = kn; }
            }

            switch (Kit)
            {
                case KitId.TwinAnchor: BuildAnchorGear(mMain, mMainDark, mSteel, mDarkSteel, mLeather, mHelmet, mGlow); break;
                case KitId.WebSlinger: BuildWebGear(mMain, mSuit, mWhite); break;
                default: BuildRocketGear(mMain, mSteel, mDarkSteel, mHelmet, mGlow, mAmber); break;
            }
        }

        void BuildAnchorGear(Material mMain, Material mMainDark, Material mSteel, Material mDarkSteel, Material mLeather, Material mHelmet, Material mGlow)
        {
            // head: pilot helmet with goggle visor
            P(Head, "Helmet", Sph, mHelmet, new Vector3(0, 0.13f, 0), new Vector3(0.3f, 0.33f, 0.31f));
            P(Head, "Goggles", Cube, mGlow, new Vector3(0, 0.15f, 0.13f), new Vector3(0.25f, 0.07f, 0.08f));
            P(Head, "Mask", Cube, mMainDark, new Vector3(0, 0.05f, 0.12f), new Vector3(0.2f, 0.08f, 0.07f));
            // harness crossing the chest
            P(Torso, "StrapL", Cube, mLeather, new Vector3(-0.05f, 0.33f, 0.155f), new Vector3(0.045f, 0.42f, 0.02f), new Vector3(0, 0, 28f));
            P(Torso, "StrapR", Cube, mLeather, new Vector3(0.05f, 0.33f, 0.155f), new Vector3(0.045f, 0.42f, 0.02f), new Vector3(0, 0, -28f));
            P(Torso, "Buckle", Cube, mSteel, new Vector3(0, 0.33f, 0.165f), new Vector3(0.07f, 0.07f, 0.02f));
            // scarf
            P(Torso, "ScarfRing", Cyl, mMainDark, new Vector3(0, 0.56f, 0), new Vector3(0.2f, 0.05f, 0.2f));
            Scarf = MaterialLib.Pivot(Torso, "Scarf", new Vector3(0, 0.56f, -0.09f));
            P(Scarf, "ScarfTail", Cube, mMainDark, new Vector3(0.03f, -0.16f, -0.02f), new Vector3(0.09f, 0.3f, 0.02f));
            // jacket tails
            Tails = MaterialLib.Pivot(Pelvis, "Tails", new Vector3(0, 0.08f, -0.12f));
            P(Tails, "TailL", Cube, mMain, new Vector3(-0.09f, -0.17f, 0), new Vector3(0.15f, 0.34f, 0.025f), new Vector3(0, 0, -6f));
            P(Tails, "TailR", Cube, mMain, new Vector3(0.09f, -0.17f, 0), new Vector3(0.15f, 0.34f, 0.025f), new Vector3(0, 0, 6f));
            // gear: hip units, gas canisters pointing back, blade magazines
            for (int s = 0; s < 2; s++)
            {
                float x = s == 0 ? -1f : 1f;
                P(Pelvis, "GearUnit", Cube, mDarkSteel, new Vector3(0.25f * x, 0.0f, 0.02f), new Vector3(0.09f, 0.15f, 0.2f));
                P(Pelvis, "Canister", Cyl, mSteel, new Vector3(0.24f * x, 0.08f, -0.2f), new Vector3(0.09f, 0.17f, 0.09f), new Vector3(90f, 0, 0));
                P(Pelvis, "Magazine", Cube, mSteel, new Vector3(0.3f * x, -0.17f, -0.06f), new Vector3(0.07f, 0.13f, 0.46f), new Vector3(12f, 0, 0));
                var g = MaterialLib.Pivot(Pelvis, "AnchorOut", new Vector3(0.26f * x, 0.0f, 0.13f));
                if (s == 0) GearL = g; else GearR = g;
            }
            TipL = Blade(HandL, mSteel, mGlow, mLeather);
            TipR = Blade(HandR, mSteel, mGlow, mLeather);
            TrailL = Trail(TipL, Light, 0.16f, 0.12f);
            TrailR = Trail(TipR, Light, 0.16f, 0.12f);
        }

        void BuildWebGear(Material mMain, Material mSuit, Material mWhite)
        {
            P(Head, "Mask", Sph, mMain, new Vector3(0, 0.13f, 0), new Vector3(0.29f, 0.33f, 0.3f));
            for (int s = 0; s < 2; s++)
            {
                float x = s == 0 ? -1f : 1f;
                // angled visor slits (not round lenses)
                P(Head, "EyeRim", Cube, mSuit, new Vector3(0.065f * x, 0.15f, 0.13f), new Vector3(0.13f, 0.05f, 0.04f), new Vector3(0, -14f * x, 14f * x));
                P(Head, "Eye", Cube, mWhite, new Vector3(0.065f * x, 0.15f, 0.139f), new Vector3(0.11f, 0.022f, 0.035f), new Vector3(0, -14f * x, 14f * x));
                P(Torso, "Chevron", Cube, mWhite, new Vector3(0.05f * x, 0.43f, 0.16f), new Vector3(0.15f, 0.028f, 0.02f), new Vector3(0, 0, 32f * x));
                P(Torso, "SidePanel", Cube, mSuit, new Vector3(0.2f * x, 0.33f, 0f), new Vector3(0.06f, 0.32f, 0.22f));
            }
            P(Torso, "Spine", Cube, mSuit, new Vector3(0, 0.34f, -0.14f), new Vector3(0.06f, 0.4f, 0.03f));
            GearL = HandL; GearR = HandR;
            TipL = HandL; TipR = HandR;
            TrailL = Trail(HandL, Light, 0.14f, 0.1f);
            TrailR = Trail(HandR, Light, 0.14f, 0.1f);
        }

        void BuildRocketGear(Material mMain, Material mSteel, Material mDarkSteel, Material mHelmet, Material mGlow, Material mAmber)
        {
            P(Head, "Helm", Sph, mDarkSteel, new Vector3(0, 0.13f, 0), new Vector3(0.34f, 0.35f, 0.34f));
            P(Head, "VisorH", Cube, mGlow, new Vector3(0, 0.16f, 0.15f), new Vector3(0.24f, 0.05f, 0.06f));
            P(Head, "VisorV", Cube, mGlow, new Vector3(0, 0.1f, 0.162f), new Vector3(0.05f, 0.1f, 0.04f));
            P(Head, "Crest", Cube, mMain, new Vector3(0, 0.31f, -0.02f), new Vector3(0.05f, 0.1f, 0.3f));
            P(Torso, "ChestPlate", Cube, mMain, new Vector3(0, 0.4f, 0.15f), new Vector3(0.4f, 0.24f, 0.09f));
            P(Torso, "AbPlate", Cube, mSteel, new Vector3(0, 0.15f, 0.12f), new Vector3(0.28f, 0.08f, 0.06f));
            P(Torso, "AbPlate2", Cube, mSteel, new Vector3(0, 0.05f, 0.11f), new Vector3(0.26f, 0.07f, 0.06f));
            P(ShL, "Pauldron", Sph, mMain, new Vector3(-0.02f, 0.05f, 0), new Vector3(0.32f, 0.22f, 0.32f));
            P(ShR, "Pauldron", Sph, mMain, new Vector3(0.02f, 0.05f, 0), new Vector3(0.32f, 0.22f, 0.32f));
            // jetpack
            P(Torso, "PackHousing", Cube, mDarkSteel, new Vector3(0, 0.36f, -0.21f), new Vector3(0.36f, 0.38f, 0.14f));
            for (int s = 0; s < 2; s++)
            {
                float x = s == 0 ? -1f : 1f;
                P(Torso, "Tank", Cyl, mSteel, new Vector3(0.12f * x, 0.36f, -0.3f), new Vector3(0.15f, 0.2f, 0.15f));
                var noz = P(Torso, "Nozzle", Cyl, mDarkSteel, new Vector3(0.12f * x, 0.1f, -0.3f), new Vector3(0.13f, 0.06f, 0.13f));
                P(Torso, "NozzleGlow", Cyl, mAmber, new Vector3(0.12f * x, 0.04f, -0.3f), new Vector3(0.11f, 0.012f, 0.11f));
                if (s == 0) GearL = noz; else GearR = noz;
            }
            // hammer
            var grip = MaterialLib.Pivot(HandR, "Grip", Vector3.zero);
            grip.localRotation = Quaternion.Euler(-70f, 0, 0);
            P(grip, "Handle", Cyl, mDarkSteel, new Vector3(0, -0.42f, 0), new Vector3(0.06f, 0.52f, 0.06f));
            P(grip, "Wrap", Cyl, MaterialLib.NewLit(Leather, 0.2f), new Vector3(0, -0.08f, 0), new Vector3(0.075f, 0.12f, 0.075f));
            P(grip, "HeadCore", Cyl, mSteel, new Vector3(0, -0.92f, 0), new Vector3(0.34f, 0.36f, 0.34f), new Vector3(0, 0, 90f));
            P(grip, "HeadBand", Cyl, mGlow, new Vector3(0, -0.92f, 0), new Vector3(0.36f, 0.07f, 0.36f), new Vector3(0, 0, 90f));
            P(grip, "HeadCapL", Cyl, mDarkSteel, new Vector3(-0.37f, -0.92f, 0), new Vector3(0.38f, 0.03f, 0.38f), new Vector3(0, 0, 90f));
            P(grip, "HeadCapR", Cyl, mDarkSteel, new Vector3(0.37f, -0.92f, 0), new Vector3(0.38f, 0.03f, 0.38f), new Vector3(0, 0, 90f));
            TipR = MaterialLib.Pivot(grip, "Tip", new Vector3(0, -0.92f, 0));
            TrailR = Trail(TipR, Light, 0.5f, 0.16f);
            TipL = HandL;
        }

        static Transform Blade(Transform hand, Material steel, Material glow, Material leather)
        {
            var grip = MaterialLib.Pivot(hand, "BladeGrip", Vector3.zero);
            grip.localRotation = Quaternion.Euler(-60f, 0, 0);
            MaterialLib.Part(grip, "Hilt", MaterialLib.CubeMesh, leather, new Vector3(0, -0.04f, 0), new Vector3(0.045f, 0.14f, 0.045f));
            MaterialLib.Part(grip, "Guard", MaterialLib.CubeMesh, steel, new Vector3(0, -0.12f, 0), new Vector3(0.1f, 0.025f, 0.05f));
            MaterialLib.Part(grip, "Blade", MaterialLib.CubeMesh, steel, new Vector3(0, -0.58f, 0), new Vector3(0.055f, 0.9f, 0.014f));
            MaterialLib.Part(grip, "Edge", MaterialLib.CubeMesh, glow, new Vector3(0.03f, -0.58f, 0), new Vector3(0.012f, 0.86f, 0.018f));
            return MaterialLib.Pivot(grip, "Tip", new Vector3(0, -1.0f, 0));
        }

        static TrailRenderer Trail(Transform at, Color c, float width, float time)
        {
            var go = new GameObject("Trail");
            go.transform.SetParent(at, false);
            var t = go.AddComponent<TrailRenderer>();
            t.sharedMaterial = MaterialLib.NewAdditive(MaterialLib.White);
            t.time = time;
            t.widthMultiplier = width;
            t.widthCurve = AnimationCurve.Linear(0, 1, 1, 0.1f);
            t.minVertexDistance = 0.05f;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(c, 1) },
                      new[] { new GradientAlphaKey(0.9f, 0), new GradientAlphaKey(0f, 1) });
            t.colorGradient = g;
            t.emitting = false;
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return t;
        }

        public void ApplyPose(Pose p)
        {
            Pelvis.localPosition = new Vector3(0f, 0.95f - p.Crouch, 0f);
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

        /// <summary>Cloth sway for the jacket tails and scarf (0 = hanging, 1 = streaming behind).</summary>
        public void ApplyCloth(float stream, float flutter)
        {
            if (Tails != null) Tails.localRotation = Quaternion.Euler(Mathf.Lerp(8f, 70f, stream) + flutter * 6f, 0f, 0f);
            if (Scarf != null) Scarf.localRotation = Quaternion.Euler(Mathf.Lerp(10f, 85f, stream) + flutter * 10f, flutter * 8f, 0f);
        }
    }
}
