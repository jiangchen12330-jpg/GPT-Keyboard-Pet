using System;
using System.Drawing;

// Move above a real key first, then compress it, release it and lift.
// A single queued strike keeps fast repeats rhythmic without trailing the user.
internal sealed class Stroke
{
    static readonly Point[] single =
    {
        new Point(491, 319),
        new Point(548, 319),
        new Point(491, 319),
        new Point(434, 319),
        new Point(491, 319),
        new Point(434, 319)
    };
    static readonly Point[] left =
    {
        new Point(375, 319),
        new Point(318, 319),
        new Point(375, 319),
        new Point(434, 319)
    };
    static readonly Point[] right =
    {
        new Point(548, 319),
        new Point(491, 319),
        new Point(548, 319),
        new Point(606, 319)
    };
    readonly Finger f;
    readonly Point[] keys;
    double start = -10;
    float fromX, fromY;
    Point to;
    int index;
    bool again;
    public Stroke(Finger finger, bool duo, bool second)
    {
        f = finger;
        keys = second ? right : duo ? left : single;
        to = keys[0];
        fromX = f.x = to.X;
        fromY = f.y = to.Y;
        f.travel = f.depth = f.light = 0;
    }

    static float S(double a)
    {
        a = Math.Min(1, Math.Max(0, a));
        return (float)(a * a * (3 - 2 * a));
    }

    void Begin(double t)
    {
        start = t;
        fromX = f.x;
        fromY = f.y;
        to = keys[index];
        index = (index + 1) % keys.Length;
        again = false;
    }

    public void Strike(double t)
    {
        Update(t);
        if (t - start < .166)
            again = true;
        else
            Begin(t);
    }

    public void Update(double t)
    {
        if (again && t - start >= .166)
        {
            // Input may arrive during the previous lateral move, then a slow draw can
            // span its whole release. The queued stroke starts at the completed key.
            f.x = to.X;
            f.y = to.Y;
            Begin(start + .166);
        }

        double u = t - start;
        float slide = S(u / .046);
        f.x = fromX + (to.X - fromX) * slide;
        f.y = fromY + (to.Y - fromY) * slide;
        f.travel = S(u / .055) * (1 - S((u - .113) / .054));
        f.depth = S((u - .050) / .019) * (1 - S((u - .096) / .021));
        f.light = S((u - .047) / .013) * (1 - S((u - .124) / .105));
    }
}

// A typing run has one chance at its first real pause. The timer is monotonic.
// There is no per-key history, and switching modes never resets the cooldown.
internal sealed class PauseGlance
{
    const double RunSeconds = 5, MaxGap = 1.2, Pause = 1.6, Cooldown = 300;
    const int MinTaps = 12;
    readonly Func<bool> choose;
    double first, last, started, eligibleAfter, returning, eyeAtReturn, headAtReturn;
    int count;
    bool playing, easingOut;
    public PauseGlance(Func<bool> decide)
    {
        var random = new Random();
        choose = decide ?? (() => random.Next(3) == 0);
    }

    static double Ease(double x)
    {
        x = Math.Max(0, Math.Min(1, x));
        return x * x * (3 - 2 * x);
    }

    public static void Sample(Pose pose, double age)
    {
        // Eyes lead the head, and settle a little earlier on the way back.
        pose.glance = Ease(age / .19) * (1 - Ease((age - .74) / .29));
        pose.lift = Ease((age - .055) / .30) * (1 - Ease((age - .81) / .39));
        if (pose.glance > .01 || pose.lift > .02)
            pose.blink = false;
    }

    public void Clear(Pose pose)
    {
        count = 0;
        playing = easingOut = false;
        pose.glance = pose.lift = 0;
    }

    public void Tap(double t, Pose pose)
    {
        if (playing)
        {
            playing = false;
            returning = t;
            eyeAtReturn = pose.glance;
            headAtReturn = pose.lift;
            easingOut = true;
        }
        if (count == 0 || t - last > MaxGap + 1e-8 || t < last)
        {
            first = t;
            count = 0;
        }
        last = t;
        count = Math.Min(MinTaps, count + 1);
    }

