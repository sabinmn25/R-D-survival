using System;
using UnityEngine;

namespace Skylash
{
    public enum SfxId
    {
        HitLight, HitHeavy, Slash, SwingHeavy, Punch, HookFire, HookHit, WebFire,
        Dash, Jump, Land, Slam, Kill, Death, Tick, Hurt, Click, Spin, Charge, Splat,
        Clang, Pulse, Rocket, Explosion, Rail, Reload,
        ShotPistol, ShotRifle, ShotShotgun, ShotWave, ShotBlaster, Whiz, Takedown,
    }

    /// <summary>
    /// All sounds are synthesized at startup (no audio assets needed), then played from a small pool of sources.
    /// </summary>
    public class Sfx : MonoBehaviour
    {
        public static Sfx Instance;

        const int Rate = 44100;
        AudioClip[] m_Clips;
        AudioSource[] m_Pool;
        int m_Next;

        public static AudioClip GasLoop, JetLoop, WindLoop;

        public static void Create(Transform parent)
        {
            if (Instance != null) return;
            var go = new GameObject("Sfx");
            go.transform.SetParent(parent, false);
            Instance = go.AddComponent<Sfx>();
        }

        void Awake()
        {
            Instance = this;
            int n = Enum.GetValues(typeof(SfxId)).Length;
            m_Clips = new AudioClip[n];
            Build();

            m_Pool = new AudioSource[28];
            for (int i = 0; i < m_Pool.Length; i++)
            {
                var child = new GameObject("src" + i);
                child.transform.SetParent(transform, false);
                var s = child.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.rolloffMode = AudioRolloffMode.Linear;
                s.minDistance = 4f;
                s.maxDistance = 110f;
                s.dopplerLevel = 0f;
                m_Pool[i] = s;
            }
        }

        /// <summary>Play at a world position (3D). Pass is2D for UI or local-player sounds.</summary>
        public static void Play(SfxId id, Vector3 pos, float volume = 1f, float pitch = 1f, bool is2D = false)
        {
            if (Instance == null) return;
            Instance.PlayInternal(id, pos, volume, pitch, is2D);
        }

        public static void Play2D(SfxId id, float volume = 1f, float pitch = 1f) => Play(id, Vector3.zero, volume, pitch, true);

        public static SfxId GunSound(WeaponId w)
        {
            switch (w)
            {
                case WeaponId.Pistol: return SfxId.ShotPistol;
                case WeaponId.Rifle: return SfxId.ShotRifle;
                case WeaponId.Shotgun: return SfxId.ShotShotgun;
                case WeaponId.Railgun: return SfxId.Rail;
                case WeaponId.Rocket: return SfxId.Rocket;
                case WeaponId.WaveCannon: return SfxId.ShotWave;
                case WeaponId.GravityBlaster: return SfxId.ShotBlaster;
                default: return SfxId.Slash;
            }
        }

        void PlayInternal(SfxId id, Vector3 pos, float volume, float pitch, bool is2D)
        {
            var clip = m_Clips[(int)id];
            if (clip == null) return;
            var s = m_Pool[m_Next];
            m_Next = (m_Next + 1) % m_Pool.Length;
            s.transform.position = pos;
            s.spatialBlend = is2D ? 0f : 1f;
            s.pitch = pitch * UnityEngine.Random.Range(0.94f, 1.06f);
            s.volume = volume;
            s.clip = clip;
            s.Play();
        }

        // ------------------------------------------------------------------ synthesis

        static System.Random s_Rng = new System.Random(1234);
        static float Noise() => (float)(s_Rng.NextDouble() * 2.0 - 1.0);

