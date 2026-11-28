using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// Golden-hour sky: a vertex-colored dome drawn before everything else (no custom shader needed), plus a sun
    /// disc. Its horizon matches the fog color so distant buildings melt into the haze.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class SkyDome : MonoBehaviour
    {
        public static readonly Color Zenith = new Color(0.25f, 0.42f, 0.74f);
        public static readonly Color UpperSky = new Color(0.52f, 0.66f, 0.86f);
        public static readonly Color Horizon = new Color(1.0f, 0.8f, 0.62f);
        public static readonly Color Below = new Color(0.62f, 0.56f, 0.56f);
        public static readonly Color SunGlow = new Color(1.0f, 0.62f, 0.3f);
        public static readonly Color FogColor = new Color(0.9f, 0.78f, 0.7f);

        /// <summary>Direction the sunlight travels (Unity space).</summary>
        public static Vector3 SunDirection = Quaternion.Euler(30f, -138f, 0f) * Vector3.forward;

        Transform m_Sun;
        Camera m_Cam;

        public static SkyDome Create(Transform parent)
        {
            var go = new GameObject("SkyDome");
            go.transform.SetParent(parent, false);
            return go.AddComponent<SkyDome>();
        }

        /// <summary>Sky color for a view direction (also used for the camera clear color).</summary>
        public static Color Evaluate(Vector3 dir)
        {
            dir.Normalize();
            float h = dir.y;
            Color c;
            if (h >= 0f)
            {
                float t = Mathf.Pow(h, 0.45f);
                c = t < 0.35f ? Color.Lerp(Horizon, UpperSky, t / 0.35f) : Color.Lerp(UpperSky, Zenith, (t - 0.35f) / 0.65f);
            }
            else c = Color.Lerp(Horizon, Below, Mathf.Clamp01(-h * 5f));
            float s = Mathf.Max(0f, Vector3.Dot(dir, -SunDirection));
            c += SunGlow * (Mathf.Pow(s, 5f) * 0.38f + Mathf.Pow(s, 48f) * 0.55f);
            // warmer horizon toward the sun
            c = Color.Lerp(c, new Color(1f, 0.7f, 0.5f), Mathf.Pow(s, 3f) * Mathf.Clamp01(1f - Mathf.Abs(h) * 4f) * 0.35f);
            c.a = 1f;
            return c;
        }

        void Awake()
        {
            MaterialLib.Init();
            const int lon = 96, lat = 48;
            float radius = 1200f;
            var verts = new Vector3[(lon + 1) * (lat + 1)];
            var cols = new Color[verts.Length];
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            for (int y = 0; y <= lat; y++)
            {
                float v = y / (float)lat;
                float phi = Mathf.Lerp(-Mathf.PI * 0.5f, Mathf.PI * 0.5f, v);
                for (int x = 0; x <= lon; x++)
                {
                    float theta = x / (float)lon * Mathf.PI * 2f;
                    Vector3 d = new Vector3(Mathf.Cos(phi) * Mathf.Cos(theta), Mathf.Sin(phi), Mathf.Cos(phi) * Mathf.Sin(theta));
                    int i = y * (lon + 1) + x;
                    verts[i] = d * radius;
                    Color c = Evaluate(d);
                    cols[i] = linear ? c.linear : c; // vertex colors are not gamma-corrected by the sprite shader
                }
            }
            var tris = new int[lon * lat * 6];
            int k = 0;
            for (int y = 0; y < lat; y++)
                for (int x = 0; x < lon; x++)
                {
                    int a = y * (lon + 1) + x, b = a + 1, c = a + lon + 1, d = c + 1;
                    tris[k++] = a; tris[k++] = c; tris[k++] = b;
                    tris[k++] = b; tris[k++] = c; tris[k++] = d;
                }
            var mesh = new Mesh { name = "SkyDome" };
            mesh.vertices = verts;
            mesh.colors = cols;
            mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * radius * 2f);

            var mat = MaterialLib.NewEffect(MaterialLib.White);
            mat.renderQueue = 1000; // before opaque geometry, which then draws over it
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            // sun disc + halo
            m_Sun = new GameObject("Sun").transform;
            m_Sun.SetParent(transform, false);
            m_Sun.localPosition = -SunDirection.normalized * 1100f;
            var sr = m_Sun.gameObject.AddComponent<MeshRenderer>();
            m_Sun.gameObject.AddComponent<MeshFilter>().sharedMesh = MaterialLib.QuadMesh;
            var sm = MaterialLib.NewEffect(MaterialLib.SoftCircle);
            MaterialLib.SetColor(sm, new Color(1f, 0.93f, 0.8f, 1f));
            sm.renderQueue = 1001;
            sr.sharedMaterial = sm;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Sun.localScale = Vector3.one * 110f;
        }

        void LateUpdate()
        {
            if (m_Cam == null) m_Cam = Camera.main;
            if (m_Cam == null) return;
            transform.position = m_Cam.transform.position;
            if (m_Sun != null) m_Sun.rotation = Quaternion.LookRotation(m_Sun.position - m_Cam.transform.position);
        }
    }
}
