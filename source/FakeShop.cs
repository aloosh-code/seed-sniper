using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

// A pretend seed shop, drawn like the real one. It records what gets clicked. Sends no real input.
public class FakeShop : IGame {
    public class Item { public string Name; public int Stock, Bought; public double Price; }
    public List<Item> Items = new List<Item>();
    public double Cash = 1e17, K = 1;          // K = size of the shop on screen
    public int Notch = 100, Bad, CashClicks;   // Bad = clicks on Robux, Gift, RESTOCK, close or outside the shop
    public string BadWhere = "";
    public bool NoPurple, PromptAfterBuy, Covered, SoldOutText, Wrap;
    int open = -1, now; double offset, target;
    struct Pending { public int At; public Item It; }
    readonly List<Pending> pending = new List<Pending>();
    readonly Font big, mid, tag, head;
    const int PX = 470, PY = 120; // where the shop sits in the window

    public FakeShop(double k, int notch) {
        K = k; Notch = notch;
        big = F(46); mid = F(28); tag = F(27); head = F(42);
        int i = 0;
        foreach (string n in Seeds.Names) { Item it = new Item(); it.Name = n; it.Price = Seeds.Price(n); it.Stock = i % 4 == 3 && i < 31 ? 0 : 1 + (i * 7) % 6; Items.Add(it); i++; }
    }
    public void Lengthen() {
        string[] more = { "Orange Tulip", "Avocado", "Banana", "Pineapple", "Kiwi", "Bell Pepper", "Prickly Pear", "Loquat", "Feijoa", "Pitcher Plant", "Lilac", "Aloe Vera", "Peace Lily", "Rafflesia", "Cauliflower", "Green Apple", "Rose", "Foxglove", "Lavender", "Nectarine", "Hive Fruit", "Moonflower", "Starfruit", "Lemon", "Cherry Blossom", "Durian", "Papaya", "Cranberry", "Eggplant", "Lotus", "Venus Fly Trap", "Soul Fruit", "Cursed Fruit", "Dragon Pepper", "Elephant Ears", "Great Pumpkin", "Trinity Fruit" };
        for (int i = 0; i < more.Length; i++) { Item it = new Item(); it.Name = more[i]; it.Price = 700 + i * 350; it.Stock = 1 + i % 4; Items.Insert(5 + i, it); }
    }
    public int Time { get { return now; } }
    static Font F(float px) { return new Font("Comic Sans MS", px, FontStyle.Bold, GraphicsUnit.Pixel); }

    // List geometry in reference pixels.
    double Top(int i) { return i * 305 + (open >= 0 && i > open ? 165 : 0); }
    double Max { get { return Math.Max(0, Items.Count * 305 + (open >= 0 ? 165 : 0) - 708); } }
    void Settle() {
        for (int i = pending.Count - 1; i >= 0; i--) if (pending[i].At <= now) {
            Item it = pending[i].It; pending.RemoveAt(i);
            if (it.Stock > 0 && Cash >= it.Price) { it.Stock--; it.Bought++; Cash -= it.Price; if (PromptAfterBuy) Covered = true; }
        }
        target = Math.Max(0, Math.Min(Max, target)); offset = target;
    }
    public void Sleep(int ms) { now += ms; Settle(); }
    public void Wheel(Point p, int n, Point park) { target -= n * Notch; target = Math.Max(0, Math.Min(Max, target)); }

    Rectangle Buttons(int i, int which) { // 0 cash, 1 Robux, 2 gift - in list coordinates
        int y = (int)Top(i) + 325;
        return which == 0 ? new Rectangle(50, y, 310, 98) : which == 1 ? new Rectangle(386, y, 310, 98) : new Rectangle(719, y, 114, 98);
    }
    public void Click(Point q, Point park) {
        double x = q.X / K - PX, y = q.Y / K - PY; // relative to the panel
        now += 50; Settle();
        if (Covered) { Note("prompt"); return; }
        double lx = x - 36, ly = y - 123 + offset;
        if (x < 36 || x > 917 || y < 123 || y > 831) { Note("outside list"); return; }
        for (int i = 0; i < Items.Count; i++) {
            if (open == i) {
                if (Buttons(i, 1).Contains((int)lx, (int)ly)) { Note("Robux"); return; }
                if (Buttons(i, 2).Contains((int)lx, (int)ly)) { Note("Gift"); return; }
                if (Buttons(i, 0).Contains((int)lx, (int)ly)) { CashClicks++; Pending d = new Pending(); d.At = now + 150; d.It = Items[i]; pending.Add(d); return; }
            }
            if (ly >= Top(i) && ly < Top(i) + 290) { open = open == i ? -1 : i; Settle(); return; }
        }
    }
    void Note(string s) { Bad++; BadWhere += s + " "; }

