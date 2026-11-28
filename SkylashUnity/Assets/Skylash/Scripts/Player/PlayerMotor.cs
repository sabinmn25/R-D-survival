using UnityEngine;

namespace Skylash
{
    public enum RopeState : byte { None, Flying, Attached }
    public enum RopeMode : byte { Anchor, Web, Zip }

    public struct Rope
    {
        public RopeState State;
        public RopeMode Mode;
        public Vector3 Anchor;
        public float Length;
        public float FireTime;
        public float TravelTime;
        public bool Miss;
        public float BlockedTime;
        public bool Attached => State == RopeState.Attached;
    }

    /// <summary>
    /// Kinematic character physics (CharacterController + custom velocity integration) with grappling.
    /// Runs only on the machine that owns the character; everyone else sees the replicated transform.
    ///
    /// Design goal: movement IS the fight. Every tool keeps or redirects momentum instead of resetting it:
    /// anchors/webs build speed, releasing flings you, air dashes redirect, wall runs carry speed along walls,
    /// landings at speed turn into slides, and getting hit can be recovered from in the air.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        public const float MaxGas = 100f;
        public const int MaxDashCharges = 2;
        const float Gravity = 25f;

        PlayerNet m_Net;
        CharacterController m_Cc;

        public Vector3 Velocity;
        public bool Grounded { get; private set; }
        public float Gas = MaxGas;
        public float DashCharges = MaxDashCharges;
        public bool Boosting { get; private set; }
        public bool Climbing { get; private set; }
        public bool WallRunning { get; private set; }
        public bool Sliding => Time.time < m_SlideUntil && Grounded;
        public bool Diving => m_Diving;
        public bool Zipping => m_ZipTimer > 0f;
        public bool Stunned => m_Hitstun > 0f;
        public bool Snared => m_Snare > 0f;
        public bool Overdrive => Time.time < m_OverdriveUntil;
        public bool Recovering => Time.time < m_RecoverUntil;
        public bool Countering => Time.time < m_CounterUntil;
        public float Speed => Velocity.magnitude;
        public float Yaw => m_Yaw;
        public Vector3 WallNormal => m_WallNormal;
        public GearId Gear => m_Net != null ? m_Net.GearValue : GearId.Anchor;
        /// <summary>Smoothed acceleration (for camera banking and body lean).</summary>
        public Vector3 Acceleration { get; private set; }

        public readonly Rope[] Ropes = new Rope[2];

        float m_Yaw;
        float m_Hitstun, m_HitstunTotal, m_Snare, m_DodgeUntil, m_ZipTimer, m_GasDelay, m_SlideUntil;
        float m_OverdriveUntil, m_RecoverUntil, m_CounterUntil, m_PerfectUntil;
        Vector3 m_ZipDir;
        float m_ZipSpeed;
        bool m_Diving;
        Vector3 m_DiveDir;
        float m_DiveStartY, m_DiveTimer;
        float m_LastGroundedTime, m_JumpTime = -9f;
        bool m_DoubleJumpUsed, m_JumpConsumed;
        Vector3 m_WallNormal = Vector3.forward;
        float m_WallTime = -9f;
        float m_SplatCooldown;
        float m_FallSpeed;
        Vector3 m_PrevVel;

        /// <summary>Set by combat while the lance is braced.</summary>
        [System.NonSerialized] public bool Bracing;

        public void Bind(PlayerNet net)
        {
            m_Net = net;
            m_Cc = GetComponent<CharacterController>();
            m_Yaw = transform.eulerAngles.y;
        }

        float MaxSpeed => Overdrive ? 82f : 70f;
        float AccelMul => Overdrive ? 1.35f : 1f;

        // ------------------------------------------------------------------ main step

