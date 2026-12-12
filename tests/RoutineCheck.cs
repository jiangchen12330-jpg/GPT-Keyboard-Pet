using System;
using System.Drawing;

class RoutineCheck
{
    static int tests;
    static void Need(bool ok, string name)
    {
        if (!ok)
            throw new Exception(name);
        tests++;
    }

    static void GestureChecks()
    {
        var r = new Rectangle(0, 0, 1600, 900);
        var c = new Point(500, 450);
        var m = new Motion
        {
            Auto = true
        };
        Action<double> step = t => m.Step(t, c, r, true);
        step(0);
        m.Tap(.1);
        step(.18);
        c.X += 180;
        step(.22);
        Need(!m.P.duo, "approach can start in mouse mode");
        m.HoverHead(.25, true);
        step(.25);
        Need(m.P.duo, "hover recalls typing");
        m.HeadPress(.3, 640, 430);
        m.ShortPat(.39, 640, 430);
        step(.55);
        Need(m.P.look > .6 && m.P.blush == 0 && m.P.heart == 0 && m.P.duo, "single typing glance");
        m.HeadPress(.63, 870, 430);
        m.ShortPat(.68, 870, 430);
        step(.76);
        Need(m.P.look > .7 && m.P.peekSide == 1 && m.P.blush > .2 && m.P.heart == 0, "second pat continues to the right");
        m.Tap(.81);
        step(.89);
        Need(Math.Max(m.P.a.depth, m.P.b.depth) > .9 && m.P.look > .7, "typing continues during glance");
        m.HeadPress(.91, 620, 445);
        m.ShortPat(.97, 620, 445);
        step(1.03);
        Need(m.P.heart > 0 && m.P.heartX == 620 && m.P.peekSide == -1, "third pat earns one heart");
        m.HeadPress(1.11, 835, 455);
        m.ShortPat(1.15, 835, 455);
        step(1.21);
        Need(m.P.heartX == 620 && m.P.heartY == 445, "rapid pats preserve current heart");
        m.Wheel(1.27, 1);
        m.HoverHead(1.3, true);
        step(1.32);
        Need(!m.P.duo && m.P.hand == 0 && m.P.look == 0, "outside action clears typing recall and gesture");
        m.HoverHead(1.42, false);
        step(20);
        Need(m.P.idle == 1, "daydream");
        m.HeadPress(20.1, 725, 452);
        step(32);
        Need(m.P.idle == 1, "hold keeps original idle pose");
        m.RubStart(32.01, 725, 452);
        step(32.14);
        Need(m.P.hand > .82, "rub hand appears");
        m.RubMove(32.38, 1070, 428);
        step(32.39);
        double right = m.P.lean;
        m.RubMove(32.55, 535, 450);
        double atReversal = m.P.lean;
        Need(right > 0 && atReversal == right, "head follows after hand movement");
        step(32.57);
        step(32.74);
        Need(m.P.lean < right && m.P.heart > 0, "rub shifts left and earns heart");
        m.RubEnd(32.8);
        m.ShortPat(32.81, 535, 450);
        step(33.0);
        Need(m.P.hand < .1 && m.P.look > .8 && m.P.idle == 1, "rub ends with lingering glance");
        step(33.5);
        step(34.8);
        step(75);
        Need(m.P.idle == 3, "natural sleep after gesture");
        c.X += 400;
        step(76);
        Need(m.P.idle == 3, "approach sleeping head");
        m.HeadPress(76.2, 580, 443);
        m.ShortPat(76.32, 580, 443);
        step(76.55);
        Need(m.P.idle == 3 && m.P.peek > .7 && m.P.peekSide == -1, "left eye opens in sleep");
        m.HeadPress(77.9, 1000, 443);
        m.RubStart(78.41, 1000, 443);
        step(78.52);
        Need(m.P.peek > .65 && m.P.peekSide == 1, "right eye on long press");
        step(79.1);
        step(79.4);
        Need(m.P.peek < .1 && m.P.hand > .98, "eye settles during still rub");
        m.RubEnd(80);
        step(80.18);
        Need(m.P.peek > .7 && m.P.hand < .15 && m.P.idle == 3, "sleepy glance on release");
        m.Button(80.4, 0, true);
        step(80.45);
        Need(m.P.idle == 0 && m.P.look == 0, "outside click wakes");
        m.Button(80.5, 0, false);
        step(111);
        Need(m.P.idle == 2, "sip before pat");
        m.HeadPress(111.01, 800, 400);
        m.ShortPat(111.05, 800, 400);
        double sip = m.P.idleAge;
        step(111.3);
        Need(m.P.idle == 2 && m.P.idleAge == sip, "sip pauses for eye contact");
        m.CancelTouch(111.4);
        Need(m.P.hand == 0 && m.P.peek == 0, "cancel cleanly");
        var both = new Showcase(0);
        Need(both.Duration == 54 && both.Frame(30.8).duo && both.Frame(38.8).idle == 3 && both.Frame(46.8).idle == 2 && both.Frame(54) == null, "sequence and timing");
        foreach (int scene in new[]
        {
            7,
            8,
            9
        })
        {
            var sample = new Showcase(scene);
            Need(sample.Duration == 8, "touch preview duration");
            var glance = sample.Frame(.8);
            Need(glance.peek > .7 && glance.peekSide == -1, "preview glances toward left pat");
            glance = sample.Frame(2.5);
            Need(glance.heart > 0 && glance.peekSide == 1, "preview looks to right after repeated pats");
            Need(sample.Frame(4.75).hand > .9 && sample.Frame(6.65).peek > .65 && sample.Frame(8) == null, "preview rub and release");
        }

        var drinking = new Showcase(9);
        bool holdsCup = true;
        for (int i = 0; i < 400; i++)
            holdsCup &= drinking.Frame(i / 50.0).idle == 2;
        Need(holdsCup, "mug stays in both hands for all 400 demo frames");
    }

