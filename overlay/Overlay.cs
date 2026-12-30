// Windows overlay for Open Computer Use Guard: border, banner, approval popup, Esc and tray icon.
// Reads one JSON command per line on stdin and answers on stdout. Exits when stdin closes.
// Written for the C# 5 compiler that ships with Windows (see build.ps1).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class Native {
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; public SIZE(int w, int h) { W = w; H = h; } }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)] public struct KEY { public uint Vk, Scan, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSE { public POINT Pt; public uint Data, Flags, Time; public IntPtr Extra; }
    public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] public static extern bool GetWindowBand(IntPtr window, out uint band);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT point, uint flags);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT value, int size);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hwnd, uint relation);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint PrivateExtractIcons(string file, int index, int w, int h, IntPtr[] icons, uint[] ids, uint count, uint flags);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref POINT pos, ref SIZE size, IntPtr src, ref POINT srcPos, uint key, ref BLEND blend, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool MoveFileEx(string from, string to, uint flags);
    [DllImport("advapi32.dll")] public static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll")] public static extern bool GetTokenInformation(IntPtr token, int info, out int value, int size, out int returned);

    public static bool Elevated(uint pid) {
        IntPtr process = OpenProcess(0x1000, false, pid);
        if (process == IntPtr.Zero) return true;
        IntPtr token = IntPtr.Zero;
        try {
            int value, returned;
            if (!OpenProcessToken(process, 8, out token)) return true;
            return !GetTokenInformation(token, 20 /* TokenElevation */, out value, 4, out returned) || value != 0;
        } finally { if (token != IntPtr.Zero) CloseHandle(token); CloseHandle(process); }
    }

    public static string ProcessPath(uint pid) {
        IntPtr process = OpenProcess(0x1000, false, pid);
        if (process == IntPtr.Zero) return null;
        try {
            uint size = 2048;
            StringBuilder path = new StringBuilder((int)size);
            return QueryFullProcessImageName(process, 0, path, ref size) ? path.ToString() : null;
        } finally { CloseHandle(process); }
    }
}

// Low-level hooks live on their own thread so a busy UI can never delay the user's input.
// They act only on real hardware input: Windows marks simulated input as injected.
class InputWatch {
    public volatile bool EscArmed;
    public Action<string> OnIgnoredEsc;     // why an Esc press was not treated as a stop
    public Action OnEsc;                    // called on the hook thread
    public Action<bool, Point> OnMouse;     // down?, position
    Control host;
    IntPtr keyboard, mouse;
    Native.HookProc keyProc, mouseProc;
    bool swallowUp;

    public InputWatch() {
        ManualResetEvent ready = new ManualResetEvent(false);
        keyProc = Key; mouseProc = Mouse;
        Thread thread = new Thread(delegate() {
            host = new Control(); host.CreateControl(); IntPtr handle = host.Handle;
            ready.Set();
            Application.Run();
        });
        thread.IsBackground = true; thread.SetApartmentState(ApartmentState.STA); thread.Priority = ThreadPriority.Highest;
        thread.Start(); ready.WaitOne();
    }

    // Reinstalled on every use, because Windows can drop a hook silently.
    public bool Watch(bool keys, bool clicks) {
        return (bool)host.Invoke(new Func<bool>(delegate {
            if (keyboard != IntPtr.Zero) { Native.UnhookWindowsHookEx(keyboard); keyboard = IntPtr.Zero; }
            if (mouse != IntPtr.Zero) { Native.UnhookWindowsHookEx(mouse); mouse = IntPtr.Zero; }
            if (!keys) swallowUp = false;
            IntPtr module = Native.GetModuleHandle(null);
            if (keys) keyboard = Native.SetWindowsHookEx(13, keyProc, module, 0);
            if (clicks) mouse = Native.SetWindowsHookEx(14, mouseProc, module, 0);
            return (!keys || keyboard != IntPtr.Zero) && (!clicks || mouse != IntPtr.Zero);
        }));
    }

    IntPtr Key(int code, IntPtr w, IntPtr l) {
        if (code == 0) {
            Native.KEY key = (Native.KEY)Marshal.PtrToStructure(l, typeof(Native.KEY));
            bool real = (key.Flags & 0x12) == 0, up = (key.Flags & 0x80) != 0;
            if (key.Vk == 0x1B && !real && !up) OnIgnoredEsc("simulated key press");
            if (key.Vk == 0x1B && real) {
                if (up && swallowUp) { swallowUp = false; return (IntPtr)1; }
                bool chord = Native.GetAsyncKeyState(0x11) < 0 || Native.GetAsyncKeyState(0x12) < 0;
                if (!up && !swallowUp && (!EscArmed || chord)) OnIgnoredEsc(chord ? "Ctrl or Alt was down" : "nothing to stop");
                if (!up && EscArmed && !chord) { swallowUp = true; OnEsc(); return (IntPtr)1; }
                if (!up && swallowUp) return (IntPtr)1; // key repeat
            }
        }
        return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
    }

    IntPtr Mouse(int code, IntPtr w, IntPtr l) {
        if (code == 0 && ((int)w == 0x201 || (int)w == 0x202)) {
            Native.MOUSE data = (Native.MOUSE)Marshal.PtrToStructure(l, typeof(Native.MOUSE));
            if ((data.Flags & 3) == 0) OnMouse((int)w == 0x201, new Point(data.Pt.X, data.Pt.Y));
        }
        return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
    }
}

