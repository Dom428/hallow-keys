// Hallow Keys 2.30 - more for Hallow Browser's autofill list (asked for after comparing it with NordPass's). Browser protocol 230:
//  - "status" says { proto: 230, caps: [...] } (also while locked), so Hallow Browser can tell 2.30 from older versions.
//  - "search" { q, url }: up to 30 logins whose title, username or website has every word of q - id, title, username, the main website,
//    has-2FA, forPage (would "match" offer it on this page) and the folder's colour / icon when the item's folder has one. Never a password,
//    2FA key or note. Only while unlocked; the Logins switch off = nothing; vaults this PC hides (Travel Mode) are never searched. At most
//    20 searches in 5 seconds (more = "busy"). Activity says "Hallow Browser searched your logins" (at most once a minute) - never the query.
//  - "fill" / "totp" with crossSite:true: a login saved for ANOTHER site, after you said yes in Hallow Browser's own question ("This login is
//    saved for X. Fill it on Y?"). Only on a secure (https) page, only into the page itself (top:true - never a frame), never Instant login.
//    Without the flag nothing changes: "That login isn't for this site". Activity names both sites. The page's site is NOT added to the login;
//    Hallow Browser offers "Also use this login on <host>" afterwards: "add-website" with action "also" adds it then (https, top page only).
//  - "open" with an id: Keys opens at that login (unlocked: selected in the list; locked: once you unlock, within 2 minutes). Unknown id = just opens.
//  - "not-here" { url, id, on }: "Not on this site" - "match" stops offering that login on that site (the registrable domain: mail.zq.example and
//    zq.example are one site). Only that one login and that one site - "Not a website" (add-website "never") still means everywhere. Undone in
//    the item's details ("Offer again") or with on:false. Kept in the vault (VaultData.NotHere: login id, site, on / off, when, which PC), merged
//    entry by entry on sync (the latest wins), like 2.24's "Not a website" list and 2.28's folder colours: older versions (2.24 - 2.29) keep the
//    list as data they don't know when they save their own copy, and a 2.30 PC puts it back if an older one left it out. The phone reads the vault
//    but never writes it (its outbox carries items only), so Hallow Keys for Android 1.12 is untouched - its own autofill doesn't know the marks.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace HallowKeys
{
    [DataContract] public class NotHereMark : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Id = "";        // the login's id
        [DataMember] public string Site = "";      // the registrable domain ("zq.example")
        [DataMember] public bool On;               // true = not offered there; false = offered again
        [DataMember] public long T;                // UTC ticks of the change (the latest wins)
        [DataMember(EmitDefaultValue = false)] public string Dev;
        [OnDeserialized] void Fix(StreamingContext c) { if (Id == null) Id = ""; if (Site == null) Site = ""; }
        public NotHereMark Clone() { return new NotHereMark { Id = Id, Site = Site, On = On, T = T, Dev = Dev, ExtensionData = ExtensionData }; }
    }

    public static class NotHere230
    {
        public const int MaxMarks = 5000;
        // the site a page or a saved address is on: its registrable domain (null for anything that isn't a web address)
        public static string SiteOf(string url) { var p = Domain.Parse(url); if (p == null) return null; var h = Domain.Ascii(p.Host); return h == null ? null : Domain.Registrable(h); }
        public static NotHereMark Mark(VaultData d, string id, string site) { return d == null || d.NotHere == null ? null : d.NotHere.FirstOrDefault(m => m.Id == id && m.Site == site); }
        public static bool IsOn(VaultData d, string id, string site) { if (site == null) return false; var m = Mark(d, id, site); return m != null && m.On; }
        public static List<string> SitesOff(VaultData d, string id) { return d == null || d.NotHere == null ? new List<string>() : d.NotHere.Where(m => m.Id == id && m.On).Select(m => m.Site).OrderBy(s => s, StringComparer.Ordinal).ToList(); }
        // a change from this PC: applied only if it's newer than what the vault holds. True if the vault changed.
        public static bool Set(VaultData d, string id, string site, bool on, long ticksUtc, string dev)
        {
            if (d == null || string.IsNullOrEmpty(id) || string.IsNullOrEmpty(site)) return false;
            var m = Mark(d, id, site);
            if (m == null && !on) return false;   // nothing to take back
            if (d.NotHere == null) d.NotHere = new List<NotHereMark>();
            if (m == null) { if (d.NotHere.Count >= MaxMarks) Prune(d); d.NotHere.Add(new NotHereMark { Id = id, Site = site, On = true, T = ticksUtc, Dev = dev }); return true; }
            if (m.On == on) return false;
            m.On = on; m.T = Math.Max(ticksUtc, m.T + 1); m.Dev = dev; return true;
        }
        internal static void Prune(VaultData d)
        {
            var ids = new HashSet<string>(d.Items.Concat(d.Trash).Select(i => i.Id));
            d.NotHere = d.NotHere.Where(m => ids.Contains(m.Id)).OrderByDescending(m => m.T).Take(MaxMarks - 1).ToList();
        }
        // sync: entry by entry (login + site), the latest wins; the same moment: "not here" wins (as "Not a website" does)
        public static void Merge(VaultData local, VaultData remote)
        {
            if (remote.NotHere == null) return;
            if (local.NotHere == null) local.NotHere = new List<NotHereMark>();
            foreach (var r in remote.NotHere.Where(x => !string.IsNullOrEmpty(x.Id) && !string.IsNullOrEmpty(x.Site)))
            {
                var l = Mark(local, r.Id, r.Site);
                if (l == null) local.NotHere.Add(r.Clone());
                else if (r.T > l.T || (r.T == l.T && r.On && !l.On)) { l.On = r.On; l.T = r.T; l.Dev = r.Dev; }
            }
            local.NotHere = local.NotHere.OrderBy(m => m.Id, StringComparer.Ordinal).ThenBy(m => m.Site, StringComparer.Ordinal).ToList();
        }
        // in the sync digest only when present (vaults without marks digest exactly as before)
        public static string Digest(VaultData d)
        {
            if (d.NotHere == null || d.NotHere.Count == 0) return "";
            return "|nh" + string.Join(",", d.NotHere.OrderBy(m => m.Id, StringComparer.Ordinal).ThenBy(m => m.Site, StringComparer.Ordinal).Select(m => m.Id + "@" + m.Site + ":" + (m.On ? 1 : 0) + ":" + m.T));
        }
    }

    public partial class NativeServer
    {
        public const int Proto = 232;   // v2.32: 232 (icons, masked addresses, automatic 2FA rules, local devices, Open and fill - Icons232.cs, Totp232.cs, Masked232.cs)
        public static readonly string[] Caps = { "search", "crossSite", "openItem", "notHere", "alsoSite", "icons", "masked", "autoTotp", "lan", "openFill" };
        public const int SearchMax = 30, SearchBurst = 20, SearchWindowMs = 5000, QueryMax = 100;
        public Action<string> ShowItem;                       // "open" with an id (the window selects it); null = just showApp
        public Action<string, string> Activity = (k, t) => { };   // the Activity list (Settings > Developer tools)
        public Func<string> DevId = () => null;               // this PC's device id (for the vault's marks)
        public static Func<DateTime> SearchNow = () => DateTime.UtcNow;   // tests
        readonly Queue<DateTime> searches = new Queue<DateTime>(); DateTime searchLogged = DateTime.MinValue; int searchesSinceLog;

        static Dictionary<string, object> No230(string msg) { return new Dictionary<string, object> { { "ok", false }, { "msg", msg } }; }
        static Dictionary<string, object> Locked230() { return new Dictionary<string, object> { { "ok", false }, { "running", true }, { "locked", true }, { "msg", "Hallow Keys is locked" } }; }
        string Who(string via) { return via ?? "The browser extension"; }

        // the item's folder look, for the browser's letter tile (only when the folder has one)
        static void FolderLook(Dictionary<string, object> o, VaultData d, Item i)
        {
            var s = i.Folder.Length > 0 ? FolderStyles.Get(d, i.Folder) : null; if (s == null) return;
            if (!string.IsNullOrEmpty(s.Color) && FolderStyles.ValidColor(s.Color)) o["folderColor"] = s.Color;
            if (!string.IsNullOrEmpty(s.Icon)) o["folderIcon"] = s.Icon;
        }
        // a login's row for the browser: never a password, 2FA key or note
        Dictionary<string, object> Row230(VaultData d, Item i, bool codesOn)
        {
            var o = new Dictionary<string, object> { { "id", i.Id }, { "title", i.Title }, { "username", i.Username }, { "site", i.Host ?? "" }, { "totp", codesOn && Totp.Parse(i.Totp) != null } };
            FolderLook(o, d, i); Icon232(o, i); return o;   // v2.32: + origin, icon
        }

        // ---- "search"
        public static int Score230(Item i, string[] words)
        {
            var title = (i.Title ?? "").ToLowerInvariant(); var user = (i.Username ?? "").ToLowerInvariant();
            var hosts = i.Urls.Select(Domain.HostOf).Where(h => h != null).ToList();
            int score = 0;
            foreach (var w in words)
            {
                int best = -1;
                if (title.StartsWith(w)) best = 300;
                else if (title.Split(' ', '-', '.', '_', '(', ')', '@', '/').Any(x => x.StartsWith(w))) best = 220;
                else if (hosts.Any(h => h.StartsWith(w) || h.Split('.').Any(x => x.StartsWith(w)))) best = 180;
                else if (title.Contains(w)) best = 120;
                else if (hosts.Any(h => h.Contains(w))) best = 100;
                else if (user.Contains(w)) best = 60;
                if (best < 0) return -1;
                score += best;
            }
            return score;
        }
        bool SearchRateOk()
        {
            var now = SearchNow();
            lock (searches)
            {
                while (searches.Count > 0 && (now - searches.Peek()).TotalMilliseconds > SearchWindowMs) searches.Dequeue();
                if (searches.Count >= SearchBurst) return false;
                searches.Enqueue(now); return true;
            }
        }
        Dictionary<string, object> Search230(Dictionary<string, object> m, Vault v, List<Item> shown, string via)
        {
            if (v == null) return Locked230();
            var off = Autofill.Off(Prefs(), "login");
            if (off != null) return new Dictionary<string, object> { { "ok", true }, { "off", true }, { "msg", off }, { "items", new List<object>() } };
            var url = S(m, "url");
            if (Domain.Parse(url) == null) return No230("Not a web page");
            if (!SearchRateOk()) return new Dictionary<string, object> { { "ok", false }, { "busy", true }, { "msg", "Too many searches at once - wait a moment" } };
            var q = S(m, "q").Trim(); if (q.Length > QueryMax) q = q.Substring(0, QueryMax);
            var words = q.ToLowerInvariant().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Distinct().Take(8).ToArray();
            var items = new List<object>(); int total = 0;
            if (words.Length > 0)
            {
                var site = NotHere230.SiteOf(url); bool codesOn = Autofill.Off(Prefs(), "totp") == null;
                var found = shown.Where(i => i.Type == "login" && i.Deleted == null).Select(i => new { i, s = Score230(i, words) }).Where(x => x.s >= 0).ToList();
                total = found.Count;
                foreach (var x in found.OrderByDescending(x => x.s).ThenByDescending(x => x.i.Favorite).ThenBy(x => x.i.Title, StringComparer.CurrentCultureIgnoreCase).Take(SearchMax))
                {
                    var o = Row230(v.Data, x.i, codesOn);
                    o["forPage"] = x.i.Urls.Any(u => Domain.Matches(u, url)) && !NotHere230.IsOn(v.Data, x.i.Id, site);
                    items.Add(o);
                }
                // the Activity list: that the browser searched - never what for; once a minute at most
                searchesSinceLog++;
                var now = SearchNow();
                if ((now - searchLogged).TotalSeconds >= 60) { Activity("browser", Who(via) + " searched your logins" + (searchesSinceLog > 1 ? " (" + searchesSinceLog + " searches)" : "")); searchLogged = now; searchesSinceLog = 0; }
                Log("search: " + items.Count + " of " + total);
            }
            return new Dictionary<string, object> { { "ok", true }, { "items", items }, { "more", total > items.Count } };
        }

        // ---- a login saved for another site (fill / totp with crossSite:true): null = may go ahead; else why not
        public static string CrossSiteWhy(Dictionary<string, object> m, string url)
        {
            var p = Domain.Parse(url);
            if (p == null || p.Scheme != "https") return "A login saved for another site is only filled on secure (https) pages";
            if (!B(m, "top")) return "A login saved for another site is only filled into the page itself - not a frame inside it";
            return null;
        }
        void CrossSiteLog(string what, Item it, string url, string via)
        {
            var saved = it.Host ?? "no website"; var page = Domain.HostOf(url) ?? "?";
            Activity("browser", Who(via) + " " + what + " \"" + it.Title + "\" (saved for " + saved + ") on " + page + " - you confirmed it there");
            Log("cross-site: " + what + " saved-for " + saved + " on " + page);
        }

        // ---- "not-here" { url, id, on }
        Dictionary<string, object> NotHereAsk230(Dictionary<string, object> m, Vault v, List<Item> shown, string via)
        {
            if (v == null) return Locked230();
            var off = Autofill.Off(Prefs(), "login"); if (off != null) { var r = No230(off); r["off"] = true; return r; }
            var url = S(m, "url"); var site = NotHere230.SiteOf(url);
            if (site == null) return No230("Not a web page");
            var it = shown.FirstOrDefault(i => i.Id == S(m, "id") && i.Type == "login" && i.Deleted == null);
            if (it == null) return No230("That login isn't in Hallow Keys");
            object o; var on = !(m.TryGetValue("on", out o) && o is bool && !(bool)o);
            var changed = NotHere230.Set(v.Data, it.Id, site, on, DateTime.UtcNow.Ticks, DevId());
            if (changed)
            {
                saved(on ? "\"" + it.Title + "\" won't be offered on " + site + " any more (Offer again in its details)." : "\"" + it.Title + "\" is offered on " + site + " again.");
                Activity("browser", Who(via) + ": \"" + it.Title + "\" " + (on ? "not offered on " : "offered again on ") + site);
            }
            Log("not-here: " + (on ? "on" : "off") + (changed ? "" : " (unchanged)"));
            return new Dictionary<string, object> { { "ok", true }, { "state", on ? "off" : "on" }, { "site", site }, { "id", it.Id } };
        }
        // add-website action "also": the page's site added to a login that already has another one (after a cross-site fill, when you ask)
        Dictionary<string, object> AlsoSite230(Item it, System.Uri p, string url, string via)
        {
            var host = Domain.Ascii(p.Host); var site = host == null ? null : Domain.Registrable(host);
            if (site == null) return No230("Not a web page");
            if (it.Urls.Any(u => Domain.Matches(u, url))) return new Dictionary<string, object> { { "ok", true }, { "state", "has" }, { "id", it.Id }, { "site", site } };
            var addr = "https://" + host + (p.IsDefaultPort ? "" : ":" + p.Port);
            it.Urls.RemoveAll(u => u.Trim().Length == 0); it.Urls.Add(addr); it.Updated = DateTime.Now;
            saved("Added " + site + " to \"" + it.Title + "\".");
            Activity("browser", Who(via) + " added " + site + " to \"" + it.Title + "\" - you asked there");
            Log("learn: also added a website to a login");
            return new Dictionary<string, object> { { "ok", true }, { "state", "added" }, { "id", it.Id }, { "title", it.Title }, { "site", site }, { "url", addr } };
        }
    }

    public partial class MainWindow
    {
        string openPending230; DateTime openPendingUntil230;
        void Wire230()
        {
            native.ShowItem = id => OpenItem230(id);
            native.Activity = (k, t) => AddActivity(k, t);
            native.DevId = () => Device.Id;
            Wire232();   // v2.32: masked addresses, "Allow on this local device" (Totp232.cs)
        }
        // "open" with an id: unlocked - the login selected in the list; locked - remembered for 2 minutes and selected after you unlock
        void OpenItem230(string id)
        {
            var it = vault == null ? null : vault.Data.Items.FirstOrDefault(i => i.Id == id && IsShown(i) && i.Deleted == null);
            if (vault == null && !string.IsNullOrEmpty(id)) { openPending230 = id; openPendingUntil230 = DateTime.Now.AddMinutes(2); }
            if (it != null) Select230(it);
            if (TestNoShow) TestLog("native: open asked" + (it != null ? " - item selected" : vault == null ? " - locked, item remembered" : " - unknown item"));
            else ShowFromTray();
        }
        void Select230(Item it) { view = "all"; tab = "all"; curVault = null; lastSearch = ""; editing = null; selected = it; ShowMain(); }
        void AfterUnlock230()
        {
            var id = openPending230; openPending230 = null;
            if (id == null || DateTime.Now > openPendingUntil230 || vault == null) return;
            var it = vault.Data.Items.FirstOrDefault(i => i.Id == id && IsShown(i) && i.Deleted == null);
            if (it != null) { Select230(it); TestLog("native: remembered item selected after unlock"); }
        }
        // --snap (HALLOW_KEYS_TEST_SNAPONLY=230): a made-up login's details with two "Not on this site" marks, wide and narrow
        public void Snap230(MainWindow unused)
        {
            foreach (var width in new[] { 1240, 980 })
            {
                var w = new MainWindow(false, true); w.vault = new Vault { Data = FakeData() }; w.S.SyncOn = false; w.snapWidth = width;
                w.S.SafetySnoozeUntil = DateTime.Now.AddDays(7).ToString("o"); w.S.OrganizeCardUntil = DateTime.Now.AddDays(7).ToString("o");
                var it = w.vault.Data.Items.First(x => x.Type == "login" && x.Urls.Count > 0);
                NotHere230.Set(w.vault.Data, it.Id, "example.org", true, 1, "snap"); NotHere230.Set(w.vault.Data, it.Id, "shop.example", true, 2, "snap");
                NotHere231.Apply(w.vault.Data, it.Id, "androidapp://com.example.cafe", true, 3, "snap");   // v2.31: a mark made on the phone for an app
                w.Select230(it); Snap.Save(w, System.IO.Path.Combine(snapDir, "v230-not-here" + (width < 1000 ? "-narrow" : "") + ".png"), width, 900);
                w.Close();
            }
        }
        // in a login's details: the sites it isn't offered on (Hallow Browser's "Not on this site"), each with Offer again
        void NotHereRows230(StackPanel sp, Item it)
        {
            var sites = NotHere230.SitesOff(vault.Data, it.Id); if (sites.Count == 0) return;
            sp.Children.Add(new TextBlock { Text = "Not offered on", Foreground = Muted, FontSize = 11.5, Margin = new Thickness(0, 10, 0, 3), ToolTip = "You chose \"Not on this site\" (or \"Not on this app\") in Hallow Browser or on your phone - it's still offered everywhere else" });   // v2.31: the phone's marks too
            foreach (var s in sites)
            {
                var site = s; var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
                var again = new Button { Content = "Offer again", Style = St("Ghost"), Padding = new Thickness(8, 2, 8, 2), FontSize = 11.5, ToolTip = "Offer this login on " + NotHere231.Label(site) + " again" };
                again.Click += (a, e) => { if (NotHere230.Set(vault.Data, it.Id, site, false, DateTime.UtcNow.Ticks, Device.Id)) SaveVault("\"" + it.Title + "\" is offered on " + NotHere231.Label(site) + " again."); ShowDetail(); };
                DockPanel.SetDock(again, Dock.Right); row.Children.Add(again);
                row.Children.Add(new TextBlock { Text = NotHere231.IsApp(site) ? "App: " + site.Substring(NotHere231.AppScheme.Length) : site, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                sp.Children.Add(row);
            }
        }
    }
}
