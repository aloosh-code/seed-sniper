using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyTitle("Seed Sniper")]
[assembly: AssemblyProduct("Seed Sniper")]
[assembly: AssemblyVersion("1.0.0.0")]

// Remembers the seed list, what is ticked, and the settings, in a text file next to the app.
static class Store {
    static readonly string file = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Seed Sniper settings.txt");
    public static bool OnTop; public static double Limit;
    public static List<Wish> Load() {
        List<Wish> l = new List<Wish>();
        try {
            if (File.Exists(file)) foreach (string line in File.ReadAllLines(file)) {
                int eq = line.IndexOf('='); if (eq < 1) continue;
                string k = line.Substring(0, eq), v = line.Substring(eq + 1).Trim();
                if (k == "OnTop") OnTop = v == "True";
                else if (k == "Limit") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out Limit);
                else if ((k == "Buy" || k == "Skip") && v != "") { Wish w = new Wish(); w.Name = v; w.Buy = k == "Buy"; l.Add(w); }
            }
        } catch { }
        if (l.Count == 0) foreach (string n in Seeds.Names) { Wish w = new Wish(); w.Name = n; l.Add(w); }
        return l;
    }
    public static void Save(List<Wish> seeds) {
        List<string> o = new List<string>();
        o.Add("OnTop=" + OnTop); o.Add("Limit=" + Limit.ToString("0", CultureInfo.InvariantCulture));
        foreach (Wish w in seeds) o.Add((w.Buy ? "Buy=" : "Skip=") + w.Name);
        try { File.WriteAllLines(file, o); } catch { }
    }
}

class Ui {
    public readonly Window Win; public readonly Sniper Eng;
    List<Wish> seeds; // the window's own copy of the list; the Wish objects are shared with the buyer
    readonly Canvas snow, lights; readonly RotateTransform swing; readonly TranslateTransform lift;
    readonly TextBlock status, detail, title, foot; readonly Button go, scan; readonly StackPanel panel; readonly TextBox limit;
    readonly List<Shape> flakes = new List<Shape>(), bulbs = new List<Shape>(); readonly List<double[]> drift = new List<double[]>();
    readonly DispatcherTimer anim = new DispatcherTimer(DispatcherPriority.Background);
    readonly Stopwatch clock = Stopwatch.StartNew(); readonly Random rnd = new Random(24);
    Mood mood = Mood.Ready; int bought; string note = "";

    T Get<T>(string n) where T : class { return Win.FindName(n) as T; }
    static Brush Paint(string c) { return (Brush)new BrushConverter().ConvertFromString(c); }

    public Ui(Sniper eng, List<Wish> list) {
        Eng = eng; seeds = new List<Wish>(list);
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml")) Win = (Window)XamlReader.Load(s);
        snow = Get<Canvas>("Snow"); lights = Get<Canvas>("Lights"); swing = Get<RotateTransform>("Swing"); lift = Get<TranslateTransform>("Lift");
        status = Get<TextBlock>("Status"); detail = Get<TextBlock>("Detail"); title = Get<TextBlock>("ListTitle"); foot = Get<TextBlock>("Foot");
        go = Get<Button>("Go"); scan = Get<Button>("ScanShop"); panel = Get<StackPanel>("Seeds"); limit = Get<TextBox>("Limit");
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico")) if (s != null) Win.Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Rect area = SystemParameters.WorkArea;
        Win.Left = area.Right - Win.Width - 24; Win.Top = Math.Max(area.Top, area.Top + (area.Height - Win.Height) / 2); Win.Topmost = Store.OnTop;

        Get<Grid>("Bar").MouseLeftButtonDown += delegate { try { Win.DragMove(); } catch { } };
        Get<Button>("Min").Click += delegate { Win.WindowState = WindowState.Minimized; };
        Get<Button>("Quit").Click += delegate { Win.Close(); };
        go.Click += delegate { Toggle(); };
        scan.Click += delegate { note = ""; Eng.Scan(); };
        Get<Button>("TickAll").Click += delegate { bool on = Ticked < seeds.Count; foreach (Wish w in seeds) w.Buy = on; Fill(); Store.Save(seeds); };
        CheckBox onTop = Get<CheckBox>("OnTop"); onTop.IsChecked = Store.OnTop;
        onTop.Click += delegate { Store.OnTop = Win.Topmost = onTop.IsChecked == true; };
        limit.Text = Store.Limit > 0 ? Store.Limit.ToString("#,0", CultureInfo.InvariantCulture) : "";
        limit.TextChanged += delegate { ReadLimit(); }; ReadLimit();
        Get<Button>("OpenSettings").Click += delegate { ShowSettings(true); };
        Get<Button>("Back").Click += delegate { ShowSettings(false); Store.Save(seeds); };

        Decorate(); Fill(); Show(Mood.Ready, null);
        anim.Interval = TimeSpan.FromMilliseconds(33); anim.Tick += delegate { Animate(clock.Elapsed.TotalSeconds); };
        Win.Loaded += delegate { anim.Start(); }; Win.Activated += delegate { anim.Start(); };
        Win.Deactivated += delegate { if (Eng.Running) anim.Stop(); };
        Win.Closed += delegate { Store.Save(seeds); Eng.Shutdown(); };

        Eng.Changed += delegate(Mood m, string d) { On(delegate { Show(m, d); }); };
        Eng.Note += delegate(string s) { On(delegate { note = s; Show(mood, null); }); };
        Eng.BoughtCount += delegate(int n) { On(delegate { bought = n; Show(mood, last); }); };
        Eng.List += delegate(List<Wish> l) { On(delegate { seeds = l; Fill(); Store.Save(seeds); }); };
        Eng.StartPressed += delegate { On(delegate { Toggle(); }); };
        Eng.QuitPressed += delegate { On(delegate { Win.Close(); }); };
    }
    void On(Action a) { Win.Dispatcher.BeginInvoke(a); }

