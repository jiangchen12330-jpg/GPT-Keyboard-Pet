using System;
using System.Drawing;

class OcclusionCheck
{
    static void Main()
    {
        int n = 0;
        using (var a = new Art())
            foreach (int size in new[]
            {
                144,
                192,
                256,
                320,
                400,
                480
            })
                foreach (int pose in new[]
                {
                    1,
                    2,
                    3
                })
                    foreach (double t in new[]
                    {
                        0.0,
                        .65,
                        1.5,
                        2.9,
                        4.2,
                        5.8
                    })
                    {
                        using (var f = a.Frame(size, new Pose { idle = pose, idleAge = t, time = t, rest = pose == 3 ? 1 : 0 }))
                        {
                            // Side hair and the torso gap should be behind the table. Each sleeve
                            // should still have a dark outline just above the contact shadow.
                            foreach (int x in pose == 3 ? new[]
                            {
                                209,
                                1390
                            }

                            : new[]
                            {
                                310,
                                800,
                                1300
                            })
                            {
                                var c = f.GetPixel(size * x / 1600, size * 1260 / 1600);
                                if (c.A < 235 || c.R < 182 || c.R > 234 || c.B < 221)
                                    throw new Exception("desk occlusion " + pose + " " + size + " " + x + " " + c);
                            }

                            foreach (int x in new[]
                            {
                                605,
                                1000
                            })
                            {
                                int darkest = 255;
                                for (int y = size * 1280 / 1600; y <= size * 1335 / 1600; y++)
                                    darkest = Math.Min(darkest, f.GetPixel(size * x / 1600, y).G);
                                if (darkest > 165)
                                    throw new Exception("missing sleeve " + pose + " " + size + " " + x + " " + darkest);
                            }

                            n++;
                        }
                    }

        Console.WriteLine(n + " pose/size/time frames passed");
    }
}
