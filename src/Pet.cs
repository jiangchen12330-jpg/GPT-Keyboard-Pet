using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using Timer = System.Windows.Forms.Timer;

[assembly: System.Reflection.AssemblyFileVersion("1.4.4.0")]
[assembly: System.Reflection.AssemblyProduct("GPT娘键鼠桌宠")]
internal sealed partial class Pet : Form
{
    const string NameText = "GPT娘 · 键鼠桌宠";
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    static extern int GetStyle(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    static extern int SetStyle(IntPtr hwnd, int index, int style);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    readonly Art art = new Art();
    readonly InputPulse input = new InputPulse();
    readonly Motion m = new Motion();
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Timer timer = new Timer();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly ContextMenuStrip menu = new ContextMenuStrip();
    readonly EventWaitHandle showSignal;
    readonly string testDir;
    readonly string config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DragonKeyPet", "settings.txt");
    Layer layer;
    Icon icon;
    bool pass, stay = true, nap = true, registered, dragging, pressed, ready, closing;
    const double HoldSeconds = .50;
    bool headPress, rubbing, cursorHidden;
    double pressTime;
    int pressedPose;
    readonly bool[] localButton = new bool[3];
    Showcase preview;
    double previewStart;
    int wantedKey = 1, activeKey;
    bool fading;
    double passNotice;
    static string KeyName(int n)
    {
        return n == 0 ? "关闭快捷键" : n == 1 ? "Alt + `" : n == 2 ? "Ctrl + Alt + Q" : "Ctrl + Alt + F" + n;
    }

    static uint Mod(int n)
    {
        return n == 1 ? 0x4001u : 0x4003u;
    }

    static uint VK(int n)
    {
        return n == 1 ? 0xC0u : n == 2 ? 0x51u : (uint)(0x6f + n);
    }

    bool Bind(int n)
    {
        if (n == activeKey)
            return true;
        if (n != 0 && !RegisterHotKey(Handle, 1100 + n, Mod(n), VK(n)))
        {
            Notify(KeyName(n) + " 无法启用，可能已被占用。右键「穿透快捷键」可换键。");
            return false;
        }

        if (activeKey != 0)
            UnregisterHotKey(Handle, 1100 + activeKey);
        activeKey = n;
        return true;
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (activeKey != 0)
        {
            UnregisterHotKey(Handle, 1100 + activeKey);
            activeKey = 0;
        }

        if (registered)
        {
            input.Stop();
            registered = false;
        }

        base.OnHandleDestroyed(e);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (ready && !closing && Visible)
        {
            if (testDir == null)
                Bind(wantedKey);
            SyncInput();
        }
    }

    Point at, grab, start;
    int size = 256;
    byte alpha = 255;
    double nextMenu, remindUntil;
    DateTime due = DateTime.MinValue, started;
    double T
    {
        get
        {
            return clock.Elapsed.TotalSeconds;
        }
    }

    protected override bool ShowWithoutActivation
    {
        get
        {
            return true;
        }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var c = base.CreateParams;
            c.ExStyle |= 0x80000 | 0x80 | 0x08000000;
            return c;
        }
    }

    static int Bound(int a, int min, int max)
    {
        return Math.Min(max, Math.Max(min, a));
    }

    void Home()
    {
        var r = Screen.PrimaryScreen.WorkingArea;
        at = new Point(r.Right - size - 24, r.Bottom - size - 14);
        Limit();
    }

    void Limit()
    {
        var r = Screen.FromRectangle(new Rectangle(at, new Size(size, size))).WorkingArea;
        at = new Point(Bound(at.X, r.Left, r.Right - size), Bound(at.Y, r.Top, r.Bottom - size));
    }

