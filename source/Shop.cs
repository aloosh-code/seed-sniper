using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text;
using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Foundation;
using Windows.Storage.Streams;

// A picture as raw pixels, for fast color checks.
public class Pic {
    public readonly int W, H; readonly byte[] px; // BGRA
    public Pic(Bitmap b) {
        W = b.Width; H = b.Height; px = new byte[W * H * 4];
        BitmapData d = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        for (int y = 0; y < H; y++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), px, y * W * 4, W * 4);
        b.UnlockBits(d);
    }
    Pic(int w, int h) { W = w; H = h; px = new byte[w * h * 4]; }
    public int R(int x, int y) { return px[(y * W + x) * 4 + 2]; }
    public int G(int x, int y) { return px[(y * W + x) * 4 + 1]; }
    public int B(int x, int y) { return px[(y * W + x) * 4]; }
    public bool In(int x, int y) { return x >= 0 && y >= 0 && x < W && y < H; }

    public Pic Crop(Rectangle r) {
        r.Intersect(new Rectangle(0, 0, W, H));
        Pic p = new Pic(Math.Max(1, r.Width), Math.Max(1, r.Height));
        for (int y = 0; y < r.Height; y++) System.Buffer.BlockCopy(px, ((y + r.Y) * W + r.X) * 4, p.px, y * p.W * 4, r.Width * 4);
        return p;
    }
    public Pic Double() {
        Pic p = new Pic(W * 2, H * 2);
        for (int y = 0; y < p.H; y++) for (int x = 0; x < p.W; x++) for (int c = 0; c < 4; c++) {
            int x0 = x / 2, y0 = y / 2, x1 = Math.Min(W - 1, x0 + (x & 1)), y1 = Math.Min(H - 1, y0 + (y & 1));
            p.px[(y * p.W + x) * 4 + c] = (byte)((px[(y0 * W + x0) * 4 + c] + px[(y0 * W + x1) * 4 + c] + px[(y1 * W + x0) * 4 + c] + px[(y1 * W + x1) * 4 + c]) / 4);
        }
        return p;
    }
    // Black text on white, enlarged, with a border: what the text reader handles best.
    public static Pic FromMask(bool[,] m, int x0, int x1, int scale) {
        int h = m.GetLength(1), pad = 12 * scale;
        Pic p = new Pic((x1 - x0) * scale + pad * 2, h * scale + pad * 2);
        for (int i = 0; i < p.px.Length; i++) p.px[i] = 255;
        for (int y = 0; y < h * scale; y++) for (int x = 0; x < (x1 - x0) * scale; x++)
            if (m[x0 + x / scale, y / scale]) { int i = ((y + pad) * p.W + x + pad) * 4; p.px[i] = p.px[i + 1] = p.px[i + 2] = 0; }
        return p;
    }
    public List<OcrLine> Read() {
        List<OcrLine> res = new List<OcrLine>();
        if (W < 40 || H < 40) return res;
        using (DataWriter w = new DataWriter())
        using (SoftwareBitmap s = new SoftwareBitmap(BitmapPixelFormat.Bgra8, W, H, BitmapAlphaMode.Premultiplied)) {
            w.WriteBytes(px); s.CopyFromBuffer(w.DetachBuffer());
            IAsyncOperation<OcrResult> job = Ocr.Engine.RecognizeAsync(s);
            while (job.Status == AsyncStatus.Started) Thread.Sleep(1);
            OcrResult r = job.GetResults();
            res.AddRange(r.Lines);
        }
        return res;
    }
}

public static class Ocr {
    static OcrEngine engine;
    public static OcrEngine Engine {
        get {
            if (engine == null) engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US")) ?? OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null) throw new Exception("Windows has no text reader installed. Add English in Windows language settings.");
            return engine;
        }
    }
}

public class Card { public string Name; public Rectangle NameBox, StockBox; public int Stock = -1; /* -1 = could not read */ }

