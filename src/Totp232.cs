// Hallow Keys 2.32 - 2FA codes filled by themselves, and logins for devices on your own network (a NAS, a router, a home server).
//  - Local devices: a login saved for a private / LAN address (192.168.x.x, 10.x.x.x, 172.16-31.x.x, 169.254.x.x, fc00::/7, fe80::/10,
//    a single-label name like "nas", names ending .local / .lan / .home.arpa, a UGREEN "ugnas" name or a UGREEN link name *.ug.link)
//    matches only the exact host and port it was saved for - never a "sibling" (alice.ug.link is not bob.ug.link; nas.local is not
//    other.nas.local) and never another port of the same box. A saved address without "http(s)://" on a private address fits the
//    device's http or https address (on that port, or the scheme's own port when none was typed).
//  - 2FA codes ("totp"): never on a public http page (filled or automatic); on a private address's http page only when the login was
//    saved for exactly that address and port. Automatic (the code on the next page after a password fill - "sameSiteAs" or "auto"):
//    the same site (the registrable domain; a local device: the same host and port), never https -> http, never another site's login,
//    "Fill 2FA codes automatically" on (off = { suggest: true }: the browser offers a one-click "Fill 2FA code" instead), and on a local
//    device's plain http address only after you allowed it once for that login in Keys' own window ("allow-local" -> "Allow on this
//    local device"; { needAllow: true } until then). A code with under 5 seconds left: the browser waits for the next one ("left").
//  - "allow-local" { id, url }: Keys asks you in its own window (never the page): "Fill 2FA codes on this local device?". Kept in
//    settings (this PC only) as "<login id>|<scheme>://<host>:<port>"; Settings > Autofill and autosave lists them with Remove.
//  - "Open and fill": the login's website opened from Keys; the first sign-in page of that site (the exact address for a local device)
//    within 2 minutes asks "open-fill" and gets the login's id once - then it's a normal fill (and the 2FA code after it).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Controls;