    public bool Step(double t, Pose pose)
    {
        if (easingOut)
        {
            pose.glance = eyeAtReturn * (1 - Ease((t - returning) / .065));
            pose.lift = headAtReturn * (1 - Ease((t - returning) / .11));
            easingOut = t - returning < .11;
            if (easingOut)
                return true;
        }
        if (count > 0 && t - last >= Pause - 1e-8)
        {
            bool valid = count >= MinTaps && last - first >= RunSeconds - 1e-8 &&
                         t - last <= Pause + .45 + 1e-8 && t >= eligibleAfter;
            count = 0;
            if (valid && choose())
            {
                started = t;
                eligibleAfter = t + Cooldown;
                playing = true;
            }
        }
        if (!playing)
            return false;
        Sample(pose, t - started);
        playing = t - started < 1.2;
        return playing;
    }
}

internal sealed class Motion
{
    public readonly Pose P = new Pose();
    public bool Auto, Leisure = true;
    public bool GlanceEnabled = true;
    readonly PauseGlance pauseGlance;
    Point typingOrigin;
    double lastTap = -100;
    bool typingIntent, overHead, headPressed, rubbing;
    int contactPose, patCount;
    double contactQuiet, lastPat = -100, responseStart = -100, responseUntil = -100, rubStart = -100;
    double contactX = 800, contactY = 450, lastRubX, lastRubY, rubDistance, heartStart = -100;
    bool holdingClock;
    int aimedSide = 1;
    double eyeChange = -100, eyeBeforeChange;
    double gazeStamp, gazeTarget;
    double last, activity, clickUntil = -1, wheelUntil = -1, blinksAt = 3.3;
    int seq, held, sign;
    Point lastPoint;
    bool moved, duo;
    Stroke a, b;
    public Motion() : this(null) { }

    internal Motion(Func<bool> decide)
    {
        pauseGlance = new PauseGlance(decide);
        Hands();
        P.drinkAim = 0;
    }

    public void CancelGlance()
    {
        pauseGlance.Clear(P);
    }

    void Hands()
    {
        duo = P.duo;
        seq = 0;
        a = new Stroke(P.a, duo, false);
        b = new Stroke(P.b, duo, true);
    }

    static double Mix(double a, double b, double k)
    {
        return a + (b - a) * k;
    }

    static double Clamp(double x)
    {
        return Math.Min(1, Math.Max(0, x));
    }

    static double Hit(double t, double end)
    {
        return Clamp((end - t) / .090);
    }

    public void Wake(double t)
    {
        UpdateIdleClock(t);
        if (holdingClock)
        {
            contactPose = 0;
            contactQuiet = 0;
        }

        activity = t;
        P.rest = 0;
        P.idle = 0;
        P.idleAge = 0;
    }

    public void TakeOverIdle(double t, Pose shown)
    {
        CancelGlance();
        CancelTouch(t);
        double age = Math.Max(0, shown.idleAge);
        if (shown.idle == 2)
            age = Math.Min(age, 5.999);
        double entered = shown.idle == 3 ? 55 : shown.idle == 2 ? 30 : 12;
        activity = t - entered - age;
        last = t;
        typingIntent = false;
        P.idle = shown.idle;
        P.idleAge = shown.idleAge;
        P.rest = shown.rest;
        P.peek = shown.peek;
        aimedSide = P.peekSide = shown.peekSide;
        P.look = shown.look;
        P.lean = shown.lean;
        P.blush = shown.blush;
        P.tuck = shown.tuck;
        P.hand = shown.hand;
        contactX = P.touchX = shown.touchX;
        contactY = P.touchY = shown.touchY;
        P.drinkAim = double.IsNaN(shown.drinkAim) ? 0 : shown.drinkAim;
        gazeStamp = t;
        gazeTarget = P.drinkAim;
        if (shown.heart > 0 && shown.heart < 1)
        {
            heartStart = t - shown.heart * 1.42;
            P.heart = shown.heart;
            P.heartX = shown.heartX;
            P.heartY = shown.heartY;
        }
    }

    public void MouseMode(double t)
    {
        CancelTouch(t);
        typingIntent = false;
        UseMouse(t);
    }

    void UseMouse(double t)
    {
        CancelGlance();
        Wake(t);
        if (Auto && P.duo)
        {
            P.duo = false;
            Hands();
        }
    }

    public void HoverHead(double t, bool over)
    {
        overHead = over;
        if (t - lastTap > 1.1)
            typingIntent = false;
        if (over && typingIntent && Auto && P.idle == 0 && !P.duo)
        {
            P.duo = true;
            Hands();
        }
    }

    void AdvanceGaze(double t)
    {
        double seconds = Math.Max(0, t - gazeStamp);
        if (seconds > 0 && P.drinkAim != gazeTarget)
            P.drinkAim = Mix(P.drinkAim, gazeTarget, 1 - Math.Exp(-seconds / .12));
        gazeStamp = t;
    }