    bool settingsWarning, readFailed, firstUse;
    void LoadSettings()
    {
        Home();
        m.Auto = true;
        if (testDir != null)
            return;
        string[] lines;
        try
        {
            lines = File.ReadAllLines(config);
        }
        catch (FileNotFoundException)
        {
            firstUse = true;
            return;
        }
        catch (DirectoryNotFoundException)
        {
            firstUse = true;
            return;
        }
        catch (Exception)
        {
            readFailed = true;
            settingsWarning = true;
            m.P.paused = true;
            return;
        }

        var values = PetSettings.Read(lines);
        settingsWarning = values.Damaged;
        size = values.Size;
        alpha = values.Opacity;
        stay = values.Top;
        nap = values.Sleep;
        m.Auto = values.Auto;
        m.P.duo = !m.Auto && values.Duo;
        m.P.paused = values.Pause;
        m.Leisure = values.Leisure;
        m.GlanceEnabled = values.Glance;
        wantedKey = values.Hotkey;
        if (values.Position.HasValue)
        {
            at = values.Position.Value;
            Limit();
        }
        else
            Home();
    }

    void SaveSettings()
    {
        if (testDir != null || readFailed)
            return;
        try
        {
            PetSettings.Save(config, new[] {
                "size=" + size, "opacity=" + alpha, "x=" + at.X, "y=" + at.Y,
                "top=" + (stay ? 1 : 0), "sleep=" + (nap ? 1 : 0), "duo=" + (m.P.duo ? 1 : 0),
                "pause=" + (m.P.paused ? 1 : 0), "hotkey=" + wantedKey, "auto=" + (m.Auto ? 1 : 0),
                "leisure=" + (m.Leisure ? 1 : 0), "glance=" + (m.GlanceEnabled ? 1 : 0)
            });
        }
        catch
        {
            Notify("本次设置只在运行期间有效，未能写入本机。");
        }
    }

    Pet(EventWaitHandle signal, string test)
    {
        showSignal = signal;
        testDir = test;
        Text = NameText;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        LoadSettings();
        Bounds = new Rectangle(at, new Size(size, size));
        TopMost = stay && test == null;
        layer = new Layer(size);
        icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Icon = icon;
        tray.Icon = icon;
        tray.Text = NameText + "　右键设置，双击找回";
        tray.ContextMenuStrip = menu;
        tray.MouseDoubleClick += delegate (object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
                RestorePet();
        };
        tray.MouseUp += TrayUp;
        menu.Opening += delegate
        {
            m.CancelGlance();
            RefreshMenu();
        };
        RefreshMenu();
        input.Tap += HandleTap;
        input.Button += delegate (int i, bool down)
        {
            RouteButton(i, down, Cursor.Position, T);
        };
        input.Wheel += delegate (int d)
        {
            if (!pressed && !menu.Visible)
                m.Wheel(T, d);
            Fast();
        };
        timer.Interval = 30;
        timer.Tick += delegate
        {
            Step();
        };
        MouseDown += Down;
        MouseUp += Up;
        MouseMove += delegate (object sender, MouseEventArgs e)
        {
            if (pressed)
                TrackGesture(PointToScreen(e.Location), T);
        };
        MouseCaptureChanged += delegate
        {
            if (pressed && !Capture)
                CancelGesture();
        };
        Shown += delegate
        {
            ready = true;
            tray.Visible = test == null;
            if (test == null)
                Bind(wantedKey);
            if (settingsWarning)
                Notify(readFailed ? "设置文件暂时无法读取，已暂停联动，本次设置不会覆盖原文件。" : "设置文件不完整，已暂停联动。可从右键菜单恢复。");
            SyncInput();
            if (firstUse && registered && activeKey == wantedKey)
                Notify("已开启键鼠联动。在其他窗口敲键时也会跟打，不记录输入内容。右键可暂停或打开操作指南。");
            timer.Start();
            Render();
            if (test != null)
                BeginInvoke(new Action(SelfTest));
        };
        VisibleChanged += delegate
        {
            if (!ready || closing)
                return;
            if (!Visible)
            {
                Bind(0);
                preview = null;
                if (pass)
                    SetPass(false);
                passNotice = 0;
            }
            else if (testDir == null)
                Bind(wantedKey);
            SyncInput();
            nextMenu = 0;
        };
        FormClosed += delegate
        {
            closing = true;
            timer.Stop();
            SaveSettings();
            input.Dispose();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            timer.Dispose();
            layer.Dispose();
            art.Dispose();
            icon.Dispose();
        };
    }

    void HandleTap()
    {
        if (preview != null && preview.Kind == 10)
            preview = null;
        m.Tap(T);
        if (pass || preview != null || menu.Visible || pressed)
            m.CancelGlance();
        Fast();
    }

