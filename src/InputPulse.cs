using System;
using System.Runtime.InteropServices;

// One instance owns the process's mouse/keyboard Raw Input registrations.
// Call from the window thread. The caller still passes WM_INPUT to base.WndProc.
internal sealed class InputPulse : IDisposable
{
    public event Action Tap;
    public event Action<int, bool> Button;
    public event Action<int> Wheel;
    private const uint InputSink = 0x100, Remove = 1, ReadInput = 0x10000003;
    private const ushort Mouse = 2, Keyboard = 6;
    private const int Capacity = 64; // header (16/24) + largest supported body (24)
    private static readonly int HeaderSize = 8 + 2 * IntPtr.Size;
    [StructLayout(LayoutKind.Sequential)]
    private struct Device
    {
        public ushort Page, Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices([In] Device[] devices, uint count, uint deviceSize);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr input, uint command, IntPtr data, ref uint size, uint headerSize);
    private IntPtr target, scratch;
    private bool registered, disposed;
    private int generation;
    private static bool Register(IntPtr hwnd, uint flags, params ushort[] usages)
    {
        try
        {
            Device[] devices = new Device[usages.Length];
            for (int i = 0; i < usages.Length; ++i)
                devices[i] = new Device
                {
                    Page = 1,
                    Usage = usages[i],
                    Flags = flags,
                    Target = hwnd
                };
            return RegisterRawInputDevices(devices, (uint)devices.Length, (uint)Marshal.SizeOf(typeof(Device)));
        }
        catch (Exception)
        {
            return false;
        }
    }

    public bool Start(IntPtr hwnd)
    {
        if (disposed || hwnd == IntPtr.Zero)
            return false;
        if (target == hwnd)
            return true;
        Stop();
        try
        {
            scratch = Marshal.AllocHGlobal(Capacity);
            registered = true; // also clean up a failed or partial registration
            if (Register(hwnd, InputSink, Mouse, Keyboard))
            {
                target = hwnd;
                return true;
            }
        }
        catch (Exception)
        {
        }

        Stop();
        return false;
    }

    public void Stop()
    {
        target = IntPtr.Zero;
        unchecked
        {
            ++generation;
        }

        if (registered)
        {
            // RIDEV_REMOVE requires a null target. Retry separately if needed.
            if (Register(IntPtr.Zero, Remove, Mouse, Keyboard))
                registered = false;
            else
            {
                bool mouse = Register(IntPtr.Zero, Remove, Mouse);
                bool keyboard = Register(IntPtr.Zero, Remove, Keyboard);
                registered = !(mouse && keyboard);
            }
        }

        if (scratch != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(scratch);
            scratch = IntPtr.Zero;
        }
    }

    // Only these anonymous signals can leave the packet reader.
    private struct Pulse
    {
        public bool Down;
        public int Buttons, Direction;
    }

    private static Pulse Decode(IntPtr p, uint bytes)
    {
        Pulse result = new Pulse();
        if (bytes < HeaderSize || bytes > Capacity)
            return result;
        int size = Marshal.ReadInt32(p, 4);
        if (size < HeaderSize || size > bytes)
            return result;
        int type = Marshal.ReadInt32(p);
        if (type == 1 && size >= HeaderSize + 16)
        {
            // RAWKEYBOARD.Flags only. RI_KEY_BREAK marks release.
            // Never inspect scan codes, virtual keys, messages or text.
            result.Down = (Marshal.ReadInt16(p, HeaderSize + 2) & 1) == 0;
        }
        else if (type == 0 && size >= HeaderSize + 24)
        {
            // RAWMOUSE's button union is DWORD aligned, four bytes into the body.
            int flags = (ushort)Marshal.ReadInt16(p, HeaderSize + 4);
            result.Buttons = flags & 0x3f;
            if ((flags & 0x0c00) != 0) // vertical or horizontal wheel
                result.Direction = Math.Sign(Marshal.ReadInt16(p, HeaderSize + 6));
        }

        return result;
    }

    private Pulse Read(IntPtr input)
    {
        try
        {
            uint size = Capacity;
            uint bytes = GetRawInputData(input, ReadInput, scratch, ref size, (uint)HeaderSize);
            return Decode(scratch, bytes);
        }
        finally
        {
            // Windows supplies the whole native packet. Erase it before any callback.
            for (int offset = 0; offset < Capacity; offset += 8)
                Marshal.WriteInt64(scratch, offset, 0L);
        }
    }

    private void Publish(Pulse pulse)
    {
        if (target == IntPtr.Zero)
            return;
        int current = generation;
        Action tap = Tap;
        if (pulse.Down && tap != null)
            tap();
        for (int bit = 0; bit < 6 && pulse.Buttons != 0 && generation == current; ++bit)
        {
            Action<int, bool> button = Button;
            if ((pulse.Buttons & (1 << bit)) != 0 && button != null)
                button(bit / 2, (bit & 1) == 0);
        }

        Action<int> wheel = Wheel;
        if (generation == current && pulse.Direction != 0 && wheel != null)
            wheel(pulse.Direction);
    }

    public void Handle(IntPtr wParam, IntPtr lParam)
    {
        // Accept both foreground and background WM_INPUT. Never consume the message.
        if (target == IntPtr.Zero || lParam == IntPtr.Zero)
            return;
        try
        {
            Publish(Read(lParam));
        }
        catch (Exception)
        { /* Keep failures inside the window callback. */
        }
    }

    public void Dispose()
    {
        disposed = true;
        Stop();
        Tap = null;
        Button = null;
        Wheel = null;
    }
}