    void Aim(double t, double x, double y)
    {
        AdvanceGaze(t);
        contactX = x;
        contactY = y;
        gazeTarget = Math.Min(1, Math.Max(-1, (x - 800) / 340));
        int side = x < 800 ? -1 : 1;
        if (side == aimedSide && P.peekSide != 0)
            return;
        aimedSide = side;
        if (P.idle == 3 && P.peekSide != 0 && P.peekSide != side && P.peek > .04)
        {
            eyeChange = t;
            eyeBeforeChange = P.peek;
        }
        else
        {
            eyeChange = -100;
            P.peekSide = side;
        }
    }

    public void HeadPress(double t, double x, double y)
    {
        CancelGlance();
        HoverHead(t, true);
        UpdateIdleClock(t);
        headPressed = true;
        rubbing = false;
        contactPose = P.idle;
        contactQuiet = Math.Max(0, t - activity);
        if (contactPose == 0)
        {
            activity = t;
            contactQuiet = 0;
        }

        holdingClock = true;
        if (contactPose == 2)
            P.idleAge = Math.Max(0, contactQuiet % 90 - 30);
        Aim(t, x, y);
    }

    public void ShortPat(double t, double x, double y)
    {
        if (!headPressed || rubbing)
            return;
        Aim(t, x, y);
        headPressed = false;
        patCount = t - lastPat <= .55 ? Math.Min(4, patCount + 1) : 1;
        lastPat = responseStart = t;
        responseUntil = t + (patCount == 1 ? 1.25 : 1.65);
        if (patCount >= 3)
            Heart(t);
    }

    public void RubStart(double t, double x, double y)
    {
        if (!headPressed || rubbing)
            return;
        rubbing = true;
        rubStart = t;
        rubDistance = 0;
        lastPat = -100;
        patCount = 0;
        Aim(t, x, y);
        lastRubX = x;
        lastRubY = y;
    }

    public void RubMove(double t, double x, double y)
    {
        if (!rubbing)
            return;
        double dx = x - lastRubX, dy = y - lastRubY;
        rubDistance += Math.Sqrt(dx * dx + dy * dy);
        Aim(t, x, y);
        lastRubX = x;
        lastRubY = y;
        if (t - rubStart > .42 && rubDistance >= 250)
        {
            Heart(t);
            rubDistance = 0;
        }
    }

    void Heart(double t)
    {
        if (t - heartStart < 1.55)
            return;
        heartStart = t;
        P.heartX = contactX;
        P.heartY = contactY;
    }

    public void RubEnd(double t)
    {
        if (!rubbing)
            return;
        rubbing = headPressed = false;
        patCount = 0;
        lastPat = -100;
        responseStart = t;
        responseUntil = t + 1.30;
    }

    public void CancelTouch(double t)
    {
        UpdateIdleClock(t);
        holdingClock = false;
        eyeChange = -100;
        P.peekSide = aimedSide;
        headPressed = rubbing = overHead = false;
        patCount = 0;
        lastPat = responseStart = responseUntil = heartStart = -100;
        P.look = P.peek = P.hand = P.lean = P.blush = P.heart = P.tuck = 0;
        P.drinkAim = gazeTarget = 0;
        gazeStamp = t;
    }

    bool TouchActive(double t)
    {
        return headPressed || t < responseUntil;
    }

    void UpdateIdleClock(double t)
    {
        if (!holdingClock)
            return;
        // On the first tick after release the freeze ends at the scheduled instant,
        // even if this frame arrives much later.
        double frozenThrough = headPressed ? t : Math.Min(t, responseUntil);
        activity = frozenThrough - contactQuiet;
        if (!headPressed && t >= responseUntil)
            holdingClock = false;
    }