        public void Tick(InputFrame input, float dt)
        {
            if (m_Net == null) return;
            dt = Mathf.Min(dt, 0.05f);
            Boosting = false;

            if (m_Net.Dead.Value)
            {
                Velocity = Vector3.zero;
                ReleaseAll();
                return;
            }
            if (dt <= 0f) return; // hit-stop freeze
            m_JumpConsumed = false;
            m_PrevVel = Velocity;

            GearId gear = Gear;
            m_Hitstun -= dt;
            m_Snare -= dt;
            m_GasDelay -= dt;
            m_SplatCooldown -= dt;

            // dash charges refill over time (faster in overdrive)
            DashCharges = Mathf.Min(MaxDashCharges, DashCharges + dt / 1.6f * (Overdrive ? 2f : 1f));

            // air recovery: break out of hitstun with Space (costs a dash charge)
            if (m_Hitstun > 0f && input.JumpDown && m_HitstunTotal - m_Hitstun > (m_HitstunTotal > 1f ? 0.6f : 0.12f) && DashCharges >= 1f && !Grounded)
            {
                m_Hitstun = 0f;
                DashCharges -= 1f;
                Velocity = Velocity * 0.35f + Vector3.up * 7f + input.WishDir * 6f;
                m_RecoverUntil = Time.time + 0.3f;
                m_DodgeUntil = Time.time + 0.25f;
                m_JumpConsumed = true;
                FX.Ring(transform.position + Vector3.up, 3f, new Color(1f, 1f, 1f, 0.8f));
                Sfx.Play(SfxId.Dash, transform.position, 0.8f, 1.3f);
            }

            bool control = m_Hitstun <= 0f;
            float runSpeed = Arsenal.RunSpeed(gear) * (Snared ? 0.5f : 1f) * (Overdrive ? 1.2f : 1f);
            Vector3 wish = control ? input.WishDir : Vector3.zero;

            UpdateRopes(dt);

            if (control && !m_Diving)
            {
                if (gear == GearId.Anchor) AnchorAbilities(input, dt);
                else WebAbilities(input);
                HandleDash(input, gear);
                HandleJump(input, gear);
            }

            bool anyAttached = Ropes[0].Attached || Ropes[1].Attached;
            UpdateWallRun(input, gear, anyAttached);

            // ---------------- velocity
            if (m_ZipTimer > 0f)
            {
                m_ZipTimer -= dt;
                Velocity = m_ZipDir * m_ZipSpeed;
                if (m_ZipTimer <= 0f) Velocity *= 0.7f;
            }
            else if (m_Diving)
            {
                m_DiveTimer -= dt;
                Velocity = m_DiveDir * 56f;
                if (m_DiveTimer <= 0f) { m_Diving = false; Velocity *= 0.5f; }
            }
            else if (Climbing)
            {
                Vector3 side = Vector3.ProjectOnPlane(wish, m_WallNormal);
                side.y = 0f;
                Velocity = Vector3.up * 11f - m_WallNormal * 3f + side * 4f;
            }
            else if (WallRunning)
            {
                // carry speed along the wall, gravity mostly cancelled, stick to the wall
                Vector3 along = Vector3.ProjectOnPlane(Velocity, m_WallNormal);
                along.y = Mathf.Lerp(along.y, 0.5f, 1f - Mathf.Exp(-6f * dt));
                float sp = Util.Flat(along).magnitude;
                if (sp < runSpeed * 1.2f && wish.sqrMagnitude > 0.01f) along += Vector3.ProjectOnPlane(wish, m_WallNormal).normalized * 20f * dt;
                Velocity = along - m_WallNormal * 2f;
            }
            else
            {
                bool groundMode = Grounded && !anyAttached && m_Hitstun <= 0f;
                if (groundMode)
                {
                    Vector3 flat = Util.Flat(Velocity);
                    float speed = flat.magnitude;
                    float friction = Sliding ? 1.1f : wish.sqrMagnitude > 0.01f ? 7f : 12f;
                    if (!Sliding && speed > runSpeed * 1.25f) friction = 3f;
                    if (speed > 0.01f)
                    {
                        float drop = Mathf.Max(speed, 3f) * friction * dt;
                        flat *= Mathf.Max(0f, speed - drop) / speed;
                    }
                    if (wish.sqrMagnitude > 0.0001f)
                    {
                        Vector3 wn = wish.normalized;
                        if (Sliding) flat = Vector3.RotateTowards(flat, wn * flat.magnitude, 1.6f * dt, 0f); // steer the slide
                        float target = runSpeed * Mathf.Clamp01(wish.magnitude);
                        float add = target - Vector3.Dot(flat, wn);
                        if (add > 0f) flat += wn * Mathf.Min(90f * AccelMul * dt, add);
                    }
                    Velocity.x = flat.x;
                    Velocity.z = flat.z;
                    if (Velocity.y < 0f) Velocity.y = -2f;
                }
                else
                {
                    if (Grounded && m_Hitstun > 0f)
                    {
                        Vector3 flat = Util.Flat(Velocity) * Mathf.Exp(-2.5f * dt);
                        Velocity.x = flat.x; Velocity.z = flat.z;
                    }
                    if (wish.sqrMagnitude > 0.0001f)
                    {
                        Vector3 wn = wish.normalized;
                        float add = 10.5f - Vector3.Dot(Velocity, wn);
                        if (add > 0f) Velocity += wn * Mathf.Min(26f * AccelMul * dt, add);
                    }
                    float g = Gravity;
                    if (gear == GearId.Web && anyAttached) g *= 1.25f;
                    if (input.DiveHeld && control && !Grounded) g += 42f; // fast-fall / dive
                    Velocity.y -= g * dt;
                    float sp = Velocity.magnitude;
                    if (sp > 42f) Velocity *= Mathf.Exp(-(sp - 42f) * 0.01f * dt);
                }
            }

            ApplyRopeForces(input, dt);

            if (Time.time < m_PerfectUntil && Velocity.sqrMagnitude > 1f) Velocity += Velocity.normalized * 14f * dt;
            float max = MaxSpeed;
            if (Velocity.sqrMagnitude > max * max) Velocity = Velocity.normalized * max;

            // ---------------- integrate
            bool wasGrounded = Grounded;
            float preY = Velocity.y;
            Vector3 preFlat = Util.Flat(Velocity);
            m_Cc.Move(Velocity * dt);
            ApplyRopeConstraints(dt);
            GroundCheck();

            if (!Grounded) m_FallSpeed = Mathf.Max(m_FallSpeed, -Velocity.y);
            if (Grounded && !wasGrounded) OnLanded(preFlat);
            if (Grounded)
            {
                m_LastGroundedTime = Time.time;
                m_DoubleJumpUsed = false;
                m_FallSpeed = 0f;
            }

            if (gear == GearId.Anchor && m_GasDelay <= 0f)
                Gas = Mathf.Min(MaxGas, Gas + (Grounded ? 30f : 8f) * (Overdrive ? 2f : 1f) * dt);

            Acceleration = Vector3.Lerp(Acceleration, (Velocity - m_PrevVel) / dt, 0.2f);
            UpdateFacing(input, dt);
        }