namespace HallowKeys
{
    public static class Lan232
    {
        // a device on your own network (or a UGREEN link name): matched by its exact host and port only
        public static bool IsLanHost(string host)
        {
            host = Domain.Ascii(host); if (string.IsNullOrEmpty(host)) return false;
            if (IsPrivateHost(host)) return true;
            if (host == "ug.link" || host.EndsWith(".ug.link", StringComparison.Ordinal)) return true;   // UGREEN link: public, but one name per device
            return host.StartsWith("ugnas", StringComparison.Ordinal);   // a UGREEN NAS's own name ("ugnas-4800.example")
        }
        // a private address: http may be allowed there (once per login); never for public names
        public static bool IsPrivateHost(string host)
        {
            host = Domain.Ascii(host); if (string.IsNullOrEmpty(host)) return false;
            var h = host.Trim('[', ']'); IPAddress ip;
            if (IPAddress.TryParse(h, out ip)) return PrivateIp(ip);
            if (h == "localhost" || h.EndsWith(".localhost", StringComparison.Ordinal)) return false;   // this PC, not a device
            if (!h.Contains('.')) return true;   // "nas", "ugnas-4800"
            foreach (var sfx in PrivateSuffixes) if (h.EndsWith(sfx, StringComparison.Ordinal)) return true;
            return false;
        }
        static readonly string[] PrivateSuffixes = { ".local", ".lan", ".home.arpa", ".internal", ".localdomain", ".fritz.box" };
        public static bool PrivateIp(IPAddress a)
        {
            if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
            var b = a.GetAddressBytes();
            if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
            if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
                return (b[0] & 0xFE) == 0xFC || (b[0] == 0xFE && (b[1] & 0xC0) == 0x80);
            return false;
        }
        public static bool IsLanUrl(string url) { var p = Domain.Parse(url); return p != null && IsLanHost(p.Host); }
        static bool Schemeless(string saved) { return saved != null && !saved.Trim().Contains("://"); }
        // a local device's login on a page: the exact host, the exact port (a schemeless saved address on a private host fits http or https)
        public static bool ExactMatch(string saved, string page)
        {
            var s = Domain.Parse(saved); var p = Domain.Parse(page);
            if (s == null || p == null) return false;
            var sh = Domain.Ascii(s.Host); var ph = Domain.Ascii(p.Host);
            if (sh == null || sh != ph) return false;
            if (!Schemeless(saved))
            {
                if (s.Scheme == "https" && p.Scheme != "https") return false;   // never a https login on a http page
                return s.Port == p.Port;   // the effective ports (443 / 80 when none was typed)
            }
            if (p.Scheme != "https" && !IsPrivateHost(ph)) return false;   // a UGREEN link name is public: https only
            return Domain.HasExplicitPort(saved) ? s.Port == p.Port : p.IsDefaultPort;
        }
        // "http://192.168.1.20:9999" (always with the port) - the key of "Allow on this local device"
        public static string OriginOf(string url)
        {
            var p = Domain.Parse(url); if (p == null) return null; var h = Domain.Ascii(p.Host); if (h == null) return null;
            return p.Scheme + "://" + (h.Contains(':') && !h.StartsWith("[") ? "[" + h + "]" : h) + ":" + p.Port;
        }
        // the 2FA page after a password fill: the same site (a local device: the same host and port), never https -> http
        public static bool SameSite(string before, string now)
        {
            var a = Domain.Parse(before); var b = Domain.Parse(now);
            if (a == null || b == null) return false;
            if (a.Scheme == "https" && b.Scheme != "https") return false;
            var ah = Domain.Ascii(a.Host); var bh = Domain.Ascii(b.Host);
            if (ah == null || bh == null) return false;
            if (IsLanHost(ah) || IsLanHost(bh)) return ah == bh && a.Port == b.Port;
            IPAddress ip; if (IPAddress.TryParse(ah.Trim('[', ']'), out ip) || IPAddress.TryParse(bh.Trim('[', ']'), out ip)) return ah == bh;
            var ar = Domain.Registrable(ah); return ar != null && ar.Contains('.') && ar == Domain.Registrable(bh);
        }
        // may a 2FA code of this login go into this page at all? https; a private address's http page only for its exact saved address
        public static string TotpPageWhyNot(Item it, string url)
        {
            var p = Domain.Parse(url); if (p == null) return "Not a web page";
            if (p.Scheme == "https") return null;
            if (!IsPrivateHost(p.Host)) return "2FA codes are only filled on secure (https) pages - this page is plain http";
            if (it == null || !it.Urls.Any(u => ExactMatch(u, url))) return "2FA codes are only filled on a local device's http address when the login was saved for exactly that address and port";
            return null;
        }
        // a 2FA box in a frame: the frame and the top page both https and on the same registrable domain - never for a local device
        public static bool FrameOk(string frameUrl, string topUrl)
        {
            var f = Domain.Parse(frameUrl); var t = Domain.Parse(topUrl);
            if (f == null || t == null || f.Scheme != "https" || t.Scheme != "https") return false;
            var fh = Domain.Ascii(f.Host); var th = Domain.Ascii(t.Host);
            if (fh == null || th == null) return false;
            if (fh == th && f.Port == t.Port) return true;
            if (IsLanHost(fh) || IsLanHost(th)) return false;
            IPAddress ip; if (IPAddress.TryParse(fh.Trim('[', ']'), out ip) || IPAddress.TryParse(th.Trim('[', ']'), out ip)) return false;
            var r = Domain.Registrable(fh); return r != null && r.Contains('.') && r == Domain.Registrable(th);
        }
    }

    public partial class NativeServer
    {
        // "allow-local": Keys' own question (the window sets it; null = can't ask); true = allowed
        public Func<Item, string, bool> AskAllowLocal;
        public Action SavePrefs = () => { };
        readonly HashSet<string> localDeclined = new HashSet<string>();   // "Not now" in this session: not asked again until Keys restarts
        public static string LocalKey(string id, string origin) { return id + "|" + origin; }
        bool LocalAllowed(string id, string origin) { var s = Prefs(); return s != null && s.LocalTotpAllowed != null && s.LocalTotpAllowed.Contains(LocalKey(id, origin)); }