// Topmost, never takes focus, and (when ClickThrough) invisible to the mouse.
class LayeredWindow : Form {
    readonly bool clickThrough;
    public LayeredWindow(string title, bool clickThrough) {
        this.clickThrough = clickThrough;
        Text = title; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get { CreateParams p = base.CreateParams; p.ExStyle |= 0x08080088 | (clickThrough ? 0x20 : 0); return p; }
    }
    protected override void WndProc(ref Message m) {
        if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } // WM_MOUSEACTIVATE: MA_NOACTIVATE
        base.WndProc(ref m);
    }

    public void Present(Bitmap image, Point at) {
        Bounds = new Rectangle(at, image.Size);
        if (!Visible) Show();
        IntPtr screen = Native.GetDC(IntPtr.Zero), memory = Native.CreateCompatibleDC(screen);
        IntPtr bitmap = image.GetHbitmap(Color.FromArgb(0)), old = Native.SelectObject(memory, bitmap);
        try {
            Native.POINT pos = new Native.POINT(at.X, at.Y), zero = new Native.POINT(0, 0);
            Native.SIZE size = new Native.SIZE(image.Width, image.Height);
            Native.BLEND blend = new Native.BLEND(); blend.Alpha = 255; blend.Format = 1;
            if (!Native.UpdateLayeredWindow(Handle, screen, ref pos, ref size, memory, ref zero, 0, ref blend, 2))
                throw new Exception("drawing failed (" + Marshal.GetLastWin32Error() + ")");
        } finally {
            Native.SelectObject(memory, old); Native.DeleteObject(bitmap);
            Native.DeleteDC(memory); Native.ReleaseDC(IntPtr.Zero, screen);
        }
        Raise();
    }
    public void Raise() { Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13); }
    public bool ReallyVisible() {
        Native.RECT r; int cloaked;
        return Native.IsWindowVisible(Handle) && (Native.GetWindowLong(Handle, -20) & 8) != 0 && Native.GetWindowRect(Handle, out r) && r.R > r.L && r.B > r.T
            && Native.DwmGetWindowAttribute(Handle, 14, out cloaked, 4) == 0 && cloaked == 0;
    }
}

// A thin outline around the window being controlled. It sits directly above that window, not above everything,
// so whatever covers the window covers the outline too. Purely informative: a failure here never blocks an action.
class WindowFrame {
    class Side : Form {
        public readonly bool OnTop;
        public Side(bool onTop) {
            OnTop = onTop;
            // ShowInTaskbar stays on: turning it off gives each side a hidden owner window that gets in the way of stacking.
            // Clearing the app-window style below keeps it out of the taskbar and Alt+Tab instead.
            Text = "Open Computer Use Guard outline"; FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; BackColor = Draw.Glow; Bounds = new Rectangle(-32000, -32000, 1, 1);
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { CreateParams p = base.CreateParams; p.ExStyle = (p.ExStyle | 0x080800A0 | (OnTop ? 8 : 0)) & ~0x40000; return p; } }
    }
    const uint NoSizeMoveActivate = 0x13;
    static readonly IntPtr Topmost = (IntPtr)(-1), NotTopmost = (IntPtr)(-2);
    readonly Side[] sides = new Side[4];
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    IntPtr target;
    Rectangle drawn;
    bool iconic, zoomed;
    DateTime settled; // the outline waits until then, so it does not run ahead of a minimize or maximize animation

    public WindowFrame() { timer.Interval = 15; timer.Tick += delegate { try { Update(); } catch { Hide(); } }; }
    public IntPtr[] Handles { get { return Array.ConvertAll(sides, delegate(Side x) { return x == null ? IntPtr.Zero : x.Handle; }); } }

    public void Follow(IntPtr window) {
        if (window != target) { iconic = Native.IsIconic(window); zoomed = Native.IsZoomed(window); settled = DateTime.MinValue; }
        target = window;
        if (window == IntPtr.Zero) { timer.Stop(); Hide(); return; }
        Update(); timer.Start();
    }
    // Shown and hidden directly: Form.Show() may also change the stacking order.
    static void SetVisible(Side x, bool on) { if (Native.IsWindowVisible(x.Handle) != on) Native.SetWindowPos(x.Handle, IntPtr.Zero, 0, 0, 0, 0, NoSizeMoveActivate | 4 | (on ? 0x40u : 0x80u)); }
    void Hide() { foreach (Side x in sides) if (x != null) SetVisible(x, false); drawn = Rectangle.Empty; }

    static bool IsTopmost(IntPtr h) { return (Native.GetWindowLong(h, -20) & 8) != 0; }
    bool IsSide(IntPtr h) { foreach (Side x in sides) if (x.Handle == h) return true; return false; }