    void Face(double t, double dt)
    {
        bool response = t >= responseStart && t < responseUntil;
        double envelope = response ? Clamp((responseUntil - t) / .42) : 0;
        double look = 0, peek = 0, blush = 0, tuck = 0, lean = 0;
        if (rubbing)
        {
            double age = t - rubStart;
            look = 1;
            peek = .86 * Clamp(1 - (age - .27) / .45);
            blush = .40 * Clamp((age - .28) / .62);
            lean = (contactX - 800) / 500;
            tuck = .32 * Clamp(age);
        }
        else if (response)
        {
            look = envelope;
            peek = (patCount <= 1 ? .84 : .96) * envelope;
            blush = patCount >= 2 ? Math.Min(.94, .48 + .2 * (patCount - 2)) * envelope : 0;
            tuck = (patCount >= 3 ? .83 : patCount == 2 ? .24 : .07) * envelope;
            lean = (contactX - 800) / 580 * (patCount >= 2 ? .67 : .24) * envelope;
            if (patCount == 0)
            {
                blush = .31 * envelope;
                tuck = .22 * envelope;
            }
        }

        // A press can arrive immediately after a long UI pause. Ease from that
        // actual event, not from the last rendered frame before the press.
        if (rubbing)
            dt = Math.Min(dt, Math.Max(0, t - rubStart));
        else if (response)
            dt = Math.Min(dt, Math.Max(0, t - responseStart));
        double follow = 1 - Math.Exp(-dt * 14), ease = 1 - Math.Exp(-dt * 8);
        if (!TouchActive(t) && gazeTarget != 0)
        {
            AdvanceGaze(Math.Max(gazeStamp, Math.Min(t, responseUntil)));
            gazeTarget = 0;
        }

        AdvanceGaze(t);
        bool freshTarget = P.hand < .014 && !rubbing && P.look < .045 && P.peek < .045;
        if (freshTarget || rubbing && t - rubStart < .05)
        {
            P.touchX = contactX;
            P.touchY = contactY;
        }
        else
        {
            P.touchX = Mix(P.touchX, contactX, follow);
            P.touchY = Mix(P.touchY, contactY, follow);
        }

        P.hand = Mix(P.hand, rubbing ? 1 : 0, 1 - Math.Exp(-dt * (rubbing ? 18 : 12)));
        if (P.hand < .004 && !rubbing)
            P.hand = 0;
        P.look = Mix(P.look, look, ease);
        double eyeDt = dt;
        if (eyeChange >= 0)
        {
            const double closeSeconds = .07;
            double age = Math.Max(0, t - eyeChange);
            if (age < closeSeconds)
            {
                double u = age / closeSeconds;
                P.peek = eyeBeforeChange * (1 - u * u * (3 - 2 * u));
                eyeDt = 0;
            }
            else
            {
                P.peek = 0;
                P.peekSide = aimedSide;
                eyeDt = Math.Min(dt, age - closeSeconds);
                eyeChange = -100;
            }
        }

        P.peek = Mix(P.peek, peek, 1 - Math.Exp(-eyeDt * (peek > P.peek ? 14 : 7)));
        P.lean = Mix(P.lean, Math.Min(1, Math.Max(-1, lean)), ease);
        P.blush = Mix(P.blush, blush, ease);
        P.tuck = Mix(P.tuck, tuck, ease);
        double heartAge = t - heartStart;
        P.heart = heartAge > 0 && heartAge < 1.42 ? heartAge / 1.42 : 0;
    }

    public void Pet(double t)
    {
        CancelGlance();
        Wake(t);
        if (P.pats.Count > 0 && t - P.pats[P.pats.Count - 1] < .24)
            return;
        P.pats.Add(t);
        P.patNumber++;
        if (P.pats.Count > 10)
            P.pats.RemoveAt(0);
    }

    public void Tap(double t)
    {
        if (P.paused)
            return;
        Wake(t);
        if (Auto)
        {
            P.duo = true;
            typingIntent = true;
            typingOrigin = lastPoint;
            lastTap = t;
        }

        if (P.duo && GlanceEnabled && !TouchActive(t) && held == 0 && !P.remind)
        {
            typingOrigin = lastPoint;
            lastTap = t;
            pauseGlance.Tap(t, P);
        }
        else
            CancelGlance();
        if (P.duo != duo)
            Hands();
        seq++;
        (P.duo && seq % 2 == 0 ? b : a).Strike(t);
    }

    public void Button(double t, int i, bool pressed)
    {
        if (P.paused)
            return;
        if (pressed)
            MouseMode(t);
        else
            Wake(t);
        if (pressed)
        {
            held |= 1 << i;
            P.right = i == 1;
            clickUntil = t + .16;
        }
        else
            held &= ~(1 << i);
    }

    public void Wheel(double t, int direction)
    {
        if (P.paused)
            return;
        MouseMode(t);
        sign = direction;
        wheelUntil = t + .32;
    }

