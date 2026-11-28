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
            var rig = CameraRig.Create();
            var cam = rig.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; // the SkyDome replaces the skybox
            cam.backgroundColor = SkyDome.Horizon;
            SkyDome.Create(transform);
            MenuShowcase.Create(transform);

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
            // golden hour: low warm sun, long soft shadows, cool sky fill
            sun.transform.rotation = Quaternion.LookRotation(SkyDome.SunDirection);
            sun.color = new Color(1f, 0.84f, 0.66f);
            sun.intensity = 1.45f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.82f;
            sun.shadowBias = 0.04f;
            sun.shadowNormalBias = 0.3f;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.58f, 0.65f, 0.8f);
            RenderSettings.ambientEquatorColor = new Color(0.7f, 0.6f, 0.55f);
            RenderSettings.ambientGroundColor = new Color(0.4f, 0.34f, 0.32f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = SkyDome.FogColor;
            RenderSettings.fogStartDistance = 60f;
            RenderSettings.fogEndDistance = 700f;
            RenderSettings.sun = sun;

            QualitySettings.shadowDistance = 220f;
            QualitySettings.shadowCascades = 4;
            QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
        }
    }
}