    int Ticked { get { int n = 0; foreach (Wish w in seeds) if (w.Buy) n++; return n; } }
    void Toggle() {
        if (Eng.Running) { Eng.Stop(); return; }
        if (seeds.Count == 0) { Say("Scan the shop first", "Open the seed shop in the game, then press Scan shop."); return; }
        if (Ticked == 0) { Say("Pick some seeds", "Tick the seeds you want to buy, then press Start."); return; }
        note = ""; Store.Save(seeds); Eng.Buy();
    }

    void ReadLimit() {
        string s = limit.Text.Trim(); TextBlock hint = Get<TextBlock>("LimitHint");
        double v = s == "" ? 0 : Text.Money(s);
        // While the text makes no sense, keep the last good limit instead of dropping it.
        if (v < 0) { hint.Text = "Type a number like 50000, 2m or 1.5b."; hint.Foreground = Paint("#B3202C"); return; }
        Store.Limit = v; Eng.Buyer.SpendLimit = v; hint.Foreground = Paint("#4E6679");
        hint.Text = v == 0 ? "Empty means no limit. You can type 50000, 2m or 1.5b." : "Stops at " + v.ToString("#,0", CultureInfo.InvariantCulture) + "\u00A2 each restock.";
    }
    public void ShowSettings(bool on) {
        Get<Grid>("SettingsPage").Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        Get<Grid>("Main").Visibility = on ? Visibility.Collapsed : Visibility.Visible;
    }
    void Fill() {
        panel.Children.Clear();
        foreach (Wish w in seeds) {
            Wish mine = w; CheckBox c = new CheckBox(); c.Content = w.Name; c.IsChecked = w.Buy; c.Margin = new Thickness(0, 5, 0, 5);
            c.Click += delegate { mine.Buy = c.IsChecked == true; Count(); Store.Save(seeds); };
            Grid row = new Grid(); row.Children.Add(c);
            TextBlock info = new TextBlock(); info.Text = (Seeds.Rarity(w.Name) + "  " + Seeds.Short(Seeds.Price(w.Name))).Trim(); info.FontSize = 13; info.Foreground = Paint("#4E6679");
            info.HorizontalAlignment = HorizontalAlignment.Right; info.VerticalAlignment = VerticalAlignment.Center; info.Margin = new Thickness(0, 0, 10, 0); info.IsHitTestVisible = false;
            row.Children.Add(info); panel.Children.Add(row);
        }
        Get<TextBlock>("Empty").Visibility = seeds.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Count();
    }
    void Count() { title.Text = seeds.Count == 0 ? "Seeds" : Ticked + " of " + seeds.Count + " seeds"; Button t = Get<Button>("TickAll"); t.Content = seeds.Count > 0 && Ticked == seeds.Count ? "Untick all" : "Tick all"; t.Visibility = seeds.Count == 0 ? Visibility.Collapsed : Visibility.Visible; }

