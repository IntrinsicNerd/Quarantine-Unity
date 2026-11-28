using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Quarantine
{
    /// <summary>
    /// Step 29: gamepad reads for the screens that poll the keyboard directly (map, shop, "any key" screens). All are null-safe:
    /// with no pad connected every read is false / zero.
    /// </summary>
    public static class PadInput
    {
        static Gamepad Pad => Gamepad.current;
        static bool Down(ButtonControl b) => b != null && b.wasPressedThisFrame;

        /// <summary>A (south), the confirm button.</summary>
        public static bool Confirm => Pad != null && Down(Pad.buttonSouth);
        /// <summary>B (east), the back button.</summary>
        public static bool Back => Pad != null && Down(Pad.buttonEast);
        /// <summary>Any face button or Start: the "press any key" screens.</summary>
        public static bool AnyPressed => Pad != null && (Down(Pad.buttonSouth) || Down(Pad.buttonEast) || Down(Pad.buttonWest) || Down(Pad.buttonNorth) || Down(Pad.startButton));
        /// <summary>Any face button or Start held (cutscene hold-to-skip-all).</summary>
        public static bool AnyHeld => Pad != null && (Pad.buttonSouth.isPressed || Pad.buttonEast.isPressed || Pad.buttonWest.isPressed || Pad.buttonNorth.isPressed || Pad.startButton.isPressed);
        /// <summary>Left stick plus d-pad, x right, y up.</summary>
        public static Vector2 Move => Pad == null ? Vector2.zero : Vector2.ClampMagnitude(Pad.leftStick.ReadValue() + Pad.dpad.ReadValue(), 1);

        /// <summary>One menu step per d-pad press or stick flick (the stick must return to centre between steps).</summary>
        public static Vector2Int Step()
        {
            if (Pad == null) return Vector2Int.zero;
            var d = Pad.dpad;
            int x = Down(d.right) ? 1 : Down(d.left) ? -1 : 0, y = Down(d.up) ? 1 : Down(d.down) ? -1 : 0;
            var s = Pad.leftStick.ReadValue();
            bool centred = s.magnitude < 0.3f;
            if (stickArmed && !centred)
            {
                stickArmed = false;
                if (Mathf.Abs(s.x) > Mathf.Abs(s.y)) x = s.x > 0 ? 1 : -1; else y = s.y > 0 ? 1 : -1;
            }
            else if (centred) stickArmed = true;
            return new Vector2Int(x, y);
        }
        static bool stickArmed = true;
    }
}
