using UnityEngine;
using UnityEngine.Rendering;

namespace Skylash
{
    /// <summary>
    /// Scene bootstrap: builds the arena, lighting, camera, audio, effects and UI from code.
    /// The editor setup (Skylash menu) places this component in the generated scene.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class SkylashGame : MonoBehaviour
    {
        void Awake()
        {
            Application.runInBackground = true; // keep simulating/networking when the window is not focused
            Application.targetFrameRate = 144;
            QualitySettings.vSyncCount = 0;
            GameSettings.Load();
            Layers.Configure();
            MaterialLib.Init();

            Sfx.Create(transform);
            FX.Create(transform);
            ArenaBuilder.Build();
            SetupLighting();
            CameraRig.Create();

            if (GetComponent<HUD>() == null) gameObject.AddComponent<HUD>();
            if (GetComponent<MenuUI>() == null) gameObject.AddComponent<MenuUI>();
        }

        static void SetupLighting()
        {
            Light sun = null;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null)
            {
                var go = new GameObject("Sun");
                sun = go.AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            sun.color = new Color(1f, 0.94f, 0.84f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.8f;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.66f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.52f, 0.5f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.28f, 0.26f, 0.24f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.66f, 0.76f, 0.88f);
            RenderSettings.fogStartDistance = 120f;
            RenderSettings.fogEndDistance = 520f;
            RenderSettings.sun = sun;

            var sky = RenderSettings.skybox;
            if (sky != null)
            {
                if (sky.HasProperty("_SkyTint")) sky = new Material(sky);
                if (sky.HasProperty("_SkyTint")) sky.SetColor("_SkyTint", new Color(0.45f, 0.55f, 0.75f));
                if (sky.HasProperty("_AtmosphereThickness")) sky.SetFloat("_AtmosphereThickness", 0.85f);
                if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", 1.25f);
                RenderSettings.skybox = sky;
            }

            QualitySettings.shadowDistance = 160f;
        }
    }
}