public class Shop {
    public double S;                 // size of the shop compared with the reference screenshots
    public Rectangle Restock, View;  // blue button (never clicked) and the visible part of the list
    public List<Card> Cards = new List<Card>();

    // ---- colors ----
    static bool Blue(Pic p, int x, int y) { return p.B(x, y) > 200 && p.R(x, y) < 60 && p.G(x, y) > 100 && p.G(x, y) < 190; }
    public static bool Cash(Pic p, int x, int y) { return p.G(x, y) > 215 && p.R(x, y) < 75 && p.B(x, y) < 75; }
    public static bool Robux(Pic p, int x, int y) { return p.B(x, y) > 215 && p.R(x, y) > 120 && p.R(x, y) < 190 && p.G(x, y) < 90; }
    public static bool CardBack(Pic p, int x, int y) { return Math.Abs(p.R(x, y) - 0x48) < 16 && Math.Abs(p.G(x, y) - 0x20) < 14 && Math.Abs(p.B(x, y) - 0x0E) < 14; }

    static bool Red(Pic p, int x, int y) { return p.R(x, y) > 190 && p.G(x, y) < 70 && p.B(x, y) < 70; }

    // Finds the shop by its blue RESTOCK button with the red X beside it, then works out where everything else is
    // from that button's size.
    public static Shop Find(Pic p) {
        bool[] seen = new bool[p.W * p.H];
        for (int y = 4; y < p.H; y += 8) for (int x = 4; x < p.W; x += 8) {
            if (seen[y * p.W + x] || !Blue(p, x, y)) continue;
            Rectangle box = BlueBox(p, x, y, seen);
            double shape = box.Width / (double)box.Height;
            if (box.Width < 90 || shape < 3.8 || shape > 4.8) continue;
            Shop s = new Shop(); s.Restock = box; s.S = box.Width / 251.0;
            int red = 0, cy = box.Y + box.Height / 6;
            for (int q = box.Right + s.Z(12); q < box.Right + s.Z(90) && q < p.W; q++) if (Red(p, q, cy)) red++;
            if (red < s.Z(35)) continue;
            s.View = Rectangle.FromLTRB(box.X - s.Z(566), box.Y + s.Z(104), box.X + s.Z(314), box.Y + s.Z(812));
            if (s.View.Left < 0 || s.View.Right > p.W || s.View.Bottom > p.H) continue;
            return s;
        }
        return null;
    }    public int Z(double referencePixels) { return (int)Math.Round(referencePixels * S); }

    static Rectangle BlueBox(Pic p, int sx, int sy, bool[] seen) {
        Stack<int> todo = new Stack<int>(); todo.Push(sy * p.W + sx);
        int l = sx, r = sx, t = sy, b = sy;
        while (todo.Count > 0) {
            int i = todo.Pop(); int x = i % p.W, y = i / p.W;
            if (seen[i] || !Blue(p, x, y)) continue;
            seen[i] = true;
            if (x < l) l = x; if (x > r) r = x; if (y < t) t = y; if (y > b) b = y;
            if (x > 0) todo.Push(i - 1); if (x < p.W - 1) todo.Push(i + 1); if (y > 0) todo.Push(i - p.W); if (y < p.H - 1) todo.Push(i + p.W);
        }
        return Rectangle.FromLTRB(l, t, r + 1, b + 1);
    }

    // True while the RESTOCK button is still where it was, so the shop is open and nothing covers it.
    public bool StillOpen(Pic p) {
        int ok = 0;
        foreach (double fx in new double[] { 0.04, 0.96 }) foreach (double fy in new double[] { 0.15, 0.5, 0.85 }) {
            int x = Restock.X + (int)(Restock.Width * fx), y = Restock.Y + (int)(Restock.Height * fy);
            if (p.In(x, y) && Blue(p, x, y)) ok++;
        }
        return ok >= 5;
    }

