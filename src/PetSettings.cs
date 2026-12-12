using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;

// No input data belongs here. Store only display, gesture and shortcut preferences.
internal sealed class PetSettings
{
    public bool Auto, Duo, Sleep, Top, Pause, Leisure, Glance, Damaged;
    public int Size, Hotkey;
    public byte Opacity;
    public Point? Position;
    private static int Choice(Dictionary<string, int> values, string key, int fallback, params int[] choices)
    {
        int value;
        return values.TryGetValue(key, out value) && Array.IndexOf(choices, value) >= 0 ? value : fallback;
    }

    public static PetSettings Read(string[] lines)
    {
        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new PetSettings();
        foreach (string line in lines)
        {
            if (String.IsNullOrWhiteSpace(line))
                continue;
            string[] pair = line.Split('=');
            int value;
            if (pair.Length != 2 || !Int32.TryParse(pair[1], out value) || values.ContainsKey(pair[0]))
            {
                result.Damaged = true;
                continue;
            }

            values.Add(pair[0], value);
        }

        result.Size = Choice(values, "size", 256, 144, 192, 256, 320, 400, 480);
        result.Opacity = (byte)Choice(values, "opacity", 255, 255, 217, 166, 115);
        result.Hotkey = Choice(values, "hotkey", 1, 0, 1, 2, 8, 9, 10);
        int x, y;
        if (values.TryGetValue("x", out x) && values.TryGetValue("y", out y) && x >= -100000 && x <= 100000 && y >= -100000 && y <= 100000)
            result.Position = new Point(x, y);
        result.Auto = Choice(values, "auto", 1, 0, 1) == 1;
        result.Duo = Choice(values, "duo", 0, 0, 1) == 1;
        result.Sleep = Choice(values, "sleep", 1, 0, 1) == 1;
        result.Top = Choice(values, "top", 1, 0, 1) == 1;
        result.Leisure = Choice(values, "leisure", 1, 0, 1) == 1;
        result.Glance = Choice(values, "glance", 1, 0, 1) == 1;
        // A missing key after a partial write must never re-enable listening.
        int pause = Choice(values, "pause", -1, 0, 1);
        result.Damaged |= pause == -1;
        result.Pause = result.Damaged || pause != 0;
        return result;
    }

    public static void Save(string path, string[] preferences)
    {
        string folder = Path.GetDirectoryName(path);
        Directory.CreateDirectory(folder);
        string temp = Path.Combine(folder, Path.GetRandomFileName());
        try
        {
            File.WriteAllLines(temp, preferences, new UTF8Encoding(false));
            if (File.Exists(path))
                File.Replace(temp, path, null);
            else
                File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }
}
