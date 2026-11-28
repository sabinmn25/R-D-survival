using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// A simple sparring bot for practice (runs on the host). It chases, strafes, jumps, grapples toward
    /// high targets and attacks with its kit. Deliberately beatable.
    /// </summary>
    public class BotBrain : MonoBehaviour
    {
        PlayerNet m_Net;
        PlayerNet m_Target;
        float m_Retarget, m_StrafeFlip, m_Strafe = 1f;
        float m_NextAttack, m_NextSpecial, m_NextJump, m_NextHook, m_HookRelease, m_NextDash;
        bool m_HookHeld;
        Vector3 m_Wander;
        float m_WanderUntil;
        bool m_PrevAttack;

        public void Bind(PlayerNet net)
        {
            m_Net = net;
            m_Wander = transform.position;
        }

        public InputFrame Think()
        {
            InputFrame f = default;
            if (m_Net == null || m_Net.Dead.Value) return f;
            float now = Time.time;
            KitId kit = m_Net.KitValue;

            m_Retarget -= Time.deltaTime;
            if (m_Retarget <= 0f || m_Target == null || !m_Target.IsAlive)
            {
                m_Retarget = Random.Range(2f, 4f);
                m_Target = PickTarget();
            }

            Vector3 eye = transform.position + Vector3.up * 1.6f;
            Vector3 goal;
            if (m_Target != null) goal = m_Target.Center;
            else
            {
                if (now > m_WanderUntil || (Util.Flat(m_Wander - transform.position)).magnitude < 3f)
                {
                    var pts = ArenaBuilder.SpawnPoints;
                    m_Wander = pts.Count > 0 ? pts[Random.Range(0, pts.Count)] : Vector3.zero;
                    m_WanderUntil = now + 10f;
                }
                goal = m_Wander + Vector3.up;
            }

            Vector3 to = goal - eye;
            float dist = to.magnitude;
            Vector3 aim = dist > 0.01f ? to / dist : transform.forward;
            // sloppy aim
            aim = (aim + Random.insideUnitSphere * 0.04f).normalized;
            f.AimOrigin = eye;
            f.AimDir = aim;
            f.Yaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
            f.Pitch = -Mathf.Asin(Mathf.Clamp(aim.y, -1f, 1f)) * Mathf.Rad2Deg;

            float flatDist = Util.Flat(to).magnitude;
            if (now > m_StrafeFlip) { m_StrafeFlip = now + Random.Range(0.8f, 2.2f); m_Strafe = Random.value < 0.5f ? -1f : 1f; }
            f.Move = new Vector2(flatDist < 6f ? m_Strafe * 0.8f : m_Strafe * 0.25f, flatDist > 2.2f ? 1f : -0.3f);
            if (f.Move.sqrMagnitude > 1f) f.Move.Normalize();

            float heightDiff = goal.y - eye.y;
            bool grounded = m_Net.Motor.Grounded;

            if (now > m_NextJump && grounded && (heightDiff > 2f || Random.value < 0.01f))
            {
                f.JumpDown = true;
                m_NextJump = now + Random.Range(0.8f, 2.5f);
            }
            f.JumpHeld = !grounded && heightDiff > 3f;

            // grapple toward high or far targets
            if (kit != KitId.RocketBreaker)
            {
                if (!m_HookHeld && now > m_NextHook && (heightDiff > 6f || flatDist > 30f))
                {
                    m_HookHeld = true;
                    m_HookRelease = now + Random.Range(0.7f, 1.6f);
                    m_NextHook = now + Random.Range(2f, 4f);
                    // aim above the target to hit a building near it
                    Vector3 up = (goal + Vector3.up * 10f - eye).normalized;
                    f.AimDir = up;
                    f.HookRDown = true;
                }
                if (m_HookHeld && now > m_HookRelease) m_HookHeld = false;
                f.HookRHeld = m_HookHeld;
                if (m_HookHeld && kit == KitId.TwinAnchor) f.JumpHeld = m_Net.Motor.Resource > 30f;
            }
            else if (now > m_NextHook && flatDist > 14f && flatDist < 45f && m_Target != null)
            {
                f.HookLDown = true;
                f.HookLHeld = true;
                m_NextHook = now + Random.Range(3f, 6f);
            }

            if (m_Target != null)
            {
                bool attack = dist < 3.2f && now > m_NextAttack;
                if (attack)
                {
                    f.AttackDown = !m_PrevAttack;
                    m_NextAttack = now + Random.Range(0.25f, 0.55f);
                }
                m_PrevAttack = attack;

                if (now > m_NextSpecial)
                {
                    switch (kit)
                    {
                        case KitId.WebSlinger:
                            if (dist > 7f && dist < 35f) { f.SpecialDown = true; m_NextSpecial = now + Random.Range(3f, 6f); }
                            break;
                        case KitId.TwinAnchor:
                            if (dist < 9f && m_Net.Motor.Resource > 30f) { f.SpecialDown = true; m_NextSpecial = now + Random.Range(2.5f, 5f); }
                            break;
                        case KitId.RocketBreaker:
                            if (!grounded && flatDist < 5f && heightDiff < -3f) { f.SpecialDown = true; m_NextSpecial = now + Random.Range(3f, 5f); }
                            break;
                    }
                }

                if (now > m_NextDash && dist < 10f && Random.value < 0.02f)
                {
                    f.DashDown = true;
                    m_NextDash = now + Random.Range(2f, 4f);
                }
            }

            return f;
        }

        PlayerNet PickTarget()
        {
            PlayerNet best = null;
            float bestD = 90f;
            foreach (var p in PlayerNet.All)
            {
                if (p == null || p == m_Net || !p.IsAlive) continue;
                float d = Vector3.Distance(p.transform.position, transform.position);
                if (!p.IsBot) d *= 0.6f; // prefer humans
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }
    }
}
