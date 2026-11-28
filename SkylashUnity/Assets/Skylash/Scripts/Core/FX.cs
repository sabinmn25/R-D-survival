using System.Collections.Generic;
using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// Pooled visual effects. Each effect type is one world-space ParticleSystem that we Emit() into at any position,
    /// so a hit costs no allocations.
    /// </summary>
    public partial class FX : MonoBehaviour
    {
        public static FX Instance;

        ParticleSystem m_Sparks, m_Flash, m_RingBill, m_RingGround, m_Dust, m_Puff, m_Flame, m_Shards, m_Smoke, m_Star, m_Fire, m_Decal;

        public struct DamageNumber
        {
            public Vector3 Pos;
            public float Value;
            public float Time;
            public bool Big;
            public Color Color;
            public string Label;
        }

        public static readonly List<DamageNumber> Numbers = new List<DamageNumber>();

        class VisualProjectile
        {
            public Transform T;
            public LineRenderer Line;
            public Vector3 Origin, Pos, Vel;
            public float Life;
            public byte Kind;
        }

        readonly List<VisualProjectile> m_Projectiles = new List<VisualProjectile>();
        readonly Stack<VisualProjectile> m_ProjectilePool = new Stack<VisualProjectile>();

        public static void Create(Transform parent)
        {
            if (Instance != null) return;
            var go = new GameObject("FX");
            go.transform.SetParent(parent, false);
            Instance = go.AddComponent<FX>();
        }

        void Awake()
        {
            Instance = this;
            MaterialLib.Init();
            var soft = MaterialLib.NewEffect(MaterialLib.SoftCircle);
            var ring = MaterialLib.NewEffect(MaterialLib.Ring);
            var addSoft = MaterialLib.NewAdditive(MaterialLib.SoftCircle);
            var addRing = MaterialLib.NewAdditive(MaterialLib.Ring);
            var addStreak = MaterialLib.NewAdditive(MaterialLib.Streak);
            var addStar = MaterialLib.NewAdditive(MaterialLib.Star);

            m_Sparks = MakeSystem("Sparks", addStreak, 600, ParticleSystemRenderMode.Stretch, 0.6f);
            {
                var main = m_Sparks.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.32f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
                main.gravityModifier = 1.2f;
                var sol = m_Sparks.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0));
            }

            m_Flash = MakeSystem("Flash", addSoft, 64, ParticleSystemRenderMode.Billboard, 0f);
            {
                var main = m_Flash.main;
                main.startLifetime = 0.09f;
                var sol = m_Flash.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 1, 1, 0));
            }

            m_RingBill = MakeSystem("RingBillboard", addRing, 64, ParticleSystemRenderMode.Billboard, 0f);
            {
                var main = m_RingBill.main;
                main.startLifetime = 0.22f;
                var sol = m_RingBill.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 0.2f, 1, 1));
                FadeOut(m_RingBill);
            }

            m_RingGround = MakeSystem("RingGround", ring, 32, ParticleSystemRenderMode.Billboard, 0f);
            {
                var main = m_RingGround.main;
                main.startLifetime = 0.45f;
                main.startRotation3D = true;
                var r = m_RingGround.GetComponent<ParticleSystemRenderer>();
                r.alignment = ParticleSystemRenderSpace.World;
                var sol = m_RingGround.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 0.1f, 1, 1));
                FadeOut(m_RingGround);
            }

            m_Dust = MakeSystem("Dust", soft, 400, ParticleSystemRenderMode.Billboard, -0.05f);
            {
                var main = m_Dust.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
                var sol = m_Dust.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.5f, 1, 1.4f));
                FadeOut(m_Dust);
                var limit = m_Dust.limitVelocityOverLifetime;
                limit.enabled = true;
                limit.dampen = 0.15f;
                limit.limit = 0.5f;
            }

            m_Puff = MakeSystem("GasPuff", soft, 800, ParticleSystemRenderMode.Billboard, -0.02f);
            {
                var main = m_Puff.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
                var sol = m_Puff.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.4f, 1, 1.6f));
                FadeOut(m_Puff);
            }

            m_Flame = MakeSystem("Flame", soft, 600, ParticleSystemRenderMode.Billboard, 0f);
            {
                var main = m_Flame.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
                var sol = m_Flame.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1f, 1, 0.2f));
                var col = m_Flame.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[] { new GradientColorKey(new Color(1f, 0.95f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.1f), 0.5f), new GradientColorKey(new Color(0.4f, 0.1f, 0.05f), 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
                col.color = new ParticleSystem.MinMaxGradient(g);
            }

            m_Shards = MakeSystem("Shards", soft, 500, ParticleSystemRenderMode.Billboard, 1.6f);
            {
                var main = m_Shards.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
                var sol = m_Shards.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0));
            }

            m_Star = MakeSystem("ImpactStar", addStar, 32, ParticleSystemRenderMode.Billboard, 0f);
            {
                var main = m_Star.main;
                main.startLifetime = 0.11f;
                var sol = m_Star.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 1f, 1, 0.3f));
                FadeOut(m_Star);
            }

            m_Fire = MakeSystem("Fireball", addSoft, 400, ParticleSystemRenderMode.Billboard, -0.25f);
            {
                var main = m_Fire.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
                var sol = m_Fire.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 0.6f, 1, 1.4f));
                var col = m_Fire.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[] { new GradientColorKey(new Color(1f, 0.95f, 0.75f), 0f), new GradientColorKey(new Color(1f, 0.5f, 0.12f), 0.35f), new GradientColorKey(new Color(0.35f, 0.12f, 0.05f), 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
                col.color = new ParticleSystem.MinMaxGradient(g);
            }
            m_Decal = MakeSystem("Decals", MaterialLib.NewEffect(MaterialLib.Star), 200, ParticleSystemRenderMode.Billboard, 0f);
            {
                var main = m_Decal.main;
                main.startLifetime = 6f;
                main.startRotation3D = true;
                var r = m_Decal.GetComponent<ParticleSystemRenderer>();
                r.alignment = ParticleSystemRenderSpace.World;
                FadeOut(m_Decal);
            }

            m_Smoke = MakeSystem("Smoke", soft, 300, ParticleSystemRenderMode.Billboard, -0.1f);
            {
                var main = m_Smoke.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
                var sol = m_Smoke.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.6f, 1, 1.8f));
                FadeOut(m_Smoke);
            }
        }

        ParticleSystem MakeSystem(string name, Material mat, int max, ParticleSystemRenderMode mode, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; // keeps the system alive; emission is disabled so it only shows what we Emit()
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.gravityModifier = gravity;
            main.startSpeed = 0f;
            var em = ps.emission;
            em.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = mode;
            if (mode == ParticleSystemRenderMode.Stretch)
            {
                r.velocityScale = 0.045f;
                r.lengthScale = 1.5f;
            }
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        static void FadeOut(ParticleSystem ps)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
        }

        static void Emit(ParticleSystem ps, Vector3 pos, Vector3 vel, float size, Color color, float lifetime = -1f, Vector3? rot3D = null)
        {
            var p = new ParticleSystem.EmitParams
            {
                position = pos,
                velocity = vel,
                startSize = size,
                startColor = color,
                applyShapeToPosition = false,
            };
            if (lifetime > 0f) p.startLifetime = lifetime;
            if (rot3D.HasValue) p.rotation3D = rot3D.Value;
            ps.Emit(p, 1);
        }

        // ------------------------------------------------------------------ public API

        /// <summary>Melee / projectile impact. dir = direction the hit travels.</summary>
        public static void Hit(Vector3 point, Vector3 dir, Color victimColor, float power)
        {
            if (Instance == null) return;
            Instance.HitInternal(point, dir, victimColor, Mathf.Clamp(power, 0.3f, 3f));
        }

        void HitInternal(Vector3 point, Vector3 dir, Color victimColor, float power)
        {
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.up;
            dir.Normalize();
            int sparks = Mathf.RoundToInt(14 * power);
            for (int i = 0; i < sparks; i++)
            {
                Vector3 v = (dir + Random.insideUnitSphere * 0.9f).normalized * Random.Range(9f, 26f) * Mathf.Sqrt(power);
                Color c = Color.Lerp(new Color(1f, 0.95f, 0.7f), new Color(1f, 0.6f, 0.15f), Random.value);
                Emit(m_Sparks, point, v, Random.Range(0.07f, 0.16f) * Mathf.Sqrt(power), c);
            }
            int shards = Mathf.RoundToInt(7 * power);
            for (int i = 0; i < shards; i++)
            {
                Vector3 v = (dir * 0.7f + Random.insideUnitSphere).normalized * Random.Range(3f, 9f);
                Emit(m_Shards, point, v, Random.Range(0.12f, 0.25f), Color.Lerp(victimColor, Color.white, 0.25f));
            }
            Emit(m_Flash, point, Vector3.zero, 0.8f + power * 0.5f, new Color(1f, 0.95f, 0.85f, 0.9f));
            Emit(m_RingBill, point, Vector3.zero, 1.1f + power * 0.9f, new Color(1f, 0.9f, 0.7f, 0.85f));
            if (power >= 1.3f)
            {
                var p = new ParticleSystem.EmitParams
                {
                    position = point,
                    startSize = 1.6f + power * 1.1f,
                    startColor = new Color(1f, 0.97f, 0.9f, 1f),
                    rotation = Random.Range(0f, 90f),
                    applyShapeToPosition = false,
                };
                m_Star.Emit(p, 1);
            }
        }

        public static void Dust(Vector3 pos, int count, float speed, float size = 1.2f)
        {
            if (Instance == null) return;
            for (int i = 0; i < count; i++)
            {
                Vector3 d = Random.insideUnitSphere;
                d.y = Mathf.Abs(d.y) * 0.4f;
                Emit(Instance.m_Dust, pos + d * 0.3f, d.normalized * Random.Range(speed * 0.4f, speed), Random.Range(size * 0.6f, size * 1.3f),
                    new Color(0.82f, 0.8f, 0.76f, 0.55f));
            }
        }

        public static void GroundRing(Vector3 pos, float size, Color c)
        {
            if (Instance == null) return;
            Emit(Instance.m_RingGround, pos + Vector3.up * 0.15f, Vector3.zero, size, c, -1f, new Vector3(90f, 0f, 0f));
        }

        public static void Ring(Vector3 pos, float size, Color c)
        {
            if (Instance == null) return;
            Emit(Instance.m_RingBill, pos, Vector3.zero, size, c);
        }

        public static void Puff(Vector3 pos, Vector3 vel, float size = 0.5f, float alpha = 0.6f)
        {
            if (Instance == null) return;
            Emit(Instance.m_Puff, pos, vel, size, new Color(0.95f, 0.97f, 1f, alpha));
        }

        public static void Flame(Vector3 pos, Vector3 vel, float size = 0.45f)
        {
            if (Instance == null) return;
            Emit(Instance.m_Flame, pos, vel, size, Color.white);
        }

        public static void Smoke(Vector3 pos, int count, float speed, Color c)
        {
            if (Instance == null) return;
            for (int i = 0; i < count; i++)
                Emit(Instance.m_Smoke, pos, Random.insideUnitSphere * speed, Random.Range(1f, 2.2f), c);
        }

        public static void Burst(Vector3 pos, Color c, int count, float speed)
        {
            if (Instance == null) return;
            for (int i = 0; i < count; i++)
            {
                Emit(Instance.m_Sparks, pos, Random.onUnitSphere * Random.Range(speed * 0.3f, speed), Random.Range(0.1f, 0.22f), Color.Lerp(c, Color.white, 0.4f));
                if (i % 2 == 0) Emit(Instance.m_Shards, pos, Random.onUnitSphere * Random.Range(2f, speed * 0.5f), Random.Range(0.15f, 0.3f), c);
            }
            Emit(Instance.m_Flash, pos, Vector3.zero, 4f, new Color(1f, 1f, 1f, 0.9f));
        }

        public static void AddNumber(Vector3 pos, float value, bool big, Color color, string label = "")
        {
            Numbers.Add(new DamageNumber { Pos = pos + Random.insideUnitSphere * 0.3f, Value = value, Time = Time.time, Big = big, Color = color, Label = label });
            if (Numbers.Count > 40) Numbers.RemoveAt(0);
        }

        // ------------------------------------------------------------------ visual-only projectiles (remote players)

        public const byte ProjSnare = 1, ProjHook = 2, ProjRocket = 3, ProjWave = 4;

        public static void SpawnVisualProjectile(byte kind, Vector3 origin, Vector3 dir)
        {
            if (Instance == null) return;
            Instance.SpawnProjectileInternal(kind, origin, dir);
        }

        void SpawnProjectileInternal(byte kind, Vector3 origin, Vector3 dir)
        {
            VisualProjectile p = m_ProjectilePool.Count > 0 ? m_ProjectilePool.Pop() : CreateProjectile();
            p.Kind = kind;
            p.Origin = origin;
            p.Pos = origin;
            p.Vel = dir.normalized * (kind == ProjSnare ? 85f : 140f);
            p.Life = kind == ProjSnare ? 0.85f : 0.45f;
            p.T.gameObject.SetActive(true);
            p.T.position = origin;
            p.T.localScale = Vector3.one * (kind == ProjSnare ? 0.45f : 0.3f);
            MaterialLib.SetColor(p.T.GetComponent<MeshRenderer>().sharedMaterial, kind == ProjSnare ? Color.white : new Color(0.75f, 0.78f, 0.85f));
            m_Projectiles.Add(p);
        }

        VisualProjectile CreateProjectile()
        {
            var t = MaterialLib.Part(transform, "Projectile", MaterialLib.SphereMesh, MaterialLib.NewLit(Color.white), Vector3.zero, Vector3.one * 0.4f);
            var line = t.gameObject.AddComponent<LineRenderer>();
            line.sharedMaterial = MaterialLib.NewEffect(MaterialLib.White);
            line.widthMultiplier = 0.05f;
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.startColor = line.endColor = new Color(1f, 1f, 1f, 0.8f);
            return new VisualProjectile { T = t, Line = line };
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = m_Projectiles.Count - 1; i >= 0; i--)
            {
                var p = m_Projectiles[i];
                p.Life -= dt;
                Vector3 step = p.Vel * dt;
                bool done = p.Life <= 0f;
                if (!done && Physics.SphereCast(p.Pos, 0.25f, step.normalized, out RaycastHit hit, step.magnitude, Layers.WorldMask | Layers.PlayerMask, QueryTriggerInteraction.Ignore)
                    && (p.Pos - p.Origin).sqrMagnitude > 4f)
                {
                    p.Pos = hit.point;
                    done = true;
                    if (p.Kind == ProjSnare) for (int k = 0; k < 6; k++) Puff(hit.point, Random.insideUnitSphere * 3f, 0.6f, 0.8f);
                    else Hit(hit.point, -step, Color.gray, 0.5f);
                }
                else p.Pos += step;

                p.T.position = p.Pos;
                p.Line.SetPosition(0, p.Origin);
                p.Line.SetPosition(1, p.Pos);
                if (done)
                {
                    p.T.gameObject.SetActive(false);
                    m_Projectiles.RemoveAt(i);
                    m_ProjectilePool.Push(p);
                }
            }

            UpdateWeaponFx(dt);

            float now = Time.time;
            for (int i = Numbers.Count - 1; i >= 0; i--)
                if (now - Numbers[i].Time > 1.1f) Numbers.RemoveAt(i);
        }
    }
}
