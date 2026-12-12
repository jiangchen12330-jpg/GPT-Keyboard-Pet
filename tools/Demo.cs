using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

class Demo
{
    // Optional guide video, encoded once when packaging. The desktop pet itself
    // has no encoder dependency and the guide plays entirely offline.
    static void Video(string encoder)
    {
        const int n = 288, rate = 50;
        var info = new System.Diagnostics.ProcessStartInfo(encoder, "-hide_banner -loglevel error -y -f rawvideo -pixel_format bgra -video_size 288x288 -framerate 50 -i pipe:0 -an -c:v libx264 -preset fast -crf 19 -pix_fmt yuv420p -movflags +faststart motion-preview.mp4");
        info.UseShellExecute = false;
        info.RedirectStandardInput = true;
        info.CreateNoWindow = true;
        var demo = new Showcase(0);
        byte[] bytes = new byte[n * n * 4];
        using (var process = System.Diagnostics.Process.Start(info))
        using (var art = new Art())
        using (var clear = new Bitmap(n, n, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        using (var drawing = Graphics.FromImage(clear))
        using (var surface = new Bitmap(n, n, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        using (var backdrop = Graphics.FromImage(surface))
        {
            using (var stream = process.StandardInput.BaseStream)
            {
                for (int i = 0; i < rate * demo.Duration; i++)
                {
                    art.Paint(drawing, n, demo.Frame(i / (double)rate));
                    backdrop.Clear(System.Drawing.Color.FromArgb(245, 243, 252));
                    backdrop.DrawImageUnscaled(clear, 0, 0);
                    var bits = surface.LockBits(new Rectangle(0, 0, n, n), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    try
                    {
                        Marshal.Copy(bits.Scan0, bytes, 0, bytes.Length);
                    }
                    finally
                    {
                        surface.UnlockBits(bits);
                    }

                    stream.Write(bytes, 0, bytes.Length);
                }
            }

            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new IOException("Guide video encoding failed: " + process.ExitCode);
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--mp4")
        {
            Video(args[1]);
            return;
        }

        Console.Error.WriteLine("Usage: Demo.exe --mp4 <path-to-ffmpeg>");
        Environment.ExitCode = 1;
    }
}