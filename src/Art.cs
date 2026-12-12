using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.IO;

internal sealed class Art : IDisposable
{
    // Iris textures use atlas coordinates so the original lash line and hairline
    // stay fixed as she glances towards either temple.
    sealed class GazeEye : IDisposable
    {
        readonly Rectangle rect;
        readonly Bitmap[] glances = new Bitmap[9];
        readonly Bitmap[] upward = new Bitmap[10];
        readonly Bitmap[] filtered = new Bitmap[10];
        readonly Rectangle upRect;
        RectangleF upDest;
        public GazeEye(Bitmap source, Rectangle region, float lidLeft, float lidRight, float distance, int[] outline, bool allowUp = false)
        {
            rect = region;
            upRect = new Rectangle(rect.Left - 65, rect.Top - 73, rect.Width + 111, rect.Height + 81);
            int w = rect.Width, h = rect.Height;
            using (var original = source.Clone(rect, PixelFormat.Format32bppArgb))
            {
                var area = new Rectangle(0, 0, w, h);
                var bits = original.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var pixels = new int[w * h];
                try
                {
                    System.Runtime.InteropServices.Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length);
                }
                finally
                {
                    original.UnlockBits(bits);
                }

                var lash = new int[w];
                var outer = new float[h];
                var inner = new float[h];
                for (int x = 0; x < w; x++)
                {
                    int predicted = (int)(lidLeft + (lidRight - lidLeft) * x / (w - 1)) - rect.Top;
                    int start = Math.Max(0, predicted - (w > 120 ? 15 : 9)), end = Math.Min(h - 1, predicted + (w > 120 ? 13 : 7));
                    lash[x] = predicted;
                    for (int y = start; y <= end; y++)
                    {
                        int c = pixels[y * w + x];
                        if ((c >> 16 & 255) < 93 && (c >> 8 & 255) < 72 && (c & 255) < 111)
                            lash[x] = y;
                    }
                }

                int row = 0;
                for (int y = 0; y < h; y++)
                {
                    int yy = y + rect.Top;
                    while (row + 3 < outline.Length - 3 && outline[row + 3] < yy)
                        row += 3;
                    float u = Math.Max(0, Math.Min(1, (yy - outline[row]) / (float)(outline[row + 3] - outline[row])));
                    outer[y] = outline[row + 1] * (1 - u) + outline[row + 4] * u - rect.Left;
                    inner[y] = outline[row + 2] * (1 - u) + outline[row + 5] * u - rect.Left;
                    if (yy > outline[outline.Length - 3])
                    {
                        outer[y] = w;
                        inner[y] = -1;
                    }
                }

                // Build the upward gaze once. A small lid lift lets the highlights
                // stay visible under the lash line as the two irises turn up.
                int count = glances.Length + (allowUp ? upward.Length : 0);
                for (int frame = 0; frame < count; frame++)
                {
                    bool lifting = frame >= glances.Length;
                    int phase = frame - glances.Length + 1;
                    float direction = lifting ? 0 : (frame - 4) / 4f;
                    int shiftY = lifting ? (int)Math.Round(phase * 1.42) : (int)(distance * .34f);
                    int shiftX = lifting ? (int)Math.Round(phase * .35 * (rect.X < 600 ? 1 : -1)) : (int)Math.Round(direction * distance);
                    var framePixels = (int[])pixels.Clone();
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                        {
                            if (y <= lash[x])
                                continue;
                            int fromX = x - shiftX;
                            if (fromX < 0 || fromX >= w)
                                continue;
                            int fromY = Math.Min(h - 1, Math.Max(lash[fromX] + 2, y + shiftY));
                            if (fromX >= outer[fromY] && fromX <= inner[fromY])
                                framePixels[y * w + x] = pixels[fromY * w + fromX];
                            else if (x >= outer[y] && x <= inner[y])
                                framePixels[y * w + x] = unchecked((int)0xfffff1e8);
                        }

                    var bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                    bits = bitmap.LockBits(area, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        System.Runtime.InteropServices.Marshal.Copy(framePixels, 0, bits.Scan0, framePixels.Length);
                    }
                    finally
                    {
                        bitmap.UnlockBits(bits);
                    }

                    if (lifting)
                    {
                        using (bitmap)
                            upward[phase - 1] = LiftLid(source, bitmap, phase / (double)upward.Length);
                    }
                    else
                        glances[frame] = bitmap;
                }
            }
        }

