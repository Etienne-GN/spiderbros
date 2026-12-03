using Godot;
using SpiderCore;

namespace SpiderBros;

public enum ControlDevice { KeyboardMouse, Gamepad, KeyboardArrows }

// Reads one player's device into a SpiderInput. SpiderHeck-style layout:
//   Keyboard + mouse: A/D move, W/S climb & reel silk, Space jump,
//                     mouse aims, left click = weapon, right click = web.
//   Gamepad:          left stick move, A jump, right stick aims,
//                     RT (or RB) = weapon, LT (or LB) = web.
//   Arrows fallback (2P on one keyboard with no pad): arrows move + aim,
//                     Enter jump, Right Shift weapon, Right Ctrl web.
public sealed class PlayerControls
{
    public ControlDevice Device { get; }
    public int Pad { get; }
    private Vector2 _lastAim = Vector2.Right;

    private const float StickDeadzone = 0.4f;
    private const float AimDeadzone = 0.35f;
    private const float TriggerThreshold = 0.4f;

    public PlayerControls(ControlDevice device, int pad = 0)
    {
        Device = device;
        Pad = pad;
    }

    public static string Describe(ControlDevice d) => d switch
    {
        ControlDevice.KeyboardMouse => "Keyboard + mouse",
        ControlDevice.Gamepad => "Gamepad",
        _ => "Keyboard (arrows)",
    };

    // mouseAim: world-space vector from the spider to the mouse (only used for keyboard+mouse).
    public SpiderInput Read(Vector2 mouseAim)
    {
        Buttons b = Buttons.None;
        Vector2 aim = _lastAim;

        switch (Device)
        {
            case ControlDevice.KeyboardMouse:
                if (Key(Godot.Key.A)) b |= Buttons.Left;
                if (Key(Godot.Key.D)) b |= Buttons.Right;
                if (Key(Godot.Key.W)) b |= Buttons.Up;
                if (Key(Godot.Key.S)) b |= Buttons.Down;
                if (Key(Godot.Key.Space)) b |= Buttons.Jump;
                if (Input.IsMouseButtonPressed(MouseButton.Left)) b |= Buttons.Fire;
                if (Input.IsMouseButtonPressed(MouseButton.Right)) b |= Buttons.Web;
                if (Key(Godot.Key.Q) || Input.IsMouseButtonPressed(MouseButton.Middle)) b |= Buttons.Throw;
                if (mouseAim.LengthSquared() > 1f) aim = mouseAim;
                break;

            case ControlDevice.Gamepad:
            {
                var move = new Vector2(Input.GetJoyAxis(Pad, JoyAxis.LeftX), Input.GetJoyAxis(Pad, JoyAxis.LeftY));
                if (move.X < -StickDeadzone || JoyButton(Godot.JoyButton.DpadLeft)) b |= Buttons.Left;
                if (move.X > StickDeadzone || JoyButton(Godot.JoyButton.DpadRight)) b |= Buttons.Right;
                if (move.Y < -StickDeadzone || JoyButton(Godot.JoyButton.DpadUp)) b |= Buttons.Up;
                if (move.Y > StickDeadzone || JoyButton(Godot.JoyButton.DpadDown)) b |= Buttons.Down;
                if (JoyButton(Godot.JoyButton.A)) b |= Buttons.Jump;
                if (JoyButton(Godot.JoyButton.Y)) b |= Buttons.Throw;
                if (Input.GetJoyAxis(Pad, JoyAxis.TriggerRight) > TriggerThreshold || JoyButton(Godot.JoyButton.RightShoulder) || JoyButton(Godot.JoyButton.X))
                    b |= Buttons.Fire;
                if (Input.GetJoyAxis(Pad, JoyAxis.TriggerLeft) > TriggerThreshold || JoyButton(Godot.JoyButton.LeftShoulder))
                    b |= Buttons.Web;
                var stick = new Vector2(Input.GetJoyAxis(Pad, JoyAxis.RightX), Input.GetJoyAxis(Pad, JoyAxis.RightY));
                if (stick.Length() > AimDeadzone) aim = stick;
                else if (move.Length() > StickDeadzone) aim = move; // no right stick input: aim where you walk
                break;
            }

            case ControlDevice.KeyboardArrows:
            {
                var dir = Vector2.Zero;
                if (Key(Godot.Key.Left)) { b |= Buttons.Left; dir.X -= 1; }
                if (Key(Godot.Key.Right)) { b |= Buttons.Right; dir.X += 1; }
                if (Key(Godot.Key.Up)) { b |= Buttons.Up; dir.Y -= 1; }
                if (Key(Godot.Key.Down)) { b |= Buttons.Down; dir.Y += 1; }
                if (Key(Godot.Key.Enter) || Key(Godot.Key.KpEnter)) b |= Buttons.Jump;
                if (RightSide(Godot.Key.Shift)) b |= Buttons.Fire;
                if (RightSide(Godot.Key.Ctrl)) b |= Buttons.Web;
                if (Key(Godot.Key.Slash)) b |= Buttons.Throw;
                if (dir != Vector2.Zero) aim = dir;
                break;
            }
        }

        _lastAim = aim;
        Vector2 n = aim.Normalized();
        return new SpiderInput
        {
            Buttons = b,
            AimX = (sbyte)Mathf.Clamp(Mathf.RoundToInt(n.X * 127f), -127, 127),
            AimY = (sbyte)Mathf.Clamp(Mathf.RoundToInt(n.Y * 127f), -127, 127),
        };
    }

    private static bool Key(Key k) => Input.IsPhysicalKeyPressed(k);
    private bool JoyButton(JoyButton jb) => Input.IsJoyButtonPressed(Pad, jb);

    // Godot reports left/right modifier keys through the key's location; track the right-hand
    // ones from input events (see ControlsTracker) so the arrows player doesn't steal P1's keys.
    private static bool RightSide(Key k) => ControlsTracker.RightModifierDown(k);
}

// Tiny input listener that remembers whether the RIGHT Shift/Ctrl is the one held.
public partial class ControlsTracker : Node
{
    private static bool _rShift, _rCtrl;

    // Player 1 can switch between keyboard+mouse and a gamepad on the fly: whichever was
    // touched last wins.
    public static bool LastWasPad { get; private set; }

    public static bool RightModifierDown(Key k) => k == Key.Shift ? _rShift : k == Key.Ctrl && _rCtrl;

    public override void _Input(InputEvent e)
    {
        switch (e)
        {
            case InputEventJoypadButton { Pressed: true } jb when jb.Device == 0:
                LastWasPad = true; break;
            case InputEventJoypadMotion jm when jm.Device == 0 && Mathf.Abs(jm.AxisValue) > 0.5f:
                LastWasPad = true; break;
            case InputEventKey { Pressed: true }:
            case InputEventMouseButton { Pressed: true }:
                LastWasPad = false; break;
            case InputEventMouseMotion mm when mm.Relative.LengthSquared() > 4f:
                LastWasPad = false; break;
        }

        if (e is not InputEventKey key || key.Location != KeyLocation.Right) return;
        if (key.Keycode == Key.Shift) _rShift = key.Pressed;
        if (key.Keycode == Key.Ctrl) _rCtrl = key.Pressed;
    }
}