    string last;
    public void Show(Mood m, string d) {
        mood = m; last = d;
        string more = note == "" ? null : note;
        switch (m) {
            case Mood.Ready:    Say("Ready to snipe", more ?? (seeds.Count == 0 ? "Open the seed shop in the game, then press Scan shop." : "Tick your seeds, open the seed shop in the game, then press Start.")); break;
            case Mood.NoGame:   Say("Roblox isn't open", "Open Grow a Garden first, then try again."); break;
            case Mood.OpenShop: Say("Open the seed shop", "I'll carry on as soon as I can see it."); break;
            case Mood.Scanning: Say("Reading the shop", "Hands off the mouse. I won't buy anything."); break;
            case Mood.Scanned:  Say("Found " + seeds.Count + " seeds", "Tick the ones you want, then press Start."); break;
            case Mood.Buying:   Say(d == null ? "Checking the shop" : "Buying " + d, "Hands off the mouse for a moment."); break;
            case Mood.Waiting:  Say("Next restock in " + Clock(Eng.NextRestock), more ?? "Leave the shop open and Roblox in front."); break;
            case Mood.Paused:   Say("Paused", "Click into Roblox to carry on, or press Stop."); break;
            case Mood.Error:    Say("Something went wrong", d + " Close the app and open it again."); break;
        }
        bool run = m != Mood.Ready && m != Mood.NoGame && m != Mood.Scanned && m != Mood.Error;
        go.Content = run ? "Stop" : "Start sniping"; go.Background = Paint(run ? "#1E5A45" : "#C62B36");
        scan.IsEnabled = !run; scan.Opacity = run ? 0.4 : 1;
        foot.Text = bought == 0 ? "F2 start or stop,  F3 close" : bought + (bought == 1 ? " seed bought" : " seeds bought") + ",  F2 stops";
    }
    static string Clock(int s) { return s < 0 ? "..." : s / 60 + ":" + (s % 60).ToString("00"); }
    void Say(string a, string b) { status.Text = a; detail.Text = b; }

    void Decorate() {
        for (int i = 0; i < 40; i++) {
            double size = 1.8 + rnd.NextDouble() * 3.4; Ellipse e = new Ellipse(); e.Width = e.Height = size; e.Fill = Brushes.White; e.Opacity = 0.45 + size / 10;
            snow.Children.Add(e); flakes.Add(e); drift.Add(new double[] { rnd.NextDouble() * 400, rnd.NextDouble() * 226, 7 + size * 5, rnd.NextDouble() * 6.3 });
        }
        System.Windows.Shapes.Path wire = new System.Windows.Shapes.Path(); wire.Stroke = Paint("#0B2A22"); wire.StrokeThickness = 2; wire.Data = Geometry.Parse("M-4,46 Q100,80 200,48 Q300,80 404,46"); lights.Children.Add(wire);
        string[] colors = { "#F2C14E", "#E5525C", "#8FD0E0", "#7CC98F" };
        for (int i = 0; i < 12; i++) {
            double t = (i % 6 + 0.5) / 6, x0 = i < 6 ? -4 : 200, x1 = i < 6 ? 100 : 300, x2 = i < 6 ? 200 : 404, y0 = i < 6 ? 46 : 48, y2 = i < 6 ? 48 : 46;
            double x = (1 - t) * (1 - t) * x0 + 2 * t * (1 - t) * x1 + t * t * x2, y = (1 - t) * (1 - t) * y0 + 2 * t * (1 - t) * 80 + t * t * y2;
            Rectangle cap = new Rectangle(); cap.Width = cap.Height = 5; cap.Fill = wire.Stroke; Canvas.SetLeft(cap, x - 2.5); Canvas.SetTop(cap, y - 1); lights.Children.Add(cap);
            Ellipse b = new Ellipse(); b.Width = 9; b.Height = 13; b.Fill = Paint(colors[i % 4]); Canvas.SetLeft(b, x - 4.5); Canvas.SetTop(b, y + 3); lights.Children.Add(b); bulbs.Add(b);
        }
        Animate(0);
    }
    double lastT;
    public void Animate(double t) {
        double dt = Math.Min(0.1, t - lastT); lastT = t;
        if (!SystemParameters.ClientAreaAnimation && t > 0) return; // Windows "show animations" switched off
        for (int i = 0; i < flakes.Count; i++) {
            double[] f = drift[i]; f[1] += f[2] * dt; if (f[1] > 228) { f[1] = -6; f[0] = rnd.NextDouble() * 400; }
            Canvas.SetLeft(flakes[i], f[0] + 7 * Math.Sin(t * 0.7 + f[3])); Canvas.SetTop(flakes[i], f[1]);
        }
        for (int i = 0; i < bulbs.Count; i++) bulbs[i].Opacity = 0.72 + 0.28 * Math.Sin(t * 1.6 + i * 1.57);
        bool busy = mood == Mood.Buying; swing.Angle = busy ? 6 * Math.Sin(t * 9) : 2 * Math.Sin(t * 1.3); lift.Y = busy ? -7 * Math.Abs(Math.Sin(t * 6)) : 0;
    }

