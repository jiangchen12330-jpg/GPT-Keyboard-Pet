using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.ComponentModel;
using System.Runtime.InteropServices;

sealed class Layer : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public int size, w, h;
        public short planes, bits;
        public int compression, bytes, x, y, used, important;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend
    {
        public byte op, flags, alpha, format;
    }

    [DllImport("gdi32")]
    static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")]
    static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32")]
    static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32")]
    static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32")]
    static extern IntPtr CreateDIBSection(IntPtr dc, ref Header h, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("user32", SetLastError = true)]
    static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dest, ref Point pt, ref Size size, IntPtr src, ref Point from, uint key, ref Blend blend, uint flags);
    IntPtr dc, dib, old, bits;
    Bitmap buffer;
    Graphics canvas;
    int n;
    // A clear ellipse leaves room to read a line and place the caret. Its feather
    // follows the pointer exactly. Only the return to normal opacity is delayed.
    Point lens;
    double strength, stamp = -1;
    readonly double coreX, coreY;
    int[] pixels, x2;
    readonly uint[] gain = new uint[1025];
    int cachedLevel = -1;
    static double Smooth(double u)
    {
        u = Math.Max(0, Math.Min(1, u));
        return u * u * (3 - 2 * u);
    }

    public bool Fade(Point local, bool pass, double t)
    {
        double dt = stamp < 0 ? .02 : Math.Max(0, t - stamp);
        stamp = t;
        if (!pass)
        {
            strength = 0;
            return false;
        }

        double dx = Math.Max(0, Math.Max(-(double)local.X, local.X - (n - 1.0))) / coreX;
        double dy = Math.Max(0, Math.Max(-(double)local.Y, local.Y - (n - 1.0))) / coreY;
        double near = 1 - Smooth(Math.Sqrt(dx * dx + dy * dy));
        bool moved = near > 0 && lens != local;
        double previousStrength = strength;
        if (near > 0)
            lens = local;
        strength = near >= strength ? near : near + (strength - near) * Math.Exp(-dt / .072);
        if (strength < .002)
            strength = 0;
        return moved || strength > 0 && Math.Abs(strength - previousStrength) > .00001;
    }

    void ApplyFade()
    {
        if (strength <= 0)
            return;
        if (pixels == null)
        {
            pixels = new int[n * n];
            x2 = new int[n];
        }

        int level = (int)Math.Round(256 * strength);
        if (cachedLevel != level)
        {
            // Squared elliptical distance is 1 at the clear core, 6.25 at the rim.
            // Keep the rest of the character faint enough to see what surrounds a control.
            for (int i = 0; i < gain.Length; i++)
            {
                double r = 2.5 * Math.Sqrt(i / 1024.0);
                gain[i] = (uint)Math.Round(256 - level * (1 - .47 * Smooth((r - 1) / 1.5)));
            }

            cachedLevel = level;
        }

        double sx = 1024 / (6.25 * coreX * coreX), sy = 1024 / (6.25 * coreY * coreY);
        for (int x = 0; x < n; x++)
        {
            int d = x - lens.X;
            x2[x] = (int)(d * d * sx);
        }

        Marshal.Copy(bits, pixels, 0, pixels.Length);
        for (int y = 0, k = 0; y < n; y++)
        {
            int d = y - lens.Y, yy = (int)(d * d * sy);
            for (int x = 0; x < n; x++, k++)
            {
                uint c = unchecked((uint)pixels[k]);
                if (c == 0)
                    continue;
                uint a = gain[Math.Min(1024, yy + x2[x])];
                // PArgb needs all four channels scaled together to avoid bright outlines.
                uint rb = (((c & 0x00ff00ffu) * a + 0x00800080u) >> 8) & 0x00ff00ffu;
                uint ga = (((c >> 8 & 0x00ff00ffu) * a + 0x00800080u)) & 0xff00ff00u;
                pixels[k] = unchecked((int)(rb | ga));
            }
        }

        Marshal.Copy(pixels, 0, bits, pixels.Length);
    }

    public Layer(int width)
    {
        coreX = Math.Max(56, Math.Min(132, width * .32));
        coreY = Math.Max(32, Math.Min(69, width * .16));
        n = width;
        dc = CreateCompatibleDC(IntPtr.Zero);
        var info = new Header
        {
            size = 40,
            w = n,
            h = -n,
            planes = 1,
            bits = 32
        };
        dib = CreateDIBSection(dc, ref info, 0, out bits, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero || dc == IntPtr.Zero)
        {
            Dispose();
            throw new Win32Exception();
        }

        old = SelectObject(dc, dib);
        buffer = new Bitmap(n, n, 4 * n, PixelFormat.Format32bppPArgb, bits);
        canvas = Graphics.FromImage(buffer);
    }

    public bool Hit(Point p)
    {
        return p.X >= 0 && p.X < n && p.Y >= 0 && p.Y < n && Marshal.ReadByte(bits, 4 * (p.Y * n + p.X) + 3) > 20;
    }

    int lastPose = -1;
    bool wasFaded;
    double changed, duration;
    int[] previous;
    public bool Transitioning
    {
        get
        {
            return duration > 0 && stamp - changed < duration;
        }
    }

    void Transition(Pose p)
    {
        int pose = p.idle == 0 ? (p.duo ? 1 : 0) : p.idle + 1;
        if (lastPose != pose)
        {
            duration = lastPose < 0 || wasFaded || strength > 0 ? 0 : pose >= 2 ? .26 : .047;
            if (duration > 0)
            {
                if (previous == null)
                    previous = new int[n * n];
                Marshal.Copy(bits, previous, 0, previous.Length);
                changed = stamp;
            }

            lastPose = pose;
        }

        wasFaded = strength > 0;
    }

    void BlendPose()
    {
        if (duration <= 0 || stamp - changed >= duration)
            return;
        // Interpolate premultiplied pixels before the cursor mask, so the clear
        // area never lags behind the pointer when a pose changes.
        uint f = (uint)(256 * Smooth((stamp - changed) / duration)), b = 256 - f;
        if (pixels == null)
        {
            pixels = new int[n * n];
            x2 = new int[n];
        }

        Marshal.Copy(bits, pixels, 0, pixels.Length);
        for (int i = 0; i < pixels.Length; i++)
        {
            uint x = unchecked((uint)previous[i]), y = unchecked((uint)pixels[i]);
            if (x == y)
                continue;
            uint rb = (((x & 0xff00ffu) * b + (y & 0xff00ffu) * f + 0x800080u) >> 8) & 0xff00ffu;
            uint ga = (((x >> 8 & 0xff00ffu) * b + (y >> 8 & 0xff00ffu) * f + 0x800080u)) & 0xff00ff00u;
            pixels[i] = unchecked((int)(rb | ga));
        }

        Marshal.Copy(pixels, 0, bits, pixels.Length);
    }

    public void Draw(IntPtr hwnd, Point at, Art art, Pose state, byte opacity)
    {
        Transition(state);
        art.Paint(canvas, n, state);
        canvas.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
        BlendPose();
        ApplyFade();
        var size = new Size(n, n);
        var origin = Point.Empty;
        var b = new Blend
        {
            alpha = opacity,
            format = 1
        };
        if (!UpdateLayeredWindow(hwnd, IntPtr.Zero, ref at, ref size, dc, ref origin, 0, ref b, 2))
            throw new Win32Exception();
    }

    public void Save(string path)
    {
        buffer.Save(path, ImageFormat.Png);
    }

    public void Dispose()
    {
        if (canvas != null)
            canvas.Dispose();
        if (buffer != null)
            buffer.Dispose();
        if (old != IntPtr.Zero)
            SelectObject(dc, old);
        if (dib != IntPtr.Zero)
            DeleteObject(dib);
        if (dc != IntPtr.Zero)
            DeleteDC(dc);
        canvas = null;
        buffer = null;
        dc = dib = old = bits = IntPtr.Zero;
    }
}
