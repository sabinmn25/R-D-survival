using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Skylash
{
    /// <summary>
    /// Materials, procedural textures and shared meshes. Base materials live in Resources/ (created by the
    /// editor setup) so their shaders are always included in player builds; if they are missing we fall back to Shader.Find.
    /// </summary>
    public static class MaterialLib
    {
        public static Material Lit;          // opaque lit (Standard / URP Lit)
        public static Material LitGlow;      // opaque lit with emission
        public static Material Effect;       // alpha-blended, vertex colored (particles, trails, ropes)
        public static Material Building;
        public static Material Ground;

        public static Texture2D SoftCircle, Ring, White, Streak;

        public static Mesh CubeMesh, SphereMesh, CapsuleMesh, CylinderMesh, QuadMesh;

        static bool s_Ready;
        static bool s_Urp;
        static readonly int s_Color = Shader.PropertyToID("_Color");
        static readonly int s_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int s_Emission = Shader.PropertyToID("_EmissionColor");
        static MaterialPropertyBlock s_Mpb;

        public static void Init()
        {
            if (s_Ready) return;
            s_Ready = true;
            s_Urp = GraphicsSettings.currentRenderPipeline != null;
            s_Mpb = new MaterialPropertyBlock();

            CacheMeshes();
            MakeTextures();

            Material baseLit = Resources.Load<Material>("SkylashLit");
            Material baseGlow = Resources.Load<Material>("SkylashGlow"); // has _EMISSION on, so builds keep that shader variant
            Material baseFx = Resources.Load<Material>("SkylashEffect");

            if (baseLit == null)
            {
                Shader s = Shader.Find(s_Urp ? "Universal Render Pipeline/Lit" : "Standard");
                if (s == null) s = Shader.Find("Diffuse");
                baseLit = new Material(s);
            }
            if (baseFx == null)
            {
                Shader s = Shader.Find("Sprites/Default");
                baseFx = new Material(s);
            }

            Lit = new Material(baseLit) { name = "SK_Lit", enableInstancing = true };
            SetGloss(Lit, 0.25f);

            LitGlow = new Material(baseGlow != null ? baseGlow : baseLit) { name = "SK_Glow" };
            LitGlow.EnableKeyword("_EMISSION");
            LitGlow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            LitGlow.SetColor(s_Emission, Color.white * 1.5f);

            Effect = new Material(baseFx) { name = "SK_Effect" };
            Effect.mainTexture = SoftCircle;

            Building = new Material(baseLit) { name = "SK_Building", enableInstancing = true };
            SetMainTex(Building, MakeBuildingTexture());
            SetGloss(Building, 0.15f);

            Ground = new Material(baseLit) { name = "SK_Ground", enableInstancing = true };
            SetMainTex(Ground, MakeGroundTexture());
            SetGloss(Ground, 0.05f);
        }

        static void SetMainTex(Material m, Texture t)
        {
            m.mainTexture = t;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t);
        }

        static void SetGloss(Material m, float g)
        {
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", g);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", g);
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

        public static void SetColor(Material m, Color c)
        {
            if (m.HasProperty(s_Color)) m.SetColor(s_Color, c);
            if (m.HasProperty(s_BaseColor)) m.SetColor(s_BaseColor, c);
        }

        /// <summary>Tint one renderer without creating a material (keeps batching of the shared material).</summary>
        public static void Tint(Renderer r, Color c)
        {
            r.GetPropertyBlock(s_Mpb);
            s_Mpb.SetColor(s_Color, c);
            s_Mpb.SetColor(s_BaseColor, c);
            r.SetPropertyBlock(s_Mpb);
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

        static readonly Dictionary<Vector3Int, Mesh> s_BoxCache = new Dictionary<Vector3Int, Mesh>();

        /// <summary>Box mesh whose UVs are in world meters / tile, so one tiled material fits every size.</summary>
        public static Mesh Box(Vector3 size, float tile = 4f)
        {
            var key = new Vector3Int(Mathf.RoundToInt(size.x * 10f), Mathf.RoundToInt(size.y * 10f), Mathf.RoundToInt(size.z * 10f));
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

        /// <summary>Grayscale facade: panels with window rows, tinted per building through the material color.</summary>
        static Texture2D MakeBuildingTexture()
        {
            const int S = 128;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 4 };
            var rng = new System.Random(7);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float v = 0.92f + (float)rng.NextDouble() * 0.05f;
                    int lx = x % 64, ly = y % 64;
                    // panel seams
                    if (lx < 2 || ly < 2) v *= 0.78f;
                    // window
                    if (lx > 14 && lx < 50 && ly > 20 && ly < 52)
                    {
                        v = 0.42f;
                        if (lx > 30 && lx < 33) v = 0.6f;     // mullion
                        if (ly > 48) v = 0.75f;               // sill highlight
                    }
                    t.SetPixel(x, y, new Color(v, v, v, 1f));
                }
            t.Apply(true);
            return t;
        }

        static Texture2D MakeGroundTexture()
        {
            const int S = 128;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
            var rng = new System.Random(11);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float v = 0.86f + (float)rng.NextDouble() * 0.08f;
                    if (x < 3 || y < 3) v = 0.62f;
                    else if (x % 64 < 1 || y % 64 < 1) v *= 0.9f;
                    t.SetPixel(x, y, new Color(v, v, v, 1f));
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