        // ------------------------------------------------------------------ shared moves

        void HandleJump(InputFrame input, GearId gear)
        {
            if (!input.JumpDown || m_JumpConsumed || m_Diving || Zipping) return;
            bool coyote = Time.time - m_LastGroundedTime < 0.12f && Time.time - m_JumpTime > 0.2f;
            bool wallRecent = Time.time - m_WallTime < 0.2f;

            if (Grounded || coyote)
            {
                Velocity.y = Sliding ? 11f : 9.8f; // slide-jump keeps speed and pops higher
                Grounded = false;
                m_JumpTime = Time.time;
                m_SlideUntil = 0f;
                return;
            }

            if (Climbing || WallRunning || wallRecent)
            {
                // wall kick: away from the wall, up, and along the look direction
                Climbing = false;
                WallRunning = false;
                Vector3 along = Vector3.ProjectOnPlane(input.FlatForward, m_WallNormal).normalized;
                Velocity = m_WallNormal * 12f + Vector3.up * 10f + along * Mathf.Max(6f, Util.Flat(Velocity).magnitude * 0.6f);
                m_JumpTime = Time.time;
                m_DoubleJumpUsed = false;
                m_WallTime = -9f;
                FX.Dust(transform.position + Vector3.up, 6, 4f, 0.8f);
                Sfx.Play(SfxId.Jump, transform.position, 0.8f, 1.15f);
                return;
            }

            if (gear == GearId.Web && !m_DoubleJumpUsed && !(Ropes[0].Attached || Ropes[1].Attached))
            {
                m_DoubleJumpUsed = true;
                Vector3 flat = Util.Flat(Velocity);
                Vector3 wish = input.WishDir;
                if (wish.sqrMagnitude > 0.01f) flat = Vector3.Lerp(flat, wish * Mathf.Max(flat.magnitude, 9f), 0.6f);
                Velocity = new Vector3(flat.x, 10.5f, flat.z);
                m_JumpTime = Time.time;
                FX.Ring(transform.position + Vector3.up * 0.3f, 2f, new Color(1f, 1f, 1f, 0.5f));
                Sfx.Play(SfxId.Jump, transform.position, 0.7f, 1.2f);
            }
        }

