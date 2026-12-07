// Hallow Keys v1.1 - browser autofill: the native messaging host and the app's side of it.
//  - The browser starts "HallowKeys.exe chrome-extension://<id>/" (that's how Chrome, Edge and Brave call a native host; "--native-host"
//    works too). The host answers only the pinned Hallow Keys extension, never reads the vault, and passes each message to the
//    running, unlocked app over its own pipe, with a per-session secret the app writes for this Windows user.
//  - The app answers: status, match (titles and usernames of logins for a page - no passwords), fill (one login, only if it
//    matches the page), totp (v1.3: just the 2FA code of one matching login), save-check / save (after the user confirms in the extension), open.
//  - v1.5: match with kind "card" / "identity" (titles, the card's last 4 digits, names - https pages only), card (one card's details,
//    the security code only when asked for), identity (one address), totp with "sameSiteAs" (the 2FA code right after a password fill,
//    only on the same site). Firefox starts the host as "HallowKeys.exe <manifest path> <add-on ID>" and only the pinned ID is answered.
//  - v2.30 (Browser230.cs): "status" says proto 230; "search"; fill / totp with crossSite:true after you said yes in Hallow Browser (https,
//    the page itself); "open" with an id; "not-here" ("Not on this site" for one login and one site); add-website action "also".
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace HallowKeys
{
    public static class NativeHost
    {
        // the extension's fixed ID (from the "key" in extension\manifest.json)
        public const string ExtensionId = "nakjoajpklglfbaallnjofphmnhbedfo";
        public const string HostName = "com.hallow.keys";
        public static string Origin { get { return "chrome-extension://" + ExtensionId + "/"; } }
        public const string FirefoxId = "hallow-keys@dom428.github.io";   // v1.5: the Firefox add-on's ID (browser_specific_settings.gecko.id)
        public static string PipeName { get { return "HallowKeys.Native." + Environment.UserName + (KeysSettings.TestDir != null ? ".test" + KeysSettings.TestInstance : ""); } }
        public static string SecretFile { get { return Path.Combine(KeysSettings.Dir, "session.key"); } }
        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };   // v2.22: room for a "totp-scan" picture

        // ---- the host process (started by the browser): stdin/stdout, 4-byte length + UTF-8 JSON
        public static int Run(string[] args)
        {
            if (!Allowed(args)) return 1;   // only the pinned extension
            var stdin = Console.OpenStandardInput(); var stdout = Console.OpenStandardOutput();
            while (true)
            {
                var len = new byte[4]; if (ReadAll(stdin, len) < 4) return 0;
                int n = BitConverter.ToInt32(len, 0); if (n <= 0 || n > 32 * 1024 * 1024) return 1;   // v2.22: a "totp-scan" carries a picture of the tab
                var buf = new byte[n]; if (ReadAll(stdin, buf) < n) return 0;
                string reply;
                try { reply = Forward(Encoding.UTF8.GetString(buf)); } catch { reply = "{\"ok\":false,\"msg\":\"Hallow Keys didn't answer\"}"; }
                finally { Array.Clear(buf, 0, buf.Length); }
                var o = Encoding.UTF8.GetBytes(reply); stdout.Write(BitConverter.GetBytes(o.Length), 0, 4); stdout.Write(o, 0, o.Length); stdout.Flush(); Array.Clear(o, 0, o.Length);
            }
        }
        // Chrome / Edge / Brave pass "chrome-extension://<id>/"; Firefox passes the manifest path, then the add-on ID
        public static bool Allowed(string[] args)
        {
            var origin = args.FirstOrDefault(a => a.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase));
            if (origin != null) return string.Equals(origin.TrimEnd('/') + "/", Origin, StringComparison.Ordinal);
            var other = args.Where(a => !a.StartsWith("--") && !a.EndsWith(".json", StringComparison.OrdinalIgnoreCase)).ToList();
            return other.Count == 1 && string.Equals(other[0], FirefoxId, StringComparison.Ordinal);
        }
        static int ReadAll(Stream s, byte[] b) { int got = 0; while (got < b.Length) { int r = s.Read(b, got, b.Length - got); if (r <= 0) break; got += r; } return got; }
        static string Forward(string json)
        {
            string secret = null; try { secret = File.ReadAllText(SecretFile).Trim(); } catch { }
            var msg = js.Deserialize<Dictionary<string, object>>(json); object t; msg.TryGetValue("type", out t);
            if (secret == null || !PipeExists())
            {
                if (t as string == "open") { StartApp(); return "{\"ok\":true,\"running\":false,\"msg\":\"Starting Hallow Keys\"}"; }
                return "{\"ok\":false,\"running\":false,\"msg\":\"Hallow Keys isn't running\"}";
            }
            using (var c = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut))
            {
                c.Connect(2000);
                var line = Encoding.UTF8.GetBytes(secret + " " + json.Replace("\r", " ").Replace("\n", " ") + "\n"); c.Write(line, 0, line.Length); c.Flush(); Array.Clear(line, 0, line.Length);
                var wait = (t as string ?? "").StartsWith("passkey-") ? 130000 : t as string == "masked-new" ? 100000 : t as string == "allow-local" ? 130000 : t as string == "totp-scan" ? 30000 : 5000;   // v2.32: Hallow Email's 90-second question; Keys' own "Allow on this local device"   // v2.3: a passkey may wait for Windows Hello; v2.22: reading a picture
                var r = new StreamReader(c, new UTF8Encoding(false)); var t2 = r.ReadLineAsync(); if (!t2.Wait(wait)) return "{\"ok\":false,\"msg\":\"Hallow Keys didn't answer\"}";
                return t2.Result ?? "{\"ok\":false}";
            }
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)] static extern bool WaitNamedPipe(string name, int timeout);
        static bool PipeExists() { if (WaitNamedPipe(@"\\.\pipe\" + PipeName, 1)) return true; return System.Runtime.InteropServices.Marshal.GetLastWin32Error() != 2; }
        static void StartApp() { try { System.Diagnostics.Process.Start(System.Reflection.Assembly.GetExecutingAssembly().Location); } catch { } }

        // ---- registering the host with the browsers (per user, HKCU; asked for in the app). HALLOW_KEYS_REGROOT (tests) uses another key.
        // v2.2: which keys are written and read is in Browsers22.cs (Chrome always; Edge, Brave, Chromium, Yandex, Firefox when installed)
        static string RegRoot(string b) { var t = KeysSettings.TestDir != null ? Environment.GetEnvironmentVariable("HALLOW_KEYS_REGROOT") : null; return (t != null ? t + "\\" + b.Substring("Software\\".Length) : b) + @"\NativeMessagingHosts\" + HostName; }
        public static string ManifestPath { get { return Path.Combine(KeysSettings.Dir, "native-host.json"); } }
        public static void Register(string exePath)
        {
            Directory.CreateDirectory(KeysSettings.Dir);
            var m = js.Serialize(new Dictionary<string, object> { { "name", HostName }, { "description", "Hallow Keys" }, { "path", exePath }, { "type", "stdio" }, { "allowed_origins", new[] { Origin } } });
            File.WriteAllText(ManifestPath, m, new UTF8Encoding(false));
            foreach (var key in HallowKeys.Browsers.KeysToWrite()) using (var k = Registry.CurrentUser.CreateSubKey(RegRoot(key))) k.SetValue("", ManifestPath);
            if (!HallowKeys.Browsers.FirefoxWanted()) return;
            // v1.5 Firefox: its own manifest with allowed_extensions (add-on IDs instead of origins)
            var fm = js.Serialize(new Dictionary<string, object> { { "name", HostName }, { "description", "Hallow Keys" }, { "path", exePath }, { "type", "stdio" }, { "allowed_extensions", new[] { FirefoxId } } });
            File.WriteAllText(FirefoxManifestPath, fm, new UTF8Encoding(false));
            using (var k = Registry.CurrentUser.CreateSubKey(RegRoot(FirefoxRoot))) k.SetValue("", FirefoxManifestPath);
        }
        public static void Unregister()
        {
            foreach (var key in HallowKeys.Browsers.OwnKeys) try { Registry.CurrentUser.DeleteSubKeyTree(RegRoot(key), false); } catch { }
            try { File.Delete(ManifestPath); } catch { }
            try { File.Delete(FirefoxManifestPath); } catch { }
        }
        public static bool Registered { get { return KeyPointsTo(HallowKeys.Browsers.Get("chrome").RegKey, ManifestPath); } }
        // v2.2: is this browser key there and does it name that manifest (which exists)?
        public static bool KeyExists(string browserKey) { try { using (var k = Registry.CurrentUser.OpenSubKey(RegRoot(browserKey))) return k != null; } catch { return false; } }
        public static bool KeyPointsTo(string browserKey, string manifest)
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(RegRoot(browserKey))) return k != null && string.Equals(k.GetValue("") as string, manifest, StringComparison.OrdinalIgnoreCase) && File.Exists(manifest); }
            catch { return false; }
        }
        // the program a host manifest starts (null if unreadable)
        public static string ManifestExe(string manifest)
        {
            try { var m = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(manifest)); object p; return m.TryGetValue("path", out p) ? p as string : null; } catch { return null; }
        }
        public static bool FirefoxRegistered { get { using (var k = Registry.CurrentUser.OpenSubKey(RegRoot(FirefoxRoot))) return k != null && File.Exists(FirefoxManifestPath); } }
        public const string FirefoxRoot = @"Software\Mozilla";   // HKCU\Software\Mozilla\NativeMessagingHosts\com.hallow.keys
        public static string FirefoxManifestPath { get { return Path.Combine(KeysSettings.Dir, "native-host-firefox.json"); } }
    }

    // ---- the app's side: a pipe for the host only, checked with the session secret
    public partial class NativeServer
    {
        readonly Func<Func<string>, string> onUi; readonly Func<Vault> vault; readonly Action showApp; readonly Action<string> saved;
        byte[] secret; volatile bool stopped;
        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };   // v2.22: room for a "totp-scan" picture
        public NativeServer(Func<Func<string>, string> onUi, Func<Vault> vault, Action showApp, Action<string> saved) { this.onUi = onUi; this.vault = vault; this.showApp = showApp; this.saved = saved; }

        public void Start()
        {
            secret = Rng.Bytes(32);
            try { Directory.CreateDirectory(KeysSettings.Dir); File.WriteAllText(NativeHost.SecretFile, BitConverter.ToString(secret).Replace("-", "")); } catch { }
            new Thread(Loop) { IsBackground = true, Name = "native host pipe" }.Start();
        }
        public void Stop() { stopped = true; try { File.Delete(NativeHost.SecretFile); } catch { } }
        void Loop()
        {
            int fails = 0;
            while (!stopped)
            {
                NamedPipeServerStream pipe = null;
                try
                {
                    var sec = new PipeSecurity();
                    sec.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
                    sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
                    pipe = new NamedPipeServerStream(NativeHost.PipeName, PipeDirection.InOut, 4, PipeTransmissionMode.Byte, PipeOptions.None, 4096, 4096, sec);
                    pipe.WaitForConnection(); fails = 0; var p = pipe; pipe = null;
                    new Thread(() => Handle(p)) { IsBackground = true }.Start();
                }
                catch { if (pipe != null) try { pipe.Dispose(); } catch { } Thread.Sleep(Math.Min(30000, 500 * ++fails)); }
            }
        }
        void Handle(NamedPipeServerStream p)
        {
            try
            {
                var r = new StreamReader(p, new UTF8Encoding(false)); var t = r.ReadLineAsync(); string reply;
                if (!t.Wait(3000) || t.Result == null) reply = "{\"ok\":false}";
                else
                {
                    var line = t.Result; int sp = line.IndexOf(' ');
                    var given = sp > 0 ? line.Substring(0, sp) : "";
                    string body = sp > 0 ? line.Substring(sp + 1) : "", type = "", client = "", refused = null, via = null; List<string> scanTexts = null;
                    if (SameSecret(given))
                    {
                        // v2.13: who is asking (the extension's host or Hallow Browser - Windows names the pipe's client process)
                        try { var m0 = js.Deserialize<Dictionary<string, object>>(body); if (m0 != null) { type = S(m0, "type"); client = S(m0, "client"); } } catch { }
                        var kind = PipeCallers.Kind(PipeCallers.ImageOf(p));
                        refused = PipeCallers.Refuse(type, client, kind, PipeCallers.Strict); via = PipeCallers.Label(client, kind);
                        if (type.StartsWith("passkey-")) Log("passkey: " + type + " from " + (via ?? (kind == "keys" ? "the extension" : kind)) + (refused != null ? " - refused" : ""));
                    }
                    if (!SameSecret(given)) reply = "{\"ok\":false,\"msg\":\"not allowed\"}";
                    else if (refused != null) reply = Json(new Dictionary<string, object> { { "ok", false }, { "error", "NotAllowedError" }, { "msg", refused } });
                    else if (Prepare212(body) && !HelloFirst(body, via)) reply = Json(new Dictionary<string, object> { { "ok", false }, { "error", "NotAllowedError" }, { "msg", "Windows Hello didn't confirm it's you" } });
                    else if (type == "masked-new") reply = MaskedNew(body, via);   // v2.32: may wait 90 s for you in Hallow Email - on this pipe thread, never the window's
                    else { if (type == "totp-scan") body = QrScan.Prepare(body, out scanTexts);   // v2.22: the QR codes are read here, off the window's thread
                        var b2 = body; var st = scanTexts; reply = onUi(() => Answer(b2, via, st)); }
                }
                var b = Encoding.UTF8.GetBytes(reply.Replace("\r", " ").Replace("\n", " ") + "\n"); p.Write(b, 0, b.Length); p.Flush(); Array.Clear(b, 0, b.Length);
                try { p.WaitForPipeDrain(); } catch { }
            }
            catch { }
            finally { try { p.Dispose(); } catch { } }
        }
        bool SameSecret(string hex)
        {
            var mine = BitConverter.ToString(secret).Replace("-", "");
            if (hex == null || hex.Length != mine.Length) return false;
            int d = 0; for (int i = 0; i < mine.Length; i++) d |= char.ToUpperInvariant(hex[i]) ^ mine[i]; return d == 0;
        }
        static string S(Dictionary<string, object> m, string k) { object o; return m.TryGetValue(k, out o) && o != null ? o.ToString() : ""; }
        static bool B(Dictionary<string, object> m, string k) { object o; return m.TryGetValue(k, out o) && o is bool && (bool)o; }
        string Json(object o) { return js.Serialize(o); }

        // v2.1: Travel Mode - the extension only ever sees the vaults this PC shows; fills and 2FA codes count as "used"; new logins go to the right vault
        public Func<Item, bool> Visible = i => true;
        public Action<string> Used = id => { };
        public Func<string> NewVaultId = () => null;
        // v2.3: with Windows Hello unlock on, making or using a passkey asks Windows Hello first (on this pipe thread, not the window's)
        public Func<bool> HelloOn = () => false;
        // v2.16: Autofill and autosave - what may be filled and offered for saving (the app's settings; checked on every request)
        public Func<KeysSettings> Prefs = () => null;
        public Action<Item, bool> NotSite = (i, on) => { };   // v2.24: "Not a website" for a login (the vault's shared list; the window saves it)
        public Action<string> Log = s => { };
        // v2.12: a passkey request from a related origin (Microsoft: login.live.com asking for login.microsoft.com) - the rpId's
        // /.well-known/webauthn is looked up here, off the window's thread; the window then only reads the remembered answer
        bool Prepare212(string json) { RelatedOrigins.Prepare(json); return true; }
        bool HelloFirst(string json, string via = null)
        {
            string type; try { type = S(js.Deserialize<Dictionary<string, object>>(json), "type"); } catch { return true; }
            if (type != "passkey-get" && type != "passkey-create") return true;
            if (!HelloOn()) return true;
            string err; var ok = Hello.Verify((type == "passkey-get" ? "Sign in with a passkey from Hallow Keys" : "Save a passkey in Hallow Keys") + (via != null ? " (" + via + ")" : ""), out err);
            Log("passkey: Windows Hello " + (ok ? "ok" : "refused"));
            return ok;
        }
        // runs on the window's thread
        public string Answer(string json) { return Answer(json, null); }
        // v2.13: via = "Hallow Browser" when the pipe's client really is Hallow Browser (null for the extension's host)
        public string Answer(string json, string via) { return Answer(json, via, null); }
        // v2.22: scanTexts = what a "totp-scan" request's pictures held (read on the pipe thread; null = read them here)
        public string Answer(string json, string via, List<string> scanTexts)
        {
            Dictionary<string, object> m; try { m = js.Deserialize<Dictionary<string, object>>(json); } catch { return "{\"ok\":false}"; }
            if (m == null) return "{\"ok\":false}";
            var type = S(m, "type"); iconsWanted = B(m, "icons"); var v = vault(); var shown = v == null ? new List<Item>() : v.Data.Items.Where(Visible).ToList();
            if (type == "open") { var oid = S(m, "id"); if (oid.Length > 0 && ShowItem != null) ShowItem(oid); else showApp(); return Json(new Dictionary<string, object> { { "ok", true }, { "running", true } }); }   // v2.30: with an id, at that login
            if (type == "status") return Json(new Dictionary<string, object> { { "ok", true }, { "running", true }, { "locked", v == null }, { "proto", Proto }, { "caps", Caps } });   // v2.30: Browser protocol 230 (Browser230.cs)
            if (type == "search") return Json(Search230(m, v, shown, via));   // v2.30: every login by title / username / website (never a secret; unlocked only)
            if (type == "not-here") return Json(NotHereAsk230(m, v, shown, via));   // v2.30: "Not on this site" for one login and one site
            if (type.StartsWith("passkey-")) return Json(Passkeys.Answer(type, m, v, shown, Visible, Used, NewVaultId, saved, via));   // v2.3 (checks the page and rpId before "locked")
            if (type == "totp-scan" || type == "totp-scan-save" || type == "totp-scan-cancel") return Json(Scan222(type, m, v, shown, scanTexts, via));   // v2.22: Scan QR code on this page (checks https and the switches before "locked")
            if (type == "add-website") return Json(AddWebsite223(m, v, shown, via));   // v2.23: learn as you go (checks https, the top page and the switches before "locked")
            if (type == "generate") return Json(Generate223(v));   // v2.23: one password with your generator settings (unlocked only; history only if saved into a login)
            if (type == "prefs") return Json(Prefs223(v));   // v2.23: the Autofill and autosave switches, booleans only
            if (type == "allow-local") return Json(AllowLocal232(m, v, shown, via));   // v2.32: "Allow on this local device" (Keys asks in its own window)
            if (type == "open-fill") return Json(OpenFill232(m, v, shown));   // v2.32: the login you opened with "Open and fill" (once, 2 minutes)
            if (v == null) return Json(new Dictionary<string, object> { { "ok", false }, { "running", true }, { "locked", true }, { "msg", "Hallow Keys is locked" } });
            var url = S(m, "url");
            if (Domain.Parse(url) == null) return Json(new Dictionary<string, object> { { "ok", false }, { "msg", "Not a web page" } });
            var host = Domain.HostOf(url);
            Func<Item, bool> matches = i => i.Type == "login" && i.Urls.Any(u => Domain.Matches(u, url));
            var kind = S(m, "kind");
            // v1.5: cards and addresses aren't tied to a site, so they're offered on any https page - never on http
            if ((type == "match" && (kind == "card" || kind == "identity")) || type == "card" || type == "identity")
            {
                if (!FormData.IsHttps(url)) return Json(new Dictionary<string, object> { { "ok", false }, { "msg", "Cards and addresses are only filled on secure (https) pages" } });
                var offCi = Autofill.Off(Prefs(), type == "match" ? kind : type);   // v2.16
                if (offCi != null) return Json(type == "match" ? new Dictionary<string, object> { { "ok", true }, { "off", true }, { "msg", offCi }, { "items", new List<object>() } } : new Dictionary<string, object> { { "ok", false }, { "off", true }, { "msg", offCi } });
                if (type == "match")
                {
                    var found = shown.Where(i => i.Type == kind).OrderByDescending(i => i.Favorite).ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).Take(30)
                        .Select(i => (object)(kind == "card"
                            ? new Dictionary<string, object> { { "id", i.Id }, { "title", i.Title }, { "sub", FormData.Brand(i.CardNumber) + " \u2022\u2022\u2022\u2022 " + FormData.Last4(i.CardNumber) }, { "cvc", i.Cvc.Length > 0 } }
                            : new Dictionary<string, object> { { "id", i.Id }, { "title", i.Title }, { "sub", string.Join(" - ", new[] { i.FullName, i.Email }.Where(x => x.Length > 0)) } })).ToList();
                    return Json(new Dictionary<string, object> { { "ok", true }, { "items", found } });
                }
                var it = shown.FirstOrDefault(i => i.Id == S(m, "id") && i.Type == type);
                if (it == null) return Json(new Dictionary<string, object> { { "ok", false }, { "msg", "Not found" } });
                if (type == "card")
                {
                    string mon, yr; FormData.ParseExpiry(it.Expiry, out mon, out yr);
                    var o = new Dictionary<string, object> { { "ok", true }, { "holder", it.CardHolder }, { "number", FormData.Digits(it.CardNumber) }, { "expMonth", mon ?? "" }, { "expYear", yr ?? "" }, { "hasCvc", it.Cvc.Length > 0 } };
                    if (B(m, "cvc")) o["cvc"] = it.Cvc;   // the security code only when the extension asks for it (a second click, or its setting)
                    return Json(o);
                }
                string given, family, a1, a2; FormData.SplitName(it.FullName, out given, out family); FormData.SplitAddress(it.Address, out a1, out a2);
                return Json(new Dictionary<string, object> { { "ok", true }, { "name", it.FullName }, { "given", given }, { "family", family }, { "email", it.Email }, { "tel", it.Phone },
                    { "address", it.Address.Replace("\r", "") }, { "address1", a1 }, { "address2", a2 }, { "city", it.City }, { "postcode", it.PostCode }, { "country", it.Country } });
            }
            switch (type)
            {
                case "match":
                    if (Autofill.Off(Prefs(), "login") != null) return Json(new Dictionary<string, object> { { "ok", true }, { "off", true }, { "msg", Autofill.Off(Prefs(), "login") }, { "items", new List<object>() } });   // v2.16
                    bool codesOn = Autofill.Off(Prefs(), "totp") == null;
                    var pageSite = NotHere230.SiteOf(url);   // v2.30: "Not on this site" marks leave a login out here
                    var list = shown.Where(matches).Where(i => !NotHere230.IsOn(v.Data, i.Id, pageSite)).OrderByDescending(i => i.Urls.Any(u => Domain.HostOf(u) == host)).ThenBy(i => i.Title)
                        .Select(i => { var o = Row230(v.Data, i, codesOn); o["matched"] = MatchedHost(i, url, host); return (object)o; }).Take(30).ToList();   // v2.25: which saved website matched; v2.30: + the main website, the folder's colour / icon
                    var mr = new Dictionary<string, object> { { "ok", true }, { "items", list } };
                    if (B(m, "learn")) { var ns = NoSiteForPage(shown, url); if (ns != null) mr["nosite"] = ns; }   // v2.23: a login without a website that looks like this page (asked for by the popup only)
                    return Json(mr);
                case "fill":
                {
                    if (Autofill.Off(Prefs(), "login") != null) return Json(new Dictionary<string, object> { { "ok", false }, { "off", true }, { "msg", Autofill.Off(Prefs(), "login") } });   // v2.16
                    var it = shown.FirstOrDefault(i => i.Id == S(m, "id"));
                    if (it == null || it.Type != "login") return Json(new Dictionary<string, object> { { "ok", false }, { "msg", "That login isn't for this site" } });
                    var cross = !matches(it);
                    if (cross)   // v2.30: a login saved for another site - only with crossSite:true (you said yes in Hallow Browser), https, the page itself
                    {
                        if (!B(m, "crossSite")) return Json(new Dictionary<string, object> { { "ok", false }, { "msg", "That login isn't for this site" } });
                        var whyNot = CrossSiteWhy(m, url); if (whyNot != null) return Json(new Dictionary<string, object> { { "ok", false }, { "msg", whyNot } });
                        CrossSiteLog(S(m, "purpose") == "copy" ? "copied the password of" : "filled", it, url, via);
                    }
                    var spec = Autofill.Off(Prefs(), "totp") == null && Lan232.TotpPageWhyNot(it, url) == null ? Totp.Parse(it.Totp) : null; Used(it.Id);   // v2.16: no code when 2FA codes are off; v2.32: nor on a public http page
                    return Json(new Dictionary<string, object> { { "ok", true }, { "username", it.Username }, { "password", it.Password }, { "totp", spec == null ? null : Totp.Code(spec, Totp.Now()) }, { "submit", !cross && Autofill.InstantAllowed(Prefs(), it, url) }, { "crossSite", cross } });   // v2.16: Instant login (never for another site's login)
                }
                case "totp":   // v1.3: only the current 2FA code of one login, only if it matches the page
                {
                    if (Autofill.Off(Prefs(), "totp") != null) return Json(new Dictionary<string, object> { { "ok", false }, { "off", true }, { "msg", Autofill.Off(Prefs(), "totp") } });   // v2.16
                    var it = shown.FirstOrDefault(i => i.Id == S(m, "id"));
                    if (it == null || it.Type != "login") return Json(new Dictionary<string, object> { { "ok", false }, { "msg", "That login isn't for this site" } });
                    var cross = !matches(it);
                    if (cross)   // v2.30: as "fill" - another site's login only with crossSite:true, https, the page itself
                    {
                        if (!B(m, "crossSite")) return Json(new Dictionary<string, object> { { "ok", false }, { "msg", "That login isn't for this site" } });
                        var whyNot = CrossSiteWhy(m, url); if (whyNot != null) return Json(new Dictionary<string, object> { { "ok", false }, { "msg", whyNot } });
                    }
                    if (Totp.Parse(it.Totp) != null && cross) CrossSiteLog(S(m, "purpose") == "copy" ? "copied the 2FA code of" : "filled the 2FA code of", it, url, via);
                    return Json(Totp232(m, it, url, cross));   // v1.5 sameSiteAs; v2.32: http only on a local device's exact address, automatic fills, frames (Totp232.cs)
                }
                case "save-check":
                case "save":
                {
                    if (S(m, "kind") == "change") { var ch = Change2261(type, m, v, shown, url, host, via); if (ch != null) return Json(ch); }   // v2.26.1: a password change page (no username box)
                    var user = S(m, "username"); var pw = S(m, "password");
                    if (pw.Length == 0 || pw.Length > 1000 || user.Length > 500) return Json(new Dictionary<string, object> { { "ok", false } });
                    var same = shown.FirstOrDefault(i => matches(i) && string.Equals(i.Username, user, StringComparison.OrdinalIgnoreCase));
                    var state = same == null ? "new" : same.Password == pw ? "same" : "update";
                    var learn = type == "save-check" && state == "new" && B(m, "learn") ? NoSiteForSignIn(shown, url, user, pw) : null;   // v2.23: you signed in with a login that has no website
                    if ((state == "new" && Autofill.Off(Prefs(), "save-new") != null) || (state == "update" && Autofill.Off(Prefs(), "save-update") != null))
                        return Json(learn != null ? new Dictionary<string, object> { { "ok", true }, { "state", "off" }, { "nosite", learn } } : new Dictionary<string, object> { { "ok", true }, { "state", "off" } });   // v2.16: Autosave
                    if (type == "save-check") return Json(learn != null ? new Dictionary<string, object> { { "ok", true }, { "state", state }, { "nosite", learn } } : new Dictionary<string, object> { { "ok", true }, { "state", state } });
                    if (state == "same") return Json(new Dictionary<string, object> { { "ok", true }, { "state", state } });
                    if (same != null) { Organize.RecordOldPassword(same, same.Password, DateTime.Now); same.Password = pw; same.PasswordChanged = same.Updated = DateTime.Now; }
                    else
                    {
                        var u = Domain.Parse(url);
                        var ni = new Item { Type = "login", Title = host, Username = user, Password = pw, Urls = { u.Scheme + "://" + u.Authority } };
                        Vaults.Put(ni, NewVaultId()); MaskedOnSave(ni, url); v.Data.Items.Add(ni);   // v2.32: a masked address handed out for this sign-up
                    }
                    if (TakeGenerated(pw)) GenHistory.Record(v.Data, pw, host + " - saved from " + (via ?? "Browser extension"), GenHistory.KeepNow, DateTime.Now);   // v2.23: one "generate" handed out, now in a login
                    GenHistory.MarkUsed(v.Data, pw, host + " - saved from " + (via ?? "Browser extension"), DateTime.Now);   // v2.19: a generated password that went into a login
                    saved(state == "new" ? "Saved a new login for " + host + "." : "Updated the password for " + host + ".");
                    return Json(new Dictionary<string, object> { { "ok", true }, { "state", state } });
                }
            }
            return Json(new Dictionary<string, object> { { "ok", false }, { "msg", "Unknown request" } });
        }
    }
}