    static void ContinuityChecks()
    {
        var frame = new Showcase(3);
        var p = frame.Frame(.101);
        Need(Math.Abs(p.time - .101) < 1e-8, "exact requested display time");
        double down = p.a.travel;
        Need(frame.Frame(.109).a.travel > down, "fractional samples move the finger before the next scripted tick");
        var rewind = frame.Frame(.104);
        Need(Math.Abs(rewind.time - .104) < 1e-8 && rewind.a.travel > down, "rewind within one event tick");
        var sparseFinger = new Finger(0, 0);
        var regularFinger = new Finger(0, 0);
        foreach (var finger in new[]
        {
            sparseFinger,
            regularFinger
        })
        {
            var stroke = new Stroke(finger, false, false);
            stroke.Strike(0);
            stroke.Update(.3);
            stroke.Strike(.4);
            stroke.Strike(.404);
            if (finger == regularFinger)
                for (int i = 1; i <= 16; i++)
                    stroke.Update(.404 + i * .01);
            stroke.Update(.567);
        }

        Need(Math.Abs(sparseFinger.x - regularFinger.x) < .01 && sparseFinger.x > 540, "queued strike begins from the previous key across a long frame");
        var motion = new Motion();
        var center = new Point(500, 500);
        var area = new Rectangle(0, 0, 1000, 1000);
        Action<double> step = t => motion.Step(t, center, area, true);
        step(0);
        var shown = new Showcase(9).Frame(2.5);
        motion.TakeOverIdle(100, shown);
        Need(motion.P.peek == shown.peek && motion.P.drinkAim == shown.drinkAim && motion.P.heart == shown.heart, "drink preview expression is continuous on takeover");
        motion.HeadPress(100, 490, 500);
        motion.ShortPat(100.02, 490, 500);
        step(100.3);
        Need(motion.P.drinkAim < -.4, "sip looks toward the left pat");
        motion.HeadPress(100.32, 1120, 500);
        motion.ShortPat(100.33, 1120, 500);
        double priorAim = motion.P.drinkAim;
        step(100.34);
        Need(motion.P.drinkAim > priorAim && motion.P.drinkAim < 0, "opposite-side tap turns gradually");
        step(100.68);
        Need(motion.P.drinkAim > .7, "sip finishes turning toward the right pat");
        shown = new Showcase(6).Frame(4.75);
        motion.TakeOverIdle(101, shown);
        motion.HeadPress(101, 850, 500);
        motion.ShortPat(101.1, 850, 500);
        step(101.55);
        Near(motion.P.idleAge, 4.75, "preview takeover retains the sip's elapsed phase");
        step(102.45);
        Near(motion.P.idleAge, 4.85, "a late frame resumes the sip after its exact hold ends");
        step(103.65);
        Need(motion.P.idle == 1, "remaining sip time elapses after preview takeover");
        motion.TakeOverIdle(104, shown);
        motion.HeadPress(104, 850, 500);
        motion.ShortPat(104.1, 850, 500);
        motion.Tap(106.2);
        step(106.23);
        Need(motion.P.idle == 0, "keyboard wake after a suspended render wins over the expired sip timer");
        shown = new Showcase(8).Frame(.8);
        motion.TakeOverIdle(108, shown);
        Near(motion.P.idleAge, shown.idleAge, "sleeping breath continues after preview takeover");
        double beforePeek = motion.P.peek;
        motion.HeadPress(108, 1090, 600);
        motion.ShortPat(108.01, 1090, 600);
        step(108.02);
        Need(motion.P.peekSide == -1 && motion.P.peek < beforePeek, "old sleepy eye closes first");
        step(108.07);
        Need(motion.P.peek < .04, "both eyes briefly close on the side change");
        step(108.15);
        Need(motion.P.peekSide == 1 && motion.P.peek > .4, "new sleepy eye opens next");
        motion.HeadPress(108.2, 610, 610);
        motion.ShortPat(108.21, 610, 610);
        step(108.23);
        motion.CancelTouch(108.24);
        motion.HeadPress(108.27, 610, 610);
        motion.ShortPat(108.28, 610, 610);
        step(108.43);
        Need(motion.P.peekSide == -1 && motion.P.peek > .6, "cancelled side change leaves the next eye usable");
        motion.TakeOverIdle(110, new Showcase(6).Frame(2));
        step(110.02);
        motion.HeadPress(110.8, 1130, 500);
        motion.ShortPat(110.805, 1130, 500);
        step(110.81);
        Need(motion.P.drinkAim < .09 && motion.P.drinkAim > 0 && motion.P.look < .08, "a delayed draw only opens and turns for time since the new input");
        step(111.21);
        Need(motion.P.drinkAim > .9 && motion.P.look > .9, "cup glance completes over wall-clock time");
    }

