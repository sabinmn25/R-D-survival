using UnityEngine;

namespace Skylash
{
    /// <summary>Third-person shoulder camera with speed FOV, trauma shake, directional kicks, speed lines and wind.</summary>
    [DefaultExecutionOrder(100)]
    public class CameraRig : MonoBehaviour
    {
        public static CameraRig Instance;

        public float Yaw;
        public float Pitch = 10f;

        Camera m_Cam;
        PlayerNet m_Target;
        float m_Dist = 4.6f;
        float m_Fov = 72f;
        float m_FovKick;
        float m_Trauma;
        Vector3 m_Kick, m_KickVel;
        Vector3 m_Pivot;
        bool m_HasPivot;
        AudioSource m_Wind;
        ParticleSystem m_SpeedLines;
        float m_DeathTime = -1f;
        Vector3 m_DeathPos;
        float m_Zoom;          // impact punch-in (FOV degrees)
        float m_RecoilVis;     // visual muzzle climb that springs back
        float m_RecoilVel;
        float m_RecoilYaw;
        float m_Bank;          // roll from lateral acceleration (swing feel)
        float m_Aim;           // 0..1 shoulder-aim blend
        Vector3 m_LastTargetVel;

        public Camera Cam => m_Cam;

        public static CameraRig Create()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            var rig = cam.GetComponent<CameraRig>();
            if (rig == null) rig = cam.gameObject.AddComponent<CameraRig>();
            return rig;
        }

        void Awake()
        {
            Instance = this;
            m_Cam = GetComponent<Camera>();
            m_Cam.nearClipPlane = 0.08f;
            m_Cam.farClipPlane = 1500f;
            m_Cam.fieldOfView = m_Fov;
            if (GetComponent<AudioListener>() == null) gameObject.AddComponent<AudioListener>();

            m_Wind = Sfx.CreateLoop(gameObject, Sfx.WindLoop, false);
            BuildSpeedLines();
        }

