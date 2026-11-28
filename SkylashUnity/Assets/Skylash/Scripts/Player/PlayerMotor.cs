using UnityEngine;

namespace Skylash
{
    public enum RopeState : byte { None, Flying, Attached }
    public enum RopeMode : byte { Anchor, Web, Harpoon }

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
    /// Kinematic character physics (CharacterController + custom velocity integration) with grappling ropes.
    /// Runs only on the machine that owns the character; everyone else sees the replicated transform.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        public const float MaxResource = 100f;
        const float Gravity = 24f;
        const float MaxSpeed = 68f;

        PlayerNet m_Net;
        CharacterController m_Cc;

        public Vector3 Velocity;
        public bool Grounded { get; private set; }
        public float Resource = MaxResource;   // gas (anchor), fuel (rocket), zip charge (web)
        public bool Boosting { get; private set; }
        public bool Climbing { get; private set; }
        public bool Slamming { get; private set; }
        public bool Charging => m_ChargeTimer > 0f;
        public bool Zipping => m_ZipTimer > 0f;
        public bool Stunned => m_Hitstun > 0f;
        public bool Snared => m_Snare > 0f;
        public float Speed => Velocity.magnitude;
        public Vector3 ChargeDir => m_ChargeDir;
        public float DashCooldown01 => Mathf.Clamp01(m_DashCd / DashCooldownFor(m_Net != null ? m_Net.KitValue : KitId.TwinAnchor));
        public float Yaw => m_Yaw;
        public float DashCooldownLeft => Mathf.Max(0f, m_DashCd);

        public readonly Rope[] Ropes = new Rope[2];

        float m_Yaw;
        float m_Hitstun, m_Snare, m_DodgeUntil, m_DashCd, m_ZipTimer, m_ChargeTimer, m_RegenDelay;
        Vector3 m_ZipDir, m_ChargeDir;
        float m_LastGroundedTime, m_JumpTime = -9f, m_AirborneSince;
        bool m_DoubleJumpUsed;
        Vector3 m_WallNormal = Vector3.forward;
        float m_WallTime = -9f;
        float m_SplatCooldown;
        float m_SlamStartY;
        float m_FallSpeed;
        bool m_JumpedThisPress;
        bool m_JumpConsumed;

        public void Bind(PlayerNet net)
        {
            m_Net = net;
            m_Cc = GetComponent<CharacterController>();
            m_Yaw = transform.eulerAngles.y;
        }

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

            KitId kit = m_Net.KitValue;
            m_Hitstun -= dt;
            m_Snare -= dt;
            m_DashCd -= dt;
            m_RegenDelay -= dt;
            m_SplatCooldown -= dt;

            bool control = m_Hitstun <= 0f;
            float runSpeed = Kits.RunSpeed(kit) * (Snared ? 0.45f : 1f);
            Vector3 wish = control ? input.WishDir : Vector3.zero;

            UpdateRopes(input, kit, dt);

            if (control)
            {
                switch (kit)
                {
                    case KitId.TwinAnchor: AnchorAbilities(input, wish, dt); break;
                    case KitId.WebSlinger: WebAbilities(input, wish, dt); break;
                    case KitId.RocketBreaker: RocketAbilities(input, wish, dt); break;
                }
                HandleJump(input, kit);
            }
            if (!input.JumpHeld) m_JumpedThisPress = false;

            bool anyAttached = Ropes[0].Attached || Ropes[1].Attached;

