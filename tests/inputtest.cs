using System;
using System.Reflection;
using System.Runtime.InteropServices;

// Synthetic in-memory frames only. Never registers a device or sends input.
internal static class InputTest
{
    static readonly int h = 8 + 2 * IntPtr.Size;
    static readonly BindingFlags f = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static readonly Type t = typeof(InputPulse);
    static readonly InputPulse receiver = new InputPulse();
    static IntPtr p;
    static int taps, buttons, wheel, checks;
    static void Check(bool condition)
    {
        if (!condition)
            throw new Exception("Check " + (checks + 1));
        ++checks;
    }

    static void Frame(int type, int flags, int delta, int length, uint bytes)
    {
        for (int i = 0; i < 64; i += 8)
            Marshal.WriteInt64(p, i, 0);
        Marshal.WriteInt32(p, type);
        Marshal.WriteInt32(p, 4, h + length);
        Marshal.WriteInt16(p, h + (type == 1 ? 2 : 4), unchecked((short)flags));
        Marshal.WriteInt16(p, h + 6, (short)delta);
        object pulse = t.GetMethod("Decode", f).Invoke(null, new object[] { p, bytes });
        t.GetMethod("Publish", f).Invoke(receiver, new object[] { pulse });
    }

    static void Active()
    {
        t.GetField("target", f).SetValue(receiver, new IntPtr(1));
    }

    static void Main()
    {
        p = Marshal.AllocHGlobal(64);
        try
        {
            uint kb = (uint)(h + 16), mouse = (uint)(h + 24);
            Check(Marshal.SizeOf(t.GetNestedType("Device", f)) == 8 + IntPtr.Size);
            Check(!receiver.Start(IntPtr.Zero));
            receiver.Tap += delegate
            {
                ++taps;
            };
            receiver.Button += delegate (int i, bool down)
            {
                buttons = buttons * 10 + 2 * i + (down ? 1 : 2);
            };
            receiver.Wheel += delegate (int x)
            {
                wheel += x;
            };
            Frame(1, 0, 0, 16, kb);
            Check(taps == 0);
            Active();
            Frame(1, 0, 0, 16, kb);
            Frame(1, 2, 0, 16, kb);
            Frame(1, 4, 0, 16, kb);
            Frame(1, 1, 0, 16, kb);
            Frame(1, 3, 0, 16, kb);
            Frame(1, 5, 0, 16, kb);
            Check(taps == 3);
            Frame(0, 0x3f, 0, 24, mouse);
            Check(buttons == 123456);
            Frame(0, 0x400, 120, 24, mouse);
            Check(wheel == 1);
            Frame(0, 0x400, -8, 24, mouse);
            Check(wheel == 0);
            Frame(0, 0x800, -240, 24, mouse);
            Check(wheel == -1);
            Frame(0, 0x400, 0, 24, mouse);
            Frame(0, 0, 37, 24, mouse);
            Frame(0, 0x3c0, 1, 24, mouse);
            Frame(2, 0, 0, 24, mouse);
            Frame(1, 0, 0, 15, kb);
            Frame(1, 0, 0, 16, kb - 1);
            Frame(0, 1, 0, 23, mouse);
            Frame(1, 0, 0, 16, uint.MaxValue);
            Check(wheel == -1 && buttons == 123456 && taps == 3);
            receiver.Stop();
            receiver.Stop();
            Frame(1, 0, 0, 16, kb);
            Check(taps == 3);
            Active();
            Frame(1, 0, 0, 16, kb);
            Check(taps == 4);
            buttons = 0;
            receiver.Button += delegate (int i, bool down)
            {
                receiver.Stop();
            };
            Frame(0, 0x43f, 120, 24, mouse);
            Check(buttons == 1 && wheel == -1);
            receiver.Dispose();
            receiver.Dispose();
            Check(!receiver.Start(new IntPtr(1)));
            Console.WriteLine("Synthetic checks passed: " + checks + ", pointer bits: " + 8 * IntPtr.Size);
        }
        finally
        {
            receiver.Dispose();
            Marshal.FreeHGlobal(p);
        }
    }
}
