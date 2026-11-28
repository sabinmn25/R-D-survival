using UnityEngine;

namespace Skylash
{
    /// <summary>Physics layers. Only Unity's built-in layers are used, so no TagManager edits are needed.</summary>
    public static class Layers
    {
        public const int World = 0;   // Default
        public const int Player = 1;  // TransparentFX (built-in, renders normally)
        public const int Debris = 2;  // Ignore Raycast (built-in)

        public const int WorldMask = 1 << World;
        public const int PlayerMask = 1 << Player;

        static bool s_Configured;

        public static void Configure()
        {
            if (s_Configured) return;
            s_Configured = true;
            // Players pass through each other (no snagging at 50 m/s) and through ragdoll debris.
            Physics.IgnoreLayerCollision(Player, Player, true);
            Physics.IgnoreLayerCollision(Player, Debris, true);
        }
    }

    public enum HitKind : byte
    {
        Melee = 0,
        Spin = 1,
        WebShot = 2,
        Harpoon = 3,
        Slam = 4,
        Charge = 5,
        Splat = 6,
        Uppercut = 7,
        Fall = 8,
    }

    /// <summary>Extra effects attached to a hit (bit flags).</summary>
    public static class HitFx
    {
        public const byte None = 0;
        public const byte Snare = 1;     // slows the victim and blocks grappling briefly
        public const byte CutRopes = 2;  // victim's grapple lines are cut
        public const byte Pull = 4;      // knockback replaces velocity entirely (yank)
        public const byte Heavy = 8;     // long hitstun + heavy feedback
    }

    /// <summary>Movement state bits replicated for remote animation (and dodge i-frames).</summary>
    public static class MoveFlags
    {
        public const byte Grounded = 1;
        public const byte Boosting = 2;
        public const byte WallClimb = 4;
        public const byte Slamming = 8;
        public const byte Dodging = 16;
        public const byte Spinning = 32;
        public const byte Charging = 64;
        public const byte Stunned = 128;
    }

    /// <summary>One frame of player intent, produced by the local keyboard/mouse or by a bot brain.</summary>
    public struct InputFrame
    {
        public Vector2 Move;          // x = strafe, y = forward
        public float Yaw, Pitch;      // aim angles in degrees
        public Vector3 AimOrigin;     // world ray origin (camera position for humans)
        public Vector3 AimDir;        // world ray direction
        public bool JumpDown, JumpHeld;
        public bool DashDown;
        public bool HookLDown, HookLHeld;
        public bool HookRDown, HookRHeld;
        public bool AttackDown, AttackHeld;
        public bool SpecialDown, SpecialHeld, SpecialUp;

        public Quaternion YawRotation => Quaternion.Euler(0f, Yaw, 0f);

        public Vector3 WishDir
        {
            get
            {
                Vector3 local = new Vector3(Move.x, 0f, Move.y);
                if (local.sqrMagnitude > 1f) local.Normalize();
                return YawRotation * local;
            }
        }

        public Vector3 FlatForward => YawRotation * Vector3.forward;
    }

    /// <summary>Local hit-stop (freeze frames). Only affects the local player's own simulation and animation,
    /// never Time.timeScale, so networking keeps ticking normally.</summary>
    public static class HitStop
    {
        static float s_Until;
        static float s_Strength = 1f;

        public static void Trigger(float duration, float strength = 1f)
        {
            float until = Time.unscaledTime + duration;
            if (until > s_Until) s_Until = until;
            s_Strength = Mathf.Clamp01(strength);
        }

        /// <summary>Multiplier for delta time: ~0 during a freeze, 1 otherwise.</summary>
        public static float Scale => Time.unscaledTime < s_Until ? 1f - 0.95f * s_Strength : 1f;

        public static bool Active => Time.unscaledTime < s_Until;
    }

    public static class Util
    {
        public static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        public static float Damp(float current, float target, float sharpness, float dt)
            => Mathf.Lerp(current, target, 1f - Mathf.Exp(-sharpness * dt));

        public static Vector3 Damp(Vector3 current, Vector3 target, float sharpness, float dt)
            => Vector3.Lerp(current, target, 1f - Mathf.Exp(-sharpness * dt));

        public static Quaternion Damp(Quaternion current, Quaternion target, float sharpness, float dt)
            => Quaternion.Slerp(current, target, 1f - Mathf.Exp(-sharpness * dt));

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return c;
        }

        static readonly RaycastHit[] s_Hits = new RaycastHit[32];

        /// <summary>Raycast against the world only (no players, no debris).</summary>
        public static bool WorldRay(Vector3 origin, Vector3 dir, float maxDist, out RaycastHit hit)
        {
            return Physics.Raycast(origin, dir, out hit, maxDist, Layers.WorldMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Raycast against world + players, ignoring one transform root (the caster).</summary>
        public static bool AnyRay(Vector3 origin, Vector3 dir, float maxDist, Transform ignoreRoot, out RaycastHit best)
        {
            int n = Physics.RaycastNonAlloc(origin, dir, s_Hits, maxDist, Layers.WorldMask | Layers.PlayerMask, QueryTriggerInteraction.Ignore);
            best = default;
            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                var h = s_Hits[i];
                if (ignoreRoot != null && h.collider.transform.root == ignoreRoot) continue;
                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    best = h;
                    found = true;
                }
            }
            return found;
        }
    }
}
