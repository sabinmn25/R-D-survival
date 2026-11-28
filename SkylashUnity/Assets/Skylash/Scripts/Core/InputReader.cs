using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Skylash
{
    public enum GameKey
    {
        Forward, Back, Left, Right,
        Jump, Dash, Dive, Release, Takedown, Skill1, Skill2,
        Wheel, Scoreboard, Menu, Help, CopyCode,
        Weapon1, Weapon2, Weapon3, Weapon4, Weapon5, Weapon6, Weapon7, Weapon8,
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
                case GameKey.Dive: return Key.LeftCtrl;
                case GameKey.Release: return Key.R;
                case GameKey.Takedown: return Key.T;
                case GameKey.Skill1: return Key.Q;
                case GameKey.Skill2: return Key.E;
                case GameKey.Wheel: return Key.Tab;
                case GameKey.Scoreboard: return Key.Z;
                case GameKey.Menu: return Key.Escape;
                case GameKey.Help: return Key.F1;
                case GameKey.CopyCode: return Key.C;
                case GameKey.Weapon1: return Key.Digit1;
                case GameKey.Weapon2: return Key.Digit2;
                case GameKey.Weapon3: return Key.Digit3;
                case GameKey.Weapon4: return Key.Digit4;
                case GameKey.Weapon5: return Key.Digit5;
                case GameKey.Weapon6: return Key.Digit6;
                case GameKey.Weapon7: return Key.Digit7;
                case GameKey.Weapon8: return Key.Digit8;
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

        /// <summary>Scroll wheel notches this frame (+ up, - down).</summary>
        public static float Scroll { get { var m = Mouse.current; return m != null ? Mathf.Sign(m.scroll.ReadValue().y) * (Mathf.Abs(m.scroll.ReadValue().y) > 0.01f ? 1f : 0f) : 0f; } }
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
                case GameKey.Dive: return KeyCode.LeftControl;
                case GameKey.Release: return KeyCode.R;
                case GameKey.Takedown: return KeyCode.T;
                case GameKey.Skill1: return KeyCode.Q;
                case GameKey.Skill2: return KeyCode.E;
                case GameKey.Wheel: return KeyCode.Tab;
                case GameKey.Scoreboard: return KeyCode.Z;
                case GameKey.Menu: return KeyCode.Escape;
                case GameKey.Help: return KeyCode.F1;
                case GameKey.CopyCode: return KeyCode.C;
                case GameKey.Weapon1: return KeyCode.Alpha1;
                case GameKey.Weapon2: return KeyCode.Alpha2;
                case GameKey.Weapon3: return KeyCode.Alpha3;
                case GameKey.Weapon4: return KeyCode.Alpha4;
                case GameKey.Weapon5: return KeyCode.Alpha5;
                case GameKey.Weapon6: return KeyCode.Alpha6;
                case GameKey.Weapon7: return KeyCode.Alpha7;
                case GameKey.Weapon8: return KeyCode.Alpha8;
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

        public static float Scroll { get { float y = Input.mouseScrollDelta.y; return Mathf.Abs(y) > 0.01f ? Mathf.Sign(y) : 0f; } }
#else
        public static bool Held(GameKey k) => false;
        public static bool Down(GameKey k) => false;
        public static bool Up(GameKey k) => false;
        public static bool MouseHeld(int b) => false;
        public static bool MouseDown(int b) => false;
        public static bool MouseUp(int b) => false;
        public static Vector2 MouseDelta => Vector2.zero;
        public static float Scroll => 0f;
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