        static Dictionary<string, object> No232(string msg) { return new Dictionary<string, object> { { "ok", false }, { "msg", msg } }; }
        // "totp" (v1.3 / v1.5 / v2.30 rules + 2.32's): one login's current code for this page
        Dictionary<string, object> Totp232(Dictionary<string, object> m, Item it, string url, bool cross)
        {
            var spec = Totp.Parse(it.Totp);
            if (spec == null) return No232("That login has no 2FA code");
            var pageWhy = Lan232.TotpPageWhyNot(it, url); if (pageWhy != null) return No232(pageWhy);
            var prev = S(m, "sameSiteAs"); bool auto = prev.Length > 0 || B(m, "auto");
            var top = S(m, "frameOf");   // a 2FA box in a frame of the same site (the extension says which page it's in)
            if (top.Length > 0 && !Lan232.FrameOk(url, top)) return No232("Not the same site");
            if (prev.Length > 0 && !Lan232.SameSite(prev, url)) return No232("Not the same site");
            if (auto)
            {
                if (cross) return No232("Not the same site");   // another site's login is never filled by itself
                var s = Prefs();
                if (s != null && !s.AutoTotp) return new Dictionary<string, object> { { "ok", false }, { "suggest", true }, { "msg", "Fill 2FA codes automatically is off in Hallow Keys - pick the code instead" } };
                if (Domain.Parse(url).Scheme != "https")
                {
                    var origin = Lan232.OriginOf(url);
                    if (!LocalAllowed(it.Id, origin))
                        return new Dictionary<string, object> { { "ok", false }, { "needAllow", true }, { "origin", origin }, { "title", it.Title }, { "msg", "Allow 2FA codes on this local device (" + origin + ") in Hallow Keys first" } };
                }
            }
            var now = Totp.Now(); Used(it.Id);
            return new Dictionary<string, object> { { "ok", true }, { "totp", Totp.Code(spec, now) }, { "left", spec.Period - now % spec.Period } };
        }
        // "allow-local" { id, url }: a login with a 2FA key, saved for exactly this local device's http address - Keys asks you once
        Dictionary<string, object> AllowLocal232(Dictionary<string, object> m, Vault v, List<Item> shown, string via)
        {
            if (v == null) return Locked230();
            var url = S(m, "url"); var p = Domain.Parse(url);
            if (p == null) return No232("Not a web page");
            var it = shown.FirstOrDefault(i => i.Id == S(m, "id") && i.Type == "login");
            if (it == null || Totp.Parse(it.Totp) == null) return No232("That login has no 2FA code");
            if (p.Scheme == "https") return new Dictionary<string, object> { { "ok", true }, { "allowed", true } };   // nothing to allow
            if (!Lan232.IsPrivateHost(p.Host)) return No232("2FA codes are never filled on a public http page");
            if (!it.Urls.Any(u => Lan232.ExactMatch(u, url))) return No232("That login isn't saved for this address and port");
            var origin = Lan232.OriginOf(url); var key = LocalKey(it.Id, origin);
            if (LocalAllowed(it.Id, origin)) return new Dictionary<string, object> { { "ok", true }, { "allowed", true } };
            if (localDeclined.Contains(key)) return new Dictionary<string, object> { { "ok", true }, { "allowed", false }, { "msg", "Not allowed - you said Not now in Hallow Keys" } };
            if (AskAllowLocal == null) return No232("Hallow Keys can't ask right now");
            var yes = AskAllowLocal(it, origin);
            var s = Prefs();
            if (!yes) { localDeclined.Add(key); return new Dictionary<string, object> { { "ok", true }, { "allowed", false }, { "msg", "Not allowed - you said Not now in Hallow Keys" } }; }
            if (s != null) { if (s.LocalTotpAllowed == null) s.LocalTotpAllowed = new List<string>(); if (!s.LocalTotpAllowed.Contains(key)) s.LocalTotpAllowed.Add(key); SavePrefs(); }
            Activity("browser", Who(via) + " may now fill the 2FA code of " + it.Title + " on " + origin);
            return new Dictionary<string, object> { { "ok", true }, { "allowed", true } };
        }

        // ---- "Open and fill" (the app's button): one login, one site, 2 minutes, once
        public static Func<DateTime> OpenFillNow = () => DateTime.UtcNow;
        string openFillId, openFillUrl; DateTime openFillUntil;
        public void OpenFillSet(Item it, string url) { openFillId = it == null ? null : it.Id; openFillUrl = url; openFillUntil = OpenFillNow().AddMinutes(2); }
        Dictionary<string, object> OpenFill232(Dictionary<string, object> m, Vault v, List<Item> shown)
        {
            if (v == null || openFillId == null || OpenFillNow() > openFillUntil) return new Dictionary<string, object> { { "ok", true }, { "id", null } };
            var url = S(m, "url"); var it = shown.FirstOrDefault(i => i.Id == openFillId && i.Type == "login");
            if (it == null || Domain.Parse(url) == null || !it.Urls.Any(u => Domain.Matches(u, url))) return new Dictionary<string, object> { { "ok", true }, { "id", null } };
            if (!Lan232.SameSite(openFillUrl, url) && !Lan232.SameSite(url, openFillUrl)) return new Dictionary<string, object> { { "ok", true }, { "id", null } };
            openFillId = null;   // once
            return new Dictionary<string, object> { { "ok", true }, { "id", it.Id } };
        }
    }