            // ---------------- velocity
            if (m_ZipTimer > 0f)
            {
                m_ZipTimer -= dt;
                Velocity = m_ZipDir * 36f;
                if (m_ZipTimer <= 0f) Velocity *= 0.55f;
            }
            else if (m_ChargeTimer > 0f)
            {
                m_ChargeTimer -= dt;
                Velocity = m_ChargeDir * 31f;
                if (m_ChargeTimer <= 0f) Velocity *= 0.45f;
            }
            else if (Slamming)
            {
                Velocity = new Vector3(Velocity.x * 0.9f, -52f, Velocity.z * 0.9f);
            }
            else if (Climbing)
            {
                Vector3 side = Vector3.ProjectOnPlane(wish, m_WallNormal);
                side.y = 0f;
                Velocity = Vector3.up * 10.5f - m_WallNormal * 3f + side * 4f;
            }
            else
            {
                bool groundMode = Grounded && !anyAttached && m_Hitstun <= 0f;
                if (groundMode)
                {
                    Vector3 flat = Util.Flat(Velocity);
                    float speed = flat.magnitude;
                    float friction = wish.sqrMagnitude > 0.01f ? 7f : 12f;
                    if (speed > runSpeed * 1.25f) friction = 3f; // keep some slide after landing at speed
                    if (speed > 0.01f)
                    {
                        float drop = Mathf.Max(speed, 3f) * friction * dt;
                        flat *= Mathf.Max(0f, speed - drop) / speed;
                    }
                    if (wish.sqrMagnitude > 0.0001f)
                    {
                        Vector3 wn = wish.normalized;
                        float target = runSpeed * Mathf.Clamp01(wish.magnitude);
                        float add = target - Vector3.Dot(flat, wn);
                        if (add > 0f) flat += wn * Mathf.Min(90f * dt, add);
                    }
                    Velocity.x = flat.x;
                    Velocity.z = flat.z;
                    if (Velocity.y < 0f) Velocity.y = -2f;
                }
                else
                {
                    if (Grounded && m_Hitstun > 0f)
                    {
                        // launched along the ground: slide with light friction
                        Vector3 flat = Util.Flat(Velocity);
                        flat *= Mathf.Exp(-2.5f * dt);
                        Velocity.x = flat.x; Velocity.z = flat.z;
                    }
                    if (wish.sqrMagnitude > 0.0001f)
                    {
                        Vector3 wn = wish.normalized;
                        float add = 10f - Vector3.Dot(Velocity, wn);
                        if (add > 0f) Velocity += wn * Mathf.Min(26f * dt, add);
                    }
                    float g = Gravity;
                    if (kit == KitId.WebSlinger && anyAttached) g *= 1.25f;
                    Velocity.y -= g * dt;
                    float sp = Velocity.magnitude;
                    if (sp > 40f) Velocity *= Mathf.Exp(-(sp - 40f) * 0.012f * dt);
                }
            }

            ApplyRopeForces(kit, input, dt);

            if (Velocity.sqrMagnitude > MaxSpeed * MaxSpeed) Velocity = Velocity.normalized * MaxSpeed;

            // ---------------- integrate
            bool wasGrounded = Grounded;
            float preY = Velocity.y;
            m_Cc.Move(Velocity * dt);
            ApplyRopeConstraints(kit, dt);
            GroundCheck();

            if (!Grounded) m_FallSpeed = Mathf.Max(m_FallSpeed, -Velocity.y);
            if (Grounded && !wasGrounded) OnLanded(Mathf.Max(m_FallSpeed, -preY));
            if (!Grounded && wasGrounded) m_AirborneSince = Time.time;
            if (Grounded)
            {
                m_LastGroundedTime = Time.time;
                m_DoubleJumpUsed = false;
                m_FallSpeed = 0f;
            }

