// Hallow Keys 2.22 - "Scan QR code on this page": a site's 2FA setup QR code goes straight into the login, like 1Password's "Scan QR code".
//  - The browser extension (its popup) and Hallow Browser (its key menu) send what they can see of the tab - a picture of the visible
//    tab as the browser draws it (captureVisibleTab / CapturePreview), where the top page's QR-looking pictures are, and the pixels of
//    the page's own canvases / same-origin images - with the tab's real address. Hallow Keys reads the QR codes itself (QrRead222.cs,
//    on the pipe's thread, not the window's), keeps the otpauth:// link in memory for 5 minutes under a one-time token, and answers
//    with the logins it could go into: titles and usernames only - never the secret.
//  - Only https pages; only logins for the same site (registrable domain) by the PC's own Domain rules; only while unlocked; only
//    when 2FA codes and logins are allowed in Autofill and autosave. The picture and the link are never logged or written anywhere.
//  - "totp-scan-save" puts the key into the login you picked (or a new login for the site) through the normal vault save - a login
//    that already had a different 2FA key keeps the old one as a field ("Old 2FA key"), so nothing is lost - and answers with the
//    current code so you can type it into the site's "enter the code" box (or Fill it).
//  - Time-based (TOTP) codes only, as everywhere in Hallow Keys: counter-based (hotp), Steam Guard and Google Authenticator export
//    (otpauth-migration) codes are explained, not saved.
//  - In the app itself: "Scan QR from screen" and "Use a copied QR picture" under a login's 2FA box in the editor.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace HallowKeys
{
    public static class QrScan
    {
        public const int MaxImages = 6, MaxCrops = 12, PendingMinutes = 5;
        public class Found { public string Uri; public Totp.Spec Spec; public string Why; public int Codes; }

        // which of the texts read is a time-based 2FA setup link (the first good one), or why none is
        public static Found Classify(IEnumerable<string> texts)
        {
            var f = new Found(); int rank = 0;
            foreach (var raw in texts ?? new string[0])
            {
                var t = (raw ?? "").Trim(); if (t.Length == 0) continue;
                f.Codes++;
                string why = null; int r = 1;
                if (t.StartsWith("otpauth://totp/", StringComparison.OrdinalIgnoreCase) || t.StartsWith("otpauth://totp?", StringComparison.OrdinalIgnoreCase))
                {
                    if (t.IndexOf("encoder=steam", StringComparison.OrdinalIgnoreCase) >= 0) { why = "This is a Steam Guard QR code - Hallow Keys doesn't make Steam Guard codes, so add it in the Steam app."; r = 4; }
                    else
                    {
                        var spec = Totp.Parse(t);
                        if (spec != null) { if (f.Uri == null) { f.Uri = t; f.Spec = spec; } continue; }
                        why = "Found a 2FA QR code, but its settings aren't ones Hallow Keys can use."; r = 3;
                    }
                }
                else if (t.StartsWith("otpauth://hotp", StringComparison.OrdinalIgnoreCase)) { why = "This QR code is for counter-based (HOTP) codes - Hallow Keys keeps time-based 2FA codes only."; r = 5; }
                else if (t.StartsWith("otpauth-migration://", StringComparison.OrdinalIgnoreCase)) { why = "This is a Google Authenticator export (several accounts at once) - Hallow Keys can't read those. Add each account from its own site's 2FA setup page."; r = 6; }
                else if (t.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase)) { why = "Found a 2FA QR code of a kind Hallow Keys doesn't support."; r = 3; }
                else why = "Found a QR code, but it isn't a 2FA setup code.";
                if (r > rank) { rank = r; f.Why = why; }
            }
            if (f.Uri != null) f.Why = null;
            else if (f.Why == null) f.Why = "No QR code found on this page. Scroll so the whole QR code shows, then try again.";
            return f;
        }

        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };
        // the QR texts in a "totp-scan" request: the page's own pictures, then the screenshot's crops around QR-looking pictures, then the whole screenshot
        public static List<string> TextsFrom(Dictionary<string, object> m)
        {
            var texts = new List<string>();
            Func<bool> done = () => Classify(texts).Uri != null;
            object o;
            if (m.TryGetValue("images", out o) && o is System.Collections.IEnumerable && !(o is string))
                foreach (var im in ((System.Collections.IEnumerable)o).Cast<object>().Take(MaxImages))
                {
                    var g = QrRead.FromDataUrl(im as string); if (g == null) continue;
                    foreach (var t in QrRead.Read(g)) if (!texts.Contains(t)) texts.Add(t);
                    if (done()) return texts;
                }
            var shot = m.TryGetValue("shot", out o) ? QrRead.FromDataUrl(o as string) : null;
            if (shot == null) return texts;
            double vw = 0; if (m.TryGetValue("vw", out o) && o != null) double.TryParse(o.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out vw);
            double scale = vw >= 50 ? shot.W / vw : 1;
            if (m.TryGetValue("crops", out o) && o is System.Collections.IEnumerable && !(o is string))
                foreach (var c in ((System.Collections.IEnumerable)o).Cast<object>().Take(MaxCrops))
                {
                    var r = Rect(c); if (r == null) continue;
                    double x = r[0] * scale, y = r[1] * scale, w = r[2] * scale, h = r[3] * scale; double pad = Math.Max(12, Math.Max(w, h) * 0.15);
                    var g = shot.Crop((int)(x - pad), (int)(y - pad), (int)(w + 2 * pad), (int)(h + 2 * pad)); if (g == null) continue;
                    foreach (var t in QrRead.Read(g)) if (!texts.Contains(t)) texts.Add(t);
                    if (done()) return texts;
                }
            foreach (var t in QrRead.Read(shot)) if (!texts.Contains(t)) texts.Add(t);
            return texts;
        }
        static double[] Rect(object c)
        {
            var list = c as System.Collections.IEnumerable; if (list == null || c is string) return null;
            var n = new List<double>();
            foreach (var x in list) { double d; if (x == null || !double.TryParse(x.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) return null; n.Add(d); }
            if (n.Count != 4 || n[2] < 8 || n[3] < 8 || n[2] > 10000 || n[3] > 10000) return null;
            return n.ToArray();
        }
        // on the pipe's thread: read the pictures, and hand the window a small request without them
        public static string Prepare(string body, out List<string> texts)
        {
            texts = new List<string>();
            try
            {
                var m = js.Deserialize<Dictionary<string, object>>(body); if (m == null) return body;
                object u; var pu = Domain.Parse(m.TryGetValue("url", out u) ? u as string : null);
                if (pu != null && pu.Scheme == "https") texts = TextsFrom(m);   // an http page is refused anyway - its picture isn't even read
                m.Remove("shot"); m.Remove("images"); m.Remove("crops");
                return js.Serialize(m);
            }
            catch { return body; }
        }

        // ---- which logins a scanned key may go into: logins for this page by Domain.Matches, on the same registrable domain
        public static bool SameSite(Item i, string pageUrl)
        {
            if (i == null || i.Type != "login") return false;
            var p = Domain.Parse(pageUrl); if (p == null || p.Scheme != "https") return false;
            var reg = Domain.Registrable(p.Host); if (string.IsNullOrEmpty(reg)) return false;
            return i.Urls.Any(u => { var x = Domain.Parse(u); return x != null && Domain.Matches(u, pageUrl) && string.Equals(Domain.Registrable(x.Host), reg, StringComparison.OrdinalIgnoreCase); });
        }
        // the login whose username is the code's account first, then the ones saved for this exact host, then by title
        public static List<Item> Candidates(IEnumerable<Item> shown, string pageUrl, Totp.Spec spec)
        {
            var host = Domain.HostOf(pageUrl); var acct = spec == null ? "" : (spec.Account ?? "").Trim();
            return shown.Where(i => SameSite(i, pageUrl))
                .OrderByDescending(i => acct.Length > 0 && string.Equals(i.Username.Trim(), acct, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(i => i.Urls.Any(u => Domain.HostOf(u) == host))
                .ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).Take(20).ToList();
        }
        public static bool SameKey(Item i, Totp.Spec spec)
        {
            var have = Totp.Parse(i.Totp);
            return have != null && spec != null && have.Secret.SequenceEqual(spec.Secret) && have.Digits == spec.Digits && have.Period == spec.Period && have.Algorithm == spec.Algorithm;
        }
        // why a scan can't go ahead, before the vault is looked at (null = go ahead)
        public static string Refuse(string pageUrl, KeysSettings prefs)
        {
            var p = Domain.Parse(pageUrl);
            if (p == null) return "Not a web page";
            if (p.Scheme != "https") return "2FA QR codes are only read on secure (https) pages";
            var off = Autofill.Off(prefs, "totp") ?? Autofill.Off(prefs, "login");
            return off;
        }
        public static string Title(Totp.Spec spec, string pageUrl)
        {
            var iss = spec == null ? "" : (spec.Issuer ?? "").Trim();
            if (iss.Length > 0 && iss.Length <= 60) return iss;
            return Domain.Registrable(Domain.HostOf(pageUrl)) ?? Domain.HostOf(pageUrl) ?? "New login";
        }

        // ---- what's waiting for "Add 2FA": in memory only, one use, 5 minutes
        public class Pending { public string Token, Uri, Site, Url; public Totp.Spec Spec; public DateTime Until; }
        static readonly Dictionary<string, Pending> pending = new Dictionary<string, Pending>();
        public static Func<DateTime> Now = () => DateTime.Now;
        public static Pending Keep(string uri, Totp.Spec spec, string pageUrl)
        {
            lock (pending)
            {
                foreach (var k in pending.Where(x => x.Value.Until < Now()).Select(x => x.Key).ToList()) pending.Remove(k);
                while (pending.Count >= 8) pending.Remove(pending.OrderBy(x => x.Value.Until).First().Key);
                var p = new Pending { Token = BitConverter.ToString(Rng.Bytes(16)).Replace("-", "").ToLowerInvariant(), Uri = uri, Spec = spec, Url = pageUrl, Site = Domain.Registrable(Domain.HostOf(pageUrl)), Until = Now().AddMinutes(PendingMinutes) };
                pending[p.Token] = p; return p;
            }
        }
        public static Pending Take(string token, bool remove)
        {
            lock (pending)
            {
                Pending p; if (string.IsNullOrEmpty(token) || !pending.TryGetValue(token, out p)) return null;
                if (p.Until < Now()) { pending.Remove(token); return null; }
                if (remove) pending.Remove(token);
                return p;
            }
        }
        public static int Waiting { get { lock (pending) return pending.Count(x => x.Value.Until >= Now()); } }
        public static void Forget(string token) { lock (pending) pending.Remove(token ?? ""); }
    }

    public partial class NativeServer
    {
        Dictionary<string, object> No(string msg) { return new Dictionary<string, object> { { "ok", false }, { "msg", msg } }; }
        // "totp-scan" (texts = what the pictures held, read on the pipe thread), "totp-scan-save", "totp-scan-cancel"
        Dictionary<string, object> Scan222(string type, Dictionary<string, object> m, Vault v, List<Item> shown, List<string> texts, string via)
        {
            var url = S(m, "url");
            if (type == "totp-scan-cancel") { QrScan.Forget(S(m, "token")); return new Dictionary<string, object> { { "ok", true } }; }
            var why = QrScan.Refuse(url, Prefs());
            if (why != null) { var r = No(why); if (Autofill.Off(Prefs(), "totp") != null || Autofill.Off(Prefs(), "login") != null) r["off"] = true; return r; }
            if (v == null) return new Dictionary<string, object> { { "ok", false }, { "running", true }, { "locked", true }, { "msg", "Hallow Keys is locked - unlock it, then scan again" } };
            if (type == "totp-scan")
            {
                if (texts == null) texts = QrScan.TextsFrom(m);
                var f = QrScan.Classify(texts); texts.Clear();
                if (f.Uri == null) return new Dictionary<string, object> { { "ok", false }, { "noCode", true }, { "msg", f.Why } };
                var p = QrScan.Keep(f.Uri, f.Spec, url);
                var items = QrScan.Candidates(shown, url, f.Spec).Select(i => (object)new Dictionary<string, object> {
                    { "id", i.Id }, { "title", i.Title }, { "username", i.Username }, { "hasTotp", Totp.Parse(i.Totp) != null }, { "same", QrScan.SameKey(i, f.Spec) } }).ToList();
                return new Dictionary<string, object> { { "ok", true }, { "token", p.Token }, { "issuer", f.Spec.Issuer ?? "" }, { "account", f.Spec.Account ?? "" }, { "site", p.Site ?? "" },
                    { "host", Domain.HostOf(url) ?? "" }, { "digits", f.Spec.Digits }, { "period", f.Spec.Period }, { "items", items }, { "newTitle", QrScan.Title(f.Spec, url) } };
            }
            // totp-scan-save
            var pend = QrScan.Take(S(m, "token"), false);
            if (pend == null) return No("That scan has expired - scan the QR code again");
            var pu = Domain.Parse(url);
            if (pu == null || pu.Scheme != "https" || !string.Equals(Domain.Registrable(pu.Host), pend.Site, StringComparison.OrdinalIgnoreCase)) return No("The page changed to another site - nothing was saved");
            Item it; string state;
            if (B(m, "create"))
            {
                var title = S(m, "title").Trim(); if (title.Length == 0 || title.Length > 200) title = QrScan.Title(pend.Spec, url);
                it = new Item { Type = "login", Title = title, Username = (pend.Spec.Account ?? "").Trim(), Totp = pend.Uri, Urls = { pu.Scheme + "://" + pu.Authority } };
                Vaults.Put(it, NewVaultId()); v.Data.Items.Add(it); state = "created";
            }
            else
            {
                it = shown.FirstOrDefault(i => i.Id == S(m, "id"));
                if (it == null || !QrScan.SameSite(it, url)) return No("That login isn't for this site");
                if (QrScan.SameKey(it, pend.Spec)) state = "same";
                else if (Totp.Parse(it.Totp) != null)
                {
                    if (!B(m, "replace")) return new Dictionary<string, object> { { "ok", false }, { "needReplace", true }, { "msg", "\"" + it.Title + "\" already has a different 2FA key" } };
                    it.Fields.Add(new CustomField { Label = "Old 2FA key (replaced " + DateTime.Now.ToString("d MMM yyyy") + ")", Kind = "totp", Value = it.Totp });   // kept, never lost
                    it.Totp = pend.Uri; state = "replaced";
                }
                else { it.Totp = pend.Uri; state = "added"; }
            }
            QrScan.Forget(pend.Token);
            if (state != "same") { it.Updated = DateTime.Now; saved((state == "created" ? "Saved a new login with 2FA for " : "Added 2FA to ") + it.Title + "."); }
            Used(it.Id);
            var now = Totp.Now(); var spec = Totp.Parse(it.Totp);
            return new Dictionary<string, object> { { "ok", true }, { "state", state }, { "id", it.Id }, { "title", it.Title }, { "username", it.Username },
                { "totp", Autofill.Off(Prefs(), "totp") == null ? Totp.Code(spec, now) : "" }, { "left", spec.Period - now % spec.Period }, { "period", spec.Period } };
        }
    }

    public partial class MainWindow
    {
        // tests: a picture file instead of the real screen / clipboard (only with a test folder)
        static string TestPicture(string var) { return KeysSettings.TestDir != null ? Environment.GetEnvironmentVariable(var) : null; }
        public static string LastScanNote;   // tests: what the last editor scan said (never the key)

        // the editor's 2FA box: "Scan QR from screen" and "Use a copied QR picture"
        TextBox scanBox222;   // --snap: the 2FA box of the editor on screen
        void ScanQrRow(StackPanel sp, TextBox box)
        {
            scanBox222 = box;
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            Func<string, string, Button> btn = (icon, text) =>
            {
                var b = new Button { Style = St("Ghost"), Padding = new Thickness(8, 4, 10, 4), Margin = new Thickness(0, 0, 6, 0) };
                var c = new StackPanel { Orientation = Orientation.Horizontal };
                var ic = Icons.Make(icon, 12, Muted); ic.Margin = new Thickness(0, 0, 6, 0); c.Children.Add(ic); c.Children.Add(new TextBlock { Text = text, FontSize = 12 });
                b.Content = c; row.Children.Add(b); return b;
            };
            var scr = btn("expand", "Scan QR from screen"); scr.ToolTip = "Reads the 2FA QR code showing anywhere on your screens (Hallow Keys steps aside for a moment)";
            var clip = btn("clipboard", "Use a copied QR picture"); clip.ToolTip = "Reads a QR code from a picture you copied (for example with Win+Shift+S)";
            scr.Click += (s, e) => { var g = GrabScreen(); ScanInto(box, g); };
            clip.Click += (s, e) => { ScanInto(box, ClipboardPicture()); };
            sp.Children.Add(row);
        }
        void ScanInto(TextBox box, GrayImage g)
        {
            if (g == null) { Note222("There's no picture to read - copy the QR code first (Win+Shift+S), or show it on the screen.", true); return; }
            var f = QrScan.Classify(QrRead.Read(g));
            if (f.Uri == null) { Note222(f.Why, true); return; }
            box.Text = f.Uri;
            var who = string.Join(" - ", new[] { f.Spec.Issuer, f.Spec.Account }.Where(x => !string.IsNullOrEmpty(x)));
            Note222("Found the 2FA QR code" + (who.Length > 0 ? " for " + who : "") + ". Save to keep it, then type the code into the site.", false);
        }
        void Note222(string text, bool bad) { LastScanNote = text; Toast(text, bad); }
        GrayImage GrabScreen()
        {
            var test = TestPicture("HALLOW_KEYS_TEST_SCREEN"); if (KeysSettings.TestDir != null) return test == null ? null : QrRead.FromBytes(System.IO.File.ReadAllBytes(test));
            var keep = Opacity;
            try
            {
                Opacity = 0; UpdateLayout(); System.Threading.Thread.Sleep(250);   // step aside so the QR code behind Hallow Keys shows
                var vs = System.Windows.Forms.SystemInformation.VirtualScreen;
                using (var bmp = new Bitmap(vs.Width, vs.Height))
                {
                    using (var gr = Graphics.FromImage(bmp)) gr.CopyFromScreen(vs.Left, vs.Top, 0, 0, bmp.Size);
                    return QrRead.FromBitmap(bmp);
                }
            }
            catch { return null; }
            finally { Opacity = keep; }
        }
        GrayImage ClipboardPicture()
        {
            var test = TestPicture("HALLOW_KEYS_TEST_CLIPIMG"); if (KeysSettings.TestDir != null) return test == null ? null : QrRead.FromBytes(System.IO.File.ReadAllBytes(test));
            try
            {
                if (!Clipboard.ContainsImage()) return null;
                var src = Clipboard.GetImage(); if (src == null) return null;
                var conv = new FormatConvertedBitmap(src, System.Windows.Media.PixelFormats.Bgra32, null, 0);
                int w = conv.PixelWidth, h = conv.PixelHeight; if (w > QrRead.MaxSide || h > QrRead.MaxSide) return null;
                var px = new byte[w * h * 4]; conv.CopyPixels(px, w * 4, 0);
                var g = new GrayImage(w, h);
                for (int i = 0; i < w * h; i++) { int lum = (px[i * 4 + 2] * 299 + px[i * 4 + 1] * 587 + px[i * 4] * 114) / 1000, a = px[i * 4 + 3]; g.Px[i] = (byte)((lum * a + 255 * (255 - a)) / 255); }
                return g;
            }
            catch { return null; }
        }

        // --snap (made-up data only): the editor's 2FA box with the scan buttons, then after a made-up QR code was read - normal and narrow
        void Snap222(MainWindow w)
        {
            var login = w.vault.Data.Items.FirstOrDefault(i => i.Type == "login" && i.Deleted == null);
            if (login == null) return;
            var keep = login.Totp; login.Totp = "";
            var m = Qr.Encode("otpauth://totp/ZQ%20Site:player.one%40example.com?secret=JBSWY3DPEHPK3PXP&issuer=ZQ%20Site");
            int n = m.GetLength(0), sc = 4, size = (n + 8) * sc; var pic = new GrayImage(size, size);
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) { int r = y / sc - 4, c = x / sc - 4; pic.Px[y * size + x] = (byte)(r >= 0 && c >= 0 && r < n && c < n && m[r, c] ? 0 : 255); }
            foreach (var width in new[] { 1060, 980 })
            {
                var sfx = width < 1000 ? "-narrow" : "";
                w.view = "all"; w.selected = login; w.ShowMain(); w.StartEdit(login, false);
                Snap.Save(w, System.IO.Path.Combine(snapDir, "v222-edit-scan" + sfx + ".png"), width, 1300);
                if (w.scanBox222 != null) { w.ScanInto(w.scanBox222, pic); Snap.Save(w, System.IO.Path.Combine(snapDir, "v222-edit-scanned" + sfx + ".png"), width, 1300); }
                if (w.scanBox222 != null) w.scanBox222.Text = ""; w.ScanInto(w.scanBox222, null); Snap.Save(w, System.IO.Path.Combine(snapDir, "v222-edit-nopicture" + sfx + ".png"), width, 1300);
                w.editing = null;
            }
            login.Totp = keep; w.selected = null; w.view = "all"; w.ShowMain();
        }
    }
}
