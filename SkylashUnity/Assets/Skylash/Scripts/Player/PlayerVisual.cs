using System.Collections.Generic;
using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// Procedural character: built from primitives at runtime and animated by code on every peer, from replicated
    /// state (position, move flags, rope anchors) plus attack RPCs. Also draws ropes and movement effects.
    /// </summary>
    public class PlayerVisual : MonoBehaviour
    {
        PlayerNet m_Net;
        KitId m_BuiltKit = (KitId)255;
        int m_BuiltColor = -1;

        Transform m_Model, m_Pelvis, m_Torso, m_Head;
        Transform m_ShL, m_ShR, m_ElL, m_ElR, m_HandL, m_HandR;
        Transform m_HipL, m_HipR, m_KnL, m_KnR;
        Transform m_GearL, m_GearR;            // rope origins / nozzles
        Transform m_TipL, m_TipR;              // weapon tips
        TrailRenderer m_TrailL, m_TrailR, m_BodyTrail;
        readonly LineRenderer[] m_Lines = new LineRenderer[2];
        readonly List<Renderer> m_Renderers = new List<Renderer>();
        readonly List<Color> m_BaseColors = new List<Color>();
        AudioSource m_Loop;
        float m_LoopVol;

        // animation state
        Vector3 m_LastPos, m_EstVel;
        float m_RunPhase, m_SpinAngle;
        float m_Pitch, m_Roll;
        float m_AttackStart = -9f, m_AttackDur = 0.3f;
        AttackStyle m_AttackStyle;
        float m_FlashUntil, m_ShakeUntil, m_HitReact;
        bool m_Flashing;
        float m_Squash;
        bool m_Hidden;
        float m_ShowAt = -1f;
        byte m_PrevFlags;
        bool m_PrevGrounded = true;
        float m_AirMinVy;
        Vector3 m_LastKnock = Vector3.up;

        readonly bool[] m_RopeOn = new bool[2];
        readonly float[] m_RopeFire = new float[2];
        readonly float[] m_RopeTravel = new float[2];
        readonly float[] m_RopeRetract = new float[2];
        readonly bool[] m_RopeArrived = new bool[2];
        readonly Vector3[] m_RopeEnd = new Vector3[2];
        static readonly Vector3[] s_Pts = new Vector3[14];

        struct Pose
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
        }

        Pose m_Current;

        public void Bind(PlayerNet net)
        {
            m_Net = net;
            m_LastPos = transform.position;
        }

        // ------------------------------------------------------------------ construction

        public void Rebuild()
        {
            if (m_Net == null) return;
            KitId kit = m_Net.KitValue;
            int color = m_Net.ColorIndex.Value;
            if (kit == m_BuiltKit && color == m_BuiltColor && m_Model != null) return;
            m_BuiltKit = kit;
            m_BuiltColor = color;

            if (m_Model != null) Destroy(m_Model.gameObject);
            for (int i = 0; i < 2; i++) if (m_Lines[i] != null) Destroy(m_Lines[i].gameObject);
            if (m_BodyTrail != null) Destroy(m_BodyTrail.gameObject);
            m_Renderers.Clear();
            m_BaseColors.Clear();

            MaterialLib.Init();
            Color main = Kits.PlayerColor(color);
            Color dark = Color.Lerp(main, new Color(0.08f, 0.09f, 0.12f), 0.78f);
            Color light = Color.Lerp(main, Color.white, 0.55f);
            Color steel = new Color(0.78f, 0.82f, 0.88f);

            Material mMain = MaterialLib.NewLit(main, 0.45f);
            Material mDark = MaterialLib.NewLit(dark, 0.3f);
            Material mLight = MaterialLib.NewLit(light, 0.35f);
            Material mSteel = MaterialLib.NewLit(steel, 0.85f);
            Material mGlow = MaterialLib.NewGlow(Color.Lerp(main, Color.white, 0.35f), 2.5f);
            Material mWhiteGlow = MaterialLib.NewGlow(Color.white, 1.6f);

            Mesh cube = MaterialLib.CubeMesh, sph = MaterialLib.SphereMesh, cap = MaterialLib.CapsuleMesh, cyl = MaterialLib.CylinderMesh;

            bool heavy = kit == KitId.RocketBreaker;
            bool web = kit == KitId.WebSlinger;
            Material limbMat = web ? mMain : mDark;
            Material torsoMat = heavy ? mDark : mMain;

            m_Model = MaterialLib.Pivot(transform, "Model", Vector3.zero);
            m_Pelvis = MaterialLib.Pivot(m_Model, "Pelvis", new Vector3(0, 0.95f, 0));
            MaterialLib.Part(m_Pelvis, "Hips", cube, mDark, Vector3.zero, new Vector3(0.34f, 0.2f, 0.22f));
            m_Torso = MaterialLib.Pivot(m_Pelvis, "Torso", new Vector3(0, 0.08f, 0));
            float bulk = heavy ? 1.18f : 1f;
            MaterialLib.Part(m_Torso, "Chest", cap, torsoMat, new Vector3(0, 0.3f, 0), new Vector3(0.42f * bulk, 0.33f, 0.28f * bulk));
            MaterialLib.Part(m_Torso, "Plate", cube, heavy ? mMain : mLight, new Vector3(0, 0.4f, 0.13f * bulk), new Vector3(0.3f * bulk, 0.2f, 0.06f));
            m_Head = MaterialLib.Pivot(m_Torso, "Head", new Vector3(0, 0.62f, 0));
            MaterialLib.Part(m_Head, "Skull", sph, web ? mMain : mLight, new Vector3(0, 0.13f, 0), new Vector3(0.34f, 0.36f, 0.34f));
            if (web)
            {
                MaterialLib.Part(m_Head, "EyeL", cube, mWhiteGlow, new Vector3(-0.075f, 0.15f, 0.15f), new Vector3(0.1f, 0.06f, 0.04f), new Vector3(0, 0, -15f));
                MaterialLib.Part(m_Head, "EyeR", cube, mWhiteGlow, new Vector3(0.075f, 0.15f, 0.15f), new Vector3(0.1f, 0.06f, 0.04f), new Vector3(0, 0, 15f));
                MaterialLib.Part(m_Torso, "Emblem", cube, mDark, new Vector3(0, 0.42f, 0.15f), new Vector3(0.12f, 0.12f, 0.04f), new Vector3(0, 0, 45f));
            }
            else
            {
                MaterialLib.Part(m_Head, "Visor", cube, mGlow, new Vector3(0, 0.15f, 0.15f), new Vector3(0.27f, 0.08f, 0.06f));
            }

            BuildArm(true, limbMat, web ? mDark : mMain, cap, sph);
            BuildArm(false, limbMat, web ? mDark : mMain, cap, sph);
            BuildLeg(true, web ? mMain : mDark, web ? mDark : mLight, cap, cube);
            BuildLeg(false, web ? mMain : mDark, web ? mDark : mLight, cap, cube);

            m_TipL = m_TipR = null;
            m_TrailL = m_TrailR = null;
            switch (kit)
            {
                case KitId.TwinAnchor:
                {
                    // gas canisters on the hips + back unit
                    m_GearL = MaterialLib.Part(m_Pelvis, "CanisterL", cyl, mSteel, new Vector3(-0.27f, -0.02f, -0.02f), new Vector3(0.12f, 0.24f, 0.12f), new Vector3(90f, 0, 0));
                    m_GearR = MaterialLib.Part(m_Pelvis, "CanisterR", cyl, mSteel, new Vector3(0.27f, -0.02f, -0.02f), new Vector3(0.12f, 0.24f, 0.12f), new Vector3(90f, 0, 0));
                    MaterialLib.Part(m_Pelvis, "Unit", cube, mDark, new Vector3(0, 0.02f, -0.15f), new Vector3(0.3f, 0.16f, 0.12f));
                    MaterialLib.Part(m_Torso, "Strap", cube, mDark, new Vector3(0, 0.28f, 0.145f), new Vector3(0.06f, 0.4f, 0.02f), new Vector3(0, 0, 30f));
                    m_TipL = Blade(m_HandL, mSteel);
                    m_TipR = Blade(m_HandR, mSteel);
                    m_TrailL = Trail(m_TipL, light, 0.16f, 0.12f);
                    m_TrailR = Trail(m_TipR, light, 0.16f, 0.12f);
                    break;
                }
                case KitId.WebSlinger:
                {
                    MaterialLib.Part(m_ElL, "ShooterL", cyl, mSteel, new Vector3(0, -0.24f, 0), new Vector3(0.14f, 0.04f, 0.14f));
                    MaterialLib.Part(m_ElR, "ShooterR", cyl, mSteel, new Vector3(0, -0.24f, 0), new Vector3(0.14f, 0.04f, 0.14f));
                    m_GearL = m_HandL;
                    m_GearR = m_HandR;
                    m_TipL = m_HandL;
                    m_TipR = m_HandR;
                    m_TrailL = Trail(m_HandL, light, 0.14f, 0.1f);
                    m_TrailR = Trail(m_HandR, light, 0.14f, 0.1f);
                    break;
                }
                default:
                {
                    // jetpack + hammer
                    MaterialLib.Part(m_Torso, "Pack", cube, mSteel, new Vector3(0, 0.32f, -0.22f), new Vector3(0.4f, 0.46f, 0.2f));
                    m_GearL = MaterialLib.Part(m_Torso, "NozzleL", cyl, mDark, new Vector3(-0.12f, 0.06f, -0.25f), new Vector3(0.13f, 0.08f, 0.13f));
                    m_GearR = MaterialLib.Part(m_Torso, "NozzleR", cyl, mDark, new Vector3(0.12f, 0.06f, -0.25f), new Vector3(0.13f, 0.08f, 0.13f));
                    MaterialLib.Part(m_ShL, "PadL", cube, mMain, new Vector3(0, 0.02f, 0), new Vector3(0.24f, 0.12f, 0.24f));
                    MaterialLib.Part(m_ShR, "PadR", cube, mMain, new Vector3(0, 0.02f, 0), new Vector3(0.24f, 0.12f, 0.24f));
                    var grip = MaterialLib.Pivot(m_HandR, "Grip", Vector3.zero);
                    grip.localRotation = Quaternion.Euler(-70f, 0, 0);
                    MaterialLib.Part(grip, "Handle", cyl, mDark, new Vector3(0, -0.45f, 0), new Vector3(0.07f, 0.55f, 0.07f));
                    MaterialLib.Part(grip, "HammerHead", cube, mSteel, new Vector3(0, -0.95f, 0), new Vector3(0.62f, 0.34f, 0.34f));
                    MaterialLib.Part(grip, "HammerBand", cube, mGlow, new Vector3(0, -0.95f, 0), new Vector3(0.18f, 0.36f, 0.36f));
                    m_TipR = MaterialLib.Pivot(grip, "Tip", new Vector3(0, -0.95f, 0));
                    m_TrailR = Trail(m_TipR, light, 0.45f, 0.16f);
                    m_TipL = m_HandL;
                    break;
                }
            }

            // ropes
            Color ropeColor = kit == KitId.WebSlinger ? new Color(0.96f, 0.97f, 1f) : new Color(0.25f, 0.27f, 0.3f);
            float ropeWidth = kit == KitId.WebSlinger ? 0.05f : kit == KitId.RocketBreaker ? 0.07f : 0.035f;
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("Rope" + i);
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = MaterialLib.NewEffect(MaterialLib.White);
                lr.useWorldSpace = true;
                lr.widthMultiplier = ropeWidth;
                lr.positionCount = s_Pts.Length;
                lr.startColor = lr.endColor = ropeColor;
                lr.numCapVertices = 2;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.enabled = false;
                m_Lines[i] = lr;
            }

            // speed streak behind the body
            {
                var go = new GameObject("SpeedTrail");
                go.transform.SetParent(m_Pelvis, false);
                go.transform.localPosition = new Vector3(0, 0.25f, 0);
                m_BodyTrail = go.AddComponent<TrailRenderer>();
                m_BodyTrail.sharedMaterial = MaterialLib.NewEffect(MaterialLib.SoftCircle);
                m_BodyTrail.time = 0.35f;
                m_BodyTrail.widthMultiplier = 0.5f;
                m_BodyTrail.widthCurve = AnimationCurve.Linear(0, 1, 1, 0);
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(light, 0), new GradientColorKey(main, 1) },
                          new[] { new GradientAlphaKey(0.45f, 0), new GradientAlphaKey(0f, 1) });
                m_BodyTrail.colorGradient = g;
                m_BodyTrail.emitting = false;
                m_BodyTrail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            if (m_Loop == null)
            {
                m_Loop = Sfx.CreateLoop(gameObject, null, true);
            }
            AudioClip loopClip = kit == KitId.RocketBreaker ? Sfx.JetLoop : kit == KitId.TwinAnchor ? Sfx.GasLoop : null;
            if (m_Loop.clip != loopClip)
            {
                m_Loop.clip = loopClip;
                if (loopClip != null) m_Loop.Play(); else m_Loop.Stop();
            }

            foreach (var r in m_Model.GetComponentsInChildren<MeshRenderer>(true))
            {
                m_Renderers.Add(r);
                m_BaseColors.Add(r.sharedMaterial.HasProperty("_Color") ? r.sharedMaterial.color : Color.white);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            m_Hidden = m_Net.Dead.Value; // e.g. joining while this player is dead: stay hidden until respawn
            m_Model.gameObject.SetActive(!m_Hidden);
            m_Current = default;
        }

        void BuildArm(bool left, Material upper, Material lower, Mesh cap, Mesh sph)
        {
            float s = left ? -1f : 1f;
            Transform sh = MaterialLib.Pivot(m_Torso, left ? "ShoulderL" : "ShoulderR", new Vector3(0.27f * s, 0.55f, 0));
            MaterialLib.Part(sh, "Upper", cap, upper, new Vector3(0, -0.16f, 0), new Vector3(0.13f, 0.17f, 0.13f));
            Transform el = MaterialLib.Pivot(sh, "Elbow", new Vector3(0, -0.32f, 0));
            MaterialLib.Part(el, "Fore", cap, lower, new Vector3(0, -0.14f, 0), new Vector3(0.12f, 0.15f, 0.12f));
            Transform hand = MaterialLib.Pivot(el, "Hand", new Vector3(0, -0.31f, 0));
            MaterialLib.Part(hand, "Fist", sph, lower, Vector3.zero, Vector3.one * 0.13f);
            if (left) { m_ShL = sh; m_ElL = el; m_HandL = hand; }
            else { m_ShR = sh; m_ElR = el; m_HandR = hand; }
        }

        void BuildLeg(bool left, Material upper, Material lower, Mesh cap, Mesh cube)
        {
            float s = left ? -1f : 1f;
            Transform hip = MaterialLib.Pivot(m_Pelvis, left ? "HipL" : "HipR", new Vector3(0.11f * s, -0.07f, 0));
            MaterialLib.Part(hip, "Thigh", cap, upper, new Vector3(0, -0.21f, 0), new Vector3(0.16f, 0.22f, 0.16f));
            Transform kn = MaterialLib.Pivot(hip, "Knee", new Vector3(0, -0.43f, 0));
            MaterialLib.Part(kn, "Shin", cap, upper, new Vector3(0, -0.2f, 0), new Vector3(0.14f, 0.21f, 0.14f));
            MaterialLib.Part(kn, "Foot", cube, lower, new Vector3(0, -0.41f, 0.05f), new Vector3(0.13f, 0.09f, 0.27f));
            if (left) { m_HipL = hip; m_KnL = kn; }
            else { m_HipR = hip; m_KnR = kn; }
        }

        static Transform Blade(Transform hand, Material steel)
        {
            var grip = MaterialLib.Pivot(hand, "BladeGrip", Vector3.zero);
            grip.localRotation = Quaternion.Euler(-60f, 0, 0);
            MaterialLib.Part(grip, "Blade", MaterialLib.CubeMesh, steel, new Vector3(0, -0.5f, 0), new Vector3(0.05f, 0.95f, 0.025f));
            return MaterialLib.Pivot(grip, "Tip", new Vector3(0, -0.95f, 0));
        }

        static TrailRenderer Trail(Transform at, Color c, float width, float time)
        {
            var go = new GameObject("Trail");
            go.transform.SetParent(at, false);
            var t = go.AddComponent<TrailRenderer>();
            t.sharedMaterial = MaterialLib.NewEffect(MaterialLib.White);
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

        // ------------------------------------------------------------------ events

        public void PlayAttack(AttackStyle style, float duration)
        {
            m_AttackStyle = style;
            m_AttackStart = Time.time;
            m_AttackDur = Mathf.Max(0.1f, duration);
        }

        public void OnHit(Vector3 knockback, bool heavy)
        {
            m_FlashUntil = Time.time + (heavy ? 0.1f : 0.07f);
            m_ShakeUntil = Time.time + (heavy ? 0.16f : 0.1f);
            m_HitReact = heavy ? 1.4f : 1f;
            if (knockback.sqrMagnitude > 0.01f) m_LastKnock = knockback;
        }

        public void OnHealthChanged(float prev, float now) { }

        public void OnSlamLanded() => m_Squash = 0.4f;

        public void OnDied()
        {
            if (m_Model == null) return;
            Vector3 center = transform.position + Vector3.up;
            Color c = m_Net.PlayerColor;
            Vector3 knock = m_LastKnock.sqrMagnitude > 0.01f ? m_LastKnock : Vector3.up * 5f;

            // break the body into physical debris
            foreach (var r in m_Renderers)
            {
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null) continue;
                var go = new GameObject("Debris");
                go.layer = Layers.Debris;
                go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                go.transform.localScale = r.transform.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = r.sharedMaterial;
                go.AddComponent<BoxCollider>();
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 0.5f;
                rb.AddForce(knock * Random.Range(0.4f, 0.9f) + Random.insideUnitSphere * 7f + Vector3.up * 3f, ForceMode.VelocityChange);
                rb.AddTorque(Random.insideUnitSphere * 15f, ForceMode.VelocityChange);
                Destroy(go, Random.Range(3.5f, 5f));
            }
            FX.Burst(center, c, 40, 24f);
            FX.Smoke(center, 10, 3f, new Color(0.3f, 0.3f, 0.32f, 0.5f));
            FX.Ring(center, 6f, new Color(1f, 1f, 1f, 0.8f));
            Sfx.Play(SfxId.Death, center, 1f);
            m_Hidden = true;
            m_Model.gameObject.SetActive(false);
            for (int i = 0; i < 2; i++) { if (m_Lines[i] != null) m_Lines[i].enabled = false; m_RopeOn[i] = false; m_RopeRetract[i] = 0f; }
            if (m_BodyTrail != null) { m_BodyTrail.emitting = false; m_BodyTrail.Clear(); }
        }

        public void OnRespawned()
        {
            m_ShowAt = Time.time + (m_Net.Simulates ? 0.1f : 0.35f); // wait for the teleport to replicate before showing
        }

        // ------------------------------------------------------------------ per frame

        void LateUpdate()
        {
            if (m_Net == null || !m_Net.IsSpawned || m_Model == null) return;
            float realDt = Time.deltaTime;
            float dt = m_Net.IsLocalHuman ? realDt * HitStop.Scale : realDt;

            if (m_Hidden && m_ShowAt > 0f && Time.time >= m_ShowAt && !m_Net.Dead.Value)
            {
                m_Hidden = false;
                m_ShowAt = -1f;
                m_Model.gameObject.SetActive(true);
                if (m_BodyTrail != null) m_BodyTrail.Clear();
                FX.Ring(transform.position + Vector3.up, 4f, new Color(m_Net.PlayerColor.r, m_Net.PlayerColor.g, m_Net.PlayerColor.b, 0.8f));
                FX.GroundRing(transform.position, 5f, m_Net.PlayerColor);
                m_LastPos = transform.position;
            }
            if (m_Hidden || m_Net.Dead.Value)
            {
                m_LastPos = transform.position;
                if (m_Loop != null) m_Loop.volume = 0f;
                return;
            }

            // ---- velocity (exact for the owner, estimated for remote players)
            Vector3 vel;
            if (m_Net.Simulates) vel = m_Net.Motor.Velocity;
            else
            {
                Vector3 raw = realDt > 0.0001f ? (transform.position - m_LastPos) / realDt : m_EstVel;
                if (raw.sqrMagnitude > 90f * 90f) raw = m_EstVel; // teleport
                m_EstVel = Util.Damp(m_EstVel, raw, 14f, realDt);
                vel = m_EstVel;
            }
            m_LastPos = transform.position;

            byte flags = m_Net.Flags.Value;
            bool grounded = (flags & MoveFlags.Grounded) != 0;
            bool boosting = (flags & MoveFlags.Boosting) != 0;
            bool climbing = (flags & MoveFlags.WallClimb) != 0;
            bool slamming = (flags & MoveFlags.Slamming) != 0;
            bool spinning = (flags & MoveFlags.Spinning) != 0;
            bool charging = (flags & MoveFlags.Charging) != 0;
            bool stunned = (flags & MoveFlags.Stunned) != 0;
            KitId kit = m_Net.KitValue;

            DetectEvents(flags, grounded, vel);

            Vector3 local = transform.InverseTransformDirection(vel);
            float flatSpeed = Util.Flat(vel).magnitude;
            byte ropeMask = m_Net.RopeMask.Value;
            bool roped = (ropeMask & 3) != 0;

            // ---- base locomotion pose
            Pose p = default;
            float t = Time.time;
            if (climbing)
            {
                float c = Mathf.Sin(t * 12f);
                p.ShL = new Vector3(-155f + c * 25f, 0, -10f);
                p.ShR = new Vector3(-155f - c * 25f, 0, 10f);
                p.ElL = p.ElR = -30f;
                p.HipL = -40f - c * 25f; p.HipR = -40f + c * 25f;
                p.KnL = 70f; p.KnR = 70f;
                p.Pitch = -5f;
            }
            else if (grounded)
            {
                m_RunPhase += flatSpeed * dt * 1.25f;
                float amp = Mathf.Clamp01(flatSpeed / 9f) * 48f;
                float s = Mathf.Sin(m_RunPhase);
                p.HipL = s * amp; p.HipR = -s * amp;
                p.KnL = Mathf.Max(0f, Mathf.Sin(m_RunPhase + 1.4f)) * amp * 1.5f + 5f;
                p.KnR = Mathf.Max(0f, Mathf.Sin(m_RunPhase + 1.4f + Mathf.PI)) * amp * 1.5f + 5f;
                p.ShL = new Vector3(-s * amp * 0.9f, 0, -8f);
                p.ShR = new Vector3(s * amp * 0.9f, 0, 8f);
                p.ElL = p.ElR = -25f - amp * 0.6f;
                p.Crouch = Mathf.Abs(Mathf.Cos(m_RunPhase)) * 0.05f * (amp / 48f) - Mathf.Sin(t * 2f) * 0.008f;
                p.Twist = s * amp * 0.25f;
            }
            else
            {
                // airborne
                float fall = Mathf.Clamp(-vel.y / 20f, -1f, 1f);
                p.HipL = -30f; p.HipR = -10f + fall * 15f;
                p.KnL = 55f; p.KnR = 30f;
                p.ShL = new Vector3(-30f, 0, -45f - fall * 20f);
                p.ShR = new Vector3(-30f, 0, 45f + fall * 20f);
                p.ElL = p.ElR = -30f;
                if ((boosting || roped) && flatSpeed > 10f && kit == KitId.TwinAnchor)
                {
                    // gear flight pose: blades swept back, legs together
                    p.ShL = new Vector3(40f, 0, -55f); p.ShR = new Vector3(40f, 0, 55f);
                    p.ElL = p.ElR = -10f;
                    p.HipL = p.HipR = 15f; p.KnL = p.KnR = 25f;
                }
                if (boosting && kit == KitId.RocketBreaker)
                {
                    p.HipL = 10f; p.HipR = 5f; p.KnL = 20f; p.KnR = 30f;
                    p.ShL = new Vector3(20f, 0, -35f); p.ShR = new Vector3(20f, 0, 35f);
                }
            }
            if (slamming)
            {
                p.HipL = p.HipR = -70f; p.KnL = p.KnR = 100f;
                p.ShL = new Vector3(-200f, 0, -10f); p.ShR = new Vector3(-200f, 0, 10f);
                p.ElL = p.ElR = -10f;
            }
            if (charging)
            {
                p.ShL = new Vector3(50f, 0, -30f); p.ShR = new Vector3(-80f, 0, 30f);
                p.HipL = -50f; p.HipR = 30f; p.KnL = 60f; p.KnR = 40f;
                p.Pitch = 10f;
            }
            if (m_Net.Simulates && m_Net.Combat.ChargingUppercut)
            {
                float c = m_Net.Combat.UppercutCharge01;
                p.Crouch = 0.12f + c * 0.1f;
                p.ShR = new Vector3(25f + c * 20f, 0, 20f);
                p.ElR = -60f;
                p.Twist = 25f + c * 15f;
                p.KnL = p.KnR = 50f; p.HipL = p.HipR = -35f;
            }

            // ---- attack override
            float at = (Time.time - m_AttackStart) / m_AttackDur;
            bool attacking = at >= 0f && at <= 1f;
            bool striking = attacking && at > 0.2f && at < 0.62f;
            if (attacking)
            {
                AttackPoses(m_AttackStyle, out Pose wind, out Pose strike, p);
                Pose ap;
                if (at < 0.28f) ap = Pose.Lerp(p, wind, Smooth(at / 0.28f));
                else if (at < 0.5f) ap = Pose.Lerp(wind, strike, 1f - Mathf.Pow(1f - (at - 0.28f) / 0.22f, 3f));
                else ap = Pose.Lerp(strike, p, Smooth((at - 0.5f) / 0.5f));
                p = ap;
            }
            if (m_TrailL != null) m_TrailL.emitting = striking || spinning;
            if (m_TrailR != null) m_TrailR.emitting = striking || spinning;

            // ---- hit reaction
            m_HitReact = Mathf.Max(0f, m_HitReact - realDt * 5f);
            if (stunned || m_HitReact > 0f)
            {
                float h = Mathf.Max(m_HitReact, stunned ? 0.6f : 0f);
                p.Pitch -= 28f * h;
                p.ShL.z -= 30f * h; p.ShR.z += 30f * h;
            }

            m_Current = Pose.Lerp(m_Current, p, 1f - Mathf.Exp(-(attacking ? 45f : 18f) * dt)); // snappy strikes, soft locomotion
            ApplyPose(m_Current);

            // arms reaching for web lines
            if (kit == KitId.WebSlinger)
            {
                if ((ropeMask & 1) != 0) AimArm(m_ShL, m_ElL, m_Net.Simulates ? m_Net.Motor.Ropes[0].Anchor : m_Net.RopeA.Value);
                if ((ropeMask & 2) != 0) AimArm(m_ShR, m_ElR, m_Net.Simulates ? m_Net.Motor.Ropes[1].Anchor : m_Net.RopeB.Value);
            }

            // ---- whole-body lean / spin
            float tPitch, tRoll;
            if (grounded && !climbing)
            {
                tPitch = Mathf.Clamp(local.z * 1.3f, -12f, 25f);
                tRoll = Mathf.Clamp(-local.x * 1.6f, -20f, 20f);
            }
            else if (climbing)
            {
                tPitch = -8f; tRoll = 0f;
            }
            else
            {
                tPitch = Mathf.Clamp(local.z * 0.9f - vel.y * 0.5f, -25f, 55f);
                tRoll = Mathf.Clamp(-local.x * 1.2f, -35f, 35f);
                if (roped)
                {
                    Vector3 anchor = (ropeMask & 1) != 0 ? (m_Net.Simulates ? m_Net.Motor.Ropes[0].Anchor : m_Net.RopeA.Value)
                                                        : (m_Net.Simulates ? m_Net.Motor.Ropes[1].Anchor : m_Net.RopeB.Value);
                    Vector3 ropeLocal = transform.InverseTransformDirection((anchor - (transform.position + Vector3.up)).normalized);
                    tRoll += Mathf.Clamp(-ropeLocal.x * 30f, -30f, 30f);
                }
            }
            if (charging) tPitch = 40f;
            if (slamming) tPitch = 25f;
            m_Pitch = Util.Damp(m_Pitch, tPitch, 10f, dt);
            m_Roll = Util.Damp(m_Roll, tRoll, 10f, dt);

            Quaternion rot = Quaternion.Euler(m_Pitch, 0f, m_Roll);
            if (spinning)
            {
                m_SpinAngle += 1500f * dt;
                rot = rot * Quaternion.Euler(0f, m_SpinAngle, 0f);
            }
            else m_SpinAngle = 0f;
            m_Model.localRotation = rot;

            // squash & stretch + hit shake
            m_Squash = Mathf.MoveTowards(m_Squash, 0f, realDt * 2.2f);
            float sq = m_Squash;
            m_Model.localScale = new Vector3(1f + sq * 0.35f, 1f - sq * 0.5f, 1f + sq * 0.35f);
            m_Model.localPosition = Time.time < m_ShakeUntil ? Random.insideUnitSphere * 0.09f : Vector3.zero;

            UpdateFlash();
            UpdateRopes(kit, ropeMask, dt);
            UpdateEffects(kit, boosting, vel, flatSpeed, realDt);
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        void ApplyPose(Pose p)
        {
            m_Pelvis.localPosition = new Vector3(0f, 0.95f - p.Crouch, 0f);
            m_Torso.localRotation = Quaternion.Euler(p.Pitch * 0.4f, p.Twist, 0f);
            m_Head.localRotation = Quaternion.Euler(-p.Pitch * 0.3f, -p.Twist * 0.5f, 0f);
            m_ShL.localRotation = Quaternion.Euler(p.ShL);
            m_ShR.localRotation = Quaternion.Euler(p.ShR);
            m_ElL.localRotation = Quaternion.Euler(p.ElL, 0f, 0f);
            m_ElR.localRotation = Quaternion.Euler(p.ElR, 0f, 0f);
            m_HipL.localRotation = Quaternion.Euler(p.HipL, 0f, 0f);
            m_HipR.localRotation = Quaternion.Euler(p.HipR, 0f, 0f);
            m_KnL.localRotation = Quaternion.Euler(p.KnL, 0f, 0f);
            m_KnR.localRotation = Quaternion.Euler(p.KnR, 0f, 0f);
        }

        static void AimArm(Transform shoulder, Transform elbow, Vector3 target)
        {
            Vector3 dir = (target - shoulder.position).normalized;
            Quaternion parent = shoulder.parent.rotation;
            Vector3 armDown = parent * Vector3.down;
            shoulder.rotation = Quaternion.FromToRotation(armDown, dir) * parent;
            elbow.localRotation = Quaternion.identity;
        }

        /// <summary>Key poses for each attack (windup and strike). Angles: shoulder (x swing, y, z raise sideways).</summary>
        static void AttackPoses(AttackStyle style, out Pose wind, out Pose strike, Pose basePose)
        {
            wind = basePose;
            strike = basePose;
            switch (style)
            {
                case AttackStyle.SlashRight:
                    wind.ShR = new Vector3(-150f, 0, 50f); wind.ElR = -40f; wind.Twist = 35f;
                    strike.ShR = new Vector3(-55f, 0, -45f); strike.ElR = -5f; strike.Twist = -40f;
                    wind.ShL = strike.ShL = new Vector3(20f, 0, -40f);
                    break;
                case AttackStyle.SlashLeft:
                    wind.ShL = new Vector3(-150f, 0, -50f); wind.ElL = -40f; wind.Twist = -35f;
                    strike.ShL = new Vector3(-55f, 0, 45f); strike.ElL = -5f; strike.Twist = 40f;
                    wind.ShR = strike.ShR = new Vector3(20f, 0, 40f);
                    break;
                case AttackStyle.SlashDouble:
                    wind.ShL = new Vector3(-170f, 0, -35f); wind.ShR = new Vector3(-170f, 0, 35f); wind.ElL = wind.ElR = -50f;
                    wind.Pitch = -15f;
                    strike.ShL = new Vector3(-35f, 0, 25f); strike.ShR = new Vector3(-35f, 0, -25f); strike.ElL = strike.ElR = 0f;
                    strike.Pitch = 30f;
                    break;
                case AttackStyle.Jab:
                    wind.ShL = new Vector3(-60f, 0, 0f); wind.ElL = -110f; wind.Twist = 10f;
                    strike.ShL = new Vector3(-90f, 0, 8f); strike.ElL = 0f; strike.Twist = -25f;
                    wind.ShR = strike.ShR = new Vector3(-50f, 0, 10f); wind.ElR = strike.ElR = -110f;
                    break;
                case AttackStyle.Cross:
                    wind.ShR = new Vector3(-60f, 0, 0f); wind.ElR = -110f; wind.Twist = -10f;
                    strike.ShR = new Vector3(-92f, 0, -8f); strike.ElR = 0f; strike.Twist = 30f;
                    wind.ShL = strike.ShL = new Vector3(-50f, 0, -10f); wind.ElL = strike.ElL = -110f;
                    break;
                case AttackStyle.Kick:
                    wind.HipR = -40f; wind.KnR = 100f; wind.Pitch = -5f;
                    strike.HipR = -105f; strike.KnR = 0f; strike.Pitch = -22f; strike.Twist = 15f;
                    wind.ShL = strike.ShL = new Vector3(-30f, 0, -60f); wind.ShR = strike.ShR = new Vector3(-10f, 0, 60f);
                    break;
                case AttackStyle.HammerSide:
                    wind.ShR = new Vector3(-90f, 0, 120f); wind.ElR = -20f; wind.Twist = 65f;
                    strike.ShR = new Vector3(-90f, 0, -45f); strike.ElR = 0f; strike.Twist = -55f;
                    wind.ShL = strike.ShL = new Vector3(-40f, 0, -30f);
                    break;
                case AttackStyle.HammerOver:
                    wind.ShL = new Vector3(-200f, 0, -15f); wind.ShR = new Vector3(-200f, 0, 15f); wind.ElL = wind.ElR = -40f;
                    wind.Pitch = -25f;
                    strike.ShL = new Vector3(-45f, 0, 10f); strike.ShR = new Vector3(-45f, 0, -10f); strike.ElL = strike.ElR = 0f;
                    strike.Pitch = 35f; strike.Crouch = 0.12f;
                    break;
                case AttackStyle.Uppercut:
                    wind.ShR = new Vector3(25f, 0, 25f); wind.ElR = -60f; wind.Twist = 30f; wind.Crouch = 0.2f;
                    wind.KnL = wind.KnR = 60f; wind.HipL = wind.HipR = -40f;
                    strike.ShR = new Vector3(-190f, 0, 0f); strike.ElR = 0f; strike.Twist = -25f; strike.Crouch = -0.05f; strike.Pitch = -15f;
                    break;
                case AttackStyle.Spin:
                    wind.ShL = strike.ShL = new Vector3(-10f, 0, -88f);
                    wind.ShR = strike.ShR = new Vector3(-10f, 0, 88f);
                    wind.ElL = wind.ElR = strike.ElL = strike.ElR = 0f;
                    wind.HipL = strike.HipL = -30f; wind.KnL = strike.KnL = 60f;
                    break;
            }
        }

        void UpdateFlash()
        {
            bool flash = Time.time < m_FlashUntil;
            if (flash == m_Flashing) return;
            m_Flashing = flash;
            for (int i = 0; i < m_Renderers.Count; i++)
            {
                var r = m_Renderers[i];
                if (r == null) continue;
                if (flash) MaterialLib.TintWithEmission(r, Color.white, new Color(1f, 1f, 1f) * 1.2f);
                else r.SetPropertyBlock(null);
            }
        }

        void DetectEvents(byte flags, bool grounded, Vector3 vel)
        {
            byte rising = (byte)(flags & ~m_PrevFlags);
            m_PrevFlags = flags;

            if ((rising & MoveFlags.Dodging) != 0)
            {
                Sfx.Play(SfxId.Dash, transform.position + Vector3.up, m_Net.IsLocalHuman ? 0.75f : 0.6f);
                FX.Ring(transform.position + Vector3.up, 2.6f, new Color(1f, 1f, 1f, 0.55f));
            }

            if (!grounded) m_AirMinVy = Mathf.Min(m_AirMinVy, vel.y);
            if (grounded && !m_PrevGrounded)
            {
                float impact = -m_AirMinVy;
                if (impact > 7f)
                {
                    Sfx.Play(SfxId.Land, transform.position, Mathf.Clamp01(impact / 30f) + 0.25f);
                    FX.Dust(transform.position, Mathf.RoundToInt(4 + Mathf.Min(impact, 40f) * 0.35f), 2f + impact * 0.12f, 1f);
                    m_Squash = Mathf.Max(m_Squash, Mathf.Clamp01(impact / 40f) * 0.35f);
                }
                m_AirMinVy = 0f;
            }
            else if (!grounded && m_PrevGrounded && vel.y > 4f)
            {
                Sfx.Play(SfxId.Jump, transform.position, 0.5f);
                FX.Dust(transform.position, 4, 2.5f, 0.7f);
                m_Squash = -0.15f;
            }
            if (grounded) m_AirMinVy = 0f;
            m_PrevGrounded = grounded;
        }

        Vector3 RopeOriginVisual(int slot, KitId kit)
        {
            switch (kit)
            {
                case KitId.WebSlinger: return (slot == 0 ? m_HandL : m_HandR).position;
                case KitId.RocketBreaker: return m_HandR.position;
                default: return (slot == 0 ? m_GearL : m_GearR).position;
            }
        }

        void UpdateRopes(KitId kit, byte mask, float dt)
        {
            for (int s = 0; s < 2; s++)
            {
                var lr = m_Lines[s];
                if (lr == null) continue;
                bool on = (mask & (1 << s)) != 0;
                bool miss = (mask & (4 << s)) != 0;
                Vector3 origin = RopeOriginVisual(s, kit);
                Vector3 anchor;
                if (m_Net.Simulates) anchor = m_Net.Motor.Ropes[s].Anchor;
                else anchor = s == 0 ? m_Net.RopeA.Value : m_Net.RopeB.Value;

                if (on && !m_RopeOn[s])
                {
                    m_RopeFire[s] = Time.time;
                    bool instant = m_Net.Simulates && m_Net.Motor.Ropes[s].Mode == RopeMode.Harpoon;
                    m_RopeTravel[s] = instant ? 0.01f : Mathf.Clamp(Vector3.Distance(origin, anchor) / (kit == KitId.WebSlinger ? 450f : 340f), 0.03f, 0.35f);
                    m_RopeArrived[s] = false;
                    if (!m_Net.Simulates) Sfx.Play(kit == KitId.WebSlinger ? SfxId.WebFire : SfxId.HookFire, origin, 0.7f);
                }
                if (!on && m_RopeOn[s]) m_RopeRetract[s] = 1f;
                m_RopeOn[s] = on;

                float ext;
                Vector3 end;
                if (on)
                {
                    ext = Mathf.Clamp01((Time.time - m_RopeFire[s]) / m_RopeTravel[s]);
                    end = anchor;
                    if (ext >= 1f && !m_RopeArrived[s])
                    {
                        m_RopeArrived[s] = true;
                        if (!miss)
                        {
                            FX.Hit(anchor, (origin - anchor), Color.gray, 0.3f);
                            if (!m_Net.Simulates) Sfx.Play(SfxId.HookHit, anchor, 0.5f);
                        }
                    }
                    m_RopeEnd[s] = end;
                }
                else if (m_RopeRetract[s] > 0f)
                {
                    m_RopeRetract[s] = Mathf.Max(0f, m_RopeRetract[s] - Time.deltaTime / 0.14f);
                    ext = m_RopeRetract[s];
                    end = m_RopeEnd[s];
                }
                else
                {
                    lr.enabled = false;
                    continue;
                }

                lr.enabled = true;
                Vector3 tip = Vector3.Lerp(origin, end, ext);
                Vector3 d = tip - origin;
                float len = d.magnitude;
                Vector3 perp = len > 0.01f ? Vector3.Cross(d / len, Vector3.up) : Vector3.right;
                if (perp.sqrMagnitude < 0.01f) perp = Vector3.right;
                perp.Normalize();
                float since = Time.time - (m_RopeFire[s] + m_RopeTravel[s]);
                float wobble = on ? (ext < 1f ? 0.5f : 0.45f * Mathf.Exp(-since * 9f)) : 0.3f;
                int n = s_Pts.Length;
                for (int i = 0; i < n; i++)
                {
                    float f = i / (float)(n - 1);
                    Vector3 pt = origin + d * f;
                    pt += perp * Mathf.Sin(f * Mathf.PI * 3f + Time.time * 40f) * wobble * Mathf.Sin(f * Mathf.PI);
                    if (!on) pt += Vector3.down * Mathf.Sin(f * Mathf.PI) * len * 0.06f; // slack while retracting
                    s_Pts[i] = pt;
                }
                lr.SetPositions(s_Pts);
            }
        }

        void UpdateEffects(KitId kit, bool boosting, Vector3 vel, float flatSpeed, float dt)
        {
            float speed = vel.magnitude;
            if (m_BodyTrail != null) m_BodyTrail.emitting = speed > 17f;

            if (boosting && dt > 0f)
            {
                if (kit == KitId.TwinAnchor)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        Transform g = i == 0 ? m_GearL : m_GearR;
                        if (g == null) continue;
                        Vector3 back = -transform.forward * 5f - vel * 0.25f + Random.insideUnitSphere * 1.5f;
                        FX.Puff(g.position - transform.forward * 0.2f, back, Random.Range(0.35f, 0.6f), 0.5f);
                    }
                }
                else if (kit == KitId.RocketBreaker)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        Transform g = i == 0 ? m_GearL : m_GearR;
                        if (g == null) continue;
                        FX.Flame(g.position - g.up * 0.05f, -g.up * 9f + vel * 0.6f + Random.insideUnitSphere, Random.Range(0.3f, 0.5f));
                        if (Random.value < 0.3f) FX.Puff(g.position - g.up * 0.4f, -g.up * 4f + Random.insideUnitSphere, 0.5f, 0.35f);
                    }
                }
            }

            if (m_Loop != null && m_Loop.clip != null)
            {
                m_LoopVol = Mathf.MoveTowards(m_LoopVol, boosting ? (m_Net.IsLocalHuman ? 0.45f : 0.6f) : 0f, dt * 5f);
                m_Loop.volume = m_LoopVol;
                m_Loop.spatialBlend = m_Net.IsLocalHuman ? 0.3f : 1f;
            }
        }

        public Vector3 HeadPosition => m_Head != null ? m_Head.position + Vector3.up * 0.45f : transform.position + Vector3.up * 2.2f;
    }
}