        void HandleDash(InputFrame input, GearId gear)
        {
            if (!input.DashDown || DashCharges < 1f || m_Diving || Zipping) return;

            if (gear == GearId.Web)
            {
                // web zip: shoot a line at the aim point and get yanked there
                Vector3 p = FindAimPoint(input, 0f, 36f, out bool hit);
                Vector3 from = transform.position + Vector3.up * 1.2f;
                Vector3 dir = hit ? (p - from).normalized : input.AimDir.normalized;
                if (Grounded && dir.y < 0.1f) dir = (dir + Vector3.up * 0.2f).normalized;
                ReleaseAll();
                ZipTo(dir, 38f, 0.2f);
                Ropes[1] = new Rope { State = RopeState.Flying, Mode = RopeMode.Zip, Anchor = hit ? p : from + dir * 20f, FireTime = Time.time, TravelTime = 0.18f, Miss = true };
                m_Net.PlayEvent(PlayerNet.EvZip, from, 0f, true);
                m_Net.EventFxRpc(PlayerNet.EvZip, from, 0f);
            }
            else
            {
                if (Gas < 8f) return;
                // gas dash: any direction relative to the camera, in the air too
                Vector3 dir;
                if (input.Move.sqrMagnitude < 0.01f) dir = Grounded ? input.FlatForward : input.AimDir.normalized;
                else
                {
                    Quaternion look = Quaternion.LookRotation(input.AimDir.sqrMagnitude > 0.01f ? input.AimDir : input.FlatForward);
                    dir = (look * new Vector3(input.Move.x, 0f, input.Move.y)).normalized;
                    if (Grounded && dir.y < 0f) dir = Util.Flat(dir).normalized;
                }
                float sp = Mathf.Max(25f, Velocity.magnitude);
                Velocity = Vector3.Lerp(Velocity, dir * sp, 0.85f);
                if (Grounded) Velocity.y = Mathf.Max(Velocity.y, 3f);
                Gas -= 8f;
                m_GasDelay = 0.5f;
                for (int i = 0; i < 10; i++) FX.Puff(transform.position + Vector3.up, -dir * 7f + Random.insideUnitSphere * 2f, 0.7f);
            }
            DashCharges -= 1f;
            m_DodgeUntil = Time.time + 0.24f;
            Climbing = false;
            WallRunning = false;
        }

        void UpdateWallRun(InputFrame input, GearId gear, bool anyAttached)
        {
            bool wallRecent = Time.time - m_WallTime < 0.12f;
            Vector3 flatVel = Util.Flat(Velocity);
            float along = Vector3.ProjectOnPlane(flatVel, m_WallNormal).magnitude;

            // web: climb straight up by pushing into the wall
            if (gear == GearId.Web)
            {
                bool wantClimb = wallRecent && input.Move.y > 0.5f && Vector3.Dot(input.FlatForward, -m_WallNormal) > 0.5f && !anyAttached && m_Hitstun <= 0f;
                if (Climbing && !wantClimb)
                {
                    Climbing = false;
                    if (input.Move.y > 0.5f && !wallRecent) Velocity = Vector3.up * 7.5f - m_WallNormal * 4f; // vault the top edge
                }
                else if (wantClimb && !Climbing && Time.time - m_JumpTime > 0.25f && along < 9f)
                {
                    Climbing = true;
                    m_DoubleJumpUsed = false;
                }
            }

            // both gears: run along walls when skimming them fast in the air
            bool wantRun = !Grounded && wallRecent && !Climbing && !anyAttached && m_Hitstun <= 0f && along > 9f
                           && Mathf.Abs(Vector3.Dot(input.FlatForward, m_WallNormal)) < 0.75f && input.Move.y > 0.2f && Time.time - m_JumpTime > 0.2f;
            if (wantRun && !WallRunning) m_DoubleJumpUsed = false;
            WallRunning = wantRun;
        }

        /// <summary>RMB fills the free hand (left first); with both lines out it replaces the older one.</summary>
        int NextRopeSlot()
        {
            if (Ropes[0].State == RopeState.None) return 0;
            if (Ropes[1].State == RopeState.None || Ropes[1].Mode == RopeMode.Zip) return 1;
            return Ropes[0].FireTime <= Ropes[1].FireTime ? 0 : 1;
        }

        /// <summary>R: let go of every line. Momentum is kept, plus a small whip along the swing.</summary>
        void ReleaseLines()
        {
            bool was = Ropes[0].Attached || Ropes[1].Attached;
            ReleaseAll();
            if (!was) return;
            float sp = Velocity.magnitude;
            if (Gear == GearId.Anchor && sp > 15f) Velocity *= 1.06f;                                     // anchor whip
            if (Gear == GearId.Web && sp > 10f) Velocity += Vector3.up * 4f + Util.Flat(Velocity).normalized * 3f; // web fling
            ReleasedAt = Time.time;
        }

        /// <summary>When the last line was released (visual flips use it).</summary>
        public float ReleasedAt { get; private set; } = -9f;

