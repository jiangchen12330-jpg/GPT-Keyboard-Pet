using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Threading;

internal sealed partial class Pet
{
    sealed class CheckFailure : Exception
    {
        public CheckFailure(string message) : base(message)
        {
        }
    }

    void Check(bool ok, string what)
    {
        if (!ok)
            throw new CheckFailure(what);
    }

    static void TestError(string folder, Exception error)
    {
        Environment.ExitCode = 2;
        try
        {
            File.WriteAllText(Path.Combine(folder, "test.txt"), "FAIL " + (error is CheckFailure ? error.Message : error.GetType().Name));
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    void TestMouseMessage(int message, Point client, int buttons)
    {
        int packed = (client.Y << 16) | (client.X & 0xffff);
        SendMessage(Handle, message, new IntPtr(buttons), new IntPtr(packed));
    }

    void CheckGestures()
    {
        var head = new Point(size / 2, size * 32 / 100);
        var screenHead = PointToScreen(head);
        var bounds = Screen.FromPoint(screenHead).Bounds;
        m.Reset(T);
        m.Leisure = true;
        // Establish a natural sleeping pose without moving the system pointer.
        m.Step(T - 56, screenHead, bounds, true);
        m.Step(T, screenHead, bounds, true);
        Check(m.P.idle == 3, "entered sleep for gesture test");
        Render();
        Thread.Sleep(280);
        Render();
        for (int tap = 0; tap < 3; tap++)
        {
            Check(OverWindow(screenHead), "routed head hit");
            RouteButton(0, true, screenHead, T);
            TestMouseMessage(tap == 1 ? 0x203 : 0x201, head, 1);
            Check(pressed && headPress && !dragging, "head press received");
            TestMouseMessage(0x202, head, 0);
            RouteButton(0, false, screenHead, T);
            Thread.Sleep(80);
            m.Step(T, screenHead, bounds, true);
            Check(m.P.idle == 3 && !pressed && m.P.peek > .02, "sleeping head tap responds, number " + tap);
        }

        Check(m.P.blush > 0 && m.P.heart > 0, "three local taps");
        TestMouseMessage(0x201, head, 1);
        TrackGesture(screenHead, pressTime + HoldSeconds + .02);
        Check(rubbing && Capture && !dragging, "held before motion");
        Point old = at;
        var beyond = new Point(at.X + size * 2, screenHead.Y);
        TrackGesture(beyond, pressTime + HoldSeconds + .12);
        Check(at == old && rubbing && HairContact(beyond).X <= 1235, "rub edge keeps position");
        EndGesture(beyond, pressTime + HoldSeconds + .15);
        Check(!rubbing && !Capture && !pressed, "release rub outside");
        TestMouseMessage(0x201, head, 1);
        Capture = false;
        Check(!pressed && !rubbing, "capture loss");
        TestMouseMessage(0x201, head, 1);
        SetPass(true);
        Check(!pressed && !rubbing && pass, "shortcut during hold");
        SetPass(false);
        var body = new Point(at.X + size / 2, at.Y + size * 9 / 10);
        BeginGesture(body, T);
        TrackGesture(body, T + .7);
        Check(!headPress && !rubbing, "body hold");
        CancelGesture();
    }

    ToolStripMenuItem FindItem(ToolStripItemCollection items, string title)
    {
        foreach (ToolStripItem i in items)
            if (i.Text == title)
                return (ToolStripMenuItem)i;
        throw new Exception("missing menu " + title);
    }

    void CheckPass()
    {
        // Use a private window underneath. No system keystrokes or mouse clicks are injected.
        var area = Screen.PrimaryScreen.WorkingArea;
        at = new Point(area.Left + area.Width / 3, area.Top + area.Height / 3);
        Render();
        using (var back = new Form
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(at, new Size(size, size)),
            ShowInTaskbar = false
        })
        {
            back.TopMost = true;
            back.Show();
            TopMost = true;
            SetWindowPos(Handle, new IntPtr(-1), at.X, at.Y, size, size, 0x10);
            Render();
            Application.DoEvents();
            var center = new Point(at.X + size / 2, at.Y + size / 2);
            var local = new Point(size / 2, size / 2);
            Check(WindowFromPoint(center) == Handle, "normal hit");
            int key = 0;
            foreach (int k in new[]
            {
                1,
                2,
                8,
                9,
                10
            })
                if (Bind(k))
                {
                    key = k;
                    break;
                }

            Check(key != 0, "no test shortcut available");
            int spare = key == 10 ? 9 : 10;
            if (RegisterHotKey(back.Handle, 999, 0x4003, (uint)(0x6f + spare)))
            {
                Check(!Bind(spare) && activeKey == key, "conflict retains old shortcut");
                UnregisterHotKey(back.Handle, 999);
            }

            Message hot = Message.Create(Handle, 0x312, new IntPtr(1100 + key), IntPtr.Zero);
            WndProc(ref hot);
            Check(pass, "shortcut on");
            RenderAt(new Point(-20000, -20000));
            Check(WindowFromPoint(center) == back.Handle, "pass reaches underlying window even away from lens");
            m.P.paused = true;
            SyncInput();
            RenderAt(center);
            Check(!layer.Hit(local) && WindowFromPoint(center) == back.Handle, "clear centre while paused");
            layer.Save(Path.Combine(testDir, "through.png"));
            WndProc(ref hot);
            Check(!pass && layer.Hit(local) && WindowFromPoint(center) == Handle, "shortcut restores opacity and interaction");
            Check(m.P.notice == "穿透关闭", "off wording");
            var middle = new MouseEventArgs(MouseButtons.Middle, 1, 0, 0, 0);
            TrayUp(tray, middle);
            Check(pass && m.P.notice == "穿透开启", "tray on");
            TrayUp(tray, middle);
            Check(!pass, "tray off");
            wantedKey = key;
            Hide();
            Check(!registered && activeKey == 0 && !pass, "hidden releases input and shortcut");
            TrayUp(tray, middle);
            Check(Visible && m.P.paused && !registered && !pass, "restoring a paused pet must keep input off");
            Check(Bind(key) && activeKey == key, "shortcut rebind");
            Check(Bind(0) && activeKey == 0, "unbind");
            m.P.paused = false;
            SyncInput();
            Hide();
            TrayUp(tray, middle);
            Check(Visible && registered && !pass, "restore input for a pet that was not paused");
            TopMost = false;
            passNotice = 0;
            back.Close();
        }
    }

    void SelfTest()
    {
        try
        {
            timer.Stop();
            Check(registered, "raw input registration");
            Check(Visible && Handle != IntPtr.Zero, "window");
            Render();
            Check(layer.Hit(new Point(size / 2, size / 2)) && !layer.Hit(Point.Empty), "layer alpha");
            layer.Save(Path.Combine(testDir, "window.png"));
            var r = new Rectangle(0, 0, 1000, 1000);
            var cursor = new Point(920, 500);
            m.Tap(1);
            m.Step(1.08, cursor, r, true);
            Check(m.P.duo && m.P.a.depth > .95 && m.P.a.light > .95 && m.P.x > .1, "auto dual tap and pointer");
            m.Button(2, 0, true);
            m.Step(2.05, cursor, r, true);
            Check(m.P.down > .8, "button");
            m.Button(2.06, 0, false);
            m.Wheel(3, -1);
            m.Step(3.04, cursor, r, true);
            Check(m.P.wheel < 0, "wheel");
            m.P.duo = true;
            m.Tap(3.7);
            m.Tap(4);
            m.Step(4.08, cursor, r, true);
            Check(m.P.b.depth > .95 && m.P.a.depth == 0, "alternate");
            m.Pet(5);
            m.Step(5.1, cursor, r, true);
            Check(m.P.love > .7, "pat");
            m.Pet(5.34);
            m.Step(5.5, cursor, r, true);
            Check(m.P.pats.Count == 2, "overlap");
            m.Step(60, cursor, r, true);
            Check(m.P.rest == 0 && m.P.pats.Count == 0, "sleep threshold and cleanup");
            for (int i = 0; i < 80; i++)
                m.Step(61 + i * .07, cursor, r, true);
            Check(m.P.rest > .9, "sleep");
            m.Tap(72);
            Check(m.P.rest == 0, "wake");
            SetPass(true);
            Check((GetStyle(Handle, -20) & 32) != 0, "pass");
            SetPass(false);
            Check((GetStyle(Handle, -20) & 32) == 0, "restore");
            ResizePet(144);
            Check(Width == 144, "resize " + Bounds);
            Hide();
            Check(!registered, "hide");
            Show();
            Check(registered, "show");
            m.P.paused = true;
            SyncInput();
            Check(!registered, "pause");
            m.P.paused = false;
            SyncInput();
            Check(registered, "resume");
            due = DateTime.Now.AddSeconds(-1);
            Step();
            Check(due == DateTime.MinValue && m.P.remind, "timer");
            Point anchor = new Point(at.X + size / 2, at.Y + size / 4), movedAnchor = new Point(anchor.X - 40, anchor.Y - 40);
            BeginGesture(anchor, T);
            TrackGesture(movedAnchor, T + .05);
            Check(dragging && at.X == start.X - 40 && at.Y == start.Y - 40, "drag");
            EndGesture(movedAnchor, T + .08);
            Check(!pressed && !dragging, "release");
            menu.Show(at);
            Check(menu.Visible, "menu");
            menu.Close();
            RefreshMenu();
            var sub = FindItem(menu.Items, "动作模式");
            sub.DropDownItems[1].PerformClick();
            Check(!m.Auto && !m.P.duo, "keyboard mouse menu");
            sub.DropDownItems[0].PerformClick();
            Check(m.Auto, "auto menu");
            sub.DropDownItems[2].PerformClick();
            Check(!m.Auto && m.P.duo, "typing menu");
            FindItem(menu.Items, "操作指南");
            Check(File.Exists(Guide()), "guide file");
            passNotice = 0;
            m.P.remind = false;
            m.P.tick = .45;
            ResizePet(256);
            var play = FindItem(menu.Items, "动作预览").DropDownItems;
            var glanceSwitch = FindItem(sub.DropDownItems, "停笔时偶尔抬眼");
            Check(m.GlanceEnabled, "default glance");
            glanceSwitch.PerformClick();
            Check(!m.GlanceEnabled, "disable glance");
            FindItem(play, "停笔抬眼").PerformClick();
            previewStart = T - 3.72;
            Check(Display().glance > .98 && Display().lift > .98 && Display().duo, "manual glance");
            Render();
            Thread.Sleep(65);
            Render();
            layer.Save(Path.Combine(testDir, "glance.png"));
            HandleTap();
            Check(preview == null && m.P.glance == 0, "tap exits manual glance");
            m.Step(T + .08, cursor, r, true);
            Check(Math.Max(m.P.a.depth, m.P.b.depth) > .9, "first tap is visible");
            glanceSwitch.PerformClick();
            Check(m.GlanceEnabled, "enable glance");
            FindItem(play, "趴桌睡觉").PerformClick();
            Check(Display().idle == 3 && Display().tick == .45, "nap preview");
            Render();
            Thread.Sleep(290);
            Render();
            layer.Save(Path.Combine(testDir, "nap.png"));
            FindItem(play, "摸头爱心").PerformClick();
            previewStart = T - 1;
            Check(preview != null, "pat demo");
            Render();
            Thread.Sleep(70);
            Render();
            layer.Save(Path.Combine(testDir, "pat.png"));
            previewStart = T - 5.1;
            Check(Display() == m.P && preview == null && m.P.duo, "auto restore");
            FindItem(play, "九种动作连播").PerformClick();
            for (int i = 0; i < 9; i++)
            {
                previewStart = T - (i < 6 ? i * 5 : 30 + (i - 6) * 8) - 1;
                Pose p = Display();
                Check(i == 0 ? p.rest == 1 : i == 1 ? p.look > 0 || p.blush > 0 : i == 2 ? !p.duo && p.down > .2 : i == 3 || i == 6 ? p.duo : i == 7 ? p.idle == 3 : i == 8 ? p.idle == 2 && p.look > 0 : p.idle == i - 3, "scene " + i);
            }

            RefreshMenu();
            FindItem(FindItem(menu.Items, "动作预览").DropDownItems, "结束预览").PerformClick();
            Check(preview == null, "stop");
            var head = new Point(at.X + size / 2, at.Y + size / 4);
            foreach (int scene in new[]
            {
                1,
                5,
                6,
                8,
                9
            })
            {
                Play(scene);
                previewStart = T - .8;
                Render();
                Point position = new Point(head.X + (scene % 2 == 0 ? -1 : 1) * size / 8, head.Y);
                var client = PointToClient(position);
                var bounds = Screen.FromPoint(position).Bounds;
                TestMouseMessage(0x201, client, 1);
                TestMouseMessage(0x202, client, 0);
                Thread.Sleep(85);
                m.Step(T, position, bounds, true);
                Check(preview == null && m.P.idle == (scene == 5 ? 1 : scene == 1 || scene == 8 ? 3 : 2) && m.P.look > .1 && m.P.peekSide == (scene % 2 == 0 ? -1 : 1), "live head tap from menu scene " + scene);
            }

            CheckPass();
            CheckGestures();
            var tomorrow = new DateTime(2030, 1, 2, 0, 5, 0);
            Check(DueLabel(tomorrow, tomorrow.AddMinutes(-10)) == "明天 00:05", "midnight label");
            m.Reset(T - 60);
            m.Step(T - 60, Cursor.Position, r, true);
            m.Step(T, Cursor.Position, r, true);
            m.HeadPress(T, 690, 510);
            due = DateTime.Now.AddSeconds(-1);
            Step();
            Check(m.P.remind && m.P.idle == 3, "reminder preserves sleeping pose");
            m.ShortPat(T, 690, 510);
            SetPass(true);
            Check(m.P.idle == 3 && m.P.remind && m.P.notice == "穿透开启", "pass while reminding");
            RefreshMenu();
            FindItem(menu.Items, "收起本次提醒").PerformClick();
            Check(!m.P.remind && pass, "tray dismiss while transparent");
            SetPass(false);
            File.WriteAllText(Path.Combine(testDir, "test.txt"), "PASS: native layered window, Raw Input registration, synthetic animation signals, typing and mouse, timer, drag, sizing, menus, nine scenes, pass and restore, routed short/double/repeated head taps, rub, clamped movement, capture loss, shortcut cancellation, guide, hidden shortcut release, reminder");
        }
        catch (Exception e)
        {
            TestError(testDir, e);
        }

        Close();
    }
}
