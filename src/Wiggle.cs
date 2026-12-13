using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

sealed class Wiggle : ApplicationContext {
    const string Name = "Wiggle";
    const int WH_MOUSE_LL = 14, WM_MOUSEMOVE = 0x0200;
    delegate IntPtr MouseHookProc(int code, IntPtr message, IntPtr data);
    [StructLayout(LayoutKind.Sequential)]
    struct MouseHookData { public Point point; public uint mouseData, flags, time; public IntPtr extraInfo; }
    [DllImport("user32")] static extern IntPtr SetWindowsHookEx(int hook, MouseHookProc callback, IntPtr module, uint threadId);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32")] static extern IntPtr CreateCursor(IntPtr instance, int xHotspot, int yHotspot, int width, int height, byte[] andMask, byte[] xorMask);
    [DllImport("user32")] static extern bool DestroyCursor(IntPtr cursor);
    [DllImport("user32")] static extern bool SetSystemCursor(IntPtr cursor, uint id);
    [DllImport("user32")] static extern bool SystemParametersInfo(uint action, uint parameter, IntPtr data, uint flags);
    static string T(string en, string zh) {
        return System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? zh : en;
    }
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wiggle");
    static readonly string Settings = Path.Combine(Folder, "settings.txt");
    static readonly string CursorOverrideMarker = Path.Combine(Folder, "system-cursor-overridden.flag");
    static readonly string Startup = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Wiggle.lnk");
    static readonly uint[] SystemCursorIds = {32512, 32513, 32514, 32515, 32516, 32642, 32643, 32644, 32645, 32646, 32648, 32649, 32650, 32651};
    const uint SPI_SETCURSORS = 0x0057;
    readonly Gesture gesture = new Gesture();
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly PointerOverlay overlay = new PointerOverlay();
    readonly EventWaitHandle preview;
    readonly MouseHookProc mouseHookProc;
    IntPtr mouseHook;
    bool paused;
    bool systemCursorsReplaced;
    Point last;
    long began = -1, holdUntil;
    int threshold = 38, multiplier = 30, pointerStyle;
    double dpi = 1;
    IntPtr monitor;
    Point lastHookPoint;
    long lastHookMove;
    double motionIntensity;
    [StructLayout(LayoutKind.Sequential)]
    struct CursorState { public int size, flags; public IntPtr cursor; public Point point; }
    [DllImport("user32")] static extern bool GetCursorInfo(ref CursorState cursor);
    [DllImport("user32")] static extern bool GetCursorPos(out Point point);
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32")] static extern IntPtr MonitorFromPoint(Point point, uint flags);
    [DllImport("shcore")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

    Wiggle(EventWaitHandle preview) {
        this.preview = preview;
        mouseHookProc = OnMouseHook;
        mouseHook = SetWindowsHookEx(WH_MOUSE_LL, mouseHookProc, IntPtr.Zero, 0);
        LoadSettings();
        var menu = new ContextMenuStrip();
        menu.Items.Add(T("Preview", "试播放大"), null, delegate { Begin(clock.ElapsedMilliseconds); });
        var pause = new ToolStripMenuItem(T("Pause detection", "暂停甩动识别")) { CheckOnClick = true };
        pause.CheckedChanged += delegate { paused = pause.Checked; began = -1; HideOverlayAndRestoreCursor(); };
        menu.Items.Add(pause);
        AddOptions(menu, T("Sensitivity", "甩动灵敏度"), new[] {T("High", "灵敏"), T("Normal", "标准"), T("Low", "稳健")}, new[] {25, 38, 56}, delegate { return threshold; }, delegate(int v) { threshold = v; SaveSettings(); });
        AddOptions(menu, T("Magnification", "放大倍率"), new[] {"2×", "2.5×", "3×", "4×", "5×"}, new[] {20, 25, 30, 40, 50}, delegate { return multiplier; }, delegate(int v) { multiplier = v; SaveSettings(); });
        AddOptions(menu, T("Pointer style", "指针样式"), new[] {T("Bold arrow", "醒目箭头"), T("Neon glow", "霓虹光效"), T("Pulse ring", "脉冲光环")}, new[] {0, 1, 2}, delegate { return pointerStyle; }, delegate(int v) { pointerStyle = v; SaveSettings(); });
        var startup = new ToolStripMenuItem(T("Start at sign-in", "登录 Windows 时启动"));
        startup.Click += delegate {
            try {
                if (File.Exists(Startup)) File.Delete(Startup);
                else {
                    Type type = Type.GetTypeFromProgID("WScript.Shell");
                    dynamic shell = Activator.CreateInstance(type);
                    dynamic link = shell.CreateShortcut(Startup);
                    link.TargetPath = Application.ExecutablePath;
                    link.Arguments = "--quiet";
                    link.Save();
                }
            } catch (Exception ex) {
                MessageBox.Show(T("Could not change startup settings.\n", "无法修改启动项。\n") + ex.Message, Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };
        menu.Items.Add(startup);
        menu.Opening += delegate { startup.Checked = File.Exists(Startup); };
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(T("Quit", "退出"), null, delegate { ExitThread(); });
        tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        tray.Text = Name;
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { Begin(clock.ElapsedMilliseconds); };
        tray.Visible = true;
        timer.Interval = 15;
        timer.Tick += delegate { Tick(); };
        timer.Start();
    }
    static void AddOptions(ContextMenuStrip menu, string label, string[] labels, int[] values, Func<int> current, Action<int> set) {
        var group = new ToolStripMenuItem(label);
        for (int i=0; i<values.Length; i++) {
            int v = values[i];
            var item = new ToolStripMenuItem(labels[i]);
            item.Click += delegate { set(v); };
            group.DropDownItems.Add(item);
        }
        group.DropDownOpening += delegate {
            for (int i=0; i<values.Length; i++) ((ToolStripMenuItem)group.DropDownItems[i]).Checked = current() == values[i];
        };
        menu.Items.Add(group);
    }
    void LoadSettings() {
        try {
            var lines = File.ReadAllLines(Settings);
            int a, b;
            int c;
            if (lines.Length >= 2 && int.TryParse(lines[0], out a) && int.TryParse(lines[1], out b)) {
                if (a == 25 || a == 38 || a == 56) threshold = a;
                if (b == 20 || b == 25 || b == 30 || b == 40 || b == 50) multiplier = b;
                if (lines.Length >= 3 && int.TryParse(lines[2], out c) && c >= 0 && c <= 2) pointerStyle = c;
            }
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    void SaveSettings() {
        try { Directory.CreateDirectory(Folder); File.WriteAllLines(Settings, new[] {threshold.ToString(), multiplier.ToString(), pointerStyle.ToString()}); }
        catch (Exception ex) { MessageBox.Show(T("Could not save settings.\n", "无法保存设置。\n") + ex.Message, Name); }
    }
    static bool RestoreSystemCursorScheme() {
        bool restored = SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0);
        if (restored) {
            try { if (File.Exists(CursorOverrideMarker)) File.Delete(CursorOverrideMarker); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return restored;
    }
    bool ReplaceSystemCursors() {
        if (systemCursorsReplaced) return true;
        Directory.CreateDirectory(Folder);
        File.WriteAllText(CursorOverrideMarker, "restore");
        systemCursorsReplaced = true;
        byte[] andMask = {0x80, 0, 0, 0};
        byte[] xorMask = {0, 0, 0, 0};
        foreach (uint id in SystemCursorIds) {
            IntPtr blank = CreateCursor(IntPtr.Zero, 0, 0, 1, 1, andMask, xorMask);
            if (blank == IntPtr.Zero || !SetSystemCursor(blank, id)) {
                if (blank != IntPtr.Zero) DestroyCursor(blank);
                RestoreOverlayAndSystemCursors();
                return false;
            }
        }
        return true;
    }
    void RestoreOverlayAndSystemCursors() {
        overlay.Hide();
        if (systemCursorsReplaced && RestoreSystemCursorScheme()) systemCursorsReplaced = false;
    }
    void Begin(long now) { if (began < 0 || now > holdUntil) began = now; holdUntil = now + 680; }
    static double Ease(double x) { x = Math.Max(0, Math.Min(1, x)); return x*x*(3-2*x); }
    static double ScaleForMotion(double amount, double intensity, int multiplier) {
        return 1 + (multiplier/10.0-1)*amount*(0.55+0.45*Math.Max(0, Math.Min(1, intensity)));
    }
    void Tick() {
        var now = clock.ElapsedMilliseconds;
        if (preview.WaitOne(0)) Begin(now);
        var state = new CursorState { size = Marshal.SizeOf(typeof(CursorState)) };
        if (systemCursorsReplaced) {
            if (!GetCursorPos(out state.point)) { began = -1; HideOverlayAndRestoreCursor(); return; }
        } else if (!GetCursorInfo(ref state) || (state.flags & 1) == 0) {
            began = -1;
            HideOverlayAndRestoreCursor();
            return;
        }
        Point p = state.point;
        bool pressed = GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || GetAsyncKeyState(4) < 0 ||
            GetAsyncKeyState(5) < 0 || GetAsyncKeyState(6) < 0;
        UpdateMonitorDpi(p);
        if (mouseHook == IntPtr.Zero && gesture.Feed(p, now, pressed || paused, (int)(threshold*dpi))) Begin(now);
        if (pressed || now >= holdUntil + 230) { began = -1; HideOverlayAndRestoreCursor(); }
        if (began >= 0) {
            if (began + 150 < now && now < holdUntil && (Math.Abs(last.X-p.X) + Math.Abs(last.Y-p.Y)) >= 6)
                holdUntil = Math.Min(began + 2400, now + 480);
            var amount = Ease((now-began)/150.0) * (1-Ease((now-holdUntil)/230.0));
            overlay.Render(p, ScaleForMotion(amount, motionIntensity, multiplier), 255, dpi, pointerStyle);
            if (!systemCursorsReplaced && !ReplaceSystemCursors()) {
                began = -1;
                overlay.Hide();
                MessageBox.Show(T("Windows could not temporarily replace the system cursors.", "Windows 无法临时替换系统指针。"), Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        last = p;
    }
    void UpdateMonitorDpi(Point p) {
        var next = MonitorFromPoint(p, 2);
        if (next != monitor) {
            monitor = next;
            uint x, y;
            dpi = GetDpiForMonitor(monitor, 0, out x, out y) == 0 ? Math.Max(1, Math.Min(2.4, x / 96.0)) : 1;
        }
    }
    void TrackMotion(Point p, long now) {
        if (lastHookMove != 0) {
            long elapsed = Math.Max(1, now - lastHookMove);
            double dx = (p.X - lastHookPoint.X) / dpi;
            double dy = (p.Y - lastHookPoint.Y) / dpi;
            double speed = Math.Sqrt(dx*dx + dy*dy) * 1000.0 / elapsed;
            double sample = Math.Max(0, Math.Min(1, (speed - 350) / 1450.0));
            double decay = Math.Exp(-elapsed / 220.0);
            motionIntensity = Math.Max(sample, motionIntensity * decay);
        }
        lastHookPoint = p;
        lastHookMove = now;
    }
    IntPtr OnMouseHook(int code, IntPtr message, IntPtr data) {
        if (code >= 0 && message.ToInt32() == WM_MOUSEMOVE) {
            var move = (MouseHookData)Marshal.PtrToStructure(data, typeof(MouseHookData));
            bool pressed = GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || GetAsyncKeyState(4) < 0 ||
                GetAsyncKeyState(5) < 0 || GetAsyncKeyState(6) < 0;
            UpdateMonitorDpi(move.point);
            long now = clock.ElapsedMilliseconds;
            TrackMotion(move.point, now);
            if (gesture.Feed(move.point, now, pressed || paused, (int)(threshold*dpi))) Begin(now);
            if (systemCursorsReplaced) overlay.MoveTo(move.point);
        }
        return CallNextHookEx(mouseHook, code, message, data);
    }
    void HideOverlayAndRestoreCursor() {
        RestoreOverlayAndSystemCursors();
    }
    protected override void ExitThreadCore() { timer.Dispose(); tray.Visible = false; tray.Dispose(); HideOverlayAndRestoreCursor(); if (mouseHook != IntPtr.Zero) UnhookWindowsHookEx(mouseHook); overlay.Dispose(); base.ExitThreadCore(); }
    [STAThread] static int Main(string[] args) {
        if (Array.IndexOf(args, "--self-test") >= 0) return SelfTest();
        bool first;
        using(var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Wiggle.Preview", out first)) {
            bool quiet = Array.IndexOf(args, "--quiet") >= 0;
            if (!quiet) signal.Set();
            if (!first) return 0;
            if (File.Exists(CursorOverrideMarker)) RestoreSystemCursorScheme();
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.EnableVisualStyles();
            Application.Run(new Wiggle(signal));
        }
        return 0;
    }
    static int SelfTest() {
        if (!(ScaleForMotion(1, 0, 25) < ScaleForMotion(1, 0.5, 25) && ScaleForMotion(1, 0.5, 25) < ScaleForMotion(1, 1, 25))) return 8;
        if (Math.Abs(ScaleForMotion(1, 1, 25) - 2.5) > 0.001) return 9;
        if (Math.Abs(ScaleForMotion(1, 1, 40) - 4.0) > 0.001) return 10;
        if (Math.Abs(ScaleForMotion(1, 1, 50) - 5.0) > 0.001) return 11;
        if (!Run(new[] {0, 50, 0, 50, 0}, 70, false, false)) return 1;
        if (!Run(new[] {0, 50, 0, 50, 0}, 70, false, true)) return 2;
        if (Run(new[] {0, 50, 100, 150, 200}, 70, false, false)) return 3;
        if (Run(new[] {0, 50, 0, 50, 0}, 70, true, false)) return 4;
        if (Run(new[] {0, 50, 0, 50, 0}, 140, false, false)) return 5;
        if (Run(new[] {0, 22, 0, 22, 0}, 70, false, false)) return 6;
        if (!Run(new[] {-1900, -1840, -1900, -1840, -1900}, 70, false, false)) return 7;
        return 0;
    }
    static bool Run(int[] points, int step, bool drag, bool vertical) {
        var g = new Gesture();
        bool detected = false;
        for (int i=0;i<points.Length;i++)
            detected |= g.Feed(vertical? new Point(0,points[i]) : new Point(points[i],0), i*step, drag, 38);
        return detected;
    }
}