    public void Reset(double t)
    {
        CancelGlance();
        CancelTouch(t);
        Wake(t);
        typingIntent = false;
        held = 0;
        clickUntil = wheelUntil = -1;
        P.down = P.wheel = 0;
        moved = false;
        Hands();
    }

    public bool Step(double t, Point cursor, Rectangle display, bool sleep, bool linked = true, bool allowGlance = true)
    {
        bool inactive = P.paused || !linked;
        double dt = Math.Max(0, t - last);
        last = t;
        P.time = t;
        double k = 1 - Math.Exp(-dt * 16), fast = 1 - Math.Exp(-dt * 36);
        if (!inactive && (!moved || lastPoint != cursor))
        {
            if (!moved)
                typingOrigin = cursor;
            double dx = cursor.X - typingOrigin.X, dy = cursor.Y - typingOrigin.Y;
            if (P.idle == 0 && !TouchActive(t))
            {
                if (overHead && typingIntent && Auto)
                {
                    P.duo = true;
                    activity = t;
                }
                else if (dx * dx + dy * dy > (t - lastTap < .32 ? 36 * 36 : 7 * 7))
                    UseMouse(t);
                else
                    activity = t;
            }

            lastPoint = cursor;
            moved = true;
        }

        if (held != 0)
            activity = t;
        bool touching = TouchActive(t);
        UpdateIdleClock(t);
        double x = inactive ? 0 : Clamp((cursor.X - display.Left) / (double)Math.Max(1, display.Width)) * 2 - 1;
        double y = inactive ? 0 : Clamp((cursor.Y - display.Top) / (double)Math.Max(1, display.Height)) * 2 - 1;
        P.x = Mix(P.x, x, k);
        P.y = Mix(P.y, y, k);
        double quiet = inactive && !touching ? 0 : Math.Max(0, t - activity), cycle = quiet % 90;
        int next = sleep && quiet >= 55 ? 3 : Leisure && quiet >= 12 ? (cycle >= 30 && cycle < 36 ? 2 : 1) : 0;
        if (touching)
            next = contactPose;
        if (next == 2)
            P.idleAge = Math.Max(0, cycle - 30);
        else if (next != P.idle)
        {
            if (next == 3)
                P.idleAge = Math.Max(0, quiet - 55);
            else if (next == 1)
                P.idleAge = Math.Max(0, quiet < 36 ? quiet - 12 : (quiet - 36) % 90);
            else
                P.idleAge = 0;
        }
        else
            P.idleAge += dt;
        P.idle = next;
        P.rest = next == 3 ? 1 : 0;
        if (next != 0)
            typingIntent = false;
        Face(t, dt);
        if (t > blinksAt + .18)
            blinksAt = t + 3.1 + 1.6 * (1 + Math.Sin(t * 2.36));
        P.blink = t >= blinksAt && t < blinksAt + .13;
        while (P.pats.Count > 0 && t - P.pats[0] > 2.35)
            P.pats.RemoveAt(0);
        double affection = 0;
        foreach (double start in P.pats)
        {
            double age = t - start, up = Clamp(age / .14), dn = Clamp((1.96 - age) / 1.14);
            affection = Math.Max(affection, up * up * (3 - 2 * up) * dn * dn * (3 - 2 * dn));
        }

        P.love = affection;
        if (P.duo != duo)
            Hands();
        a.Update(t);
        b.Update(t);
        P.down = Mix(P.down, held != 0 ? 1 : Hit(t, clickUntil), fast);
        P.wheel = sign * Clamp((wheelUntil - t) / .32);
        bool glanceLive = false;
        if (inactive || !allowGlance || !GlanceEnabled || !P.duo || P.idle != 0 || held != 0 ||
            touching || P.remind || P.pats.Count > 0 || P.hand > .004 || P.look > .02 || P.heart > 0)
            CancelGlance();
        else
            glanceLive = pauseGlance.Step(t, P);
        return glanceLive || touching || P.hand > .004 || P.look > .02 || P.heart > 0 || t - activity < 1.1 || P.pats.Count > 0 || P.down > .1 || P.idle == 0 && (Math.Abs(P.x - x) + Math.Abs(P.y - y) > .018 || t >= blinksAt - .1 && t <= blinksAt + .16);
    }
}

// Both the live tutorial and the offline video use this isolated animation clock.
internal sealed class Showcase
{
    public static readonly string[] Names =
    {
        "九种动作连播",
        "趴桌睡觉",
        "摸头爱心",
        "键盘和鼠标",
        "双手交替打字",
        "托腮发呆",
        "捧杯喝水",
        "打字时摸头",
        "睡着时摸头",
        "喝水时摸头",
        "停笔抬眼"
    };
    public readonly int Kind;
    public int Duration
    {
        get
        {
            return Kind == 0 ? 54 : SceneSeconds(Kind);
        }
    }

