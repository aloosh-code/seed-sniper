using System;
using System.Collections.Generic;
using System.Drawing;

// The game as the buyer sees it. The app uses the real screen and mouse; the tests use a simulated shop.
public interface IGame {
    Bitmap Grab();                 // the game window
    void Click(Point p, Point park); // in game window pixels; the mouse then rests at park, away from any button
    void Wheel(Point p, int notches, Point park); // positive = up
    void Sleep(int ms);            // throws when the user stops the app or leaves the game
}
public class ShopClosed : Exception { }

public class Wish { public string Name; public bool Buy; }

public class Buyer {
    readonly IGame game;
    public readonly List<Wish> Wishes;
    public double SpendLimit;          // per restock, 0 = no limit
    public int Bought;
    public double Spent;               // since the last restock; the caller resets it
    public Action<string> Say = delegate { };
    public Action<string, int> BoughtOne = delegate { };
    public Action ListChanged = delegate { };
    public Action<string> Warn = delegate { };
    Shop shop; Pic pic;
    double pxPerNotch;                 // learned while scrolling

    public Buyer(IGame g, List<Wish> wishes) { game = g; Wishes = wishes; }

    Wish Match(string name) {
        foreach (Wish w in Wishes) if (string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase)) return w;
        foreach (Wish w in Wishes) if (Text.Same(w.Name, name)) return w;
        return null;
    }

    void Look() { using (Bitmap b = game.Grab()) pic = new Pic(b); }

    // Finds the shop from scratch. Seconds to the next restock, -1 = timer unreadable, -2 = shop not open.
    public int Timer() {
        Look();
        if (shop == null || !shop.StillOpen(pic)) shop = Shop.Find(pic);
        return shop == null ? -2 : shop.ReadTimer(pic);
    }

    void See() {
        Look();
        if (shop == null || !shop.StillOpen(pic)) {
            game.Sleep(250); Look();
            shop = Shop.Find(pic);
            if (shop == null) throw new ShopClosed();
        }
        shop.ReadCards(pic);
    }

    // ---- scrolling ----
    // Plain border between the title bar and the list: nothing to press there.
    Point Park { get { return new Point(shop.Restock.X - shop.Z(100), shop.Restock.Bottom + shop.Z(24)); } }
    Point Middle { get { return new Point(shop.View.X + shop.View.Width / 2, shop.View.Y + shop.View.Height / 2); } }

    // Moves the list by about this many reference pixels (positive = towards the top). False if it did not move.
    bool Scroll(double amount) {
        List<Card> before = new List<Card>(shop.Cards); Pic old = pic;
        double px = Math.Abs(amount) * shop.S;
        int n = pxPerNotch > 0 ? Math.Max(1, (int)(px / pxPerNotch)) : 1;
        game.Wheel(Middle, amount > 0 ? n : -n, Park);
        game.Sleep(260);
        See();
        foreach (Card a in before) foreach (Card b in shop.Cards)
            if (a.Name == b.Name && Math.Abs(a.NameBox.Y - b.NameBox.Y) > 3) { pxPerNotch = Math.Max(pxPerNotch, Math.Abs(a.NameBox.Y - b.NameBox.Y) / (double)n); return true; }
        return Differs(old, pic, shop.View) > shop.View.Width * shop.View.Height / 50;
    }
    void ToEnd(bool top) {
        for (int i = 0, still = 0; i < 80 && still < 2; i++) {
            Pic old = pic;
            game.Wheel(Middle, top ? 12 : -12, Park); game.Sleep(180);
            Look(); if (!shop.StillOpen(pic)) throw new ShopClosed();
            still = Differs(old, pic, shop.View) > shop.View.Width * shop.View.Height / 50 ? 0 : still + 1;
        }
        game.Sleep(150); See();
    }
    static int Differs(Pic a, Pic b, Rectangle r) {
        r.Intersect(new Rectangle(0, 0, Math.Min(a.W, b.W), Math.Min(a.H, b.H)));
        int n = 0;
        for (int y = r.Top; y < r.Bottom; y++) for (int x = r.Left; x < r.Right; x++)
            if (Math.Abs(a.R(x, y) - b.R(x, y)) + Math.Abs(a.G(x, y) - b.G(x, y)) + Math.Abs(a.B(x, y) - b.B(x, y)) > 90) n++;
        return n;
    }

    // ---- passes ----
    // Goes through the list from the bottom, where the rarest seeds are, to the top. The first time it looks at every
    // seed. After that the order is known, so it jumps straight to the ticked ones and stops after the last.
    bool lookAtAll = true;
    public void Pass(bool buy) {
        List<string> done = new List<string>(), seen = new List<string>();
        bool all = !buy || lookAtAll;
        See(); ToEnd(false);
        bool added = false;
        int insertAt = -1;
        for (int guard = 0, stuck = 0; guard < 900 && stuck < 2; guard++) {
            bool again = false;
            for (int i = shop.Cards.Count - 1; i >= 0; i--) {
                Card c = shop.Cards[i];
                Wish w = Match(c.Name);
                if (w == null) {
                    // New in the shop. Going upwards, so it belongs just before the seed below it.
                    w = new Wish(); w.Name = c.Name;
                    Wish below = i + 1 < shop.Cards.Count ? Match(shop.Cards[i + 1].Name) : insertAt >= 0 && insertAt < Wishes.Count ? Wishes[insertAt] : null;
                    int at = below == null ? Wishes.Count : Wishes.IndexOf(below);
                    Wishes.Insert(at, w); added = true;
                }
                insertAt = Wishes.IndexOf(w);
                if (!seen.Contains(w.Name)) seen.Add(w.Name);
                if (!buy || !w.Buy || done.Contains(w.Name)) continue;
                done.Add(w.Name);
                if (c.Stock == 0) continue;
                BuyOut(w);
                again = true; break; // the list may have moved, so look again before going on
            }
            if (again) { stuck = 0; continue; }
            double step = 330;
            if (!all && shop.Cards.Count > 0) {
                Wish top = Match(shop.Cards[0].Name); int here = top == null ? -1 : Wishes.IndexOf(top), next = -1;
                for (int i = here - 1; i >= 0; i--) if (Wishes[i].Buy && !done.Contains(Wishes[i].Name)) { next = i; break; }
                if (here >= 0 && next < 0) break;
                step = Math.Max(330, (here - next) * 305 - 330); // stop a card early rather than overshoot
            }
            stuck = Scroll(step) ? 0 : stuck + 1;
        }
        bool missing = false;
        foreach (Wish w in Wishes) if (w.Buy && !seen.Contains(w.Name)) { missing = true; if (all) Warn(w.Name + " wasn't in the shop."); }
        lookAtAll = missing && !all;
        // A scan also forgets seeds an update took out, but never one that is ticked.
        if (!buy && seen.Count > 0 && Wishes.RemoveAll(delegate(Wish w) { return !w.Buy && !seen.Contains(w.Name); }) > 0) added = true;
        if (added || !buy) ListChanged();
        ToEnd(false);
    }

    Card FindCard(Wish w) { foreach (Card c in shop.Cards) if (Match(c.Name) == w) return c; return null; }

    void BuyOut(Wish w) {
        Say(w.Name);
        Card c = null;
        Rectangle cash = Rectangle.Empty;
        // Bring the card's buy buttons into view, opening the card if needed.
        for (int tries = 0; tries < 7; tries++) {
            c = FindCard(w);
            if (c == null) { Scroll(150); continue; }
            cash = shop.CashButton(pic, c);
            if (!cash.IsEmpty) break;
            int hidden = c.NameBox.Top + shop.Z(410) - shop.View.Bottom;
            if (hidden > 0 && Scroll(-(hidden / shop.S + 20))) continue;
            Point open = new Point(shop.View.X + shop.Z(500), c.NameBox.Top + shop.Z(87)); // empty part of the card, under the name
            if (!Solid(open, Shop.CardBack, 4)) break;
            game.Click(open, Park); game.Sleep(500); See();
        }
        if (cash.IsEmpty || c == null) { Warn("Skipped " + w.Name + ": no cash button."); return; }

        double price = -1;
        if (SpendLimit > 0) {
            // Of the price on the button and the price on record, count the higher one.
            price = Math.Max(shop.ReadPrice(pic, cash), Seeds.Price(w.Name));
            if (price <= 0) { Warn("Skipped " + w.Name + ": couldn't read its price."); return; }
        }
        int left = c.Stock > 0 ? c.Stock : 60, misses = 0;
        while (left > 0 && misses < 2) {
            if (SpendLimit > 0 && Spent + price > SpendLimit) { Warn("Spending limit reached at " + w.Name + "."); return; }
            Look();
            if (!shop.StillOpen(pic)) throw new ShopClosed();
            // Checked again right before every click: green cash button here, purple Robux button beside it.
            Rectangle now = shop.CashButton(pic, c);
            if (now.IsEmpty) return; // sold out
            Point p = ClearSpot(now);
            if (p.IsEmpty || !shop.View.Contains(p)) { Warn("Skipped " + w.Name + ": no clear spot on the cash button."); return; }
            Rectangle stock = Rectangle.FromLTRB(c.NameBox.Left - shop.Z(8), c.NameBox.Top + shop.Z(108), shop.View.X + shop.Z(580), c.NameBox.Top + shop.Z(158));
            Pic before = pic;
            game.Click(p, Park);
            bool changed = false;
            for (int i = 0; i < 6 && !changed; i++) { game.Sleep(90); Look(); changed = Differs(before, pic, stock) > 10 * shop.S * shop.S; }
            if (!shop.StillOpen(pic)) throw new ShopClosed();
            // The stock number going down is the proof that a seed was bought.
            if (changed) { misses = 0; left--; Bought++; if (price > 0) Spent += price; BoughtOne(w.Name, Bought); }
            else misses++;
        }
        if (misses >= 2) Warn("Couldn't buy more " + w.Name + ". You may be low on cash.");
    }

    // A plain green spot on the cash button, away from the price text and the edges.
    Point ClearSpot(Rectangle b) {
        foreach (double fy in new double[] { 0.5, 0.16, 0.84 }) foreach (double fx in new double[] { 0.1, 0.25, 0.5, 0.75 }) {
            Point p = new Point(b.X + (int)(b.Width * fx), b.Y + (int)(b.Height * fy));
            if (Solid(p, Shop.Cash, Math.Max(3, shop.Z(5)))) return p;
        }
        return Point.Empty;
    }

    // True if everything around the point is the expected color.
    bool Solid(Point p, Func<Pic, int, int, bool> color, int r) {
        for (int y = p.Y - r; y <= p.Y + r; y++) for (int x = p.X - r; x <= p.X + r; x++) if (!pic.In(x, y) || !color(pic, x, y)) return false;
        return true;
    }
}
