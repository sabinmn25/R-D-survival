using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Skylash
{
    public enum GameKey
    {
        Forward, Back, Left, Right,
        Jump, Dash, HookL, HookR,
        Kit1, Kit2, Kit3,
        Scoreboard, Menu, Help, CopyCode,
    }

    /// <summary>
    /// Thin device layer that works with either the new Input System package or the legacy Input Manager,
    /// whichever the project has enabled ("Active Input Handling" in Player settings).
    /// </summary>
    public static class InputReader
    {
#if ENABLE_INPUT_SYSTEM
        static Key ToKey(GameKey k)
        {
            switch (k)
            {
                case GameKey.Forward: return Key.W;
                case GameKey.Back: return Key.S;
                case GameKey.Left: return Key.A;
                case GameKey.Right: return Key.D;
                case GameKey.Jump: return Key.Space;
                case GameKey.Dash: return Key.LeftShift;
                case GameKey.HookL: return Key.Q;
                case GameKey.HookR: return Key.E;
                case GameKey.Kit1: return Key.Digit1;
                case GameKey.Kit2: return Key.Digit2;
                case GameKey.Kit3: return Key.Digit3;
                case GameKey.Scoreboard: return Key.Tab;
                case GameKey.Menu: return Key.Escape;
                case GameKey.Help: return Key.F1;
                case GameKey.CopyCode: return Key.C;
            }
            return Key.None;
        }

        public static bool Held(GameKey k) { var kb = Keyboard.current; return kb != null && kb[ToKey(k)].isPressed; }
        public static bool Down(GameKey k) { var kb = Keyboard.current; return kb != null && kb[ToKey(k)].wasPressedThisFrame; }
        public static bool Up(GameKey k) { var kb = Keyboard.current; return kb != null && kb[ToKey(k)].wasReleasedThisFrame; }

        public static bool MouseHeld(int b) { var m = Mouse.current; return m != null && Btn(m, b).isPressed; }
        public static bool MouseDown(int b) { var m = Mouse.current; return m != null && Btn(m, b).wasPressedThisFrame; }
        public static bool MouseUp(int b) { var m = Mouse.current; return m != null && Btn(m, b).wasReleasedThisFrame; }

        static UnityEngine.InputSystem.Controls.ButtonControl Btn(Mouse m, int b)
            => b == 0 ? m.leftButton : b == 1 ? m.rightButton : m.middleButton;

        /// <summary>Mouse movement in pixels this frame.</summary>
        public static Vector2 MouseDelta { get { var m = Mouse.current; return m != null ? m.delta.ReadValue() : Vector2.zero; } }

        public static bool AltHeld { get { var kb = Keyboard.current; return kb != null && kb[Key.LeftAlt].isPressed; } }
#elif ENABLE_LEGACY_INPUT_MANAGER
        static KeyCode ToKey(GameKey k)
        {
            switch (k)
            {
                case GameKey.Forward: return KeyCode.W;
                case GameKey.Back: return KeyCode.S;
                case GameKey.Left: return KeyCode.A;
                case GameKey.Right: return KeyCode.D;
                case GameKey.Jump: return KeyCode.Space;
                case GameKey.Dash: return KeyCode.LeftShift;
                case GameKey.HookL: return KeyCode.Q;
                case GameKey.HookR: return KeyCode.E;
                case GameKey.Kit1: return KeyCode.Alpha1;
                case GameKey.Kit2: return KeyCode.Alpha2;
                case GameKey.Kit3: return KeyCode.Alpha3;
                case GameKey.Scoreboard: return KeyCode.Tab;
                case GameKey.Menu: return KeyCode.Escape;
                case GameKey.Help: return KeyCode.F1;
                case GameKey.CopyCode: return KeyCode.C;
            }
            return KeyCode.None;
        }

        public static bool Held(GameKey k) => Input.GetKey(ToKey(k));
        public static bool Down(GameKey k) => Input.GetKeyDown(ToKey(k));
        public static bool Up(GameKey k) => Input.GetKeyUp(ToKey(k));

        public static bool MouseHeld(int b) => Input.GetMouseButton(b);
        public static bool MouseDown(int b) => Input.GetMouseButtonDown(b);
        public static bool MouseUp(int b) => Input.GetMouseButtonUp(b);

        static bool s_AxisBroken;

        /// <summary>Mouse movement in (approximate) pixels this frame.</summary>
        public static Vector2 MouseDelta
        {
            get
            {
                if (s_AxisBroken) return Vector2.zero;
                try
                {
                    // Default Input Manager axes scale raw pixel deltas by 0.1.
                    return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
                }
                catch (System.ArgumentException)
                {
                    s_AxisBroken = true;
                    Debug.LogWarning("[Skylash] 'Mouse X/Y' axes are missing from the Input Manager; mouse look disabled.");
                    return Vector2.zero;
                }
            }
        }

        public static bool AltHeld => Input.GetKey(KeyCode.LeftAlt);
#else
        public static bool Held(GameKey k) => false;
        public static bool Down(GameKey k) => false;
        public static bool Up(GameKey k) => false;
        public static bool MouseHeld(int b) => false;
        public static bool MouseDown(int b) => false;
        public static bool MouseUp(int b) => false;
        public static Vector2 MouseDelta => Vector2.zero;
        public static bool AltHeld => false;
#endif

        public static Vector2 MoveAxis
        {
            get
            {
                Vector2 v = Vector2.zero;
                if (Held(GameKey.Forward)) v.y += 1f;
                if (Held(GameKey.Back)) v.y -= 1f;
                if (Held(GameKey.Right)) v.x += 1f;
                if (Held(GameKey.Left)) v.x -= 1f;
                return v.sqrMagnitude > 1f ? v.normalized : v;
            }
        }
    }
}