    static void Near(double value, double expected, string name)
    {
        Need(Math.Abs(value - expected) < .0001, name + " (" + value + " vs " + expected + ")");
    }

    static void Run()
    {
        var m = new Motion
        {
            Auto = true
        };
        var r = new Rectangle(0, 0, 1600, 900);
        Point c = new Point(800, 465);
        Action<double> step = t => m.Step(t, c, r, true);
        step(0);
        m.Tap(.1);
        step(.18);
        Need(m.P.duo && m.P.a.depth > .95, "first tap visible");
        c.X += 2;
        step(.21);
        Need(m.P.duo, "touchpad jitter");
        m.Tap(.3);
        step(.38);
        Need(m.P.b.depth > .95, "alternate");
        c.X += 85;
        step(.39);
        Need(!m.P.duo, "mouse takeover");
        m.Tap(.5);
        m.Wheel(.6, 1);
        Need(!m.P.duo, "wheel takeover");
        m.Tap(.7);
        m.Button(.8, 0, true);
        Need(!m.P.duo, "button takeover");
        step(60);
        Need(m.P.idle == 0, "held drag");
        m.Button(61, 0, false);
        step(72.9);
        Need(m.P.idle == 0, "still working");
        step(73);
        Need(m.P.idle == 1, "daydream");
        step(91);
        Need(m.P.idle == 2, "sip");
        step(97);
        Need(m.P.idle == 1, "back to daydream");
        step(116);
        Need(m.P.idle == 3, "desk sleep");
        m.Tap(116.1);
        step(116.18);
        Need(m.P.idle == 0 && m.P.duo && m.P.a.depth > .95, "wake on first key");
        step(180);
        c.Y++;
        step(181);
        Need(m.P.idle == 3, "sleep through pointer motion");
        m.Button(181, 0, true);
        m.Button(181, 0, false);
        Need(m.P.idle == 0 && !m.P.duo, "wake on outside click");
        m.Step(301, c, r, false);
        Need(m.P.idle == 2, "sip repeats without nap");
        m.Leisure = false;
        m.Step(302, c, r, false);
        Need(m.P.idle == 0, "neither");
        step(303);
        Need(m.P.idle == 3, "sleep only");
        m.P.paused = true;
        m.Reset(304);
        step(500);
        Need(m.P.idle == 0, "paused");
        m.P.paused = false;
        m.Auto = false;
        m.P.duo = true;
        m.Reset(501);
        m.Wheel(502, 1);
        Need(m.P.duo, "fixed dual");
        m.P.duo = false;
        m.Tap(503);
        Need(!m.P.duo, "fixed mouse");
        var show = new Showcase(0);
        Need(show.Frame(29.9).idle == 2, "original demo order");
        GestureChecks();
        ContinuityChecks();
        Console.WriteLine("PASS " + tests + " routine checks");
    }

    static int Main()
    {
        try
        {
            Run();
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("FAIL " + e.Message);
            return 1;
        }
    }
}