    public void Update() {
        Native.RECT r; int cloaked;
        bool nowIconic = Native.IsIconic(target), nowZoomed = Native.IsZoomed(target);
        if (nowIconic != iconic || nowZoomed != zoomed) { iconic = nowIconic; zoomed = nowZoomed; settled = DateTime.UtcNow.AddMilliseconds(250); }
        if (!Native.IsWindowVisible(target) || nowIconic || DateTime.UtcNow < settled
            || Native.DwmGetWindowAttribute(target, 14, out cloaked, 4) != 0 || cloaked != 0
            || Native.DwmGetWindowAttribute(target, 9, out r, 16) != 0 || r.R <= r.L || r.B <= r.T) { Hide(); return; }
        // Windows often ignores a background program changing always-on-top on an existing window, so make new ones instead.
        bool onTop = IsTopmost(target);
        if (sides[0] != null && sides[0].OnTop != onTop) { for (int i = 0; i < 4; i++) { sides[i].Dispose(); sides[i] = null; } drawn = Rectangle.Empty; }
        if (sides[0] == null) for (int i = 0; i < 4; i++) { sides[i] = new Side(onTop); Native.SetLayeredWindowAttributes(sides[i].Handle, 0, 255, 2); }
        int t = Math.Max(2, (int)(3 * Native.GetDpiForWindow(target) / 96f));
        Rectangle box = Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
        if (!Native.IsZoomed(target)) box.Inflate(t, t); // a maximized window has no room outside it
        if (box != drawn) {
            Rectangle[] at = { new Rectangle(box.X, box.Y, box.Width, t), new Rectangle(box.X, box.Bottom - t, box.Width, t),
                new Rectangle(box.X, box.Y + t, t, box.Height - 2 * t), new Rectangle(box.Right - t, box.Y + t, t, box.Height - 2 * t) };
            for (int i = 0; i < 4; i++) Native.SetWindowPos(sides[i].Handle, IntPtr.Zero, at[i].X, at[i].Y, at[i].Width, at[i].Height, 0x14);
            drawn = box;
        }
        Stack();
        foreach (Side x in sides) SetVisible(x, true);
    }

    // Puts the sides between the target and the nearest visible window above it. Invisible windows in between do not matter.
    void Stack() {
        bool topmost = sides[0].OnTop;
        // Some always-on-top Windows apps (Calculator's mini mode) sit in a layer above all others, which nothing can be placed in.
        // Always-on-top is as close as the outline gets; it shows because it is drawn around the window, not over it.
        uint layer, own;
        if (Native.GetWindowBand(target, out layer) && Native.GetWindowBand(sides[0].Handle, out own) && layer != own) return;
        IntPtr above = target; int inPlace = 0;
        while ((above = Native.GetWindow(above, 3)) != IntPtr.Zero) {
            if (IsSide(above)) inPlace++;
            else if (Native.IsWindowVisible(above)) break;
        }
        if (inPlace == 4) return;
        bool covered = above != IntPtr.Zero && IsTopmost(above) == topmost;
        foreach (Side x in sides) {
            // Straight to its place when something covers the target; going through the front would flash over that window.
            if (covered) { Native.SetWindowPos(x.Handle, above, 0, 0, 0, 0, NoSizeMoveActivate); continue; }
            Native.SetWindowPos(x.Handle, Topmost, 0, 0, 0, 0, NoSizeMoveActivate);
            if (!topmost) Native.SetWindowPos(x.Handle, NotTopmost, 0, 0, 0, 0, NoSizeMoveActivate); // now above all ordinary windows
        }
    }
}

static class Draw {
    // Yellow marks the agent at work and the default answer. Red means it was stopped. Everything else stays neutral.
    public static readonly Color Glow = Color.FromArgb(255, 208, 0), Red = Color.FromArgb(196, 48, 43),
        Surface = Color.FromArgb(44, 40, 33), Header = Color.FromArgb(64, 58, 47), Raised = Color.FromArgb(70, 63, 50), Edge_ = Color.FromArgb(92, 83, 65),
        Text = Color.FromArgb(249, 245, 234), Muted = Color.FromArgb(188, 178, 155), Ink = Color.FromArgb(31, 27, 12), Spent = Color.FromArgb(92, 78, 22);
    public static float Scale(Screen screen) {
        uint x, y;
        Native.POINT p = new Native.POINT(screen.Bounds.X + 1, screen.Bounds.Y + 1);
        return Native.GetDpiForMonitor(Native.MonitorFromPoint(p, 2), 0, out x, out y) == 0 ? x / 96f : 1f;
    }
    public static Font Font(float px, bool bold) { return new Font(bold ? "Segoe UI Semibold" : "Segoe UI", px, FontStyle.Regular, GraphicsUnit.Pixel); }
    public static Bitmap Canvas(int w, int h) { return new Bitmap(w, h, PixelFormat.Format32bppPArgb); }
    public static Graphics Begin(Bitmap image) {
        Graphics g = Graphics.FromImage(image);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        return g;
    }
    public static GraphicsPath Round(RectangleF r, float radius) {
        float d = radius * 2; GraphicsPath p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    // One edge of the glowing border. Alpha falls off with distance from the nearest screen edge.
    public static Bitmap Edge(Rectangle strip, Rectangle screen, int depth) {
        Bitmap image = Canvas(strip.Width, strip.Height);
        BitmapData data = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.WriteOnly, image.PixelFormat);
        int[] pixels = new int[strip.Width * strip.Height];
        for (int y = 0; y < strip.Height; y++) for (int x = 0; x < strip.Width; x++) {
            int sx = strip.X + x, sy = strip.Y + y;
            int d = Math.Min(Math.Min(sx - screen.X, screen.Right - 1 - sx), Math.Min(sy - screen.Y, screen.Bottom - 1 - sy));
            if (d >= depth) continue;
            float f = 1f - d / (float)depth;
            int a = d < depth / 7 ? 255 : (int)(200 * f * f);
            pixels[y * strip.Width + x] = (a << 24) | (Glow.R * a / 255 << 16) | (Glow.G * a / 255 << 8) | (Glow.B * a / 255);
        }
        Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        image.UnlockBits(data);
        return image;
    }