            RegenResource(kit, dt);
            UpdateFacing(input, dt);
        }

        // ------------------------------------------------------------------ abilities

        void HandleJump(InputFrame input, KitId kit)
        {
            if (!input.JumpDown || m_JumpConsumed || Slamming || Zipping || Charging) return;
            bool coyote = Time.time - m_LastGroundedTime < 0.12f && Time.time - m_JumpTime > 0.2f;
            bool wallRecent = Time.time - m_WallTime < 0.2f;

            if (Grounded || coyote)
            {
                Velocity.y = kit == KitId.RocketBreaker ? 9f : 9.8f;
                Grounded = false;
                m_JumpTime = Time.time;
                m_JumpedThisPress = true;
                return;
            }

            if (kit == KitId.WebSlinger)
            {
                if (Climbing || wallRecent)
                {
                    Climbing = false;
                    Velocity = m_WallNormal * 12f + Vector3.up * 10f + input.WishDir * 3f;
                    m_JumpTime = Time.time;
                    m_DoubleJumpUsed = false;
                    m_JumpedThisPress = true;
                    FX.Dust(transform.position + Vector3.up, 6, 4f, 0.8f);
                }
                else if (!m_DoubleJumpUsed && !(Ropes[0].Attached || Ropes[1].Attached))
                {
                    m_DoubleJumpUsed = true;
                    Vector3 flat = Util.Flat(Velocity);
                    Vector3 wish = input.WishDir;
                    if (wish.sqrMagnitude > 0.01f) flat = Vector3.Lerp(flat, wish * Mathf.Max(flat.magnitude, 9f), 0.6f);
                    Velocity = new Vector3(flat.x, 10.5f, flat.z);
                    m_JumpTime = Time.time;
                    m_JumpedThisPress = true;
                    FX.Ring(transform.position + Vector3.up * 0.3f, 2f, new Color(1f, 1f, 1f, 0.5f));
                    Sfx.Play(SfxId.Jump, transform.position, 0.7f, 1.2f);
                }
            }
        }

        void AnchorAbilities(InputFrame input, Vector3 wish, float dt)
        {
            if (!Snared)
            {
                if (input.HookLDown) FireRope(0, input, -2.8f, 95f, RopeMode.Anchor, 340f);
                if (input.HookRDown) FireRope(1, input, 2.8f, 95f, RopeMode.Anchor, 340f);
            }
            if (!input.HookLHeld && Ropes[0].State != RopeState.None) Release(0);
            if (!input.HookRHeld && Ropes[1].State != RopeState.None) Release(1);

            bool anyAttached = Ropes[0].Attached || Ropes[1].Attached;
            if (anyAttached && input.JumpHeld && Resource > 0f)
            {
                Vector3 toAnchor = AverageAnchorDir();
                Vector3 dir = (toAnchor * 0.55f + input.AimDir.normalized * 0.45f).normalized;
                Velocity += dir * 44f * dt + Vector3.up * 6f * dt;
                Resource -= 22f * dt;
                m_RegenDelay = 0.6f;
                Boosting = true;
            }

            if (input.DashDown && m_DashCd <= 0f && Resource >= 12f)
            {
                Vector3 dir = wish.sqrMagnitude > 0.01f ? wish.normalized : input.FlatForward;
                if (!Grounded && input.Move.y > 0.3f && Mathf.Abs(input.Move.x) < 0.5f) dir = input.AimDir.normalized;
                float sp = Mathf.Max(21f, Velocity.magnitude);
                Velocity = Vector3.Lerp(Velocity, dir * sp, 0.85f);
                if (Grounded) Velocity.y = Mathf.Max(Velocity.y, 3f);
                Resource -= 12f;
                m_RegenDelay = 0.5f;
                m_DashCd = DashCooldownFor(KitId.TwinAnchor);
                m_DodgeUntil = Time.time + 0.22f;
                for (int i = 0; i < 8; i++) FX.Puff(transform.position + Vector3.up, -dir * 6f + Random.insideUnitSphere * 2f, 0.6f);
            }
        }

        void WebAbilities(InputFrame input, Vector3 wish, float dt)
        {
            if (!Snared)
            {
                if (input.HookLDown) FireRope(0, input, 0f, 78f, RopeMode.Web, 450f);
                if (input.HookRDown) FireRope(1, input, 0f, 78f, RopeMode.Web, 450f);
            }

            for (int s = 0; s < 2; s++)
            {
                bool held = s == 0 ? input.HookLHeld : input.HookRHeld;
                if (!held && Ropes[s].State != RopeState.None)
                {
                    bool wasAttached = Ropes[s].Attached;
                    Release(s);
                    if (wasAttached && Velocity.magnitude > 10f && !(Ropes[0].Attached || Ropes[1].Attached))
                        Velocity += Vector3.up * 4f + Util.Flat(Velocity).normalized * 2.5f; // release fling
                }
            }

            bool anyAttached = Ropes[0].Attached || Ropes[1].Attached;
            if (anyAttached && input.JumpDown)
            {
                // jump off the web line
                ReleaseAll();
                Velocity += Vector3.up * 8.5f + Util.Flat(Velocity).normalized * 3f;
                m_DoubleJumpUsed = false;
                m_JumpTime = Time.time;
                m_JumpedThisPress = true;
                m_JumpConsumed = true;
                Sfx.Play(SfxId.Jump, transform.position, 0.8f, 1.1f);
            }

            // wall climbing
            bool wallRecent = Time.time - m_WallTime < 0.12f;
            bool wantClimb = wallRecent && input.Move.y > 0.5f && Vector3.Dot(input.FlatForward, -m_WallNormal) > 0.35f && !anyAttached;
            if (Climbing && !wantClimb)
            {
                Climbing = false;
                if (input.Move.y > 0.5f && !wallRecent)
                {
                    // reached the top: vault over the edge
                    Velocity = Vector3.up * 7.5f - m_WallNormal * 4f;
                }
            }
            else if (wantClimb && !Climbing && Time.time - m_JumpTime > 0.25f)
            {
                Climbing = true;
                m_DoubleJumpUsed = false;
            }

            // web zip (dash)
            if (input.DashDown && m_DashCd <= 0f)
            {
                Vector3 p = FindAimPoint(input, 0f, 34f, out bool hit);
                Vector3 from = transform.position + Vector3.up * 1.2f;
                m_ZipDir = hit ? (p - from).normalized : input.AimDir.normalized;
                if (Grounded && m_ZipDir.y < 0.1f) m_ZipDir = (m_ZipDir + Vector3.up * 0.2f).normalized;
                m_ZipTimer = 0.2f;
                m_DashCd = DashCooldownFor(KitId.WebSlinger);
                m_DodgeUntil = Time.time + 0.25f;
                Climbing = false;
                ReleaseAll();
                Sfx.Play(SfxId.WebFire, transform.position, 0.9f, 0.8f);
            }
        }

        void RocketAbilities(InputFrame input, Vector3 wish, float dt)
        {
            if (!input.HookLHeld && !input.HookRHeld && Ropes[0].State != RopeState.None) Release(0);

            // jetpack: hold Space in the air
            bool canJet = !Grounded && input.JumpHeld && Resource > 0f && !Slamming && !Charging && (!m_JumpedThisPress || Time.time - m_JumpTime > 0.22f);
            if (canJet)
            {
                Velocity.y += 37f * dt;
                if (Velocity.y > 13f) Velocity.y = 13f;
                Velocity += wish * 9f * dt;
                Resource -= 25f * dt;
                m_RegenDelay = 0.5f;
                Boosting = true;
            }

            if (input.DashDown && m_DashCd <= 0f && !Slamming)
            {
                // charge where you look, but keep it within +-25 degrees of horizontal
                Vector3 aim = input.AimDir.normalized;
                float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(aim.y, -1f, 1f)) * Mathf.Rad2Deg, -25f, 25f) * Mathf.Deg2Rad;
                m_ChargeDir = (input.FlatForward * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch)).normalized;
                m_ChargeTimer = 0.38f;
                m_DashCd = DashCooldownFor(KitId.RocketBreaker);
                ReleaseAll();
            }
        }

        public static float DashCooldownFor(KitId kit)
        {
            switch (kit)
            {
                case KitId.WebSlinger: return 1.0f;
                case KitId.RocketBreaker: return 1.8f;
                default: return 0.55f;
            }
        }

        void RegenResource(KitId kit, float dt)
        {
            if (kit == KitId.WebSlinger)
            {
                Resource = (1f - DashCooldown01) * MaxResource;
                return;
            }
            if (m_RegenDelay > 0f) return;
            float rate = kit == KitId.TwinAnchor ? (Grounded ? 32f : 7f) : (Grounded ? 38f : 0f);
            Resource = Mathf.Min(MaxResource, Resource + rate * dt);
        }

        // ------------------------------------------------------------------ ropes

        public Vector3 RopeOrigin(int slot)
        {
            KitId kit = m_Net != null ? m_Net.KitValue : KitId.TwinAnchor;
            Vector3 p = transform.position;
            switch (kit)
            {
                case KitId.WebSlinger: return p + Vector3.up * 1.45f;
                case KitId.RocketBreaker: return p + Vector3.up * 1.3f + transform.right * 0.35f;
                default: return p + Vector3.up * 0.95f + transform.right * (slot == 0 ? -0.32f : 0.32f);
            }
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
                float[] sides = { 0f, -18f, 18f };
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
                // attach to whatever is between the hand and the aimed point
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
                TravelTime = Mathf.Clamp(dist / speed, 0.03f, 0.35f),
                Miss = !hit,
            };
            if (m_Net.IsLocalHuman || m_Net.IsBot)
                Sfx.Play(mode == RopeMode.Web ? SfxId.WebFire : SfxId.HookFire, origin, m_Net.IsLocalHuman ? 0.8f : 0.6f);
        }

        /// <summary>Harpoon hit the world: attach immediately and reel in.</summary>
        public void AttachHarpoon(Vector3 point)
        {
            Ropes[0] = new Rope
            {
                State = RopeState.Attached,
                Mode = RopeMode.Harpoon,
                Anchor = point,
                FireTime = Time.time - 1f,
                TravelTime = 0.01f,
                Length = Vector3.Distance(RopeOrigin(0), point),
            };
            if (Grounded) Velocity.y = Mathf.Max(Velocity.y, 4f);
        }

        void UpdateRopes(InputFrame input, KitId kit, float dt)
        {
            for (int s = 0; s < 2; s++)
            {
                ref Rope r = ref Ropes[s];
                if (r.State == RopeState.Flying && Time.time >= r.FireTime + r.TravelTime)
                {
                    if (r.Miss)
                    {
                        r.State = RopeState.None;
                    }
                    else
                    {
                        r.State = RopeState.Attached;
                        float dist = Vector3.Distance(RopeOrigin(s), r.Anchor);
                        r.Length = dist;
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

        void ApplyRopeForces(KitId kit, InputFrame input, float dt)
        {
            bool any = false;
            for (int s = 0; s < 2; s++)
            {
                ref Rope r = ref Ropes[s];
                if (!r.Attached) continue;
                any = true;
                Vector3 o = RopeOrigin(s);
                Vector3 d = r.Anchor - o;
                float dist = d.magnitude;
                if (dist < 0.01f) continue;
                Vector3 n = d / dist;

                switch (r.Mode)
                {
                    case RopeMode.Anchor:
                        Velocity += n * 24f * dt;
                        break;
                    case RopeMode.Harpoon:
                        Velocity += n * 60f * dt;
                        break;
                    case RopeMode.Web:
                        // pumping the swing
                        Vector3 wish = input.WishDir;
                        if (wish.sqrMagnitude > 0.01f && m_Hitstun <= 0f) Velocity += Vector3.ProjectOnPlane(wish, n) * 15f * dt;
                        break;
                }
            }
            if (any && Grounded) Velocity.y = Mathf.Max(Velocity.y, 1.5f);
        }

        void ApplyRopeConstraints(KitId kit, float dt)
        {
            for (int s = 0; s < 2; s++)
            {
                ref Rope r = ref Ropes[s];
                if (!r.Attached) continue;
                Vector3 o = RopeOrigin(s);
                Vector3 d = r.Anchor - o;
                float dist = d.magnitude;
                if (dist < 0.01f) continue;
                Vector3 n = d / dist;

                switch (r.Mode)
                {
                    case RopeMode.Anchor:
                        r.Length = Mathf.Max(2f, Mathf.Min(r.Length, dist) - 5f * dt); // winch never gives slack
                        if (dist < 2.2f) { Release(s); continue; }
                        break;
                    case RopeMode.Harpoon:
                        r.Length = Mathf.Max(1.5f, Mathf.Min(r.Length, dist) - 18f * dt);
                        if (dist < 2.5f) { Release(s); Velocity *= 0.5f; continue; }
                        break;
                    case RopeMode.Web:
                        if (Time.time - (r.FireTime + r.TravelTime) < 0.45f) r.Length = Mathf.Max(3f, r.Length - 9f * dt); // initial tug
                        if (Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, 3.2f, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                            r.Length = Mathf.Max(3f, r.Length - 12f * dt); // don't drag along the ground
                        if (r.Anchor.y < transform.position.y - 2f) r.Length = Mathf.Min(r.Length, dist); // webbed something below: act like a tether
                        break;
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

        // ------------------------------------------------------------------ combat hooks

        public void StartSlam()
        {
            Slamming = true;
            m_SlamStartY = transform.position.y;
            ReleaseAll();
            Climbing = false;
        }

        public void CancelMoves()
        {
            Slamming = false;
            m_ZipTimer = 0f;
            m_ChargeTimer = 0f;
            Climbing = false;
        }

        public void Lunge(Vector3 dir, float speed)
        {
            if (speed <= 0f) return;
            Vector3 flat = Util.Flat(Velocity);
            float along = Vector3.Dot(flat, dir);
            if (along < speed) Velocity += dir * (speed - Mathf.Max(0f, along));
        }

        public void ApplyKnockback(Vector3 kb, byte fx, HitKind kind)
        {
            if (m_Net == null || m_Net.Dead.Value) return;
            if ((fx & HitFx.Pull) != 0) Velocity = kb;
            else Velocity = Velocity * 0.25f + kb;

            float stun = Mathf.Clamp(kb.magnitude * 0.022f, 0.12f, 0.55f);
            if ((fx & HitFx.Heavy) != 0) stun += 0.15f;
            m_Hitstun = Mathf.Max(m_Hitstun, stun);

            if ((fx & HitFx.CutRopes) != 0 || kb.magnitude > 17f) ReleaseAll();
            if ((fx & HitFx.Snare) != 0)
            {
                m_Snare = 1.4f;
                ReleaseAll();
            }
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
            Resource = MaxResource;
            m_Hitstun = 0f;
            m_Snare = 0f;
            m_DashCd = 0f;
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

                if (m_Hitstun > 0f && into > 17f && m_SplatCooldown <= 0f)
                {
                    m_SplatCooldown = 0.8f;
                    m_Net.SplatRpc(into, hit.point);
                    FX.Dust(hit.point, 14, 6f, 1.4f);
                    FX.Hit(hit.point, n, m_Net.PlayerColor, 1.2f);
                    Sfx.Play(SfxId.Splat, hit.point, 1f);
                    if (m_Net.IsLocalHuman && CameraRig.Instance != null) CameraRig.Instance.AddShake(0.7f, -n);
                    m_Hitstun = Mathf.Max(m_Hitstun, 0.35f);
                }
            }

            if (into > 0f)
            {
                // slide along whatever we hit
                if (n.y < -0.5f && Velocity.y > 0f) Velocity.y = 0f; // ceiling
                else Velocity += n * into;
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

        void OnLanded(float impact)
        {
            if (Slamming)
            {
                Slamming = false;
                float height = Mathf.Max(0f, m_SlamStartY - transform.position.y);
                m_Net.Combat.OnSlamLanded(height);
            }
            Climbing = false;
        }

        void UpdateFacing(InputFrame input, float dt)
        {
            float target = m_Yaw;
            Vector3 flat = Util.Flat(Velocity);
            if (m_Net.Combat.FaceAim) target = input.Yaw;
            else if (Climbing) target = Quaternion.LookRotation(-m_WallNormal).eulerAngles.y;
            else if (flat.sqrMagnitude > 2.25f) target = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            float sharp = m_Net.Combat.FaceAim ? 30f : 14f;
            m_Yaw = Mathf.LerpAngle(m_Yaw, target, 1f - Mathf.Exp(-sharp * dt));
            transform.rotation = Quaternion.Euler(0f, m_Yaw, 0f);
        }

        // ------------------------------------------------------------------ replication

        public void PublishState()
        {
            if (m_Net == null || !m_Net.Simulates) return;
            byte f = 0;
            if (Grounded) f |= MoveFlags.Grounded;
            if (Boosting) f |= MoveFlags.Boosting;
            if (Climbing) f |= MoveFlags.WallClimb;
            if (Slamming) f |= MoveFlags.Slamming;
            if (Time.time < m_DodgeUntil) f |= MoveFlags.Dodging;
            if (m_Net.Combat.Spinning) f |= MoveFlags.Spinning;
            if (Charging) f |= MoveFlags.Charging;
            if (Stunned) f |= MoveFlags.Stunned;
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