        void AnchorAbilities(InputFrame input, float dt)
        {
            if (!Snared && input.RopeDown)
            {
                int slot = NextRopeSlot();
                FireRope(slot, input, slot == 0 ? -2.2f : 2.2f, 95f, RopeMode.Anchor, 360f);
            }
            if (input.ReleaseDown) ReleaseLines();

            bool any = Ropes[0].Attached || Ropes[1].Attached;
            if (any && input.JumpHeld && Gas > 0f && !m_JumpConsumed)
            {
                Vector3 toAnchor = AverageAnchorDir();
                Vector3 dir = (toAnchor * 0.55f + input.AimDir.normalized * 0.45f).normalized;
                Velocity += dir * 46f * AccelMul * dt + Vector3.up * 6f * dt;
                Gas -= 22f * dt;
                m_GasDelay = 0.6f;
                Boosting = true;
            }

            // one anchor + strafing = pivot around the anchor (tight turns)
            bool single = Ropes[0].Attached ^ Ropes[1].Attached;
            if (single && Mathf.Abs(input.Move.x) > 0.3f)
            {
                int s = Ropes[0].Attached ? 0 : 1;
                Vector3 toA = (Ropes[s].Anchor - RopeOrigin(s)).normalized;
                Vector3 tangent = Vector3.Cross(Vector3.up, toA).normalized * Mathf.Sign(-input.Move.x);
                Velocity += tangent * 20f * AccelMul * dt;
            }
        }

        void WebAbilities(InputFrame input)
        {
            if (!Snared && input.RopeDown)
            {
                int slot = NextRopeSlot();
                FireRope(slot, input, 0f, 85f, RopeMode.Web, 450f);
            }
            if (input.ReleaseDown) ReleaseLines();

            bool any = Ropes[0].Attached || Ropes[1].Attached;
            if (any && input.JumpDown)
            {
                ReleaseAll();
                ReleasedAt = Time.time;
                Velocity += Vector3.up * 9f + Util.Flat(Velocity).normalized * 3f; // web jump
                m_DoubleJumpUsed = false;
                m_JumpTime = Time.time;
                m_JumpConsumed = true;
                Sfx.Play(SfxId.Jump, transform.position, 0.8f, 1.1f);
            }
        }

        /// <summary>Kill bonus: refill everything and surge (chain kills keep you flying).</summary>
        public void KillBonus()
        {
            Gas = MaxGas;
            DashCharges = MaxDashCharges;
            m_OverdriveUntil = Mathf.Max(m_OverdriveUntil, Time.time + (Gear == GearId.Anchor ? 2.5f : 1.5f));
            if (Velocity.sqrMagnitude > 4f) Velocity += Velocity.normalized * 6f;
        }

        // ------------------------------------------------------------------ ropes

        public Vector3 RopeOrigin(int slot)
        {
            Vector3 p = transform.position;
            if (Gear == GearId.Web) return p + Vector3.up * 1.45f + transform.right * (slot == 0 ? -0.25f : 0.25f);
            return p + Vector3.up * 0.95f + transform.right * (slot == 0 ? -0.32f : 0.32f);
        }

        /// <summary>Where the aim ray lands, ignoring geometry between the camera and the character.</summary>
        public Vector3 FindAimPoint(InputFrame input, float sideAngle, float range, out bool hit)
        {
            Vector3 dir = Quaternion.AngleAxis(sideAngle, Vector3.up) * input.AimDir.normalized;
            Vector3 chest = transform.position + Vector3.up * 1.2f;
            float skip = Mathf.Max(0f, Vector3.Dot(chest - input.AimOrigin, dir) - 0.5f);
            Vector3 o = input.AimOrigin + dir * skip;
            if (Util.WorldRay(o, dir, range + 4f, out RaycastHit h) && (h.point - chest).magnitude <= range)
            {
                hit = true;
                return h.point;
            }
            hit = false;
            return o + dir * range;
        }

        void FireRope(int slot, InputFrame input, float sideAngle, float range, RopeMode mode, float speed)
        {
            Vector3 origin = RopeOrigin(slot);
            Vector3 point = FindAimPoint(input, sideAngle, range, out bool hit);

            if (!hit && mode == RopeMode.Web)
            {
                // swing assist: look for something above and ahead to swing from
                Vector3 head = transform.position + Vector3.up * 1.6f;
                Vector3 fwd = input.FlatForward;
                Vector3 right = Vector3.Cross(Vector3.up, fwd);
                float[] ups = { 55f, 42f, 68f, 30f };
                float[] sides = { 0f, slot == 0 ? -20f : 20f, slot == 0 ? 20f : -20f };
                foreach (float u in ups)
                {
                    foreach (float s in sides)
                    {
                        Vector3 d = Quaternion.AngleAxis(s, Vector3.up) * (Quaternion.AngleAxis(-u, right) * fwd);
                        if (Util.WorldRay(head, d, range, out RaycastHit h2) && h2.point.y > transform.position.y + 4f)
                        {
                            point = h2.point;
                            hit = true;
                            break;
                        }
                    }
                    if (hit) break;
                }
            }

            if (hit)
            {
                Vector3 d = point - origin;
                if (Util.WorldRay(origin, d.normalized, d.magnitude - 0.15f, out RaycastHit block)) point = block.point;
            }

            float dist = Vector3.Distance(origin, point);
            Ropes[slot] = new Rope
            {
                State = RopeState.Flying,
                Mode = mode,
                Anchor = point,
                FireTime = Time.time,
                TravelTime = Mathf.Clamp(dist / speed, 0.03f, 0.3f),
                Miss = !hit,
            };
            if (m_Net.IsLocalHuman || m_Net.IsBot)
                Sfx.Play(mode == RopeMode.Web ? SfxId.WebFire : SfxId.HookFire, origin, m_Net.IsLocalHuman ? 0.8f : 0.6f);
        }

