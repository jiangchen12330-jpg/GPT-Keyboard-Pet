using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;

class KeyCheck
{
    static void Assert(bool ok, string label)
    {
        if (!ok)
            throw new Exception(label);
    }

    static Rectangle bounds = new Rectangle(0, 0, 1000, 1000);
    static Point mid = new Point(500, 500);
    static bool Gold(Color c)
    {
        return c.R > 194 && c.G > 95 && c.R - c.B > 55 && c.G - c.B > 18;
    }

    static bool Lit(Bitmap b, double x, double y)
    {
        for (int j = -2; j <= 2; j++)
            for (int i = -3; i <= 3; i++)
                if (Gold(b.GetPixel((int)x + i, (int)y + j)))
                    return true;
        return false;
    }

    static void Main()
    {
        int count = 0, contacts = 0;
        using (var art = new Art())
        using (var sheet = new Bitmap(1360, 660))
        using (var g = Graphics.FromImage(sheet))
        {
            g.Clear(Color.FromArgb(45, 42, 63));
            foreach (bool duo in new[]
            {
                false,
                true
            })
            {
                var m = new Motion();
                m.P.duo = duo;
                m.Reset(0);
                for (int i = 0; i < 12; i++)
                {
                    double t = .4 * i;
                    m.Tap(t);
                    Finger f = duo && i % 2 == 1 ? m.P.b : m.P.a;
                    m.Step(t + .08, mid, bounds, true);
                    Assert(f.depth > .98 && f.travel == 1 && f.light == 1, "missing contact");
                    Assert(f.y == 319 && Array.IndexOf(new float[] { 318, 375, 434, 491, 548, 606 }, f.x) >= 0, "off grid");
                    // Independent calibration of the third row on the rendered base.
                    double x = 32 + (f.x + (duo ? 166 : 0)) * 1536.0 / 1254, y = 1328;
                    Assert(Math.Abs(f.X(duo) - x) < 1 && Math.Abs(f.Tip(0) - y - 12) < 1, "finger location");
                    foreach (int size in new[]
                    {
                        144,
                        192,
                        256,
                        320,
                        400,
                        480
                    })
                    {
                        using (var b = art.Frame(size, m.P))
                        {
                            Assert(Lit(b, x * size / 1600, (y + 21) * size / 1600), "missing key response " + size + " " + x);
                            count++;
                        }
                    }

                    m.Step(t + .30, mid, bounds, true);
                    Assert(f.depth == 0 && f.light == 0 && f.travel == 0, "rebound");
                }

                foreach (int rate in new[]
                {
                    2,
                    6,
                    12,
                    30
                })
                {
                    var fast = new Motion();
                    fast.P.duo = duo;
                    fast.Reset(0);
                    int sent = 0;
                    for (int step = 0; step < 360; step++)
                    {
                        double t = step / 60.0;
                        if (t < 5 && t >= sent / (double)rate)
                        {
                            fast.Tap(t);
                            sent++;
                        }

                        fast.Step(t, mid, bounds, true);
                        foreach (Finger f in new[]
                        {
                            fast.P.a,
                            fast.P.b
                        })
                        {
                            if (f.depth > .7)
                            {
                                Assert(f.light > .9 && f.travel > .97, "light out of sync");
                                contacts++;
                            }
                        }
                    }

                    Assert(fast.P.a.light + fast.P.b.light + fast.P.a.travel + fast.P.b.travel == 0, "stuck after fast typing");
                }
            }

            var demo = new Showcase(4);
            double[] times =
            {
                .01,
                .12,
                .21,
                .36,
                .61,
                .84,
                1.08,
                1.32,
                1.56,
                1.80,
                2.04,
                2.28
            };
            for (int i = 0; i < 12; i++)
                using (var b = art.Frame(800, demo.Frame(times[i])))
                    g.DrawImage(b, new Rectangle(i % 4 * 340, i / 4 * 220, 340, 220), new Rectangle(135, 466, 530, 337), GraphicsUnit.Pixel);
            sheet.Save("contacts.png", ImageFormat.Png);
        }

        Console.WriteLine("PASS rendered key contacts: " + count + "; timed contact samples: " + contacts + "; 2/6/12/30 taps per second, release verified.");
    }
}