        Bitmap LiftLid(Bitmap source, Bitmap iris, double u)
        {
            var result = source.Clone(upRect, PixelFormat.Format32bppArgb);
            int w = result.Width, h = result.Height;
            using (var g = Graphics.FromImage(result))
                g.DrawImageUnscaled(iris, rect.Left - upRect.Left, rect.Top - upRect.Top);
            var data = result.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                var input = new int[w*h];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, input, 0, input.Length);
                var output = (int[])input.Clone();
                bool left = rect.X < 600;
                for (int x = 0; x < w; x++)
                {
                    double px = x + upRect.Left;
                    double side = (px - (left ? 461 : 804)) / 127;
                    double raise = 13 * u * Ease((1 - Math.Abs(side)) / .7);
                    if (raise < .01) continue;
                    double line = (left ? 750 - 33 * side : 687 - 8 * side) + 12 * side * side;
                    for (int y = 0; y < h; y++)
                    {
                        double d = y + upRect.Top - line;
                        double fade = d < 0 ? Ease((d + 61) / 32) : Ease((94 - d) / 78);
                        int sy = y + (int)Math.Round(raise * fade);
                        if (sy > y && sy < h)
                            output[y*w+x] = input[sy*w+x];
                    }
                }
                System.Runtime.InteropServices.Marshal.Copy(output, 0, data.Scan0, output.Length);
            }
            finally { result.UnlockBits(data); }
            return result;
        }

        // Align the prefiltered patch with the exact pixel grid of the head.
        // Leave a margin for the bicubic filter so it never samples the border.
        public void PrepareUp(Bitmap head)
        {
            float kx = head.Width / 1254f, ky = head.Height / 1242f;
            int x = (int)Math.Ceiling((upRect.Left + 6) * kx);
            int y = (int)Math.Ceiling((upRect.Top + 6) * ky);
            int w = (int)Math.Floor((upRect.Right - 6) * kx) - x;
            int h = (int)Math.Floor((upRect.Bottom - 6) * ky) - y;
            upDest = new RectangleF(x / kx, y / ky, w / kx, h / ky);
            for (int i = 0; i < upward.Length; ++i)
            {
                Free(filtered[i]);
                filtered[i] = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(filtered[i]))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(upward[i], new RectangleF(0, 0, w, h),
                        new RectangleF(upDest.X - upRect.X, upDest.Y - upRect.Y, upDest.Width, upDest.Height), GraphicsUnit.Pixel);
                }
            }
        }

        public void LookUp(Graphics g, double amount)
        {
            int index = Math.Min(upward.Length, (int)Math.Round(amount * upward.Length));
            if (index > 0)
                g.DrawImage(filtered[index-1], upDest);
        }

        public void Draw(Graphics g, float direction, float amount)
        {
            if (amount < .02f)
                return;
            int index = Math.Max(0, Math.Min(8, (int)Math.Round(4 + 4 * direction * amount)));
            using (var attributes = new ImageAttributes())
            {
                var colors = new ColorMatrix();
                colors.Matrix33 = amount;
                attributes.SetColorMatrix(colors);
                g.DrawImage(glances[index], rect, 0, 0, rect.Width, rect.Height, GraphicsUnit.Pixel, attributes);
            }
        }

        public void Dispose()
        {
            foreach (var bitmap in filtered)
                Free(bitmap);
            foreach (var bitmap in upward)
                if (bitmap != null)
                    bitmap.Dispose();
            foreach (var bitmap in glances)
                if (bitmap != null)
                    bitmap.Dispose();
        }
    }

    // The two eye sequences are baked from the original painted eyelids.
    // Independent tiny textures avoid sampling neighbouring cells at small sizes.
    sealed class SleepingEye : IDisposable
    {
        readonly Rectangle area;
        readonly Bitmap[] frames = new Bitmap[18];
        public SleepingEye(Bitmap atlas, int side)
        {
            area = side == 0 ? new Rectangle(186, 429, 142, 102) : new Rectangle(331, 398, 144, 93);
            for (int i = 0; i < frames.Length; i++)
            {
                var source = new Rectangle(1 + 146 * (i % 9), 1 + 104 * (side * 2 + i / 9), area.Width, area.Height);
                frames[i] = atlas.Clone(source, PixelFormat.Format32bppPArgb);
            }
        }

        public void Draw(Graphics g, double amount)
        {
            int level = Math.Max(0, Math.Min(frames.Length, (int)Math.Round(amount * frames.Length)));
            if (level > 0)
                g.DrawImage(frames[level - 1], area);
        }

        public void Dispose()
        {
            foreach (var bitmap in frames)
                bitmap.Dispose();
        }
    }

    readonly SleepingEye[] sleepingEyes;
    // Independent painted layers keep the skull rigid about the neck. All eye
    // artwork and occlusion fills are baked by BakeDrinkingLayers.py.
    sealed class CuriousDrink : IDisposable
    {
        static readonly Rectangle entire = new Rectangle(0, 0, 619, 608);
        static readonly Rectangle fore = new Rectangle(115, 395, 400, 206);
        static readonly Rectangle patch = new Rectangle(179, 247, 271, 156);
        readonly Bitmap atlas;
        Bitmap head, front;
        readonly Bitmap[, ] eyes = new Bitmap[9, 5];
        readonly ImageAttributes[] dissolve = new ImageAttributes[16];
        public CuriousDrink()
        {
            atlas = Asset("drinkLayers");
            for (int i = 1; i < dissolve.Length; i++)
            {
                var colors = new ColorMatrix();
                colors.Matrix33 = i / 16f;
                var attributes = new ImageAttributes();
                attributes.SetColorMatrix(colors);
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                dissolve[i] = attributes;
            }
        }

        Bitmap Filter(Rectangle tile, double scale)
        {
            // Isolate the tile before filtering, so adjacent tiles never bleed into it.
            using (var art = atlas.Clone(tile, PixelFormat.Format32bppPArgb))
                return Part(art, new Rectangle(Point.Empty, art.Size), scale);
        }

        public void Prepare(int size)
        {
            double scale = Math.Min(1, 1.12 * size * 1270 / (1600 * 619));
            Free(head);
            Free(front);
            head = Filter(entire, scale);
            front = Filter(new Rectangle(new Point(622, 0), fore.Size), scale);
            for (int phase = 1; phase < 9; phase++)
                for (int dir = 0; dir < 5; dir++)
                {
                    Free(eyes[phase, dir]);
                    var tile = new Rectangle(new Point(patch.Width * dir, 610 + phase * patch.Height), patch.Size);
                    eyes[phase, dir] = Filter(tile, scale);
                }
        }

        public void Draw(Graphics g, Pose p, float response, float breath, float swallow)
        {
            var fixedBody = g.Save();
            g.TranslateTransform(7, 634);
            var neck = g.Save();
            float direction = double.IsNaN(p.drinkAim) ? GlanceDirection(p) : (float)p.drinkAim;
            float tilt = (float)Math.Max(-1, Math.Min(1, .10 + .85 * direction + .13 * p.lean));
            g.TranslateTransform(311, 445 + (1 - response) * (.72f * breath + 1.75f * swallow));
            g.RotateTransform(6.25f * tilt * response);
            g.TranslateTransform(-311, -445);
            g.DrawImage(head, entire);
            if (response > 0)
            {
                float phase = Math.Min(8, response * 8);
                int basePhase = (int)phase, dir = Math.Max(0, Math.Min(4, (int)Math.Round(2 + 2 * direction)));
                if (basePhase > 0)
                    g.DrawImage(eyes[basePhase, dir], patch);
                int mix = (int)Math.Round((phase - basePhase) * 16);
                if (basePhase < 8 && mix > 0)
                {
                    Bitmap next = eyes[basePhase + 1, dir];
                    if (mix == 16)
                        g.DrawImage(next, patch);
                    else
                        g.DrawImage(next, patch, 0, 0, next.Width, next.Height, GraphicsUnit.Pixel, dissolve[mix]);
                }
            }

            IdleBlush(g, 234, 409, 396, 401, (float)p.blush);
            g.Restore(neck);
            g.DrawImage(front, fore);
            g.Restore(fixedBody);
        }

        public void Dispose()
        {
            atlas.Dispose();
            Free(head);
            Free(front);
            foreach (var eye in eyes)
                if (eye != null)
                    eye.Dispose();
            foreach (var attr in dissolve)
                if (attr != null)
                    attr.Dispose();
        }
    }

    readonly CuriousDrink curiousDrink;
    readonly Bitmap face, props, idles;
    readonly GazeEye[] workEyes, idleEyes;
    Bitmap portrait, desk, centerDesk, left, right, mouse, sleeping, gazing;
    readonly Bitmap[] leisureTables = new Bitmap[4];
    readonly Bitmap[] sleeves = new Bitmap[4];
    static readonly Rectangle[] sleeveBounds =
    {
        Rectangle.Empty,
        new Rectangle(766, 535, 369, 74),
        new Rectangle(124, 1162, 416, 78),
        new Rectangle(92, 535, 469, 74)
    };
    int resolution;
    static Color C(int r, int g, int b)
    {
        return Color.FromArgb(r, g, b);
    }

    static Bitmap Asset(string key)
    {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(key))
        using (var i = new Bitmap(s))
            return new Bitmap(i);
    }

    public Art()
    {
        face = Asset("bust");
        props = Asset("props");
        idles = Asset("idle");
        curiousDrink = new CuriousDrink();
        using (var eyeArt = Asset("sleepFrames"))
            sleepingEyes = new[]
            {
                new SleepingEye(eyeArt, 0),
                new SleepingEye(eyeArt, 1)
            };
        for (int i = 1; i <= 3; i++)
            sleeves[i] = SleeveLayer(i);
        workEyes = new[]
        {
            new GazeEye(face, new Rectangle(391, 730, 195, 179), 789, 742, 14, new[] { 730, 414, 549, 751, 412, 554, 775, 410, 562, 803, 411, 566, 825, 414, 565, 846, 421, 561, 863, 430, 553, 879, 443, 536, 887, 455, 522, 892, 469, 503, 894, 480, 491 }, true),
            new GazeEye(face, new Rectangle(705, 680, 180, 181), 722, 713, 11, new[] { 680, 727, 857, 712, 725, 865, 735, 722, 872, 760, 722, 875, 778, 724, 875, 800, 731, 870, 816, 738, 862, 832, 752, 847, 841, 765, 831, 846, 784, 815, 847, 792, 806 }, true)
        };
        idleEyes = new[]
        {
            new GazeEye(idles, new Rectangle(832, 319, 93, 90), 359, 328, 6, new[] { 319, 847, 903, 337, 846, 913, 352, 845, 917, 367, 845, 918, 380, 849, 915, 391, 855, 907, 397, 863, 899, 401, 874, 889 }),
            new GazeEye(idles, new Rectangle(977, 301, 88, 87), 318, 316, 5, new[] { 301, 987, 1048, 322, 987, 1055, 334, 986, 1058, 346, 987, 1059, 356, 991, 1056, 367, 998, 1049, 372, 1004, 1043, 377, 1016, 1032 })
        };
    }

    static void Free(Bitmap b)
    {
        if (b != null)
            b.Dispose();
    }

    void Clear()
    {
        Free(portrait);
        Free(desk);
        Free(centerDesk);
        Free(left);
        Free(right);
        Free(mouse);
        Free(sleeping);
        Free(gazing);
        foreach (var table in leisureTables)
            Free(table);
    }

    public void Dispose()
    {
        Clear();
        face.Dispose();
        props.Dispose();
        idles.Dispose();
        foreach (var f in sleeves)
            Free(f);
        foreach (var e in workEyes)
            e.Dispose();
        foreach (var e in idleEyes)
            e.Dispose();
        foreach (var e in sleepingEyes)
            e.Dispose();
        if (curiousDrink != null)
            curiousDrink.Dispose();
    }

    static Bitmap Part(Bitmap src, Rectangle rect, double k)
    {
        int w = Math.Max(1, (int)(rect.Width * k)), h = Math.Max(1, (int)(rect.Height * k));
        var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, new Rectangle(0, 0, w, h), rect, GraphicsUnit.Pixel);
        }

        return b;
    }

    static Bitmap IdlePart(Bitmap src, Rectangle r, double k)
    {
        // Discard near-transparent background specks. Keep the soft antialiased edges.
        var b = Part(src, r, k);
        var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            int[] pixels = new int[b.Width * b.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            for (int i = 0; i < pixels.Length; i++)
                if (((uint)pixels[i] >> 24) < 10)
                    pixels[i] = 0;
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        }
        finally
        {
            b.UnlockBits(data);
        }

        return b;
    }

    void Prepare(int size)
    {
        if (size == resolution)
            return;
        Clear();
        resolution = size;
        curiousDrink.Prepare(size);
        double k = Math.Min(1.0, Math.Max(.29, size / 970.0));
        portrait = Part(face, new Rectangle(0, 0, 1254, 1242), k);
        foreach (var eye in workEyes)
            eye.PrepareUp(portrait);
        desk = Part(props, new Rectangle(0, 186, 1254, 361), k * 1.14);
        double ik = Math.Min(1, k * 2.05);
        sleeping = IdlePart(idles, new Rectangle(0, 73, 650, 537), ik);
        gazing = IdlePart(idles, new Rectangle(650, 4, 604, 606), ik);
        using (var centered = new Bitmap(1254, 361, PixelFormat.Format32bppPArgb))
        {
            using (var g = Graphics.FromImage(centered))
            {
                g.DrawImageUnscaled(props, 0, -186);
                g.TranslateTransform(0, -186);
                var board = new Point[]
                {
                    new Point(136, 220),
                    new Point(775, 220),
                    new Point(799, 246),
                    new Point(846, 392),
                    new Point(846, 430),
                    new Point(827, 447),
                    new Point(90, 447),
                    new Point(77, 430),
                    new Point(77, 390),
                    new Point(122, 240)
                };
                using (var fill = new SolidBrush(C(224, 204, 251)))
                    g.FillPolygon(fill, board);
                g.Flush();
                using (var clearDesk = Part(centered, new Rectangle(0, 0, 1254, 361), k * 1.14))
                {
                    using (var surface = Graphics.FromImage(clearDesk))
                    {
                        surface.SmoothingMode = SmoothingMode.AntiAlias;
                        surface.ScaleTransform(clearDesk.Width / 1254f, clearDesk.Height / 361f);
                        surface.TranslateTransform(0, -186);
                        using (var path = new GraphicsPath())
                        {
                            path.AddLine(156, 216, 1098, 216);
                            path.AddBezier(1098, 216, 1129, 216, 1143, 224, 1153, 250);
                            path.AddLine(1153, 250, 1216, 407);
                            path.AddBezier(1216, 407, 1228, 439, 1195, 453, 1165, 453);
                            path.AddLine(1165, 453, 89, 453);
                            path.AddBezier(89, 453, 53, 453, 25, 437, 38, 407);
                            path.AddLine(38, 407, 100, 250);
                            path.AddBezier(100, 250, 110, 224, 130, 216, 156, 216);
                            using (var wash = new LinearGradientBrush(new Point(0, 216), new Point(0, 454), C(222, 202, 250), C(225, 205, 252)))
                                surface.FillPath(wash, path);
                        }
                    }

                    for (int pose = 1; pose <= 3; pose++)
                        leisureTables[pose] = TableWithShadows(clearDesk, pose);
                }

                using (var path = new GraphicsPath())
                {
                    path.AddPolygon(board);
                    g.TranslateTransform(166, 0);
                    g.SetClip(path);
                    g.DrawImageUnscaled(props, 0, 0);
                }
            }

            centerDesk = Part(centered, new Rectangle(0, 0, 1254, 361), k * 1.14);
        }

        left = Part(props, new Rectangle(10, 680, 365, 474), k);
        right = Part(props, new Rectangle(420, 680, 382, 474), k);
        mouse = Part(props, new Rectangle(850, 678, 395, 548), k);
        desk = BakeDesk(desk, size);
        centerDesk = BakeDesk(centerDesk, size);
        for (int i = 1; i <= 3; i++)
            leisureTables[i] = BakeDesk(leisureTables[i], size);
    }

    // Cache the static desktop strip once at the exact size used by the window.
    static Bitmap BakeDesk(Bitmap source, int width)
    {
        using (var result = new Bitmap(width, width, PixelFormat.Format32bppPArgb))
        {
            using (source)
            using (var g = Graphics.FromImage(result))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.ScaleTransform(width / 1600f, width / 1600f);
                g.DrawImage(source, 32, 1180, 1536, 402);
            }

            int start = width * 7 / 10;
            return result.Clone(new Rectangle(0, start, width, width - start), PixelFormat.Format32bppPArgb);
        }
    }

    static void DrawDesk(Graphics g, Bitmap b)
    {
        var s = g.Save();
        g.ResetTransform();
        g.DrawImageUnscaled(b, 0, b.Width - b.Height);
        g.Restore(s);
    }

    static void Curve(Graphics g, Color col, float w, params float[] a)
    {
        using (var p = new Pen(col, w))
        {
            p.StartCap = p.EndCap = LineCap.Round;
            g.DrawBezier(p, a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7]);
        }
    }

    static void Dot(Graphics g, Color col, float x, float y, float r)
    {
        using (var b = new SolidBrush(col))
            g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r);
    }

    static void Star(Graphics g, float x, float y, float r, Color color)
    {
        PointF[] a = new PointF[8];
        for (int i = 0; i < 8; i++)
        {
            double t = i * Math.PI / 4, rad = (i % 2 == 0 ? 1 : .34) * r;
            a[i] = new PointF(x + (float)(Math.Cos(t) * rad), y + (float)(Math.Sin(t) * rad));
        }

        using (var b = new SolidBrush(color))
            g.FillPolygon(b, a);
        using (var p = new Pen(C(102, 71, 128), 4))
            g.DrawPolygon(p, a);
    }

    static double Ease(double t)
    {
        t = Math.Min(1, Math.Max(0, t));
        return t * t * (3 - 2 * t);
    }

    static void Heart(Graphics g, float x, float y, float size, float angle, float squash, int alpha, int tint)
    {
        if (alpha < 2 || size < .04)
            return;
        var state = g.Save();
        g.TranslateTransform(x, y);
        g.RotateTransform(angle);
        g.ScaleTransform(size * (1 + squash), size * (1 - squash));
        using (var p = new GraphicsPath())
        {
            p.AddBezier(0, 40, -15, 28, -55, 5, -45, -23);
            p.AddBezier(-45, -23, -38, -46, -12, -46, 0, -23);
            p.AddBezier(0, -23, 17, -48, 44, -44, 46, -18);
            p.AddBezier(46, -18, 49, 7, 18, 32, 0, 40);
            Color top = tint == 0 ? C(255, 194, 212) : tint == 1 ? C(255, 222, 238) : C(238, 209, 255);
            Color bottom = tint == 0 ? C(250, 102, 155) : tint == 1 ? C(254, 144, 190) : C(189, 134, 242);
            using (var pen = new Pen(Color.FromArgb(alpha, 255, 242, 255), 11))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawPath(pen, p);
            }

            using (var b = new LinearGradientBrush(new Point(0, -45), new Point(0, 45), Color.FromArgb(alpha, top), Color.FromArgb(alpha, bottom)))
                g.FillPath(b, p);
            using (var pen = new Pen(Color.FromArgb(alpha, 111, 57, 116), 5))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawPath(pen, p);
            }

            Curve(g, Color.FromArgb(alpha, 255, 255, 255), 7, -31, -13, -31, -19, -27, -24, -21, -25);
        }

        g.Restore(state);
    }

    static void Affection(Graphics g, Pose p)
    {
        for (int n = 0; n < p.pats.Count; n++)
        {
            int batch = p.patNumber - p.pats.Count + n;
            for (int j = 0; j < 5; j++)
            {
                double age = p.time - p.pats[n] - j * .145, life = 1.86 - .035 * j, u = age / life;
                if (u <= 0 || u >= 1)
                    continue;
                int side = ((j + batch) % 2 == 0) ? -1 : 1;
                double seed = batch * 2.13 + j * 2.5, sw = Math.Sin(seed + u * 5.6);
                double reach = 1 - Math.Exp(-5 * u), pop = 1 - Math.Exp(-age * 12) * Math.Cos(age * 17);
                double x = 800 + side * (505 + reach * (139 + 43 * Math.Cos(seed)) + sw * 44);
                double y = 665 + j * 34 + 17 * Math.Sin(seed) - u * (516 + j * 24) - reach * 48;
                double size = (j < 2 ? 1.32 : j == 4 ? .76 : .96) * pop * (1 - .24 * u);
                Heart(g, (float)x, (float)y, (float)size, (float)(side * (15 + 17 * sw)), (float)(.21 * Math.Exp(-age * 8) * Math.Cos(age * 21)), (int)(255 * Ease(age / .1) * Ease((1 - u) / .34)), j == 4 ? 2 : j % 2);
            }
        }
    }

    static void Snooze(Graphics g, Pose p)
    {
        // Five offset phases make a continuous trail even after hours of idle time.
        for (int i = 0; i < 5; i++)
        {
            double u = (p.idleAge / 3.8 + i * .2) % 1;
            int a = (int)(255 * Ease((p.rest - .34) / .56) * Ease(u / .13) * Ease((1 - u) / .18));
            if (a < 2)
                continue;
            var s = g.Save();
            g.TranslateTransform((float)(1374 + 100 * u + 49 * Math.Sin(u * 7.4)), (float)(715 - 632 * u));
            g.RotateTransform((float)(-9 + 15 * Math.Sin(u * 8)));
            float k = (float)(.58 + .61 * u);
            g.ScaleTransform(k, k);
            using (var path = new GraphicsPath())
            {
                // Rounded hand-lettered z with a light rim, visible on dark and light wallpaper.
                path.AddBezier(-33, -34, -13, -38, 12, -34, 33, -37);
                path.AddBezier(33, -37, 17, -17, -16, 13, -34, 34);
                path.AddBezier(-34, 34, -8, 33, 14, 30, 37, 35);
                foreach (int w in new[]
                {
                    39,
                    31,
                    16
                })
                    using (var pen = new Pen(Color.FromArgb(a, w == 39 ? C(254, 246, 255) : w == 31 ? C(77, 53, 122) : C(222, 207, 255)), w))
                    {
                        pen.LineJoin = LineJoin.Round;
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        g.DrawPath(pen, path);
                    }
            }

            g.Restore(s);
        }
    }

    static void Blush(Graphics g, float x, float y, float love)
    {
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(x - 64, y - 34, 128, 68);
            using (var b = new PathGradientBrush(path))
            {
                b.CenterColor = Color.FromArgb((int)(120 * love), 255, 107, 150);
                b.SurroundColors = new[]
                {
                    Color.FromArgb(0, 255, 152, 178)
                };
                g.FillPath(b, path);
            }
        }
    }

    static float GlanceDirection(Pose pose)
    {
        return (float)Math.Max(-1, Math.Min(1, (pose.touchX - 800) / 340.0));
    }

    static void IdleBlush(Graphics g, float leftX, float leftY, float rightX, float rightY, float level)
    {
        if (level < .03f)
            return;
        var state = g.Save();
        g.ScaleTransform(.52f, .52f);
        Blush(g, leftX / .52f, leftY / .52f, level);
        Blush(g, rightX / .52f, rightY / .52f, level);
        g.Restore(state);
    }

    static void PettingHand(Graphics g, Pose pose)
    {
        float weight = (float)Ease(pose.hand);
        if (weight < .012f)
            return;
        int alpha = (int)Math.Round(255 * weight);
        Color ink = Color.FromArgb(alpha, 68, 44, 84);
        var state = g.Save();
        // The index fingertip is (0,0). Every size and angle uses this pivot, so
        // the inked tip stays at the pointer throughout the press and release.
        g.TranslateTransform((float)pose.touchX, (float)pose.touchY);
        g.RotateTransform(-43f + 4f * (float)pose.lean + 3f * (1 - weight));
        float scale = 1.16f * (.9f + .10f * weight);
        g.ScaleTransform(scale, scale);
        using (var shadow = new GraphicsPath())
        {
            shadow.AddEllipse(-13, -3, 41, 30);
            using (var b = new PathGradientBrush(shadow))
            {
                b.CenterColor = Color.FromArgb((int)(54 * weight), 72, 44, 97);
                b.SurroundColors = new[]
                {
                    Color.FromArgb(0, 72, 44, 97)
                };
                g.FillPath(b, shadow);
            }
        }

        using (var palm = new GraphicsPath())
        {
            // A relaxed right hand seen from the back. The index pad touches first;
            // the middle, ring and little fingers each curl a little further inward.
            palm.AddBezier(0, 0, 8, 0, 12, 7, 13, 16);
            palm.AddBezier(13, 16, 15, 27, 15, 39, 17, 49);
            palm.AddBezier(17, 49, 17, 38, 17, 27, 20, 21);
            palm.AddBezier(20, 21, 25, 10, 38, 13, 41, 25);
            palm.AddBezier(41, 25, 44, 34, 43, 43, 44, 53);
            palm.AddBezier(44, 53, 45, 46, 44, 40, 48, 36);
            palm.AddBezier(48, 36, 53, 29, 64, 32, 67, 42);
            palm.AddBezier(67, 42, 69, 49, 68, 59, 69, 65);
            palm.AddBezier(69, 65, 70, 58, 72, 53, 78, 53);
            palm.AddBezier(78, 53, 87, 52, 91, 61, 90, 73);
            palm.AddBezier(90, 73, 89, 88, 87, 101, 81, 113);
            palm.AddBezier(81, 113, 75, 124, 71, 132, 70, 143);
            palm.AddBezier(70, 143, 54, 151, 27, 149, 12, 139);
            palm.AddBezier(12, 139, 11, 127, 4, 122, -4, 115);
            palm.AddBezier(-4, 115, -18, 103, -31, 87, -36, 74);
            palm.AddBezier(-36, 74, -41, 60, -32, 52, -23, 56);
            palm.AddBezier(-23, 56, -17, 59, -12, 70, -7, 74);
            palm.AddBezier(-7, 74, -5, 60, -9, 39, -10, 22);
            palm.AddBezier(-10, 22, -12, 10, -10, 1, 0, 0);
            palm.CloseFigure();
            using (var skin = new LinearGradientBrush(new Point(-20, 0), new Point(60, 149), Color.FromArgb(alpha, 255, 246, 237), Color.FromArgb(alpha, 249, 207, 191)))
            using (var pen = new Pen(ink, 5.2f))
            {
                pen.LineJoin = LineJoin.Round;
                g.FillPath(skin, palm);
                g.DrawPath(pen, palm);
            }

            Curve(g, Color.FromArgb(alpha, 235, 179, 166), 2.5f, -4, 80, 2, 77, 2, 72, 1, 68);
            Curve(g, Color.FromArgb((int)(196 * weight), 255, 250, 244), 3.7f, -5, 15, -5, 11, -4, 7, -1, 6);
            Curve(g, Color.FromArgb((int)(177 * weight), 255, 250, 244), 3.2f, 23, 28, 23, 24, 24, 21, 27, 21);
        }

        using (var cuff = new GraphicsPath())
        {
            cuff.AddBezier(9, 118, 25, 127, 57, 131, 77, 122);
            cuff.AddBezier(77, 122, 85, 120, 89, 126, 88, 135);
            cuff.AddBezier(88, 135, 94, 143, 94, 153, 87, 157);
            cuff.AddBezier(87, 157, 88, 165, 81, 172, 69, 173);
            cuff.AddBezier(69, 173, 45, 179, 16, 175, 1, 165);
            cuff.AddBezier(1, 165, -6, 161, -7, 152, -3, 148);
            cuff.AddBezier(-3, 148, -8, 140, -5, 129, 0, 126);
            cuff.AddBezier(0, 126, 0, 120, 3, 116, 9, 118);
            cuff.CloseFigure();
            using (var cloth = new LinearGradientBrush(new Point(25, 118), new Point(61, 174), Color.FromArgb(alpha, 255, 250, 255), Color.FromArgb(alpha, 191, 166, 227)))
            using (var pen = new Pen(ink, 5.4f))
            {
                pen.LineJoin = LineJoin.Round;
                g.FillPath(cloth, cuff);
                g.DrawPath(pen, cuff);
            }

            Curve(g, Color.FromArgb(alpha, 156, 125, 192), 3.8f, 3, 127, 24, 138, 58, 141, 82, 132);
            var gem = new[]
            {
                new PointF(44, 143),
                new PointF(53, 153),
                new PointF(44, 163),
                new PointF(36, 153)
            };
            using (var b = new SolidBrush(Color.FromArgb(alpha, 218, 199, 247)))
            using (var pen = new Pen(Color.FromArgb(alpha, 103, 77, 138), 2.9f))
            {
                g.FillPolygon(b, gem);
                g.DrawPolygon(pen, gem);
            }
        }

        g.Restore(state);
    }

    static void TouchHeart(Graphics g, Pose p)
    {
        double u = p.heart;
        if (u <= 0 || u >= 1)
            return;
        float side = p.heartX < 800 ? -1 : 1;
        float x = (float)Math.Max(80, Math.Min(1510, p.heartX + side * (40 + 88 * u) + 18 * Math.Sin(u * 5.2)));
        float y = (float)Math.Max(66, p.heartY - 16 - 208 * u);
        float pop = (float)(1 - Math.Exp(-u * 14) * Math.Cos(u * 19));
        Heart(g, x, y, pop * (1.12f - .17f * (float)u), side * (11 + 9 * (float)Math.Sin(u * 4)), .14f * (1 - pop), (int)(255 * Ease(u / .12) * Ease((1 - u) / .32)), 0);
    }

    // Animated eyelid shapes are drawn in the coordinate space of the unchanged portrait.
    static void Lids(Graphics g, bool happy)
    {
        var ink = C(55, 35, 75);
        var skin = C(255, 242, 233);
        using (var b = new SolidBrush(skin))
        using (var p = new GraphicsPath())
        {
            p.AddBezier(366, 784, 400, 751, 484, 717, 547, 720);
            p.AddLine(547, 720, 581, 773);
            p.AddBezier(581, 773, 595, 841, 566, 919, 475, 904);
            p.AddBezier(475, 904, 405, 898, 376, 853, 366, 784);
            g.FillPath(b, p);
            p.Reset();
            p.AddBezier(704, 684, 770, 671, 848, 671, 905, 681);
            p.AddLine(905, 681, 895, 781);
            p.AddBezier(895, 781, 864, 892, 705, 870, 711, 781);
            p.AddLine(711, 781, 704, 684);
            g.FillPath(b, p);
        }

        // Hair falls just outside each outer corner.
        using (var b = new SolidBrush(C(233, 227, 255)))
            g.FillPolygon(b, new PointF[] { new PointF(335, 780), new PointF(377, 760), new PointF(383, 820), new PointF(341, 812) });
        Curve(g, C(81, 62, 115), 7, 367, 737, 369, 788, 382, 838, 406, 868);
        if (happy)
        {
            Curve(g, ink, 19, 394, 826, 431, 766, 506, 758, 549, 789);
            Curve(g, ink, 19, 732, 756, 773, 707, 848, 703, 880, 740);
        }
        else
        {
            Curve(g, ink, 18, 392, 809, 441, 839, 510, 806, 548, 783);
            Curve(g, ink, 18, 733, 761, 778, 777, 849, 754, 883, 728);
        }

        Curve(g, ink, 10, 395, happy ? 824 : 810, 388, 818, 382, 814, 372, 810);
        Curve(g, ink, 10, 877, happy ? 737 : 732, 889, 736, 895, 730, 900, 723);
    }

    static void Arm(Graphics g, Bitmap b, float w, float h, float px, float py, float ex, float ey, float sx, float sy, float tx, float ty, bool flip)
    {
        var state = g.Save();
        double dx = tx - sx, dy = ty - sy, ax = (ex - px) * (flip ? -1 : 1), ay = ey - py;
        double a = Math.Atan2(dy, dx) - Math.Atan2(ay, ax);
        float len = (float)Math.Sqrt((dx * dx + dy * dy) / (ax * ax + ay * ay));
        // Keep the cuff width stable as the elbow extends along the length of the sleeve.
        float scale = Math.Max(.60f, Math.Min(1.15f, len));
        g.TranslateTransform(tx, ty);
        g.RotateTransform((float)((a + Math.Atan2(ay, ax)) * 180 / Math.PI));
        g.ScaleTransform(scale, .82f);
        g.RotateTransform((float)(-Math.Atan2(ay, ax) * 180 / Math.PI));
        g.ScaleTransform(flip ? -1 : 1, 1);
        g.DrawImage(b, -ex, -ey, w, h);
        g.Restore(state);
    }

    // Coordinates on the original idle atlas. Only these sleeve and hand contours
    // cross the back edge of the desk. Hair and clothing stay behind that edge.
    static GraphicsPath Forearms(int pose)
    {
        var q = new GraphicsPath();
        if (pose == 1)
        {
            q.AddBezier(797, 528, 790, 539, 796, 548, 793, 557);
            q.AddBezier(793, 557, 788, 570, 784, 585, 798, 594);
            q.AddBezier(798, 594, 810, 604, 843, 600, 879, 600);
            q.AddBezier(879, 600, 929, 602, 940, 574, 924, 542);
            q.AddLine(924, 542, 918, 528);
            q.CloseFigure();
            q.StartFigure();
            q.AddBezier(988, 528, 986, 544, 974, 558, 979, 578);
            q.AddBezier(979, 578, 984, 603, 1013, 601, 1043, 601);
            q.AddBezier(1043, 601, 1094, 603, 1118, 598, 1112, 570);
            q.AddBezier(1112, 570, 1108, 555, 1115, 544, 1105, 528);
            q.CloseFigure();
        }
        else if (pose == 2)
        {
            q.AddBezier(159, 1154, 158, 1165, 157, 1177, 158, 1186);
            q.AddBezier(158, 1186, 145, 1200, 144, 1219, 161, 1225);
            q.AddBezier(161, 1225, 185, 1232, 224, 1228, 251, 1228);
            q.AddBezier(251, 1228, 286, 1228, 300, 1199, 275, 1170);
            q.AddLine(275, 1170, 280, 1154);
            q.CloseFigure();
            q.StartFigure();
            q.AddBezier(379, 1154, 389, 1172, 371, 1177, 370, 1196);
            q.AddBezier(370, 1196, 367, 1224, 389, 1232, 422, 1230);
            q.AddBezier(422, 1230, 496, 1231, 523, 1232, 516, 1204);
            q.AddBezier(516, 1204, 515, 1190, 505, 1188, 504, 1177);
            q.AddLine(504, 1177, 502, 1154);
            q.CloseFigure();
        }
        else
        {
            q.AddBezier(127, 528, 118, 539, 109, 567, 108, 580);
            q.AddBezier(108, 580, 105, 603, 144, 603, 190, 597);
            q.AddBezier(190, 597, 233, 602, 246, 595, 260, 592);
            q.AddBezier(260, 592, 293, 605, 320, 602, 337, 590);
            q.AddBezier(337, 590, 354, 605, 393, 604, 415, 592);
            q.AddBezier(415, 592, 448, 605, 468, 594, 479, 594);
            q.AddBezier(479, 594, 518, 601, 549, 596, 548, 566);
            q.AddBezier(548, 566, 549, 552, 541, 539, 535, 528);
            q.CloseFigure();
        }

        return q;
    }

    static void Contact(Graphics g, float x, float y, float w, float h, int alpha)
    {
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(x - w / 2, y - h / 2, w, h);
            using (var b = new PathGradientBrush(path))
            {
                b.CenterColor = Color.FromArgb(alpha, 78, 47, 121);
                b.SurroundColors = new[]
                {
                    Color.FromArgb(0, 105, 71, 144)
                };
                g.FillPath(b, path);
            }
        }
    }

    static Bitmap TableWithShadows(Bitmap clearDesk, int pose)
    {
        var table = clearDesk.Clone(new Rectangle(Point.Empty, clearDesk.Size), PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(table))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(table.Width / 1536f, table.Height / 402f);
            g.TranslateTransform(-32, -1180);
            int contact = pose == 3 ? 1314 : pose == 2 ? 1302 : 1310;
            if (pose == 3)
            {
                Contact(g, 810, contact - 10, 1110, 104, 78);
                Contact(g, 811, contact - 2, 943, 38, 104);
            }
            else
                foreach (float x in pose == 2 ? new[]
                {
                    599f,
                    1038f
                }

                : new[]
                {
                    605f,
                    988f
                })
                {
                    Contact(g, x, contact - 10, 422, 96, 83);
                    Contact(g, x, contact - 3, 304, 40, 112);
                }
        }

        return table;
    }

    Bitmap SleeveLayer(int pose)
    {
        var r = sleeveBounds[pose];
        using (var high = new Bitmap(r.Width * 3, r.Height * 3, PixelFormat.Format32bppPArgb))
        {
            using (var g = Graphics.FromImage(high))
            using (var path = Forearms(pose))
            using (var ink = new Pen(C(56, 36, 82), 2.15f))
            using (var texture = new TextureBrush(idles))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(3, 3);
                g.TranslateTransform(-r.X, -r.Y);
                ink.LineJoin = LineJoin.Round;
                g.FillPath(texture, path);
                g.DrawPath(ink, path);
            }

            return Part(high, new Rectangle(0, 0, high.Width, high.Height), 1.0 / 3);
        }
    }

    void Leisure(Graphics g, Pose p)
    {
        bool sleep = p.idle == 3, sip = p.idle == 2;
        float t = (float)p.idleAge;
        float look = (float)p.look, hand = (float)p.hand, peek = (float)p.peek;
        float sipResponse = sip ? Math.Min(1, Math.Max(Math.Max(look, peek), hand * .9f)) : 0;
        float breath = (float)Math.Sin(t * (sleep ? 1.57 : 1.95));
        float swallow = sip ? (1 - Math.Max(look, hand)) * (float)Math.Pow(Math.Max(0, Math.Sin(t * 2.7 - .45)), 4) : 0;
        Bitmap sprite = sleep ? sleeping : gazing;
        var cell = sleep ? new Rectangle(0, 73, 650, 537) : sip ? new Rectangle(7, 634, 619, 608) : new Rectangle(650, 4, 604, 606);
        float width = sleep ? 1380 : sip ? 1270 : 1256;
        float height = sip ? 1252 : (sleep ? 1136 : 1252) + breath * (sleep ? 13 : 7);
        float drift = sleep || sip ? 0 : 24 * (1 - Math.Max(hand, look)) * (float)Math.Sin(t * .93);
        if (!sip)
            drift += (float)p.lean * (sleep ? 93 : 115) + look * GlanceDirection(p) * 22;
        float sx = width / cell.Width, sy = height / cell.Height;
        float baseY = sleep ? 598 : sip ? 1226 : 598, contact = sleep ? 1314 : sip ? 1302 : 1310;
        // Shear is expressed in atlas pixels, while drift is a screen-space offset.
        float shear = -drift / cell.Height, dx = 800 - width / 2 - cell.Left * sx - shear * baseY, dy = contact - baseY * sy;
        using (var transform = new Matrix(sx, 0, shear, sy, dx, dy))
        {
            var s = g.Save();
            g.MultiplyTransform(transform);
            if (sleep && p.tuck > .01)
                g.TranslateTransform(0, (float)(p.tuck * 11));
            if (sip)
                curiousDrink.Draw(g, p, sipResponse, breath, swallow);
            else
                g.DrawImage(sprite, cell);
            if (sleep && peek > .025f)
            {
                sleepingEyes[p.peekSide < 0 ? 0 : 1].Draw(g, peek);
            }
            else if (p.idle == 1 && look > .02f)
            {
                foreach (var eye in idleEyes)
                    eye.Draw(g, GlanceDirection(p), look);
            }

            if (sleep)
                IdleBlush(g, 267, 516, 408, 484, (float)p.blush * .77f);
            else if (!sip)
                IdleBlush(g, 869, 406, 1033, 398, (float)p.blush);
            g.Restore(s);
            DrawDesk(g, leisureTables[p.idle]);
            s = g.Save();
            g.MultiplyTransform(transform);
            g.DrawImage(sleeves[p.idle], sleeveBounds[p.idle]);
            g.Restore(s);
        }

        if (sleep)
        {
            Snooze(g, p);
            return;
        }

        if (sip)
        {
            // Little wisps rise beside the cup, away from her eyes.
            for (int i = 0; i < 2; i++)
            {
                float u = (t * .48f + .5f * i) % 1, xx = 795 + drift * .35f + u * 19 + 9 * (float)Math.Sin(7 * u + i), yy = contact - 189 * sy - u * 70;
                int a = (int)(149 * Math.Sin(Math.PI * u) * (1 - sipResponse));
                Curve(g, Color.FromArgb(a / 2, 122, 93, 171), 16, xx, yy, xx + 32, yy - 19, xx - 21, yy - 36, xx + 6, yy - 62);
                Curve(g, Color.FromArgb(a, 255, 255, 255), 9, xx, yy, xx + 32, yy - 19, xx - 21, yy - 36, xx + 6, yy - 62);
            }
        }
        else
        {
            for (int i = 0; i < 3; i++)
            {
                double u = (t + 4.9 - i * .45) % 4.9;
                float pop = (float)(Ease(u / .24) * Ease((3.05 - u) / .58));
                if (pop < .02)
                    continue;
                float x = 1355 + i * 63, y = 295 - i * 28 + 8 * (float)Math.Sin(2 * t + i);
                Dot(g, Color.FromArgb((int)(255 * pop), 83, 63, 117), x, y, 23 * pop);
                Dot(g, Color.FromArgb((int)(255 * pop), 249, 239, 255), x, y, 15 * pop);
            }
        }
    }

    public void Paint(Graphics g, int width, Pose p)
    {
        Prepare(width);
        g.ResetTransform();
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.ScaleTransform(width / 1600f, width / 1600f);
        if (p.idle != 0)
            Leisure(g, p);
        else
        {
            float mx = (float)p.x, my = (float)p.y, t = (float)p.time, press = (float)p.down, tap = p.a.depth, tap2 = p.b.depth, rest = (float)p.rest, love = (float)p.love;
            float touchLook = (float)p.look, hand = (float)p.hand, lean = (float)p.lean;
            float bob = (float)Math.Sin(t * 2.2) * 5 + rest * (30 + 9 * (float)Math.Sin(t * 1.62)) + (tap + tap2) * 6 + press * 5 - love * 15 + touchLook * 16 - hand * 12;
            float tilt = mx * 2.6f + (1 - hand) * (float)Math.Sin(t * .72) * .35f + rest * 3 - love * 3.1f + lean * 4.8f + GlanceDirection(p) * touchLook * 1.8f;
            float lift = (float)p.lift;
            var head = g.Save();
            g.TranslateTransform(800 + mx * 20 * (1 - lift), 1105 + bob + my * 10 * (1 - lift) - lift * 25);
            g.RotateTransform(tilt * (1 - lift) + lift * 1.65f);
            g.TranslateTransform(-627, -1045);
            g.DrawImage(portrait, 0, 0, 1254, 1242);
            bool enjoying = hand > .6f && p.peek < .28 || p.blush > .78 && p.look < .5;
            if (p.blink || rest > .75 || love > .22 || enjoying)
                Lids(g, love > .22 || enjoying);
            else if (touchLook > .02f)
                foreach (var eye in workEyes)
                    eye.Draw(g, GlanceDirection(p), touchLook);
            else if (p.glance > .01)
                foreach (var eye in workEyes)
                    eye.LookUp(g, p.glance);
            float cheek = Math.Max(love, (float)p.blush);
            if (cheek > .02)
            {
                Blush(g, 475, 872, cheek);
                Blush(g, 838, 819, cheek);
            }

            g.Restore(head);
            DrawDesk(g, p.duo ? centerDesk : desk);
            float lx = p.a.X(p.duo), ly = p.a.Tip(rest);
            float rx = p.duo ? p.b.X(true) : 1250 + mx * 85, ry = p.duo ? p.b.Tip(rest) : 1391 + my * 34 + press * 24;
            using (var shadow = new SolidBrush(Color.FromArgb(47, 58, 34, 101)))
            {
                g.FillEllipse(shadow, lx - 103, p.a.Y - 7, 140, 24);
                g.FillEllipse(shadow, rx - (p.duo ? 36 : 96), p.duo ? p.b.Y - 7 : ry + 65, p.duo ? 140 : 192, 26);
            }

            KeyCap(g, p.a, p.duo);
            if (p.duo)
                KeyCap(g, p.b, true);
            Arm(g, left, 365, 474, 112, 93, 298, 448, (p.duo ? 540 : 519) + mx * 12 + (lx - 645) * .17f, 1103 + bob * .48f, lx, ly, false);
            if (p.duo)
                Arm(g, right, 382, 474, 260, 91, 58, 447, 1060 + mx * 12 + (rx - 932) * .17f, 1106 + bob * .48f, rx, ry, false);
            else
                Arm(g, mouse, 395, 548, 280, 88, 120, 448, 1025 + mx * 21, 1128 + bob, rx, ry, true);
            if (press > .05)
            {
                float a = p.right ? 1 : -1;
                Star(g, rx + a * 107, ry - 14, 24 + press * 18, C(255, 226, 142));
            }

            if (Math.Abs(p.wheel) > .04)
            {
                float sign = Math.Sign(p.wheel), u = (float)Math.Abs(p.wheel);
                for (int j = 0; j < 2; j++)
                {
                    float yy = ry - sign * (50 + 55 * j + (1 - u) * 70);
                    using (var pen = new Pen(C(97, 66, 158), 11))
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        g.DrawLines(pen, new PointF[] { new PointF(rx + 125, yy + sign * 20), new PointF(rx + 155, yy - sign * 9), new PointF(rx + 185, yy + sign * 20) });
                    }
                }
            }

            Affection(g, p);
        }

        PettingHand(g, p);
        TouchHeart(g, p);
        if (p.paused)
        {
            using (var b = new SolidBrush(C(98, 74, 139)))
            {
                g.FillRectangle(b, 1425, 347, 21, 78);
                g.FillRectangle(b, 1465, 347, 21, 78);
            }
        }

        if (p.tick > 0)
        {
            using (var pen = new Pen(C(252, 194, 69), 10))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLine(pen, 152, 1519, 152 + 1296 * (float)p.tick, 1519);
            }
        }

        if (p.notice != null)
        {
            using (var plate = Round(462, 1403, 676, 142, 70))
            using (var b = new SolidBrush(Color.FromArgb(238, 67, 46, 99)))
                g.FillPath(b, plate);
            using (var f = new Font("Microsoft YaHei", 83, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            })
                g.DrawString(p.notice, f, Brushes.White, new RectangleF(462, 1403, 676, 142), sf);
        }
        else if (p.remind)
        {
            using (var b = new SolidBrush(C(62, 42, 99)))
                g.FillRectangle(b, 153, 1325, 1294, 204);
            using (var f = new Font("Microsoft YaHei", 100, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            })
                g.DrawString("休息一下吧", f, Brushes.White, new RectangleF(153, 1325, 1294, 204), sf);
        }
    }

    static GraphicsPath Round(float x, float y, float w, float h, float d)
    {
        var p = new GraphicsPath();
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void KeyCap(Graphics g, Finger f, bool duo)
    {
        if (f.light <= .005)
            return;
        float x = f.X(duo), y = f.Y, w = f.y < 300 ? 64 : 68, drop = 9 * f.depth;
        int a = (int)(255 * f.light);
        using (var halo = new GraphicsPath())
        {
            halo.AddEllipse(x - 85, y - 49, 170, 119);
            using (var b = new PathGradientBrush(halo))
            {
                b.CenterColor = Color.FromArgb(a, 255, 189, 43);
                b.SurroundColors = new[]
                {
                    Color.FromArgb(0, 255, 214, 82)
                };
                g.FillPath(b, halo);
            }
        }

        using (var well = Round(x - w / 2, y - 16, w, 46, 14))
        using (var top = Round(x - w / 2 + 3, y - 14 + drop, w - 6, 30, 12))
        using (var baseBrush = new SolidBrush(Color.FromArgb(a, 87, 51, 116)))
        using (var edge = Round(x - w / 2 + 2, y - 14 + drop, w - 4, 42 - drop, 12))
        using (var side = new SolidBrush(Color.FromArgb(a, 240, 140, 46)))
        using (var faceBrush = new SolidBrush(Color.FromArgb(a, 255, 226, 99)))
        using (var line = new Pen(Color.FromArgb(a, 255, 252, 191), 4))
        {
            g.FillPath(baseBrush, well);
            g.FillPath(side, edge);
            g.FillPath(faceBrush, top);
            g.DrawPath(line, top);
        }

        Curve(g, Color.FromArgb(a, 255, 248, 167), 5, x - 19, y + 24, x - 9, y + 24, x + 9, y + 24, x + 19, y + 24);
    }

    public Bitmap Frame(int n, Pose p)
    {
        var b = new Bitmap(n, n, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b))
            Paint(g, n, p);
        return b;
    }
}
