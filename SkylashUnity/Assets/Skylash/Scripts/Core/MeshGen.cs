using System.Collections.Generic;
using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// Procedural meshes (no imported assets): tapered limbs, lofted bodies, rounded boxes, blades, cones and
    /// extruded building footprints. All meshes are cached by their parameters.
    /// </summary>
    public static class MeshGen
    {
        static readonly Dictionary<string, Mesh> s_Cache = new Dictionary<string, Mesh>();

        static Mesh Cached(string key, System.Func<Mesh> make)
        {
            if (s_Cache.TryGetValue(key, out var m) && m != null) return m;
            m = make();
            m.name = key;
            s_Cache[key] = m;
            return m;
        }

        static string K(params float[] v)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var f in v) sb.Append(f.ToString("0.###")).Append(',');
            return sb.ToString();
        }

        /// <summary>
        /// Smooth tube along -Y from 0 to -length, radius r0 at the top and r1 at the bottom, with rounded ends.
        /// The pivot (0,0,0) is the top joint.
        /// </summary>
        public static Mesh Limb(float length, float r0, float r1, int segs = 14)
        {
            return Cached("limb" + K(length, r0, r1, segs), () =>
            {
                // profile: (y, radius) from the top pole to the bottom pole
                var prof = new List<Vector2>();
                const int capRings = 5;
                for (int i = 0; i <= capRings; i++)
                {
                    float a = Mathf.PI * 0.5f * (1f - i / (float)capRings);
                    prof.Add(new Vector2(Mathf.Sin(a) * r0, Mathf.Cos(a) * r0));
                }
                const int body = 4;
                for (int i = 1; i < body; i++)
                {
                    float t = i / (float)body;
                    prof.Add(new Vector2(-length * t, Mathf.Lerp(r0, r1, t)));
                }
                for (int i = 0; i <= capRings; i++)
                {
                    float a = Mathf.PI * 0.5f * (i / (float)capRings);
                    prof.Add(new Vector2(-length - Mathf.Sin(a) * r1, Mathf.Cos(a) * r1));
                }
                return Lathe(prof, segs);
            });
        }

        /// <summary>Cone along -Y (tip at -length) — lance tips, spikes.</summary>
        public static Mesh Cone(float length, float r, int segs = 16)
        {
            return Cached("cone" + K(length, r, segs), () =>
            {
                var prof = new List<Vector2> { new Vector2(0f, 0f), new Vector2(0f, r), new Vector2(-length, 0.002f) };
                return Lathe(prof, segs);
            });
        }

        /// <summary>Surface of revolution around Y. Profile points are (y, radius).</summary>
        public static Mesh Lathe(List<Vector2> prof, int segs)
        {
            int rings = prof.Count;
            var verts = new Vector3[rings * (segs + 1)];
            var norms = new Vector3[verts.Length];
            var uvs = new Vector2[verts.Length];
            for (int i = 0; i < rings; i++)
            {
                Vector2 prev = prof[Mathf.Max(0, i - 1)], next = prof[Mathf.Min(rings - 1, i + 1)];
                Vector2 tangent = (next - prev).normalized; // (dy, dr)
                for (int s = 0; s <= segs; s++)
                {
                    float a = s / (float)segs * Mathf.PI * 2f;
                    float c = Mathf.Cos(a), sn = Mathf.Sin(a);
                    int k = i * (segs + 1) + s;
                    verts[k] = new Vector3(c * prof[i].y, prof[i].x, sn * prof[i].y);
                    // normal: perpendicular to the profile tangent, pointing outward
                    Vector2 n2 = new Vector2(tangent.y, -tangent.x); // (ny, nr)
                    if (n2.y < 0f) n2 = -n2;
                    norms[k] = new Vector3(c * n2.y, n2.x, sn * n2.y).normalized;
                    uvs[k] = new Vector2(s / (float)segs, i / (float)(rings - 1));
                }
            }
            var tris = new List<int>(rings * segs * 6);
            for (int i = 0; i < rings - 1; i++)
                for (int s = 0; s < segs; s++)
                {
                    int a = i * (segs + 1) + s, b = a + 1, c = a + segs + 1, d = c + 1;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(b); tris.Add(d); tris.Add(c);
                }
            var mesh = new Mesh();
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Lofted body along +Y through elliptical rings (heights, x radii, z radii, z offsets), closed at both ends.
        /// Used for torsos, hips and helmets.
        /// </summary>
        public static Mesh Loft(float[] h, float[] rx, float[] rz, float[] zOff, int segs = 18)
        {
            var key = "loft" + K(h) + K(rx) + K(rz) + K(zOff) + segs;
            return Cached(key, () =>
            {
                int rings = h.Length + 2; // + poles
                var verts = new List<Vector3>();
                var uvs = new List<Vector2>();
                // bottom pole
                for (int s = 0; s <= segs; s++) { verts.Add(new Vector3(0f, h[0] - 0.002f, zOff[0])); uvs.Add(new Vector2(s / (float)segs, 0f)); }
                for (int i = 0; i < h.Length; i++)
                    for (int s = 0; s <= segs; s++)
                    {
                        float a = s / (float)segs * Mathf.PI * 2f;
                        verts.Add(new Vector3(Mathf.Sin(a) * rx[i], h[i], Mathf.Cos(a) * rz[i] + zOff[i]));
                        uvs.Add(new Vector2(s / (float)segs, (i + 1) / (float)(rings - 1)));
                    }
                int last = h.Length - 1;
                for (int s = 0; s <= segs; s++) { verts.Add(new Vector3(0f, h[last] + 0.002f, zOff[last])); uvs.Add(new Vector2(s / (float)segs, 1f)); }

                var tris = new List<int>();
                for (int i = 0; i < rings - 1; i++)
                    for (int s = 0; s < segs; s++)
                    {
                        int a = i * (segs + 1) + s, b = a + 1, c = a + segs + 1, d = c + 1;
                        tris.Add(a); tris.Add(b); tris.Add(c);
                        tris.Add(b); tris.Add(d); tris.Add(c);
                    }
                var mesh = new Mesh();
                mesh.SetVertices(verts);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                // weld the seam normals
                var n = mesh.normals;
                for (int i = 0; i < rings; i++)
                {
                    int a = i * (segs + 1), b = a + segs;
                    Vector3 avg = (n[a] + n[b]).normalized;
                    n[a] = avg; n[b] = avg;
                }
                // poles point straight down / up
                for (int s = 0; s <= segs; s++) { n[s] = Vector3.down; n[(rings - 1) * (segs + 1) + s] = Vector3.up; }
                mesh.normals = n;
                mesh.RecalculateBounds();
                return mesh;
            });
        }

        /// <summary>Box with rounded edges (radius r), smooth normals.</summary>
        public static Mesh RoundedBox(Vector3 size, float r, int sub = 4)
        {
            return Cached("rbox" + K(size.x, size.y, size.z, r, sub), () =>
            {
                Vector3 h = size * 0.5f;
                r = Mathf.Min(r, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.99f);
                Vector3 inner = h - Vector3.one * r;
                var verts = new List<Vector3>();
                var norms = new List<Vector3>();
                var tris = new List<int>();
                void Face(Vector3 n, Vector3 u, Vector3 v)
                {
                    int start = verts.Count;
                    int g = sub + 1;
                    for (int j = 0; j <= g; j++)
                        for (int i = 0; i <= g; i++)
                        {
                            float fu = i / (float)g * 2f - 1f, fv = j / (float)g * 2f - 1f;
                            Vector3 p = Vector3.Scale(n, h) + Vector3.Scale(u, h) * fu + Vector3.Scale(v, h) * fv;
                            Vector3 c = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                            Vector3 d = p - c;
                            Vector3 nn = d.sqrMagnitude > 1e-8f ? d.normalized : n;
                            verts.Add(c + nn * r);
                            norms.Add(nn);
                        }
                    for (int j = 0; j < g; j++)
                        for (int i = 0; i < g; i++)
                        {
                            int a = start + j * (g + 1) + i, b = a + 1, c2 = a + g + 1, d2 = c2 + 1;
                            tris.Add(a); tris.Add(d2); tris.Add(b);
                            tris.Add(a); tris.Add(c2); tris.Add(d2);
                        }
                }
                // same face frames as MaterialLib.Box (clockwise front faces in Unity)
                Face(Vector3.forward, Vector3.left, Vector3.up);
                Face(Vector3.back, Vector3.right, Vector3.up);
                Face(Vector3.right, Vector3.forward, Vector3.up);
                Face(Vector3.left, Vector3.back, Vector3.up);
                Face(Vector3.up, Vector3.right, Vector3.forward);
                Face(Vector3.down, Vector3.right, Vector3.back);
                var mesh = new Mesh();
                mesh.SetVertices(verts);
                mesh.SetNormals(norms);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateBounds();
                return mesh;
            });
        }

        /// <summary>Blade along -Y: diamond cross-section, widest near the guard, tapering to a point.</summary>
        public static Mesh Blade(float length, float width, float thick)
        {
            return Cached("blade" + K(length, width, thick), () =>
            {
                // cross-section points: edge(+x), spine(+z), edge(-x), spine(-z)
                float[] ts = { 0f, 0.15f, 0.75f, 1f };
                float[] ws = { 0.85f, 1f, 0.8f, 0f };
                var verts = new List<Vector3>();
                var tris = new List<int>();
                for (int i = 0; i < ts.Length; i++)
                {
                    float y = -length * ts[i];
                    float w = width * 0.5f * ws[i], t = thick * 0.5f * (i == ts.Length - 1 ? 0f : 1f);
                    float bias = width * 0.15f * ws[i]; // single-edged look: spine pushed back
                    verts.Add(new Vector3(w, y, 0f));
                    verts.Add(new Vector3(-bias, y, t));
                    verts.Add(new Vector3(-w * 0.6f, y, 0f));
                    verts.Add(new Vector3(-bias, y, -t));
                }
                for (int i = 0; i < ts.Length - 1; i++)
                    for (int s = 0; s < 4; s++)
                    {
                        int a = i * 4 + s, b = i * 4 + (s + 1) % 4, c = a + 4, d = b + 4;
                        tris.Add(a); tris.Add(b); tris.Add(c);
                        tris.Add(b); tris.Add(d); tris.Add(c);
                    }
                // flat-shade by un-sharing vertices
                var fv = new List<Vector3>();
                var ft = new List<int>();
                for (int i = 0; i < tris.Count; i++) { fv.Add(verts[tris[i]]); ft.Add(i); }
                var mesh = new Mesh();
                mesh.SetVertices(fv);
                mesh.SetTriangles(ft, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            });
        }

        /// <summary>Rectangle footprint with chamfered corners (8-gon), counter-clockwise from above.</summary>
        public static Vector2[] ChamferRect(float w, float d, float c)
        {
            float x = w * 0.5f, z = d * 0.5f;
            c = Mathf.Min(c, Mathf.Min(x, z) * 0.9f);
            return new[]
            {
                new Vector2(x - c, -z), new Vector2(x, -z + c), new Vector2(x, z - c), new Vector2(x - c, z),
                new Vector2(-x + c, z), new Vector2(-x, z - c), new Vector2(-x, -z + c), new Vector2(-x + c, -z),
            };
        }

        /// <summary>
        /// Extruded convex footprint from y=0 to y=height. Wall UVs are in meters / tile (u along the perimeter),
        /// so facade textures keep their scale on every building. Caps use x/z.
        /// </summary>
        public static Mesh Prism(Vector2[] poly, float height, float tile)
        {
            var key = "prism" + K(height, tile) + poly.Length;
            foreach (var p in poly) key += K(p.x, p.y);
            return Cached(key, () =>
            {
                var verts = new List<Vector3>();
                var norms = new List<Vector3>();
                var uvs = new List<Vector2>();
                var tris = new List<int>();
                int n = poly.Length;
                float u = 0f;
                for (int i = 0; i < n; i++)
                {
                    Vector2 a = poly[i], b = poly[(i + 1) % n];
                    float len = Vector2.Distance(a, b);
                    Vector2 e = (b - a).normalized;
                    Vector3 nn = new Vector3(e.y, 0f, -e.x); // outward for counter-clockwise polygons
                    int s = verts.Count;
                    verts.Add(new Vector3(a.x, 0f, a.y)); verts.Add(new Vector3(b.x, 0f, b.y));
                    verts.Add(new Vector3(b.x, height, b.y)); verts.Add(new Vector3(a.x, height, a.y));
                    for (int k = 0; k < 4; k++) norms.Add(nn);
                    uvs.Add(new Vector2(u / tile, 0f)); uvs.Add(new Vector2((u + len) / tile, 0f));
                    uvs.Add(new Vector2((u + len) / tile, height / tile)); uvs.Add(new Vector2(u / tile, height / tile));
                    u += len;
                    tris.Add(s); tris.Add(s + 2); tris.Add(s + 1);
                    tris.Add(s); tris.Add(s + 3); tris.Add(s + 2);
                }
                // top cap (fan)
                int top = verts.Count;
                for (int i = 0; i < n; i++) { verts.Add(new Vector3(poly[i].x, height, poly[i].y)); norms.Add(Vector3.up); uvs.Add(poly[i] / tile); }
                for (int i = 1; i < n - 1; i++) { tris.Add(top); tris.Add(top + i + 1); tris.Add(top + i); }
                // bottom cap
                int bot = verts.Count;
                for (int i = 0; i < n; i++) { verts.Add(new Vector3(poly[i].x, 0f, poly[i].y)); norms.Add(Vector3.down); uvs.Add(poly[i] / tile); }
                for (int i = 1; i < n - 1; i++) { tris.Add(bot); tris.Add(bot + i); tris.Add(bot + i + 1); }

                var mesh = new Mesh();
                mesh.SetVertices(verts);
                mesh.SetNormals(norms);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                return mesh;
            });
        }

        /// <summary>Flat ring sector in the XZ plane (forward = +Z), for swing arcs. UV.x = along the arc, UV.y = inner→outer.</summary>
        public static Mesh Arc(float spanDeg, float inner, float outer, int segs = 24)
        {
            return Cached("arc" + K(spanDeg, inner, outer, segs), () =>
            {
                var verts = new List<Vector3>();
                var uvs = new List<Vector2>();
                var tris = new List<int>();
                for (int i = 0; i <= segs; i++)
                {
                    float t = i / (float)segs;
                    float a = Mathf.Deg2Rad * (-spanDeg * 0.5f + spanDeg * t);
                    // taper both ends of the crescent
                    float taper = Mathf.Sin(t * Mathf.PI);
                    float ri = Mathf.Lerp(outer, inner, 0.25f + 0.75f * taper);
                    verts.Add(new Vector3(Mathf.Sin(a) * ri, 0f, Mathf.Cos(a) * ri));
                    verts.Add(new Vector3(Mathf.Sin(a) * outer, 0f, Mathf.Cos(a) * outer));
                    uvs.Add(new Vector2(t, 0f));
                    uvs.Add(new Vector2(t, 1f));
                }
                for (int i = 0; i < segs; i++)
                {
                    int a = i * 2;
                    tris.Add(a); tris.Add(a + 1); tris.Add(a + 2);
                    tris.Add(a + 1); tris.Add(a + 3); tris.Add(a + 2);
                }
                var mesh = new Mesh();
                mesh.SetVertices(verts);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            });
        }
    }
}