    public void Shot(string file, string element, int w, int h, double scale) {
        FrameworkElement el = Get<FrameworkElement>(element); DrawingVisual v = new DrawingVisual();
        using (DrawingContext c = v.RenderOpen()) {
            VisualBrush vb = new VisualBrush(el); vb.Stretch = Stretch.Uniform;
            if (element == "Mascot") {
                c.DrawRoundedRectangle(Paint("#1D4766"), null, new Rect(0, 0, w, h), w * 0.22, h * 0.22);
                vb.ViewboxUnits = BrushMappingMode.Absolute; vb.Viewbox = new Rect(-28, -5, 156, 156);
            }
            c.DrawRectangle(vb, null, new Rect(0, 0, w * scale, h * scale));
        }
        RenderTargetBitmap r = new RenderTargetBitmap((int)(w * scale), (int)(h * scale), 96, 96, PixelFormats.Pbgra32); r.Render(v);
        PngBitmapEncoder p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(r)); using (FileStream s = File.Create(file)) p.Save(s);
    }
}

static class Program {
    [STAThread]
    static int Main(string[] a) {
        // Developer checks. None of these send any mouse or keyboard input.
        if (a.Length == 3 && a[0] == "--test") { string r; bool ok = ShopTest.Run(a[1], out r); File.WriteAllText(a[2], r); return ok ? 0 : 1; }
        if (a.Length == 3 && a[0] == "--read") { File.WriteAllText(a[2], ShopTest.Describe(a[1])); return 0; }
        bool shots = a.Length == 2 && a[0] == "--shots", first;
        List<Wish> list = Store.Load();
        if (shots) for (int i = 0; i < list.Count; i++) list[i].Buy = i == 2 || i == 3 || i > 20;
        using (Mutex one = new Mutex(true, "SeedSniperChristmas", out first)) {
            if (!first && !shots) { MessageBox.Show("Seed Sniper is already open.", "Seed Sniper"); return 0; }
            Application app = new Application(); Ui ui = new Ui(new Sniper(list), list);
            if (shots) { Shots(ui, a[1]); return 0; }
            ui.Eng.Start(); app.Run(ui.Win);
        }
        return 0;
    }
    static void Shots(Ui ui, string dir) {
        ui.Win.Left = -4000; ui.Win.ShowActivated = false; ui.Win.ShowInTaskbar = false; ui.Win.Show();
        ui.Eng.NextRestock = 133;
        foreach (Mood m in new Mood[] { Mood.Ready, Mood.Waiting, Mood.Buying }) { ui.Show(m, m == Mood.Buying ? "Blueberry" : null); ui.Animate(1); ui.Win.UpdateLayout(); ui.Shot(System.IO.Path.Combine(dir, m + ".png"), "Root", 400, 690, 1.25); }
        ui.ShowSettings(true); ui.Win.UpdateLayout(); ui.Shot(System.IO.Path.Combine(dir, "Settings.png"), "Root", 400, 690, 1.25);
        foreach (int s in new int[] { 16, 24, 32, 48, 64, 256 }) ui.Shot(System.IO.Path.Combine(dir, "icon" + s + ".png"), "Mascot", s, s, 1);
    }
}