    // GDI text, as in standard Windows dialogs. It is much sharper than GDI+ text but needs a solid color behind it.
    const TextFormatFlags Base = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    public const TextFormatFlags Wrap = Base | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis, FilePath = Base | TextFormatFlags.SingleLine | TextFormatFlags.PathEllipsis;
    public static float Width(string text, Font font) { return TextRenderer.MeasureText(text, font, new Size(10000, 1000), Base | TextFormatFlags.SingleLine).Width; }
    public static float Height(string text, Font font, float width) { return TextRenderer.MeasureText(text, font, new Size((int)width, 10000), Wrap).Height; }
    public static void Write(Graphics g, string text, Font font, Color color, Color behind, RectangleF box, TextFormatFlags flags) {
        TextRenderer.DrawText(g, text, font, Rectangle.Round(box), color, behind, flags);
    }
    public static void Label(Graphics g, string text, Font font, Color color, Color behind, RectangleF box) {
        Write(g, text, font, color, behind, box, Base | TextFormatFlags.SingleLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.PreserveGraphicsClipping);
    }
    public static void Fill(Graphics g, RectangleF box, float radius, Color color) { using (Brush b = new SolidBrush(color)) using (GraphicsPath p = Round(box, radius)) g.FillPath(b, p); }
    public static void Shadow(Graphics g, RectangleF box, float radius, float spread) {
        for (int i = 14; i >= 1; i--) {
            float grow = spread * i / 14f;
            Fill(g, new RectangleF(box.X - grow, box.Y - grow + spread / 4, box.Width + 2 * grow, box.Height + 2 * grow), radius + grow, Color.FromArgb(1 + (14 - i) * 9 / 14, 0, 0, 0));
        }
    }

    // Yellow with an Esc key while the agent is active; a plain red notice otherwise.
    public static Bitmap Banner(string text, bool showEsc, float s) {
        using (Font strong = Font(15 * s, true)) using (Font key = Font(12 * s, true)) {
            float m = 12 * s, pad = 20 * s, h = 40 * s, text1 = Width(text, strong), text2 = showEsc ? Width("to stop", strong) : 0, cap = 36 * s;
            float w = pad * 2 + text1 + (showEsc ? 20 * s + cap + 8 * s + text2 : 0);
            Bitmap image = Canvas((int)(w + 2 * m), (int)(h + 2 * m));
            using (Graphics g = Begin(image)) {
                Color ink = showEsc ? Ink : Color.White;
                RectangleF box = new RectangleF(m, m, w, h);
                Shadow(g, box, h / 2, m * 0.75f);
                Fill(g, box, h / 2, showEsc ? Glow : Red);
                float x = m + pad;
                Label(g, text, strong, ink, showEsc ? Glow : Red, new RectangleF(x - 4 * s, m, text1 + 8 * s, h)); x += text1 + 20 * s;
                if (showEsc) {
                    RectangleF k = new RectangleF(x, m + 9 * s, cap, 22 * s);
                    Fill(g, k, 5 * s, Ink); Label(g, "Esc", key, Glow, Ink, k); x += cap + 8 * s;
                    Label(g, "to stop", strong, ink, Glow, new RectangleF(x - 4 * s, m, text2 + 8 * s, h));
                }
            }
            return image;
        }
    }

    public static Bitmap AppIcon(string path, int size) {
        try {
            IntPtr[] icons = new IntPtr[1]; uint[] ids = new uint[1];
            if (Native.PrivateExtractIcons(path, 0, size, size, icons, ids, 1, 0) == 1 && icons[0] != IntPtr.Zero)
                try { using (Icon icon = Icon.FromHandle(icons[0])) return icon.ToBitmap(); } finally { Native.DestroyIcon(icons[0]); }
        } catch { }
        try { using (Icon icon = Icon.ExtractAssociatedIcon(path)) return icon.ToBitmap(); } catch { return null; }
    }
}

class Popup : LayeredWindow {
    static readonly string[] Labels = { "Allow for this session", "Allow once", "Deny" }, Decisions = { "session", "once", "deny" };
    readonly RectangleF[] buttons = new RectangleF[3];
    readonly string title, path, action, initial, scope;
    readonly float s, titleHeight, scopeHeight, headerHeight;
    readonly RectangleF card;
    readonly Point at;
    readonly Bitmap icon;
    readonly Stopwatch age = Stopwatch.StartNew();
    readonly int seconds;
    int pressed = -1, drawn = -1; // drawn: how many pixels of the Deny button have drained
    public readonly object Id;

    public Popup(object id, string agent, string app, string path, string action, int seconds, float scale) : base("Open Computer Use Guard - permission request", false) {
        Id = id; title = "Let " + (agent == "" ? "the AI agent" : agent) + " use " + app + "?";
        scope = "Allowing the session lets " + (agent == "" ? "it" : agent) + " see and control this app until you press Esc or the thread ends."; initial = app.Substring(0, 1).ToUpper(); this.path = path; this.action = action; this.seconds = seconds;
        Screen screen = Screen.FromPoint(Cursor.Position);
        s = scale > 0 ? scale : Draw.Scale(screen);
        icon = Draw.AppIcon(path, (int)(44 * s));
        using (Font heading = Draw.Font(20 * s, true)) titleHeight = Math.Min(Draw.Height(title, heading, 290 * s), 86 * s);
        using (Font body = Draw.Font(13 * s, false)) scopeHeight = Draw.Height(scope, body, 352 * s);
        headerHeight = (float)Math.Round(20 * s + titleHeight + 4 * s + 18 * s + 18 * s);
        float m = 24 * s, top = headerHeight + 20 * s + 24 * s + scopeHeight + 28 * s;
        card = new RectangleF(m, m, 400 * s, top + 3 * 38 * s + 2 * 8 * s + 24 * s);
        for (int i = 0; i < 3; i++) buttons[i] = new RectangleF(m + 24 * s, m + top + i * 46 * s, 352 * s, 38 * s);
        at = new Point(screen.Bounds.X + (int)(screen.Bounds.Width - card.Width - 2 * m) / 2, screen.Bounds.Y + (int)(screen.Bounds.Height - card.Height - 2 * m) / 2);
    }
    protected override void Dispose(bool disposing) { if (disposing && icon != null) icon.Dispose(); base.Dispose(disposing); }
    public bool Expired { get { return age.Elapsed.TotalSeconds >= seconds; } }

