using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Reflection;

static class FadeCheck
{
    static void Need(bool ok, string msg)
    {
        if (!ok)
            throw new Exception(msg);
    }

    static void Main()
    {
        const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
        foreach (int n in new[]
        {
            144,
            192,
            256,
            320,
            400,
            480
        })
        {
            using (var l = new Layer(n))
            {
                IntPtr bits = (IntPtr)typeof(Layer).GetField("bits", priv).GetValue(l);
                Action apply = (Action)Delegate.CreateDelegate(typeof(Action), l, typeof(Layer).GetMethod("ApplyFade", priv));
                int[] sample = new int[n * n];
                for (int i = 0; i < sample.Length; i++)
                    sample[i] = unchecked((int)0xe0c88060);
                Action reset = delegate
                {
                    Marshal.Copy(sample, 0, bits, sample.Length);
                };
                Func<int, int, int> pixel = (x, y) => Marshal.ReadInt32(bits, 4 * (y * n + x));
                Func<int, int, int> alpha = (x, y) => (pixel(x, y) >> 24) & 255;
                Point mid = new Point(n / 2, n / 2);
                Need(l.Fade(mid, true, 0), "activate");
                reset();
                apply();
                Need(!l.Fade(mid, true, .01), "stationary clear aperture can use idle cadence");
                Need(pixel(mid.X, mid.Y) == 0 && pixel(mid.X + 50, mid.Y + 8) == 0, "clear core");
                int last = 0;
                for (int y = mid.Y; y < n; y++)
                {
                    int a = alpha(mid.X, y);
                    Need(a >= last && a - last < 6, "smooth");
                    last = a;
                    int c = pixel(mid.X, y);
                    Need(Math.Abs(((c >> 16) & 255) - a * 200.0 / 224) < 1 && Math.Abs(((c >> 8) & 255) - a * 128.0 / 224) < 1 && Math.Abs((c & 255) - a * 96.0 / 224) < 1, "premultiplication");
                }

                Need(alpha(0, 0) > 70 && alpha(0, 0) < 120, "dim surroundings");
                for (int i = 0; i < 4; i++)
                {
                    Point corner = new Point((i % 2) * (n - 1), (i / 2) * (n - 1));
                    Need(l.Fade(corner, true, .1 + i * .02), "corner");
                    reset();
                    apply();
                    Need(pixel(corner.X, corner.Y) == 0, "clear edge");
                }

                Need(l.Fade(new Point(-2000, 0), true, .20), "return transition");
                reset();
                apply();
                Need(alpha(n - 1, n - 1) > 0 && alpha(n - 1, n - 1) < 224, "partial recovery");
                Need(!l.Fade(new Point(-2000, 0), true, .9), "finished");
                reset();
                apply();
                Need(pixel(n - 1, n - 1) == sample[0], "complete recovery");
                l.Fade(mid, true, 1);
                Need(!l.Fade(mid, false, 1.001), "immediate off");
                reset();
                apply();
                Need(pixel(mid.X, mid.Y) == sample[0], "full opacity after disabling");
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < 200; i++)
                {
                    l.Fade(new Point(i % n, mid.Y), true, 2 + i * .02);
                    reset();
                    apply();
                }

                Console.WriteLine("{0} px passed, worst-case opaque field incl. redraw copy {1:F2} ms/frame", n, sw.Elapsed.TotalMilliseconds / 200);
            }
        }
    }
}
