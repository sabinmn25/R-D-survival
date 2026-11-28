using UnityEngine;

namespace Skylash
{
    /// <summary>Builds the local player's InputFrame from keyboard/mouse and the camera.</summary>
    public static class LocalInput
    {
        /// <summary>True while a menu wants the mouse (gameplay input is suppressed).</summary>
        public static bool Blocked;

        public static InputFrame Read()
        {
            var cam = CameraRig.Instance;
            InputFrame f = default;
            if (cam != null)
            {
                f.Yaw = cam.Yaw;
                f.Pitch = cam.Pitch;
                f.AimOrigin = cam.transform.position;
                f.AimDir = cam.transform.forward;
            }
            else
            {
                f.AimDir = Vector3.forward;
            }

            if (Blocked) return f;

            f.Move = InputReader.MoveAxis;
            f.JumpDown = InputReader.Down(GameKey.Jump);
            f.JumpHeld = InputReader.Held(GameKey.Jump);
            f.DashDown = InputReader.Down(GameKey.Dash);
            f.HookLDown = InputReader.Down(GameKey.HookL);
            f.HookLHeld = InputReader.Held(GameKey.HookL);
            f.HookRDown = InputReader.Down(GameKey.HookR);
            f.HookRHeld = InputReader.Held(GameKey.HookR);
            f.AttackDown = InputReader.MouseDown(0);
            f.AttackHeld = InputReader.MouseHeld(0);
            f.SpecialDown = InputReader.MouseDown(1);
            f.SpecialHeld = InputReader.MouseHeld(1);
            f.SpecialUp = InputReader.MouseUp(1);
            return f;
        }
    }
}
