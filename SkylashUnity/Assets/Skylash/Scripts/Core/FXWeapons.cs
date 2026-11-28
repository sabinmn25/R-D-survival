using System.Collections.Generic;
using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// Weapon effects: tracers, muzzle flashes, railgun beam, shockwave, gravity blast, rockets, explosions,
    /// bullet impacts and melee slash arcs. Everything is pooled.
    /// </summary>
    public partial class FX
    {
        class Line
        {
            public LineRenderer R;
            public float Born, Life, Width;
            public Color Color;
        }

        class Arc
        {
            public Transform T;
            public Material M;
            public float Born, Life, Scale0, Scale1;
            public Color Color;
        }

        class Rocket
        {
            public Transform T;
            public Vector3 Pos, Vel;
            public PlayerNet Target;
            public float Life;
        }

        class Wave
        {
            public Transform T;
            public Material M;
            public Vector3 From, Dir;
            public float Born;
            public Color Color;
        }

        readonly List<Line> m_Lines = new List<Line>();
        readonly Stack<Line> m_LinePool = new Stack<Line>();
        readonly List<Arc> m_Arcs = new List<Arc>();
        readonly Stack<Arc> m_ArcPool = new Stack<Arc>();
        readonly List<Rocket> m_Rockets = new List<Rocket>();
        readonly List<Wave> m_Waves = new List<Wave>();
        Material m_LineMat;
        static Texture2D s_ArcTex;

        // ------------------------------------------------------------------ gunfire

        /// <summary>Visuals for one shot (local or replicated).</summary>
        public static void Shot(WeaponId w, Vector3 from, Vector3 to, int seed, Color owner)
        {
            if (Instance == null) return;
            Instance.ShotInternal(w, from, to, seed, owner);
        }

        void ShotInternal(WeaponId w, Vector3 from, Vector3 to, int seed, Color owner)
        {
            Vector3 dir = (to - from).normalized;
            switch (w)
            {
                case WeaponId.Pistol:
                case WeaponId.Rifle:
                    MuzzleFlash(from, dir, w == WeaponId.Rifle ? 1f : 0.7f);
                    AddLine(from, to, new Color(1f, 0.85f, 0.55f, 0.9f), 0.035f, 0.06f);
                    break;
                case WeaponId.Shotgun:
                {
                    MuzzleFlash(from, dir, 1.6f);
                    var rng = new System.Random(seed);
                    for (int i = 0; i < 6; i++)
                    {
                        Vector3 d = (dir + new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * 0.22f).normalized;
                        AddLine(from, from + d * Mathf.Min(40f, Vector3.Distance(from, to) + 4f), new Color(1f, 0.8f, 0.5f, 0.8f), 0.025f, 0.07f);
                    }
                    for (int i = 0; i < 8; i++) Puff(from + dir * 0.6f, dir * Random.Range(4f, 9f) + Random.insideUnitSphere * 2f, 0.6f, 0.4f);
                    break;
                }
                case WeaponId.Railgun:
                {
                    Color c = new Color(0.45f, 0.9f, 1f, 1f);
                    AddLine(from, to, c, 0.22f, 0.4f);
                    AddLine(from, to, Color.white, 0.07f, 0.25f);
                    float len = Vector3.Distance(from, to);
                    for (float t = 2f; t < len; t += 6f) Ring(from + dir * t, 1.2f, new Color(0.5f, 0.9f, 1f, 0.6f));
                    MuzzleFlash(from, dir, 2f);
                    Burst(from + dir * 0.5f, c, 10, 10f);
                    break;
                }
                case WeaponId.WaveCannon:
                {
                    MuzzleFlash(from, dir, 1.2f);
                    var wv = new Wave { From = from, Dir = dir, Born = Time.time, Color = new Color(0.62f, 0.55f, 1f, 1f) };
                    var go = new GameObject("WaveFx");
                    go.transform.SetParent(transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = MeshGen.Arc(360f, 0.72f, 1f, 48);
                    var mr = go.AddComponent<MeshRenderer>();
                    wv.M = MaterialLib.NewAdditive(ArcTex);
                    mr.sharedMaterial = wv.M;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    wv.T = go.transform;
                    m_Waves.Add(wv);
                    break;
                }
                case WeaponId.GravityBlaster:
                {
                    Color c = new Color(1f, 0.4f, 0.85f, 1f);
                    for (int i = 0; i < 40; i++)
                    {
                        Vector3 d = (dir + Random.insideUnitSphere * 0.45f).normalized;
                        Emit(m_Sparks, from + d * 0.5f, d * Random.Range(18f, 40f), Random.Range(0.12f, 0.25f), Color.Lerp(c, Color.white, Random.value * 0.5f));
                    }
                    for (int i = 0; i < 5; i++) Ring(from + dir * (2f + i * 4f), 2.5f + i * 2.2f, new Color(1f, 0.45f, 0.9f, 0.7f - i * 0.1f));
                    MuzzleFlash(from, dir, 1.8f);
                    break;
                }
            }
        }

        void MuzzleFlash(Vector3 at, Vector3 dir, float power)
        {
            Emit(m_Flash, at + dir * 0.15f, Vector3.zero, 0.5f * power, new Color(1f, 0.85f, 0.55f, 1f));
            for (int i = 0; i < Mathf.RoundToInt(4 * power); i++)
                Emit(m_Sparks, at, (dir + Random.insideUnitSphere * 0.3f).normalized * Random.Range(8f, 20f), 0.05f, new Color(1f, 0.8f, 0.4f));
        }

        void AddLine(Vector3 a, Vector3 b, Color c, float width, float life)
        {
            if (m_LineMat == null) m_LineMat = MaterialLib.NewAdditive(MaterialLib.White);
            Line l = m_LinePool.Count > 0 ? m_LinePool.Pop() : null;
            if (l == null)
            {
                var go = new GameObject("Tracer");
                go.transform.SetParent(transform, false);
                var r = go.AddComponent<LineRenderer>();
                r.sharedMaterial = m_LineMat;
                r.useWorldSpace = true;
                r.positionCount = 2;
                r.numCapVertices = 2;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                l = new Line { R = r };
            }
            l.R.gameObject.SetActive(true);
            l.R.SetPosition(0, a);
            l.R.SetPosition(1, b);
            l.Born = Time.time;
            l.Life = life;
            l.Width = width;
            l.Color = c;
            m_Lines.Add(l);
        }

        public static void BulletImpact(Vector3 point, Vector3 normal)
        {
            if (Instance == null) return;
            for (int i = 0; i < 5; i++)
                Emit(Instance.m_Sparks, point, (normal + Random.insideUnitSphere * 0.7f).normalized * Random.Range(4f, 12f), 0.05f, new Color(1f, 0.85f, 0.5f));
            Emit(Instance.m_Dust, point + normal * 0.1f, normal * 1.2f, 0.45f, new Color(0.7f, 0.68f, 0.65f, 0.5f));
            Decal(point, normal, 0.28f);
        }

        static void Decal(Vector3 point, Vector3 normal, float size)
        {
            if (Instance == null || normal.sqrMagnitude < 0.01f) return;
            Vector3 e = Quaternion.LookRotation(-normal).eulerAngles;
            Emit(Instance.m_Decal, point + normal * 0.03f, Vector3.zero, size, new Color(0.08f, 0.07f, 0.07f, 0.75f), -1f, e);
        }

        public static void WallCrack(Vector3 point, Vector3 normal)
        {
            Decal(point, normal, 2.4f);
        }

        // ------------------------------------------------------------------ explosions & rockets

        public static void Explosion(Vector3 pos, float scale)
        {
            if (Instance == null) return;
            var fx = Instance;
            Emit(fx.m_Flash, pos, Vector3.zero, 9f * scale, new Color(1f, 0.9f, 0.7f, 1f));
            for (int i = 0; i < 26; i++)
                Emit(fx.m_Fire, pos + Random.insideUnitSphere * 1.2f * scale, Random.onUnitSphere * Random.Range(2f, 9f) * scale + Vector3.up * 2f, Random.Range(1.6f, 3.4f) * scale, Color.white);
            for (int i = 0; i < 30; i++)
                Emit(fx.m_Sparks, pos, Random.onUnitSphere * Random.Range(10f, 34f), Random.Range(0.1f, 0.2f), new Color(1f, 0.75f, 0.35f));
            Smoke(pos + Vector3.up, 16, 5f * scale, new Color(0.22f, 0.21f, 0.2f, 0.7f));
            Ring(pos, 12f * scale, new Color(1f, 0.85f, 0.6f, 0.8f));
            GroundRing(pos + Vector3.down * 0.5f, 10f * scale, new Color(1f, 0.7f, 0.4f, 0.6f));
            if (Physics.Raycast(pos + Vector3.up, Vector3.down, out RaycastHit h, 4f, Layers.WorldMask)) Decal(h.point, h.normal, 5f * scale);
        }

        public static void SpawnRocket(Vector3 origin, Vector3 dir, PlayerNet target)
        {
            if (Instance == null) return;
            var go = new GameObject("RocketFx");
            go.transform.SetParent(Instance.transform, false);
            MaterialLib.Part(go.transform, "Body", MeshGen.Limb(0.7f, 0.07f, 0.06f), MaterialLib.NewLit(new Color(0.85f, 0.85f, 0.82f), 0.6f), new Vector3(0, 0, 0.35f), Vector3.one, new Vector3(90f, 0, 0));
            MaterialLib.Part(go.transform, "Tip", MeshGen.Cone(0.2f, 0.07f), MaterialLib.NewLit(new Color(0.85f, 0.2f, 0.15f), 0.5f), new Vector3(0, 0, 0.35f), Vector3.one, new Vector3(-90f, 0, 0));
            Instance.m_Rockets.Add(new Rocket { T = go.transform, Pos = origin, Vel = dir.normalized * 46f, Target = target, Life = 5f });
        }

        // ------------------------------------------------------------------ melee arcs

        static Texture2D ArcTex
        {
            get
            {
                if (s_ArcTex != null) return s_ArcTex;
                const int W = 128, H = 32;
                s_ArcTex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float u = (x + 0.5f) / W, v = (y + 0.5f) / H;
                        float along = Mathf.Pow(Mathf.Sin(u * Mathf.PI), 0.7f) * Mathf.Lerp(0.35f, 1f, u); // brighter at the leading end
                        float across = Mathf.Pow(v, 1.6f) * (1f - Mathf.Pow(Mathf.Max(0f, v - 0.92f) / 0.08f, 2f));
                        float a = Mathf.Clamp01(along * across * 1.4f);
                        s_ArcTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                s_ArcTex.Apply();
                return s_ArcTex;
            }
        }

        /// <summary>A crescent that follows the swing of a melee attack.</summary>
        public static void SwingArc(Transform owner, AttackStyle style, Vector3 worldDir, Color color)
        {
            if (Instance == null || owner == null) return;
            Vector3 local = owner.InverseTransformDirection(worldDir.sqrMagnitude > 0.01f ? worldDir : owner.forward);
            Quaternion look = Quaternion.LookRotation(local.sqrMagnitude > 0.01f ? local : Vector3.forward);
            switch (style)
            {
                case AttackStyle.SlashRight: Instance.AddArc(owner, look * Quaternion.Euler(0, 0, -35f), 160f, 2.4f, color, 0.17f); break;
                case AttackStyle.SlashLeft: Instance.AddArc(owner, look * Quaternion.Euler(0, 0, 35f), 160f, 2.4f, color, 0.17f); break;
                case AttackStyle.SlashCross:
                    Instance.AddArc(owner, look * Quaternion.Euler(0, 0, -42f), 170f, 2.7f, color, 0.2f);
                    Instance.AddArc(owner, look * Quaternion.Euler(0, 0, 42f), 170f, 2.7f, color, 0.2f);
                    break;
                case AttackStyle.Spin: Instance.AddArc(owner, Quaternion.identity, 360f, 2.4f, color, 0.3f); break;
                case AttackStyle.Takedown: Instance.AddArc(owner, look * Quaternion.Euler(0, 0, 90f), 150f, 2.2f, Color.white, 0.2f); break;
            }
        }

        /// <summary>A small crescent across the impact point.</summary>
        public static void SlashArc(Vector3 point, Vector3 dir, Color color, float scale)
        {
            if (Instance == null) return;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            Quaternion q = Quaternion.LookRotation(dir.normalized) * Quaternion.Euler(0, 0, Random.Range(0f, 180f));
            Instance.AddArc(null, q, 150f, 0.9f * scale, color, 0.13f, point);
        }

        void AddArc(Transform owner, Quaternion localRot, float span, float radius, Color color, float life, Vector3 worldPos = default)
        {
            Arc a = m_ArcPool.Count > 0 ? m_ArcPool.Pop() : null;
            if (a == null)
            {
                var go = new GameObject("Arc");
                go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                a = new Arc { T = go.transform, M = MaterialLib.NewAdditive(ArcTex) };
                mr.sharedMaterial = a.M;
            }
            a.T.gameObject.SetActive(true);
            a.T.GetComponent<MeshFilter>().sharedMesh = MeshGen.Arc(span, 0.62f, 1f, span >= 300f ? 48 : 24);
            if (owner != null)
            {
                a.T.SetParent(owner, false);
                a.T.localPosition = new Vector3(0f, 1.1f, 0f);
                a.T.localRotation = localRot;
            }
            else
            {
                a.T.SetParent(transform, false);
                a.T.SetPositionAndRotation(worldPos, localRot);
            }
            a.Born = Time.time;
            a.Life = life;
            a.Scale0 = radius * 0.8f;
            a.Scale1 = radius * 1.1f;
            a.Color = color;
            m_Arcs.Add(a);
        }

        // ------------------------------------------------------------------ per frame

        void UpdateWeaponFx(float dt)
        {
            float now = Time.time;
            for (int i = m_Lines.Count - 1; i >= 0; i--)
            {
                var l = m_Lines[i];
                float k = 1f - (now - l.Born) / l.Life;
                if (k <= 0f)
                {
                    l.R.gameObject.SetActive(false);
                    m_Lines.RemoveAt(i);
                    m_LinePool.Push(l);
                    continue;
                }
                l.R.widthMultiplier = l.Width * (0.4f + 0.6f * k);
                l.R.startColor = l.R.endColor = new Color(l.Color.r * k, l.Color.g * k, l.Color.b * k, l.Color.a * k);
            }

            for (int i = m_Arcs.Count - 1; i >= 0; i--)
            {
                var a = m_Arcs[i];
                float t = (now - a.Born) / a.Life;
                if (t >= 1f || a.T == null)
                {
                    if (a.T != null) a.T.gameObject.SetActive(false);
                    m_Arcs.RemoveAt(i);
                    if (a.T != null) { a.T.SetParent(transform, false); m_ArcPool.Push(a); }
                    continue;
                }
                float s = Mathf.Lerp(a.Scale0, a.Scale1, 1f - (1f - t) * (1f - t));
                a.T.localScale = new Vector3(s, s, s);
                float f = 1f - t * t;
                MaterialLib.SetColor(a.M, new Color(a.Color.r * f, a.Color.g * f, a.Color.b * f, f));
            }

            for (int i = m_Rockets.Count - 1; i >= 0; i--)
            {
                var r = m_Rockets[i];
                r.Life -= dt;
                if (r.Target != null && r.Target.IsAlive)
                {
                    Vector3 want = (r.Target.Center - r.Pos).normalized * r.Vel.magnitude;
                    r.Vel = Vector3.RotateTowards(r.Vel, want, 2.4f * dt, 0f);
                }
                Vector3 step = r.Vel * dt;
                bool done = r.Life <= 0f || Physics.Raycast(r.Pos, step.normalized, step.magnitude + 0.3f, Layers.WorldMask, QueryTriggerInteraction.Ignore)
                            || (r.Target != null && Vector3.Distance(r.Pos, r.Target.Center) < 1.2f);
                r.Pos += step;
                r.T.SetPositionAndRotation(r.Pos, Quaternion.LookRotation(r.Vel));
                Flame(r.Pos - r.Vel.normalized * 0.1f, -r.Vel * 0.15f + Random.insideUnitSphere, 0.35f);
                Smoke(r.Pos - r.Vel.normalized * 0.4f, 1, 0.5f, new Color(0.75f, 0.75f, 0.75f, 0.35f));
                if (done)
                {
                    Destroy(r.T.gameObject);
                    m_Rockets.RemoveAt(i);
                }
            }

            for (int i = m_Waves.Count - 1; i >= 0; i--)
            {
                var w = m_Waves[i];
                float age = now - w.Born;
                if (age > 0.9f)
                {
                    Destroy(w.T.gameObject);
                    m_Waves.RemoveAt(i);
                    continue;
                }
                float radius = Mathf.Min(1f + age * 10f, 6.5f);
                w.T.position = w.From + w.Dir * (age * 55f);
                w.T.rotation = Quaternion.LookRotation(w.Dir) * Quaternion.Euler(90f, 0f, 0f);
                w.T.localScale = Vector3.one * radius;
                float f = 1f - age / 0.9f;
                MaterialLib.SetColor(w.M, new Color(w.Color.r * f, w.Color.g * f, w.Color.b * f, f));
                if (Random.value < 0.5f) Emit(m_Sparks, w.T.position + Random.onUnitSphere * radius, w.Dir * 20f, 0.12f, w.Color);
            }
        }
    }
}
