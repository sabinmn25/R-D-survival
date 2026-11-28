using System.Collections.Generic;
using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// Weapons (blades + 7 guns via the weapon wheel), the T takedown, skills and gameplay projectiles.
    /// Runs on the owner; hits are detected here and reported through PlayerNet.ReportHit
    /// (instant local feedback + server validation).
    /// </summary>
    public class PlayerCombat : MonoBehaviour
    {
        PlayerNet m_Net;
        PlayerMotor m_Motor;

        // ---- weapons
        WeaponId m_Weapon = WeaponId.Blades;
        readonly int[] m_Mag = new int[Arsenal.WeaponCount];
        float m_NextFire, m_ReloadEnd = -1f, m_Bloom;
        float m_RailFireAt = -1f;
        Vector3 m_RailDir;
        PlayerNet m_LockCandidate;
        float m_LockTime;
        int m_Seed = 1;

        // ---- blades
        bool m_Attacking;
        AttackSpec m_Spec;
        float m_AttackTime;
        int m_ComboIndex;
        float m_ComboResetAt;
        bool m_Queued, m_StrikeStarted;
        Vector3 m_AttackDir = Vector3.forward;
        Vector3 m_SweepPrev;
        float m_FireHeldTime;
        readonly HashSet<PlayerNet> m_HitThisSwing = new HashSet<PlayerNet>();

        // ---- takedown / skills
        float m_TakedownCd;
        readonly float[] m_SkillCd = new float[2];
        readonly float[] m_SkillCdMax = { 1f, 1f };
        float m_FollowUntil;
        PlayerNet m_FollowTarget;
        float m_FaceAimUntil;

        static readonly Collider[] s_Cols = new Collider[24];
        static readonly RaycastHit[] s_Hits = new RaycastHit[24];
        static readonly Dictionary<PlayerNet, float> s_PelletDamage = new Dictionary<PlayerNet, float>();

        class Projectile
        {
            public byte Kind;
            public Vector3 Pos, Vel;
            public float Life, Age;
            public PlayerNet Target;
            public HashSet<PlayerNet> Hit;
        }

        readonly List<Projectile> m_Projectiles = new List<Projectile>();

        // ---- public state for HUD / visuals
        public WeaponId Weapon => m_Weapon;
        public bool FaceAim => m_Attacking || Time.time < m_FaceAimUntil;
        public bool Aiming => m_Weapon != WeaponId.Blades && Time.time < m_FaceAimUntil;
        public bool Spinning => m_Attacking && m_Spec.Style == AttackStyle.Spin;
        public bool ChargingSwing => m_RailFireAt > 0f;
        public int Ammo => m_Mag[(int)m_Weapon];
        public bool Reloading => m_ReloadEnd > 0f;
        public float Reload01 => Reloading ? 1f - Mathf.Clamp01((m_ReloadEnd - Time.time) / Arsenal.Gun(m_Weapon).Reload) : 0f;
        public float Bloom => m_Bloom;
        public float TakedownCooldownLeft => Mathf.Max(0f, m_TakedownCd);
        public float SkillCooldownLeft(int slot) => Mathf.Max(0f, m_SkillCd[slot]);
        public float SkillCooldownMax(int slot) => m_SkillCdMax[slot];
        public bool FollowUpActive => Time.time < m_FollowUntil && m_FollowTarget != null;
        /// <summary>Enemy under the reticle (local human only): name tag highlight, aim assist, takedown prompt.</summary>
        public PlayerNet LockTarget { get; private set; }
        /// <summary>Rocket lock-on (after holding the reticle on someone).</summary>
        public PlayerNet RocketLock { get; private set; }
        public float RocketLock01 => m_Weapon == WeaponId.Rocket && m_LockCandidate != null ? Mathf.Clamp01(m_LockTime / 0.7f) : 0f;
        public PlayerNet TakedownTarget { get; private set; }

        public void Bind(PlayerNet net)
        {
            m_Net = net;
            m_Motor = net.Motor;
            for (int i = 0; i < m_Mag.Length; i++) m_Mag[i] = Arsenal.Gun((WeaponId)i).Magazine;
            m_Weapon = net.WeaponValue;
        }

        public void CancelAll()
        {
            m_Attacking = false;
            m_Queued = false;
            m_RailFireAt = -1f;
            m_Projectiles.Clear();
        }

        public void OnLoadoutChanged()
        {
            CancelAll();
            if (!CanHold(m_Weapon)) Equip(m_Net.Gear.First);
        }

        public void OnRespawned()
        {
            m_SkillCd[0] = m_SkillCd[1] = 0f;
            m_TakedownCd = 0f;
            for (int i = 0; i < m_Mag.Length; i++) m_Mag[i] = Arsenal.Gun((WeaponId)i).Magazine;
            m_ReloadEnd = -1f;
            CancelAll();
            if (!CanHold(m_Weapon)) Equip(m_Net.Gear.First);
        }

        public void OnGotHit()
        {
            m_Attacking = false;
            m_Queued = false;
            m_RailFireAt = -1f;
        }

        Vector3 Center => transform.position + Vector3.up * 1.05f;

        Vector3 Muzzle
        {
            get
            {
                Vector3 m = m_Net.Visual.MuzzlePosition;
                return m.sqrMagnitude > 0.01f ? m : Center + transform.right * 0.3f + transform.forward * 0.6f + Vector3.up * 0.3f;
            }
        }

        // ------------------------------------------------------------------ main step

        public void Tick(InputFrame input, float dt)
        {
            if (m_Net == null) return;
            if (m_Net.Dead.Value) { CancelAll(); return; }
            if (dt <= 0f) return; // hit-stop

            m_SkillCd[0] -= dt;
            m_SkillCd[1] -= dt;
            m_TakedownCd -= dt;
            m_Bloom = Mathf.Max(0f, m_Bloom - dt * 5f);

            if (input.EquipWeapon > 0) Equip((WeaponId)(input.EquipWeapon - 1));
            if (!CanHold(m_Weapon)) Equip(m_Net.Gear.First);
            if (m_ReloadEnd > 0f && Time.time >= m_ReloadEnd)
            {
                m_ReloadEnd = -1f;
                m_Mag[(int)m_Weapon] = Arsenal.Gun(m_Weapon).Magazine;
            }

            UpdateLock(input, dt);
            UpdateProjectiles(dt);

            bool canAct = !m_Motor.Stunned && !m_Motor.Diving;
            if (!canAct)
            {
                m_Attacking = false;
                m_RailFireAt = -1f;
            }

            if (m_Weapon == WeaponId.Blades) BladesTick(input, dt, canAct);
            else if (canAct) GunTick(input);

            if (m_RailFireAt > 0f && Time.time >= m_RailFireAt) FireRail();

            if (canAct)
            {
                if (input.TakedownDown) TryTakedown(input);
                if (input.Skill1Down) CastSkill(0, input);
                if (input.Skill2Down) CastSkill(1, input);
            }
        }

        /// <summary>A weapon can be held if it is one of the 5 carried and the gear allows it (blades = anchor only).</summary>
        public bool CanHold(WeaponId w)
        {
            var l = m_Net.Gear;
            return l.Has(w) && Arsenal.Usable(w, l.Gear);
        }

        public void Equip(WeaponId w)
        {
            if (!CanHold(w) || w == m_Weapon) return;
            m_Weapon = w;
            m_Attacking = false;
            m_RailFireAt = -1f;
            m_ReloadEnd = m_Mag[(int)w] <= 0 && w != WeaponId.Blades ? Time.time + Arsenal.Gun(w).Reload : -1f;
            m_NextFire = Time.time + 0.2f;
            if (m_Net.WeaponVar.Value != (byte)w) m_Net.WeaponVar.Value = (byte)w;
            Sfx.Play(SfxId.Click, Center, 0.6f, 0.8f);
        }

        void UpdateLock(InputFrame input, float dt)
        {
            PlayerNet best = null;
            float bestScore = float.MaxValue;
            Vector3 eye = input.AimOrigin;
            foreach (var p in PlayerNet.All)
            {
                if (p == null || p == m_Net || !p.IsAlive) continue;
                Vector3 to = p.Center - eye;
                float d = to.magnitude;
                if (d > 260f) continue;
                float ang = Vector3.Angle(input.AimDir, to);
                if (ang > 9f) continue;
                float score = ang * 2f + d * 0.05f;
                if (score < bestScore) { bestScore = score; best = p; }
            }
            LockTarget = best;

            // rocket lock: keep someone in the reticle for 0.7 s
            if (m_Weapon == WeaponId.Rocket && best != null && best == m_LockCandidate) m_LockTime += dt;
            else { m_LockCandidate = m_Weapon == WeaponId.Rocket ? best : null; m_LockTime = 0f; }
            if (m_LockTime >= 0.7f) RocketLock = m_LockCandidate;
            else if (RocketLock != null && (m_Weapon != WeaponId.Rocket || !RocketLock.IsAlive || m_LockCandidate != RocketLock)) RocketLock = null;

            // takedown prompt: an enemy right in front of you
            TakedownTarget = FindTarget(Util.Flat(input.AimDir).sqrMagnitude > 0.01f ? input.AimDir : transform.forward, 2.9f, 80f);
        }

        // ------------------------------------------------------------------ guns

        void GunTick(InputFrame input)
        {
            GunSpec g = Arsenal.Gun(m_Weapon);
            if (Reloading) return;
            if (m_Mag[(int)m_Weapon] <= 0) { StartReload(); return; }
            bool trigger = g.Automatic ? input.FireHeld : input.FireDown;
            if (!trigger || Time.time < m_NextFire || m_RailFireAt > 0f) return;
            m_NextFire = Time.time + g.Interval;
            m_Mag[(int)m_Weapon]--;
            m_FaceAimUntil = Time.time + 0.9f;

            Vector3 muzzle = Muzzle;
            Vector3 aimPoint = AimPoint(input, g.Range);
            Vector3 dir = (aimPoint - muzzle).normalized;
            if (LockTarget != null && g.Assist > 0f)
            {
                Vector3 to = LockTarget.Center + Vector3.up * 0.15f - muzzle;
                if (Vector3.Angle(dir, to) < g.Assist && to.magnitude < g.Range) dir = to.normalized; // bullet magnetism
            }

            switch (g.Mode)
            {
                case FireMode.Hitscan:
                case FireMode.Pellets:
                    FireBullets(g, muzzle, dir);
                    break;
                case FireMode.Beam:
                    m_RailFireAt = Time.time + 0.2f; // short charge, then the beam
                    m_RailDir = dir;
                    Sfx.Play(SfxId.Charge, muzzle, 0.9f, 1.8f);
                    break;
                case FireMode.Homing:
                    FireRocket(muzzle, dir);
                    break;
                case FireMode.Wave:
                    FireWave(muzzle, dir);
                    break;
                case FireMode.Cone:
                    FireBlaster(g, muzzle, dir);
                    break;
            }

            if (g.SelfPush > 0f) m_Motor.Velocity -= dir * g.SelfPush * (m_Motor.Grounded ? 0.5f : 1f); // recoil push (shotgun jumps!)
            if (m_Net.IsLocalHuman && CameraRig.Instance != null) CameraRig.Instance.Recoil(g.Kick);
            m_Net.Visual.PlayShot(m_Weapon);
            if (m_Mag[(int)m_Weapon] <= 0) StartReload();
        }

        void StartReload()
        {
            if (Reloading || m_Weapon == WeaponId.Blades) return;
            m_ReloadEnd = Time.time + Arsenal.Gun(m_Weapon).Reload;
            Sfx.Play(SfxId.Reload, Center, 0.6f);
        }

        Vector3 AimPoint(InputFrame input, float range)
        {
            Vector3 dir = input.AimDir.normalized;
            float skip = Mathf.Max(0f, Vector3.Dot(Center - input.AimOrigin, dir) - 0.5f);
            Vector3 o = input.AimOrigin + dir * skip;
            if (Util.AnyRay(o, dir, range, transform, out RaycastHit h)) return h.point;
            return o + dir * range;
        }

        static Vector3 Spread(Vector3 dir, float deg, System.Random rng)
        {
            if (deg <= 0f) return dir;
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float r = Mathf.Sqrt((float)rng.NextDouble()) * deg;
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            if (right.sqrMagnitude < 0.001f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(dir, right);
            return (Quaternion.AngleAxis(Mathf.Cos(a) * r, up) * Quaternion.AngleAxis(Mathf.Sin(a) * r, right) * dir).normalized;
        }

        void FireBullets(GunSpec g, Vector3 muzzle, Vector3 dir)
        {
            int seed = ++m_Seed * 7919 + (int)m_Net.NetworkObjectId;
            var rng = new System.Random(seed);
            s_PelletDamage.Clear();
            Vector3 mainEnd = muzzle + dir * g.Range;
            byte tags = 0;
            for (int i = 0; i < Mathf.Max(1, g.Pellets); i++)
            {
                Vector3 d = Spread(dir, g.Spread + m_Bloom, rng);
                Vector3 end;
                if (Util.AnyRay(muzzle, d, g.Range, transform, out RaycastHit h))
                {
                    end = h.point;
                    PlayerNet p = h.collider.GetComponent<PlayerNet>();
                    if (p != null && p.IsAlive)
                    {
                        float dmg = g.Damage;
                        if (g.Mode == FireMode.Pellets) dmg *= Mathf.Lerp(1f, 0.35f, h.distance / g.Range);
                        if (h.point.y > p.transform.position.y + 1.55f) { dmg *= 1.6f; tags |= HitTags.Head; }
                        s_PelletDamage.TryGetValue(p, out float acc);
                        s_PelletDamage[p] = acc + dmg;
                    }
                    else FX.BulletImpact(h.point, h.normal);
                }
                else end = muzzle + d * g.Range;
                if (i == 0) mainEnd = end;
            }
            foreach (var kv in s_PelletDamage)
            {
                PlayerNet p = kv.Key;
                Vector3 kb = dir * g.Knockback * (g.Mode == FireMode.Pellets ? 3f : 1f);
                byte fx = g.Mode == FireMode.Pellets && kv.Value > 30f ? HitFx.Heavy : HitFx.None;
                m_Net.ReportHit(p, kv.Value, kb, p.Center - dir * 0.3f, HitKind.Bullet, fx, tags, g.Mode == FireMode.Pellets ? 0.06f : 0.015f, g.Mode == FireMode.Pellets ? 0.35f : 0.06f);
            }
            m_Bloom = Mathf.Min(m_Bloom + (g.Automatic ? 0.55f : 2f), 4.5f);
            FX.Shot(m_Weapon, muzzle, mainEnd, seed, m_Net.PlayerColor);
            m_Net.ShotFxRpc((byte)m_Weapon, muzzle, mainEnd, seed);
            Sfx.Play(Sfx.GunSound(m_Weapon), muzzle, m_Net.IsLocalHuman ? 0.8f : 0.9f);
        }

        void FireRail()
        {
            m_RailFireAt = -1f;
            GunSpec g = Arsenal.Gun(WeaponId.Railgun);
            Vector3 muzzle = Muzzle;
            Vector3 dir = m_RailDir;
            float wallDist = g.Range;
            if (Util.WorldRay(muzzle, dir, g.Range, out RaycastHit wh)) wallDist = wh.distance;
            int n = Physics.SphereCastNonAlloc(muzzle, 0.35f, dir, s_Hits, wallDist, Layers.PlayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                PlayerNet p = s_Hits[i].collider.GetComponent<PlayerNet>();
                if (p == null || p == m_Net || !p.IsAlive) continue;
                byte tags = 0;
                float dmg = g.Damage;
                if (s_Hits[i].point.y > p.transform.position.y + 1.55f) { dmg *= 1.3f; tags |= HitTags.Head; }
                m_Net.ReportHit(p, dmg, dir * g.Knockback + Vector3.up * 3f, p.Center, HitKind.Rail, (byte)(HitFx.Heavy | HitFx.CutRopes), tags, 0.09f, 0.6f);
            }
            Vector3 end = muzzle + dir * wallDist;
            if (wallDist < g.Range) FX.BulletImpact(end, -dir);
            FX.Shot(WeaponId.Railgun, muzzle, end, 0, m_Net.PlayerColor);
            m_Net.ShotFxRpc((byte)WeaponId.Railgun, muzzle, end, 0);
            Sfx.Play(SfxId.Rail, muzzle, 1f);
            m_Motor.Velocity -= dir * g.SelfPush;
            if (m_Net.IsLocalHuman && CameraRig.Instance != null) CameraRig.Instance.Recoil(g.Kick);
        }

        void FireRocket(Vector3 muzzle, Vector3 dir)
        {
            PlayerNet target = RocketLock;
            m_Projectiles.Add(new Projectile { Kind = FX.ProjRocket, Pos = muzzle, Vel = dir * 46f, Life = 5f, Target = target });
            FX.SpawnRocket(muzzle, dir, target);
            m_Net.RocketFxRpc(muzzle, dir, target != null ? target.NetworkObjectId : ulong.MaxValue);
            Sfx.Play(SfxId.Rocket, muzzle, 1f);
        }

        void FireWave(Vector3 muzzle, Vector3 dir)
        {
            m_Projectiles.Add(new Projectile { Kind = FX.ProjWave, Pos = muzzle, Vel = dir * 55f, Life = 0.9f, Hit = new HashSet<PlayerNet>() });
            FX.Shot(WeaponId.WaveCannon, muzzle, muzzle + dir * 50f, 0, m_Net.PlayerColor);
            m_Net.ShotFxRpc((byte)WeaponId.WaveCannon, muzzle, muzzle + dir * 50f, 0);
            Sfx.Play(SfxId.Pulse, muzzle, 1f, 0.8f);
        }

        void FireBlaster(GunSpec g, Vector3 muzzle, Vector3 dir)
        {
            int n = Physics.OverlapSphereNonAlloc(muzzle + dir * g.Range * 0.5f, g.Range * 0.6f, s_Cols, Layers.PlayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                PlayerNet p = s_Cols[i].GetComponent<PlayerNet>();
                if (p == null || p == m_Net || !p.IsAlive) continue;
                Vector3 to = p.Center - muzzle;
                if (to.magnitude > g.Range || Vector3.Angle(dir, to) > g.Spread) continue;
                if (Util.WorldRay(muzzle, to.normalized, to.magnitude - 0.5f, out _)) continue; // behind cover
                Vector3 flat = Util.Flat(dir).sqrMagnitude > 0.01f ? Util.Flat(dir).normalized : transform.forward;
                Vector3 kb = flat * g.Knockback * 0.6f + Vector3.up * g.Knockback * 0.75f;
                m_Net.ReportHit(p, g.Damage, kb, p.Center, HitKind.Blast, (byte)(HitFx.Heavy | HitFx.CutRopes), HitTags.Launch, 0.07f, 0.4f);
            }
            FX.Shot(WeaponId.GravityBlaster, muzzle, muzzle + dir * g.Range, 0, m_Net.PlayerColor);
            m_Net.ShotFxRpc((byte)WeaponId.GravityBlaster, muzzle, muzzle + dir * g.Range, 0);
            Sfx.Play(Sfx.GunSound(WeaponId.GravityBlaster), muzzle, 1f);
        }

        void Explode(Vector3 pos)
        {
            GunSpec g = Arsenal.Gun(WeaponId.Rocket);
            int n = Physics.OverlapSphereNonAlloc(pos, 5.5f, s_Cols, Layers.PlayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                PlayerNet p = s_Cols[i].GetComponent<PlayerNet>();
                if (p == null || !p.IsAlive) continue;
                Vector3 to = p.Center - pos;
                float d = to.magnitude;
                Vector3 outDir = d > 0.01f ? to / d : Vector3.up;
                if (p == m_Net)
                {
                    m_Motor.Velocity += outDir * 16f + Vector3.up * 6f; // rocket jump, no self damage
                    continue;
                }
                float dmg = g.Damage * (1f - Mathf.Clamp01(d / 5.5f) * 0.6f);
                m_Net.ReportHit(p, dmg, outDir * g.Knockback + Vector3.up * 8f, p.Center, HitKind.Explosion, (byte)(HitFx.Heavy | HitFx.CutRopes), HitTags.Launch, 0.1f, 0.6f);
            }
            FX.Explosion(pos, 1f);
            m_Net.ExplosionFxRpc(pos);
            Sfx.Play(SfxId.Explosion, pos, 1f);
            if (CameraRig.Instance != null)
            {
                float d = CameraRig.Instance.DistanceTo(pos);
                CameraRig.Instance.AddShake(Mathf.Clamp01(1.1f - d / 35f), Vector3.up);
            }
        }

        // ------------------------------------------------------------------ blades (anchor gear)

        void BladesTick(InputFrame input, float dt, bool canAct)
        {
            m_FireHeldTime = input.FireHeld ? m_FireHeldTime + dt : 0f;

            // hold the button while moving fast: Levi-style spin, keeps re-triggering
            bool fast = m_Motor.Speed > 14f || !m_Motor.Grounded;
            if (canAct && input.FireHeld && m_FireHeldTime > 0.22f && fast && (!m_Attacking || m_AttackTime >= m_Spec.Total * 0.85f))
            {
                StartAttack(Arsenal.SpinCut, input);
                m_Net.PlayEvent(PlayerNet.EvSpin, Center, 0f, true);
                m_Net.EventFxRpc(PlayerNet.EvSpin, Center, 0f);
            }
            else if (input.FireDown && canAct)
            {
                if (!m_Attacking) StartComboAttack(input);
                else if (m_AttackTime > m_Spec.Windup * 0.5f) m_Queued = true;
            }

            if (!m_Attacking) return;
            if (!m_StrikeStarted && m_AttackTime < m_Spec.Windup) m_AttackDir = input.AimDir.normalized;
            m_AttackTime += dt;
            if (!m_StrikeStarted && m_AttackTime >= m_Spec.Windup) BeginStrike();
            if (m_StrikeStarted && m_AttackTime <= m_Spec.Windup + m_Spec.Active) SweepStrike();
            if (Spinning && m_Motor.Speed > 1f) m_Motor.Velocity += m_Motor.Velocity.normalized * 6f * dt; // the spin carries you
            m_SweepPrev = Center;

            bool canChain = m_AttackTime >= m_Spec.Windup + m_Spec.Active + m_Spec.Recovery * 0.35f;
            if (m_Queued && canChain && canAct) StartComboAttack(input);
            else if (m_AttackTime >= m_Spec.Total) m_Attacking = false;
        }

        void StartComboAttack(InputFrame input)
        {
            var combo = Arsenal.BladeCombo;
            if (Time.time > m_ComboResetAt) m_ComboIndex = 0;
            StartAttack(combo[m_ComboIndex % combo.Length], input);
            m_ComboIndex = (m_ComboIndex + 1) % combo.Length;
        }

        void StartAttack(AttackSpec spec, InputFrame input)
        {
            m_Spec = spec;
            m_Attacking = true;
            m_AttackTime = 0f;
            m_StrikeStarted = false;
            m_Queued = false;
            m_HitThisSwing.Clear();
            m_AttackDir = input.AimDir.sqrMagnitude > 0.01f ? input.AimDir.normalized : transform.forward;
            m_SweepPrev = Center;
            m_ComboResetAt = Time.time + spec.Total + 0.45f;
            m_Net.Visual.PlayAttack(spec.Style, spec.Total);
            m_Net.AttackFxRpc((byte)spec.Style, spec.Total);
        }

        void BeginStrike()
        {
            m_StrikeStarted = true;
            bool follow = FollowUpActive;
            // aim assist: lunge toward a nearby target (stronger right after a hook)
            PlayerNet target = follow ? m_FollowTarget : FindTarget(m_AttackDir, m_Spec.Reach + 6f, 60f);
            if (target != null && target.IsAlive && m_Spec.Style != AttackStyle.Spin)
            {
                Vector3 to = target.Center - Center;
                Vector3 dir = m_Motor.Grounded ? Util.Flat(to).normalized : to.normalized;
                m_AttackDir = Vector3.Slerp(m_AttackDir, to.normalized, 0.8f).normalized;
                float dist = to.magnitude;
                if (dist > m_Spec.SweetMin) m_Motor.Lunge(dir, (m_Spec.Lunge + Mathf.Clamp(dist - m_Spec.SweetMax, 0f, 6f) * 2.5f) * (follow ? 1.8f : 1f));
            }
            else if (m_Spec.Style != AttackStyle.Spin)
            {
                m_Motor.Lunge(Util.Flat(m_AttackDir).normalized, m_Spec.Lunge * 0.4f);
            }
            SfxId s = m_Spec.Style == AttackStyle.Spin ? SfxId.Spin : m_Spec.Style == AttackStyle.Takedown ? SfxId.SwingHeavy : SfxId.Slash;
            Sfx.Play(s, Center, m_Net.IsLocalHuman ? 0.85f : 0.7f, m_Spec.Style == AttackStyle.SlashCross ? 0.85f : 1f);
            FX.SwingArc(transform, m_Spec.Style, m_AttackDir, Arsenal.Weapon(WeaponId.Blades).Accent);
        }

        void SweepStrike()
        {
            bool spin = m_Spec.Style == AttackStyle.Spin;
            Vector3 dir = spin ? Vector3.zero : m_AttackDir;
            Vector3 now = Center + dir * (m_Spec.Reach * 0.55f);
            Vector3 prev = m_SweepPrev + dir * (m_Spec.Reach * 0.55f);
            float radius = spin ? m_Spec.Radius : m_Spec.Radius + m_Spec.Reach * 0.2f;
            int n = Physics.OverlapCapsuleNonAlloc(prev, now, radius, s_Cols, Layers.PlayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                PlayerNet p = s_Cols[i].GetComponent<PlayerNet>();
                if (p == null || p == m_Net || !p.IsAlive || m_HitThisSwing.Contains(p)) continue;
                Vector3 to = p.Center - Center;
                float dist = to.magnitude;
                if (!spin)
                {
                    if (dist > m_Spec.Reach + 1.6f) continue;
                    if (dist > 1.4f && Vector3.Angle(dir, to) > 85f) continue;
                }
                m_HitThisSwing.Add(p);
                LandMelee(p, m_Spec, spin ? HitKind.Spin : m_Spec.Style == AttackStyle.Takedown ? HitKind.Takedown : HitKind.Melee);
            }
        }

        /// <summary>Values a melee hit by speed (속도), angle (각도), spacing (거리) and timing (타이밍), then reports it.</summary>
        void LandMelee(PlayerNet p, AttackSpec spec, HitKind kind)
        {
            Vector3 to = p.Center - Center;
            float dist = Mathf.Max(0.01f, to.magnitude);
            Vector3 dirTo = to / dist;
            Vector3 targetVel = p.Simulates ? p.Motor.Velocity : p.Visual.EstimatedVelocity;
            Vector3 rel = m_Motor.Velocity - targetVel;
            float closing = Mathf.Max(Vector3.Dot(rel, dirTo), rel.magnitude * 0.7f);

            byte tags = 0;
            float mult = 1f + Mathf.Clamp01((closing - 8f) / 24f) * spec.SpeedScale;
            if (closing > 22f) tags |= HitTags.Fast;
            bool behind = Vector3.Dot(p.transform.forward, Util.Flat(dirTo).normalized) > 0.45f;
            if (behind) { mult *= kind == HitKind.Takedown ? 1.5f : 1.25f; tags |= HitTags.Back; }
            if (m_Motor.Velocity.y < -9f && Center.y > p.Center.y + 1.2f) { mult *= 1.2f; tags |= HitTags.Dive; }
            float activeT = m_AttackTime - spec.Windup;
            bool early = spec.Style == AttackStyle.Spin || activeT <= spec.Active * 0.55f;
            if (dist >= spec.SweetMin && dist <= spec.SweetMax + 0.5f && early) { mult *= 1.3f; tags |= HitTags.Sweet; }
            if (FollowUpActive && p == m_FollowTarget) { mult *= 1.2f; tags |= HitTags.Follow; }

            float dmg = Mathf.Min(60f, spec.Damage * mult);
            Vector3 flatDir = Util.Flat(m_AttackDir);
            flatDir = flatDir.sqrMagnitude > 0.001f ? flatDir.normalized : transform.forward;
            Vector3 kb = flatDir * spec.KbForward + Vector3.up * spec.KbUp + rel * 0.25f;
            if ((tags & HitTags.Dive) != 0) kb += Vector3.down * 6f + flatDir * 4f;

            byte fx = spec.Fx;
            if (dmg >= 22f) fx |= HitFx.Heavy;
            if (mult >= 2.2f) fx |= HitFx.CutRopes;
            float stop = spec.HitStop * (dmg > 24f ? 1.35f : 1f);
            m_Net.ReportHit(p, dmg, kb, p.Center - dirTo * 0.35f, kind, fx, tags, stop, spec.Shake * (dmg > 24f ? 1.3f : 1f));
            if (p == m_FollowTarget) m_FollowUntil = 0f;
        }

        PlayerNet FindTarget(Vector3 dir, float range, float maxAngle)
        {
            PlayerNet best = null;
            float bestScore = float.MaxValue;
            foreach (var p in PlayerNet.All)
            {
                if (p == null || p == m_Net || !p.IsAlive) continue;
                Vector3 to = p.Center - Center;
                float d = to.magnitude;
                if (d > range) continue;
                float ang = Vector3.Angle(dir, to);
                if (ang > maxAngle) continue;
                float score = d + ang * 0.05f;
                if (score < bestScore) { bestScore = score; best = p; }
            }
            return best;
        }

        // ------------------------------------------------------------------ T takedown (any gear, any weapon)

        void TryTakedown(InputFrame input)
        {
            if (m_TakedownCd > 0f) return;
            if (TakedownTarget == null)
            {
                if (m_Net.IsLocalHuman) HUD.OnLocalWhiff("제압하려면 더 가까이");
                return;
            }
            m_TakedownCd = 2.5f;
            m_FollowTarget = TakedownTarget;
            m_FollowUntil = Time.time + 0.6f;
            StartAttack(Arsenal.Takedown, input);
            m_AttackDir = (TakedownTarget.Center - Center).normalized;
        }

        // ------------------------------------------------------------------ skills (Q / E)

        void CastSkill(int slot, InputFrame input)
        {
            if (m_SkillCd[slot] > 0f) return;
            SkillId skill = m_Net.Gear.SkillInSlot(slot);
            Vector3 hand = Muzzle;
            bool ok = true;
            switch (skill)
            {
                case SkillId.HookShot:
                    FireSimple(FX.ProjHook, hand, (AimPoint(input, 62f) - hand).normalized, 140f, 0.45f);
                    Sfx.Play(SfxId.HookFire, hand, 0.9f, 0.85f);
                    break;
                case SkillId.Snare:
                    FireSimple(FX.ProjSnare, hand, (AimPoint(input, 70f) - hand).normalized, 85f, 0.85f);
                    Sfx.Play(SfxId.WebFire, hand, 0.9f, 1.15f);
                    break;
                case SkillId.Overdrive:
                    m_Motor.StartOverdrive(3.5f);
                    m_Net.PlayEvent(PlayerNet.EvOverdrive, Center, 0f, true);
                    m_Net.EventFxRpc(PlayerNet.EvOverdrive, Center, 0f);
                    break;
                case SkillId.Counter:
                    m_Motor.StartCounter(0.4f);
                    m_Net.Visual.PlayAttack(AttackStyle.Guard, 0.4f);
                    m_Net.AttackFxRpc((byte)AttackStyle.Guard, 0.4f);
                    m_Net.PlayEvent(PlayerNet.EvCounter, Center, 0f, true);
                    m_Net.EventFxRpc(PlayerNet.EvCounter, Center, 0f);
                    break;
                case SkillId.MeteorDive:
                {
                    bool high = !m_Motor.Grounded && !Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, 3f, Layers.WorldMask, QueryTriggerInteraction.Ignore);
                    if (!high)
                    {
                        if (m_Net.IsLocalHuman) HUD.OnLocalWhiff("공중에서만 사용 가능");
                        ok = false;
                        break;
                    }
                    Vector3 aim = input.AimDir.normalized;
                    Vector3 dir = aim.y < -0.25f ? aim : (input.FlatForward * 0.35f + Vector3.down).normalized;
                    m_Motor.StartDive(dir);
                    Sfx.Play(SfxId.SwingHeavy, Center, 0.9f, 0.7f);
                    break;
                }
                case SkillId.ShockPulse:
                    ShockPulse();
                    break;
            }
            if (!ok) return;
            m_SkillCdMax[slot] = m_SkillCd[slot] = Arsenal.SkillCooldown(skill);
            m_FaceAimUntil = Time.time + 0.25f;
        }

        void ShockPulse()
        {
            Vector3 c = Center;
            int n = Physics.OverlapSphereNonAlloc(c, 8f, s_Cols, Layers.PlayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                PlayerNet p = s_Cols[i].GetComponent<PlayerNet>();
                if (p == null || p == m_Net || !p.IsAlive) continue;
                Vector3 to = p.Center - c;
                Vector3 outDir = to.sqrMagnitude > 0.01f ? to.normalized : transform.forward;
                m_Net.ReportHit(p, 8f, outDir * 18f + Vector3.up * 6f, p.Center - outDir * 0.4f, HitKind.Pulse, HitFx.CutRopes, 0, 0.06f, 0.4f);
            }
            m_Motor.Velocity += Vector3.up * 4f;
            m_Net.PlayEvent(PlayerNet.EvPulse, c, 0f, true);
            m_Net.EventFxRpc(PlayerNet.EvPulse, c, 0f);
        }

        public void OnDiveLanded(float height)
        {
            Vector3 pos = transform.position;
            int n = Physics.OverlapSphereNonAlloc(pos + Vector3.up * 0.8f, 7.5f, s_Cols, Layers.PlayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                PlayerNet p = s_Cols[i].GetComponent<PlayerNet>();
                if (p == null || p == m_Net || !p.IsAlive) continue;
                Vector3 to = p.transform.position - pos;
                float d = to.magnitude;
                float falloff = 1f - Mathf.Clamp01(d / 7.5f) * 0.5f;
                float dmg = Mathf.Min(45f, (12f + height * 0.45f) * falloff);
                Vector3 outDir = Util.Flat(to).sqrMagnitude > 0.01f ? Util.Flat(to).normalized : transform.forward;
                Vector3 kb = outDir * 14f + Vector3.up * (10f + Mathf.Min(height, 50f) * 0.12f);
                m_Net.ReportHit(p, dmg, kb, p.Center, HitKind.Meteor, (byte)(HitFx.Heavy | HitFx.CutRopes), HitTags.Dive, 0.12f, 0.7f);
            }
            m_Net.PlayEvent(PlayerNet.EvMeteor, pos, height, true);
            m_Net.EventFxRpc(PlayerNet.EvMeteor, pos, height);
            if (m_Net.IsLocalHuman) HitStop.Trigger(0.08f);
            m_Net.Visual.OnSlamLanded();
        }

        /// <summary>Our parry caught someone: surge toward them with a follow-up window.</summary>
        public void OnCounterSuccess(PlayerNet attacker)
        {
            m_Motor.EndCounter();
            for (int s = 0; s < 2; s++)
                if (m_Net.Gear.SkillInSlot(s) == SkillId.Counter) m_SkillCd[s] = Mathf.Min(m_SkillCd[s], 3f);
            if (attacker != null)
            {
                m_Motor.Boost((attacker.Center - Center).normalized, 22f);
                m_FollowTarget = attacker;
                m_FollowUntil = Time.time + 1.2f;
            }
        }

        // ------------------------------------------------------------------ projectiles

        void FireSimple(byte kind, Vector3 origin, Vector3 dir, float speed, float life)
        {
            m_Projectiles.Add(new Projectile { Kind = kind, Pos = origin, Vel = dir * speed, Life = life });
            FX.SpawnVisualProjectile(kind, origin, dir);
            m_Net.ProjectileFxRpc(kind, origin, dir);
        }

        void UpdateProjectiles(float dt)
        {
            for (int i = m_Projectiles.Count - 1; i >= 0; i--)
            {
                var pr = m_Projectiles[i];
                pr.Life -= dt;
                pr.Age += dt;
                bool remove = pr.Life <= 0f;

                if (pr.Kind == FX.ProjWave)
                {
                    // expanding shockwave: hits everything it sweeps once
                    float radius = Mathf.Min(1f + pr.Age * 10f, 6.5f);
                    int n = Physics.OverlapSphereNonAlloc(pr.Pos, radius, s_Cols, Layers.PlayerMask, QueryTriggerInteraction.Ignore);
                    GunSpec g = Arsenal.Gun(WeaponId.WaveCannon);
                    Vector3 dir = pr.Vel.normalized;
                    for (int k = 0; k < n; k++)
                    {
                        PlayerNet p = s_Cols[k].GetComponent<PlayerNet>();
                        if (p == null || p == m_Net || !p.IsAlive || pr.Hit.Contains(p)) continue;
                        pr.Hit.Add(p);
                        m_Net.ReportHit(p, g.Damage, dir * g.Knockback + Vector3.up * 6f, p.Center, HitKind.Wave, (byte)(HitFx.Heavy | HitFx.CutRopes), 0, 0.07f, 0.45f);
                    }
                    if (Util.WorldRay(pr.Pos, dir, pr.Vel.magnitude * dt + 0.5f, out _) && pr.Age > 0.15f) remove = true;
                    pr.Pos += pr.Vel * dt;
                    if (remove) m_Projectiles.RemoveAt(i);
                    continue;
                }

                if (pr.Kind == FX.ProjRocket && pr.Target != null && pr.Target.IsAlive)
                {
                    Vector3 want = (pr.Target.Center - pr.Pos).normalized * pr.Vel.magnitude;
                    pr.Vel = Vector3.RotateTowards(pr.Vel, want, 2.4f * dt, 0f); // homing turn rate
                }

                Vector3 step = pr.Vel * dt;
                float len = step.magnitude;
                if (!remove && len > 0f)
                {
                    float radius = pr.Kind == FX.ProjRocket ? 0.4f : 0.5f;
                    int n = Physics.SphereCastNonAlloc(pr.Pos, radius, step / len, s_Hits, len, Layers.WorldMask | Layers.PlayerMask, QueryTriggerInteraction.Ignore);
                    float best = float.MaxValue;
                    int bestIdx = -1;
                    for (int k = 0; k < n; k++)
                    {
                        if (s_Hits[k].collider.transform.root == transform) continue;
                        if (s_Hits[k].distance < best) { best = s_Hits[k].distance; bestIdx = k; }
                    }
                    if (bestIdx >= 0)
                    {
                        RaycastHit h = s_Hits[bestIdx];
                        Vector3 point = h.distance > 0f ? h.point : pr.Pos;
                        PlayerNet p = h.collider.GetComponent<PlayerNet>();
                        if (pr.Kind == FX.ProjRocket) Explode(point - step.normalized * 0.3f);
                        else if (p != null) OnProjectileHitPlayer(pr, p, point);
                        else OnProjectileHitWorld(pr, point);
                        remove = true;
                    }
                }
                if (remove && pr.Kind == FX.ProjRocket && pr.Life <= 0f) Explode(pr.Pos);
                pr.Pos += step;
                if (remove) m_Projectiles.RemoveAt(i);
            }
        }

        void OnProjectileHitPlayer(Projectile pr, PlayerNet p, Vector3 point)
        {
            if (!p.IsAlive) return;
            Vector3 toMe = transform.position - p.transform.position;
            float dist = toMe.magnitude;
            Vector3 pullDir = dist > 0.01f ? toMe / dist : -transform.forward;
            if (pr.Kind == FX.ProjHook)
            {
                float pull = Mathf.Clamp(dist * 0.9f, 12f, 26f);
                m_Net.ReportHit(p, 5f, pullDir * pull + Vector3.up * 5f, point, HitKind.Hook, (byte)(HitFx.Pull | HitFx.CutRopes), 0, 0.07f, 0.4f);
                m_FollowTarget = p;
                m_FollowUntil = Time.time + 1.2f;
                if (m_Net.IsLocalHuman) HUD.OnLocalWhiff("낚아챘다! 바로 공격");
            }
            else
            {
                m_Net.ReportHit(p, 6f, Util.Flat(pullDir) * 6f + Vector3.up * 3f, point, HitKind.Snare, HitFx.Snare, 0, 0.05f, 0.3f);
            }
        }

        void OnProjectileHitWorld(Projectile pr, Vector3 point)
        {
            if (pr.Kind == FX.ProjHook)
            {
                Vector3 d = point - Center;
                m_Motor.ZipTo(d.normalized, 36f, Mathf.Clamp(d.magnitude / 36f - 0.05f, 0.08f, 0.45f));
                Sfx.Play(SfxId.HookHit, point, 0.8f, 0.8f);
            }
        }
    }
}