    // Only the white lettering, without its black outline or the background.
    static bool[,] White(Pic p, Rectangle r) {
        r.Intersect(new Rectangle(0, 0, p.W, p.H));
        bool[,] m = new bool[Math.Max(1, r.Width), Math.Max(1, r.Height)];
        for (int x = 0; x < r.Width; x++) for (int y = 0; y < r.Height; y++)
            m[x, y] = p.R(r.X + x, r.Y + y) > 225 && p.G(r.X + x, r.Y + y) > 225 && p.B(r.X + x, r.Y + y) > 225;
        return m;
    }

    // Seconds until the next restock, or -1.
    public int ReadTimer(Pic p) {
        bool[,] m = White(p, Rectangle.FromLTRB(Restock.X - Z(585), Restock.Y - Z(4), Restock.X - Z(8), Restock.Bottom + Z(4)));
        foreach (int scale in S < 0.85 ? new int[] { 2, 3, 1 } : new int[] { 1, 2 }) {
            string s = "";
            foreach (OcrLine l in Pic.FromMask(m, 0, m.GetLength(0), scale).Read()) s += l.Text + " ";
            int sec = Text.Seconds(s);
            if (sec >= 0) return sec;
        }
        return -1;
    }
    public void ReadCards(Pic p) {
        Cards.Clear();
        zoom = S < 0.85 ? 2 : 1;
        Pic list = p.Crop(View);
        List<OcrLine> lines = (zoom == 2 ? list.Double() : list).Read();
        foreach (OcrLine l in lines) {
            int seed = -1;
            for (int i = 0; i < l.Words.Count; i++) if (Text.Distance(l.Words[i].Text.ToLowerInvariant(), "seed") <= 1) seed = i;
            if (seed < 0) continue;
            StringBuilder name = new StringBuilder(); Rectangle box = Box(l.Words[0]);
            for (int i = 0; i <= seed; i++) { box = Rectangle.Union(box, Box(l.Words[i])); if (i < seed) name.Append(i > 0 ? " " : "").Append(l.Words[i].Text); }
            string text = name.ToString();
            // The reader sometimes splits one line into pieces. Add a piece directly to the left.
            foreach (OcrLine side in lines) {
                if (side == l || side.Words.Count == 0) continue;
                Rectangle u = Box(side.Words[0]); foreach (OcrWord w in side.Words) u = Rectangle.Union(u, Box(w));
                if (Math.Abs(u.Top + u.Height / 2 - box.Top - box.Height / 2) > Z(14) || u.Right > box.Left + Z(4) || box.Left - u.Right > Z(50)) continue;
                text = side.Text + " " + text; box = Rectangle.Union(box, u);
                break;
            }
            // A long name may be split over two lines. Add the line directly above.
            foreach (OcrLine up in lines) {
                if (up == l || up.Words.Count == 0) continue;
                Rectangle u = Box(up.Words[0]);
                if (Math.Abs(u.Left - box.Left) > Z(25) || u.Top >= box.Top - Z(8) || box.Top - u.Bottom > Z(16) || u.Height > box.Height * 1.8 || Text.Distance(up.Words[up.Words.Count - 1].Text.ToLowerInvariant(), "stock") <= 1) continue;
                text = up.Text + " " + text; foreach (OcrWord w in up.Words) box = Rectangle.Union(box, Box(w));
                break;
            }
            box.Offset(View.Location);
            // Skip cards that are cut off at either end of the list.
            if (box.Top < View.Top + Z(3) || box.Top + Z(165) > View.Bottom) continue;
            Card c = new Card(); c.Name = Text.Clean(text); c.NameBox = box;
            if (c.Name.Length > 1) Cards.Add(c);
        }
        foreach (OcrLine l in lines) {
            int k = -1;
            for (int i = 0; i < l.Words.Count; i++) if (Text.Distance(l.Words[i].Text.ToLowerInvariant(), "stock") <= 1) k = i;
            if (k < 0) continue;
            string before = "";
            Rectangle box = Box(l.Words[k]);
            for (int i = 0; i < k; i++) { before += l.Words[i].Text; box = Rectangle.Union(box, Box(l.Words[i])); }
            box.Offset(View.Location);
            foreach (Card c in Cards) {
                int gap = box.Top - c.NameBox.Top;
                if (gap > Z(70) && gap < Z(160)) { c.StockBox = box; c.Stock = Text.Stock(before); }
            }
        }
        Cards.Sort(delegate(Card a, Card b) { return a.NameBox.Top.CompareTo(b.NameBox.Top); });
    }
    int zoom = 1;
    Rectangle Box(OcrWord w) { return new Rectangle((int)w.BoundingRect.X / zoom, (int)w.BoundingRect.Y / zoom, (int)w.BoundingRect.Width / zoom, (int)w.BoundingRect.Height / zoom); }