    public void Refresh(bool force) {
        double left = Math.Max(0, seconds - age.Elapsed.TotalSeconds);
        int now = Drained(left);
        if (!force && now == drawn) { Raise(); return; }
        drawn = now;
        using (Bitmap image = Render(left)) Present(image, at);
    }
    int Drained(double left) { return (int)Math.Round(buttons[2].Width * (1 - left / Math.Max(1, seconds))); }

    public Bitmap Render(double left) {
        Bitmap image = Draw.Canvas((int)(card.Width + 48 * s), (int)(card.Height + 48 * s));
        using (Graphics g = Draw.Begin(image))
        using (Font heading = Draw.Font(20 * s, true)) using (Font lead = Draw.Font(15 * s, false)) using (Font body = Draw.Font(13 * s, false)) using (Font small = Draw.Font(12 * s, false)) using (Font label = Draw.Font(13 * s, true))
        using (Pen edge = new Pen(Draw.Edge_, s))
        using (GraphicsPath shape = Draw.Round(card, 10 * s)) {
            Draw.Shadow(g, card, 10 * s, 20 * s);
            Draw.Fill(g, card, 10 * s, Draw.Surface);
            g.SetClip(shape);
            using (Brush b = new SolidBrush(Draw.Header)) g.FillRectangle(b, card.X, card.Y, card.Width, headerHeight);
            g.ResetClip();
            g.DrawPath(edge, shape);

            float x = card.X + 86 * s, w = 290 * s, y = card.Y + 20 * s, iconY = card.Y + (headerHeight - 44 * s) / 2;
            if (icon != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(icon, card.X + 24 * s, iconY, 44 * s, 44 * s); }
            else {
                RectangleF tile = new RectangleF(card.X + 24 * s, iconY, 44 * s, 44 * s);
                Draw.Fill(g, tile, 6 * s, Draw.Edge_); Draw.Label(g, initial, heading, Draw.Text, Draw.Edge_, tile);
            }
            Draw.Write(g, title, heading, Draw.Text, Draw.Header, new RectangleF(x, y, w, titleHeight + s), Draw.Wrap); y += titleHeight + 4 * s;
            Draw.Write(g, path, small, Draw.Muted, Draw.Header, new RectangleF(x, y, w, 18 * s), Draw.FilePath); y = card.Y + headerHeight + 20 * s; x = card.X + 24 * s; w = 352 * s;
            Draw.Write(g, action, lead, Draw.Text, Draw.Surface, new RectangleF(x, y, w, 22 * s), Draw.Wrap); y += 24 * s;
            Draw.Write(g, scope, body, Draw.Muted, Draw.Surface, new RectangleF(x, y, w, scopeHeight + s), Draw.Wrap);
            for (int i = 0; i < 3; i++) {
                if (i == 2) { DrawDeny(g, label, small, left); continue; }
                Color fill = i == 1 ? Draw.Surface : Draw.Raised;
                if (i == pressed) fill = ControlPaint.Dark(fill, 0.02f);
                Draw.Fill(g, buttons[i], 6 * s, fill);
                if (i == 1) using (Pen line = new Pen(Draw.Muted, 1.5f * s)) using (GraphicsPath p = Draw.Round(RectangleF.Inflate(buttons[i], -0.75f * s, -0.75f * s), 5.25f * s)) g.DrawPath(line, p);
                Draw.Label(g, Labels[i], label, Draw.Text, fill, buttons[i]);
            }
        }
        return image;
    }

    // Deny is what happens by itself when the time runs out, so the button is the timer: it drains from right to left.
    void DrawDeny(Graphics g, Font label, Font small, double left) {
        RectangleF b = buttons[2];
        int edge = (int)Math.Round(b.Right) - Drained(left);
        for (int part = 0; part < 2; part++) {
            Color fill = part == 0 ? Draw.Spent : Draw.Glow;
            if (pressed == 2) fill = ControlPaint.Dark(fill, 0.02f);
            g.SetClip(part == 0 ? new Rectangle(edge, 0, 10000, 10000) : new Rectangle(0, 0, edge, 10000));
            Draw.Fill(g, b, 6 * s, fill);
            Draw.Label(g, Labels[2] + " (" + (int)Math.Ceiling(left) + ")", label, part == 0 ? Draw.Text : Draw.Ink, fill, b); // the text changes color as the edge passes
        }
        g.ResetClip();
        // The only shortcut: a stray key press can refuse, but never approve.
        RectangleF k = new RectangleF(b.Right - 46 * s, b.Y + 9 * s, 36 * s, 20 * s);
        Draw.Fill(g, k, 4 * s, Draw.Ink); Draw.Label(g, "Esc", small, Draw.Glow, Draw.Ink, k);
    }