    public Bitmap Grab() {
        Settle();
        Bitmap b = new Bitmap((int)(1920 * K), (int)(1080 * K));
        using (Graphics g = Graphics.FromImage(b)) {
            g.Clear(Color.FromArgb(226, 228, 233)); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform((float)K, (float)K); g.TranslateTransform(PX, PY);
            Fill(g, "#7A3B22", 0, 0, 957, 850); Fill(g, "#55B03B", 3, 3, 951, 92);
            int left = 300 - now / 1000 % 300;
            Txt(g, "New seeds in " + left / 60 + "m " + left % 60 + "s", head, Color.White, 18, 18);
            Fill(g, "#0066C8", 598, 14, 261, 68); Fill(g, "#1595FE", 603, 19, 251, 58); Txt(g, "RESTOCK", head, Color.White, 624, 18);
            Fill(g, "#E01010", 874, 16, 60, 62); Txt(g, "X", head, Color.White, 888, 18);
            g.SetClip(new Rectangle(36, 123, 881, 708));
            g.TranslateTransform(36, 123 - (float)offset);
            for (int i = 0; i < Items.Count; i++) {
                float t = (float)Top(i);
                if (t + 460 < offset || t > offset + 708) continue;
                Item it = Items[i];
                Fill(g, "#48200E", 0, t, 881, 288); Fill(g, "#855233", 28, t + 26, 234, 234);
                Title(g, it.Name + " Seed", t);
                Txt(g, it.Stock == 0 && SoldOutText ? "NO STOCK" : "X" + it.Stock + " Stock", mid, Color.FromArgb(170, 170, 170), 276, t + 141);
                Txt(g, Money(it.Price), head, Color.FromArgb(0, 255, 0), 276, t + 190);
                Fill(g, "#A8A8A8", 617, t + 202, 254, 56); Txt(g, "Common", tag, Color.White, 680, t + 210);
                if (i != open) continue;
                Fill(g, "#48200E", 24, t + 304, 834, 142);
                bool gone = it.Stock == 0;
                Draw(g, Buttons(i, 0), gone ? "#808080" : "#10A010", gone ? "#909090" : "#26EE26"); using (Font pf = F(Math.Min(42, 420f / Money(it.Price).Length))) Txt(g, gone ? "NO STOCK" : Money(it.Price), pf, Color.White, 90, t + 345);
                if (!NoPurple) { Draw(g, Buttons(i, 1), "#5A109A", "#9F2EFF"); Txt(g, "21", head, Color.White, 540, t + 345); }
                Draw(g, Buttons(i, 2), "#1060C0", "#3D9BFF"); Txt(g, "Gift", tag, Color.White, 746, t + 390);
            }
            g.ResetClip(); g.ResetTransform();
            if (Covered) { g.ScaleTransform((float)K, (float)K); Fill(g, "#202227", 400, 80, 1100, 800); Txt(g, "Buy Robux item?", head, Color.White, 700, 300); }
        }
        return b;
    }
    // Long names shrink to one line, or with Wrap split over two.
    void Title(Graphics g, string s, float t) {
        float w = g.MeasureString(s, big, 5000, StringFormat.GenericTypographic).Width;
        if (w <= 590) { Txt(g, s, big, Color.White, 276, t + 18); return; }
        if (!Wrap) { using (Font f = F(46 * 590 / w)) Txt(g, s, f, Color.White, 276, t + 18 + (46 - 46 * 590 / w) / 2); return; }
        int cut = s.IndexOf((char)32); using (Font f = F(32)) { Txt(g, s.Substring(0, cut), f, Color.White, 276, t + 12); Txt(g, s.Substring(cut + 1), f, Color.White, 276, t + 48); }
    }
    static string Money(double v) { return v.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture) + "\u00A2"; }
    static void Draw(Graphics g, Rectangle r, string edge, string fill) { Fill(g, edge, r.X, r.Y, r.Width, r.Height); Fill(g, fill, r.X + 4, r.Y + 4, r.Width - 8, r.Height - 8); }
    static void Fill(Graphics g, string c, float x, float y, float w, float h) { using (Brush b = new SolidBrush(ColorTranslator.FromHtml(c))) g.FillRectangle(b, x, y, w, h); }
    static void Txt(Graphics g, string s, Font f, Color c, float x, float y) {
        using (GraphicsPath p = new GraphicsPath()) using (Pen o = new Pen(Color.Black, 5)) using (Brush b = new SolidBrush(c)) {
            o.LineJoin = LineJoin.Round; p.AddString(s, f.FontFamily, (int)f.Style, f.Size, new PointF(x, y), StringFormat.GenericTypographic); g.DrawPath(o, p); g.FillPath(b, p);
        }
    }
}