    // The green cash button that belongs to this card. It only counts with the purple Robux button right beside it,
    // which proves this is the row of buy buttons and shows exactly which of them is cash.
    public Rectangle CashButton(Pic p, Card c) {
        int from = c.NameBox.Top + Z(230), to = Math.Min(View.Bottom, c.NameBox.Top + Z(400));
        for (int y = from; y < to; y += 2) {
            int run = 0;
            for (int x = View.Left; x < View.Right; x++) {
                if (p.In(x, y) && Cash(p, x, y)) { run++; continue; }
                if (run >= Z(270)) {
                    int left = x - run, right = x;
                    bool purple = false;
                    for (int q = right; q < Math.Min(right + Z(60), View.Right); q++) if (Robux(p, q, y)) { purple = true; break; }
                    if (!purple) return Rectangle.Empty;
                    int px = left + Z(14), top = y, bottom = y;
                    while (top - 1 >= View.Top && Cash(p, px, top - 1)) top--;
                    while (bottom + 1 < View.Bottom && Cash(p, px, bottom + 1)) bottom++;
                    Rectangle r = Rectangle.FromLTRB(left, top, right, bottom + 1);
                    return r.Height >= Z(60) ? r : Rectangle.Empty; // too short = cut off by the edge of the list
                }
                run = 0;
            }
        }
        return Rectangle.Empty;
    }

