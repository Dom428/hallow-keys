// Hallow Keys 2.21 - one outbox file per phone, for cloud apps that only let Android apps open single files (OneDrive's and Google Drive's
// Android apps can't hand out a folder, so Hallow Keys for Android 1.3 couldn't make phone-changes\<phone>\<n>.hkchange files there).
// This PC makes an empty outbox in the sync folder (Set up a phone; since 2.26.4 also by itself - see EnsureAuto); the phone picks that one file once (with read + write access) and from
// then on rewrites the whole file with every change it hasn't seen applied yet - the same sealed v2 records as 2.20, one after the other.
// This PC reads every outbox during sync and applies the records exactly as 2.20 applies the files in phone-changes (PhoneSync220.cs);
// it NEVER rewrites, renames or deletes an outbox a phone has claimed - the phone owns it and drops records once a synced vault's
// PhoneDevices says they were handled.
//
// The file (UTF-8):   HKOUTBOX 1 <body length in bytes> <SHA-256 of the body, hex>\n<body>
//   body  {"kind":"hallow-keys-phone-outbox","v":1,"vault":<vault id hex>,"dev":<the phone's id, or "" = waiting for a phone>,"at":<ms UTC>,
//          "records":["<a sealed 2.20 record, its JSON as text>", ...]}
// The header's length and hash let a reader tell a half-synced file (too short / wrong hash: "still syncing", tried again next round) from a
// good one, and let a phone whose cloud app doesn't truncate on write leave old bytes after the body (they're ignored). Records are checked
// one by one; a bad record is set aside (a copy in phone-quarantine) and never applied, the rest still apply. Cloud conflict copies of an
// outbox ("... (1).hkoutbox", "...-DESKTOP-ABC.hkoutbox") are read too: records are grouped by the phone that wrote them and the same number is
// only used once. Nothing in the header is secret: the records are sealed with the vault's change key and hold the phone's id, number and time
// in their AAD, so a file can't move records to another phone or vault.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowKeys
{
    public static class PhoneOutbox
    {
        public const string Ext = ".hkoutbox", BaseName = "Hallow Keys phone outbox", Kind = "hallow-keys-phone-outbox", Magic = "HKOUTBOX";
        public const int MaxBytes = 16 * 1024 * 1024, MaxRecords = 1000, MaxFiles = 30;
        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = MaxBytes * 2, RecursionLimit = 10 };

        public class Parsed { public string Vault = "", Dev = ""; public long At; public List<byte[]> Records = new List<byte[]>(); }
        public class Bad : Exception { public bool Incomplete; public Bad(string m, bool incomplete) : base(m) { Incomplete = incomplete; } }

        // ---- the format (the phone's OutboxFile.kt makes the same bytes)
        public static byte[] Build(string vaultHex, string dev, long atMs, IEnumerable<byte[]> records)
        {
            var body = new Dictionary<string, object> { { "kind", Kind }, { "v", 1 }, { "vault", vaultHex }, { "dev", dev ?? "" }, { "at", atMs },
                { "records", (records ?? new byte[0][]).Select(r => (object)Encoding.UTF8.GetString(r)).ToList() } };
            var b = Encoding.UTF8.GetBytes(js.Serialize(body));
            var head = Encoding.ASCII.GetBytes(Magic + " 1 " + b.Length + " " + Hex(Sha(b)) + "\n");
            return head.Concat(b).ToArray();
        }
        public static Parsed Parse(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) throw new Bad("empty", true);
            int nl = Array.IndexOf(bytes, (byte)'\n', 0, Math.Min(bytes.Length, 120));
            if (nl < 0)
            {
                // only the start of a header (half-synced) - or something else altogether
                var start = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, Magic.Length));
                bool partial = bytes.Length < 120 && Magic.StartsWith(start, StringComparison.Ordinal) || (bytes.Length < 120 && start == Magic);
                throw new Bad(partial ? "still syncing" : "not an outbox", partial);
            }
            var head = Encoding.ASCII.GetString(bytes, 0, nl).Split(' ');
            if (head.Length != 4 || head[0] != Magic) throw new Bad("not an outbox", false);
            if (head[1] != "1") throw new Bad("from a newer Hallow Keys for Android", false);
            int len; if (!int.TryParse(head[2], out len) || len < 2 || len > MaxBytes || head[3].Length != 64) throw new Bad("damaged", false);
            if (bytes.Length - nl - 1 < len) throw new Bad("still syncing", true);   // shorter than its header says: half-synced
            var body = new byte[len]; Buffer.BlockCopy(bytes, nl + 1, body, 0, len);   // anything after the body is ignored
            if (Hex(Sha(body)) != head[3]) throw new Bad("still syncing or damaged", true);
            Dictionary<string, object> o;
            try { o = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(body)); } catch { throw new Bad("damaged", false); }
            if (o == null || Str(o, "kind") != Kind) throw new Bad("not an outbox", false);
            object v; if (!o.TryGetValue("v", out v) || !(v is int) || (int)v != 1) throw new Bad("from a newer Hallow Keys for Android", false);
            var p = new Parsed { Vault = Str(o, "vault"), Dev = Str(o, "dev") };
            object at; if (o.TryGetValue("at", out at)) { if (at is int) p.At = (int)at; else if (at is long) p.At = (long)at; else if (at is decimal) p.At = (long)(decimal)at; }
            if (p.Dev.Length > 0 && !IsHex32(p.Dev)) throw new Bad("damaged", false);
            object rs; var list = o.TryGetValue("records", out rs) ? rs as System.Collections.ArrayList : null;
            if (list == null || list.Count > MaxRecords) throw new Bad("damaged", false);
            foreach (var r in list) { var s = r as string; if (s == null) throw new Bad("damaged", false); p.Records.Add(Encoding.UTF8.GetBytes(s)); }
            return p;
        }

        // ---- what this PC found in the sync folder in its last round (Settings > Sync shows it; the window never reads the folder itself)
        public class Status { public string File = "", Dev = "", State = ""; public int Records; public long At; public long Size; public List<long> Seqs = new List<long>(); }
        public static List<Status> Last = new List<Status>();

        // every outbox in the sync folder (the main names and cloud conflict copies alike), parsed; State = ok / waiting / incomplete / bad / other vault
        public static List<Tuple<Status, Parsed>> Read(string folder, string vaultHex)
        {
            var res = new List<Tuple<Status, Parsed>>();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return res;
            string[] files; try { files = Directory.GetFiles(folder, "*" + Ext); } catch { return res; }
            foreach (var f in files.Where(x => x.EndsWith(Ext, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Take(MaxFiles))
            {
                var st = new Status { File = Path.GetFileName(f) };
                Parsed p = null;
                try
                {
                    var len = new FileInfo(f).Length; st.Size = len;
                    if (len > MaxBytes + 200) { st.State = "bad"; res.Add(Tuple.Create(st, (Parsed)null)); continue; }
                    byte[] b; try { b = File.ReadAllBytes(f); } catch (IOException) { st.State = "incomplete"; res.Add(Tuple.Create(st, (Parsed)null)); continue; }   // the cloud client is still writing it
                    p = Parse(b);
                    st.Dev = p.Dev; st.At = p.At; st.Records = p.Records.Count;
                    foreach (var r in p.Records) st.Seqs.Add(SeqOf(r));
                    st.State = p.Vault != vaultHex ? "other vault" : p.Dev.Length == 0 ? "waiting" : "ok";
                    if (st.State != "ok") p = null;
                }
                catch (Bad e) { st.State = e.Incomplete ? "incomplete" : "bad"; p = null; }
                catch (Exception) { st.State = "incomplete"; p = null; }
                res.Add(Tuple.Create(st, p));
            }
            return res;
        }

        // ---- Set up a phone: an empty outbox waiting for a phone - the one already there, or a new one (never over an existing file)
        public static string NameFor(int n) { return BaseName + (n <= 1 ? "" : " " + n) + Ext; }
        public static string EnsureFree(string folder, byte[] vaultId) { bool made; return EnsureFree(folder, vaultId, out made); }
        public static string EnsureFree(string folder, byte[] vaultId, out bool made)
        {
            made = false;
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder) || vaultId == null) return null;
            var hex = Hex(vaultId);
            foreach (var t in Read(folder, hex)) if (t.Item1.State == "waiting" && IsOurName(t.Item1.File)) return t.Item1.File;
            for (int n = 1; n <= MaxFiles; n++)
            {
                var path = Path.Combine(folder, NameFor(n));
                if (File.Exists(path)) continue;
                try
                {
                    using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    { var b = Build(hex, "", NowMs(), null); fs.Write(b, 0, b.Length); }
                    made = true;
                    return Path.GetFileName(path);
                }
                catch (IOException) { continue; }   // made by someone else in between: try the next name
                catch (Exception) { return null; }
            }
            return null;
        }

        // ---- 2.26.4: a phone always has an outbox to pick. The phone's "Pick the outbox file" had nothing right to pick when this PC had never
        // opened Set up a phone (only vault.hkvault was there, and picking that gave an error). So at unlock, after every sync round and after
        // Move sync, this PC makes one waiting outbox - but only when the folder has no outbox for this vault at all: none waiting, none a phone
        // has claimed, none still syncing (it could be a phone's, half-arrived). A phone's outbox and cloud conflict copies are never touched;
        // a second outbox for another phone is made only when asked (Settings > Sync > Make a new outbox file, or Set up a phone).
        // Why an unused one is harmless: it holds this vault's id (already readable in vault.hkvault's header), no phone, no records - nothing
        // secret, nothing this PC ever applies; a phone that picks it can only write records sealed with this vault's change key.
        // fresh = PhoneOutbox.Last was read in this round (changes from the phone are on), so the folder isn't read twice. Returns the file made, or null.
        public static string EnsureAuto(string folder, byte[] vaultId, bool fresh)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder) || vaultId == null) return null;
            var seen = fresh ? Last : null;
            if (seen == null) { seen = Read(folder, Hex(vaultId)).Select(t => t.Item1).ToList(); Last = seen; }
            if (seen.Any(x => x.State == "waiting" || x.State == "ok" || x.State == "incomplete")) return null;
            bool made; var name = EnsureFree(folder, vaultId, out made);
            if (name != null) Last = seen.Where(x => !string.Equals(x.File, name, StringComparison.OrdinalIgnoreCase)).Concat(new[] { new Status { File = name, State = "waiting", At = NowMs() } }).ToList();
            return made ? name : null;
        }
        // Settings > Sync > Make a new outbox file (for another phone): the one already waiting, or a new one; Last read again afterwards
        public static string MakeForAnotherPhone(string folder, byte[] vaultId, out bool made)
        {
            var name = EnsureFree(folder, vaultId, out made);
            try { if (vaultId != null && !string.IsNullOrEmpty(folder) && Directory.Exists(folder)) Last = Read(folder, Hex(vaultId)).Select(t => t.Item1).ToList(); } catch { }
            return name;
        }
        // "Hallow Keys phone outbox.hkoutbox" / "... 2.hkoutbox" (not a cloud conflict copy of one)
        static bool IsOurName(string n)
        {
            if (!n.StartsWith(BaseName, StringComparison.OrdinalIgnoreCase) || !n.EndsWith(Ext, StringComparison.OrdinalIgnoreCase)) return false;
            var mid = n.Substring(BaseName.Length, n.Length - BaseName.Length - Ext.Length).Trim();
            int k; return mid.Length == 0 || (int.TryParse(mid, out k) && k > 1);
        }

        // a record's number as its envelope says (unchecked - only for "N waiting" in Settings; applying checks the seal)
        static long SeqOf(byte[] rec)
        {
            try { var o = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(rec)); object s; return o != null && o.TryGetValue("seq", out s) ? Convert.ToInt64(s) : 0; }
            catch { return 0; }
        }
        static string Str(Dictionary<string, object> m, string k) { object o; return m.TryGetValue(k, out o) && o is string ? (string)o : ""; }
        static byte[] Sha(byte[] b) { using (var s = SHA256.Create()) return s.ComputeHash(b); }
        public static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }
        static bool IsHex32(string s) { return s != null && s.Length == 32 && s.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')); }
        static long NowMs() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }
        public static string ShaHex(byte[] b) { return Hex(Sha(b)); }
    }
}
