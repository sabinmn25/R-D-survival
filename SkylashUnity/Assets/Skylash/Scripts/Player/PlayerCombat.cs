using System.Collections.Generic;
using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// Attacks, specials and gameplay projectiles. Runs on the owner; hits are detected here and reported through
    /// PlayerNet.ReportHit (instant local feedback + server validation).
    /// </summary>
    public class PlayerCombat : MonoBehaviour
    {
        PlayerNet m_Net;
        PlayerMotor m_Motor;

        bool m_Attacking;
        AttackSpec m_Spec;
        float m_AttackTime;
        int m_ComboIndex;
        float m_ComboResetAt;
        bool m_Queued;
        bool m_StrikeStarted;
        Vector3 m_AttackDir = Vector3.forward;
        float m_StrikeSpeed;
        readonly HashSet<PlayerNet> m_HitThisSwing = new HashSet<PlayerNet>();

        float m_SpinTimer;
        Vector3 m_SpinPrev;
        readonly HashSet<PlayerNet> m_SpinHits = new HashSet<PlayerNet>();

        bool m_ChargingUppercut;
        float m_ChargeStart;

        bool m_WasCharging;
        readonly HashSet<PlayerNet> m_ChargeHits = new HashSet<PlayerNet>();

        float m_SpecialCd, m_SpecialCdMax = 1f;
        float m_HookCd, m_HookCdMax = 1f;
        float m_FaceAimUntil;
        bool m_HarpoonWantsAttach;

        static readonly Collider[] s_Cols = new Collider[16];
        static readonly RaycastHit[] s_Hits = new RaycastHit[16];

        class Projectile
        {
            public byte Kind;
            public Vector3 Pos, Vel;
            public float Life;
        }

        readonly List<Projectile> m_Projectiles = new List<Projectile>();

        public bool FaceAim => m_Attacking || m_SpinTimer > 0f || m_ChargingUppercut || Time.time < m_FaceAimUntil;
        public bool Spinning => m_SpinTimer > 0f;
        public bool ChargingUppercut => m_ChargingUppercut;
        public float UppercutCharge01 => m_ChargingUppercut ? Mathf.Clamp01((Time.time - m_ChargeStart) / 1f) : 0f;
        public float SpecialCooldown01 => Mathf.Clamp01(m_SpecialCd / m_SpecialCdMax);
        public float HookCooldown01 => Mathf.Clamp01(m_HookCd / m_HookCdMax);
        public float SpecialCooldownLeft => Mathf.Max(0f, m_SpecialCd);
        public float HookCooldownLeft => Mathf.Max(0f, m_HookCd);

        public void Bind(PlayerNet net)
        {
            m_Net = net;
            m_Motor = net.Motor;
        }

        public void CancelAll()
        {
            m_Attacking = false;
            m_SpinTimer = 0f;
            m_ChargingUppercut = false;
            m_Projectiles.Clear();
            m_Queued = false;
        }

        Vector3 Center => transform.position + Vector3.up * 1.05f;

        // ------------------------------------------------------------------ main step

        public void Tick(InputFrame input, float dt)
        {
            if (m_Net == null) return;
            if (m_Net.Dead.Value) { CancelAll(); return; }
            if (dt <= 0f) return; // hit-stop

            KitId kit = m_Net.KitValue;
            m_SpecialCd -= dt;
            m_HookCd -= dt;

            if (m_Motor.Stunned)
            {
                m_Attacking = false;
                m_ChargingUppercut = false;
                m_Queued = false;
            }

            UpdateProjectiles(dt);
            UpdateChargeContact();
            if (m_SpinTimer > 0f) UpdateSpin(dt);

            bool canAct = !m_Motor.Stunned && !m_Motor.Slamming && m_SpinTimer <= 0f && !m_Motor.Charging;

            // ---- basic combo
            if (input.AttackDown && canAct && !m_ChargingUppercut)
            {
                if (!m_Attacking) StartComboAttack(input);
                else if (m_AttackTime > m_Spec.Windup * 0.5f) m_Queued = true;
            }

            if (m_Attacking)
            {
                if (!m_StrikeStarted && m_AttackTime < m_Spec.Windup) m_AttackDir = input.AimDir.normalized; // aim tracks during windup
                m_AttackTime += dt;
                if (!m_StrikeStarted && m_AttackTime >= m_Spec.Windup) BeginStrike(kit);
                if (m_StrikeStarted && m_AttackTime <= m_Spec.Windup + m_Spec.Active) CheckMelee(kit);

                bool canChain = m_AttackTime >= m_Spec.Windup + m_Spec.Active + m_Spec.Recovery * 0.35f;
                if (m_Queued && canChain && canAct)
                {
                    StartComboAttack(input);
                }
                else if (m_AttackTime >= m_Spec.Total)
                {
                    m_Attacking = false;
                }
            }

            // ---- kit specials
            switch (kit)
            {
                case KitId.TwinAnchor: AnchorSpecial(input, canAct); break;
                case KitId.WebSlinger: WebSpecial(input, canAct); break;
                case KitId.RocketBreaker: RocketSpecial(input, canAct); break;
            }
        }

        // ------------------------------------------------------------------ melee

        void StartComboAttack(InputFrame input)
        {
            var combo = Kits.Combo(m_Net.KitValue);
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
            m_ComboResetAt = Time.time + spec.Total + 0.45f;
            m_Net.Visual.PlayAttack(spec.Style, spec.Total);
            m_Net.AttackFxRpc((byte)spec.Style, spec.Total);
        }

        void BeginStrike(KitId kit)
        {
            m_StrikeStarted = true;
            m_StrikeSpeed = m_Motor.Speed;

            // aim assist: lunge toward a target in front of us
            PlayerNet target = FindTarget(m_AttackDir, m_Spec.Range + 4f, 50f);
            if (target != null)
            {
                Vector3 to = target.Center - Center;
                Vector3 dir = m_Motor.Grounded ? Util.Flat(to).normalized : to.normalized;
                m_AttackDir = Vector3.Slerp(m_AttackDir, to.normalized, 0.7f).normalized;
                float dist = to.magnitude;
                if (dist > m_Spec.Range * 0.6f) m_Motor.Lunge(dir, m_Spec.Lunge * Mathf.Clamp01((dist - 1f) / 3f) + 2f);
            }
            else
            {
                m_Motor.Lunge(Util.Flat(m_AttackDir).normalized, m_Spec.Lunge * 0.45f);
            }

            SfxId s;
            switch (m_Spec.Style)
            {
                case AttackStyle.Jab:
                case AttackStyle.Cross:
                case AttackStyle.Kick: s = SfxId.Punch; break;
                case AttackStyle.HammerSide:
                case AttackStyle.HammerOver:
                case AttackStyle.Uppercut: s = SfxId.SwingHeavy; break;
                default: s = SfxId.Slash; break;
            }
            Sfx.Play(s, Center, m_Net.IsLocalHuman ? 0.8f : 0.7f, m_Spec.Style == AttackStyle.SlashDouble ? 0.85f : 1f);
        }

        void CheckMelee(KitId kit)
        {
            Vector3 dir = m_AttackDir;
            Vector3 center = Center + dir * (m_Spec.Range * 0.55f);
            int n = Physics.OverlapSphereNonAlloc(center, m_Spec.Radius + m_Spec.Range * 0.25f, s_Cols, Layers.PlayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                PlayerNet p = s_Cols[i].GetComponent<PlayerNet>();
                if (p == null || p == m_Net || !p.IsAlive || m_HitThisSwing.Contains(p)) continue;
                Vector3 to = p.Center - Center;
                float dist = to.magnitude;
                if (dist > m_Spec.Range + 1.3f) continue;
                if (dist > 1.3f && Vector3.Angle(dir, to) > 80f) continue;
                m_HitThisSwing.Add(p);

                float mult = Kits.SpeedMultiplier(kit, Mathf.Max(m_StrikeSpeed, m_Motor.Speed));
                float dmg = m_Spec.Damage * mult;

                Vector3 flatDir = Util.Flat(dir);
                flatDir = flatDir.sqrMagnitude > 0.001f ? flatDir.normalized : transform.forward;
                Vector3 kb = flatDir * m_Spec.KbForward + Vector3.up * m_Spec.KbUp;
                if (!m_Motor.Grounded && dir.y < -0.35f) kb += dir * m_Spec.KbForward * 0.8f; // air spike
                if (kit == KitId.TwinAnchor) kb += m_Motor.Velocity * 0.3f;                    // momentum transfer
                if (m_Spec.Style == AttackStyle.Uppercut) kb = flatDir * m_Spec.KbForward + Vector3.up * m_Spec.KbUp;

                byte fx = m_Spec.Fx;
                if (mult > 1.9f) fx |= HitFx.Heavy | HitFx.CutRopes;
                Vector3 point = p.Center - to.normalized * 0.35f;
                float stop = m_Spec.HitStop * (dmg > 20f ? 1.35f : 1f);
                m_Net.ReportHit(p, dmg, kb, point, m_Spec.Style == AttackStyle.Uppercut ? HitKind.Uppercut : HitKind.Melee, fx, stop, m_Spec.Shake * (dmg > 20f ? 1.4f : 1f));
            }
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

        // ------------------------------------------------------------------ Twin Anchor: spin cutter

        void AnchorSpecial(InputFrame input, bool canAct)
        {
            if (!input.SpecialDown || !canAct || m_Attacking || m_SpecialCd > 0f || m_Motor.Resource < 10f) return;
            m_SpinTimer = 0.5f;
            m_SpecialCdMax = m_SpecialCd = 1.1f;
            m_Motor.Resource -= 18f;
            m_SpinHits.Clear();
            m_SpinPrev = Center;
            if (m_Motor.Speed < 15f)
            {
                m_Motor.Velocity += input.AimDir.normalized * 16f;
                if (m_Motor.Grounded) m_Motor.Velocity.y = Mathf.Max(m_Motor.Velocity.y, 5f);
            }
            m_Net.Visual.PlayAttack(AttackStyle.Spin, 0.5f);
            m_Net.AttackFxRpc((byte)AttackStyle.Spin, 0.5f);
            m_Net.PlayEvent(PlayerNet.EvSpin, Center, 0f, true);
            m_Net.EventFxRpc(PlayerNet.EvSpin, Center, 0f);
        }

        void UpdateSpin(float dt)
        {
            m_SpinTimer -= dt;
            Vector3 a = m_SpinPrev, b = Center;
            m_SpinPrev = b;
            int n = Physics.OverlapCapsuleNonAlloc(a, b, 1.9f, s_Cols, Layers.PlayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                PlayerNet p = s_Cols[i].GetComponent<PlayerNet>();
                if (p == null || p == m_Net || !p.IsAlive || m_SpinHits.Contains(p)) continue;
                m_SpinHits.Add(p);
                float speed = m_Motor.Speed;
                float mult = Kits.SpeedMultiplier(KitId.TwinAnchor, speed);
                float dmg = 12f * mult;
                Vector3 vdir = speed > 1f ? m_Motor.Velocity / speed : transform.forward;
                Vector3 kb = vdir * 10f + Vector3.up * 6f + m_Motor.Velocity * 0.3f;
                byte fx = HitFx.CutRopes;
                if (mult > 1.7f) fx |= HitFx.Heavy;
                Vector3 point = p.Center + (Center - p.Center).normalized * 0.4f;
                m_Net.ReportHit(p, dmg, kb, point, HitKind.Spin, fx, mult > 1.7f ? 0.14f : 0.09f, 0.45f + mult * 0.15f);
            }
        }

        // ------------------------------------------------------------------ Web Slinger: web shot

        void WebSpecial(InputFrame input, bool canAct)
        {
            if (!input.SpecialDown || !canAct || m_SpecialCd > 0f) return;
            m_SpecialCdMax = m_SpecialCd = 2.2f;
            Vector3 hand = transform.position + Vector3.up * 1.4f + transform.right * 0.3f;
            Vector3 aimPoint = AimPointIncludingPlayers(input, 70f);
            Vector3 dir = (aimPoint - hand).normalized;
            Fire(FX.ProjWeb, hand, dir, 75f, 0.9f);
            Sfx.Play(SfxId.WebFire, hand, 0.9f, 1.15f);
            m_FaceAimUntil = Time.time + 0.3f;
            m_Net.Visual.PlayAttack(AttackStyle.Cross, 0.25f);
            m_Net.AttackFxRpc((byte)AttackStyle.Cross, 0.25f);
        }

        // ------------------------------------------------------------------ Rocket Breaker: harpoon, slam, uppercut, charge

        void RocketSpecial(InputFrame input, bool canAct)
        {
            // harpoon
            if ((input.HookLDown || input.HookRDown) && canAct && m_HookCd <= 0f && !m_Motor.Snared)
            {
                m_HookCdMax = m_HookCd = 0.9f;
                Vector3 hand = transform.position + Vector3.up * 1.3f + transform.right * 0.35f;
                Vector3 aimPoint = AimPointIncludingPlayers(input, 55f);
                Fire(FX.ProjHarpoon, hand, (aimPoint - hand).normalized, 130f, 0.45f);
                Sfx.Play(SfxId.HookFire, hand, 0.9f, 0.8f);
                m_HarpoonWantsAttach = true;
                m_FaceAimUntil = Time.time + 0.3f;
            }
            if (!input.HookLHeld && !input.HookRHeld) m_HarpoonWantsAttach = false;

            // RMB: slam in the air, charged uppercut on the ground
            if (input.SpecialDown && canAct && !m_Attacking)
            {
                bool high = !m_Motor.Grounded && !Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, 2.5f, Layers.WorldMask, QueryTriggerInteraction.Ignore);
                if (high)
                {
                    m_Motor.StartSlam();
                    m_Net.Visual.PlayAttack(AttackStyle.HammerOver, 0.7f);
                    m_Net.AttackFxRpc((byte)AttackStyle.HammerOver, 0.7f);
                    Sfx.Play(SfxId.SwingHeavy, Center, 0.9f, 0.7f);
                }
                else
                {
                    m_ChargingUppercut = true;
                    m_ChargeStart = Time.time;
                    Sfx.Play(SfxId.Charge, Center, 0.8f);
                }
            }

            if (m_ChargingUppercut && (input.SpecialUp || !input.SpecialHeld || Time.time - m_ChargeStart > 1.25f))
            {
                float c = UppercutCharge01;
                m_ChargingUppercut = false;
                AttackSpec spec = Kits.Uppercut;
                spec.Damage = Mathf.Lerp(12f, 30f, c);
                spec.KbUp = Mathf.Lerp(14f, 25f, c);
                spec.HitStop = Mathf.Lerp(0.1f, 0.2f, c);
                spec.Shake = Mathf.Lerp(0.5f, 1f, c);
                StartAttack(spec, input);
            }
        }

        void UpdateChargeContact()
        {
            bool charging = m_Motor.Charging;
            if (charging && !m_WasCharging)
            {
                m_ChargeHits.Clear();
                m_Net.PlayEvent(PlayerNet.EvCharge, Center, 0f, true);
                m_Net.EventFxRpc(PlayerNet.EvCharge, Center, 0f);
            }
            m_WasCharging = charging;
            if (!charging) return;

            Vector3 dir = m_Motor.ChargeDir;
            int n = Physics.OverlapSphereNonAlloc(Center + dir * 0.9f, 1.5f, s_Cols, Layers.PlayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                PlayerNet p = s_Cols[i].GetComponent<PlayerNet>();
                if (p == null || p == m_Net || !p.IsAlive || m_ChargeHits.Contains(p)) continue;
                m_ChargeHits.Add(p);
                Vector3 kb = dir * 22f + Vector3.up * 7f;
                m_Net.ReportHit(p, 16f, kb, p.Center - dir * 0.4f, HitKind.Charge, HitFx.Heavy | HitFx.CutRopes, 0.13f, 0.7f);
            }
        }

        public void OnSlamLanded(float height)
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
                float dmg = Mathf.Min(45f, (13f + height * 0.45f) * falloff);
                Vector3 outDir = Util.Flat(to).sqrMagnitude > 0.01f ? Util.Flat(to).normalized : transform.forward;
                Vector3 kb = outDir * 14f + Vector3.up * (10f + Mathf.Min(height, 50f) * 0.12f);
                m_Net.ReportHit(p, dmg, kb, p.Center, HitKind.Slam, HitFx.Heavy | HitFx.CutRopes, 0.12f, 0.6f);
            }
            m_Net.PlayEvent(PlayerNet.EvSlam, pos, height, true);
            m_Net.EventFxRpc(PlayerNet.EvSlam, pos, height);
            if (m_Net.IsLocalHuman) HitStop.Trigger(0.08f);
            m_Net.Visual.OnSlamLanded();
        }

        // ------------------------------------------------------------------ projectiles

        Vector3 AimPointIncludingPlayers(InputFrame input, float range)
        {
            Vector3 dir = input.AimDir.normalized;
            Vector3 chest = Center;
            float skip = Mathf.Max(0f, Vector3.Dot(chest - input.AimOrigin, dir) - 0.5f);
            Vector3 o = input.AimOrigin + dir * skip;
            if (Util.AnyRay(o, dir, range, transform, out RaycastHit h)) return h.point;
            return o + dir * range;
        }

        void Fire(byte kind, Vector3 origin, Vector3 dir, float speed, float life)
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
                Vector3 step = pr.Vel * dt;
                float len = step.magnitude;
                bool remove = pr.Life <= 0f;

                if (!remove && len > 0f)
                {
                    int n = Physics.SphereCastNonAlloc(pr.Pos, 0.45f, step / len, s_Hits, len, Layers.WorldMask | Layers.PlayerMask, QueryTriggerInteraction.Ignore);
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
                        if (p != null) OnProjectileHitPlayer(pr, p, point);
                        else OnProjectileHitWorld(pr, point);
                        remove = true;
                    }
                }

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
            if (pr.Kind == FX.ProjWeb)
            {
                float pull = Mathf.Clamp(dist * 0.8f, 8f, 20f);
                m_Net.ReportHit(p, 5f, Util.Flat(pullDir) * pull + Vector3.up * 5.5f, point, HitKind.WebShot, (byte)(HitFx.Snare | HitFx.Pull), 0.06f, 0.3f);
            }
            else
            {
                float pull = Mathf.Clamp(dist * 0.9f, 10f, 24f);
                m_Net.ReportHit(p, 6f, pullDir * pull + Vector3.up * 6f, point, HitKind.Harpoon, (byte)(HitFx.Pull | HitFx.CutRopes), 0.08f, 0.4f);
                m_HookCdMax = m_HookCd = 3f;
            }
        }

        void OnProjectileHitWorld(Projectile pr, Vector3 point)
        {
            if (pr.Kind == FX.ProjHarpoon && m_HarpoonWantsAttach && m_Net.KitValue == KitId.RocketBreaker)
            {
                m_Motor.AttachHarpoon(point);
                Sfx.Play(SfxId.HookHit, point, 0.8f, 0.8f);
            }
        }
    }
}