    // Fed only by hardware clicks from the hook. Window messages and UI Automation cannot press these buttons.
    public string MouseButton(bool down, Point point) {
        int hit = -1;
        for (int i = 0; i < buttons.Length; i++) if (buttons[i].Contains(point.X - at.X, point.Y - at.Y)) hit = i;
        if (hit >= 0 && Native.WindowFromPoint(new Native.POINT(point.X, point.Y)) != Handle) hit = -1;
        if (down) { pressed = age.ElapsedMilliseconds > 700 ? hit : -1; Refresh(true); return null; } // ignore a click already under way
        string decision = hit >= 0 && hit == pressed ? Decisions[hit] : null;
        pressed = -1;
        if (decision != null) Console.Error.WriteLine("overlay: clicked \"" + Labels[hit] + "\" at " + (int)((point.X - at.X - card.X) / card.Width * 100) + "% across the popup");
        if (decision == null) Refresh(true);
        return decision;
    }
}

class Overlay : Form {
    const int IdleMs = 4000, QuietMs = 10000;
    static readonly Encoding Utf8 = new UTF8Encoding(false);
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    readonly StreamWriter output = new StreamWriter(Console.OpenStandardOutput(), Utf8);
    readonly string dir, stateFile;
    readonly InputWatch input = new InputWatch();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly ToolStripMenuItem power = new ToolStripMenuItem(), stop = new ToolStripMenuItem("Stop computer use now");
    readonly Icon ready = Dot(Draw.Glow), halted = Dot(Draw.Red);
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer drain = new System.Windows.Forms.Timer();
    readonly List<LayeredWindow> border = new List<LayeredWindow>(), banners = new List<LayeredWindow>();
    readonly Stopwatch idle = new Stopwatch(), notice = new Stopwatch();
    string layout = "", bannerText = "", agent = "";
    Popup popup;
    readonly WindowFrame frame = new WindowFrame();
    Mutex slot; int slotIndex = -1;
    bool active, running, off, hotkey;
    bool unsaved;   // "off" could not be written to disk; it still holds here
    long stoppedAt; // Unix time of the last stop in any session, in ms

    static Icon Dot(Color color) {
        using (Bitmap b = new Bitmap(32, 32)) {
            using (Graphics g = Draw.Begin(b)) using (Brush fill = new SolidBrush(color)) { g.FillEllipse(fill, 2, 2, 28, 28); g.FillPolygon(Brushes.White, new[] { new Point(11, 7), new Point(11, 23), new Point(15, 19), new Point(22, 19) }); }
            return Icon.FromHandle(b.GetHicon());
        }
    }

    public Overlay(string dir) {
        this.dir = dir; stateFile = Path.Combine(dir, "state.json");
        output.AutoFlush = true;
        IntPtr handle = Handle; // create without showing
        if (!File.Exists(stateFile)) ChangeState(false, false);
        ReadState();
        input.OnEsc = delegate { BeginInvoke(new Action(Esc)); };
        input.OnIgnoredEsc = delegate(string why) { BeginInvoke(new Action(delegate { Console.Error.WriteLine("overlay: Esc ignored: " + why); })); };
        input.OnMouse = delegate(bool down, Point p) { BeginInvoke(new Action(delegate { MouseAt(down, p); })); };
        ContextMenuStrip menu = new ContextMenuStrip();
        power.Click += delegate { if (off) Try(delegate { ChangeState(false, false); unsaved = false; }); else Halt(true); };
        stop.Click += delegate { Halt(false); };
        menu.Items.Add(stop); menu.Items.Add(power); menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Reset app permissions", null, delegate { Try(delegate { ChangeState(off, false); }); });
        menu.Items.Add("Open action log", null, delegate { Try(delegate { Process.Start("notepad.exe", "\"" + Path.Combine(dir, "actions.log") + "\""); }); });
        menu.Opening += delegate { power.Text = off ? "Turn computer use back on" : "Turn off computer use"; stop.Enabled = !off; };
        tray.ContextMenuStrip = menu;
        timer.Interval = 200; timer.Tick += delegate { Try(Tick); }; timer.Start();
        drain.Interval = 40; drain.Tick += delegate { Try(delegate { if (popup != null) popup.Refresh(false); else drain.Stop(); }); };
        Tick();
        Thread reader = new Thread(ReadCommands); reader.IsBackground = true; reader.Start();
    }
    protected override void SetVisibleCore(bool value) { base.SetVisibleCore(false); }

    static void Try(Action action) { try { action(); } catch (Exception e) { Console.Error.WriteLine("overlay: " + e.Message); } }

    void ReadCommands() {
        StreamReader reader = new StreamReader(Console.OpenStandardInput(), Utf8);
        string line;
        while ((line = reader.ReadLine()) != null) {
            string current = line;
            BeginInvoke(new Action(delegate { Handle_(current); }));
        }
        BeginInvoke(new Action(delegate { tray.Visible = false; Application.Exit(); }));
    }

    void Send(object message) { output.WriteLine(json.Serialize(message)); }
    static Dictionary<string, object> Reply(object id) { Dictionary<string, object> r = new Dictionary<string, object>(); r["id"] = id; r["ok"] = true; return r; }

    void Handle_(string line) {
        object id = null;
        try {
            Dictionary<string, object> m = json.Deserialize<Dictionary<string, object>>(line);
            id = m["id"];
            Dictionary<string, object> reply = Reply(id);
            switch ((string)m["cmd"]) {
                case "ping": break;
                case "identify": reply["apps"] = Identify((IEnumerable)m["pids"]); break;
                case "begin": agent = (string)m["agent"]; Begin((string)m["app"]); Try(delegate { frame.Follow(m.ContainsKey("window") ? (IntPtr)Convert.ToInt64(m["window"]) : IntPtr.Zero); }); break;
                case "end": running = false; idle.Restart(); break;
                case "dismiss": ClosePopup(); break;
                case "ask": Ask(id, m); return; // answered by the user
                default: throw new Exception("unknown command");
            }
            Send(reply);
        } catch (Exception e) {
            Dictionary<string, object> reply = Reply(id); reply["ok"] = false; reply["error"] = e.Message; Send(reply);
        }
    }