    // Reads the price printed on the cash button, or -1.
    public double ReadPrice(Pic p, Rectangle button) {
        bool[,] m = White(p, Rectangle.Inflate(button, -Z(10), -Z(8)));
        int w = m.GetLength(0), h = m.GetLength(1);
        // Count the characters by looking for empty columns between them. Commas and dots are too short to count.
        int start = -1, top = h, bottom = 0;
        List<int[]> all = new List<int[]>(), tall = new List<int[]>();
        for (int x = 0; x <= w; x++) {
            bool ink = false;
            if (x < w) for (int y = 0; y < h; y++) if (m[x, y]) { ink = true; if (y < top) top = y; if (y > bottom) bottom = y; }
            if (ink && start < 0) start = x;
            if (!ink && start >= 0) {
                all.Add(new int[] { start, x });
                if (bottom - top > Z(18)) tall.Add(new int[] { start, x });
                start = -1; top = h; bottom = 0;
            }
        }
        if (tall.Count < 2) return -1;
        if (all[0][0] == 0 || all[all.Count - 1][1] >= w) return -1; // cut off
        // The last character is the cent sign, which the reader turns into $ or a digit. Trust the result only if
        // the number of characters matches, then drop that last one.
        foreach (List<int[]> set in new List<int[]>[] { all, tall }) foreach (int scale in new int[] { 1, 2, 3 }) foreach (int gap in set == all ? new int[] { 0 } : new int[] { 4, 7, 11 }) {
            bool[,] line = m; int x0 = all[0][0], x1 = all[all.Count - 1][1];
            if (set == tall) {
                line = new bool[w * 2 + tall.Count * 24, h]; x0 = x1 = 0;
                foreach (int[] g in tall) { for (int x = g[0]; x < g[1]; x++) for (int y = 0; y < h; y++) line[x1 + x - g[0], y] = m[x, y]; x1 += g[1] - g[0] + Math.Max(2, Z(gap)); }
            }
            string s = "";
            foreach (OcrLine l in Pic.FromMask(line, x0, x1, scale).Read()) s += l.Text;
            s = s.Replace(" ", "");
            if (s.Length < 2 || Regex.Replace(s, "[.,]", "").Length != tall.Count) continue;
            if ("$cC(\u00A2\u20ACeE<{[".IndexOf(s[s.Length - 1]) < 0) continue; // must end in something shaped like a cent sign
            double v = Text.Money(s.Substring(0, s.Length - 1));
            if (v >= 0) return v;
        }        return -1;
    }
}
public static class Text {
    public static int Distance(string a, string b) {
        int[] d = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) d[j] = j;
        for (int i = 1; i <= a.Length; i++) {
            int prev = d[0]; d[0] = i;
            for (int j = 1; j <= b.Length; j++) { int t = d[j]; d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), prev + (a[i - 1] == b[j - 1] ? 0 : 1)); prev = t; }
        }
        return d[b.Length];
    }
    public static string Clean(string s) { return Regex.Replace(Regex.Replace(s, @"[^\p{L}\p{Nd}' \-]", ""), @"\s+", " ").Trim(' ', '-', '\''); }
    // Same seed even if the reader got a letter wrong. Short names must match exactly.
    public static bool Same(string a, string b) {
        a = a.ToLowerInvariant().Replace(" ", ""); b = b.ToLowerInvariant().Replace(" ", "");
        return a == b || Distance(a, b) <= Math.Min(a.Length, b.Length) / 6;
    }
    static string Digits(string s) { return s.Replace('O', '0').Replace('o', '0').Replace('I', '1').Replace('l', '1').Replace('|', '1').Replace('S', '5').Replace('Z', '2'); }
    public static int Stock(string s) {
        if (Regex.IsMatch(s, "^no", RegexOptions.IgnoreCase)) return 0;
        Match m = Regex.Match(Digits(s), @"^[xX×]?\s*(\d{1,3})$");
        return m.Success ? int.Parse(m.Groups[1].Value) : -1;
    }
    public static int Seconds(string s) {
        Match m = Regex.Match(s, @"([\dOoIl]{1,2})\s*m\s*([\dOoIlS]{1,2})\s*[s5]?(\s|$)");
        if (m.Success) return int.Parse(Digits(m.Groups[1].Value)) * 60 + int.Parse(Digits(m.Groups[2].Value));
        m = Regex.Match(s, @"([\dOoIl]{1,2})\s*s(\s|$)");
        if (m.Success) return int.Parse(Digits(m.Groups[1].Value));
        m = Regex.Match(s, @"([\dOoIl]{1,2})\s*m(\s|$)");
        return m.Success ? int.Parse(Digits(m.Groups[1].Value)) * 60 : -1;
    }
    public static double Money(string s) {
        s = s.Replace(" ", "");
        double mult = 1;
        Match suffix = Regex.Match(s, "[KkMmBbTt]$");
        if (suffix.Success) { s = s.Substring(0, s.Length - 1); mult = Math.Pow(1000, "KMBT".IndexOf(char.ToUpperInvariant(suffix.Value[0])) + 1); }
        s = Digits(s);
        if (Regex.IsMatch(s, @"^\d{1,3}([.,]\d{3})+$") && mult == 1) s = s.Replace(",", "").Replace(".", "");
        s = s.Replace(',', '.');
        double v;
        return Regex.IsMatch(s, @"^\d+(\.\d+)?$") && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v * mult : -1;
    }
}
