using System;
using System.Collections.Generic;

// The seed shop as listed on the wiki in December 2026. Only a starting point: "Scan shop" reads the real list after game updates.
public static class Seeds {
    class Info { public string Name, Rarity; public double Price; }
    static readonly List<Info> all = new List<Info>();
    static void Add(string rarity, params object[] namesAndPrices) {
        for (int i = 0; i < namesAndPrices.Length; i += 2) { Info s = new Info(); s.Rarity = rarity; s.Name = (string)namesAndPrices[i]; s.Price = Convert.ToDouble(namesAndPrices[i + 1]); all.Add(s); }
    }
    static Seeds() {
        Add("Common", "Carrot", 10, "Strawberry", 50);
        Add("Uncommon", "Blueberry", 400, "Buttercup", 600);
        Add("Rare", "Tomato", 800, "Corn", 1300, "Daffodil", 1000);
        Add("Legendary", "Watermelon", 2500, "Pumpkin", 3000, "Apple", 3250, "Bamboo", 4000);
        Add("Mythical", "Coconut", 6000, "Cactus", 15000, "Dragon Fruit", 50000, "Mango", 100000);
        Add("Divine", "Grape", 850000, "Mushroom", 150000, "Pepper", 1000000, "Cacao", 2500000, "Sunflower", 5555555);
        Add("Prismatic", "Beanstalk", 10000000, "Ember Lily", 15000000, "Sugar Apple", 25000000, "Burning Bud", 40000000, "Giant Pinecone", 55000000, "Elder Strawberry", 70000000, "Romanesco", 10e9);
        Add("Transcendent", "Crimson Thorn", 10e12, "Zebrazinkle", 200e12, "Octobloom", 500e12, "Alien Apple", 1000e12, "Peppermint Delight", 5e12);
    }
    static Info Get(string name) { foreach (Info s in all) if (Text.Same(s.Name, name)) return s; return null; }
    public static List<string> Names { get { List<string> l = new List<string>(); foreach (Info s in all) l.Add(s.Name); return l; } }
    public static string Rarity(string name) { Info s = Get(name); return s == null ? "New" : s.Rarity; }
    public static double Price(string name) { Info s = Get(name); return s == null ? -1 : s.Price; }
    public static string Short(double v) {
        if (v < 0) return "";
        string[] unit = { "", "K", "M", "B", "T", "Qa" }; int u = 0;
        while (v >= 1000 && u < unit.Length - 1) { v /= 1000; u++; }
        return v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + unit[u] + "\u00A2";
    }
}