    void Fast()
    {
        if (timer.Interval != 15)
            timer.Interval = 15;
    }

    void SyncInput()
    {
        CancelGesture();
        Array.Clear(localButton, 0, localButton.Length);
        m.Reset(T);
        registered = false;
        if (Visible && !m.P.paused && IsHandleCreated)
        {
            registered = input.Start(Handle);
            if (!registered)
                Notify("键鼠联动暂时没连上。请右键选择「重试键鼠联动」。");
        }
        else
            input.Stop();
    }

    void TrayUp(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Middle)
        {
            if (Visible)
                SetPass(!pass);
            else
                RestorePet();
        }
    }

    void SetPass(bool value)
    {
        m.CancelGlance();
        CancelGesture();
        int f = GetStyle(Handle, -20);
        SetStyle(Handle, -20, value ? f | 32 : f & ~32);
        SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x37);
        bool old = pass;
        pass = (GetStyle(Handle, -20) & 32) != 0;
        if (old != pass)
        {
            passNotice = T + 1.35;
        }

        if (pass != value)
            Notify("这次没能切换穿透，请从托盘重试。");
        nextMenu = 0;
        Fast();
        Render();
    }

    void RestorePet()
    {
        preview = null;
        SetPass(false);
        if (!Visible)
            Show();
        Limit();
        TopMost = stay;
        SetWindowPos(Handle, stay ? new IntPtr(-1) : IntPtr.Zero, at.X, at.Y, size, size, 0x10);
        m.Pet(T);
        Fast();
        Render();
    }

    void ResizePet(int n)
    {
        if (size == n)
            return;
        Layer replacement;
        try
        {
            replacement = new Layer(n);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Notify("暂时无法调整大小，已保留当前尺寸。");
            return;
        }

        int diff = n - size;
        at.Offset(-diff / 2, -diff);
        size = n;
        Limit();
        Layer previousLayer = layer;
        layer = replacement;
        previousLayer.Dispose();
        SetBounds(at.X, at.Y, n, n);
        Render();
        SaveSettings();
    }

    void Notify(string text)
    {
        if (testDir == null && tray.Visible)
            tray.ShowBalloonTip(4500, NameText, text, ToolTipIcon.Info);
    }

    void Play(int kind)
    {
        m.CancelGlance();
        if (kind >= 0 && !Visible)
            Show();
        preview = kind < 0 ? null : new Showcase(kind);
        previewStart = T;
        Fast();
        Render();
    }

    Pose Display()
    {
        if (preview == null)
            return m.P;
        Pose p = preview.Frame(T - previewStart);
        if (p == null)
        {
            preview = null;
            return m.P;
        }

        p.tick = m.P.tick;
        p.remind = m.P.remind;
        return p;
    }

    void Render()
    {
        if (IsHandleCreated && !closing && Visible)
            RenderAt(pass ? Cursor.Position : Point.Empty);
    }

    void RenderAt(Point cursor)
    {
        fading = layer.Fade(new Point(cursor.X - at.X, cursor.Y - at.Y), pass, T);
        Pose p = Display();
        p.notice = T < passNotice ? (pass ? "穿透开启" : "穿透关闭") : null;
        layer.Draw(Handle, at, art, p, alpha);
    }

    void Step()
    {
        if (showSignal != null && showSignal.WaitOne(0))
            RestorePet();
        DateTime now = DateTime.Now;
        if (due != DateTime.MinValue && now >= due)
        {
            due = DateTime.MinValue;
            remindUntil = T + 20;
            nextMenu = 0;
            Notify("时间到啦，抬头歇一会儿吧。");
        }

        m.P.remind = T < remindUntil;
        if (T >= nextMenu)
        {
            nextMenu = T + 1;
            tray.Text = NameText + (pass ? "　穿透中" : "") + (activeKey == 0 ? "" : "　" + KeyName(activeKey)) + (m.P.remind ? "　时间到啦" : due == DateTime.MinValue ? (m.P.paused ? "　联动已暂停" : "　右键设置，双击找回") : "　提醒 " + DueLabel(due, now));
        }

        m.P.tick = due == DateTime.MinValue ? 0 : Math.Max(.001, Math.Min(1, (due - now).TotalSeconds / Math.Max(1, (due - started).TotalSeconds)));
        if (!Visible)
        {
            timer.Interval = 220;
            return;
        }

        Point pointer = registered || pressed ? Cursor.Position : Point.Empty;
        double nowSeconds = T;
        if (pressed)
            TrackGesture(pointer, nowSeconds);
        bool hover = registered && !pass && !pressed && !menu.Visible && IsHead(pointer, m.P.idle) && OverWindow(pointer);
        m.HoverHead(nowSeconds, hover || headPress);
        Point cursor = registered ? pointer : Point.Empty;
        Rectangle r = registered ? Screen.FromPoint(cursor).Bounds : new Rectangle(0, 0, 1, 1);
        bool allowGlance = !pass && !pressed && !menu.Visible && preview == null && T >= passNotice;
        bool live = m.Step(T, cursor, r, nap, registered, allowGlance);
        Render();
        // Even at rest the cup, hair and floating sleep marks move. A 65 ms idle
        // tick made these slow gestures visibly advance in steps on a 60 Hz display.
        int ms = live || pressed || preview != null || fading || layer.Transitioning ? 15 : m.P.idle != 0 || pass ? 30 : 45;
        if (timer.Interval != ms)
            timer.Interval = ms;
    }

    bool OverWindow(Point screen)
    {
        if (pass || !Visible || !IsHandleCreated)
            return false;
        var local = new Point(screen.X - at.X, screen.Y - at.Y);
        return layer.Hit(local) && WindowFromPoint(screen) == Handle;
    }

    void RouteButton(int button, bool down, Point screen, double time)
    {
        if (button < 0 || button >= localButton.Length)
            return;
        if (down)
            localButton[button] = !pass && (pressed || menu.Visible || OverWindow(screen));
        if (!localButton[button])
            m.Button(time, button, down);
        if (!down)
            localButton[button] = false;
        Fast();
    }

    PointF CanvasPoint(Point screen)
    {
        return new PointF((screen.X - at.X) * 1600f / size, (screen.Y - at.Y) * 1600f / size);
    }

    static float HairY(int pose)
    {
        return pose == 3 ? 535f : 410f;
    }

    bool IsHead(Point screen, int pose)
    {
        PointF p = CanvasPoint(screen);
        double x = (p.X - 800) / 554, y = (p.Y - HairY(pose)) / 333;
        return x * x + y * y <= 1;
    }

    PointF HairContact(Point screen)
    {
        PointF p = CanvasPoint(screen);
        float centerY = HairY(pressedPose);
        double x = (p.X - 800) / 435, y = (p.Y - centerY) / 200;
        double limit = Math.Max(1, Math.Sqrt(x * x + y * y));
        double side = x / limit;
        double hairline = (pressedPose == 3 ? 517 : 293) + 133 * side * side;
        return new PointF((float)(800 + 435 * side), (float)Math.Max(hairline, centerY + 200 * y / limit));
    }

    void Down(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
            BeginGesture(PointToScreen(e.Location), T);
    }

    void BeginGesture(Point screen, double time)
    {
        if (pass || pressed)
            return;
        m.CancelGlance();
        if (preview != null)
        {
            Pose shown = Display();
            if (shown != m.P && shown.idle > 0 && IsHead(screen, shown.idle))
                m.TakeOverIdle(time, shown);
            preview = null;
        }

        pressed = true;
        grab = screen;
        start = at;
        pressTime = time;
        pressedPose = m.P.idle;
        headPress = IsHead(screen, pressedPose);
        if (headPress)
        {
            var hit = HairContact(screen);
            m.HoverHead(time, true);
            m.HeadPress(time, hit.X, hit.Y);
        }

        Capture = true;
        Fast();
    }

    void TrackGesture(Point screen, double time)
    {
        if (!pressed || pass)
            return;
        int dx = screen.X - grab.X, dy = screen.Y - grab.Y;
        int threshold = Math.Max(4, (int)Math.Round(size * .02));
        if (!dragging && !rubbing)
        {
            if (headPress && time - pressTime >= HoldSeconds)
            {
                rubbing = true;
                var origin = HairContact(grab);
                m.RubStart(time, origin.X, origin.Y);
            }
            else if (dx * dx + dy * dy >= threshold * threshold)
            {
                dragging = true;
                headPress = false;
                m.CancelTouch(time);
            }
        }

        if (rubbing)
        {
            var hit = HairContact(screen);
            m.RubMove(time, hit.X, hit.Y);
            bool hide = new Rectangle(at, new Size(size, size)).Contains(screen);
            if (hide != cursorHidden)
            {
                Cursor.Current = hide ? null : Cursors.Default;
                cursorHidden = hide;
            }
        }
        else if (dragging)
            at = new Point(start.X + dx, start.Y + dy);
    }

    void Up(object sender, MouseEventArgs e)
    {
        if (pass)
            return;
        if (e.Button == MouseButtons.Right)
        {
            CancelGesture();
            SetForegroundWindow(Handle);
            menu.Show(Cursor.Position);
            return;
        }

        if (e.Button != MouseButtons.Left || !pressed)
            return;
        EndGesture(PointToScreen(e.Location), T);
    }

    void ReleasePointer()
    {
        pressed = dragging = rubbing = headPress = false;
        if (Capture)
            Capture = false;
        if (cursorHidden)
        {
            Cursor.Current = Cursors.Default;
            cursorHidden = false;
        }
    }

    void CancelGesture()
    {
        if (!pressed)
            return;
        bool reposition = dragging;
        m.CancelTouch(T);
        ReleasePointer();
        if (reposition)
        {
            Limit();
            SaveSettings();
        }
    }

    void EndGesture(Point screen, double time)
    {
        if (!pressed)
            return;
        TrackGesture(screen, time);
        bool touchedHead = headPress && !dragging;
        if (dragging)
        {
            Limit();
            SaveSettings();
        }
        else if (rubbing)
            m.RubEnd(time);
        else if (headPress)
        {
            var hit = HairContact(screen);
            m.ShortPat(time, hit.X, hit.Y);
        }
        else
            m.MouseMode(time);
        if (touchedHead)
            m.Step(time, screen, Screen.FromPoint(screen).Bounds, nap, registered);
        DismissReminder();
        ReleasePointer();
        Fast();
        Render();
    }

    protected override void WndProc(ref Message msg)
    {
        if (msg.Msg == 0x20 && rubbing && cursorHidden)
        {
            Cursor.Current = null;
            msg.Result = new IntPtr(1);
            return;
        }

        if (msg.Msg == 0x312 && Visible && activeKey != 0 && msg.WParam.ToInt32() == 1100 + activeKey)
        {
            SetPass(!pass);
            return;
        }

        if (msg.Msg == 0xff && input != null)
            input.Handle(msg.WParam, msg.LParam);
        if (msg.Msg == 0x84 && layer != null)
        {
            long v = msg.LParam.ToInt64();
            Point p = PointToClient(new Point(unchecked((short)v), unchecked((short)(v >> 16))));
            if (pass || !layer.Hit(p))
            {
                msg.Result = new IntPtr(-1);
                return;
            }
        }

        if (msg.Msg == 0x21)
        {
            msg.Result = new IntPtr(3);
            return;
        }

        if (msg.Msg == 0x7e && ready && !closing)
        {
            BeginInvoke(new Action(delegate
            {
                Limit();
                Render();
            }));
        }

        base.WndProc(ref msg);
    }

    static ToolStripMenuItem Item(ToolStripItemCollection list, string title, Action action, bool check = false)
    {
        var x = new ToolStripMenuItem(title);
        x.Checked = check;
        if (action != null)
            x.Click += delegate
            {
                action();
            };
        list.Add(x);
        return x;
    }

    static string DueLabel(DateTime target, DateTime now)
    {
        string day = target.Date == now.Date ? "" : target.Date == now.Date.AddDays(1) ? "明天 " : target.ToString("MM-dd ");
        return day + target.ToString("HH:mm");
    }

    void DismissReminder()
    {
        remindUntil = 0;
        m.P.remind = false;
        nextMenu = 0;
    }

    void SetDue(int minutes)
    {
        if (due != DateTime.MinValue)
        {
            string question = "已有 " + DueLabel(due, DateTime.Now) + " 的提醒。要改为从现在起 " + minutes + " 分钟后吗？";
            if (MessageBox.Show(this, question, "替换休息提醒", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
        }

        DismissReminder();
        started = DateTime.Now;
        due = started.AddMinutes(minutes);
        Notify("好，我会在 " + DueLabel(due, started) + " 提醒你。保持桌宠运行就好。");
    }

    void CustomTime()
    {
        using (var f = new Form
        {
            Text = "稍后提醒我",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterScreen,
            ClientSize = new Size(285, 113),
            TopMost = true,
            Icon = icon
        })
        {
            var label = new Label
            {
                Text = "多少分钟后提醒你？",
                AutoSize = true,
                Location = new Point(15, 18)
            };
            var val = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 1440,
                Value = 25,
                Location = new Point(176, 14),
                Width = 90
            };
            var ok = new Button
            {
                Text = "开始",
                Location = new Point(104, 62),
                DialogResult = DialogResult.OK
            };
            var no = new Button
            {
                Text = "取消",
                Location = new Point(190, 62),
                DialogResult = DialogResult.Cancel
            };
            f.Controls.AddRange(new Control[] { label, val, ok, no });
            f.AcceptButton = ok;
            f.CancelButton = no;
            if (f.ShowDialog() == DialogResult.OK)
                SetDue((int)val.Value);
        }
    }

    void OpenPath(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch
        {
            Notify("这个位置暂时打不开，请检查文件有没有移动。");
        }
    }

    string Guide()
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        string html = Path.Combine(dir, "操作指南.html");
        return File.Exists(html) ? html : Path.Combine(dir, "使用说明.txt");
    }

    void RefreshMenu()
    {
        while (menu.Items.Count > 0)
        {
            var v = menu.Items[0];
            menu.Items.RemoveAt(0);
            v.Dispose();
        }

        var l = menu.Items;
        var name = Item(l, NameText, null);
        name.Enabled = false;
        var play = Item(l, "动作预览", null).DropDownItems;
        Item(play, Showcase.Names[10], delegate { Play(10); }, preview != null && preview.Kind == 10);
        play.Add(new ToolStripSeparator());
        for (int i = 0; i < 10; i++)
        {
            int k = i;
            Item(play, Showcase.Names[k], delegate
            {
                Play(k);
            }, preview != null && preview.Kind == k);
        }

        play.Add(new ToolStripSeparator());
        Item(play, "结束预览", delegate
        {
            Play(-1);
        }).Enabled = preview != null;
        Item(l, "操作指南", delegate
        {
            string path = Guide();
            if (File.Exists(path))
                OpenPath(path);
            else
                MessageBox.Show(this, "右键可切换动作、暂停键鼠联动或退出。双击托盘图标可找回桌宠并关闭穿透。完整图文指南需解压整个发布包。", NameText);
        });
        l.Add(new ToolStripSeparator());
        Item(l, Visible ? "先藏起来" : "显示桌宠", delegate
        {
            if (Visible)
                Hide();
            else
                RestorePet();
        });
        Item(l, "找回到主屏右下角", delegate
        {
            Home();
            RestorePet();
            SaveSettings();
        });
        l.Add(new ToolStripSeparator());
        var mode = Item(l, "动作模式", null).DropDownItems;
        Item(mode, "自动切换", delegate
        {
            preview = null;
            m.Auto = true;
            m.P.duo = false;
            m.Reset(T);
            SaveSettings();
        }, m.Auto);
        Item(mode, "键盘和鼠标", delegate
        {
            preview = null;
            m.Auto = false;
            m.P.duo = false;
            m.Reset(T);
            SaveSettings();
        }, !m.Auto && !m.P.duo);
        Item(mode, "双手交替打字", delegate
        {
            preview = null;
            m.Auto = false;
            m.P.duo = true;
            m.Reset(T);
            SaveSettings();
        }, !m.Auto && m.P.duo);
        mode.Add(new ToolStripSeparator());
        Item(mode, "停笔时偶尔抬眼", delegate
        {
            m.GlanceEnabled = !m.GlanceEnabled;
            m.CancelGlance();
            SaveSettings();
        }, m.GlanceEnabled);
        Item(l, m.P.paused ? "恢复键鼠联动" : (Visible && !registered ? "重试键鼠联动" : "暂停键鼠联动"), delegate
        {
            m.P.paused = !(m.P.paused || Visible && !registered);
            SyncInput();
            SaveSettings();
        });
        Item(l, "闲时发呆和喝水", delegate
        {
            m.Leisure = !m.Leisure;
            m.Wake(T);
            SaveSettings();
        }, m.Leisure);
        Item(l, "闲下来会打盹", delegate
        {
            nap = !nap;
            m.Wake(T);
            SaveSettings();
        }, nap);
        Item(l, "保持置顶", delegate
        {
            stay = !stay;
            TopMost = stay;
            SaveSettings();
        }, stay);
        var passItem = Item(l, "鼠标穿透（托盘双击恢复）", delegate
        {
            SetPass(!pass);
        }, pass);
        passItem.Enabled = Visible;
        passItem.ShortcutKeyDisplayString = activeKey == 0 ? "" : KeyName(activeKey);
        var hotkeys = Item(l, "穿透快捷键", null);
        hotkeys.Enabled = Visible;
        var keys = hotkeys.DropDownItems;
        foreach (int key in new[]
        {
            1,
            2,
            8,
            9,
            10,
            0
        })
        {
            int n = key;
            Item(keys, KeyName(n), delegate
            {
                if (Bind(n))
                {
                    wantedKey = n;
                    SaveSettings();
                }
            }, activeKey == n);
        }

        var sizes = Item(l, "大小与透明度", null).DropDownItems;
        foreach (int n in new[]
        {
            144,
            192,
            256,
            320,
            400,
            480
        })
        {
            int k = n;
            Item(sizes, n + " 像素", delegate
            {
                ResizePet(k);
            }, size == n);
        }

        sizes.Add(new ToolStripSeparator());
        foreach (int pct in new[]
        {
            100,
            85,
            65,
            45
        })
        {
            byte a = (byte)Math.Round(255 * pct / 100.0);
            Item(sizes, "不透明度 " + pct + "%", delegate
            {
                alpha = a;
                Render();
                SaveSettings();
            }, alpha == a);
        }

        l.Add(new ToolStripSeparator());
        var remind = Item(l, due == DateTime.MinValue ? "休息提醒" : "提醒设在 " + DueLabel(due, DateTime.Now), null).DropDownItems;
        foreach (int n in new[]
        {
            5,
            25,
            45,
            60
        })
        {
            int k = n;
            Item(remind, n + " 分钟后", delegate
            {
                SetDue(k);
            });
        }

        Item(remind, "自定分钟数…", CustomTime);
        if (due != DateTime.MinValue)
            Item(remind, "取消这次提醒", delegate
            {
                due = DateTime.MinValue;
                m.P.tick = 0;
                nextMenu = 0;
                Notify("已取消这次提醒。");
            });
        if (T < remindUntil)
            Item(l, "收起本次提醒", delegate
            {
                DismissReminder();
                Render();
            });
        l.Add(new ToolStripSeparator());
        Item(l, "退出桌宠", Close);
    }

    [STAThread]
    static void Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string test = args.Length == 2 && args[0] == "--self-test" ? Path.GetFullPath(args[1]) : null;
        try
        {
            if (test != null)
            {
                Directory.CreateDirectory(test);
                Application.Run(new Pet(null, test));
                return;
            }

            bool first;
            using (var mutex = new Mutex(true, @"Local\DragonKeyPet_v1", out first))
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\DragonKeyPet_Show_v1"))
            {
                if (!first)
                {
                    signal.Set();
                    return;
                }

                Application.Run(new Pet(signal, null));
                mutex.ReleaseMutex();
            }
        }
        catch (Exception e)
        {
            Environment.ExitCode = 1;
            if (test != null)
                TestError(test, e);
            else
                MessageBox.Show("启动失败，请确认程序完整，或重新解压后再试。错误类型 " + e.GetType().Name, NameText);
        }
    }
}