public static class ShopTest {
    public static string Describe(string file) {
        using (Bitmap b = new Bitmap(file)) {
            Pic p = new Pic(b); Shop s = Shop.Find(p); if (s == null) return "shop not found";
            s.ReadCards(p); string o = "timer " + s.ReadTimer(p) + "s";
            foreach (Card c in s.Cards) { Rectangle r = s.CashButton(p, c); o += "; " + c.Name + " stock " + c.Stock + (r.IsEmpty ? "" : " cash button price " + s.ReadPrice(p, r)); }
            return o;
        }
    }
    static bool ok; static string log;
    static void Check(string what, bool good, string detail) { ok &= good; log += (good ? "PASS  " : "FAIL  ") + what + (good && detail == "" ? "" : "  " + detail) + "\r\n"; }
    static List<Wish> Want(FakeShop f, params string[] names) {
        List<Wish> l = new List<Wish>();
        foreach (FakeShop.Item i in f.Items) { Wish w = new Wish(); w.Name = i.Name; w.Buy = Array.IndexOf(names, i.Name) >= 0; l.Add(w); }
        return l;
    }
    static readonly string[] Pick = { "Carrot", "Blueberry", "Buttercup", "Grape", "Sugar Apple", "Giant Pinecone", "Romanesco", "Octobloom", "Peppermint Delight" };

    // case name: scan, buy-<size%>-<scroll step>, limit, lowcash, nopurple, prompt
    public static bool Run(string name, out string report) {
        ok = true; log = "";
        string[] a = name.Split('-');
        FakeShop f = new FakeShop(a.Length > 1 ? int.Parse(a[1]) / 100.0 : 1, a.Length > 2 ? int.Parse(a[2]) : 100);
        f.Wrap = a[0] == "wrap"; f.SoldOutText = a[0] == "buy" && a.Length > 2 && int.Parse(a[2]) > 100;
        List<Wish> wishes = a[0] == "scan" ? new List<Wish>() : Want(f, Pick);
        Buyer b = new Buyer(f, wishes); string warn = ""; b.Warn = delegate(string s) { warn += s + " "; };
        if (a[0] == "many" || a[0] == "again") { f.Lengthen(); wishes = a[0] == "many" ? new List<Wish>() : Want(f, Pick); b = new Buyer(f, wishes); }
        int[] stock = new int[f.Items.Count]; for (int i = 0; i < stock.Length; i++) stock[i] = f.Items[i].Stock;
        bool closed = false;
        if (a[0] == "limit") b.SpendLimit = 60000000;
        if (a[0] == "lowcash") f.Cash = 56000000;
        f.NoPurple = a[0] == "nopurple"; f.PromptAfterBuy = a[0] == "prompt";
        try { b.Pass(a[0] != "scan" && a[0] != "many"); } catch (ShopClosed) { closed = true; }
        int firstPass = f.Time;
        if (a[0] == "again") { for (int i = 0; i < stock.Length; i++) { f.Items[i].Stock = stock[i]; stock[i] *= 2; } b.Pass(true); }

        int bought = 0; double spent = 0; string wrong = "";
        for (int i = 0; i < stock.Length; i++) {
            FakeShop.Item it = f.Items[i]; bought += it.Bought; spent += it.Bought * it.Price;
            int want = a[0] != "scan" && a[0] != "many" && Array.IndexOf(Pick, it.Name) >= 0 ? stock[i] : 0;
            if (it.Bought != want) wrong += it.Name + " " + it.Bought + "/" + want + " ";
        }
        Check(name + ": never clicked Robux, Gift, RESTOCK or outside", f.Bad == 0, f.BadWhere);
        if (a[0] == "scan" || a[0] == "many") {
            string miss = wishes.Count == f.Items.Count ? "" : wishes.Count + " of " + f.Items.Count + " seeds: ";
            for (int i = 0; i < Math.Min(wishes.Count, f.Items.Count); i++) if (!Text.Same(wishes[i].Name, f.Items[i].Name)) miss += wishes[i].Name + "<>" + f.Items[i].Name + " ";
            Check(name + ": learned every seed in order", miss == "", miss); Check(name + ": bought nothing", bought == 0 && f.CashClicks == 0, "");
        } else if (a[0] == "buy" || a[0] == "again" || a[0] == "wrap") { if (a[0] == "again") Check(name + ": second restock is faster", f.Time - firstPass < firstPass * 0.75, firstPass / 1000 + "s then " + (f.Time - firstPass) / 1000 + "s for " + f.Items.Count + " seeds"); Check(name + ": bought exactly the ticked seeds", wrong == "", wrong + warn); Check(name + ": counter matches", b.Bought == bought, b.Bought + " vs " + bought); }
        else if (a[0] == "limit") Check(name + ": stayed under the limit", spent > 0 && spent <= 60000000 && Math.Abs(spent - b.Spent) < 1, "spent " + spent + ", counted " + b.Spent + ". " + warn);
        else if (a[0] == "lowcash") Check(name + ": stopped clicking when cash ran out", bought > 0 && f.CashClicks <= bought + 2 * Pick.Length, bought + " bought, " + f.CashClicks + " clicks");
        else if (a[0] == "nopurple") Check(name + ": changed buttons are left alone", bought == 0 && f.CashClicks == 0, warn);
        else if (a[0] == "prompt") Check(name + ": stopped as soon as something covered the shop", closed && f.CashClicks == 1, f.CashClicks + " clicks");
        report = log; return ok;
    }
}
