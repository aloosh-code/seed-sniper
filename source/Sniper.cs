using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

public enum Mood { Ready, NoGame, OpenShop, Scanning, Scanned, Buying, Waiting, Paused, Error }

// Watches the real shop on its own thread and tells the window what is happening.
public class Sniper : IGame {
    class Stopped : Exception { }
    class LeftGame : Exception { }
    const int F2 = 0x71, F3 = 0x72;
    const string Game = "RobloxPlayerBeta";

    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Native.POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);

    public event Action<Mood, string> Changed;
    public event Action<List<Wish>> List;
    public event Action<string> Note;
    public event Action<int> BoughtCount;
    public event Action QuitPressed, StartPressed;
    public volatile bool Running;
    public volatile int NextRestock = -1;   // seconds, -1 = unknown
    public readonly Buyer Buyer;

    readonly bool[] was = new bool[256];
    readonly Stopwatch clock = Stopwatch.StartNew();
    volatile bool stop, quit; volatile int wanted; // 0 nothing, 1 scan, 2 buy
    long deadline = -1; bool ended;
    Thread thread;

    public Sniper(List<Wish> wishes) {
        Buyer = new Buyer(this, wishes);
        Buyer.Say = delegate(string s) { Tell(Mood.Buying, s); };
        Buyer.Warn = delegate(string s) { if (Note != null) Note(s); };
        Buyer.BoughtOne = delegate(string s, int n) { if (BoughtCount != null) BoughtCount(n); };
        Buyer.ListChanged = delegate { if (List != null) List(new List<Wish>(Buyer.Wishes)); };
    }
    public void Start() { thread = new Thread(Loop); thread.IsBackground = true; thread.Start(); }
    public void Scan() { wanted = 1; }
    public void Buy() { wanted = 2; }
    public void Stop() { stop = true; }
    public void Shutdown() { quit = stop = true; if (thread != null) thread.Join(1500); Native.Mouse(false); }
    void Tell(Mood m, string detail) { if (m != Mood.Paused) lastMood = m; if (Changed != null) Changed(m, detail); }

    bool Pressed(int vk) {
        bool now = (Native.GetAsyncKeyState(vk) & 0x8000) != 0, hit = now && !was[vk];
        was[vk] = now; return hit;
    }

    // ---- the real game ----
    static bool GameRect(out Rectangle rect, out IntPtr hwnd) {
        rect = Rectangle.Empty; hwnd = Native.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        uint pid; Native.GetWindowThreadProcessId(hwnd, out pid);
        try { using (Process p = Process.GetProcessById((int)pid)) if (!string.Equals(p.ProcessName, Game, StringComparison.OrdinalIgnoreCase)) return false; }
        catch { return false; }
        Native.RECT r; Native.POINT o = new Native.POINT();
        if (!Native.GetClientRect(hwnd, out r) || !Native.ClientToScreen(hwnd, ref o)) return false;
        rect = new Rectangle(o.X, o.Y, r.R, r.B);
        return rect.Width > 300 && rect.Height > 300;
    }
    static bool ShowGame() {
        foreach (Process p in Process.GetProcessesByName(Game)) using (p) {
            IntPtr h = p.MainWindowHandle;
            if (h == IntPtr.Zero) continue;
            if (IsIconic(h)) ShowWindow(h, 9);
            SetForegroundWindow(h);
            return true;
        }
        return false;
    }
    public Bitmap Grab() {
        Rectangle r; IntPtr h;
        if (!GameRect(out r, out h)) throw new LeftGame();
        Bitmap b = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
        return b;
    }
    // Puts the mouse on a point of the game, only if the game itself is what's there.
    void Aim(Point p) {
        Rectangle r; IntPtr h;
        if (!GameRect(out r, out h)) throw new LeftGame();
        Native.POINT t = new Native.POINT(); t.X = r.X + p.X; t.Y = r.Y + p.Y;
        if (GetAncestor(WindowFromPoint(t), 2) != h) throw new LeftGame();
        Native.SetCursorPos(t.X, t.Y); Native.Nudge(1); Native.Nudge(-1); // Roblox only notices real movement
    }
    public void Click(Point p, Point park) {
        Aim(p); Sleep(35);
        // The mouse may have been moved by hand in the meantime. Never press anywhere but the checked spot.
        Rectangle r; IntPtr h; Native.POINT c;
        if (!GameRect(out r, out h)) throw new LeftGame();
        Native.GetCursorPos(out c);
        if (Math.Abs(c.X - r.X - p.X) > 3 || Math.Abs(c.Y - r.Y - p.Y) > 3) { Sleep(300); return; }
        Native.Mouse(true); Thread.Sleep(35); Native.Mouse(false);
        Sleep(20); Aim(park);
    }
    public void Wheel(Point p, int notches, Point park) {
        Aim(p); Sleep(25);
        for (int i = 0; i < Math.Abs(notches); i++) { Native.Wheel(Math.Sign(notches)); Thread.Sleep(8); }
        Sleep(30); Aim(park);
    }
    public void Sleep(int ms) {
        long until = clock.ElapsedMilliseconds + ms;
        do {
            Keys();
            if (stop) throw new Stopped();
            Thread.Sleep((int)Math.Max(1, Math.Min(10, until - clock.ElapsedMilliseconds)));
        } while (clock.ElapsedMilliseconds < until);
    }
    void Keys() {
        if (Pressed(F3) && QuitPressed != null) { stop = true; QuitPressed(); }
        if (Pressed(F2)) { if (Running) stop = true; else if (StartPressed != null) StartPressed(); }
    }

    // ---- main loop ----
    void Loop() {
        Native.SetThreadDpiAwarenessContext(new IntPtr(-4)); // real pixels, whatever the Windows scaling
        Pressed(F2); Pressed(F3);
        while (!quit) {
            Keys(); Thread.Sleep(20);
            int job = wanted; wanted = 0;
            if (job == 0) continue;
            stop = false;
            if (!ShowGame()) { Tell(Mood.NoGame, null); continue; }
            Running = true; ended = false;
            Tell(job == 1 ? Mood.Scanning : Mood.Buying, null);
            try { Sleep(900); if (job == 1) ScanJob(); else BuyJob(); }
            catch (Stopped) { }
            catch (Exception ex) { ended = true; Tell(Mood.Error, ex.Message); }
            Native.Mouse(false); NextRestock = -1; Running = false;
            if (!ended) Tell(Mood.Ready, null);
        }
    }
    void ScanJob() {
        while (true) try {
            if (Buyer.Timer() == -2) { Tell(Mood.OpenShop, null); Sleep(700); continue; }
            Tell(Mood.Scanning, null);
            Buyer.Pass(false);
            ended = true; Tell(Mood.Scanned, null); return;
        }
        catch (ShopClosed) { }
        catch (LeftGame) { WaitForGame(); }
    }
    void BuyJob() {
        deadline = -1; bool due = true;
        while (true) try {
            int t = Buyer.Timer();
            if (t == -2) { Tell(Mood.OpenShop, null); Sleep(700); continue; }
            long now = clock.ElapsedMilliseconds;
            // The countdown jumping away from what it should be means the shop restocked, even if we were away.
            bool fresh = deadline < 0 || (t < 0 && now > deadline + 2000);
            if (!fresh && t >= 0 && Math.Abs(t - (deadline - now) / 1000.0) > 15) {
                Sleep(200); int again = Buyer.Timer(); // read twice, so one misread number doesn't count as a restock
                if (Math.Abs(again - t) > 2) continue;
                fresh = true;
            }
            if (fresh) { due = true; Buyer.Spent = 0; }
            if (t >= 0) deadline = now + t * 1000L;
            if (due) {
                Tell(Mood.Buying, null);
                Buyer.Pass(true);
                due = false;
                int after = Buyer.Timer();
                if (after >= 0 && t >= 0 && after > t + 15) { due = true; Buyer.Spent = 0; } // restocked while buying
                if (after >= 0) deadline = clock.ElapsedMilliseconds + after * 1000L;
                else if (t < 0) deadline = clock.ElapsedMilliseconds + 300000;
                if (due) continue;
                t = after;
            }
            NextRestock = t >= 0 ? t : (int)Math.Max(0, (deadline - clock.ElapsedMilliseconds) / 1000);
            Tell(Mood.Waiting, null);
            Sleep(t >= 0 && t <= 3 ? 150 : 800);
        }
        catch (ShopClosed) { due = true; }
        catch (LeftGame) { WaitForGame(); if (Buying) due = true; }
    }
    bool Buying { get { return lastMood == Mood.Buying; } }
    Mood lastMood = Mood.Ready;
    void WaitForGame() {
        Native.Mouse(false);
        Tell(Mood.Paused, null);
        Rectangle r; IntPtr h;
        while (!GameRect(out r, out h)) Sleep(200);
        Sleep(400);
    }
}