    static List<object> Identify(IEnumerable pids) {
        List<object> apps = new List<object>();
        foreach (object pid in pids) {
            string path = Native.ProcessPath(Convert.ToUInt32(pid)), name = null;
            if (path != null) {
                try { name = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch { }
                if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(path);
                name = name.Trim(); if (name.Length > 40) name = name.Substring(0, 40);
            }
            Dictionary<string, object> app = new Dictionary<string, object>(); app["pid"] = pid; app["path"] = path; app["name"] = name; apps.Add(app);
        }
        return apps;
    }

    // Shows the border and banner, then proves they are up. The core acts only after this succeeds.
    void Begin(string app) {
        ReadState();
        if (off) throw new Exception("turned off by the user");
        if (Math.Abs(Now() - stoppedAt) < QuietMs) throw new Exception("stopped by the user");
        string now = "";
        foreach (Screen screen in Screen.AllScreens) now += screen.Bounds + "@" + Draw.Scale(screen) + ";";
        if (now != layout) {
            foreach (LayeredWindow w in border) w.Dispose();
            border.Clear();
            foreach (Screen screen in Screen.AllScreens) {
                Rectangle b = screen.Bounds; int depth = (int)(22 * Draw.Scale(screen));
                foreach (Rectangle strip in new[] {
                    new Rectangle(b.X, b.Y, b.Width, depth), new Rectangle(b.X, b.Bottom - depth, b.Width, depth),
                    new Rectangle(b.X, b.Y + depth, depth, b.Height - 2 * depth), new Rectangle(b.Right - depth, b.Y + depth, depth, b.Height - 2 * depth) }) {
                    LayeredWindow w = new LayeredWindow("Open Computer Use Guard border", true);
                    border.Add(w);
                    using (Bitmap image = Draw.Edge(strip, b, depth)) w.Present(image, strip.Location);
                }
            }
            layout = now; bannerText = "";
        }
        foreach (LayeredWindow w in border) { if (!w.Visible) w.Show(); w.Raise(); }
        Banner((agent == "" ? "AI agent" : agent) + " is using " + app, true);
        notice.Reset();
        input.EscArmed = true;
        if (!input.Watch(true, popup != null)) throw new Exception("Esc could not be enabled");
        Native.DwmFlush();
        if (border.Count == 0 || banners.Count == 0) throw new Exception("no screen available");
        foreach (LayeredWindow w in border) if (!w.ReallyVisible()) throw new Exception("the border is not visible");
        foreach (LayeredWindow w in banners) if (!w.ReallyVisible()) throw new Exception("the banner is not visible");
        active = running = true; idle.Reset();
    }

    void Banner(string text, bool active) {
        string key = text + active + layout + slotIndex;
        if (key == bannerText && banners.Count > 0) { foreach (LayeredWindow w in banners) w.Raise(); return; }
        HideBanners();
        foreach (Screen screen in Screen.AllScreens) {
            float s = Draw.Scale(screen);
            LayeredWindow w = new LayeredWindow("Open Computer Use Guard banner", true);
            banners.Add(w);
            using (Bitmap image = Draw.Banner(text, active, s))
                w.Present(image, new Point(screen.Bounds.X + (screen.Bounds.Width - image.Width) / 2, screen.Bounds.Y + (int)((6 + 50 * Math.Max(0, slotIndex)) * s)));
        }
        bannerText = key;
    }
    void HideBanners() { foreach (LayeredWindow w in banners) w.Dispose(); banners.Clear(); bannerText = ""; }

    void HideAll() {
        active = running = false;
        Try(delegate { frame.Follow(IntPtr.Zero); });
        foreach (LayeredWindow w in border) w.Hide();
        HideBanners();
        SetHotkey(false);
        Listen();
    }

    // Listens for Esc and clicks only while something on screen needs them.
    bool Listen() {
        input.EscArmed = active || popup != null;
        return input.Watch(active || popup != null, popup != null);
    }

    void Ask(object id, Dictionary<string, object> m) {
        ClosePopup();
        popup = new Popup(id, (string)m["agent"], (string)m["app"], (string)m["path"], (string)m["action"], Convert.ToInt32(m["seconds"]), 0);
        if (!Listen()) { ClosePopup(); throw new Exception("the permission popup could not listen for clicks"); }
        popup.Refresh(true);
        drain.Start();
    }
    void Decide(string decision) {
        object id = popup.Id; ClosePopup();
        Dictionary<string, object> reply = Reply(id); reply["decision"] = decision; Send(reply);
    }
    void ClosePopup() {
        if (popup == null) return;
        popup.Dispose(); popup = null;
        Listen();
    }
    void MouseAt(bool down, Point p) {
        if (popup != null) {
            string decision = popup.MouseButton(down, p);
            if (decision != null) Decide(decision);
        }
    }

    void Esc() {
        Console.Error.WriteLine("overlay: Esc received");
        if (popup != null) Decide("deny");
        else if (active) Halt(false);
    }

    void Halt(bool turnOff) {
        unsaved = turnOff;
        Try(delegate { ChangeState(turnOff, true); unsaved = false; });
        ReadState();
        Stopped();
    }
    void Stopped() {
        Dictionary<string, object> e = new Dictionary<string, object>(); e["event"] = "stopped"; Send(e);
        ShowStopped();
    }
    void ShowStopped() {
        if (popup != null) Decide("timeout");
        HideAll();
        Try(delegate { Banner(off ? "Computer use is off" : (agent == "" ? "AI agent" : agent) + " stopped", false); notice.Restart(); });
    }

    void Tick() {
        if (slot == null) TakeSlot();
        long before = stoppedAt;
        ReadState();
        if (stoppedAt != before && (active || popup != null)) Stopped(); // stopped from another session
        tray.Icon = off ? halted : ready;
        tray.Text = off ? "Open Computer Use Guard: turned off" : "Open Computer Use Guard: ready";
        tray.Visible = slotIndex == 0; // one icon, however many sessions are open
        if (popup != null && popup.Expired) Decide("timeout");
        if (active && !running && idle.ElapsedMilliseconds > IdleMs) HideAll();
        if (notice.IsRunning && notice.ElapsedMilliseconds > 5000) { notice.Reset(); if (!active) HideBanners(); }
        if (active || popup != null) {
            // Hooks do not see keys pressed in an administrator's window, but a hotkey does.
            uint pid; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid);
            SetHotkey(pid != 0 && Native.Elevated(pid));
        } else SetHotkey(false);
    }
    void SetHotkey(bool on) {
        if (on == hotkey) return;
        if (on) hotkey = Native.RegisterHotKey(Handle, 1, 0x4000, 0x1B);
        else { Native.UnregisterHotKey(Handle, 1); hotkey = false; }
    }
    protected override void WndProc(ref Message m) {
        if (m.Msg == 0x312) Esc();
        base.WndProc(ref m);
    }

