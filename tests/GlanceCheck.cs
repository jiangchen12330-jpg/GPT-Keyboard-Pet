using System;
using System.Drawing;

// Deterministic, in-memory tests. Use the production clock units, without sleeping,
// opening a window, registering devices, or depending on a random seed.
internal static class GlanceCheck
{
    static int checks;

    static void Need(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    static bool Resting(Pose p)
    {
        return Math.Abs(p.glance) < .001 && Math.Abs(p.lift) < .001;
    }

    sealed class Trial
    {
        static readonly Rectangle Display = new Rectangle(0, 0, 1600, 900);
        public readonly Motion M;
        public Point Cursor = new Point(800, 450);
        public int Draws;
        public bool Hit = true;

        public Trial(bool automatic = true, bool dual = false)
        {
            M = new Motion(delegate { Draws++; return Hit; });
            M.Auto = automatic;
            M.P.duo = dual;
            Tick(0);
        }

        public bool Tick(double t, bool linked = true, bool allow = true)
        {
            // The real window refreshes hover state before every motion step.
            M.HoverHead(t, false);
            return M.Step(t, Cursor, Display, true, linked, allow);
        }

        public void Key(double t)
        {
            M.Tap(t);
            Tick(t + .08);
        }

        public double Type(double start = .5, int count = 12, double period = .5)
        {
            for (int i = 0; i < count; i++) Key(start + i * period);
            return start + (count - 1) * period;
        }

        public void Quiet(double lastKey, string label)
        {
            Tick(lastKey + 1.61);
            Tick(lastKey + 1.9);
            Tick(lastKey + 2.12);
            Need(Draws == 0 && Resting(M.P), label);
        }

        public double Peak(double lastKey)
        {
            Tick(lastKey + 1.59);
            Need(Resting(M.P) && Draws == 0, "no early glance");
            double trigger = lastKey + 1.61;
            Tick(trigger);
            Need(Draws == 1, "one decision at the first eligible frame");
            bool live = Tick(trigger + .5);
            Need(live && M.P.glance > .1 && M.P.lift > .01, "active glance needs fast frames");
            Need(M.P.duo && M.P.idle == 0 && M.P.hand == 0 && M.P.heart == 0,
                "both hands remain at keyboard without petting effects");
            return trigger;
        }
    }

    static void Thresholds()
    {
        Need(new Motion().GlanceEnabled, "default constructor enables natural glances");
        var x = new Trial();
        x.Quiet(x.Type(.5, 11, .55), "eleven taps over five seconds do not qualify");
        x = new Trial();
        x.Quiet(x.Type(.5, 12, .45), "4.95 seconds of typing is too short");
        x = new Trial();
        x.Key(.5);
        x.Key(.75);
        x.Peak(x.Type(1, 10, .5)); // Exactly 12 taps spanning 5 seconds.

        x = new Trial();
        double end = x.Type(.5, 6);
        x.Quiet(x.Type(end + 1.21, 6), "gap breaks a typing run");
        x = new Trial();
        end = x.Type(.5, 6);
        x.Peak(x.Type(end + 1.19, 6));

        x = new Trial();
        end = x.Type();
        x.Tick(end + 2.06);
        x.Tick(end + 2.55);
        Need(x.Draws == 0 && Resting(x.M.P), "discard stale glance after a long frame");
        x = new Trial();
        end = x.Type();
        x.Tick(end + 2.04);
        Need(x.Draws == 1, "accept frame just inside late allowance");

        x = new Trial { Hit = false };
        end = x.Type();
        for (int i = 0; i < 400; i++) x.Tick(end + 1.61 + i * .01);
        Need(x.Draws == 1 && Resting(x.M.P), "failed roll cannot retry every frame");
        x.Hit = true;
        end = x.Type(end + 6);
        x.Tick(end + 1.61);
        x.Tick(end + 2.11);
        Need(x.Draws == 2 && x.M.P.glance > .1, "fresh paragraph after a miss");
    }

    static void ModesAndInterruptions()
    {
        var x = new Trial(false, false);
        x.Quiet(x.Type(), "fixed mouse mode");
        x = new Trial(false, true);
        x.Peak(x.Type());
        x = new Trial();
        double end = x.Type();
        x.Cursor.Offset(2, 1);
        x.Tick(end + .65);
        x.Peak(end);
        x = new Trial();
        end = x.Type();
        x.Cursor.Offset(90, 0);
        x.Tick(end + .65);
        x.Quiet(end, "intentional cursor movement");
        Need(!x.M.P.duo, "automatic mouse takeover");

        x = new Trial();
        end = x.Type();
        x.M.Button(end + .8, 0, true);
        x.M.Button(end + .9, 0, false);
        x.Quiet(end, "mouse click");
        x = new Trial();
        end = x.Type();
        x.M.Wheel(end + 1, -1);
        x.Quiet(end, "mouse wheel");
        x = new Trial();
        end = x.Type();
        x.M.HeadPress(end + .9, 620, 450);
        x.M.ShortPat(end + .99, 620, 450);
        x.Quiet(end, "touch has priority");
        Need(x.M.P.look > 0, "touch expression remains visible");
        x.Tick(end + 3.5);
        Need(x.Draws == 0 && Resting(x.M.P), "no delayed glance after touch");

        x = new Trial();
        double start = x.Peak(x.Type());
        x.M.Tap(start + .55);
        x.Tick(start + .63);
        Need(x.M.P.a.depth > .95 && x.M.P.a.light > .95 && x.M.P.b.depth == 0,
            "thirteenth key lands on the left without delay");
        x.Tick(start + .68);
        Need(Resting(x.M.P), "resume typing cancels within 120 ms plus one sample");
        x = new Trial();
        start = x.Peak(x.Type());
        x.Cursor.Offset(100, 0);
        x.Tick(start + .55);
        x.Tick(start + .68);
        Need(!x.M.P.duo && Resting(x.M.P), "mouse cancels an active glance");
    }

    static void Suppression()
    {
        var x = new Trial();
        x.M.GlanceEnabled = false;
        x.Quiet(x.Type(), "disabled");
        x = new Trial();
        double end = x.Type();
        x.M.GlanceEnabled = false;
        x.Tick(end + .8);
        x.M.GlanceEnabled = true;
        x.Quiet(end, "re-enabling does not revive a pending glance");
        x = new Trial();
        end = x.Type();
        x.M.P.paused = true;
        x.M.Reset(end + .5);
        x.Tick(end + .8, false);
        x.M.P.paused = false;
        x.M.Reset(end + 1);
        x.Quiet(end, "pause and resume");
        x = new Trial();
        end = x.Type();
        x.Tick(end + .8, false);
        x.Quiet(end, "loss of input registration");
        x = new Trial();
        end = x.Type();
        x.Tick(end + .8, true, false);
        x.Quiet(end, "preview, pass-through or menu cannot defer a glance");
        x = new Trial();
        end = x.Type();
        x.Tick(end + 1.61, true, false);
        x.Tick(end + 1.7);
        x.Tick(end + 2.2);
        Need(x.Draws == 0 && Resting(x.M.P), "blocked at deadline and no replay on return");
    }

    static void CooldownAndIdle()
    {
        var x = new Trial();
        double end = x.Type();
        double start = x.Peak(end);
        x.Tick(end + 4);
        Need(Resting(x.M.P) && x.Draws == 1, "one complete glance");
        x.Tick(end + 11.99);
        Need(x.M.P.idle == 0, "not idle too soon");
        x.Tick(end + 12);
        Need(x.M.P.idle == 1, "glance does not delay normal idle");
        x.Tick(end + 30);
        Need(x.M.P.idle == 2 && Resting(x.M.P), "normal drink");
        x.Tick(end + 55);
        Need(x.M.P.idle == 3 && Resting(x.M.P), "normal sleep");
        x.M.Reset(start + 60);
        end = x.Type(start + 61);
        x.Tick(end + 1.61);
        Need(x.Draws == 1 && Resting(x.M.P), "reset preserves cooldown");
        end = x.Type(start + 292.8);
        x.Tick(end + 1.61); // 299.91 seconds after the decision, not after the last key.
        Need(x.Draws == 1 && Resting(x.M.P), "cooldown starts when the glance starts");
        x.Tick(start + 300.15);
        Need(x.Draws == 1, "cooldown cannot queue an overdue glance");
        end = x.Type(start + 301);
        x.Tick(end + 1.61);
        x.Tick(end + 2.11);
        Need(x.Draws == 2 && x.M.P.glance > .1, "new run after cooldown");
    }

    static void Preview()
    {
        var demo = new Showcase(10);
        Need(demo.Duration == 6 && new Showcase(0).Duration == 54, "standalone preview only");
        bool before = false, after = false, calmHands = true, bounded = true;
        for (int i = 0; i < 300; i++)
        {
            double t = i * .02;
            Pose p = demo.Frame(t);
            bool strike = p.a.depth > .5 || p.b.depth > .5;
            if (t < 1.7) before |= strike;
            if (t > 4.6) after |= strike;
            if (t > 2 && t < 4.4) calmHands &= p.duo && !strike && p.idle == 0;
            bounded &= p.glance >= 0 && p.glance <= 1 && p.lift >= 0 && p.lift <= 1;
        }
        Need(before && after && calmHands, "preview types, rests both hands, resumes");
        Need(bounded && demo.Frame(6) == null, "preview range and end");
        Need(Resting(demo.Frame(2.7)), "rewind before lift");
        Pose peak = demo.Frame(3.7);
        Need(peak.glance > .1 && peak.lift > .01, "preview peak");
        Need(Resting(demo.Frame(4.55)), "preview returns to rest");
    }

    static int Main()
    {
        try
        {
            Thresholds();
            ModesAndInterruptions();
            Suppression();
            CooldownAndIdle();
            Preview();
            Console.WriteLine("PASS " + checks + " glance checks");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL glance: " + ex.Message);
            return 1;
        }
    }
}