        AudioClip Make(string name, float seconds, Func<float, float> f, float gain = 1f, bool loop = false)
        {
            int len = Mathf.Max(1, Mathf.RoundToInt(seconds * Rate));
            var data = new float[len];
            float peak = 0.0001f;
            for (int i = 0; i < len; i++)
            {
                float v = f(i / (float)Rate);
                data[i] = v;
                peak = Mathf.Max(peak, Mathf.Abs(v));
            }
            float norm = gain / peak;
            for (int i = 0; i < len; i++) data[i] *= norm;

            if (loop)
            {
                // crossfade the ends for a seamless loop
                int fade = Mathf.Min(len / 4, 4000);
                for (int i = 0; i < fade; i++)
                {
                    float a = i / (float)fade;
                    data[i] = data[i] * a + data[len - fade + i] * (1f - a);
                }
                Array.Resize(ref data, len - fade);
                len = data.Length;
            }
            else
            {
                // tiny fade-out to avoid clicks
                int tail = Mathf.Min(256, len);
                for (int i = 0; i < tail; i++) data[len - 1 - i] *= i / (float)tail;
            }

            var clip = AudioClip.Create(name, len, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Stateful one-pole filters used inside the synth lambdas.</summary>
        class Lp
        {
            float m_Y;
            public float Run(float x, float cutoff)
            {
                float a = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / Rate);
                m_Y += a * (x - m_Y);
                return m_Y;
            }
        }

        class Hp
        {
            readonly Lp m_Lp = new Lp();
            public float Run(float x, float cutoff) => x - m_Lp.Run(x, cutoff);
        }

        static float Env(float t, float attack, float decay)
            => t < attack ? t / attack : Mathf.Exp(-(t - attack) / decay);

        static float Sweep(ref float phase, float freq)
        {
            phase += freq / Rate;
            return Mathf.Sin(phase * 2f * Mathf.PI);
        }

        void Set(SfxId id, AudioClip clip) => m_Clips[(int)id] = clip;

        void Build()
        {
            // Impact: low sine thump with falling pitch + filtered noise crack + click
            {
                float ph = 0; var lp = new Lp();
                Set(SfxId.HitLight, Make("hit_light", 0.16f, t =>
                {
                    float thump = Sweep(ref ph, Mathf.Lerp(180f, 55f, t / 0.12f)) * Env(t, 0.002f, 0.05f);
                    float crack = lp.Run(Noise(), 4200f) * Env(t, 0.0005f, 0.018f);
                    float click = t < 0.002f ? 1f : 0f;
                    return (float)Math.Tanh((thump * 1.2f + crack * 0.9f + click * 0.5f) * 1.8f);
                }, 0.9f));
            }
            {
                float ph = 0; var lp = new Lp(); var lp2 = new Lp();
                Set(SfxId.HitHeavy, Make("hit_heavy", 0.42f, t =>
                {
                    float thump = Sweep(ref ph, Mathf.Lerp(140f, 32f, Mathf.Clamp01(t / 0.3f))) * Env(t, 0.002f, 0.12f);
                    float crack = lp.Run(Noise(), 3000f) * Env(t, 0.0005f, 0.04f);
                    float body = lp2.Run(Noise(), 500f) * Env(t, 0.004f, 0.12f);
                    return (float)Math.Tanh((thump * 1.6f + crack + body * 1.5f) * 2.6f);
                }, 1f));
            }
            {
                var lp = new Lp(); var hp = new Hp();
                Set(SfxId.Slash, Make("slash", 0.2f, t =>
                {
                    float cut = Mathf.Lerp(1200f, 6500f, t / 0.2f);
                    float n = hp.Run(lp.Run(Noise(), cut), cut * 0.35f);
                    return n * Env(t, 0.03f, 0.05f);
                }, 0.6f));
            }
            {
                var lp = new Lp();
                Set(SfxId.SwingHeavy, Make("swing_heavy", 0.34f, t =>
                {
                    float cut = Mathf.Lerp(300f, 1500f, Mathf.Sin(t / 0.34f * Mathf.PI));
                    return lp.Run(Noise(), cut) * Mathf.Sin(t / 0.34f * Mathf.PI);
                }, 0.7f));
            }
            {
                var lp = new Lp(); var hp = new Hp();
                Set(SfxId.Punch, Make("punch_whoosh", 0.12f, t =>
                {
                    float n = hp.Run(lp.Run(Noise(), 3500f), 700f);
                    return n * Env(t, 0.02f, 0.03f);
                }, 0.5f));
            }
            {
                float ph = 0; var hp = new Hp();
                Set(SfxId.HookFire, Make("hook_fire", 0.2f, t =>
                {
                    float saw = (ph = (ph + Mathf.Lerp(1900f, 500f, t / 0.2f) / Rate) % 1f) * 2f - 1f;
                    float zip = hp.Run(Noise(), 2500f);
                    return (saw * 0.3f * Env(t, 0.001f, 0.04f)) + zip * Env(t, 0.005f, 0.07f);
                }, 0.55f));
            }
            {
                float p1 = 0, p2 = 0, p3 = 0;
                Set(SfxId.HookHit, Make("hook_hit", 0.35f, t =>
                {
                    float m = Sweep(ref p1, 820f) * 0.5f + Sweep(ref p2, 1290f) * 0.35f + Sweep(ref p3, 2110f) * 0.25f;
                    return m * Env(t, 0.001f, 0.07f) + (t < 0.003f ? Noise() : 0f);
                }, 0.5f));
            }
            {
                var lp = new Lp(); var hp = new Hp();
                Set(SfxId.WebFire, Make("web_fire", 0.14f, t =>
                {
                    float cut = Mathf.Lerp(1500f, 7000f, t / 0.14f);
                    return hp.Run(lp.Run(Noise(), cut), 900f) * Env(t, 0.004f, 0.04f);
                }, 0.55f));
            }
            {
                var lp = new Lp();
                Set(SfxId.Dash, Make("dash", 0.3f, t =>
                {
                    float cut = Mathf.Lerp(4000f, 600f, t / 0.3f);
                    return lp.Run(Noise(), cut) * Env(t, 0.01f, 0.09f);
                }, 0.65f));
            }
            {
                var lp = new Lp();
                Set(SfxId.Jump, Make("jump", 0.1f, t => lp.Run(Noise(), 1800f) * Env(t, 0.004f, 0.03f), 0.35f));
            }
            {
                float ph = 0; var lp = new Lp();
                Set(SfxId.Land, Make("land", 0.14f, t =>
                    Sweep(ref ph, Mathf.Lerp(120f, 50f, t / 0.14f)) * Env(t, 0.002f, 0.04f) + lp.Run(Noise(), 900f) * Env(t, 0.001f, 0.03f), 0.5f));
            }
            {
                float ph = 0; var lp = new Lp(); var lp2 = new Lp();
                Set(SfxId.Slam, Make("slam", 1.1f, t =>
                {
                    float boom = Sweep(ref ph, Mathf.Lerp(75f, 24f, Mathf.Clamp01(t / 0.6f))) * Env(t, 0.003f, 0.25f);
                    float rumble = lp.Run(Noise(), 260f) * Env(t, 0.01f, 0.35f);
                    float crack = lp2.Run(Noise(), 5000f) * Env(t, 0.0005f, 0.03f);
                    return (float)Math.Tanh((boom * 1.5f + rumble * 2.5f + crack) * 2.2f);
                }, 1f));
            }
            {
                float p1 = 0, p2 = 0, p3 = 0;
                Set(SfxId.Kill, Make("kill", 0.7f, t =>
                {
                    float a = Sweep(ref p1, 880f) * Env(t, 0.002f, 0.25f);
                    float b = t > 0.07f ? Sweep(ref p2, 1318.5f) * Env(t - 0.07f, 0.002f, 0.3f) : 0f;
                    float c = t > 0.14f ? Sweep(ref p3, 1760f) * Env(t - 0.14f, 0.002f, 0.3f) * 0.6f : 0f;
                    return a + b + c;
                }, 0.55f));
            }
            {
                var lp = new Lp(); float ph = 0;
                Set(SfxId.Death, Make("death", 0.6f, t =>
                {
                    float n = lp.Run(Noise(), Mathf.Lerp(3000f, 200f, t / 0.6f)) * Env(t, 0.002f, 0.18f);
                    float tone = Sweep(ref ph, Mathf.Lerp(400f, 60f, t / 0.6f)) * Env(t, 0.002f, 0.15f);
                    return (float)Math.Tanh((n * 2f + tone) * 2f);
                }, 0.8f));
            }
            {
                float ph = 0;
                Set(SfxId.Tick, Make("tick", 0.05f, t => Sweep(ref ph, 2600f) * Env(t, 0.0005f, 0.012f), 0.35f));
            }
            {
                float ph = 0; var lp = new Lp();
                Set(SfxId.Hurt, Make("hurt", 0.25f, t =>
                    (float)Math.Tanh((Sweep(ref ph, Mathf.Lerp(90f, 40f, t / 0.25f)) * Env(t, 0.002f, 0.08f) + lp.Run(Noise(), 700f) * Env(t, 0.001f, 0.05f)) * 3f), 0.8f));
            }
            {
                float ph = 0;
                Set(SfxId.Click, Make("click", 0.04f, t => Sweep(ref ph, 1400f) * Env(t, 0.0005f, 0.01f), 0.3f));
            }
            {
                var lp = new Lp();
                Set(SfxId.Spin, Make("spin", 0.5f, t =>
                {
                    float wob = 0.5f + 0.5f * Mathf.Sin(t * 2f * Mathf.PI * 14f);
                    return lp.Run(Noise(), 2500f + 2500f * wob) * Mathf.Sin(t / 0.5f * Mathf.PI) * (0.4f + 0.6f * wob);
                }, 0.6f));
            }
            {
                float ph = 0;
                Set(SfxId.Charge, Make("charge", 0.5f, t =>
                    Sweep(ref ph, Mathf.Lerp(200f, 900f, t / 0.5f)) * 0.5f * (1f - Mathf.Exp(-t * 30f)) * Mathf.Exp(-Mathf.Max(0, t - 0.4f) * 30f), 0.3f));
            }
            {
                var lp = new Lp(); float ph = 0;
                Set(SfxId.Splat, Make("splat", 0.3f, t =>
                    (float)Math.Tanh((lp.Run(Noise(), 1200f) * Env(t, 0.001f, 0.06f) * 2f + Sweep(ref ph, 70f) * Env(t, 0.002f, 0.08f)) * 2.5f), 0.9f));
            }

            // ---- metal / skills
            {
                float p1 = 0, p2 = 0, p3 = 0, p4 = 0; var hp = new Hp();
                Set(SfxId.Clang, Make("clang", 0.8f, t =>
                {
                    float m = Sweep(ref p1, 1430f) * 0.5f + Sweep(ref p2, 2270f) * 0.4f + Sweep(ref p3, 3310f) * 0.3f + Sweep(ref p4, 587f) * 0.4f;
                    return m * Env(t, 0.0008f, 0.18f) + hp.Run(Noise(), 3000f) * Env(t, 0.0005f, 0.015f) * 1.5f;
                }, 0.75f));
            }
            {
                float ph = 0; var lp = new Lp();
                Set(SfxId.Pulse, Make("pulse", 0.7f, t =>
                {
                    float boom = Sweep(ref ph, Mathf.Lerp(220f, 40f, Mathf.Clamp01(t / 0.4f))) * Env(t, 0.003f, 0.18f);
                    float air = lp.Run(Noise(), Mathf.Lerp(5000f, 400f, Mathf.Clamp01(t / 0.5f))) * Env(t, 0.01f, 0.15f);
                    return (float)Math.Tanh((boom * 1.4f + air * 1.4f) * 2f);
                }, 0.9f));
            }
            {
                float ph = 0; var lp = new Lp(); var lp2 = new Lp();
                Set(SfxId.Takedown, Make("takedown", 0.5f, t =>
                {
                    float thump = Sweep(ref ph, Mathf.Lerp(110f, 30f, Mathf.Clamp01(t / 0.25f))) * Env(t, 0.002f, 0.1f);
                    float crunch = lp.Run(Noise(), 2200f) * Env(t, 0.001f, 0.05f) * (Mathf.Abs(Noise()) > 0.6f ? 1.6f : 0.6f);
                    float tail = lp2.Run(Noise(), 300f) * Env(t, 0.01f, 0.15f);
                    return (float)Math.Tanh((thump * 2f + crunch + tail * 2f) * 2.4f);
                }, 1f));
            }

            // ---- guns: crack (noise burst) + body (pitched thump) + tail (filtered decay)
            {
                float ph = 0; var lp = new Lp(); var hp = new Hp();
                Set(SfxId.ShotPistol, Make("shot_pistol", 0.22f, t =>
                {
                    float crack = hp.Run(Noise(), 1500f) * Env(t, 0.0003f, 0.012f);
                    float body = Sweep(ref ph, Mathf.Lerp(300f, 90f, t / 0.06f)) * Env(t, 0.001f, 0.03f);
                    float tail = lp.Run(Noise(), 1400f) * Env(t, 0.002f, 0.05f);
                    return (float)Math.Tanh((crack * 1.4f + body * 0.9f + tail) * 2.4f);
                }, 0.7f));
            }
            {
                float ph = 0; var lp = new Lp(); var hp = new Hp(); var lp2 = new Lp();
                Set(SfxId.ShotRifle, Make("shot_rifle", 0.32f, t =>
                {
                    float crack = hp.Run(Noise(), 1100f) * Env(t, 0.0003f, 0.016f);
                    float body = Sweep(ref ph, Mathf.Lerp(190f, 60f, t / 0.08f)) * Env(t, 0.001f, 0.045f);
                    float tail = lp.Run(Noise(), 900f) * Env(t, 0.003f, 0.08f);
                    float mech = lp2.Run(Noise(), 4000f) * (t > 0.05f && t < 0.065f ? 0.6f : 0f);
                    return (float)Math.Tanh((crack * 1.5f + body * 1.3f + tail * 1.3f + mech) * 2.6f);
                }, 0.8f));
            }
            {
                float ph = 0; var lp = new Lp(); var hp = new Hp(); var lp2 = new Lp();
                Set(SfxId.ShotShotgun, Make("shot_shotgun", 0.75f, t =>
                {
                    float crack = hp.Run(Noise(), 700f) * Env(t, 0.0004f, 0.03f);
                    float body = Sweep(ref ph, Mathf.Lerp(120f, 38f, Mathf.Clamp01(t / 0.15f))) * Env(t, 0.001f, 0.09f);
                    float tail = lp.Run(Noise(), 600f) * Env(t, 0.004f, 0.16f);
                    // pump: two clicks after the blast
                    float pump = (t > 0.45f && t < 0.47f) || (t > 0.56f && t < 0.58f) ? lp2.Run(Noise(), 3000f) * 0.7f : 0f;
                    return (float)Math.Tanh((crack * 1.8f + body * 2f + tail * 1.8f) * 3f) + pump;
                }, 1f));
            }
            {
                float p1 = 0, p2 = 0; var lp = new Lp(); var hp = new Hp();
                Set(SfxId.Rail, Make("rail", 1.1f, t =>
                {
                    float zap = hp.Run(Noise(), 2500f) * Env(t, 0.0004f, 0.04f);
                    float ring = (Sweep(ref p1, Mathf.Lerp(2400f, 700f, Mathf.Clamp01(t / 0.6f))) + 0.5f * Sweep(ref p2, Mathf.Lerp(3600f, 1100f, Mathf.Clamp01(t / 0.6f)))) * Env(t, 0.001f, 0.25f);
                    float boom = lp.Run(Noise(), 250f) * Env(t, 0.002f, 0.3f);
                    return (float)Math.Tanh((zap * 1.5f + ring * 0.5f + boom * 3f) * 2f);
                }, 0.9f));
            }
            {
                float ph = 0; var lp = new Lp(); var hp = new Hp();
                Set(SfxId.Rocket, Make("rocket", 0.9f, t =>
                {
                    float pop = Sweep(ref ph, Mathf.Lerp(160f, 60f, Mathf.Clamp01(t / 0.1f))) * Env(t, 0.001f, 0.05f);
                    float hiss = hp.Run(lp.Run(Noise(), 3500f), 600f) * Env(t, 0.02f, 0.35f);
                    return (float)Math.Tanh((pop * 1.5f + hiss * 1.6f) * 2f);
                }, 0.8f));
            }
            {
                float ph = 0; var lp = new Lp(); var lp2 = new Lp(); var hp = new Hp();
                Set(SfxId.Explosion, Make("explosion", 1.8f, t =>
                {
                    float boom = Sweep(ref ph, Mathf.Lerp(70f, 22f, Mathf.Clamp01(t / 0.8f))) * Env(t, 0.003f, 0.35f);
                    float rumble = lp.Run(Noise(), 180f) * Env(t, 0.01f, 0.6f);
                    float crack = hp.Run(lp2.Run(Noise(), 6000f), 800f) * Env(t, 0.0005f, 0.06f);
                    float debris = t > 0.25f && Mathf.Abs(Noise()) > 0.996f ? Noise() * Env(t - 0.25f, 0.001f, 0.5f) : 0f;
                    return (float)Math.Tanh((boom * 1.8f + rumble * 3.2f + crack * 1.2f + debris * 0.6f) * 2.4f);
                }, 1f));
            }
            {
                float ph = 0; var lp = new Lp();
                Set(SfxId.ShotWave, Make("shot_wave", 0.8f, t =>
                {
                    float wob = Sweep(ref ph, Mathf.Lerp(90f, 260f, Mathf.Clamp01(t / 0.3f)) + 30f * Mathf.Sin(t * 90f)) * Env(t, 0.004f, 0.22f);
                    float air = lp.Run(Noise(), 1500f) * Env(t, 0.01f, 0.2f);
                    return (float)Math.Tanh((wob * 1.5f + air) * 2.2f);
                }, 0.85f));
            }
            {
                float p1 = 0, p2 = 0; var lp = new Lp();
                Set(SfxId.ShotBlaster, Make("shot_blaster", 1f, t =>
                {
                    float suck = t < 0.12f ? Sweep(ref p1, Mathf.Lerp(200f, 1200f, t / 0.12f)) * (t / 0.12f) * 0.5f : 0f;
                    float pop = t >= 0.12f ? Sweep(ref p2, Mathf.Lerp(90f, 30f, Mathf.Clamp01((t - 0.12f) / 0.4f))) * Env(t - 0.12f, 0.002f, 0.2f) : 0f;
                    float whoosh = t >= 0.12f ? lp.Run(Noise(), Mathf.Lerp(6000f, 300f, Mathf.Clamp01((t - 0.12f) / 0.5f))) * Env(t - 0.12f, 0.003f, 0.25f) : 0f;
                    return (float)Math.Tanh((suck + pop * 2f + whoosh * 2f) * 2.2f);
                }, 0.95f));
            }
            {
                var lp = new Lp(); var hp = new Hp();
                Set(SfxId.Whiz, Make("whiz", 0.18f, t =>
                {
                    float cut = Mathf.Lerp(3000f, 9000f, Mathf.Sin(t / 0.18f * Mathf.PI));
                    return hp.Run(lp.Run(Noise(), cut), 1500f) * Mathf.Sin(t / 0.18f * Mathf.PI);
                }, 0.4f));
            }
            {
                float ph = 0; var lp = new Lp();
                Set(SfxId.Reload, Make("reload", 0.55f, t =>
                {
                    float c1 = t < 0.02f ? lp.Run(Noise(), 2500f) : 0f;
                    float c2 = t > 0.3f && t < 0.33f ? lp.Run(Noise(), 3500f) * 1.2f : 0f;
                    float tink = t > 0.3f ? Sweep(ref ph, 2100f) * Env(t - 0.3f, 0.001f, 0.03f) * 0.4f : 0f;
                    return c1 + c2 + tink;
                }, 0.4f));
            }

            // Loops
            {
                var hp = new Hp(); var lp = new Lp();
                GasLoop = Make("gas_loop", 1.2f, t => hp.Run(lp.Run(Noise(), 7000f), 1800f), 0.6f, true);
            }
            {
                var lp = new Lp(); var lp2 = new Lp();
                JetLoop = Make("jet_loop", 1.2f, t =>
                {
                    float crackle = UnityEngine.Mathf.Abs(Noise()) > 0.985f ? Noise() : 0f;
                    return lp.Run(Noise(), 500f) * 2.5f + lp2.Run(Noise(), 2500f) * 0.5f + crackle * 0.6f;
                }, 0.7f, true);
            }
            {
                var lp = new Lp();
                WindLoop = Make("wind_loop", 2.5f, t =>
                {
                    float mod = 0.6f + 0.4f * Mathf.Sin(t * 2f * Mathf.PI * 0.8f);
                    return lp.Run(Noise(), 400f + 300f * mod) * mod;
                }, 0.7f, true);
            }
        }

        /// <summary>Creates a looping source on an object (for gas, jets, wind).</summary>
        public static AudioSource CreateLoop(GameObject host, AudioClip clip, bool is3D)
        {
            var s = host.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.playOnAwake = false;
            s.volume = 0f;
            s.spatialBlend = is3D ? 1f : 0f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 4f;
            s.maxDistance = 70f;
            s.dopplerLevel = 0f;
            if (clip != null) s.Play();
            return s;
        }
    }
}