        void UpdateRopes(float dt)
        {
            for (int s = 0; s < 2; s++)
            {
                ref Rope r = ref Ropes[s];
                if (r.State == RopeState.Flying && Time.time >= r.FireTime + r.TravelTime)
                {
                    if (r.Miss || r.Mode == RopeMode.Zip) r.State = RopeState.None;
                    else
                    {
                        r.State = RopeState.Attached;
                        r.Length = Vector3.Distance(RopeOrigin(s), r.Anchor);
                        if (r.Mode == RopeMode.Web && Grounded) Velocity.y = Mathf.Max(Velocity.y, 5f);
                        if (m_Net.IsLocalHuman) Sfx.Play(SfxId.HookHit, r.Anchor, 0.6f);
                    }
                }

                if (r.State == RopeState.Attached)
                {
                    // ropes can't pass through buildings: snap if the line stays blocked
                    Vector3 o = RopeOrigin(s);
                    Vector3 d = r.Anchor - o;
                    float len = d.magnitude;
                    if (len > 1.5f && Util.WorldRay(o, d / len, len - 1.0f, out _)) r.BlockedTime += dt;
                    else r.BlockedTime = 0f;
                    if (r.BlockedTime > 0.25f) Release(s);
                }
            }
        }

        void ApplyRopeForces(InputFrame input, float dt)
        {
            bool any = false;
            for (int s = 0; s < 2; s++)
            {
                ref Rope r = ref Ropes[s];
                if (!r.Attached) continue;
                any = true;
                Vector3 d = r.Anchor - RopeOrigin(s);
                float dist = d.magnitude;
                if (dist < 0.01f) continue;
                Vector3 n = d / dist;
                if (r.Mode == RopeMode.Anchor) Velocity += n * 22f * AccelMul * dt;
                else if (r.Mode == RopeMode.Web)
                {
                    Vector3 wish = input.WishDir;
                    if (wish.sqrMagnitude > 0.01f && m_Hitstun <= 0f) Velocity += Vector3.ProjectOnPlane(wish, n) * 16f * AccelMul * dt; // pumping
                    // swing assist: build speed through the bottom of the arc (big, readable swings)
                    float below = Mathf.Clamp01((r.Anchor.y - transform.position.y) / Mathf.Max(1f, dist));
                    float sp = Velocity.magnitude;
                    if (sp > 3f && sp < 44f) Velocity += Velocity / sp * 7f * below * below * dt;
                }
            }
            if (any && Grounded) Velocity.y = Mathf.Max(Velocity.y, 1.5f);
        }

