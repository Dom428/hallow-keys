// Hallow Keys 2.25 - an Authenticator inside Hallow Keys (with Hallow Keys for Android 1.9), the parts without a window:
//  - "2FA code" items: a code without a login (type "authenticator"; its fields: "totp" = the otpauth:// link or setup key, "account",
//    "url"). They are ordinary items: they sync, go to the Trash, come from the phone as sealed changes (PhoneSync220: the PC's level
//    in the vault's Pcs list is 3, so the phone offers them only when a PC takes them; 2.24 refuses them with "The phone can't add that
//    kind of item."). Hallow Keys 2.24 and Hallow Keys for Android 1.8 show one as a plain item with its live 2FA code (the totp-kind
//    field), and keep it unchanged when they save - no new file format.
//  - Codes225: every 2FA code in the vault in one list (a login's 2FA key, 2FA fields of any item, 2FA code items), favourites first.
//  - Migration225: Google Authenticator's export QR code (otpauth-migration://offline?data=...), read by hand (a few protobuf fields).
//  - AuthImport225: Hallow Authenticator's encrypted backup file (.hallowauth), the same formats Hallow Keys for Android 1.7 opens
//    (Authenticator's own app/vault.js), and the plan both use: each code matched to a login with Keys' own rules (the phone's
//    AuthImport.plan, from QrScan.Candidates / SameKey), the rest become 2FA code items; codes already in the vault are left alone.
// Nothing here is logged or written anywhere but the vault; a secret never appears in a message.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowKeys
{
    // one code in the Authenticator list
    public class AuthCode
    {
        public Item Item; public CustomField Field;   // Field = null: a login's own 2FA key
        public Totp.Spec Spec; public string Title = "", Account = "", Issuer = "", Kind = "";   // Kind: login, field, code
        public string Key { get { return Item.Id + (Field != null ? "|" + Field.Id : ""); } }
        public bool Fav { get { return Item.Favorite; } }
        public override string ToString() { return Kind + " " + Title + " / " + Account; }   // never the secret
    }

    public static class Codes225
    {
        public const string Type = "authenticator";
        public const int NextSeconds = 10, WarnSeconds = 5;   // "next 123 456" in the last 10 seconds; the ring turns amber in the last 5

        static string Clean(string s) { return (s ?? "").Trim(); }
        // every 2FA code of the items given (the caller passes what's shown: Travel Mode, the vault picked), favourites first, then by name
        public static List<AuthCode> All(IEnumerable<Item> shown)
        {
            var o = new List<AuthCode>();
            foreach (var it in shown ?? new Item[0])
            {
                if (it == null || it.Deleted != null || it.Type == "passkey") continue;
                if (it.Type == Type)
                {
                    var f = ItemTypes.Field(it, "totp"); var sp = f == null ? null : Totp.Parse(f.Value);
                    if (sp != null) o.Add(new AuthCode { Item = it, Field = f, Spec = sp, Kind = "code", Title = Clean(it.Title).Length > 0 ? Clean(it.Title) : Clean(sp.Issuer), Issuer = Clean(sp.Issuer), Account = Clean(ItemTypes.Val(it, "account")).Length > 0 ? Clean(ItemTypes.Val(it, "account")) : Clean(sp.Account) });
                }
                else if (it.Type == "login")
                {
                    var sp = Totp.Parse(it.Totp);
                    if (sp != null) o.Add(new AuthCode { Item = it, Spec = sp, Kind = "login", Title = Clean(it.Title).Length > 0 ? Clean(it.Title) : Clean(sp.Issuer), Issuer = Clean(sp.Issuer), Account = Clean(it.Username).Length > 0 ? Clean(it.Username) : Clean(sp.Account) });
                }
                foreach (var f in it.Fields)
                {
                    if (f == null || f.Kind != "totp" || (it.Type == Type && f.Key == "totp")) continue;
                    var sp = Totp.Parse(f.Value); if (sp == null) continue;
                    var label = Clean(f.Label); var acct = Clean(sp.Account);
                    o.Add(new AuthCode { Item = it, Field = f, Spec = sp, Kind = "field", Title = Clean(it.Title).Length > 0 ? Clean(it.Title) : Clean(sp.Issuer), Issuer = Clean(sp.Issuer),
                        Account = label.Length > 0 && acct.Length > 0 ? label + " - " + acct : label.Length > 0 ? label : acct });
                }
            }
            return o.OrderByDescending(c => c.Fav).ThenBy(c => c.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Account, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Key, StringComparer.Ordinal).ToList();
        }
        // search: the name, the account, the issuer, the item's websites - never a secret
        public static List<AuthCode> Search(List<AuthCode> all, string q)
        {
            var words = (q ?? "").ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return all.ToList();
            return all.Where(c =>
            {
                var hay = string.Join("\n", new[] { c.Title, c.Account, c.Issuer, c.Item.Username }.Concat(c.Item.Urls).Concat(c.Item.Type == Type ? new[] { ItemTypes.Val(c.Item, "url") } : new string[0])).ToLowerInvariant();
                return words.All(w => hay.Contains(w));
            }).ToList();
        }
        public static string Group(string code) { return code == null ? "" : code.Length == 6 ? code.Substring(0, 3) + " " + code.Substring(3) : code.Length == 8 ? code.Substring(0, 4) + " " + code.Substring(4) : code; }
        public static int Left(Totp.Spec s, long now) { return (int)(s.Period - now % s.Period); }
        public static bool ShowNext(Totp.Spec s, long now) { return Left(s, now) <= NextSeconds; }
        public static string Next(Totp.Spec s, long now) { return Totp.Code(s, now + Left(s, now)); }

        // ---- the same key: secret, digits, period and algorithm (QrScan.SameKey's rule)
        public static bool SameKey(Totp.Spec a, Totp.Spec b) { return a != null && b != null && a.Secret.SequenceEqual(b.Secret) && a.Digits == b.Digits && a.Period == b.Period && a.Algorithm == b.Algorithm; }
        // every 2FA key of an item: a login's own, any 2FA field (a 2FA code item's key is one)
        public static List<Totp.Spec> KeysOf(Item it)
        {
            var l = new List<Totp.Spec>(); if (it == null) return l;
            var s = Totp.Parse(it.Totp); if (s != null) l.Add(s);
            foreach (var f in it.Fields) if (f != null && f.Kind == "totp") { var x = Totp.Parse(f.Value); if (x != null) l.Add(x); }
            return l;
        }
        // the item (not in the trash) that already has this key, or null
        public static Item Holder(IEnumerable<Item> items, Totp.Spec spec)
        {
            return (items ?? new Item[0]).FirstOrDefault(i => i != null && i.Deleted == null && i.Type != "passkey" && KeysOf(i).Any(k => SameKey(k, spec)));
        }

        // ---- a link Hallow Keys keeps (the phone's AuthImport.uri): otpauth://totp/Issuer:account?secret=...&issuer=...[&algorithm][&digits][&period]
        static string Enc(string s) { return Uri.EscapeDataString(s ?? ""); }
        public static string Link(string issuer, string account, string secretBase32, string algo, int digits, int period)
        {
            issuer = Clean(issuer); account = Clean(account);
            var label = issuer.Length > 0 ? Enc(issuer) + ":" + Enc(account) : Enc(account);
            var sb = new StringBuilder("otpauth://totp/").Append(label).Append("?secret=").Append(new string((secretBase32 ?? "").ToUpperInvariant().Where(c => c != ' ' && c != '=' && c != '-').ToArray()));
            if (issuer.Length > 0) sb.Append("&issuer=").Append(Enc(issuer));
            if (!string.IsNullOrEmpty(algo) && algo != "SHA1") sb.Append("&algorithm=").Append(algo);
            if (digits != 6) sb.Append("&digits=").Append(digits);
            if (period != 30) sb.Append("&period=").Append(period);
            return sb.ToString();
        }
        public static string Base32(byte[] b)
        {
            const string a = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567"; var sb = new StringBuilder(); int buf = 0, bits = 0;
            foreach (var x in b ?? new byte[0]) { buf = (buf << 8) | x; bits += 8; while (bits >= 5) { sb.Append(a[(buf >> (bits - 5)) & 31]); bits -= 5; } }
            if (bits > 0) sb.Append(a[(buf << (5 - bits)) & 31]);
            return sb.ToString();
        }
        // why a link or key can't be a 2FA code here (null = it can)
        public static string Problem(string text)
        {
            var t = Clean(text);
            if (t.Length == 0) return "Paste an otpauth:// link or type the setup key.";
            if (t.StartsWith("otpauth-migration://", StringComparison.OrdinalIgnoreCase)) return null;   // several codes: the import reads it
            if (t.IndexOf("encoder=steam", StringComparison.OrdinalIgnoreCase) >= 0 || t.StartsWith("steam://", StringComparison.OrdinalIgnoreCase)) return "Steam Guard codes stay in the Steam app - Hallow Keys doesn't make them.";
            if (t.StartsWith("otpauth://hotp", StringComparison.OrdinalIgnoreCase)) return "Counter-based (HOTP) codes aren't supported - Hallow Keys shows time-based codes only.";
            var s = Totp.Parse(t); if (s == null) return "That isn't an otpauth://totp link or a setup key Hallow Keys can use (SHA-1, SHA-256 or SHA-512; 6 or 8 digits).";
            if (s.Secret.Length < 5) return "That setup key is too short.";
            return null;
        }
        // a new 2FA code item (the caller puts it in a vault and saves)
        public static Item NewCode(string title, string account, string link, string url, string notes)
        {
            var it = new Item { Type = Type, Title = Clean(title), Notes = notes ?? "" }; ItemTypes.Ensure(it);
            var sp = Totp.Parse(link);
            if (it.Title.Length == 0) it.Title = sp != null && Clean(sp.Issuer).Length > 0 ? Clean(sp.Issuer) : Clean(account).Length > 0 ? Clean(account) : "2FA code";
            if (it.Title.Length > 300) it.Title = it.Title.Substring(0, 300);
            ItemTypes.Set(it, "totp", Clean(link)); ItemTypes.Set(it, "account", Clean(account).Length > 0 ? Clean(account) : sp != null ? Clean(sp.Account) : ""); ItemTypes.Set(it, "url", Clean(url));
            return it;
        }
        // an edit of a 2FA code item: fill in what the link says when a box was left empty
        public static string Prepare(Item e)
        {
            if (e == null || e.Type != Type) return null;
            var link = Clean(ItemTypes.Val(e, "totp"));
            if (link.Length == 0) return "A 2FA code needs its 2FA key - scan the QR code or paste the setup key.";
            var why = Problem(link); if (why != null) return why;
            if (link.StartsWith("otpauth-migration://", StringComparison.OrdinalIgnoreCase)) return "That's a Google Authenticator export with several codes - use Authenticator > Add > Import a Google Authenticator export.";
            var sp = Totp.Parse(link);
            if (Clean(e.Title).Length == 0 && Clean(sp.Issuer).Length > 0) e.Title = Clean(sp.Issuer);
            if (Clean(ItemTypes.Val(e, "account")).Length == 0 && Clean(sp.Account).Length > 0) ItemTypes.Set(e, "account", Clean(sp.Account));
            return null;
        }
    }

    // ---- Google Authenticator's "Transfer accounts" QR code: otpauth-migration://offline?data=<base64 of a MigrationPayload protobuf>
    public static class Migration225
    {
        public const int MaxData = 64 * 1024, MaxEntries = 2000;
        public class Entry
        {
            public string Issuer = "", Account = "", Algo = "SHA1", Why; public byte[] Secret = new byte[0]; public int Digits = 6, Type = 2; public long Counter;
            public override string ToString() { return Issuer + ":" + Account; }   // never the secret
        }
        public static bool Is(string text) { return (text ?? "").Trim().StartsWith("otpauth-migration://", StringComparison.OrdinalIgnoreCase); }
        // throws FormatException (with a message for you) when the link isn't one
        public static List<Entry> Parse(string text)
        {
            var t = (text ?? "").Trim();
            if (!Is(t)) throw new FormatException("That isn't a Google Authenticator export link.");
            var q = t.IndexOf('?'); if (q < 0) throw new FormatException("The export link has no data.");
            string data = null;
            foreach (var kv in t.Substring(q + 1).Split('&'))
            {
                var eq = kv.IndexOf('='); if (eq < 0) continue;
                if (kv.Substring(0, eq).Equals("data", StringComparison.OrdinalIgnoreCase)) data = kv.Substring(eq + 1);
            }
            if (string.IsNullOrEmpty(data)) throw new FormatException("The export link has no data.");
            if (data.Length > MaxData * 2) throw new FormatException("The export link is too long.");
            byte[] raw;
            try
            {
                var b64 = Uri.UnescapeDataString(data).Trim().Replace('-', '+').Replace('_', '/').Replace(" ", "+");   // a '+' stays a '+'
                while (b64.Length % 4 != 0) b64 += "=";
                raw = Convert.FromBase64String(b64);
            }
            catch { throw new FormatException("The export link is damaged."); }
            if (raw.Length == 0 || raw.Length > MaxData) throw new FormatException("The export link is damaged.");
            var list = new List<Entry>();
            try
            {
                var r = new Pb(raw, 0, raw.Length);
                while (r.More)
                {
                    int field, wire; r.Tag(out field, out wire);
                    if (field == 1 && wire == 2) { var sub = r.Sub(); list.Add(Otp(sub)); if (list.Count > MaxEntries) throw new FormatException("That export holds more codes than Hallow Keys takes at once (" + MaxEntries + ")."); }
                    else r.Skip(wire);
                }
            }
            catch (FormatException) { throw; }
            catch { throw new FormatException("The export link is damaged."); }
            if (list.Count == 0) throw new FormatException("The export holds no codes.");
            return list;
        }
        static Entry Otp(Pb r)
        {
            var e = new Entry(); string name = "";
            while (r.More)
            {
                int field, wire; r.Tag(out field, out wire);
                if (field == 1 && wire == 2) e.Secret = r.Bytes();
                else if (field == 2 && wire == 2) name = Encoding.UTF8.GetString(r.Bytes());
                else if (field == 3 && wire == 2) e.Issuer = Encoding.UTF8.GetString(r.Bytes()).Trim();
                else if (field == 4 && wire == 0) { var a = r.Varint(); e.Algo = a == 0 || a == 1 ? "SHA1" : a == 2 ? "SHA256" : a == 3 ? "SHA512" : a == 4 ? "MD5" : "?"; }
                else if (field == 5 && wire == 0) { var d = r.Varint(); e.Digits = d == 0 || d == 1 ? 6 : d == 2 ? 8 : 0; }
                else if (field == 6 && wire == 0) { var ty = r.Varint(); e.Type = ty == 1 ? 1 : ty == 0 || ty == 2 ? 2 : 3; }
                else if (field == 7 && wire == 0) e.Counter = (long)r.Varint();
                else r.Skip(wire);
            }
            name = name.Trim();
            if (e.Issuer.Length == 0) { var c = name.IndexOf(':'); if (c > 0) { e.Issuer = name.Substring(0, c).Trim(); name = name.Substring(c + 1).Trim(); } }
            else if (name.StartsWith(e.Issuer + ":", StringComparison.Ordinal)) name = name.Substring(e.Issuer.Length + 1).Trim();
            e.Account = name;
            if (e.Issuer.Length > 80) e.Issuer = e.Issuer.Substring(0, 80); if (e.Account.Length > 120) e.Account = e.Account.Substring(0, 120);
            e.Why = e.Type == 1 ? "Counter-based (HOTP) codes aren't supported - Hallow Keys shows time-based codes only."
                : e.Type != 2 ? "Hallow Keys can't show this kind of code."
                : e.Algo == "MD5" || e.Algo == "?" ? "This code uses an algorithm Hallow Keys doesn't support."
                : e.Digits == 0 ? "This code has a number of digits Hallow Keys doesn't show."
                : e.Secret.Length < 5 ? "This code's key is too short." : null;
            return e;
        }
        // the code as Hallow Keys keeps it (null when it can't be one)
        public static string Link(Entry e) { return e.Why != null ? null : Codes225.Link(e.Issuer, e.Account, Codes225.Base32(e.Secret), e.Algo, e.Digits, 30); }
        // as Hallow Authenticator entries, for the import plan
        public static List<AuthImport225.Entry> AsEntries(List<Entry> list)
        {
            return list.Select(e => new AuthImport225.Entry { Type = e.Type == 1 ? "hotp" : e.Type == 2 ? "totp" : "other", Issuer = e.Issuer, Label = e.Account, Secret = Codes225.Base32(e.Secret), SecretFormat = "base32",
                Algo = e.Algo, Digits = e.Digits, Period = 30, Counter = e.Counter, Notes = "", Why = e.Why }).ToList();
        }

        // a tiny protobuf reader: varints, length-delimited fields, and skipping the rest
        class Pb
        {
            readonly byte[] b; int p; readonly int end;
            public Pb(byte[] b, int start, int end) { this.b = b; p = start; this.end = end; }
            public bool More { get { return p < end; } }
            public ulong Varint()
            {
                ulong v = 0; int shift = 0;
                while (true)
                {
                    if (p >= end || shift > 63) throw new InvalidDataException();
                    var x = b[p++]; v |= (ulong)(x & 0x7F) << shift; if ((x & 0x80) == 0) return v; shift += 7;
                }
            }
            public void Tag(out int field, out int wire) { var t = Varint(); field = (int)(t >> 3); wire = (int)(t & 7); if (field <= 0) throw new InvalidDataException(); }
            int Len() { var n = Varint(); if (n > (ulong)(end - p)) throw new InvalidDataException(); return (int)n; }
            public byte[] Bytes() { int n = Len(); var o = new byte[n]; Buffer.BlockCopy(b, p, o, 0, n); p += n; return o; }
            public Pb Sub() { int n = Len(); var s = new Pb(b, p, p + n); p += n; return s; }
            public void Skip(int wire)
            {
                if (wire == 0) Varint();
                else if (wire == 1) { if (end - p < 8) throw new InvalidDataException(); p += 8; }
                else if (wire == 2) { int n = Len(); p += n; }
                else if (wire == 5) { if (end - p < 4) throw new InvalidDataException(); p += 4; }
                else throw new InvalidDataException();
            }
        }
    }

    // ---- Hallow Authenticator's encrypted backup (.hallowauth) and the import plan (the phone's AuthImport.kt, on the PC)
    public static class AuthImport225
    {
        public const string Backup = "hallow-authenticator-backup", VaultFormat = "hallow-authenticator-vault";
        public const int MaxBytes = 8 * 1024 * 1024, MaxEntries = 2000;
        public class FileProblem : Exception { public FileProblem(string m) : base(m) { } }
        public class WrongPassword : Exception { public WrongPassword(string m) : base(m) { } }
        public class Entry
        {
            public string Type = "totp", Issuer = "", Label = "", Secret = "", SecretFormat = "base32", Algo = "SHA1", Notes = "", Why;
            public int Digits = 6, Period = 30; public long Counter;
            public string Name { get { return Issuer.Length > 0 ? Issuer : Label; } }
            public override string ToString() { return "Entry(" + Type + ", " + Issuer + ", " + Label + ")"; }   // never the secret
        }
        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024, RecursionLimit = 30 };
        static string S(Dictionary<string, object> m, string k) { object o; return m != null && m.TryGetValue(k, out o) && o != null ? Convert.ToString(o, CultureInfo.InvariantCulture) : ""; }
        static long N(Dictionary<string, object> m, string k, long def) { long v; var s = S(m, k).Trim(); return long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def; }

        // "password" (a backup, its own backup password), "passcode" (1.1's automatic backup, the Authenticator passcode) or null
        public static string Kind(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaxBytes) return null;
            Dictionary<string, object> o; try { o = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(bytes)); } catch { return null; }
            if (o == null) return null;
            var f = S(o, "format"); return f == VaultFormat ? "passcode" : f == Backup ? "password" : null;
        }
        // opens the file with what you typed, in memory only
        public static List<Entry> Read(byte[] bytes, string password)
        {
            var k = Kind(bytes); if (k == null) throw new FileProblem("That isn't a Hallow Authenticator backup - in Hallow Authenticator, Settings > Save a backup file makes one.");
            var o = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(bytes));
            var iter = N(o, "iter", 0); var kdf = S(o, "kdf");
            if (iter < 100000 || iter > 10000000 || (kdf.Length > 0 && kdf != "PBKDF2-SHA256")) throw new FileProblem("This backup has odd settings - it may be damaged.");
            if (string.IsNullOrEmpty(password)) throw new WrongPassword(k == "passcode" ? "Type the Authenticator passcode." : "Type the backup password.");
            Func<string, byte[]> b64 = key => { try { return Convert.FromBase64String(S(o, key)); } catch { throw new FileProblem("The backup is damaged."); } };
            var salt = b64("salt"); var iv = b64("iv"); var ct = b64("ct");
            if (salt.Length < 8 || iv.Length != Gcm.NonceSize || ct.Length < Gcm.TagSize + 1) throw new FileProblem("The backup is damaged.");
            var pw = Encoding.UTF8.GetBytes(password); byte[] kek, plain = null;
            try { using (var d = new Rfc2898DeriveBytes(pw, salt, (int)iter, HashAlgorithmName.SHA256)) kek = d.GetBytes(32); } finally { Gcm.Wipe(pw); }
            Func<byte[], byte[], byte[], string, byte[]> open = (key, nonce, c, aad) => Gcm.DecryptRaw(key, nonce, c.Take(c.Length - Gcm.TagSize).ToArray(), c.Skip(c.Length - Gcm.TagSize).ToArray(), Encoding.UTF8.GetBytes(aad));
            try
            {
                if (k == "passcode")
                {
                    var wiv = b64("wiv"); var wct = b64("wct"); if (wiv.Length != Gcm.NonceSize || wct.Length < Gcm.TagSize + 1) throw new FileProblem("The backup is damaged.");
                    byte[] dek; try { dek = open(kek, wiv, wct, "HallowAuthDEK1"); } catch (AuthFailedException) { throw new WrongPassword("Wrong passcode for this backup - it needs the passcode Hallow Authenticator had when it was made."); }
                    try { try { plain = open(dek, iv, ct, VaultFormat); } catch (AuthFailedException) { throw new FileProblem("The backup is damaged."); } }
                    finally { Gcm.Wipe(dek); }
                }
                else { try { plain = open(kek, iv, ct, Backup); } catch (AuthFailedException) { throw new WrongPassword("Wrong backup password (or the file is damaged)."); } }
            }
            finally { Gcm.Wipe(kek); }
            try
            {
                Dictionary<string, object> d; try { d = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(plain)); } catch { d = null; }
                if (d == null) throw new FileProblem("The backup is damaged.");
                object eo; var list = d.TryGetValue("entries", out eo) ? eo as System.Collections.ArrayList : null;
                if (list == null) throw new FileProblem("The backup has no accounts.");
                if (list.Count > MaxEntries) throw new FileProblem("That backup holds more accounts than Hallow Keys takes at once (" + MaxEntries + ").");
                return list.OfType<Dictionary<string, object>>().Select(ToEntry).ToList();
            }
            finally { Gcm.Wipe(plain); }
        }
        static string Cut(string s, int n) { s = (s ?? "").Trim(); return s.Length > n ? s.Substring(0, n) : s; }
        static Entry ToEntry(Dictionary<string, object> m)
        {
            var t = S(m, "type").ToLowerInvariant(); var sf = S(m, "secretFormat"); var al = S(m, "algo").ToUpperInvariant().Replace("-", "");
            var notes = S(m, "notes"); if (notes.Length > 20000) notes = notes.Substring(0, 20000);
            return new Entry { Type = t.Length > 0 ? t : "totp", Issuer = Cut(S(m, "issuer"), 80), Label = Cut(S(m, "label"), 120), Secret = S(m, "secret").Trim(), SecretFormat = sf.Length > 0 ? sf : "base32",
                Algo = al.Length > 0 ? al : "SHA1", Digits = (int)N(m, "digits", 6), Period = (int)N(m, "period", 30), Counter = N(m, "counter", 0), Notes = notes };
        }

        // why Hallow Keys can't show this code (null = it can): 6- or 8-digit time-based codes, as Totp does
        public static string CantWhy(Entry e)
        {
            if (e.Why != null) return e.Why;
            if (e.Type == "steam") return "Steam Guard codes stay in Hallow Authenticator - Hallow Keys doesn't make them.";
            if (e.Type == "hotp") return "Counter-based (HOTP) codes stay in Hallow Authenticator - Hallow Keys only shows time-based codes.";
            if (e.Type != "totp") return "Hallow Keys can't show this kind of code.";
            if (e.SecretFormat != "base32") return "This code's key isn't one Hallow Keys can read.";
            if (e.Digits != 6 && e.Digits != 8) return e.Digits + "-digit codes stay in Hallow Authenticator - Hallow Keys shows 6- or 8-digit codes.";
            if (Spec(e) == null) return "This code's settings aren't ones Hallow Keys can show.";
            return null;
        }
        public static string Uri(Entry e) { return Codes225.Link(e.Issuer, e.Label, e.Secret, e.Algo, e.Digits, e.Period); }
        public static Totp.Spec Spec(Entry e) { if (e.Type != "totp" || e.SecretFormat != "base32") return null; var s = Totp.Parse(Uri(e)); return s != null && s.Secret.Length >= 5 ? s : null; }

        // ---- the plan: each code matched to a login (or a new 2FA code item)
        public enum State { Into, New, Replace, Already, Duplicate, Cant }
        public class Row
        {
            public int Index; public Entry Entry; public State State; public string TargetId, Url, Why; public List<string> Candidates = new List<string>(); public bool On;
            public override string ToString() { return "Row(" + Index + ", " + Entry.Name + ", " + State + ", " + TargetId + ")"; }
        }
        static string KeyOf(string s) { return string.Join(" ", Brands.Words(s)); }
        static string Low(string s) { return (s ?? "").Trim().ToLowerInvariant(); }
        static string T(Item i) { return i.Title.Length > 0 ? i.Title : "Untitled"; }
        // the site a code is for: what the Fix-missing-websites suggestions make of its issuer (and account), when at least Likely
        public static SiteGuess SiteGuessFor(Entry e, IEnumerable<Item> all)
        {
            var pseudo = new Item { Id = "auth-import", Type = "login", Title = e.Issuer.Length > 0 ? e.Issuer : e.Label, Username = e.Issuer.Length == 0 ? "" : e.Label };
            var g = SiteSuggest.Guesses(pseudo, SiteSuggest.MakeIndex(all)).FirstOrDefault();
            return g != null && g.Score >= SiteSuggest.Likely && g.Kind != "related" && g.Kind != "email" ? g : null;
        }
        // Keys' rules (QrScan.Candidates for a scanned code): the logins for the code's site (same registrable domain; a login without a website
        // whose own best guess is that site counts too) and logins titled like the issuer; the one whose username is the code's account first, then
        // the ones saved for that site, then by title. A key already anywhere in the vault is "already there"; a login with another key is "replace".
        public static List<Row> Plan(List<Entry> entries, List<Item> items)
        {
            var live = items.Where(i => i.Deleted == null && i.Type == "login" && PhoneChanges.Editable(i)).ToList();
            var ix = SiteSuggest.MakeIndex(items);
            var guessOf = new Dictionary<string, string>();
            Func<Item, string> ownSite = it =>
            {
                var h = it.Host; if (h != null) return Domain.Registrable(h);
                string s; if (!guessOf.TryGetValue(it.Id, out s)) { var g = SiteSuggest.Best(it, ix); guessOf[it.Id] = s = g != null && g.Score >= SiteSuggest.Likely ? g.Site : null; }
                return s;
            };
            var rows = new List<Row>(); var seen = new List<Totp.Spec>(); var taken = new HashSet<string>();
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                var cant = CantWhy(e); if (cant != null) { rows.Add(new Row { Index = i, Entry = e, State = State.Cant, Why = cant }); continue; }
                var sp = Spec(e);
                if (seen.Any(x => Codes225.SameKey(x, sp))) { rows.Add(new Row { Index = i, Entry = e, State = State.Duplicate, Why = "The same code is in the file twice - added once." }); continue; }
                seen.Add(sp);
                var holder = Codes225.Holder(items, sp);
                if (holder != null) { rows.Add(new Row { Index = i, Entry = e, State = State.Already, TargetId = holder.Id, Candidates = { holder.Id }, Why = "Already in \"" + T(holder) + "\" in Hallow Keys." }); continue; }
                var g = SiteGuessFor(e, items); var site = g == null ? null : g.Site; var acct = Low(e.Label); var ik = KeyOf(e.Issuer);
                var cands = live.Where(l => (site != null && string.Equals(ownSite(l), site, StringComparison.OrdinalIgnoreCase)) || (ik.Length > 0 && KeyOf(l.Title) == ik))
                    .OrderByDescending(l => acct.Length > 0 && Low(l.Username) == acct)
                    .ThenByDescending(l => site != null && l.Host != null && string.Equals(Domain.Registrable(l.Host), site, StringComparison.OrdinalIgnoreCase))
                    .ThenBy(l => l.Title.ToLowerInvariant(), StringComparer.Ordinal).Take(20).ToList();
                var free = cands.Where(c => !taken.Contains(c.Id)).ToList();
                var pick = free.FirstOrDefault(l => acct.Length > 0 && Low(l.Username) == acct);
                if (pick == null && free.Count == 1) { var only = free[0]; if (acct.Length == 0 || Low(only.Username).Length == 0 || (cands.Count == 1 && Low(only.Username) == acct)) pick = only; }
                var ids = cands.Select(c => c.Id).ToList();
                if (pick == null)
                {
                    var why = cands.Count == 0 ? (g != null ? "A 2FA code on its own (for " + g.Site + ")." : "A 2FA code on its own.")
                        : "A 2FA code on its own - " + cands.Count + " login" + (cands.Count == 1 ? "" : "s") + " for this site, none with this username. Pick one instead.";
                    rows.Add(new Row { Index = i, Entry = e, State = State.New, Candidates = ids, Url = g == null ? null : g.Url, Why = why, On = true }); continue;
                }
                taken.Add(pick.Id);
                var has = Codes225.KeysOf(pick).Count > 0;
                rows.Add(has ? new Row { Index = i, Entry = e, State = State.Replace, TargetId = pick.Id, Candidates = ids, Url = g == null ? null : g.Url, Why = "\"" + T(pick) + "\" has a different 2FA key - tick to replace it (the old one is kept in the login).", On = false }
                    : new Row { Index = i, Entry = e, State = State.Into, TargetId = pick.Id, Candidates = ids, Url = g == null ? null : g.Url, Why = "Adds the 2FA code to \"" + T(pick) + "\".", On = true });
            }
            return rows;
        }
        // you picked another target for a row: a login among its candidates, or null = a 2FA code on its own
        public static Row Retarget(Row r, string targetId, List<Item> items)
        {
            if (r.State == State.Cant || r.State == State.Duplicate || r.State == State.Already) return r;
            var t = targetId == null ? null : items.FirstOrDefault(i => i.Id == targetId && i.Deleted == null && i.Type == "login");
            var c = new Row { Index = r.Index, Entry = r.Entry, Candidates = r.Candidates, Url = r.Url };
            if (t == null) { c.State = State.New; c.Why = r.Url != null ? "A 2FA code on its own (for " + (Domain.Registrable(Domain.HostOf(r.Url)) ?? r.Url) + ")." : "A 2FA code on its own."; c.On = true; return c; }
            var has = Codes225.KeysOf(t).Count > 0; c.TargetId = t.Id;
            if (has) { c.State = State.Replace; c.Why = "\"" + T(t) + "\" has a different 2FA key - tick to replace it (the old one is kept in the login)."; c.On = false; }
            else { c.State = State.Into; c.Why = "Adds the 2FA code to \"" + T(t) + "\"."; c.On = true; }
            return c;
        }
        public static bool CanTick(Row r) { return r.State == State.Into || r.State == State.New || r.State == State.Replace; }

        // the ticked rows into the vault (one save by the caller): returns (into logins, new 2FA code items, replaced)
        public class Result { public int Into, New, Replaced; public List<Item> Touched = new List<Item>(); }
        public static Result Apply(VaultData d, List<Row> rows, string vaultId, DateTime now)
        {
            var res = new Result();
            foreach (var r in rows.Where(x => x.On && CanTick(x)))
            {
                var e = r.Entry; var link = Uri(e); var sp = Totp.Parse(link); if (sp == null) continue;
                if (Codes225.Holder(d.Items, sp) != null) continue;   // came in since the plan was made
                if (r.State == State.New)
                {
                    var it = Codes225.NewCode(e.Name.Length > 0 ? e.Name : "2FA code", e.Label, link, r.Url ?? "", e.Notes);
                    it.Created = it.Updated = now; Vaults.Put(it, vaultId); d.Items.Add(it); res.New++; res.Touched.Add(it); continue;
                }
                var cur = d.Items.FirstOrDefault(i => i.Id == r.TargetId && i.Deleted == null && i.Type == "login"); if (cur == null) continue;
                if (Totp.Parse(cur.Totp) != null)
                {
                    if (r.State != State.Replace) continue;
                    cur.Fields.Add(new CustomField { Label = "Old 2FA key (replaced " + now.ToString("d MMM yyyy") + ")", Kind = "totp", Value = cur.Totp });   // kept, never lost
                    res.Replaced++;
                }
                else res.Into++;
                cur.Totp = link;
                var n = e.Notes.Trim();
                if (n.Length > 0 && cur.Notes.IndexOf(n, StringComparison.Ordinal) < 0) cur.Notes = (cur.Notes.Trim().Length == 0 ? "" : cur.Notes.TrimEnd() + "\n\n") + "From Hallow Authenticator:\n" + n;
                cur.Updated = now; res.Touched.Add(cur);
            }
            return res;
        }
    }

    // ---- v2.25: "match" says which saved website matched each login (Hallow Browser 1.28.3 shows "<title> - saved for <host>" when it isn't the
    // title's site): Keys only ever matches a login by a website saved in it, so a login titled "microsoft.com" offered on chatgpt.com has
    // chatgpt.com (or another *.chatgpt.com address) saved as one of its websites - this tells you which.
    public partial class NativeServer
    {
        public static string MatchedHost(Item i, string pageUrl, string pageHost)
        {
            var hit = i.Urls.Where(u => Domain.Matches(u, pageUrl)).Select(Domain.HostOf).Where(h => h != null).ToList();
            return hit.FirstOrDefault(h => h == pageHost) ?? hit.FirstOrDefault() ?? "";
        }
    }

    // ---- v2.25: adding a website to a login that already has websites for another site is always said out loud
    public static class SiteNote225
    {
        // the registrable domains of a login's websites ("microsoft.com"), in order
        public static List<string> Sites(Item it) { return it == null ? new List<string>() : it.Urls.Select(Domain.HostOf).Where(h => h != null).Select(Domain.Registrable).Where(s => s != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); }
        // "Add chatgpt.com to your microsoft.com login?" when the new site isn't one the login already has (null when it is, or the login has none)
        public static string Different(Item it, string url)
        {
            var h = Domain.HostOf(url); var site = h == null ? null : Domain.Registrable(h); if (site == null) return null;
            var have = Sites(it); if (have.Count == 0 || have.Any(s => string.Equals(s, site, StringComparison.OrdinalIgnoreCase))) return null;
            return "Add " + site + " to your " + string.Join(" / ", have.Take(2)) + " login?";
        }
        // the sites a merge would add to the kept login that are new to it (another registrable domain)
        public static List<string> Added(Item keep, IEnumerable<Item> others)
        {
            var have = new HashSet<string>(Sites(keep), StringComparer.OrdinalIgnoreCase); var o = new List<string>();
            foreach (var x in others ?? new Item[0]) foreach (var s in Sites(x)) if (have.Add(s)) o.Add(s);
            return o;
        }
    }
}
