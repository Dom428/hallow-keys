// Hallow Keys 2.32 - masked email addresses through Hallow Email (2.1+).
// Hallow Email's family pipe ("HallowFamily.Email.<user>", one line in, one line out - its src\Family.cs, README "Masked addresses for
// Hallow Keys") takes "masked-new <site>" and answers `ok {"address":...,"site":...}` or `error <code>` (bad-site, not-set-up, locked,
// no-window, busy, timeout, declined, cloudflare <words>). Hallow Email always asks you first in its own window and waits up to 90 seconds.
//  - Keys never waits forever: one answer window of 90 seconds (+ a little for the pipe), on a background / pipe thread, never the window's.
//  - Every answer gets plain words; Hallow Email not installed or not running gets "Open Hallow Email and set up masked addresses ...".
//  - The address goes into the new login: the username box (when it's the email box) and an email field "Masked address", with the note
//    "masked address from Hallow Email". A login's details show "Masked address" with "Open in Hallow Email" ("open masked", else "open").
//  - The extension / Hallow Browser ask with { type: "masked-new", url } (the sign-up page; https or http, the top page) and get
//    { ok, address, site } or { ok: false, code, msg }; Keys remembers the address for that site for 30 minutes, so the login saved from
//    that sign-up gets the field and the note. Never logged with the address; Activity says only that one was made for <site>.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace HallowKeys
{
    // the link to Hallow Email, behind an interface (tests use a stand-in pipe server or a fake)
    public interface IEmailLink
    {
        bool Running();
        string Send(string line, int replyMs);   // null = no answer in time / not running
        bool Start();                             // opens Hallow Email when it isn't running (false = not installed)
    }
    public class EmailPipe : IEmailLink
    {
        public bool Running() { return Family.Running("Email"); }
        public string Send(string line, int replyMs)
        {
            try
            {
                if (!Running()) return null;
                using (var c = new NamedPipeClientStream(".", Family.PipeName("Email"), PipeDirection.InOut))
                {
                    c.Connect(1500);
                    var b = new UTF8Encoding(false).GetBytes(Family.OneLine(line) + "\n"); c.Write(b, 0, b.Length); c.Flush();
                    var r = new StreamReader(c, new UTF8Encoding(false)); var t = r.ReadLineAsync();
                    if (!t.Wait(replyMs)) return null;   // never wait forever
                    return t.Result;
                }
            }
            catch { return null; }
        }
        public static string InstalledExe { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Hallow Email", "HallowEmail.exe"); } }
        public bool Start()
        {
            if (KeysSettings.TestDir != null) return false;   // tests never start the installed Hallow Email
            try { if (!File.Exists(InstalledExe)) return false; System.Diagnostics.Process.Start(InstalledExe); return true; } catch { return false; }
        }
    }

    public static class Masked232
    {
        public static IEmailLink Link = new EmailPipe();
        public static int AnswerMs = 90000, GraceMs = 5000;   // Hallow Email's own 90-second window, and a little for the pipe
        public const string FieldLabel = "Masked address", Note = "masked address from Hallow Email";
        public const string SetUpWords = "Open Hallow Email and set up masked addresses (Settings > Masked addresses).";

        public class Result { public bool Ok; public string Address, Site, Code, Msg; }
        static readonly Regex Mail = new Regex(@"^[A-Za-z0-9._%+\-]{1,64}@[A-Za-z0-9](?:[A-Za-z0-9\-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9\-]{0,61}[A-Za-z0-9])?)+$");
        public static bool LooksLikeAddress(string a) { return !string.IsNullOrEmpty(a) && a.Length <= 254 && Mail.IsMatch(a); }

        // the site Keys asks for: the page's host without "www." (Hallow Email keeps only the host name anyway); null = not a web page
        public static string SiteFor(string url)
        {
            var p = Domain.Parse(url); if (p == null) return null;
            var h = Domain.Ascii(p.Host); if (string.IsNullOrEmpty(h)) return null;
            return h.StartsWith("www.") ? h.Substring(4) : h;
        }
        // plain words for each answer
        public static string Words(string code, string extra)
        {
            switch (code)
            {
                case "not-running": case "not-set-up": return SetUpWords;
                case "bad-site": return "Hallow Email couldn't make an address for this page - it has no site name it can use.";
                case "locked": return "Hallow Email is locked. Unlock it, then try again.";
                case "no-window": return "Hallow Email couldn't show its question. Open Hallow Email, then try again.";
                case "busy": return "Hallow Email is already asking about another masked address - answer that one first.";
                case "timeout": return "Nobody answered Hallow Email's question in time, so nothing was made.";
                case "declined": return "You said no in Hallow Email, so nothing was made.";
                case "cloudflare": return "Cloudflare refused to make the address" + (string.IsNullOrWhiteSpace(extra) ? "." : ": " + extra.Trim().TrimEnd('.') + ".");
                case "no-answer": return "Hallow Email didn't answer within 90 seconds, so nothing was made.";
                case "old-email": return "Update Hallow Email to 2.1 or newer for masked addresses. " + SetUpWords;
                case "bad-answer": return "Hallow Email's answer didn't make sense, so nothing was filled.";
            }
            return "Hallow Email said: " + (extra ?? code);
        }
        static Result Fail(string code, string extra = null) { return new Result { Code = code, Msg = Words(code, extra) }; }

        // the whole ask, on the caller's (background) thread: at most AnswerMs + GraceMs
        public static Result Ask(string site)
        {
            if (string.IsNullOrWhiteSpace(site) || site.Length > 200) return Fail("bad-site");
            IEmailLink link = Link;
            if (!link.Running()) return Fail("not-running");
            var reply = link.Send("masked-new " + site.Trim(), AnswerMs + GraceMs);
            return Parse(reply);
        }
        public static Result Parse(string reply)
        {
            if (reply == null) return Fail("no-answer");
            reply = reply.Trim();
            if (reply.StartsWith("ok "))
            {
                try
                {
                    var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reply.Substring(3));
                    object a, s; d.TryGetValue("address", out a); d.TryGetValue("site", out s);
                    var addr = a as string; if (!LooksLikeAddress(addr)) return Fail("bad-answer");
                    return new Result { Ok = true, Address = addr.Trim(), Site = (s as string ?? "").Trim() };
                }
                catch { return Fail("bad-answer"); }
            }
            if (reply.StartsWith("error "))
            {
                var rest = reply.Substring(6).Trim(); var sp = rest.IndexOf(' ');
                var code = sp < 0 ? rest : rest.Substring(0, sp); var extra = sp < 0 ? null : rest.Substring(sp + 1);
                if (code == "unknown" || rest.StartsWith("unknown command")) return Fail("old-email");
                if (new[] { "bad-site", "not-set-up", "locked", "no-window", "busy", "timeout", "declined", "cloudflare" }.Contains(code)) return Fail(code, extra);
                return Fail("other", rest.Length > 160 ? rest.Substring(0, 160) : rest);
            }
            return Fail("bad-answer");
        }

        // "Open in Hallow Email": its masked page if it has one (2.1+), else just Hallow Email; started when it isn't running
        public static string OpenInEmail()
        {
            IEmailLink link = Link;
            if (!link.Running()) return link.Start() ? "started" : "not-installed";
            var r = link.Send("open masked", 3000);
            if (r != null && (r == "ok" || r.StartsWith("ok "))) return "masked";
            r = link.Send("open", 3000);
            return r != null && (r == "ok" || r.StartsWith("ok ")) ? "opened" : "no-answer";
        }

        // ---- the login: the username (when it's the email box or empty) and the "Masked address" email field, with the note
        public static void PutOn(Item it, string address, bool asUsername)
        {
            if (it == null || !LooksLikeAddress(address)) return;
            if (asUsername || string.IsNullOrEmpty(it.Username)) it.Username = address;
            if (!it.Fields.Any(f => IsMaskedField(f) && string.Equals(f.Value, address, StringComparison.OrdinalIgnoreCase)))
                it.Fields.Add(new CustomField { Label = FieldLabel, Kind = "email", Value = address });
            if (!(it.Notes ?? "").Contains(Note)) it.Notes = string.IsNullOrEmpty(it.Notes) ? Note : it.Notes.TrimEnd() + "\n" + Note;
        }
        public static bool IsMaskedField(CustomField f) { return f != null && f.Kind == "email" && f.Label == FieldLabel; }
        public static string AddressOf(Item it) { var f = it == null ? null : it.Fields.FirstOrDefault(IsMaskedField); return f == null ? null : f.Value; }

        // ---- addresses handed to the browser, waiting for the login that's saved from that sign-up (30 minutes, in memory only)
        public class Pending { public string Address, Site; public DateTime Until; }
        static readonly List<Pending> pending = new List<Pending>();
        public static Func<DateTime> Now = () => DateTime.UtcNow;
        public static void Remember(string address, string pageUrl)
        {
            var site = NotHere230.SiteOf(pageUrl); if (site == null || !LooksLikeAddress(address)) return;
            lock (pending) { pending.RemoveAll(p => p.Until < Now()); pending.Add(new Pending { Address = address, Site = site, Until = Now().AddMinutes(30) }); while (pending.Count > 20) pending.RemoveAt(0); }
        }
        // a new login saved for this page: the address handed out for its site (the username first), once
        public static string TakeFor(string pageUrl, string username)
        {
            var site = NotHere230.SiteOf(pageUrl); if (site == null) return null;
            lock (pending)
            {
                pending.RemoveAll(p => p.Until < Now());
                var p0 = pending.LastOrDefault(p => p.Site == site && string.Equals(p.Address, username, StringComparison.OrdinalIgnoreCase)) ?? pending.LastOrDefault(p => p.Site == site);
                if (p0 == null) return null; pending.Remove(p0); return p0.Address;
            }
        }
        public static void ForgetAll() { lock (pending) pending.Clear(); }
    }

    public partial class NativeServer
    {
        // { type: "masked-new", url } - runs on the pipe's own thread (it may wait 90 seconds for you in Hallow Email)
        public Func<bool> MaskedReady = () => true;   // the window: unlocked and the Logins switch on (checked on its thread)
        public string MaskedNew(string json, string via)
        {
            Dictionary<string, object> m; try { m = js.Deserialize<Dictionary<string, object>>(json); } catch { return "{\"ok\":false}"; }
            var url = m == null ? "" : S(m, "url");
            var site = Masked232.SiteFor(url);
            if (site == null) return Json(new Dictionary<string, object> { { "ok", false }, { "code", "bad-site" }, { "msg", "Not a web page" } });
            var state = onUi(() => vault() == null ? "locked" : !MaskedReady() ? "off" : "ok");
            if (state == "locked") return Json(new Dictionary<string, object> { { "ok", false }, { "running", true }, { "locked", true }, { "msg", "Hallow Keys is locked" } });
            if (state == "off") return Json(new Dictionary<string, object> { { "ok", false }, { "off", true }, { "msg", Autofill.Off(Prefs(), "login") ?? "Turned off in Hallow Keys" } });
            Log("masked: asked Hallow Email");
            var r = Masked232.Ask(site);
            if (!r.Ok) { Log("masked: " + r.Code); return Json(new Dictionary<string, object> { { "ok", false }, { "code", r.Code }, { "msg", r.Msg } }); }
            onUi(() => { Masked232.Remember(r.Address, url); Activity("browser", Who(via) + " got a masked address from Hallow Email for " + site); return ""; });
            Log("masked: made one");
            return Json(new Dictionary<string, object> { { "ok", true }, { "address", r.Address }, { "site", string.IsNullOrEmpty(r.Site) ? site : r.Site } });
        }
        // a new login saved from the browser: the masked address handed out for this site goes on it
        internal static void MaskedOnSave(Item ni, string url)
        {
            var a = Masked232.TakeFor(url, ni.Username); if (a == null) return;
            Masked232.PutOn(ni, a, string.Equals(ni.Username, a, StringComparison.OrdinalIgnoreCase));
        }
    }

    public partial class MainWindow
    {
        // the editor's "Use a masked email (Hallow Email)" under the username box (new logins and edits)
        void MaskedEditorRow(StackPanel sp, TextBox user, Item e)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-10, 2, 0, 0) };
            var b = new Button { Content = "Use a masked email (Hallow Email)", Style = St("Ghost"), ToolTip = "Hallow Email asks you first, then makes a new address that forwards to you" };
            var note = new TextBlock { Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 2, 0, 0), Visibility = Visibility.Collapsed };
            row.Children.Add(b); sp.Children.Add(row); sp.Children.Add(note);
            var site = Masked232.SiteFor(e.Urls.FirstOrDefault(u => Domain.Parse(u) != null)) ?? e.Title;
            b.Click += (s, a) =>
            {
                var forSite = Masked232.SiteFor(e.Urls.FirstOrDefault(u => Domain.Parse(u) != null)) ?? (e.Title.Length > 0 ? e.Title : site);
                if (string.IsNullOrWhiteSpace(forSite)) { note.Text = "Type the website (or a title) first - the address is made for that site."; note.Visibility = Visibility.Visible; return; }
                b.IsEnabled = false; note.Text = "Waiting for Hallow Email - answer its question there (up to 90 seconds)..."; note.Visibility = Visibility.Visible;
                new Thread(() =>
                {
                    var r = Masked232.Ask(forSite);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        b.IsEnabled = true;
                        if (!r.Ok) { note.Text = r.Msg; TestLog("masked editor: " + r.Code); return; }
                        bool asUser = user.Text.Trim().Length == 0 || user.Text.Contains("@");
                        if (asUser) user.Text = r.Address;
                        maskedForEditor = r.Address; maskedAsUser = asUser;
                        note.Text = "Filled in " + r.Address + " - it's saved on this login as its masked address when you click Save."; TestLog("masked editor: filled");
                    }));
                }) { IsBackground = true, Name = "masked address" }.Start();
            };
        }
        string maskedForEditor; bool maskedAsUser;
        void MaskedOnEditorSave(Item e)
        {
            if (maskedForEditor == null) return;
            Masked232.PutOn(e, maskedForEditor, maskedAsUser && string.Equals(e.Username, maskedForEditor, StringComparison.OrdinalIgnoreCase));
            maskedForEditor = null;
        }
        // details: "Masked address" with Open in Hallow Email
        bool MaskedRow(StackPanel sp, Item it, CustomField f)
        {
            if (!Masked232.IsMaskedField(f)) return false;
            sp.Children.Add(new TextBlock { Text = "Masked address", Foreground = Muted, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 3), ToolTip = "Made by Hallow Email for this site - mail to it is forwarded to you, and you can turn it off there" });
            var row = new DockPanel(); var bs = new StackPanel { Orientation = Orientation.Horizontal };
            var open = new Button { Content = "Open in Hallow Email", Style = St("Ghost"), Margin = new Thickness(0, 0, 6, 0) };
            open.Click += (s, e) =>
            {
                var r = Masked232.OpenInEmail(); TestLog("masked open: " + r);
                if (r == "not-installed") Toast("Hallow Email isn't installed on this PC.", true); else if (r == "no-answer") Toast("Hallow Email didn't answer.", true);
            };
            var copy = new Button { Content = "Copy", Style = St("Ghost") }; var v = f.Value;
            copy.Click += (s, e) => { if (SafeClip.Copy(v)) Toast("Masked address copied."); };
            bs.Children.Add(open); bs.Children.Add(copy);
            DockPanel.SetDock(bs, Dock.Right); row.Children.Add(bs);
            row.Children.Add(new TextBlock { Text = f.Value, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(row); return true;
        }
    }
}