        void ApplyRopeConstraints(float dt)
        {
            for (int s = 0; s < 2; s++)
            {
                ref Rope r = ref Ropes[s];
                if (!r.Attached) continue;
                Vector3 d = r.Anchor - RopeOrigin(s);
                float dist = d.magnitude;
                if (dist < 0.01f) continue;
                Vector3 n = d / dist;

                if (r.Mode == RopeMode.Anchor)
                {
                    r.Length = Mathf.Max(2f, Mathf.Min(r.Length, dist) - 5f * dt); // winch never gives slack
                    if (dist < 2.2f) { Release(s); continue; }
                }
                else
                {
                    if (Time.time - (r.FireTime + r.TravelTime) < 0.45f) r.Length = Mathf.Max(3f, r.Length - 9f * dt); // initial tug
                    if (Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, 3.2f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                        r.Length = Mathf.Max(3f, r.Length - 12f * dt); // don't drag along the ground
                    if (r.Anchor.y < transform.position.y - 2f) r.Length = Mathf.Min(r.Length, dist);
                }

                if (dist > r.Length)
                {
                    m_Cc.Move(n * (dist - r.Length));
                    float vr = Vector3.Dot(Velocity, n);
                    if (vr < 0f) Velocity -= n * vr; // remove the outward component: pendulum
                }
            }
        }

        Vector3 AverageAnchorDir()
        {
            Vector3 sum = Vector3.zero;
            for (int s = 0; s < 2; s++)
                if (Ropes[s].Attached) sum += (Ropes[s].Anchor - RopeOrigin(s)).normalized;
            return sum.sqrMagnitude > 0.0001f ? sum.normalized : Vector3.up;
        }

        public void Release(int slot)
        {
            Ropes[slot].State = RopeState.None;
            Ropes[slot].BlockedTime = 0f;
        }

        public void ReleaseAll()
        {
            Release(0);
            Release(1);
        }

        // ------------------------------------------------------------------ combat / skill hooks

        public void ZipTo(Vector3 dir, float speed, float duration)
        {
            m_ZipDir = dir.normalized;
            m_ZipSpeed = speed;
            m_ZipTimer = duration;
            Climbing = false;
            WallRunning = false;
        }

        public void StartDive(Vector3 dir)
        {
            m_Diving = true;
            m_DiveDir = dir.normalized;
            m_DiveStartY = transform.position.y;
            m_DiveTimer = 1.4f;
            ReleaseAll();
            Climbing = false;
            WallRunning = false;
        }

        public void StartOverdrive(float seconds) => m_OverdriveUntil = Time.time + seconds;

        public void StartCounter(float seconds) => m_CounterUntil = Time.time + seconds;

        public void EndCounter() => m_CounterUntil = 0f;

        public void OnPerfectDodge()
        {
            DashCharges = Mathf.Min(MaxDashCharges, DashCharges + 1f);
            m_PerfectUntil = Time.time + 0.6f;
            m_DodgeUntil = Mathf.Max(m_DodgeUntil, Time.time + 0.2f);
        }

        public void Boost(Vector3 dir, float speed)
        {
            Velocity = Vector3.Lerp(Velocity, dir.normalized * Mathf.Max(speed, Velocity.magnitude), 0.7f);
        }

        public void CancelMoves()
        {
            m_Diving = false;
            m_ZipTimer = 0f;
            Climbing = false;
            WallRunning = false;
        }

        public void Lunge(Vector3 dir, float speed)
        {
            if (speed <= 0f) return;
            float along = Vector3.Dot(Velocity, dir);
            if (along < speed) Velocity += dir * (speed - Mathf.Max(0f, along));
        }

        public void ApplyKnockback(Vector3 kb, byte fx, HitKind kind)
        {
            if (m_Net == null || m_Net.Dead.Value) return;
            if ((fx & HitFx.Pull) != 0) Velocity = kb;
            else Velocity = Velocity * 0.2f + kb;

            float stun = Mathf.Clamp(kb.magnitude * 0.02f, 0.12f, 0.5f);
            if ((fx & HitFx.Heavy) != 0) stun += 0.12f;
            if ((fx & HitFx.Knockdown) != 0) stun = 1.3f; // takedown: pinned for a moment
            m_Hitstun = Mathf.Max(m_Hitstun, stun);
            m_HitstunTotal = m_Hitstun;

            if ((fx & HitFx.CutRopes) != 0 || kb.magnitude > 18f) ReleaseAll();
            if ((fx & HitFx.Snare) != 0)
            {
                m_Snare = 1.6f;
                ReleaseAll();
            }
            m_CounterUntil = 0f;
            CancelMoves();
            if (kb.y > 2f) Grounded = false;
        }

        public void Teleport(Vector3 pos, float yaw)
        {
            if (m_Cc == null) m_Cc = GetComponent<CharacterController>();
            m_Cc.enabled = false;
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            bool done = false;
            if (m_Net != null && m_Net.NetTransform != null && m_Net.IsSpawned)
            {
                try
                {
                    m_Net.NetTransform.Teleport(pos, rot, transform.localScale);
                    done = true;
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[Skylash] NetworkTransform.Teleport failed, moving directly: " + e.Message);
                }
            }
            if (!done) transform.SetPositionAndRotation(pos, rot);
            m_Cc.enabled = true;
            Velocity = Vector3.zero;
            ReleaseAll();
            CancelMoves();
            m_Yaw = yaw;
            m_FallSpeed = 0f;
            if (m_Net != null && m_Net.IsLocalHuman && CameraRig.Instance != null) CameraRig.Instance.SnapBehind(yaw);
        }

        public void OnDied()
        {
            Velocity = Vector3.zero;
            ReleaseAll();
            CancelMoves();
        }

        public void OnRespawned()
        {
            Gas = MaxGas;
            DashCharges = MaxDashCharges;
            m_Hitstun = 0f;
            m_Snare = 0f;
            m_OverdriveUntil = 0f;
            m_CounterUntil = 0f;
        }

        // ------------------------------------------------------------------ collisions & ground

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (m_Net == null || !m_Net.Simulates) return;
            Vector3 n = hit.normal;
            float into = -Vector3.Dot(Velocity, n);

            bool isWall = Mathf.Abs(n.y) < 0.4f;
            if (isWall)
            {
                m_WallNormal = Util.Flat(n).normalized;
                m_WallTime = Time.time;

                if (m_Hitstun > 0f && into > 16f && m_SplatCooldown <= 0f)
                {
                    m_SplatCooldown = 0.8f;
                    m_Net.SplatRpc(into, hit.point);
                    FX.Dust(hit.point, 16, 7f, 1.5f);
                    FX.Hit(hit.point, n, m_Net.PlayerColor, 1.3f);
                    FX.WallCrack(hit.point, n);
                    Sfx.Play(SfxId.Splat, hit.point, 1f);
                    if (m_Net.IsLocalHuman && CameraRig.Instance != null) CameraRig.Instance.AddShake(0.75f, -n);
                    m_Hitstun = Mathf.Max(m_Hitstun, 0.35f);
                }
            }

            if (into > 0f)
            {
                if (n.y < -0.5f && Velocity.y > 0f) Velocity.y = 0f; // ceiling
                else Velocity += n * into;                            // slide along whatever we hit
            }
        }

