using System.Collections.Generic;
using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// Builds the arena procedurally from a fixed seed, so every client generates the identical map locally
    /// (nothing about the map is sent over the network).
    ///
    /// Art direction: a golden-hour sky city. Warm stone and cream towers with three facade styles, floor bands,
    /// cornices and rooftop clutter; real streets (asphalt, raised sidewalks, lane paint); a paved central plaza
    /// with a stepped spire; floating sky islands; glowing cyan/amber accents; and a fogged skyline beyond the walls.
    /// </summary>
    public static class ArenaBuilder
    {
        public const float Half = 150f;          // walls at +-150
        public const float OutOfBounds = 153f;   // past the walls = out
        public const float KillY = -30f;
        public const float Cell = 28f;

        public static readonly List<Vector3> SpawnPoints = new List<Vector3>();
        public static Vector3 Center => Vector3.zero;

        /// <summary>Where the title-screen character stands (on the spire ring, facing the camera) and the camera spot.</summary>
        public static readonly Vector3 ShowcasePoint = new Vector3(0f, 48.7f, -17f);
        public static readonly Vector3 ShowcaseCamera = new Vector3(1.3f, 50.0f, -12.6f);

        public static readonly Color AccentCyan = Util.Hex("#3DF2E0");
        public static readonly Color AccentAmber = Util.Hex("#FFB547");

        static Transform s_Root, s_Static;
        static System.Random s_Rng;

        // palettes per facade style (punched stone, glass, ribbon)
        static readonly Color[][] s_Palettes =
        {
            new[] { Util.Hex("#E3C9A3"), Util.Hex("#D69C76"), Util.Hex("#EADFCB"), Util.Hex("#C9A27E"), Util.Hex("#B8775A") },
            new[] { Util.Hex("#9CB8D6"), Util.Hex("#A9C7C9"), Util.Hex("#B4B9D8"), Util.Hex("#8FA9C4") },
            new[] { Util.Hex("#F0E6D6"), Util.Hex("#D9D2C5"), Util.Hex("#E8C9B0"), Util.Hex("#CFD8D6") },
        };

        static readonly Color s_Sidewalk = Util.Hex("#D6CEC1");
        static readonly Color s_Asphalt = Util.Hex("#6A6462");
        static readonly Color s_Plaza = Util.Hex("#E2D8C6");
        static readonly Color s_Trim = Util.Hex("#5E5A5C");
        static readonly Color s_Grass = Util.Hex("#7FAE5C");
        static readonly Color s_Leaf = Util.Hex("#6E9F4E");
        static readonly Color s_Leaf2 = Util.Hex("#93B85A");
        static readonly Color s_Bark = Util.Hex("#7A5A43");
        static readonly Color s_Rock = Util.Hex("#9E8E80");
        static readonly Color s_Soil = Util.Hex("#8A6A50");
        static readonly Color s_Wall = Util.Hex("#7D8697");
        static readonly Color s_Far = Util.Hex("#9EA3B5");

        public static Transform Build()
        {
            if (s_Root != null) return s_Root;
            MaterialLib.Init();
            s_Root = new GameObject("Arena").transform;
            s_Static = new GameObject("Static").transform;
            s_Static.SetParent(s_Root, false);
            s_Rng = new System.Random(20261128);
            SpawnPoints.Clear();

            BuildGround();
            BuildWalls();
            BuildSpire();
            var heights = BuildCity();
            BuildBridges(heights);
            BuildIslands();
            BuildStreetProps();
            BuildPaint();
            BuildSkyline();

            // spawn points on street intersections (asphalt, guaranteed free of towers)
            for (int gx = -4; gx <= 4; gx++)
                for (int gz = -4; gz <= 4; gz++)
                {
                    if (gx == 0 && gz == 0) continue;
                    if ((gx * 7 + gz * 3) % 2 != 0) continue;
                    SpawnPoints.Add(new Vector3(gx * Cell, 0.3f, gz * Cell));
                }
            for (int i = 0; i < 4; i++)
                SpawnPoints.Add(Quaternion.Euler(0, i * 90f, 0) * Vector3.forward * 17f + Vector3.up * 49.5f);

            // merge everything that never moves into few draw calls
            StaticBatchingUtility.Combine(s_Static.gameObject);
            return s_Root;
        }

        static float R(float min, float max) => min + (float)s_Rng.NextDouble() * (max - min);
        static bool Chance(double p) => s_Rng.NextDouble() < p;
        static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);

        // ------------------------------------------------------------------ ground

        static void BuildGround()
        {
            Box("Ground", new Vector3(0, -1f, 0), new Vector3(1400f, 2f, 1400f), Surface.Asphalt, s_Asphalt);

            // plaza: two overlapping squares make an octagon, plus an inner ring of light
            Box("Plaza", new Vector3(0, 0.09f, 0), new Vector3(62f, 0.18f, 62f), Surface.Concrete, s_Plaza);
            Box("Plaza45", new Vector3(0, 0.09f, 0), new Vector3(62f, 0.18f, 62f), Surface.Concrete, s_Plaza, 45f);
            for (int i = 0; i < 16; i++)
            {
                float a = i * 22.5f;
                Vector3 d = Quaternion.Euler(0, a, 0) * Vector3.forward;
                Glow(d * 25f + Vector3.up * 0.2f, new Vector3(9.4f, 0.06f, 0.35f), i % 2 == 0 ? AccentCyan : AccentAmber, a);
                Box("Bench", d * 29f + Vector3.up * 0.45f, new Vector3(4f, 0.5f, 1f), Surface.Concrete, Shade(s_Plaza, 0.8f), a);
            }
        }

        static void BuildWalls()
        {
            float h = 90f;
            Box("WallN", new Vector3(0, h / 2f, Half), new Vector3(Half * 2f + 4f, h, 4f), Surface.Concrete, s_Wall);
            Box("WallS", new Vector3(0, h / 2f, -Half), new Vector3(Half * 2f + 4f, h, 4f), Surface.Concrete, s_Wall);
            Box("WallE", new Vector3(Half, h / 2f, 0), new Vector3(4f, h, Half * 2f), Surface.Concrete, s_Wall);
            Box("WallW", new Vector3(-Half, h / 2f, 0), new Vector3(4f, h, Half * 2f), Surface.Concrete, s_Wall);
            for (int side = 0; side < 4; side++)
            {
                Quaternion q = Quaternion.Euler(0, side * 90f, 0);
                Vector3 inward = q * Vector3.back;        // from the wall toward the centre
                Vector3 along = q * Vector3.right;
                Vector3 wallCenter = q * Vector3.forward * Half;
                // cap band
                Box("WallCap", wallCenter + Vector3.up * (h + 1f) + inward * 1f, Rot(new Vector3(Half * 2f + 6f, 2f, 6f), side), Surface.Concrete, Shade(s_Wall, 0.8f));
                for (int i = -6; i <= 6; i++)
                {
                    Vector3 p = wallCenter + along * (i * 22f) + inward * 3.2f;
                    Box("Rib", p + Vector3.up * (h / 2f), Rot(new Vector3(3f, h, 2.4f), side), Surface.Concrete, Shade(s_Wall, 0.9f));
                    Glow(p + inward * 1.25f + Vector3.up * 40f, Rot(new Vector3(0.5f, 62f, 0.12f), side), i % 2 == 0 ? AccentCyan : AccentAmber);
                }
            }
        }

        static void BuildSpire()
        {
            Color stone = Util.Hex("#EFE6D6");
            Box("SpireBase", new Vector3(0, 3f, 0), new Vector3(18f, 6f, 18f), Surface.Concrete, Shade(stone, 0.85f));
            Box("Spire1", new Vector3(0, 26f, 0), new Vector3(12f, 40f, 12f), Surface.FacadeC, stone);
            Box("Spire2", new Vector3(0, 66f, 0), new Vector3(9f, 40f, 9f), Surface.FacadeB, Util.Hex("#B7CCE0"));
            Box("Spire3", new Vector3(0, 101f, 0), new Vector3(6.5f, 30f, 6.5f), Surface.FacadeC, stone);
            Box("Crown", new Vector3(0, 122f, 0), new Vector3(4f, 12f, 4f), Surface.Concrete, Shade(stone, 0.9f));
            Frame(new Vector3(0, 46.2f, 0), 12.6f, AccentCyan);
            Frame(new Vector3(0, 86.2f, 0), 9.6f, AccentAmber);
            Frame(new Vector3(0, 116.2f, 0), 7.1f, AccentCyan);
            Glow(new Vector3(0, 129f, 0), new Vector3(2.2f, 2.2f, 2.2f), AccentAmber, 45f);

            // ring platform (spawns + title-screen spot)
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f;
                Vector3 d = Quaternion.Euler(0, a, 0) * Vector3.forward;
                Box("Ring", d * 17f + Vector3.up * 48f, new Vector3(14f, 1.4f, 6f), Surface.Concrete, Util.Hex("#6B7585"), a);
                Glow(d * 20.1f + Vector3.up * 47.25f, new Vector3(11f, 0.3f, 0.25f), AccentCyan, a);
                Box("RingRail", d * 19.9f + Vector3.up * 49.1f, new Vector3(11.5f, 0.12f, 0.12f), Surface.Plain, s_Trim, a);
            }
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f + 45f;
                Vector3 d = Quaternion.Euler(0, a, 0) * Vector3.forward;
                Box("RingStrut", d * 9f + Vector3.up * 47.6f, new Vector3(1f, 0.8f, 7f), Surface.Concrete, Util.Hex("#6B7585"), a);
            }

            // light beam from the crown: a translucent landmark visible from everywhere
            var beam = new GameObject("Beam");
            beam.transform.SetParent(s_Root, false);
            beam.transform.position = new Vector3(0, 280f, 0);
            beam.transform.localScale = new Vector3(1.2f, 300f, 1.2f);
            beam.AddComponent<MeshFilter>().sharedMesh = MaterialLib.CubeMesh;
            var br = beam.AddComponent<MeshRenderer>();
            var bm = MaterialLib.NewEffect(MaterialLib.White);
            MaterialLib.SetColor(bm, new Color(AccentCyan.r, AccentCyan.g, AccentCyan.b, 0.22f));
            br.sharedMaterial = bm;
            br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static void Frame(Vector3 center, float size, Color c)
        {
            float h = size * 0.5f;
            Glow(center + new Vector3(0, 0, h), new Vector3(size + 0.3f, 0.35f, 0.3f), c);
            Glow(center + new Vector3(0, 0, -h), new Vector3(size + 0.3f, 0.35f, 0.3f), c);
            Glow(center + new Vector3(h, 0, 0), new Vector3(0.3f, 0.35f, size + 0.3f), c);
            Glow(center + new Vector3(-h, 0, 0), new Vector3(0.3f, 0.35f, size + 0.3f), c);
        }

        // ------------------------------------------------------------------ city

        static Dictionary<Vector2Int, float> BuildCity()
        {
            var heights = new Dictionary<Vector2Int, float>();
            for (int ix = 0; ix < 10; ix++)
                for (int iz = 0; iz < 10; iz++)
                {
                    Vector3 c = new Vector3((ix - 4.5f) * Cell, 0, (iz - 4.5f) * Cell);
                    float d = new Vector2(c.x, c.z).magnitude;
                    if (d < 30f) continue; // plaza

                    Box("Sidewalk", c + Vector3.up * 0.11f, new Vector3(19f, 0.22f, 19f), Surface.Concrete, s_Sidewalk);

                    if (Chance(0.12))
                    {
                        // pocket park
                        Box("Park", c + Vector3.up * 0.3f, new Vector3(16f, 0.2f, 16f), Surface.Grass, s_Grass);
                        for (int k = 0; k < 4; k++) Tree(c + new Vector3(R(-5.5f, 5.5f), 0.4f, R(-5.5f, 5.5f)), R(0.85f, 1.25f));
                        continue;
                    }

                    float fx = R(10f, 15f), fz = R(10f, 15f);
                    float h = R(18f, 48f) + Mathf.Clamp01(1f - d / 190f) * 30f;
                    int style = s_Rng.Next(3);
                    Color[] pal = s_Palettes[style];
                    Color col = pal[s_Rng.Next(pal.Length)];
                    Color dark = Shade(col, 0.62f);
                    Color roof = Shade(col, 0.72f);
                    Color ledge = Shade(col, 0.82f);
                    Vector3 b = c + Vector3.up * 0.22f;

                    Box("Plinth", b + Vector3.up * 2f, new Vector3(fx + 1f, 4f, fz + 1f), Surface.Concrete, dark);
                    Box("Tower", b + Vector3.up * (4f + (h - 4f) * 0.5f), new Vector3(fx, h - 4f, fz), (Surface)style, col);
                    for (float y = 12f; y < h - 3f; y += 12f)
                        Box("Cornice", b + Vector3.up * y, new Vector3(fx + 0.5f, 0.4f, fz + 0.5f), Surface.Concrete, ledge);
                    Roof(b + Vector3.up * h, fx, fz, roof, dark);

                    if (Chance(0.28))
                    {
                        Color g = Chance(0.5) ? AccentCyan : AccentAmber;
                        for (int k = 0; k < 4; k++)
                        {
                            float sx = (k & 1) == 0 ? -1f : 1f, sz = (k & 2) == 0 ? -1f : 1f;
                            Glow(b + new Vector3(sx * (fx * 0.5f + 0.06f), 4f + (h - 6f) * 0.5f, sz * (fz * 0.5f + 0.06f)), new Vector3(0.22f, h - 6f, 0.22f), g);
                        }
                    }

                    float top = h;
                    if (h > 44f && Chance(0.6))
                    {
                        float h2 = R(10f, 22f);
                        float sx2 = fx * 0.62f, sz2 = fz * 0.62f;
                        Box("Setback", b + Vector3.up * (h + 0.4f + h2 * 0.5f), new Vector3(sx2, h2, sz2), (Surface)style, Shade(col, 1.05f));
                        Roof(b + Vector3.up * (h + 0.4f + h2), sx2, sz2, roof, dark);
                        top = h + 0.4f + h2;
                    }

                    if (Chance(0.35))
                    {
                        float mh = R(6f, 14f);
                        Vector3 m = b + new Vector3(R(-fx * 0.25f, fx * 0.25f), top + 1f + mh * 0.5f, R(-fz * 0.25f, fz * 0.25f));
                        Box("Mast", m, new Vector3(0.3f, mh, 0.3f), Surface.Plain, s_Trim);
                        Glow(m + Vector3.up * (mh * 0.5f + 0.25f), new Vector3(0.5f, 0.5f, 0.5f), Util.Hex("#FF5A4A"));
                    }

                    if (Chance(0.5))
                    {
                        // street tree on a sidewalk corner
                        int k = s_Rng.Next(4);
                        float sx = (k & 1) == 0 ? -1f : 1f, sz = (k & 2) == 0 ? -1f : 1f;
                        Tree(c + new Vector3(sx * 8.4f, 0.22f, sz * 8.4f), R(0.8f, 1.1f));
                    }

                    heights[new Vector2Int(ix, iz)] = h;
                }
            return heights;
        }

        static void Roof(Vector3 at, float fx, float fz, Color roof, Color trim)
        {
            Box("Roof", at + Vector3.up * 0.2f, new Vector3(fx + 0.3f, 0.4f, fz + 0.3f), Surface.Concrete, roof);
            float t = 0.4f, ph = 1.1f;
            Box("Parapet", at + new Vector3(0, 0.4f + ph * 0.5f, fz * 0.5f), new Vector3(fx + 0.3f, ph, t), Surface.Concrete, trim);
            Box("Parapet", at + new Vector3(0, 0.4f + ph * 0.5f, -fz * 0.5f), new Vector3(fx + 0.3f, ph, t), Surface.Concrete, trim);
            Box("Parapet", at + new Vector3(fx * 0.5f, 0.4f + ph * 0.5f, 0), new Vector3(t, ph, fz - 0.5f), Surface.Concrete, trim);
            Box("Parapet", at + new Vector3(-fx * 0.5f, 0.4f + ph * 0.5f, 0), new Vector3(t, ph, fz - 0.5f), Surface.Concrete, trim);

            int n = s_Rng.Next(1, 4);
            for (int i = 0; i < n; i++)
            {
                int type = s_Rng.Next(3);
                Vector3 p = at + new Vector3(R(-fx * 0.28f, fx * 0.28f), 0.4f, R(-fz * 0.28f, fz * 0.28f));
                switch (type)
                {
                    case 0: // AC units
                    {
                        float w = R(1.6f, 3f), dd = R(1.6f, 3f);
                        Box("AC", p + Vector3.up * 0.6f, new Vector3(w, 1.2f, dd), Surface.Plain, Util.Hex("#B9BEC4"));
                        Box("ACFan", p + Vector3.up * 1.25f, new Vector3(w * 0.6f, 0.1f, dd * 0.6f), Surface.Plain, Util.Hex("#4A4F57"));
                        break;
                    }
                    case 1: // water tank on legs
                    {
                        Box("TankLegs", p + Vector3.up * 0.9f, new Vector3(2.2f, 1.8f, 2.2f), Surface.Plain, Util.Hex("#4A3B33"));
                        Cylinder("Tank", p + Vector3.up * 3.1f, new Vector3(2.8f, 1.3f, 2.8f), Surface.Plain, Util.Hex("#9C6B4E"));
                        Cylinder("TankCap", p + Vector3.up * 4.5f, new Vector3(2.9f, 0.12f, 2.9f), Surface.Plain, Util.Hex("#5E4436"));
                        break;
                    }
                    default: // stair housing
                    {
                        Box("Housing", p + Vector3.up * 1.3f, new Vector3(3f, 2.6f, 3f), Surface.Concrete, Shade(roof, 1.25f));
                        Box("HousingDoor", p + new Vector3(0, 1.0f, 1.51f), new Vector3(1f, 2f, 0.05f), Surface.Plain, Util.Hex("#3C3F46"));
                        break;
                    }
                }
            }
        }

        static void Tree(Vector3 at, float scale)
        {
            Box("Trunk", at + Vector3.up * 1.3f * scale, new Vector3(0.45f, 2.6f, 0.45f) * scale, Surface.Plain, s_Bark);
            Blob("Leaves", at + Vector3.up * 3.4f * scale, Vector3.one * 3.2f * scale, s_Leaf);
            Blob("Leaves", at + new Vector3(0.6f, 4.3f, -0.4f) * scale, Vector3.one * 2.2f * scale, s_Leaf2);
        }

        static void BuildBridges(Dictionary<Vector2Int, float> heights)
        {
            foreach (var kv in heights)
            {
                Vector2Int k = kv.Key;
                TryBridge(k, new Vector2Int(k.x + 1, k.y), heights);
                TryBridge(k, new Vector2Int(k.x, k.y + 1), heights);
            }
        }

        static void TryBridge(Vector2Int a, Vector2Int b, Dictionary<Vector2Int, float> heights)
        {
            if (!heights.TryGetValue(b, out float hb)) return;
            if (!Chance(0.28)) return;
            float ha = heights[a];
            float y = Mathf.Min(ha, hb) * R(0.45f, 0.8f);
            Vector3 ca = new Vector3((a.x - 4.5f) * Cell, y, (a.y - 4.5f) * Cell);
            Vector3 cb = new Vector3((b.x - 4.5f) * Cell, y, (b.y - 4.5f) * Cell);
            Vector3 mid = (ca + cb) * 0.5f;
            bool alongX = a.y == b.y;
            float len = Cell - 8f;
            Box("Bridge", mid, alongX ? new Vector3(len, 0.7f, 3.4f) : new Vector3(3.4f, 0.7f, len), Surface.Concrete, Util.Hex("#8C8F96"));
            Box("BridgeBeam", mid + Vector3.down * 0.6f, alongX ? new Vector3(len, 0.5f, 1.2f) : new Vector3(1.2f, 0.5f, len), Surface.Plain, s_Trim);
            Vector3 side = alongX ? new Vector3(0, 0, 1.6f) : new Vector3(1.6f, 0, 0);
            Vector3 rail = alongX ? new Vector3(len, 0.1f, 0.1f) : new Vector3(0.1f, 0.1f, len);
            Box("Rail", mid + side + Vector3.up * 1.05f, rail, Surface.Plain, s_Trim);
            Box("Rail", mid - side + Vector3.up * 1.05f, rail, Surface.Plain, s_Trim);
            Glow(mid + side + Vector3.up * 0.4f, rail, AccentAmber);
            Glow(mid - side + Vector3.up * 0.4f, rail, AccentAmber);
        }

        static void BuildIslands()
        {
            for (int i = 0; i < 16; i++)
            {
                float a = i / 16f * 360f + R(-8f, 8f);
                float r = R(40f, 122f);
                Vector3 p = Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                p.y = R(36f, 74f);
                float sx = R(9f, 14f), sz = R(9f, 14f);
                Box("IslandTop", p, new Vector3(sx, 0.8f, sz), Surface.Grass, s_Grass);
                Box("IslandSoil", p + Vector3.down * 1.0f, new Vector3(sx * 0.94f, 1.2f, sz * 0.94f), Surface.Rock, s_Soil);
                Box("IslandRock", p + Vector3.down * 2.9f, new Vector3(sx * 0.7f, 2.6f, sz * 0.7f), Surface.Rock, s_Rock, R(0f, 40f));
                Box("IslandRock", p + Vector3.down * 5.2f, new Vector3(sx * 0.42f, 2.4f, sz * 0.42f), Surface.Rock, Shade(s_Rock, 0.85f), R(0f, 90f));
                Glow(p + Vector3.down * 7.2f, new Vector3(1.4f, 1.4f, 1.4f), AccentCyan, 45f);
                if (Chance(0.6)) Tree(p + new Vector3(R(-sx * 0.25f, sx * 0.25f), 0.4f, R(-sz * 0.25f, sz * 0.25f)), R(0.9f, 1.3f));
            }
        }

        static void BuildStreetProps()
        {
            // cover in the streets, away from intersection centres (where players spawn)
            for (int i = 0; i < 60; i++)
            {
                int gx = s_Rng.Next(-5, 6), gz = s_Rng.Next(-5, 6);
                float ox = (Chance(0.5) ? -1f : 1f) * R(3.5f, 7f);
                float oz = (Chance(0.5) ? -1f : 1f) * R(3.5f, 7f);
                Vector3 p = new Vector3(gx * Cell + ox, 0, gz * Cell + oz);
                if (p.magnitude < 34f) continue;
                if (Chance(0.6))
                {
                    float s = R(1.4f, 2.6f);
                    Box("Crate", p + Vector3.up * (s * 0.5f), new Vector3(s, s, s), Surface.Plain, Util.Hex("#B98A5A"), R(0f, 90f));
                }
                else
                {
                    bool alongX = Chance(0.5);
                    Box("Barrier", p + Vector3.up * 0.55f, alongX ? new Vector3(5f, 1.1f, 0.8f) : new Vector3(0.8f, 1.1f, 5f), Surface.Concrete, Util.Hex("#D7D1C6"));
                    Box("BarrierStripe", p + Vector3.up * 0.85f, alongX ? new Vector3(5.02f, 0.18f, 0.82f) : new Vector3(0.82f, 0.18f, 5.02f), Surface.Plain, Util.Hex("#E86A3A"));
                }
            }

            // street lamps on sidewalk corners
            for (int gx = -5; gx <= 4; gx++)
                for (int gz = -5; gz <= 4; gz++)
                {
                    if (((gx + gz) & 1) != 0) continue;
                    Vector3 c = new Vector3((gx + 0.5f) * Cell, 0.22f, (gz + 0.5f) * Cell);
                    if (c.magnitude < 34f) continue;
                    Vector3 p = c + new Vector3(-8.9f, 0, 8.9f);
                    Box("LampPost", p + Vector3.up * 3.2f, new Vector3(0.22f, 6.4f, 0.22f), Surface.Plain, Util.Hex("#3B3F47"));
                    Box("LampArm", p + new Vector3(0.8f, 6.3f, 0), new Vector3(1.8f, 0.16f, 0.16f), Surface.Plain, Util.Hex("#3B3F47"));
                    Glow(p + new Vector3(1.5f, 6.15f, 0), new Vector3(0.7f, 0.18f, 0.4f), Util.Hex("#FFE3A6"));
                }
        }

        /// <summary>Lane dashes along every street, merged into one mesh (no colliders).</summary>
        static void BuildPaint()
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            void Quad(Vector3 c, float sx, float sz)
            {
                int s = verts.Count;
                verts.Add(c + new Vector3(-sx, 0, -sz)); verts.Add(c + new Vector3(-sx, 0, sz));
                verts.Add(c + new Vector3(sx, 0, sz)); verts.Add(c + new Vector3(sx, 0, -sz));
                tris.Add(s); tris.Add(s + 1); tris.Add(s + 2); tris.Add(s); tris.Add(s + 2); tris.Add(s + 3);
            }
            for (int k = -4; k <= 4; k++)
            {
                float line = k * Cell;
                for (float t = -140f; t <= 140f; t += 7f)
                {
                    float near = Mathf.Abs(t - Mathf.Round(t / Cell) * Cell);
                    if (near < 6f) continue;
                    if (Mathf.Abs(line) < 34f && Mathf.Abs(t) < 34f) continue; // plaza
                    Quad(new Vector3(line, 0.02f, t), 0.12f, 1.5f);
                    Quad(new Vector3(t, 0.02f, line), 1.5f, 0.12f);
                }
            }
            var mesh = new Mesh { name = "Paint" };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject("Paint");
            go.transform.SetParent(s_Static, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = MaterialLib.World(Surface.Plain, Util.Hex("#E9E2D2"));
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>Distant towers beyond the walls (no colliders): fog turns them into an atmospheric skyline.</summary>
        static void BuildSkyline()
        {
            var rng = new System.Random(99);
            for (int i = 0; i < 90; i++)
            {
                float a = (float)rng.NextDouble() * 360f;
                float r = 300f + (float)rng.NextDouble() * 400f;
                float w = 14f + (float)rng.NextDouble() * 30f;
                float d = 14f + (float)rng.NextDouble() * 30f;
                float h = 40f + (float)rng.NextDouble() * (r > 480f ? 220f : 140f);
                Vector3 p = Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                var t = Box("Far", p + Vector3.up * (h * 0.5f - 2f), new Vector3(w, h, d), (Surface)(i % 3), s_Far, a, false);
                t.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        // ------------------------------------------------------------------ primitives

        static Vector3 Rot(Vector3 size, int quarterTurns)
            => (quarterTurns & 1) == 1 ? new Vector3(size.z, size.y, size.x) : size;

        static Transform Box(string name, Vector3 center, Vector3 size, Surface surface, Color color, float yaw = 0f, bool collider = true)
        {
            var go = new GameObject(name);
            go.layer = Layers.World;
            var t = go.transform;
            t.SetParent(s_Static, false);
            t.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<MeshFilter>().sharedMesh = MaterialLib.Box(size, MaterialLib.TileOf(surface));
            go.AddComponent<MeshRenderer>().sharedMaterial = MaterialLib.World(surface, color);
            if (collider) go.AddComponent<BoxCollider>().size = size;
            go.isStatic = true;
            return t;
        }

        static Transform Cylinder(string name, Vector3 center, Vector3 scale, Surface surface, Color color)
        {
            var go = new GameObject(name);
            go.layer = Layers.World;
            var t = go.transform;
            t.SetParent(s_Static, false);
            t.position = center;
            t.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = MaterialLib.CylinderMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = MaterialLib.World(surface, color);
            go.AddComponent<BoxCollider>().size = new Vector3(1f, 2f, 1f);
            go.isStatic = true;
            return t;
        }

        /// <summary>Round foliage blob (no collider: you can swing through leaves).</summary>
        static Transform Blob(string name, Vector3 center, Vector3 scale, Color color)
        {
            var go = new GameObject(name);
            go.layer = Layers.World;
            var t = go.transform;
            t.SetParent(s_Static, false);
            t.position = center;
            t.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = MaterialLib.SphereMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = MaterialLib.World(Surface.Grass, color);
            go.isStatic = true;
            return t;
        }

        static Transform Glow(Vector3 center, Vector3 size, Color color, float yaw = 0f)
        {
            var go = new GameObject("Glow");
            go.layer = Layers.World;
            var t = go.transform;
            t.SetParent(s_Static, false);
            t.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<MeshFilter>().sharedMesh = MaterialLib.Box(size, 1f);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = MaterialLib.Glow(color, 2.4f);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.isStatic = true;
            return t;
        }

        public static bool IsOutOfBounds(Vector3 p)
            => p.y < KillY || Mathf.Abs(p.x) > OutOfBounds || Mathf.Abs(p.z) > OutOfBounds;
    }
}
