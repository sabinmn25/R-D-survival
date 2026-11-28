using System.Collections.Generic;
using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// Builds the arena procedurally from a fixed seed, so every client generates the identical map locally
    /// (nothing about the map is sent over the network).
    /// </summary>
    public static class ArenaBuilder
    {
        public const float Half = 150f;          // walls at +-150
        public const float OutOfBounds = 153f;   // past the walls = out
        public const float KillY = -30f;

        public static readonly List<Vector3> SpawnPoints = new List<Vector3>();
        public static Vector3 Center => Vector3.zero;

        static Transform s_Root;

        static readonly Color[] s_Stone =
        {
            Util.Hex("#CDBB9E"), Util.Hex("#8C99A8"), Util.Hex("#B8775A"), Util.Hex("#E6DCC9"),
            Util.Hex("#6F8F8E"), Util.Hex("#A8A0B8"), Util.Hex("#D2A679"),
        };

        static readonly Color s_Accent = Util.Hex("#FF8A3D");
        static readonly Color s_Accent2 = Util.Hex("#38D6C4");

        public static Transform Build()
        {
            if (s_Root != null) return s_Root;
            MaterialLib.Init();
            s_Root = new GameObject("Arena").transform;
            var rng = new System.Random(20261128);
            SpawnPoints.Clear();

            // Ground and boundary
            Block("Ground", new Vector3(0, -1f, 0), new Vector3(Half * 2f + 40f, 2f, Half * 2f + 40f), Util.Hex("#7E9483"), MaterialLib.Ground);
            Color wall = Util.Hex("#9AA3AE");
            Block("WallN", new Vector3(0, 45f, Half), new Vector3(Half * 2f + 4f, 90f, 4f), wall);
            Block("WallS", new Vector3(0, 45f, -Half), new Vector3(Half * 2f + 4f, 90f, 4f), wall);
            Block("WallE", new Vector3(Half, 45f, 0), new Vector3(4f, 90f, Half * 2f), wall);
            Block("WallW", new Vector3(-Half, 45f, 0), new Vector3(4f, 90f, Half * 2f), wall);
            for (int i = -6; i <= 6; i++)
            {
                // glowing strips on the walls for orientation
                GlowBlock(new Vector3(i * 22f, 30f, Half - 2.2f), new Vector3(1.2f, 50f, 0.3f), i % 2 == 0 ? s_Accent : s_Accent2);
                GlowBlock(new Vector3(i * 22f, 30f, -Half + 2.2f), new Vector3(1.2f, 50f, 0.3f), i % 2 == 0 ? s_Accent2 : s_Accent);
                GlowBlock(new Vector3(Half - 2.2f, 30f, i * 22f), new Vector3(0.3f, 50f, 1.2f), i % 2 == 0 ? s_Accent : s_Accent2);
                GlowBlock(new Vector3(-Half + 2.2f, 30f, i * 22f), new Vector3(0.3f, 50f, 1.2f), i % 2 == 0 ? s_Accent2 : s_Accent);
            }

            // Central spire with a ring platform
            Block("Spire", new Vector3(0, 65f, 0), new Vector3(10f, 130f, 10f), Util.Hex("#E9E1D2"));
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f;
                Vector3 dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
                Block("Buttress", dir * 9f + Vector3.up * 18f, Rot(new Vector3(3f, 36f, 8f), a), Util.Hex("#CFC6B4"));
            }
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f;
                Vector3 dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
                var t = Block("Ring", dir * 17f + Vector3.up * 48f, new Vector3(14f, 1.4f, 6f), Util.Hex("#4C5B6B"));
                t.rotation = Quaternion.Euler(0, a, 0);
                GlowBlock(dir * 20.2f + Vector3.up * 47.2f, new Vector3(10f, 0.3f, 0.3f), s_Accent2).rotation = Quaternion.Euler(0, a, 0);
            }
            GlowBlock(new Vector3(0, 131f, 0), new Vector3(3f, 3f, 3f), s_Accent);

            // City blocks
            const float cell = 28f;
            var heights = new Dictionary<Vector2Int, float>();
            var foot = new Dictionary<Vector2Int, Vector2>();
            for (int ix = 0; ix < 10; ix++)
                for (int iz = 0; iz < 10; iz++)
                {
                    Vector3 c = new Vector3((ix - 4.5f) * cell, 0, (iz - 4.5f) * cell);
                    float d = new Vector2(c.x, c.z).magnitude;
                    if (d < 30f) continue;                      // central plaza
                    if (rng.NextDouble() < 0.12) continue;      // a few open lots
                    float fx = R(rng, 9f, 16f), fz = R(rng, 9f, 16f);
                    float h = R(rng, 16f, 52f) + Mathf.Clamp01(1f - d / 190f) * 28f;
                    Color col = s_Stone[rng.Next(s_Stone.Length)];
                    Block("Tower", c + Vector3.up * (h * 0.5f), new Vector3(fx, h, fz), col);
                    // roof cap + trim
                    Block("Roof", c + Vector3.up * (h + 0.4f), new Vector3(fx + 1.2f, 0.8f, fz + 1.2f), Color.Lerp(col, Color.black, 0.35f));
                    if (rng.NextDouble() < 0.5)
                        GlowBlock(c + Vector3.up * (h + 0.95f), new Vector3(fx + 1.25f, 0.18f, 0.18f), rng.NextDouble() < 0.5 ? s_Accent : s_Accent2);
                    if (rng.NextDouble() < 0.45)
                    {
                        float ah = R(rng, 4f, 10f);
                        Block("Antenna", c + new Vector3(R(rng, -fx * 0.3f, fx * 0.3f), h + ah * 0.5f, R(rng, -fz * 0.3f, fz * 0.3f)), new Vector3(0.6f, ah, 0.6f), Util.Hex("#555B66"));
                    }
                    // stacked setback on taller towers
                    if (h > 45f && rng.NextDouble() < 0.6)
                    {
                        float h2 = R(rng, 8f, 18f);
                        Block("Setback", c + Vector3.up * (h + 0.8f + h2 * 0.5f), new Vector3(fx * 0.6f, h2, fz * 0.6f), Color.Lerp(col, Color.white, 0.15f));
                        h += h2;
                    }
                    var key = new Vector2Int(ix, iz);
                    heights[key] = h;
                    foot[key] = new Vector2(fx, fz);
                }

            // Sky bridges between neighbouring towers
            foreach (var kv in heights)
            {
                Vector2Int k = kv.Key;
                TryBridge(rng, k, new Vector2Int(k.x + 1, k.y), heights, foot, cell);
                TryBridge(rng, k, new Vector2Int(k.x, k.y + 1), heights, foot, cell);
            }

            // Floating platforms (grapple targets in open air)
            for (int i = 0; i < 16; i++)
            {
                float a = i / 16f * 360f + R(rng, -8f, 8f);
                float r = R(rng, 38f, 120f);
                Vector3 p = Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                p.y = R(rng, 34f, 72f);
                Block("Float", p, new Vector3(R(rng, 8f, 13f), 1.6f, R(rng, 8f, 13f)), Util.Hex("#5A6E86"));
                GlowBlock(p + Vector3.down * 1.0f, new Vector3(3f, 0.4f, 3f), s_Accent2);
            }

            // Ground cover: crates and low walls in the streets
            for (int i = 0; i < 60; i++)
            {
                int gx = rng.Next(-5, 6), gz = rng.Next(-5, 6);
                // offset away from the intersection centre, which is where players spawn
                float ox = (rng.NextDouble() < 0.5 ? -1f : 1f) * R(rng, 3.5f, 7f);
                float oz = (rng.NextDouble() < 0.5 ? -1f : 1f) * R(rng, 3.5f, 7f);
                Vector3 p = new Vector3(gx * cell + ox, 0, gz * cell + oz);
                if (p.magnitude < 14f) continue;
                if (rng.NextDouble() < 0.6)
                {
                    float s = R(rng, 1.6f, 3.2f);
                    Block("Crate", p + Vector3.up * (s * 0.5f), new Vector3(s, s, s), Util.Hex("#B08455")).rotation = Quaternion.Euler(0, R(rng, 0, 90), 0);
                }
                else
                {
                    bool alongX = rng.NextDouble() < 0.5;
                    Block("LowWall", p + Vector3.up * 0.9f, alongX ? new Vector3(7f, 1.8f, 1f) : new Vector3(1f, 1.8f, 7f), Util.Hex("#A9A9A2"));
                }
            }

            // Lamp posts at intersections
            for (int gx = -5; gx <= 5; gx++)
                for (int gz = -5; gz <= 5; gz++)
                {
                    if ((gx + gz) % 2 != 0) continue;
                    Vector3 p = new Vector3(gx * cell + 5f, 0, gz * cell + 5f);
                    if (Mathf.Abs(p.x) > Half - 6 || Mathf.Abs(p.z) > Half - 6 || p.magnitude < 12f) continue;
                    Block("Lamp", p + Vector3.up * 3f, new Vector3(0.3f, 6f, 0.3f), Util.Hex("#3E444D"));
                    GlowBlock(p + Vector3.up * 6.2f, new Vector3(0.7f, 0.5f, 0.7f), Util.Hex("#FFE2A8"));
                }

            // Spawn points on street intersections (streets are guaranteed free of towers)
            for (int gx = -4; gx <= 4; gx++)
                for (int gz = -4; gz <= 4; gz++)
                {
                    if (gx == 0 && gz == 0) continue;
                    if ((gx * 7 + gz * 3) % 2 != 0) continue;
                    SpawnPoints.Add(new Vector3(gx * cell, 0.3f, gz * cell));
                }
            // plus the spire ring platform
            for (int i = 0; i < 4; i++)
                SpawnPoints.Add(Quaternion.Euler(0, i * 90f, 0) * Vector3.forward * 17f + Vector3.up * 49.5f);

            return s_Root;
        }

        static void TryBridge(System.Random rng, Vector2Int a, Vector2Int b, Dictionary<Vector2Int, float> heights, Dictionary<Vector2Int, Vector2> foot, float cell)
        {
            if (!heights.TryGetValue(b, out float hb)) return;
            if (rng.NextDouble() > 0.28) return;
            float ha = heights[a];
            float y = Mathf.Min(ha, hb) * R(rng, 0.45f, 0.8f);
            Vector3 ca = new Vector3((a.x - 4.5f) * cell, y, (a.y - 4.5f) * cell);
            Vector3 cb = new Vector3((b.x - 4.5f) * cell, y, (b.y - 4.5f) * cell);
            Vector3 mid = (ca + cb) * 0.5f;
            bool alongX = a.y == b.y;
            float len = cell;
            Vector3 size = alongX ? new Vector3(len, 0.8f, 3.2f) : new Vector3(3.2f, 0.8f, len);
            Block("Bridge", mid, size, Util.Hex("#5B6670"));
            Vector3 railOff = alongX ? new Vector3(0, 0.7f, 1.5f) : new Vector3(1.5f, 0.7f, 0);
            GlowBlock(mid + railOff, alongX ? new Vector3(len * 0.8f, 0.12f, 0.12f) : new Vector3(0.12f, 0.12f, len * 0.8f), s_Accent);
            GlowBlock(mid - new Vector3(railOff.x, -railOff.y, railOff.z), alongX ? new Vector3(len * 0.8f, 0.12f, 0.12f) : new Vector3(0.12f, 0.12f, len * 0.8f), s_Accent);
        }

        static Vector3 Rot(Vector3 size, float yaw)
        {
            // swap footprint for 90/270 degree rotations
            int q = Mathf.RoundToInt(yaw / 90f) & 3;
            return (q == 1 || q == 3) ? new Vector3(size.z, size.y, size.x) : size;
        }

        static float R(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

        static Transform Block(string name, Vector3 center, Vector3 size, Color color, Material mat = null)
        {
            var go = new GameObject(name);
            go.layer = Layers.World;
            var t = go.transform;
            t.SetParent(s_Root, false);
            t.position = center;
            go.AddComponent<MeshFilter>().sharedMesh = MaterialLib.Box(size);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat != null ? mat : MaterialLib.Building;
            MaterialLib.Tint(r, color);
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            go.isStatic = true;
            return t;
        }

        static Transform GlowBlock(Vector3 center, Vector3 size, Color color)
        {
            var go = new GameObject("Glow");
            go.layer = Layers.World;
            var t = go.transform;
            t.SetParent(s_Root, false);
            t.position = center;
            go.AddComponent<MeshFilter>().sharedMesh = MaterialLib.Box(size, 1f);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = MaterialLib.LitGlow;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            MaterialLib.TintWithEmission(r, color, color * 2.2f);
            return t;
        }

        public static bool IsOutOfBounds(Vector3 p)
            => p.y < KillY || Mathf.Abs(p.x) > OutOfBounds || Mathf.Abs(p.z) > OutOfBounds;
    }
}
