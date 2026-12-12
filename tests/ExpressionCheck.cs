using System;
using System.Drawing;

class ExpressionCheck
{
    static int Difference(Color a, Color b)
    {
        return Math.Abs(a.A - b.A) + Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
    }

    static int DifferentPixels(Bitmap a, Bitmap b, float left, float top, float right, float bottom)
    {
        int count = 0, n = a.Width;
        for (int y = (int)(n * top); y < (int)(n * bottom); y++)
            for (int x = (int)(n * left); x < (int)(n * right); x++)
                if (Difference(a.GetPixel(x, y), b.GetPixel(x, y)) > 35)
                    count++;
        return count;
    }

    static Pose Facing(int idle, int side, double peek)
    {
        return new Pose
        {
            idle = idle,
            idleAge = 1.4,
            time = 1.4,
            rest = idle == 3 ? 1 : 0,
            look = 1,
            peek = peek,
            peekSide = side,
            touchX = 800 + side * 360,
            touchY = 490
        };
    }

    static double CrownCenter(Bitmap frame)
    {
        int size = frame.Width, hits = 0;
        double total = 0;
        for (int y = size / 8; y < size / 3; y++)
            for (int x = 0; x < size; x++)
                if (frame.GetPixel(x, y).A > 190)
                {
                    total += x;
                    hits++;
                }

        return total / hits;
    }

    static PointF Screen(double x, double y, int size)
    {
        return new PointF((float)((165 + x * 1270 / 619) * size / 1600), (float)((1302 + (y - 592) * 1252 / 608) * size / 1600));
    }

    static void Unmoved(Bitmap left, Bitmap right, Rectangle source, string name)
    {
        int size = left.Width, count = 0;
        PointF a = Screen(source.Left, source.Top, size), b = Screen(source.Right, source.Bottom, size);
        for (int y = (int)Math.Ceiling(a.Y); y < (int)b.Y; y++)
            for (int x = (int)Math.Ceiling(a.X); x < (int)b.X; x++)
            {
                if (left.GetPixel(x, y).ToArgb() != right.GetPixel(x, y).ToArgb())
                    throw new Exception(name + " moved at " + size + " px, pixel " + x + "," + y);
                count++;
            }

        if (count < 4)
            throw new Exception("Empty foreground sample: " + name);
    }

    static Point Locate(Bitmap neutral, Bitmap tilted, PointF painted, double angle)
    {
        int size = neutral.Width;
        PointF pivot = Screen(311, 445, size);
        double r = angle * Math.PI / 180, dx = painted.X - pivot.X, dy = painted.Y - pivot.Y;
        int px = (int)Math.Round(pivot.X + Math.Cos(r) * dx - Math.Sin(r) * dy);
        int py = (int)Math.Round(pivot.Y + Math.Sin(r) * dx + Math.Cos(r) * dy);
        int cx = (int)Math.Round(painted.X), cy = (int)Math.Round(painted.Y);
        int radius = Math.Max(3, (int)Math.Round(size * .015));
        int search = Math.Max(4, (int)Math.Round(size * .026));
        long best = long.MaxValue;
        Point hit = new Point();
        for (int y = py - search; y <= py + search; y++)
            for (int x = px - search; x <= px + search; x++)
            {
                long cost = 0;
                for (int j = -radius; j <= radius; j++)
                    for (int i = -radius; i <= radius; i++)
                    {
                        int ix = x + (int)Math.Round(Math.Cos(r) * i - Math.Sin(r) * j);
                        int iy = y + (int)Math.Round(Math.Sin(r) * i + Math.Cos(r) * j);
                        cost += Difference(neutral.GetPixel(cx + i, cy + j), tilted.GetPixel(ix, iy));
                    }

                if (cost < best)
                {
                    best = cost;
                    hit = new Point(x, y);
                }
            }

        return hit;
    }

    static double Distance(PointF a, PointF b)
    {
        double x = a.X - b.X, y = a.Y - b.Y;
        return Math.Sqrt(x * x + y * y);
    }

    static double Rigid(Bitmap neutral, Bitmap left, Bitmap right)
    {
        int size = neutral.Width;
        var marks = new[]
        {
            Screen(143, 97, size),
            Screen(488, 257, size),
            Screen(496, 422, size),
            Screen(134, 389, size)
        };
        var l = new Point[marks.Length];
        var r = new Point[marks.Length];
        for (int i = 0; i < marks.Length; i++)
        {
            l[i] = Locate(neutral, left, marks[i], -5.3);
            r[i] = Locate(neutral, right, marks[i], 5.9);
            marks[i] = new PointF((float)Math.Round(marks[i].X), (float)Math.Round(marks[i].Y));
        }

        double worst = 0;
        for (int i = 0; i < marks.Length; i++)
            for (int j = 0; j < i; j++)
            {
                double expected = Distance(marks[i], marks[j]);
                worst = Math.Max(worst, Math.Max(Math.Abs(Distance(l[i], l[j]) - expected), Math.Abs(Distance(r[i], r[j]) - expected)));
            }

        return worst;
    }

    static void Main()
    {
        using (var art = new Art())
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
                foreach (int side in new[]
                {
                    -1,
                    1
                })
                {
                    using (var shut = art.Frame(size, Facing(3, side, 0)))
                    using (var open = art.Frame(size, Facing(3, side, .9)))
                    {
                        int left = DifferentPixels(shut, open, .32f, .57f, .49f, .72f);
                        int right = DifferentPixels(shut, open, .53f, .54f, .69f, .70f);
                        int changed = side < 0 ? left : right, still = side < 0 ? right : left;
                        if (changed < size / 10 || still != 0)
                            throw new Exception("Sleep side " + side + ", " + size + "px, changed=" + changed + ", other=" + still);
                    }
                }

                using (var neutral = art.Frame(size, new Pose { idle = 2, idleAge = 1.4 }))
                using (var left = art.Frame(size, Facing(2, -1, .9)))
                using (var right = art.Frame(size, Facing(2, 1, .9)))
                {
                    int upper = DifferentPixels(left, right, .25f, .22f, .75f, .55f);
                    // Exact interior pixels. Rear hair visible around the cup is free to turn.
                    Unmoved(left, right, new Rectangle(290, 414, 49, 10), "painted rim");
                    Unmoved(left, right, new Rectangle(274, 429, 74, 84), "cup and printed star");
                    Unmoved(left, right, new Rectangle(230, 464, 18, 24), "left fingers");
                    Unmoved(left, right, new Rectangle(387, 471, 17, 22), "right fingers");
                    Unmoved(left, right, new Rectangle(180, 542, 72, 32), "left elbow");
                    Unmoved(left, right, new Rectangle(394, 544, 64, 33), "right elbow");
                    double shapeError = Rigid(neutral, left, right);
                    Console.WriteLine("Drink " + size + " px: rigid landmark error " + shapeError.ToString("F2") + " px");
                    if (CrownCenter(right) - CrownCenter(left) < size * .03 || upper < size || shapeError > 2.25)
                        throw new Exception("Sip " + size + "px changed head=" + upper + ", rigid landmark error=" + shapeError);
                }
            }

        Console.WriteLine("PASS: sleeping eyes, rigid head rotation and identical cup, fingers and elbows at six display sizes.");
    }
}
