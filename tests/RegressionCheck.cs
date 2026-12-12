using System;
using System.Drawing;
using System.IO;

internal static class RegressionCheck
{
    private static int count;
    private static void Check(bool ok, string message)
    {
        if (!ok)
            throw new Exception(message);
        count++;
    }

    private static void Main()
    {
        var partial = PetSettings.Read(new[] { "pause=1", "opacity=166", "hotkey=0", "auto=0", "duo=1" });
        Check(partial.Pause && partial.Hotkey == 0 && partial.Duo && !partial.Auto && partial.Opacity == 166, "independent preferences");
        Check(PetSettings.Read(new string[0]).Pause, "empty file");
        Check(PetSettings.Read(new[] { "opacity=broken", "pause=0" }).Pause, "malformed file");
        Check(PetSettings.Read(new[] { "pause=1", "pause=0" }).Pause, "duplicate pause");
        Check(PetSettings.Read(new[] { "pause=-1" }).Pause, "invalid pause");
        var invalid = PetSettings.Read(new[] { "size=9999", "hotkey=1337", "opacity=0", "x=2147483647", "y=0" });
        Check(invalid.Size == 256 && invalid.Opacity == 255 && invalid.Hotkey == 1 && !invalid.Position.HasValue, "bounded settings");
        string file = Path.Combine(Directory.GetCurrentDirectory(), Path.GetRandomFileName());
        try
        {
            PetSettings.Save(file, new[] { "pause=0" });
            Check(!PetSettings.Read(File.ReadAllLines(file)).Pause, "create");
            PetSettings.Save(file, new[] { "pause=1", "x=-200", "y=100", "hotkey=8" });
            var saved = PetSettings.Read(File.ReadAllLines(file));
            Check(saved.Pause && saved.Position == new Point(-200, 100) && saved.Hotkey == 8, "replace and restore");
        }
        finally
        {
            if (File.Exists(file))
                File.Delete(file);
        }

        var area = new Rectangle(0, 0, 1200, 900);
        var cursor = new Point(600, 450);
        var m = new Motion
        {
            Auto = true
        };
        m.Step(0, cursor, area, true);
        m.Tap(.1);
        cursor.X += 60;
        m.Step(.2, cursor, area, true);
        m.HoverHead(3, true);
        m.Step(3, cursor, area, true);
        Check(!m.P.duo, "stale typing must not switch hands");
        m.Step(64, cursor, area, true);
        cursor.X += 200;
        Check(!m.Step(64.01, cursor, area, true) && m.P.idle == 3, "sleep should not redraw faster for pointer motion");
        m.Reset(65);
        m.Step(100, cursor, area, true, false);
        Check(m.P.idle == 0 && Math.Abs(m.P.x) < .001 && Math.Abs(m.P.y) < .001, "input unavailable");
        Console.WriteLine("PASS " + count + " settings and motion regressions");
    }
}