        void BuildSpeedLines()
        {
            var go = new GameObject("SpeedLines");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, 16f);
            m_SpeedLines = go.AddComponent<ParticleSystem>();
            m_SpeedLines.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = m_SpeedLines.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = 0.35f;
            main.startSpeed = -48f;
            main.startSize = 0.05f;
            main.startColor = new Color(1f, 1f, 1f, 0.35f);
            main.maxParticles = 300;
            var em = m_SpeedLines.emission;
            em.rateOverTime = 0f;
            var shape = m_SpeedLines.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 0f;
            shape.radius = 5.5f;
            shape.radiusThickness = 0.25f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.06f;
            r.lengthScale = 2f;
            r.sharedMaterial = MaterialLib.NewEffect(MaterialLib.Streak);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_SpeedLines.Play();
        }

        public void SetTarget(PlayerNet p)
        {
            m_Target = p;
            m_HasPivot = false;
        }

        public void SnapBehind(float yaw)
        {
            Yaw = yaw;
            Pitch = 12f;
            m_HasPivot = false;
        }

        public void AddShake(float amount, Vector3 dir)
        {
            m_Trauma = Mathf.Clamp01(m_Trauma + amount * 0.6f);
            if (dir.sqrMagnitude > 0.0001f) m_KickVel += dir.normalized * amount * 3.5f;
            m_FovKick = Mathf.Max(m_FovKick, amount * 4f);
        }

        public float DistanceTo(Vector3 p) => Vector3.Distance(transform.position, p);

        /// <summary>Short FOV punch-in on a confirmed hit (bigger for heavy hits / kills).</summary>
        public void ImpactZoom(float amount)
        {
            amount *= Mathf.Lerp(0.4f, 1f, GameSettings.CameraShake);
            m_Zoom = Mathf.Max(m_Zoom, Mathf.Clamp(amount, 0f, 3f) * 4.5f);
        }

        /// <summary>Gun recoil: the aim climbs (and stays partly climbed, like GTA), plus a visual kick that springs back.</summary>
        public void Recoil(float kick)
        {
            Pitch -= kick * 0.55f;
            m_RecoilYaw = Random.Range(-0.35f, 0.35f) * kick;
            Yaw += m_RecoilYaw;
            m_RecoilVel -= kick * 26f;
            m_FovKick = Mathf.Max(m_FovKick, kick * 0.9f);
            if (kick > 3f) m_Trauma = Mathf.Clamp01(m_Trauma + kick * 0.04f);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (m_Target == null || !m_Target.IsSpawned) m_Target = PlayerNet.Local;

            float speed = 0f;
            if (m_Target != null && m_Target.IsSpawned)
            {
                if (!LocalInput.Blocked && !WeaponWheel.IsOpen)
                {
                    Vector2 md = InputReader.MouseDelta * 0.085f * GameSettings.Sensitivity;
                    Yaw += md.x;
                    Pitch += GameSettings.InvertY ? md.y : -md.y;
                    Pitch = Mathf.Clamp(Pitch, -75f, 82f);
                }

                if (m_Target.Dead.Value) DeathCam(dt);
                else
                {
                    m_DeathTime = -1f;
                    speed = m_Target.Motor.Speed;
                    FollowCam(dt, speed);
                }
            }
            else
            {
                m_Target = null;
                MenuCam(dt);
            }

            // shake
            m_Trauma = Mathf.Max(0f, m_Trauma - dt * 2.2f);
            float s = m_Trauma * m_Trauma;
            float t = Time.unscaledTime * 22f;
            Vector3 shake = new Vector3(Mathf.PerlinNoise(t, 0.1f) - 0.5f, Mathf.PerlinNoise(0.2f, t) - 0.5f, 0f) * (s * 0.7f);
            float roll = (Mathf.PerlinNoise(t * 0.7f, 5f) - 0.5f) * s * 9f;

            // spring for directional kicks
            m_KickVel += (-m_Kick * 180f - m_KickVel * 18f) * dt;
            m_Kick += m_KickVel * dt;

            // recoil spring (visual only; the permanent climb already went into Pitch)
            m_RecoilVel += (-m_RecoilVis * 260f - m_RecoilVel * 22f) * dt;
            m_RecoilVis += m_RecoilVel * dt;

            transform.position += transform.rotation * shake + m_Kick * 0.12f;
            transform.rotation *= Quaternion.Euler(m_RecoilVis * 0.04f, 0f, roll + m_Bank);

            m_FovKick = Mathf.MoveTowards(m_FovKick, 0f, dt * 25f);
            m_Zoom = Mathf.MoveTowards(m_Zoom, 0f, dt * 30f);
            float fovTarget = m_Target == null ? 40f : 72f + Mathf.Clamp(speed - 10f, 0f, 45f) * 0.6f - m_Aim * 12f;
            m_Fov = Util.Damp(m_Fov, fovTarget, 4f, dt);
            m_Cam.fieldOfView = m_Fov + m_FovKick - m_Zoom;

            // speed lines + wind
            var em = m_SpeedLines.emission;
            em.rateOverTime = Mathf.Clamp((speed - 18f) * 9f, 0f, 260f);
            if (m_Wind != null) m_Wind.volume = Mathf.Clamp01((speed - 6f) / 45f) * 0.55f;
        }

        void FollowCam(float dt, float speed)
        {
            Vector3 targetPivot = m_Target.transform.position + Vector3.up * 1.65f;
            if (!m_HasPivot) { m_Pivot = targetPivot; m_HasPivot = true; }
            m_Pivot = Util.Damp(m_Pivot, targetPivot, 30f, dt);

            // aim blend: guns pull the camera onto the shoulder
            var combat = m_Target.Combat;
            bool aiming = combat != null && (combat.Aiming || combat.ChargingSwing);
            m_Aim = Mathf.MoveTowards(m_Aim, aiming ? 1f : 0f, dt * (aiming ? 7f : 3f));

            float distTarget = Mathf.Lerp(Mathf.Lerp(4.3f, 6.8f, Mathf.Clamp01(speed / 55f)), 3.1f, m_Aim * 0.75f);
            m_Dist = Util.Damp(m_Dist, distTarget, 3f, dt);

            // bank into lateral acceleration (rope swings, wall runs, hard turns)
            Vector3 vel = m_Target.Motor.Velocity;
            Vector3 acc = dt > 0.0001f ? (vel - m_LastTargetVel) / dt : Vector3.zero;
            m_LastTargetVel = vel;
            Vector3 right = Quaternion.Euler(0f, Yaw, 0f) * Vector3.right;
            float lateral = Vector3.Dot(acc, right);
            float bankTarget = m_Target.Motor.Grounded ? 0f : Mathf.Clamp(-lateral * 0.16f, -10f, 10f);
            bankTarget *= GameSettings.CameraShake;
            m_Bank = Util.Damp(m_Bank, bankTarget, 3.5f, dt);

            Quaternion rot = Quaternion.Euler(Pitch, Yaw, 0f);
            Vector3 offset = rot * new Vector3(Mathf.Lerp(0.6f, 0.75f, m_Aim), Mathf.Lerp(0.15f, 0.05f, m_Aim), -m_Dist);
            Vector3 desired = m_Pivot + offset;
            Vector3 dir = desired - m_Pivot;
            float len = dir.magnitude;
            if (Physics.SphereCast(m_Pivot, 0.3f, dir / len, out RaycastHit hit, len, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                desired = m_Pivot + dir / len * Mathf.Max(0.4f, hit.distance - 0.05f);

            transform.SetPositionAndRotation(desired, rot);
        }

        void DeathCam(float dt)
        {
            if (m_DeathTime < 0f)
            {
                m_DeathTime = Time.time;
                m_DeathPos = m_Target.transform.position + Vector3.up;
            }
            float k = Mathf.Clamp01((Time.time - m_DeathTime) / 2.5f);
            Yaw += dt * 12f;
            Quaternion rot = Quaternion.Euler(Mathf.Lerp(Pitch, 35f, k), Yaw, 0f);
            float dist = Mathf.Lerp(5f, 12f, k);
            Vector3 pos = m_DeathPos - rot * Vector3.forward * dist;
            if (Physics.SphereCast(m_DeathPos, 0.3f, (pos - m_DeathPos).normalized, out RaycastHit hit, dist, Layers.WorldMask, QueryTriggerInteraction.Ignore))
                pos = m_DeathPos + (pos - m_DeathPos).normalized * Mathf.Max(0.5f, hit.distance - 0.1f);
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(m_DeathPos - pos));
        }

        void MenuCam(float dt)
        {
            // title screen: framed on the showcase character on the spire ring, with a slow breathing drift
            float t = Time.time;
            Vector3 look = ArenaBuilder.ShowcasePoint + Vector3.up * 1.05f;
            Vector3 pos = ArenaBuilder.ShowcaseCamera + new Vector3(Mathf.Sin(t * 0.23f) * 0.25f, Mathf.Sin(t * 0.31f) * 0.08f, 0f);
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
            m_Fov = 40f;
        }
    }
}
