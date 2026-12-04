// Hallow Keys 2.31 - "Not on this site / app" from the phone, both ways (with Hallow Keys for Android 1.13+). PhoneLevel 5.
// 2.30 keeps Hallow Browser's "Not on this site" marks in the vault (VaultData.NotHere: login id, site, on / off, T = UTC ticks, Dev); Android
// 1.13 reads them, and keeps marks made on the phone in its own settings in the same shape (it never writes the vault, and 2.30 refuses any
// change from a phone it doesn't know - "Unknown change"). 2.31 takes them through the outbox like every other phone change:
//   inside      {"op":"nothere","id":<the login's id>,"base":<what the phone saw>,"name":<phone>,"type":"login",
//                "item":{"site":<registrable domain | androidapp://<package>>,"on":true|false,"t":<UTC ticks of the mark>,"dev":<the phone's id>}}
//   "t" and "dev" are optional ("t" missing = the record's time; "dev", when there, must be the record's own phone). Nothing else is taken -
//   no other field, never a secret. The site must be what 2.30's SiteOf makes of it (lower case, the registrable domain) or an app address
//   androidapp://<package>; the item must be a login this vault has (the trash included).
// Applied with the merge rule of the list (NotHere230.Merge - the phone's NotHere.merge is the same): the latest T wins, the same moment "not
// here" wins - so the vault ends up exactly as the phone already shows it, and a later "Offer again" on a PC beats an older phone mark. An
// "off" for a pair the vault has no mark for is kept as an off mark (a mark synced in later from an older change can't win over it).
// Logged in the phone log ("from <phone>: ...") like other phone changes; anything else is refused with a reason and set aside.
// The PCs' line in the vault (Pcs[].Phone) says 5, so phones know they may send it; 2.30 and older refuse it ("Unknown change") and keep
// the vault's list untouched, and older phones never send it.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HallowKeys
{
    public static class NotHere231
    {
        public const string Op = "nothere", AppScheme = "androidapp://";
        public const int MaxSite = 253, MaxPackage = 255;
        static readonly string[] Keys = { "site", "on", "t", "dev" };
        static readonly Regex Package = new Regex(@"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+$", RegexOptions.CultureInvariant);
        static readonly Regex Host = new Regex(@"^[a-z0-9.-]+$", RegexOptions.CultureInvariant);
        static readonly long Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;

        public static bool IsApp(string site) { return site != null && site.StartsWith(AppScheme, StringComparison.Ordinal); }
        // a site a phone may send: the registrable domain exactly as SiteOf makes it, or androidapp://<package>
        public static bool SiteShape(string site)
        {
            if (string.IsNullOrEmpty(site)) return false;
            if (IsApp(site)) { var p = site.Substring(AppScheme.Length); return p.Length <= MaxPackage && Package.IsMatch(p); }
            if (site.Length > MaxSite || !Host.IsMatch(site) || site.StartsWith(".") || site.EndsWith(".") || site.Contains("..")) return false;
            return NotHere230.SiteOf("https://" + site) == site;
        }
        // "zq.example" / "the app com.example.cafe" (for the log and the item's details)
        public static string Label(string site) { return IsApp(site) ? "the app " + site.Substring(AppScheme.Length) : site; }

        static bool Num(object o, out long v)
        {
            v = 0;
            if (o is int) { v = (int)o; return true; }
            if (o is long) { v = (long)o; return true; }
            if (o is decimal) { var d = (decimal)o; if (d == Math.Floor(d) && d >= long.MinValue && d <= long.MaxValue) { v = (long)d; return true; } }
            return false;
        }
        // the mark's time: "t", else the record's time
        public static long TicksOf(PhoneChanges.Record r)
        {
            object o; long t;
            return r.Item != null && r.Item.TryGetValue("t", out o) && Num(o, out t) ? t : r.When.Ticks;
        }
        // null = fine
        public static string Check(PhoneChanges.Record r, VaultData d, Item cur)
        {
            const string only = "A \"not on this site\" change carries only site, on, t and dev.";
            var it = r.Item;
            if (it == null || it.Count == 0) return only;
            foreach (var k in it.Keys) if (!Keys.Contains(k)) return only;
            object o;
            if (!it.TryGetValue("on", out o) || !(o is bool)) return "\"on\" isn't true / false.";
            if (!it.TryGetValue("site", out o) || !(o is string)) return "The change names no site.";
            var site = (string)o;
            if (!SiteShape(site)) return "\"" + (site.Length > 80 ? site.Substring(0, 80) + "..." : site) + "\" isn't a site (a web address's registrable domain) or an app (androidapp://<package>).";
            if (it.TryGetValue("dev", out o) && !(o is string && (string)o == r.Dev)) return "The change names another device.";
            if (it.ContainsKey("t"))
            {
                long t; if (!Num(it["t"], out t)) return "\"t\" isn't a time.";
                var m = NotHere230.Mark(d, r.Id, site);
                long latest = Math.Max(r.When.AddDays(1).Ticks, m != null ? m.T + 1 : 0);
                if (t <= Epoch || t > latest) return "The change's time is wrong (" + (t > latest ? "in the future" : "too early") + ").";
            }
            if (cur == null) return "That item isn't on your PCs (any more).";
            if (cur.Type != "login") return "Only a login can be left out on a site or an app.";
            return null;
        }
        // the list's merge rule for one entry; true if the vault changed
        public static bool Apply(VaultData d, string id, string site, bool on, long t, string dev)
        {
            if (d == null || string.IsNullOrEmpty(id) || string.IsNullOrEmpty(site)) return false;
            var m = NotHere230.Mark(d, id, site);
            if (m == null)
            {
                if (d.NotHere == null) d.NotHere = new List<NotHereMark>();
                if (d.NotHere.Count >= NotHere230.MaxMarks) NotHere230.Prune(d);
                d.NotHere.Add(new NotHereMark { Id = id, Site = site, On = on, T = t, Dev = dev });
                d.NotHere = d.NotHere.OrderBy(x => x.Id, StringComparer.Ordinal).ThenBy(x => x.Site, StringComparer.Ordinal).ToList();
                return true;
            }
            if (t > m.T || (t == m.T && on && !m.On)) { bool same = m.On == on && m.T == t && m.Dev == dev; m.On = on; m.T = t; m.Dev = dev; return !same; }
            return false;   // the vault holds a newer change for this login and site
        }
        // a checked phone change: applied (or already older than the vault's); the log line, or null when nothing changed
        public static string ApplyPhone(VaultData d, PhoneChanges.Record r, Item cur)
        {
            var site = (string)r.Item["site"]; var on = (bool)r.Item["on"];
            if (!Apply(d, r.Id, site, on, TicksOf(r), r.Dev)) return null;
            return "from " + r.Name + ": \"" + cur.Title + "\" " + (on ? "isn't offered on " + Label(site) + " any more" : "is offered on " + Label(site) + " again");
        }
    }
}