    void TakeSlot() {
        for (int i = 0; i < 8; i++) {
            Mutex m = new Mutex(false, "Local\\OpenComputerUseGuardSlot" + i);
            bool got; try { got = m.WaitOne(0); } catch (AbandonedMutexException) { got = true; }
            if (got) {
                slot = m; slotIndex = i; return;
            }
            m.Dispose();
        }
    }

    static long Now() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }

    void ReadState() {
        for (int attempt = 0; attempt < 5; attempt++) {
            try {
                Dictionary<string, object> state = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(stateFile));
                bool value = (bool)state["off"]; long at = Convert.ToInt64(state["stoppedAt"]);
                off = value || unsaved; stoppedAt = at; return;
            } catch { Thread.Sleep(10); }
        }
        off = true; // unreadable: fail closed. Turning it back on from the tray rewrites the file.
    }

    // Every change bumps the epoch, which makes all sessions forget their approvals.
    void ChangeState(bool turnOff, bool stopNow) {
        using (Mutex guard = new Mutex(false, "Local\\OpenComputerUseGuardState")) {
            try { guard.WaitOne(2000); } catch (AbandonedMutexException) { }
            try {
                int epoch = Environment.TickCount & 0x3fffffff; long at = 0;
                try {
                    Dictionary<string, object> old = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(stateFile));
                    epoch = (int)old["epoch"]; at = Convert.ToInt64(old["stoppedAt"]);
                } catch { }
                Dictionary<string, object> state = new Dictionary<string, object>();
                state["off"] = turnOff; state["stoppedAt"] = stopNow ? Now() : at; state["epoch"] = epoch + 1;
                string temp = stateFile + "." + Process.GetCurrentProcess().Id;
                File.WriteAllText(temp, json.Serialize(state));
                if (!Native.MoveFileEx(temp, stateFile, 9)) throw new Exception("could not save the stop state");
            } finally { try { guard.ReleaseMutex(); } catch (ApplicationException) { } }
        }
    }

    // Renders the popup and banners to PNG files, showing nothing on screen.
    static void Preview(string dir) {
        string windir = Environment.GetEnvironmentVariable("WINDIR");
        foreach (float s in new[] { 1f, 1.5f }) {
            using (Popup p = new Popup(0, "Claude", "Notepad", windir + "\\System32\\notepad.exe", "It wants to read the window and take a screenshot.", 50, s)) using (Bitmap b = p.Render(34)) {
                b.Save(Path.Combine(dir, "popup-" + s * 100 + ".png"));
                foreach (int left in new[] { 50, 24, 3 }) using (Bitmap c = p.Render(left)) c.Save(Path.Combine(dir, "left" + left + "-" + s * 100 + ".png"));
                Stopwatch cost = Stopwatch.StartNew(); for (int i = 0; i < 50; i++) p.Render(20).Dispose();
                File.WriteAllText(Path.Combine(dir, "cost-" + s * 100 + ".txt"), cost.ElapsedMilliseconds / 50.0 + " ms per redraw");
            }
            using (Popup p = new Popup(0, "", "An Application With A Very Long Name Here", "C:\\Program Files\\Some Vendor\\A Deeply Nested Folder\\Another Folder\\bin\\application-host.exe", "It wants to click something.", 50, s)) using (Bitmap b = p.Render(8)) b.Save(Path.Combine(dir, "long-" + s * 100 + ".png"));
            using (Bitmap b = Draw.Banner("Claude is using Notepad", true, s)) b.Save(Path.Combine(dir, "banner-" + s * 100 + ".png"));
            using (Bitmap b = Draw.Banner("Claude stopped", false, s)) b.Save(Path.Combine(dir, "stopped-" + s * 100 + ".png"));
        }
    }

    [STAThread]
    static int Main(string[] args) {
        if (args.Length == 2 && args[0] == "--preview") { Preview(args[1]); return 0; }
        if (args.Length != 1) return 2;
        Native.SetProcessDpiAwarenessContext((IntPtr)(-4));
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Application.EnableVisualStyles();
        Directory.CreateDirectory(args[0]);
        Application.Run(new Overlay(args[0]));
        return 0;
    }
}
