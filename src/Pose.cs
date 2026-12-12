using System;

// Key centres measured on the original keyboard sprite, in its own coordinates.
internal sealed class Finger
{
    public float x, y, travel, depth, light;
    public Finger(float a, float b)
    {
        x = a;
        y = b;
    }

    public float X(bool duo)
    {
        return 32 + (x + (duo ? 166 : 0)) * 1536 / 1254;
    }

    public float Y
    {
        get
        {
            return 1180 + (y - 186) * 402 / 361;
        }
    }

    public float Tip(float rest)
    {
        return Y - 38 * (1 - travel) * (1 - rest) + depth * 9 + 3;
    }
}

internal sealed class Pose
{
    public double look, touchX, touchY, lean, hand, blush, peek, tuck, heart, heartX, heartY;
    public double glance, lift;
    public double drinkAim = double.NaN;
    public int peekSide;
    public int idle; // 0 work, 1 daydream, 2 sip, 3 asleep
    public double idleAge;
    public string notice;
    public Finger a = new Finger(434, 319), b = new Finger(548, 319);
    public readonly System.Collections.Generic.List<double> pats = new System.Collections.Generic.List<double>();
    public int patNumber;
    public double time, x, y, down, wheel, love, rest, tick;
    public bool blink, duo, right, paused, remind;
}