    public partial class MainWindow
    {
        void Wire232()
        {
            native.SavePrefs = () => S.Save();
            native.RowIcon = RowIcon232;   // Icons232.cs
            native.MaskedReady = () => vault != null && S.FillLogins;
            native.AskAllowLocal = (it, origin) =>
            {
                if (KeysSettings.TestDir != null)
                {
                    var t = Environment.GetEnvironmentVariable("HALLOW_KEYS_TEST_ALLOWLOCAL");   // developer tests: the answer, nothing shown
                    if (t != null) { TestLog("allow-local: asked for " + origin + " - " + t); return t == "yes"; }
                }
                if (!TestNoShow) ShowFromTray();
                return Dlg.Confirm(this, "Fill 2FA codes on this local device?",
                    "\"" + it.Title + "\" is saved for " + origin + " - a device on your own network with a plain http address (not encrypted). " +
                    "Hallow Keys can fill this login's 2FA code there by itself, on the page after its password. Only allow this for a device you own, on your home network. You can take it back in Settings > Autofill and autosave.",
                    "Allow on this local device", "Not now");
            };
        }
        // --snap (v2.32, made-up data): the Autofill page with the 2FA switch and two allowed local devices; a NAS login's details (Open and
        // fill, its local address); a login with a masked address
        public void Snap232(MainWindow unused)
        {
            foreach (var width in new[] { 1240, 980 })
            {
                var sfx = width < 1000 ? "-narrow" : "";
                var w = new MainWindow(false, true); w.vault = new Vault { Data = FakeData() }; w.S.SyncOn = false; w.snapWidth = width;
                w.S.SafetySnoozeUntil = DateTime.Now.AddDays(7).ToString("o"); w.S.OrganizeCardUntil = DateTime.Now.AddDays(7).ToString("o");
                var nas = new Item { Type = "login", Title = "ZQ NAS", Username = "admin", Password = "made-up-Nas-232", Totp = "JBSWY3DPEHPK3PXP" }; nas.Urls.Add("http://192.168.1.20:5999");
                var shop = new Item { Type = "login", Title = "ZQ Shop", Username = "zq.shop.7f3a@masked.example", Password = "made-up-Shop-232" }; shop.Urls.Add("https://shop.zq.example");
                Masked232.PutOn(shop, "zq.shop.7f3a@masked.example", true);
                w.vault.Data.Items.Insert(0, shop); w.vault.Data.Items.Insert(0, nas);
                w.S.AutoTotp = true; w.S.LocalTotpAllowed = new List<string> { nas.Id + "|http://192.168.1.20:5999", "nope|http://router.lan:80" };
                w.view = "autofill"; w.ShowMain(); Snap.Save(w, System.IO.Path.Combine(snapDir, "v232-autofill-2fa" + sfx + ".png"), width, 1300);
                w.Select230(nas); Snap.Save(w, System.IO.Path.Combine(snapDir, "v232-nas-open-fill" + sfx + ".png"), width, 900);
                w.Select230(shop); Snap.Save(w, System.IO.Path.Combine(snapDir, "v232-masked" + sfx + ".png"), width, 900);
                w.Close();
            }
        }
        // the Autofill page's 2FA part: the switch and the local devices you allowed
        void AutoTotpCard(StackPanel a)
        {
            a.Children.Add(Switch("Fill 2FA codes automatically - on the page after a password fill (off: Hallow Keys offers the code with one click instead)", S.AutoTotp, v => { S.AutoTotp = v; S.Save(); }));
            if (S.LocalTotpAllowed == null || S.LocalTotpAllowed.Count == 0) return;
            a.Children.Add(new TextBlock { Text = "Local devices allowed (plain http, 2FA codes filled by themselves):", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 4) });
            foreach (var k in S.LocalTotpAllowed.ToList())
            {
                var key = k; var bar = k.IndexOf('|'); var id = bar > 0 ? k.Substring(0, bar) : k; var origin = bar > 0 ? k.Substring(bar + 1) : "";
                var it = vault == null ? null : vault.Data.Items.FirstOrDefault(i => i.Id == id);
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var rm = new Button { Content = "Remove", Style = St("Ghost"), ToolTip = "The 2FA code isn't filled there by itself any more (Hallow Keys asks again next time)" };
                rm.Click += (s, e) => { S.LocalTotpAllowed.Remove(key); S.Save(); ShowMain(); };
                DockPanel.SetDock(rm, Dock.Right); row.Children.Add(rm);
                row.Children.Add(new TextBlock { Text = (it != null ? it.Title : "A deleted login") + "  -  " + origin, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                a.Children.Add(row);
            }
        }
        // a website row's "Open and fill": opens the site; the extension / Hallow Browser fills this login on its first sign-in page
        void OpenAndFill(Item it, Uri u)
        {
            if (native != null) native.OpenFillSet(it, u.AbsoluteUri);
            if (KeysSettings.TestDir != null && Environment.GetEnvironmentVariable("HALLOW_KEYS_TEST_NOSHOW") == "1") { TestLog("open and fill: " + u.Host); return; }   // tests never open a browser
            try { System.Diagnostics.Process.Start(u.AbsoluteUri); MarkUsed(it); Toast("Opening " + u.Host + " - Hallow Keys fills it there (with the browser extension or Hallow Browser)."); } catch { }
        }
    }
}
