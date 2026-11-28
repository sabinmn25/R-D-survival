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

        CharacterRig m_Rig;
        Transform m_Model, m_Pelvis, m_Torso, m_Head;
        Transform m_ShL, m_ShR, m_ElL, m_ElR, m_HandL, m_HandR;
        Transform m_HipL, m_HipR, m_KnL, m_KnR;
        Transform m_GearL, m_GearR;            // rope origins / nozzles
        Transform m_TipL, m_TipR;              // weapon tips
        TrailRenderer m_TrailL, m_TrailR, m_BodyTrail;
        readonly LineRenderer[] m_Lines = new LineRenderer[2];
        readonly List<Renderer> m_Renderers = new List<Renderer>();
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

            MaterialLib.Init();
            m_Rig = CharacterRig.Build(transform, kit, Kits.PlayerColor(color));
            m_Model = m_Rig.Model; m_Pelvis = m_Rig.Pelvis; m_Torso = m_Rig.Torso; m_Head = m_Rig.Head;
            m_ShL = m_Rig.ShL; m_ShR = m_Rig.ShR; m_ElL = m_Rig.ElL; m_ElR = m_Rig.ElR; m_HandL = m_Rig.HandL; m_HandR = m_Rig.HandR;
            m_HipL = m_Rig.HipL; m_HipR = m_Rig.HipR; m_KnL = m_Rig.KnL; m_KnR = m_Rig.KnR;
            m_GearL = m_Rig.GearL; m_GearR = m_Rig.GearR; m_TipL = m_Rig.TipL; m_TipR = m_Rig.TipR;
            m_TrailL = m_Rig.TrailL; m_TrailR = m_Rig.TrailR;
            Color main = m_Rig.Main, light = m_Rig.Light;
            foreach (var mr in m_Rig.Renderers) mr.gameObject.layer = gameObject.layer;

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

            m_Renderers.AddRange(m_Rig.Renderers);

            m_Hidden = m_Net.Dead.Value; // e.g. joining while this player is dead: stay hidden until respawn
            m_Model.gameObject.SetActive(!m_Hidden);
            m_Current = default;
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
                // blend into the kit's ready stance when (nearly) standing still
                p = Pose.Lerp(Pose.Stance(kit, Mathf.Sin(t * 2.2f)), p, Mathf.Clamp01(flatSpeed / 3f));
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

            float stream = Mathf.Clamp01((vel.magnitude - 2f) / 22f);
            m_Rig.ApplyCloth(stream, Mathf.Sin(t * 19f) * Mathf.Clamp01(vel.magnitude / 14f));

            UpdateFlash();
            UpdateRopes(kit, ropeMask, dt);
            UpdateEffects(kit, boosting, vel, flatSpeed, realDt);
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        void ApplyPose(Pose p) => m_Rig.ApplyPose(p);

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
            if (m_BodyTrail != null) m_BodyTrail.emitting = speed > 17f && !m_Net.IsLocalHuman; // your own trail would sweep across your camera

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
