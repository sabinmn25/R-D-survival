using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Skylash
{
    /// <summary>Surface types for the world. Each has its own grayscale texture and UV tile size and is tinted per use.</summary>
    public enum Surface { FacadeA, FacadeB, FacadeC, Concrete, Asphalt, Grass, Rock, Plain }

    /// <summary>
    /// Materials, procedural textures and shared meshes. Base materials live in Resources/ (created by the editor
    /// setup) so their shaders are always included in player builds; if they are missing we fall back to Shader.Find.
    /// World materials are cached per (surface, color) so identical blocks share a material and can be static-batched.
    /// </summary>
    public static class MaterialLib
    {
        public static Material Lit;          // opaque lit (Standard / URP Lit)
        public static Material LitGlow;      // opaque lit with emission
        public static Material Effect;       // alpha-blended, vertex colored (particles, trails, ropes, sky dome)
        public static Material Additive;     // additive particles (falls back to Effect)

        public static Texture2D SoftCircle, Ring, White, Streak, Star;

        public static Mesh CubeMesh, SphereMesh, CapsuleMesh, CylinderMesh, QuadMesh;

        static bool s_Ready;
        static readonly int s_Color = Shader.PropertyToID("_Color");
        static readonly int s_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int s_Emission = Shader.PropertyToID("_EmissionColor");
        static MaterialPropertyBlock s_Mpb;
        static readonly Texture2D[] s_SurfaceTex = new Texture2D[8];
        static readonly Dictionary<long, Material> s_Cache = new Dictionary<long, Material>();

        public static void Init()
        {
            if (s_Ready) return;
            s_Ready = true;
            bool urp = GraphicsSettings.currentRenderPipeline != null;
            s_Mpb = new MaterialPropertyBlock();

            CacheMeshes();
            MakeTextures();

            Material baseLit = Resources.Load<Material>("SkylashLit");
            Material baseGlow = Resources.Load<Material>("SkylashGlow"); // has _EMISSION on, so builds keep that shader variant
            Material baseFx = Resources.Load<Material>("SkylashEffect");
            Material baseAdd = Resources.Load<Material>("SkylashAdditive");

            if (baseLit == null)
            {
                Shader s = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
                if (s == null) s = Shader.Find("Diffuse");
                baseLit = new Material(s);
            }
            if (baseFx == null) baseFx = new Material(Shader.Find("Sprites/Default"));

            Lit = new Material(baseLit) { name = "SK_Lit", enableInstancing = true };
            SetGloss(Lit, 0.2f);

            LitGlow = new Material(baseGlow != null ? baseGlow : baseLit) { name = "SK_Glow" };
            LitGlow.EnableKeyword("_EMISSION");
            LitGlow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            LitGlow.SetColor(s_Emission, Color.white * 1.5f);

            Effect = new Material(baseFx) { name = "SK_Effect" };
            Effect.mainTexture = SoftCircle;

            Additive = baseAdd != null ? new Material(baseAdd) { name = "SK_Additive" } : new Material(Effect) { name = "SK_AdditiveFallback" };
            Additive.mainTexture = SoftCircle;
        }

        static void SetMainTex(Material m, Texture t)
        {
            m.mainTexture = t;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t);
        }

        public static void SetGloss(Material m, float g)
        {
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", g);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", g);
        }

        /// <summary>UV tile (meters per texture repeat) for each surface.</summary>
        public static float TileOf(Surface s)
        {
            switch (s)
            {
                case Surface.FacadeA:
                case Surface.FacadeB:
                case Surface.FacadeC: return 6f;
                case Surface.Asphalt: return 8f;
                case Surface.Grass: return 6f;
                case Surface.Rock: return 5f;
                default: return 4f;
            }
        }

        static float GlossOf(Surface s)
        {
            switch (s)
            {
                case Surface.FacadeB: return 0.55f;
                case Surface.FacadeA:
                case Surface.FacadeC: return 0.18f;
                case Surface.Asphalt: return 0.08f;
                case Surface.Grass: return 0.02f;
                case Surface.Rock: return 0.05f;
                default: return 0.12f;
            }
        }

        /// <summary>Shared world material for a surface + tint (cached).</summary>
        public static Material World(Surface s, Color c)
        {
            Init();
            long key = ((long)s << 40) ^ ((long)Mathf.RoundToInt(c.r * 255f) << 16) ^ ((long)Mathf.RoundToInt(c.g * 255f) << 8) ^ Mathf.RoundToInt(c.b * 255f);
            if (s_Cache.TryGetValue(key, out var m)) return m;
            m = new Material(Lit) { name = "SK_" + s, enableInstancing = true };
            if (s != Surface.Plain) SetMainTex(m, s_SurfaceTex[(int)s]);
            SetColor(m, c);
            SetGloss(m, GlossOf(s));
            s_Cache[key] = m;
            return m;
        }

        /// <summary>Shared emissive material for a color (cached).</summary>
        public static Material Glow(Color c, float intensity = 2.2f)
        {
            Init();
            long key = (99L << 40) ^ ((long)Mathf.RoundToInt(c.r * 255f) << 16) ^ ((long)Mathf.RoundToInt(c.g * 255f) << 8) ^ Mathf.RoundToInt(c.b * 255f) ^ ((long)Mathf.RoundToInt(intensity * 10f) << 24);
            if (s_Cache.TryGetValue(key, out var m)) return m;
            m = NewGlow(c, intensity);
            s_Cache[key] = m;
            return m;
        }

        /// <summary>A new opaque lit material with a given color (used for character parts).</summary>
        public static Material NewLit(Color c, float gloss = 0.35f)
        {
            Init();
            var m = new Material(Lit);
            SetColor(m, c);
            SetGloss(m, gloss);
            return m;
        }

        public static Material NewGlow(Color c, float intensity = 2f)
        {
            Init();
            var m = new Material(LitGlow);
            SetColor(m, c);
            m.SetColor(s_Emission, c * intensity);
            return m;
        }

        public static Material NewEffect(Texture tex)
        {
            Init();
            var m = new Material(Effect);
            m.mainTexture = tex;
            return m;
        }

        public static Material NewAdditive(Texture tex)
        {
            Init();
            var m = new Material(Additive);
            m.mainTexture = tex;
            return m;
        }

        static readonly int s_TintColor = Shader.PropertyToID("_TintColor");

        public static void SetColor(Material m, Color c)
        {
            if (m.HasProperty(s_Color)) m.SetColor(s_Color, c);
            if (m.HasProperty(s_BaseColor)) m.SetColor(s_BaseColor, c);
            if (m.HasProperty(s_TintColor)) m.SetColor(s_TintColor, new Color(c.r * 0.5f, c.g * 0.5f, c.b * 0.5f, c.a * 0.5f)); // legacy additive doubles
        }

        public static void TintWithEmission(Renderer r, Color c, Color emission)
        {
            r.GetPropertyBlock(s_Mpb);
            s_Mpb.SetColor(s_Color, c);
            s_Mpb.SetColor(s_BaseColor, c);
            s_Mpb.SetColor(s_Emission, emission);
            r.SetPropertyBlock(s_Mpb);
        }

        // ---------------------------------------------------------------- meshes

        static void CacheMeshes()
        {
            CubeMesh = GrabPrimitiveMesh(PrimitiveType.Cube);
            SphereMesh = GrabPrimitiveMesh(PrimitiveType.Sphere);
            CapsuleMesh = GrabPrimitiveMesh(PrimitiveType.Capsule);
            CylinderMesh = GrabPrimitiveMesh(PrimitiveType.Cylinder);
            QuadMesh = GrabPrimitiveMesh(PrimitiveType.Quad);
        }

        static Mesh GrabPrimitiveMesh(PrimitiveType type)
        {
            var go = GameObject.CreatePrimitive(type);
            var mesh = go.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(go);
            return mesh;
        }

        static readonly Dictionary<Vector4, Mesh> s_BoxCache = new Dictionary<Vector4, Mesh>();

        /// <summary>Box mesh whose UVs are in world meters / tile, so one tiled material fits every size.</summary>
        public static Mesh Box(Vector3 size, float tile = 4f)
        {
            var key = new Vector4(Mathf.Round(size.x * 20f), Mathf.Round(size.y * 20f), Mathf.Round(size.z * 20f), tile);
            if (s_BoxCache.TryGetValue(key, out var cached)) return cached;

            Vector3 h = size * 0.5f;
            var verts = new List<Vector3>(24);
            var norms = new List<Vector3>(24);
            var uvs = new List<Vector2>(24);
            var tris = new List<int>(36);

            void Face(Vector3 n, Vector3 u, Vector3 v, float uLen, float vLen)
            {
                int start = verts.Count;
                Vector3 c = Vector3.Scale(n, h);
                Vector3 du = u * (uLen * 0.5f);
                Vector3 dv = v * (vLen * 0.5f);
                verts.Add(c - du - dv); verts.Add(c + du - dv); verts.Add(c + du + dv); verts.Add(c - du + dv);
                for (int i = 0; i < 4; i++) norms.Add(n);
                uvs.Add(new Vector2(0, 0));
                uvs.Add(new Vector2(uLen / tile, 0));
                uvs.Add(new Vector2(uLen / tile, vLen / tile));
                uvs.Add(new Vector2(0, vLen / tile));
                tris.Add(start); tris.Add(start + 2); tris.Add(start + 1);
                tris.Add(start); tris.Add(start + 3); tris.Add(start + 2);
            }

            Face(Vector3.forward, Vector3.left, Vector3.up, size.x, size.y);
            Face(Vector3.back, Vector3.right, Vector3.up, size.x, size.y);
            Face(Vector3.right, Vector3.forward, Vector3.up, size.z, size.y);
            Face(Vector3.left, Vector3.back, Vector3.up, size.z, size.y);
            Face(Vector3.up, Vector3.right, Vector3.forward, size.x, size.z);
            Face(Vector3.down, Vector3.right, Vector3.back, size.x, size.z);

            var mesh = new Mesh { name = "Box" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            s_BoxCache[key] = mesh;
            return mesh;
        }

        // ---------------------------------------------------------------- textures

        static void MakeTextures()
        {
            White = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var px = new Color[16];
            for (int i = 0; i < px.Length; i++) px[i] = Color.white;
            White.SetPixels(px);
            White.Apply();

            SoftCircle = RadialTexture(64, r => Mathf.Pow(Mathf.Clamp01(1f - r), 1.6f));
            Ring = RadialTexture(128, r =>
            {
                float d = Mathf.Abs(r - 0.82f);
                return Mathf.Clamp01(1f - d / 0.12f) * (r < 1f ? 1f : 0f);
            });

            Streak = new Texture2D(16, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 16; x++)
                {
                    float fx = 1f - Mathf.Abs((x + 0.5f) / 16f * 2f - 1f);
                    float fy = Mathf.Sin((y + 0.5f) / 64f * Mathf.PI);
                    Streak.SetPixel(x, y, new Color(1, 1, 1, fx * fx * fy));
                }
            Streak.Apply();

            // four-point impact star
            Star = new Texture2D(128, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                {
                    float dx = Mathf.Abs((x + 0.5f) / 64f - 1f), dy = Mathf.Abs((y + 0.5f) / 64f - 1f);
                    float a = Mathf.Max(Mathf.Clamp01(1f - dy * 14f) * (1f - dx), Mathf.Clamp01(1f - dx * 14f) * (1f - dy));
                    a = Mathf.Max(a, Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) * 2.2f), 2f));
                    Star.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            Star.Apply();

            s_SurfaceTex[(int)Surface.FacadeA] = FacadePunched();
            s_SurfaceTex[(int)Surface.FacadeB] = FacadeGlass();
            s_SurfaceTex[(int)Surface.FacadeC] = FacadeRibbon();
            s_SurfaceTex[(int)Surface.Concrete] = NoiseTex(64, 3, 0.86f, 0.1f, true);
            s_SurfaceTex[(int)Surface.Asphalt] = NoiseTex(128, 5, 0.8f, 0.18f, false);
            s_SurfaceTex[(int)Surface.Grass] = NoiseTex(64, 13, 0.78f, 0.22f, false);
            s_SurfaceTex[(int)Surface.Rock] = RockTex();
        }

        static Texture2D RadialTexture(int size, System.Func<float, float> alpha)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    t.SetPixel(x, y, new Color(1, 1, 1, alpha(r)));
                }
            t.Apply();
            return t;
        }

        static Texture2D NewTex(int size)
            => new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };

        static void Put(Texture2D t, int x, int y, float v) => t.SetPixel(x, y, new Color(v, v, v, 1f));

        /// <summary>Punched windows: 128 px = 6 m, two 3 m floors, two bays, sills and floor bands.</summary>
        static Texture2D FacadePunched()
        {
            const int S = 128;
            var t = NewTex(S);
            var rng = new System.Random(101);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int lx = x % 64, ly = y % 64;
                    float v = 0.9f + (float)rng.NextDouble() * 0.05f;
                    if (ly < 5) v = 0.74f;                                   // floor band
                    bool win = lx >= 13 && lx < 51 && ly >= 17 && ly < 53;
                    bool frame = lx >= 11 && lx < 53 && ly >= 15 && ly < 55;
                    if (frame && !win) v = 0.97f;
                    if (win)
                    {
                        float g = (ly - 17) / 36f;
                        v = 0.2f + g * 0.16f;                                // sky reflection gradient
                        if (lx >= 31 && lx < 33) v = 0.78f;                  // mullion
                        if (lx - 13 + (52 - ly) < 10) v += 0.12f;            // glint corner
                    }
                    if (ly >= 12 && ly < 15 && lx >= 9 && lx < 55) v = 1f;   // sill
                    Put(t, x, y, v);
                }
            t.Apply(true);
            return t;
        }

        /// <summary>Glass curtain wall: reflective panes, mullions, opaque spandrels at each floor.</summary>
        static Texture2D FacadeGlass()
        {
            const int S = 128;
            var t = NewTex(S);
            var rng = new System.Random(202);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int lx = x % 32, ly = y % 64;
                    float pane = (float)((x / 32 * 7 + y / 64 * 3) % 5) * 0.025f; // per-pane variation
                    float v = 0.36f + (ly / 64f) * 0.22f + pane + (float)rng.NextDouble() * 0.015f;
                    if (ly < 12) v = 0.24f;                                  // spandrel
                    if (ly == 12 || ly == 11) v = 0.85f;
                    if (lx < 2) v = 0.82f;                                   // mullion
                    Put(t, x, y, v);
                }
            t.Apply(true);
            return t;
        }

        /// <summary>Ribbon windows: continuous horizontal glazing bands.</summary>
        static Texture2D FacadeRibbon()
        {
            const int S = 128;
            var t = NewTex(S);
            var rng = new System.Random(303);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int ly = y % 64;
                    float v = 0.9f + (float)rng.NextDouble() * 0.05f;
                    if (ly >= 26 && ly < 56)
                    {
                        v = 0.22f + (ly - 26) / 30f * 0.18f;
                        if (x % 21 < 2) v = 0.7f;
                    }
                    if (ly >= 22 && ly < 26) v = 0.98f;
                    if (ly < 4) v = 0.78f;
                    Put(t, x, y, v);
                }
            t.Apply(true);
            return t;
        }

        static Texture2D NoiseTex(int size, int seed, float baseV, float amp, bool panels)
        {
            var t = NewTex(size);
            var rng = new System.Random(seed);
            // value noise: coarse grid blended with fine grain
            int g = 8;
            var coarse = new float[g * g];
            for (int i = 0; i < coarse.Length; i++) coarse[i] = (float)rng.NextDouble();
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float fx = x / (float)size * g, fy = y / (float)size * g;
                    int x0 = (int)fx, y0 = (int)fy;
                    float tx = fx - x0, ty = fy - y0;
                    float a = coarse[(y0 % g) * g + (x0 % g)], b = coarse[(y0 % g) * g + ((x0 + 1) % g)];
                    float c = coarse[((y0 + 1) % g) * g + (x0 % g)], d = coarse[((y0 + 1) % g) * g + ((x0 + 1) % g)];
                    float n = Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
                    float v = baseV + (n - 0.5f) * amp + ((float)rng.NextDouble() - 0.5f) * amp * 0.5f;
                    if (panels && (x % 32 == 0 || y % 32 == 0)) v *= 0.82f;
                    Put(t, x, y, Mathf.Clamp01(v));
                }
            t.Apply(true);
            return t;
        }

        static Texture2D RockTex()
        {
            const int S = 64;
            var t = NewTex(S);
            var rng = new System.Random(17);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float strata = 0.82f + 0.12f * Mathf.Sin(y * 0.55f + Mathf.Sin(x * 0.2f) * 1.5f);
                    float v = strata + ((float)rng.NextDouble() - 0.5f) * 0.12f;
                    if ((y + x / 9) % 13 == 0) v *= 0.7f;
                    Put(t, x, y, Mathf.Clamp01(v));
                }
            t.Apply(true);
            return t;
        }

        // ---------------------------------------------------------------- helpers to build visuals

        /// <summary>Creates a child with a mesh and material and no collider.</summary>
        public static Transform Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 localPos, Vector3 localScale, Vector3 localEuler = default)
        {
            var go = new GameObject(name);
            go.layer = parent != null ? parent.gameObject.layer : 0;
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localRotation = Quaternion.Euler(localEuler);
            t.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            return t;
        }

        public static Transform Pivot(Transform parent, string name, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.layer = parent != null ? parent.gameObject.layer : 0;
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }
    }
}
