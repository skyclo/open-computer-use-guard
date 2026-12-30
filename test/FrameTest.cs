// Checks the window outline on throwaway windows placed far outside the visible screen.
using System;
using System.Drawing;
using System.Windows.Forms;

static class FrameTest {
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
    static int failures;
    static void Check(string name, bool ok) { if (!ok) failures++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name); }
    static void Pump(int ms) { DateTime end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Application.DoEvents(); System.Threading.Thread.Sleep(2); } }
    class Quiet : Form {
        public Quiet(string name) { Text = name; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; Bounds = new Rectangle(-20000, -20000, 400, 300); }
        protected override bool ShowWithoutActivation { get { return true; } }
    }
    static int Depth(IntPtr h) { int n = 0; while ((h = Native.GetWindow(h, 3)) != IntPtr.Zero) n++; return n; } // 0 = front
    static bool Around(WindowFrame f, Form w) {
        Native.RECT t, top, right; Native.DwmGetWindowAttribute(w.Handle, 9, out t, 16);
        Native.GetWindowRect(f.Handles[0], out top); Native.GetWindowRect(f.Handles[3], out right);
        return top.B == t.T && top.L < t.L && top.R > t.R && right.L == t.R;
    }
    // Switches between windows like Alt+Tab while a second thread watches for the outline showing in front of the cover.
    static int Flashes(WindowFrame f, Form cover, Form target, Form owned) {
        IntPtr[] sides = f.Handles; IntPtr c = cover.Handle; int bad = 0; bool watch = false, stop = false;
        System.Threading.Thread sampler = new System.Threading.Thread(delegate() {
            while (!System.Threading.Volatile.Read(ref stop)) {
                if (!System.Threading.Volatile.Read(ref watch)) { System.Threading.Thread.Yield(); continue; }
                IntPtr h = c; int n = 0;
                while ((h = Native.GetWindow(h, 3)) != IntPtr.Zero && n++ < 2000) if (Array.IndexOf(sides, h) >= 0 && Native.IsWindowVisible(h)) { System.Threading.Interlocked.Increment(ref bad); break; }
            }
        });
        sampler.Start();
        for (int i = 0; i < 25; i++) {
            System.Threading.Volatile.Write(ref watch, false);
            Native.SetWindowPos(target.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x13); Pump(40);  // switch to the app
            Native.SetWindowPos(cover.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x13);             // switch away from it
            System.Threading.Volatile.Write(ref watch, true);
            Native.SetWindowPos(owned.Handle, cover.Handle, 0, 0, 0, 0, 0x13); Pump(40);   // its helper window is reordered, as Windows does
        }
        System.Threading.Volatile.Write(ref stop, true); sampler.Join();
        return bad;
    }
    static bool AllVisible(WindowFrame f, bool want) { foreach (IntPtr h in f.Handles) if (Native.IsWindowVisible(h) != want) return false; return true; }
    static bool Between(WindowFrame f, Form cover, Form target) { foreach (IntPtr h in f.Handles) if (!(Depth(cover.Handle) < Depth(h) && Depth(h) < Depth(target.Handle))) return false; return true; }

    [STAThread] static int Main() {
        Native.SetProcessDpiAwarenessContext((IntPtr)(-4));
        Quiet target = new Quiet("target"), cover = new Quiet("cover"); target.Show(); cover.Show(); Pump(200);
        Native.SetWindowPos(cover.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x13); Pump(50);
        WindowFrame f = new WindowFrame(); f.Follow(target.Handle); Pump(400);
        Check("appears around the window", AllVisible(f, true) && Around(f, target));
        // Alt+Tab and the taskbar list a window without an owner unless it is a tool window and not marked as an app window.
        bool listed = false; foreach (IntPtr h in f.Handles) { int style = Native.GetWindowLong(h, -20); if ((style & 0x80) == 0 || (style & 0x40000) != 0) listed = true; }
        Check("stays out of Alt+Tab and the taskbar", !listed);
        Check("stays below a window that covers it", Between(f, cover, target));
        Quiet owned = new Quiet("owned"); owned.Owner = target; IntPtr made = owned.Handle;
        int flashes = Flashes(f, cover, target, owned);
        Check("never flashes in front when switching away (" + flashes + " seen)", flashes == 0);
        target.Bounds = new Rectangle(-19000, -19500, 640, 420); Pump(400);
        Check("follows a move and resize", Around(f, target));
        Native.SetWindowPos(target.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x13); Pump(400);
        Check("comes up with its window", Between(f, target, cover) == false && Depth(f.Handles[0]) < Depth(target.Handle) && Depth(target.Handle) < Depth(cover.Handle));
        owned.Dispose(); // with it present, Windows sometimes ignores the next line while the outline is on
        Native.SetWindowPos(target.Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13); Pump(400);
        string order = "target " + Depth(target.Handle) + ((Native.GetWindowLong(target.Handle, -20) & 8) != 0 ? "T" : "-") + ", sides";
        foreach (IntPtr h in f.Handles) order += " " + Depth(h) + ((Native.GetWindowLong(h, -20) & 8) != 0 ? "T" : "-");
        Check("follows an always-on-top window (" + order + ")", Depth(f.Handles[0]) < Depth(target.Handle) && (Native.GetWindowLong(f.Handles[0], -20) & 8) != 0);
        Native.SetWindowPos(target.Handle, (IntPtr)(-2), 0, 0, 0, 0, 0x13); Native.SetWindowPos(cover.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x13); Pump(400);
        Check("drops back afterwards", Between(f, cover, target) && (Native.GetWindowLong(f.Handles[0], -20) & 8) == 0);
        ShowWindow(target.Handle, 7); Pump(400); Check("hides when minimized", AllVisible(f, false));
        ShowWindow(target.Handle, 4); Pump(100); bool early = !AllVisible(f, false); Pump(400);
        Check("returns after the restore animation, not before", !early && AllVisible(f, true) && Around(f, target));
        target.Hide(); Pump(400); Check("hides with its window", AllVisible(f, false));
        target.Show(); Pump(400); Check("returns with it", AllVisible(f, true));
        target.Dispose(); Pump(400); Check("hides when the window closes", AllVisible(f, false));
        f.Follow(IntPtr.Zero); Check("turns off", AllVisible(f, false));
        IntPtr now = Native.GetForegroundWindow(); uint owner; Native.GetWindowThreadProcessId(now, out owner);
        // The person may switch windows during the run, so only this test's own windows count.
        Check("never took focus", owner != System.Diagnostics.Process.GetCurrentProcess().Id);
        return failures;
    }
}
