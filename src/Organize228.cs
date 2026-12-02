// Hallow Keys 2.28 - a much smarter "Organize for me", and folder colours and icons (the logic; the window parts are in Features228UI.cs).
//  - 19 kinds of site (Developer & cloud, Learning, Security & identity, Food & delivery, Health, Government & taxes, Rent & home, Cars &
//    transport, Kids & family, Crypto... and the 2.15 ones) from a built-in list of about 2,000 sites (tools\categories.txt and the sections of
//    tools\sites.txt, compiled into Categories.g.cs - nothing is looked up on the network). In order: the login's site (exact host, then its
//    registrable domain), the brand list, the end of the address (.edu, .ac.uk, .gov, .gov.uk...), a name in the title ("MongoDB",
//    "Bilt Rewards"), then whole words in the title or the site's name ("course", "rent", "pharmacy"). A word alone is never "sure".
//  - your own folders first: a folder you already have for the kind ("Dev", "School", "Bills" - by synonyms), and what you did yourself: when
//    logins of a site, or most logins of a kind, are already in one of your folders, the others go there too
//  - proposals are per folder (one item is enough when the match is sure or the folder is yours); the rest is listed so you can pick a
//    folder by hand. Items already in a folder are never moved.
//  - folder colours and icons (FolderStyle): kept inside the encrypted vault in a list older versions keep as unknown data, synced per
//    folder (the latest change wins), with a sensible default for the folders Organize for me makes
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace HallowKeys
{
    // ---- the built-in list (Categories.g.cs): site -> kind, names -> kind, words -> kind, address endings -> kind
    public static partial class CategoryList
    {
        class Name { public string[] Words; public bool Exact; public string Category, Site; }
        static Dictionary<string, string> bySite;
        static List<Name> names;
        static Dictionary<string, string> words;
        static List<KeyValuePair<string, string>> endings;   // (ending, category)
        static readonly object gate = new object();
        static void Build()
        {
            if (bySite != null) return;
            lock (gate)
            {
                if (bySite != null) return;
                var s = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); var n = new List<Name>(); var w = new Dictionary<string, string>(StringComparer.Ordinal);
                var e = new List<KeyValuePair<string, string>>(); var defaults = new List<string[]>();
                foreach (var line in Data.Split('\n'))
                {
                    var p = line.Split(new[] { '|' }, 3); if (p.Length < 3) continue;
                    var cat = p[1]; var rest = p[2];
                    switch (p[0])
                    {
                        case "S": foreach (var site in rest.Split(' ')) if (site.Length > 0 && !s.ContainsKey(site)) s[site] = cat; break;
                        case "N":
                            {
                                var q = rest.Split(new[] { '|' }, 2); if (!s.ContainsKey(q[0])) s[q[0]] = cat;
                                if (q.Length > 1) foreach (var a in q[1].Split('|')) { bool exact = a.StartsWith("="); var ws = Brands.Words(exact ? a.Substring(1) : a); if (ws.Length > 0) n.Add(new Name { Words = ws, Exact = exact, Category = cat, Site = q[0] }); }
                                break;
                            }
                        case "W": foreach (var x in rest.Split(' ')) if (x.Length > 0 && !w.ContainsKey(x)) w[x] = cat; break;
                        case "T": foreach (var x in rest.Split(' ')) if (x.Length > 0) e.Add(new KeyValuePair<string, string>(x, cat)); break;
                        case "D": defaults.Add(new[] { cat, rest }); break;
                    }
                }
                foreach (var d in defaults) foreach (var site in d[1].Split(' ')) if (site.Length > 0 && !s.ContainsKey(site)) s[site] = d[0];   // sites.txt sections: only what isn't listed
                names = n; words = w; endings = e; bySite = s;
            }
        }
        public static int Sites { get { Build(); return bySite.Count; } }
        // a host -> its kind: the host itself, then its parents down to the registrable domain (www. ignored)
        public static string ForHost(string host, out string matched)
        {
            matched = null; host = Domain.Ascii(host); if (string.IsNullOrEmpty(host)) return null;
            Build();
            if (host.StartsWith("www.")) host = host.Substring(4);
            var reg = Domain.Registrable(host) ?? host;
            for (var h = host; h != null; h = h.Contains(".") ? h.Substring(h.IndexOf('.') + 1) : null)
            {
                string c; if (bySite.TryGetValue(h, out c)) { matched = h; return c; }
                if (h.Length <= reg.Length) break;
            }
            return null;
        }
        public static string ForHost(string host) { string m; return ForHost(host, out m); }
        // .edu / .edu.au / .ac.uk / k12 -> Learning, .gov / .gov.uk / .mil / .gob.mx / .gouv.fr / .gc.ca -> Government & taxes
        public static string ForEnding(string host, out string ending)
        {
            ending = null; host = Domain.Ascii(host); if (string.IsNullOrEmpty(host)) return null;
            Build();
            var l = host.Split('.'); if (l.Length < 2) return null;
            System.Net.IPAddress ip; if (System.Net.IPAddress.TryParse(host.Trim('[', ']'), out ip)) return null;
            foreach (var kv in endings)
            {
                var t = kv.Key;
                if (l[l.Length - 1] == t) { ending = "." + t; return kv.Value; }                                                             // example.edu
                if (l.Length >= 3 && l[l.Length - 2] == t && l[l.Length - 1].Length == 2) { ending = "." + t + "." + l[l.Length - 1]; return kv.Value; }   // example.ac.uk
                if (t == "k12" && l.Take(l.Length - 1).Contains("k12")) { ending = ".k12"; return kv.Value; }                                    // school.k12.ca.us
            }
            return null;
        }
        // a title -> the kind of the service it names (the longest name wins; "=name" only as the whole title)
        public static string ForName(string title, out string site, out string shown)
        {
            site = null; shown = null; if (string.IsNullOrWhiteSpace(title)) return null;
            Build();
            var tw = Brands.Words(title); if (tw.Length == 0) return null;
            var whole = string.Join(" ", tw); var squash = string.Concat(tw);
            Name best = null; int score = 0;
            foreach (var a in names)
            {
                var aj = string.Join(" ", a.Words);
                bool hit = a.Exact ? whole == aj || squash == string.Concat(a.Words) : Has(tw, a.Words) || squash == string.Concat(a.Words);
                if (!hit) continue;
                var sc = a.Words.Length * 100 + aj.Length;
                if (sc > score) { score = sc; best = a; }
            }
            if (best == null) return null;
            site = best.Site; shown = string.Join(" ", best.Words); return best.Category;
        }
        public static string ForWord(string w) { Build(); string c; return w != null && words.TryGetValue(w, out c) ? c : null; }
        static bool Has(string[] hay, string[] needle)
        {
            for (int i = 0; i + needle.Length <= hay.Length; i++) { int k = 0; while (k < needle.Length && hay[i + k] == needle[k]) k++; if (k == needle.Length) return true; }
            return false;
        }
    }

    // why a login is of a kind - "sure" when the site, a brand or a name says so; a word alone is a guess
    public class CatMatch
    {
        public string Category, Why; public bool Sure;
        public override string ToString() { return Category + (Sure ? " (sure): " : " (guess): ") + Why; }
    }

    public static partial class Tidy
    {
        public static CatMatch Classify(Item it)
        {
            if (it == null || it.Deleted != null) return null;
            if (it.Type == "card" || it.Type == "bank") return new CatMatch { Category = Brands.Money, Why = it.Type == "card" ? "a payment card" : "a bank account", Sure = true };
            if (it.Type == "wallet") return new CatMatch { Category = Brands.Crypto, Why = "a crypto wallet", Sure = true };
            if (it.Type != "login") return null;
            var host = it.Host; string m, c;
            if (host != null)
            {
                var h = host.StartsWith("www.") ? host.Substring(4) : host; var reg = Domain.Registrable(h) ?? h;
                // a site with several services ("LinkedIn Learning" on linkedin.com): a name in the title for one of them on that same site
                string ns, nshown; var nc = CategoryList.ForName(it.Title, out ns, out nshown);
                if (nc != null && ns != null && string.Equals(Domain.Registrable(ns) ?? ns, reg, StringComparison.OrdinalIgnoreCase)) return new CatMatch { Category = nc, Why = "the name says " + Title1(nshown) + " on " + reg, Sure = true };
                c = CategoryList.ForHost(h, out m); if (c != null) return new CatMatch { Category = c, Why = m + " is a " + Lower(c) + " site", Sure = true };
                var b = Brands.ForHost(h); if (b != null && b.Category != null) return new CatMatch { Category = b.Category, Why = reg + " is " + b.Name, Sure = true };
                c = CategoryList.ForEnding(h, out m); if (c != null) return new CatMatch { Category = c, Why = "a " + m + " address", Sure = true };
            }
            // a name in the title (also for a site Hallow Keys doesn't know)
            string site, shown;
            c = CategoryList.ForName(it.Title, out site, out shown); if (c != null) return new CatMatch { Category = c, Why = "the name says " + Title1(shown), Sure = true };
            var bn = Brands.ForName(it.Title);
            if (bn != null) { var bc = (bn.Site != null ? CategoryList.ForHost(bn.Site) : null) ?? bn.Category; if (bc != null) return new CatMatch { Category = bc, Why = "the name says " + bn.Name, Sure = true }; }
            if (host == null)
            {
                string fs, fn; bool whole;
                if (SiteList.Find(it.Title, out fs, out fn, out whole)) { var fc = CategoryList.ForHost(fs); if (fc != null) return new CatMatch { Category = fc, Why = "the name says " + fn, Sure = whole }; }
            }
            // words in the title and the site's name
            var words = Brands.Words(it.Title).ToList();
            if (host != null)
            {
                var reg = Domain.Registrable(host) ?? host; var labels = host.Split('.');
                var first = reg.Split('.')[0];
                if (first.Contains("bank") || first.Contains("creditunion")) return new CatMatch { Category = Brands.Money, Why = reg + " sounds like a bank", Sure = false };
                int keep = labels.Length - (reg.Split('.').Length - 1);   // the labels before the public suffix ("learn.example.co.uk" -> learn, example)
                foreach (var l in labels.Take(Math.Max(1, keep))) words.AddRange(Brands.Words(l));
            }
            for (int i = 0; i < words.Count; i++)
            {
                var w = words[i];
                if (w == "credit") { if (i + 1 < words.Count && (words[i + 1] == "union" || words[i + 1] == "card")) return new CatMatch { Category = Brands.Money, Why = "\"credit " + words[i + 1] + "\"", Sure = false }; continue; }
                if (w == "card" && !(i > 0 && (words[i - 1] == "credit" || words[i - 1] == "debit"))) continue;
                c = CategoryList.ForWord(w); if (c != null) return new CatMatch { Category = c, Why = "\"" + w + "\"", Sure = false };
            }
            return null;
        }
        static string Lower(string c) { return c.Length > 1 && char.IsUpper(c[1]) ? c : char.ToLowerInvariant(c[0]) + c.Substring(1); }
        static string Title1(string s) { return string.IsNullOrEmpty(s) ? s : string.Join(" ", s.Split(' ').Select(w => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w.Substring(1))); }

        // ---- your folders: a name, its words ("💼 Work stuff" -> "work stuff")
        static string Norm(string folder) { return string.Join(" ", Brands.Words(folder ?? "")); }
        // a folder you already have for a kind (synonyms, then a related kind's), or null
        public static string ExistingFolderFor(string category, IEnumerable<string> folders)
        {
            if (category == null) return null;
            var fs = folders.ToList();
            foreach (var cat in new[] { category }.Concat(Related(category)))
            {
                string[] syn; if (!Synonyms.TryGetValue(cat, out syn)) continue;
                foreach (var s in syn.Select(Norm)) { var f = fs.FirstOrDefault(x => Norm(x) == s); if (f != null) return f; }
                var own = fs.FirstOrDefault(x => Norm(x) == Norm(cat)); if (own != null) return own;
            }
            return null;
        }
        static IEnumerable<string> Related(string c)
        {
            if (c == Brands.Crypto) yield return Brands.Money;
            if (c == Brands.Dev) yield return Brands.Work;
            if (c == Brands.Food) yield return Brands.Shopping;
            if (c == Brands.Gov) yield return Brands.Money;
        }
        // which kind a folder name is for ("School" -> Learning), or null
        public static string CategoryOfFolder(string folder)
        {
            var n = Norm(folder); if (n.Length == 0) return null;
            foreach (var c in Brands.Categories) { string[] syn; if (Norm(c) == n || (Synonyms.TryGetValue(c, out syn) && syn.Any(s => Norm(s) == n))) return c; }
            return null;
        }

        // ---- what you did yourself: the folder most of a site's (or a kind's) logins are in
        public class Learned
        {
            public Dictionary<string, string> ByDomain = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, string> ByCategory = new Dictionary<string, string>();
        }
        public static Learned Learn(IEnumerable<Item> items)
        {
            var l = new Learned();
            var filed = items.Where(i => i.Deleted == null && !string.IsNullOrEmpty(i.Folder)).ToList();
            foreach (var g in filed.Where(i => i.Type == "login" && i.Host != null).GroupBy(i => Domain.Registrable(i.Host) ?? i.Host, StringComparer.OrdinalIgnoreCase))
            {
                var top = g.GroupBy(i => i.Folder).OrderByDescending(x => x.Count()).ThenBy(x => x.Key, StringComparer.Ordinal).First();
                if (top.Count() * 10 >= g.Count() * 6) l.ByDomain[g.Key] = top.Key;   // 60% or more of that site's filed logins
            }
            foreach (var g in filed.Select(i => new { i, c = Classify(i) }).Where(x => x.c != null).GroupBy(x => x.c.Category))
            {
                var top = g.GroupBy(x => x.i.Folder).OrderByDescending(x => x.Count()).ThenBy(x => x.Key, StringComparer.Ordinal).First();
                if (top.Count() >= 2 && top.Count() * 2 > g.Count()) l.ByCategory[g.Key] = top.Key;   // at least 2, and most of that kind
            }
            return l;
        }

        // ---- the folder for one item without a folder: what you did with that site, then the kind (your folder for it, or a new one)
        public class Target { public string Folder, Category, Why; public bool Sure, Learned; }
        public static Target TargetFor(Item it, Learned learned, IEnumerable<string> folders)
        {
            if (it == null || it.Deleted != null) return null;
            var m = Classify(it);
            var host = it.Type == "login" ? it.Host : null; string f;
            if (host != null && learned != null)
            {
                var reg = Domain.Registrable(host) ?? host;
                if (learned.ByDomain.TryGetValue(reg, out f)) return new Target { Folder = f, Category = m != null ? m.Category : CategoryOfFolder(f), Why = "like your other " + reg + " logins", Sure = true, Learned = true };
            }
            if (m == null) return null;
            if (learned != null && learned.ByCategory.TryGetValue(m.Category, out f))
                return new Target { Folder = f, Category = m.Category, Why = m.Why + " - your other " + Lower(m.Category) + " logins are in " + f, Sure = m.Sure, Learned = true };
            return new Target { Folder = ExistingFolderFor(m.Category, folders) ?? m.Category, Category = m.Category, Why = m.Why, Sure = m.Sure };
        }
        public static Target SuggestFolder(VaultData all, Item it) { return TargetFor(it, Learn(all.Items), all.Folders); }

        // ---- folder proposals: one per folder; a new folder needs 2 items, or 1 that is a sure match. Unfiled items with none: Rest.
        static List<Proposal> FolderProposals(VaultData all, List<Item> list)
        {
            var learned = Learn(all.Items); var o = new List<Proposal>();
            var targets = list.Where(i => string.IsNullOrEmpty(i.Folder)).Select(i => new { i, t = TargetFor(i, learned, all.Folders) }).Where(x => x.t != null).ToList();
            foreach (var g in targets.GroupBy(x => x.t.Folder))
            {
                bool isNew = !all.Folders.Contains(g.Key);
                if (isNew && g.Count() < 2 && !g.Any(x => x.t.Sure)) continue;
                var p = new Proposal { Kind = "folder", Key = "f|" + g.Key, Folder = g.Key, NewFolder = isNew };
                p.Category = CategoryOfFolder(g.Key) ?? g.Where(x => x.t.Category != null).GroupBy(x => x.t.Category).OrderByDescending(x => x.Count()).Select(x => x.Key).FirstOrDefault();
                foreach (var x in g.OrderBy(x => x.i.Title, StringComparer.CurrentCultureIgnoreCase)) { p.Items.Add(x.i); p.Why[x.i.Id] = x.t.Why; if (x.t.Sure) p.Sure.Add(x.i.Id); }
                o.Add(p);
            }
            return o;
        }
        // unfiled items no proposal takes (what "Leave the rest" lists)
        public static List<Item> Rest(IEnumerable<Item> shown, IEnumerable<Proposal> ps)
        {
            var taken = new HashSet<string>(ps.Where(p => p.Kind == "folder").SelectMany(p => p.Items).Select(i => i.Id));
            return shown.Where(i => i.Deleted == null && string.IsNullOrEmpty(i.Folder) && !taken.Contains(i.Id)).OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        // how many unfiled items would get a folder, of how many
        public static int[] Coverage(VaultData all, IEnumerable<Item> shown)
        {
            var list = shown.Where(i => i.Deleted == null).ToList();
            var ps = FolderProposals(all, list);
            return new[] { ps.Sum(p => p.Items.Count), list.Count(i => string.IsNullOrEmpty(i.Folder)) };
        }
        static int CategoryOrder(string c) { var i = Array.IndexOf(Brands.Categories, c ?? ""); return i < 0 ? 99 : i; }

        // the folders Organize for me makes get the kind's colour and icon (unless the folder has one already); Undo takes it off again
        static void StyleNewFolder(VaultData d, Proposal p, DateTime now, Batch b)
        {
            var cat = p.Category ?? CategoryOfFolder(p.Folder); if (cat == null || FolderStyles.Get(d, p.Folder) != null) return;
            var s = FolderStyles.DefaultFor(cat); if (s == null) return;
            FolderStyles.Set(d, p.Folder, s[1], s[0], now.ToUniversalTime().Ticks, null); b.AddedStyles.Add(p.Folder);
        }
    }

    // ---- folder colours and icons: kept inside the encrypted vault (VaultData.FolderStyles), synced folder by folder
    [DataContract] public class FolderStyle : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Name = "";                                   // the folder
        [DataMember(EmitDefaultValue = false)] public string Color, Icon;      // "#3A7FE6", "code" (Font Awesome Free); both empty = taken off
        [DataMember] public long T;                                             // when it was set (UTC ticks): the latest wins on every PC
        [DataMember(EmitDefaultValue = false)] public string Dev;
        public FolderStyle Clone() { return new FolderStyle { Name = Name, Color = Color, Icon = Icon, T = T, Dev = Dev, ExtensionData = ExtensionData }; }
        public bool IsSet { get { return !string.IsNullOrEmpty(Color) || !string.IsNullOrEmpty(Icon); } }
    }

    public static class FolderStyles
    {
        // colours that read on the light and the dark theme (an icon in the colour on Panel / Bg), and a white glyph on them
        public static readonly string[][] Palette = {
            new[] { "Blue", "#3A7FE6" }, new[] { "Teal", "#179C96" }, new[] { "Green", "#2FA35A" }, new[] { "Amber", "#C99A16" }, new[] { "Orange", "#E5762B" },
            new[] { "Red", "#E0474C" }, new[] { "Pink", "#D94C9A" }, new[] { "Purple", "#9558E0" }, new[] { "Indigo", "#5B63E8" }, new[] { "Brown", "#A0704A" }, new[] { "Slate", "#7A8694" } };
        public static readonly string[] IconChoices = {
            "folder", "briefcase", "graduation-cap", "code", "cloud", "laptop", "shield-halved", "lock", "key", "users", "heart-pulse", "dumbbell",
            "utensils", "house", "car", "plane", "film", "music", "gamepad", "envelope", "landmark", "user-shield", "wallet", "coins",
            "cart-shopping", "gift", "bolt", "child", "baby", "book", "flask", "camera", "paw", "star", "globe", "tag" };
        // the kind -> (icon, colour) for the folders Organize for me makes
        static readonly Dictionary<string, string[]> Defaults = new Dictionary<string, string[]> {
            { Brands.Gaming, new[] { "gamepad", "#E0474C" } }, { Brands.Social, new[] { "users", "#D94C9A" } }, { Brands.Email, new[] { "envelope", "#3A7FE6" } },
            { Brands.Shopping, new[] { "cart-shopping", "#E5762B" } }, { Brands.Money, new[] { "wallet", "#2FA35A" } }, { Brands.Crypto, new[] { "coins", "#C99A16" } },
            { Brands.Streaming, new[] { "film", "#9558E0" } }, { Brands.Dev, new[] { "code", "#3A7FE6" } }, { Brands.Work, new[] { "briefcase", "#179C96" } },
            { Brands.Learning, new[] { "graduation-cap", "#9558E0" } }, { Brands.Security, new[] { "shield-halved", "#5B63E8" } }, { Brands.Travel, new[] { "plane", "#179C96" } },
            { Brands.Cars, new[] { "car", "#7A8694" } }, { Brands.Food, new[] { "utensils", "#E5762B" } }, { Brands.Health, new[] { "heart-pulse", "#E0474C" } },
            { Brands.Gov, new[] { "landmark", "#7A8694" } }, { Brands.Home, new[] { "bolt", "#C99A16" } }, { Brands.Rent, new[] { "house", "#A0704A" } },
            { Brands.Kids, new[] { "child", "#D94C9A" } } };
        public static string[] DefaultFor(string category) { string[] s; return category != null && Defaults.TryGetValue(category, out s) ? s : null; }
        // a new folder's starting look from its name ("School" -> graduation-cap, purple), or null
        public static string[] GuessFor(string folder) { return DefaultFor(Tidy.CategoryOfFolder(folder)); }
        public static bool ValidColor(string c) { return string.IsNullOrEmpty(c) || Palette.Any(p => string.Equals(p[1], c, StringComparison.OrdinalIgnoreCase)) || System.Text.RegularExpressions.Regex.IsMatch(c, "^#[0-9A-Fa-f]{6}$"); }

        public static FolderStyle Get(VaultData d, string folder)
        {
            if (d == null || d.FolderStyles == null || string.IsNullOrEmpty(folder)) return null;
            var s = d.FolderStyles.FirstOrDefault(x => x.Name == folder); return s != null && s.IsSet ? s : null;
        }
        // sets (or with both empty, takes off) a folder's look; false when nothing changed
        public static bool Set(VaultData d, string folder, string color, string icon, long ticksUtc, string dev)
        {
            if (d == null || string.IsNullOrEmpty(folder)) return false;
            color = string.IsNullOrEmpty(color) ? null : color.ToUpperInvariant(); icon = string.IsNullOrEmpty(icon) ? null : icon;
            if (!ValidColor(color)) return false;
            if (d.FolderStyles == null) d.FolderStyles = new List<FolderStyle>();
            var s = d.FolderStyles.FirstOrDefault(x => x.Name == folder);
            if (s == null) { if (color == null && icon == null) return false; d.FolderStyles.Add(new FolderStyle { Name = folder, Color = color, Icon = icon, T = ticksUtc, Dev = dev }); return true; }
            if (s.Color == color && s.Icon == icon) return false;
            s.Color = color; s.Icon = icon; s.T = Math.Max(ticksUtc, s.T + 1); s.Dev = dev;
            return true;
        }
        // a folder renamed: its look goes with it (the old name's is taken off, so another PC doesn't keep it)
        public static void Rename(VaultData d, string from, string to, long ticksUtc, string dev)
        {
            var s = Get(d, from); if (s == null || from == to) return;
            Set(d, to, s.Color, s.Icon, ticksUtc, dev); Set(d, from, null, null, ticksUtc, dev);
        }
        // sync: folder by folder, the latest change wins (the same on every PC: time, then the values)
        public static void Merge(VaultData local, VaultData remote)
        {
            if (remote.FolderStyles == null) return;
            if (local.FolderStyles == null) local.FolderStyles = new List<FolderStyle>();
            foreach (var r in remote.FolderStyles.Where(x => !string.IsNullOrEmpty(x.Name)))
            {
                var l = local.FolderStyles.FirstOrDefault(x => x.Name == r.Name);
                if (l == null) local.FolderStyles.Add(r.Clone());
                else if (r.T > l.T || (r.T == l.T && string.CompareOrdinal((r.Color ?? "") + "|" + (r.Icon ?? ""), (l.Color ?? "") + "|" + (l.Icon ?? "")) > 0)) { l.Color = r.Color; l.Icon = r.Icon; l.T = r.T; l.Dev = r.Dev; }
            }
            local.FolderStyles = local.FolderStyles.OrderBy(x => x.Name, StringComparer.Ordinal).ToList();
        }
        public static string Digest(VaultData d)
        {
            if (d.FolderStyles == null || d.FolderStyles.Count == 0) return "";
            return "|fs" + string.Join(",", d.FolderStyles.OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => x.Name + ":" + x.T));
        }
    }
}
