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
        IntPtr[] sides = f.Handles; IntPtr c = cover.Handle; int bad = 0, phase = 1; bool stop = false; // odd phase: the cover should be in front
        System.Threading.Thread sampler = new System.Threading.Thread(delegate() {
            while (!System.Threading.Volatile.Read(ref stop)) {
                int now = System.Threading.Volatile.Read(ref phase);
                if (now % 2 == 0) { System.Threading.Thread.Yield(); continue; }
                IntPtr h = c; int n = 0;
                while ((h = Native.GetWindow(h, 3)) != IntPtr.Zero && n++ < 2000) if (Array.IndexOf(sides, h) >= 0 && Native.IsWindowVisible(h)) {
                    // This thread may have been paused until the next switch, when the outline belongs in front. That is not a flash.
                    if (System.Threading.Volatile.Read(ref phase) == now) System.Threading.Interlocked.Increment(ref bad);
                    break;
                }
            }
        });
        sampler.Start();
        for (int i = 0; i < 25; i++) {
            System.Threading.Interlocked.Increment(ref phase);
            Native.SetWindowPos(target.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x13); Pump(40);  // switch to the app
            Native.SetWindowPos(cover.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x13);             // switch away from it
            System.Threading.Interlocked.Increment(ref phase);
            Native.SetWindowPos(owned.Handle, cover.Handle, 0, 0, 0, 0, 0x13); Pump(40);   // its helper window is reordered, as Windows does
        }
        System.Threading.Volatile.Write(ref stop, true); sampler.Join();
        return bad;
    }
    static bool AllVisible(WindowFrame f, bool want) { foreach (IntPtr h in f.Handles) if (Native.IsWindowVisible(h) != want) return false; return true; }
    static bool Between(WindowFrame f, Form cover, Form target) { foreach (IntPtr h in f.Handles) if (!(Depth(cover.Handle) < Depth(h) && Depth(h) < Depth(target.Handle))) return false; return true; }

    // Windows limits what a background program may do to window order, so this part runs the outline in its own process, as in real use.
    static int Outline(string window) {
        WindowFrame f = new WindowFrame(); f.Follow((IntPtr)long.Parse(window)); Console.WriteLine("ready"); Console.Out.Flush();
        System.Threading.Thread t = new System.Threading.Thread(delegate() { Console.ReadLine(); Environment.Exit(0); }); t.IsBackground = true; t.Start();
        Application.Run(); return 0;
    }
    // The outline's sides currently visible directly above the window, all with the same always-on-top setting as the window.
    static bool Outlined(Form w) {
        int top = Native.GetWindowLong(w.Handle, -20) & 8, sides = 0; IntPtr h = w.Handle;
        while ((h = Native.GetWindow(h, 3)) != IntPtr.Zero) {
            if (!Native.IsWindowVisible(h)) continue;
            System.Text.StringBuilder name = new System.Text.StringBuilder(64); GetWindowText(h, name, 64);
            if (name.ToString() != "Open Computer Use Guard outline" || (Native.GetWindowLong(h, -20) & 8) != top) break;
            sides++;
        }
        return sides == 4;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder text, int size);
    static void AlwaysOnTop() {
        int on = 0, off = 0; const int runs = 10;
        for (int i = 0; i < runs; i++) {
            Quiet w = new Quiet("window"); w.Show(); Pump(50);
            System.Diagnostics.ProcessStartInfo start = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath, "outline " + w.Handle.ToInt64());
            start.UseShellExecute = false; start.CreateNoWindow = true; start.RedirectStandardInput = start.RedirectStandardOutput = true;
            using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(start)) {
                p.StandardOutput.ReadLine(); Pump(150);
                Native.SetWindowPos(w.Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13); Pump(250); if (Outlined(w)) on++;
                Native.SetWindowPos(w.Handle, (IntPtr)(-2), 0, 0, 0, 0, 0x13); Pump(250); if (Outlined(w)) off++;
                p.StandardInput.Close(); p.WaitForExit(3000);
            }
            w.Dispose();
        }
        Check("follows a window that turns always-on-top on (" + on + " of " + runs + ")", on == runs);
        Check("follows it when that is turned off again (" + off + " of " + runs + ")", off == runs);
    }

    [STAThread] static int Main(string[] args) {
        Native.SetProcessDpiAwarenessContext((IntPtr)(-4));
        if (args.Length == 2) return Outline(args[1]);
        AlwaysOnTop();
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
