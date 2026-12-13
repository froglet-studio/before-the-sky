using System.Runtime.InteropServices;
using Koto.Runtime.Input;

namespace Koto.Player;

/// <summary>
/// The player's devices as the runtime names them: Windows virtual keys to key names, and the first XInput pad to pad
/// names (<c>a</c>, <c>rt</c>, <c>ls_x</c>...). The editor's window host uses it too, for a pad in play mode.
/// </summary>
public static partial class Devices
{
    private static bool xinputMissing;

    /// <summary>A virtual key's name, or null for keys the input map does not name.</summary>
    /// <param name="vk">The Windows virtual-key code.</param>
    public static string? KeyName(int vk) => vk switch
    {
        >= 0x41 and <= 0x5A => ((char)('a' + (vk - 0x41))).ToString(),
        >= 0x30 and <= 0x39 => ((char)('0' + (vk - 0x30))).ToString(),
        >= 0x60 and <= 0x69 => ((char)('0' + (vk - 0x60))).ToString(),
        0x20 => "space",
        0x10 or 0xA0 => "left_shift",
        0xA1 => "right_shift",
        0x11 or 0xA2 => "left_ctrl",
        0xA3 => "right_ctrl",
        0x12 or 0xA4 => "left_alt",
        0xA5 => "right_alt",
        0x0D => "enter",
        0x1B => "escape",
        0x09 => "tab",
        0x08 => "backspace",
        0x25 => "left",
        0x26 => "up",
        0x27 => "right",
        0x28 => "down",
        >= 0x70 and <= 0x7B => "f" + (vk - 0x6F),
        _ => null,
    };

    /// <summary>
    /// Read the first connected XInput pad into the pad half of <paramref name="raw"/> (buttons 0 or 1, triggers 0 to 1,
    /// sticks -1 to 1 with +y up, past a small dead zone). Does nothing off Windows or without XInput.
    /// </summary>
    /// <param name="raw">Where it goes.</param>
    public static void PollPad(RawInput raw)
    {
        raw.ClearPad();
        raw.PadConnected = false;
        if (!OperatingSystem.IsWindows() || xinputMissing)
        {
            return;
        }

        XInputState s = default;
        try
        {
            uint ok = 1;
            for (uint i = 0; i < 4 && ok != 0; i++)
            {
                ok = XInputGetState(i, out s);
            }

            if (ok != 0)
            {
                return;
            }
        }
        catch (DllNotFoundException)
        {
            xinputMissing = true;
            return;
        }
        catch (EntryPointNotFoundException)
        {
            xinputMissing = true;
            return;
        }

        raw.PadConnected = true;
        ushort b = s.Buttons;
        void Button(ushort mask, string name) => raw.SetPad(name, (b & mask) != 0 ? 1 : 0);
        Button(0x0001, "dpad_up");
        Button(0x0002, "dpad_down");
        Button(0x0004, "dpad_left");
        Button(0x0008, "dpad_right");
        Button(0x0010, "start");
        Button(0x0020, "back");
        Button(0x0040, "l3");
        Button(0x0080, "r3");
        Button(0x0100, "lb");
        Button(0x0200, "rb");
        Button(0x1000, "a");
        Button(0x2000, "b");
        Button(0x4000, "x");
        Button(0x8000, "y");
        raw.SetPad("lt", s.LeftTrigger > 30 ? s.LeftTrigger / 255f : 0);
        raw.SetPad("rt", s.RightTrigger > 30 ? s.RightTrigger / 255f : 0);
        raw.SetPad("ls_x", Stick(s.ThumbLX));
        raw.SetPad("ls_y", Stick(s.ThumbLY));
        raw.SetPad("rs_x", Stick(s.ThumbRX));
        raw.SetPad("rs_y", Stick(s.ThumbRY));
    }

    private static float Stick(short v)
    {
        float f = System.Math.Clamp(v / 32767f, -1f, 1f);
        return System.Math.Abs(f) < 0.08f ? 0 : f;
    }

    [LibraryImport("xinput1_4.dll")]
    private static partial uint XInputGetState(uint index, out XInputState state);

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
    }
}
