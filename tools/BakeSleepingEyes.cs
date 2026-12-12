using System;
using System.Drawing;
using System.Drawing.Imaging;

class BakeSleepingEyes
{
    static double Ease(double t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return t * t * (3 - 2 * t);
    }

    // Both endpoints are painted. Register the lash, iris and corners before
    // blending, so the moving lid remains a single line throughout a blink.
    sealed class SleepingEye
    {
        readonly Rectangle area;
        readonly int[] shutX, openX, shutLash, upperLid, lowerLid;
        readonly int[] shut, awake;
        static int[] Read(Bitmap image, Rectangle bounds)
        {
            using (var b = image.Clone(bounds, PixelFormat.Format32bppArgb))
            {
                int[] pixels = new int[b.Width * b.Height];
                var lockRect = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    System.Runtime.InteropServices.Marshal.Copy(lockRect.Scan0, pixels, 0, pixels.Length);
                }
                finally
                {
                    b.UnlockBits(lockRect);
                }

                return pixels;
            }
        }

        public SleepingEye(Bitmap baseArt, Bitmap openArt, bool left)
        {
            area = left ? new Rectangle(186, 429, 142, 102) : new Rectangle(331, 398, 144, 93);
            var crop = area;
            crop.Offset(-180, -385);
            shut = Read(baseArt, area);
            awake = Read(openArt, crop);
            shutX = left ? new[]
            {
                186,
                231,
                239,
                251,
                264,
                282,
                299,
                304,
                327
            }

            : new[]
            {
                331,
                366,
                375,
                388,
                402,
                418,
                435,
                446,
                474
            };
            openX = left ? new[]
            {
                186,
                209,
                220,
                234,
                252,
                272,
                291,
                302,
                327
            }

            : new[]
            {
                331,
                354,
                366,
                380,
                397,
                416,
                437,
                451,
                474
            };
            shutLash = left ? new[]
            {
                504,
                508,
                510,
                510,
                508,
                503,
                496,
                490,
                483
            }

            : new[]
            {
                463,
                465,
                464,
                462,
                458,
                454,
                447,
                439,
                430
            };
            upperLid = left ? new[]
            {
                496,
                489,
                483,
                477,
                470,
                465,
                461,
                465,
                467
            }

            : new[]
            {
                449,
                442,
                438,
                434,
                430,
                427,
                426,
                427,
                428
            };
            lowerLid = left ? new[]
            {
                497,
                491,
                496,
                501,
                505,
                504,
                495,
                469,
                468
            }

            : new[]
            {
                450,
                444,
                454,
                465,
                471,
                469,
                461,
                428,
                429
            };
        }

        static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * t;
        }

        static int Mix(int a, int b, float fraction)
        {
            uint f = (uint)(Math.Max(0, Math.Min(1, fraction)) * 256 + .5f), v = 256 - f, x = (uint)a, y = (uint)b;
            uint rb = (((x & 0xff00ffu) * v + (y & 0xff00ffu) * f + 0x800080u) >> 8) & 0xff00ffu;
            uint ga = (((x >> 8 & 0xff00ffu) * v + (y >> 8 & 0xff00ffu) * f + 0x800080u)) & 0xff00ff00u;
            return (int)(rb | ga);
        }

        int Sample(int[] picture, float x, float y)
        {
            x = Math.Max(0, Math.Min(area.Width - 1.001f, x - area.X));
            y = Math.Max(0, Math.Min(area.Height - 1.001f, y - area.Y));
            int off = (int)y * area.Width + (int)x;
            float fx = x - (int)x, fy = y - (int)y;
            return Mix(Mix(picture[off], picture[off + 1], fx), Mix(picture[off + area.Width], picture[off + area.Width + 1], fx), fy);
        }

        public Bitmap Open(int level)
        {
            float t = level / 18f;
            int w = area.Width, h = area.Height;
            var pixels = new int[w * h];
            int segment = 0;
            for (int x = 0; x < w; x++)
            {
                float xx = area.Left + x;
                while (segment < openX.Length - 2 && xx > Lerp(shutX[segment + 1], openX[segment + 1], t))
                    segment++;
                int s = segment, e = s + 1;
                float left = Lerp(shutX[s], openX[s], t), right = Lerp(shutX[e], openX[e], t);
                float u = (xx - left) / (right - left);
                float sx = Lerp(shutX[s], shutX[e], u), ox = Lerp(openX[s], openX[e], u);
                float lid = Lerp(shutLash[s], shutLash[e], u);
                float top = Lerp(upperLid[s], upperLid[e], u), bottom = Lerp(lowerLid[s], lowerLid[e], u);
                float upper = Lerp(lid, top, t), lower = Lerp(lid + 1, bottom, t);
                for (int y = 0; y < h; y++)
                {
                    float yy = area.Top + y, sy, oy;
                    if (yy < upper)
                    {
                        float v = (yy - area.Top) / (upper - area.Top);
                        sy = Lerp(area.Top, lid, v);
                        oy = Lerp(area.Top, top, v);
                    }
                    else if (yy <= lower)
                    {
                        float v = (yy - upper) / Math.Max(.1f, lower - upper);
                        sy = lid + v;
                        oy = Lerp(top, bottom, v);
                    }
                    else
                    {
                        float v = (yy - lower) / (area.Bottom - 1 - lower);
                        sy = Lerp(lid + 1, area.Bottom - 1, v);
                        oy = Lerp(bottom, area.Bottom - 1, v);
                    }

                    float edge = Math.Min(Math.Min(x, w - 1 - x), Math.Min(y, h - 1 - y));
                    int i = y * w + x;
                    pixels[i] = Mix(shut[i], Mix(Sample(shut, sx, sy), Sample(awake, ox, oy), (float)Ease(t)), (float)Ease(edge / 10));
                }
            }

            var result = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = result.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                System.Runtime.InteropServices.Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            }
            finally
            {
                result.UnlockBits(data);
            }

            return result;
        }
    }

    static void Main()
    {
        using (var idle = new Bitmap("idle.png"))
        using (var open = new Bitmap("sleep-look.png"))
        using (var atlas = new Bitmap(9 * 146, 4 * 104, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(atlas))
            {
                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                for (int side = 0; side < 2; side++)
                {
                    var eye = new SleepingEye(idle, open, side == 0);
                    for (int i = 0; i < 18; i++)
                        using (var frame = eye.Open(i + 1))
                        {
                            g.DrawImageUnscaled(frame, 1 + 146 * (i % 9), 1 + 104 * (side * 2 + i / 9));
                        }
                }
            }

            atlas.Save("sleep-frames.png", ImageFormat.Png);
        }
    }
}