        void GroundCheck()
        {
            bool g = m_Cc.isGrounded;
            if (!g && Velocity.y <= 0.5f)
            {
                float r = m_Cc.radius * 0.9f;
                Vector3 o = transform.position + Vector3.up * (r + 0.1f);
                if (Physics.SphereCast(o, r, Vector3.down, out RaycastHit h, 0.2f, Layers.WorldMask, QueryTriggerInteraction.Ignore) && h.normal.y > 0.6f)
                    g = true;
            }
            Grounded = g;
        }

        void OnLanded(Vector3 preFlat)
        {
            if (m_Diving)
            {
                m_Diving = false;
                float height = Mathf.Max(0f, m_DiveStartY - transform.position.y);
                m_Net.Combat.OnDiveLanded(height);
            }
            Climbing = false;
            WallRunning = false;

            // landing at speed: roll into a slide that keeps the momentum
            float flat = preFlat.magnitude;
            if (flat > 12f && m_Hitstun <= 0f)
            {
                m_SlideUntil = Time.time + 0.7f;
                Velocity.x = preFlat.x * 0.9f;
                Velocity.z = preFlat.z * 0.9f;
            }
        }

        void UpdateFacing(InputFrame input, float dt)
        {
            float target = m_Yaw;
            Vector3 flat = Util.Flat(Velocity);
            bool aim = m_Net.Combat.FaceAim || Bracing || Countering;
            if (aim) target = input.Yaw;
            else if (Climbing) target = Quaternion.LookRotation(-m_WallNormal).eulerAngles.y;
            else if (flat.sqrMagnitude > 2.25f) target = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            float sharp = aim ? 30f : 14f;
            m_Yaw = Mathf.LerpAngle(m_Yaw, target, 1f - Mathf.Exp(-sharp * dt));
            transform.rotation = Quaternion.Euler(0f, m_Yaw, 0f);
        }

        // ------------------------------------------------------------------ replication

        public void PublishState()
        {
            if (m_Net == null || !m_Net.Simulates) return;
            ushort f = 0;
            if (Grounded) f |= MoveFlags.Grounded;
            if (Boosting) f |= MoveFlags.Boosting;
            if (Climbing) f |= MoveFlags.WallClimb;
            if (WallRunning || Sliding) f |= MoveFlags.WallRun;
            if (Time.time < m_DodgeUntil) f |= MoveFlags.Dodging;
            if (m_Net.Combat.Spinning) f |= MoveFlags.Spinning;
            if (m_Diving) f |= MoveFlags.Diving;
            if (Stunned) f |= MoveFlags.Stunned;
            if (Countering) f |= MoveFlags.Countering;
            if (Overdrive) f |= MoveFlags.Overdrive;
            if (Bracing) f |= MoveFlags.Bracing;
            if (m_Net.Combat.ChargingSwing) f |= MoveFlags.Charging;
            if (Zipping) f |= MoveFlags.Zipping;
            if (Recovering) f |= MoveFlags.Recovering;
            if (m_Net.Flags.Value != f) m_Net.Flags.Value = f;

            byte mask = 0;
            for (int s = 0; s < 2; s++)
            {
                if (Ropes[s].State == RopeState.None) continue;
                mask |= (byte)(1 << s);
                if (Ropes[s].Miss) mask |= (byte)(4 << s);
            }
            if (Ropes[0].State != RopeState.None && m_Net.RopeA.Value != Ropes[0].Anchor) m_Net.RopeA.Value = Ropes[0].Anchor;
            if (Ropes[1].State != RopeState.None && m_Net.RopeB.Value != Ropes[1].Anchor) m_Net.RopeB.Value = Ropes[1].Anchor;
            if (m_Net.RopeMask.Value != mask) m_Net.RopeMask.Value = mask;
        }
    }
}
