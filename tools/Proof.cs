using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

class Proof
{
    static void Main()
    {
        using (var a = new Art())
        {
            Pose[] states =
            {
                new Pose(),
                new Pose
                {
                    duo = true
                },
                new Showcase(2).Frame(1.0),
                new Pose
                {
                    idle = 1,
                    idleAge = 1.8
                },
                new Pose
                {
                    idle = 2,
                    idleAge = 1.1
                },
                new Pose
                {
                    idle = 3,
                    rest = 1,
                    time = 2.4,
                    idleAge = 2.4
                }
            };
            states[1].a = new Finger(375, 319);
            states[1].b = new Finger(548, 319)
            {
                travel = 1,
                depth = 1,
                light = 1
            };
            using (var strip = new Bitmap(4 * 256, 256))
            using (var g = Graphics.FromImage(strip))
            {
                g.Clear(Color.FromArgb(246, 244, 250));
                var scenes = new[]
                {
                    7,
                    8,
                    9,
                    9
                };
                var times = new[]
                {
                    4.75,
                    .80,
                    .80,
                    4.75
                };
                for (int i = 0; i < scenes.Length; i++)
                {
                    using (var frame = a.Frame(256, new Showcase(scenes[i]).Frame(times[i])))
                        g.DrawImageUnscaled(frame, 256 * i, 0);
                }

                strip.Save("touch-preview.png", ImageFormat.Png);
            }

            using (var b = new Bitmap(1200, 800))
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(46, 48, 62));
                for (int i = 0; i < states.Length; i++)
                    using (var f = a.Frame(400, states[i]))
                        g.DrawImageUnscaled(f, i % 3 * 400, i / 3 * 400);
                b.Save("poses.png", ImageFormat.Png);
            }

            using (var f = a.Frame(640, states[0]))
                f.Save("portrait.png", ImageFormat.Png);
            int[] sizes =
            {
                16,
                24,
                32,
                48,
                64,
                128,
                256
            };
            byte[][] data = new byte[sizes.Length][];
            using (var fs = File.Create("pet.ico"))
            using (var w = new BinaryWriter(fs))
            {
                w.Write((short)0);
                w.Write((short)1);
                w.Write((short)sizes.Length);
                int pos = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                    using (var f = a.Frame(sizes[i], states[0]))
                    using (var m = new MemoryStream())
                    {
                        f.Save(m, ImageFormat.Png);
                        data[i] = m.ToArray();
                        w.Write((byte)sizes[i]);
                        w.Write((byte)sizes[i]);
                        w.Write((short)0);
                        w.Write((short)1);
                        w.Write((short)32);
                        w.Write(data[i].Length);
                        w.Write(pos);
                        pos += data[i].Length;
                    }

                foreach (var d in data)
                    w.Write(d);
            }
        }
    }
}