    int scene = -1, frame;
    double sampledAt;
    Motion demo;
    public Showcase(int kind)
    {
        Kind = kind;
    }

    static int SceneSeconds(int which)
    {
        return which == 10 ? 6 : which >= 7 ? 8 : 5;
    }

    static readonly Point center = new Point(500, 500);
    static readonly Rectangle area = new Rectangle(0, 0, 1000, 1000);
    void DemoPat(double t, double x, double y)
    {
        demo.HeadPress(t, x, y);
        demo.ShortPat(t, x, y);
    }

    void DemoTouch(double t)
    {
        double bangsY = scene == 8 ? 600 : scene == 9 ? 485 : 455;
        if (frame == 15)
            DemoPat(t, 650, bangsY + 12);
        if (frame == 83 || frame == 99 || frame == 116)
            DemoPat(t, frame == 99 ? 905 : 860, bangsY);
        if (frame == 166)
            demo.HeadPress(t, 675, bangsY);
        if (frame == 191)
            demo.RubStart(t, 675, bangsY);
        if (frame == 318)
            demo.RubEnd(t);
    }

    void Sample(double local, bool scripted)
    {
        double offset = scene == 1 || scene == 8 ? 60 : scene == 5 ? 16 : scene == 6 || scene == 9 ? 30 : 0;
        double t = offset + local;
        Point pointer = center;
        if (scene == 3)
        {
            pointer = new Point((int)(500 + 440 * Math.Sin(t * 2.6)), (int)(500 + 340 * Math.Sin(t * 3.2)));
            if (scripted)
            {
                if (frame % 23 == 5)
                    demo.Tap(t);
                if (frame == 42 || frame == 113)
                    demo.Button(t, frame == 42 ? 0 : 1, true);
                if (frame == 53 || frame == 124)
                    demo.Button(t, frame == 53 ? 0 : 1, false);
                if (frame == 162 || frame == 203)
                    demo.Wheel(t, frame == 162 ? 1 : -1);
            }
        }

        if (scripted)
        {
            if (scene == 2 && (frame == 6 || frame == 21 || frame == 37 || frame == 124 || frame == 140 || frame == 155))
                DemoPat(t, frame % 2 == 0 ? 690 : 900, 465);
            if ((scene == 4 || scene == 7) && frame % 12 == 2)
                demo.Tap(t);
            if (scene == 10 && ((frame >= 5 && frame <= 80) || frame >= 250) && (frame - 5) % 5 == 0)
                demo.Tap(t);
            if (scene >= 7 && scene <= 9)
                DemoTouch(t);
        }

        if (scene >= 7 && scene <= 9 && local > 3.82 && local < 6.36)
        {
            double u = local - 3.82;
            double bangsY = scene == 8 ? 600 : scene == 9 ? 485 : 455;
            demo.RubMove(t, 795 - 120 * Math.Cos(u * 5.6), bangsY + 35 * Math.Sin(u * 5.6));
        }

        demo.Step(t, pointer, area, true);
        if (scene == 10)
            PauseGlance.Sample(demo.P, local - 3.2);
        sampledAt = local;
    }

    public Pose Frame(double elapsed)
    {
        if (elapsed >= Duration)
            return null;
        elapsed = Math.Max(0, elapsed);
        int which = Kind;
        if (which == 0)
        {
            which = 1;
            while (elapsed >= SceneSeconds(which))
            {
                elapsed -= SceneSeconds(which);
                which++;
            }
        }

        int goal = (int)Math.Floor(elapsed * 50 + .000000001);
        if (scene != which || elapsed < sampledAt - 1e-10)
        {
            scene = which;
            frame = -1;
            sampledAt = -1;
            demo = new Motion();
            demo.GlanceEnabled = false;
            demo.P.duo = scene == 4 || scene == 7 || scene == 10;
            demo.Step(0, center, area, true);
        }

        while (frame < goal)
        {
            frame++;
            Sample(frame / 50.0, true);
        }

        // Events have a 20 ms score. Head movement, easing and key travel are
        // evaluated at the display's requested instant between those events too.
        if (elapsed > sampledAt + 1e-10)
            Sample(elapsed, false);
        return demo.P;
    }
}
