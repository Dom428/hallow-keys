// Hallow Keys 2.20 - changes from Hallow Keys for Android (1.3+) through the sync folder. The phone NEVER writes vault.hkvault: it writes
// one sealed change record per change into <sync folder>\phone-changes\<phone's device id>\<seq>.hkchange, and Hallow Keys on a PC, during
// its normal sync, reads them, checks them and applies them with 2.0's own sync rules, then saves and syncs the vault as usual.
//
// A record (all of it made up by the phone, checked here before anything changes):
//   outer JSON  {"v":2,"kind":"hallow-keys-phone-change","vault":<vault id, hex>,"dev":<phone id, 32 hex>,"seq":<1, 2, 3...>,"ts":<ms UTC>,
//                "iv":<12 bytes, base64>,"ct":<ciphertext + 16-byte tag, base64>}
//   sealed with AES-256-GCM under K = HKDF-SHA256(the vault's data key, salt = the vault id, info = "HallowKeys phone changes v1"), so only
//   someone who can open the vault can write one; AAD = "HallowKeysPhoneChange2|" + vault + "|" + dev + "|" + seq + "|" + ts, so the vault,
//   the phone, the order and the time can't be changed or moved to another phone's folder without the record failing to open.
//   inside      {"op":"add"|"edit"|"trash"|"restore","id":<item id>,"base":<the version vector the phone saw>,"name":<phone name>,
//                "type":<item type>,"item":{<every field the phone shows and may change>}}
// Applying: the phone is a device of its own in the version vectors. The PC builds the phone's version of the item (its current copy with the
// phone's fields put in, password history kept the way the PC keeps it) stamped Vv = base + 1 for the phone, Time = the record's time, and
// merges it with SyncMerge - so a change the PC hadn't seen wins, a change made on a PC at the same time gives a "(conflict copy from
// <phone>)", an edit beats a delete. Records are applied in sequence order per phone; the last applied sequence number of each phone is kept
// inside the vault (PhoneDevices, synced), so a replayed, copied-back or re-ordered record is never applied twice - by this PC or another.
// A missing number is waited for (an hour), then skipped and reported so the phone sends that change again with a new number.
// Records are deleted from the folder only after a vault that contains them has been written there (a crash in between: they're seen as
// already applied next time). Anything that doesn't open, is for another vault or phone, is too big or isn't valid is moved to this PC's
// phone-quarantine folder, never applied, and counted quietly in Settings > Sync. The PC writes a sealed receipt back for the phone
// (receipt.hkreceipt: the last applied number, what was refused and why, what was skipped) so the phone can show it and resend.
// 2.21: the same records can also arrive inside a phone's outbox file (PhoneOutbox221.cs - for cloud apps that only let the phone open single
// files). They are gathered with phone-changes per phone, the same number is used once, and the outbox file itself is never changed: a bad
// record in it is copied (once) to phone-quarantine instead of moved.
// 2.24 (with Hallow Keys for Android 1.8): "add" takes every kind of item the PC has except SSH keys and crypto wallets (the kind's own fields
// as {id, key, value}); "add" and "edit" may carry fields of your own ({id, label, kind, value} - a new 32-hex id) and rename yours; a new op
// "notsite" ({"on": true / false}) changes the vault's shared "Not a website" list (Phone224.cs). Older PCs refuse all of these with a
// reason (an unknown kind, op or field) - nothing is half applied - and the phone checks the vault's Pcs list before it offers them.
// 2.31: "nothere" ({"site", "on", "t", "dev"}) - "Not on this site / app" for one login and one site or app (Phone231.cs, PhoneLevel 5).
// 2.33: "folderstyle" ({"name", "color", "icon"}) - a folder's colour and icon; "order" on an edit - your own fields' order (Phone233.cs, PhoneLevel 6).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowKeys
{
    // a phone that has sent changes (inside the vault, synced, merged by the highest number)
    [DataContract] public class PhoneDevice : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Id = "";
        [DataMember] public string Name = "";
        [DataMember] public long Seq;                    // the last record applied (or refused / skipped) from this phone
        [DataMember] public long Applied;                // UTC ticks of the last record applied
        [DataMember] public int Count;                   // changes applied in all
        [DataMember(EmitDefaultValue = false)] public List<string> Rejected;   // "seq|why" for records that opened but weren't valid (the newest 20)
        [DataMember(EmitDefaultValue = false)] public List<long> Skipped;      // numbers that never arrived and were skipped (the newest 50)
        [OnDeserialized] void Fix(StreamingContext c) { if (Id == null) Id = ""; if (Name == null) Name = ""; }
        public PhoneDevice Clone() { return new PhoneDevice { Id = Id, Name = Name, Seq = Seq, Applied = Applied, Count = Count, Rejected = Rejected == null ? null : Rejected.ToList(), Skipped = Skipped == null ? null : Skipped.ToList(), ExtensionData = ExtensionData }; }
    }

    public static class PhoneChanges
    {
        public const string FolderName = "phone-changes", Ext = ".hkchange", ReceiptName = "receipt.hkreceipt";
        public const string Purpose = "HallowKeys phone changes v1", Aad = "HallowKeysPhoneChange2", ReceiptAad = "HallowKeysPhoneReceipt1";
        public const int MaxBytes = 512 * 1024, MaxFilesPerPhone = 200, MaxPhones = 20;
        public static readonly string[] AddTypes = { "login", "note", "card", "identity" };
        // v2.24: every kind the PC has, except passkeys (their own checked path), SSH keys and crypto wallets (still changed on the PC only)
        public static readonly string[] AddTypes224 = ItemTypes.All.Select(t => t.Id).Where(t => t != "passkey" && t != "sshkey" && t != "wallet").ToArray();
        public static bool On = true;                                  // Settings > Sync > "Changes from your phone" (the window sets it)
        public static TimeSpan GapWait = TimeSpan.FromHours(1);        // how long a missing number (or an item this PC hasn't got yet) is waited for
        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024, RecursionLimit = 20 };
        static readonly Dictionary<string, DateTime> waiting = new Dictionary<string, DateTime>();   // "dev|seq" -> first seen waiting (this PC, this run)
        public static void ResetWaiting() { lock (waiting) waiting.Clear(); }
        public static string QuarantineDir { get { return Path.Combine(KeysSettings.Dir, "phone-quarantine"); } }
        public static bool Editable(Item i) { return i != null && i.Type != "passkey" && i.Type != "wallet" && i.Type != "sshkey"; }

        public static byte[] Key(byte[] dataKey, byte[] vaultId) { return Hkdf.Derive(dataKey, vaultId, Encoding.ASCII.GetBytes(Purpose), 32); }
        static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }
        static bool IsHex32(string s) { return s != null && s.Length == 32 && s.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')); }
        static string RecordAad(string vault, string dev, long seq, long ts) { return Aad + "|" + vault + "|" + dev + "|" + seq + "|" + ts; }

        // ---- one record
        public class Record
        {
            public string Vault = "", Dev = "", Name = "", Op = "", Id = "", Base = "", Type = "", File = "";
            public long Seq, Ts;
            public Dictionary<string, object> Item;
            public byte[] Raw;            // v2.21: the record's bytes (a record from an outbox file is set aside as a copy - the phone owns the file)
            public bool InOutbox, Damaged;
            public DateTime When { get { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Ts); } }
        }
        public class Refused : Exception { public bool Authentic; public long Seq; public Refused(string m, bool authentic, long seq) : base(m) { Authentic = authentic; Seq = seq; } }
        static long Num(object o)
        {
            if (o is int) return (int)o; if (o is long) return (long)o;
            if (o is decimal) { var d = (decimal)o; if (d == Math.Floor(d) && d >= long.MinValue && d <= long.MaxValue) return (long)d; }
            throw new FormatException();
        }
        static string Str(Dictionary<string, object> m, string k) { object o; return m != null && m.TryGetValue(k, out o) && o != null ? o as string ?? "" : ""; }

        // seals a record (the phone's side, and the tests')
        public static byte[] Seal(byte[] key, string vaultHex, string dev, long seq, long ts, Dictionary<string, object> inner)
        {
            var aad = Encoding.UTF8.GetBytes(RecordAad(vaultHex, dev, seq, ts));
            var iv = Rng.Bytes(Gcm.NonceSize); byte[] c, t;
            var plain = Encoding.UTF8.GetBytes(js.Serialize(inner));
            try { Gcm.EncryptRaw(key, iv, plain, aad, out c, out t); } finally { Gcm.Wipe(plain); }
            var outer = new Dictionary<string, object> { { "v", 2 }, { "kind", "hallow-keys-phone-change" }, { "vault", vaultHex }, { "dev", dev }, { "seq", seq }, { "ts", ts }, { "iv", Convert.ToBase64String(iv) }, { "ct", Convert.ToBase64String(c.Concat(t).ToArray()) } };
            return Encoding.UTF8.GetBytes(js.Serialize(outer));
        }
        // opens and checks a record's envelope: it must be for this vault and this phone folder, and open with the key
        public static Record Open(byte[] bytes, byte[] key, string vaultHex, string folderDev)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > MaxBytes) throw new Refused("too big or empty", false, 0);
            Dictionary<string, object> o;
            try { o = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(bytes)); } catch { throw new Refused("not a change record", false, 0); }
            if (o == null) throw new Refused("not a change record", false, 0);
            long v, seq, ts; byte[] iv, ct;
            try { v = Num(o["v"]); seq = Num(o["seq"]); ts = Num(o["ts"]); iv = Convert.FromBase64String(Str(o, "iv")); ct = Convert.FromBase64String(Str(o, "ct")); }
            catch { throw new Refused("not a change record", false, 0); }
            if (v != 2 || Str(o, "kind") != "hallow-keys-phone-change") throw new Refused("not a change record (or from a newer Hallow Keys for Android)", false, 0);
            var vault = Str(o, "vault"); var dev = Str(o, "dev");
            if (vault != vaultHex) throw new Refused("for a different vault", false, 0);
            if (!IsHex32(dev) || dev != folderDev) throw new Refused("in another phone's folder", false, 0);
            if (seq < 1 || seq > 1000000000000L || ts < 0 || ts > 253402300799000L || iv.Length != Gcm.NonceSize || ct.Length < Gcm.TagSize + 2) throw new Refused("damaged", false, 0);
            byte[] plain;
            try { plain = Gcm.DecryptRaw(key, iv, ct.Take(ct.Length - Gcm.TagSize).ToArray(), ct.Skip(ct.Length - Gcm.TagSize).ToArray(), Encoding.UTF8.GetBytes(RecordAad(vault, dev, seq, ts))); }
            catch { throw new Refused("didn't open with this vault's key (changed on the way, or not made by your phone)", false, 0); }
            Dictionary<string, object> m;
            try { m = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(plain)); } catch { throw new Refused("damaged inside", true, seq); }
            finally { Gcm.Wipe(plain); }
            if (m == null) throw new Refused("damaged inside", true, seq);
            var r = new Record { Vault = vault, Dev = dev, Seq = seq, Ts = ts, Op = Str(m, "op"), Id = Str(m, "id"), Base = Str(m, "base"), Name = Str(m, "name").Trim(), Type = Str(m, "type") };
            r.Item = m.ContainsKey("item") ? m["item"] as Dictionary<string, object> : null;
            if (r.Name.Length == 0 || r.Name.Length > 60 || r.Name.Any(c => c < 32)) r.Name = "your phone";
            return r;
        }

        // ---- checking the fields of a change (null = fine)
        static readonly string[] Keys = { "title", "folder", "vault", "fav", "tags", "user", "pw", "urls", "totp", "notes", "cardHolder", "cardNumber", "expiry", "cvc", "pin", "name", "email", "phone", "address", "city", "postCode", "country", "fields", "photos", "order" };   // v2.29: "photos" (Wallet229.cs); v2.33: "order" (Phone233.cs)
        static readonly string[] Multi = { "notes", "address" };
        public static string Check(Record r, VaultData d, Item cur)
        {
            if (!IsHex32(r.Id)) return "The change names no item.";
            if (r.Base.Length > 4000 || (r.Base.Length > 0 && VersionVector.Format(VersionVector.Parse(r.Base)) != r.Base)) return "The change's version is damaged.";
            if (r.Op == "trash" || r.Op == "restore") return r.Item == null || r.Item.Count == 0 ? null : "A move to or from the trash carries no fields.";
            if (r.Op == "notsite")   // v2.24: "Not a website" / "Ask again" from the phone's Fix missing websites
            {
                if (r.Item == null || r.Item.Count != 1 || !r.Item.ContainsKey("on") || !(r.Item["on"] is bool)) return "A \"not a website\" change carries only on (true / false).";
                return cur == null ? "That item isn't on your PCs (any more)." : null;
            }
            if (r.Op == NotHere231.Op) return NotHere231.Check(r, d, cur);   // v2.31: "Not on this site / app" from the phone (Phone231.cs)
            if (r.Op == Phone233.FolderOp) return Phone233.CheckFolder(r);   // v2.33: a folder's colour and icon from the phone (Phone233.cs)
            if (r.Op != "add" && r.Op != "edit") return "Unknown change \"" + r.Op + "\".";
            var it = r.Item; if (it == null) return "The change has no item.";
            var type = r.Op == "add" ? r.Type : cur != null ? cur.Type : r.Type;
            if (r.Op == "add" && type == "passkey") return cur != null ? "That item is already in your vault." : CheckPasskey(it, d);   // v2.22
            if (r.Op == "add" && !AddTypes224.Contains(type)) return type == "sshkey" || type == "wallet" ? "SSH keys and crypto wallets are added on the PC." : "The phone can't add that kind of item.";
            if (r.Op == "edit" && cur != null && r.Type.Length > 0 && r.Type != cur.Type) return "The phone can't change what kind of item it is.";
            if (cur != null && !Editable(cur)) return "Passkeys, SSH keys and crypto wallets can only be changed on the PC.";
            foreach (var k in it.Keys) if (!Keys.Contains(k)) return "Unknown field \"" + k + "\".";
            foreach (var k in it.Keys)
            {
                if (k == "urls" || k == "fields" || k == "fav" || k == "tags" || k == "photos") continue;
                if (k == "order") { var oe = Phone233.CheckOrder(it[k], r.Op); if (oe != null) return oe; continue; }   // v2.33
                if (!(it[k] is string)) return "\"" + k + "\" isn't text.";
                var v = (string)it[k]; int max = k == "notes" ? 100000 : k == "title" ? 300 : k == "folder" ? 200 : 4000;
                if (v.Length > max) return "\"" + k + "\" is too long.";
                if (v.Any(c => c < 32 && !(Multi.Contains(k) && (c == '\n' || c == '\r' || c == '\t')))) return "\"" + k + "\" has control characters.";
            }
            if (it.ContainsKey("title") && Str(it, "title").Trim().Length == 0) return "The item needs a title.";
            if (r.Op == "add" && !it.ContainsKey("title")) return "The new item needs a title.";
            if (it.ContainsKey("fav") && !(it["fav"] is bool)) return "\"fav\" isn't true / false.";
            if (it.ContainsKey("tags"))
            {
                var l = it["tags"] as ArrayList; if (l == null || l.Count > 50) return "Too many tags.";
                foreach (var t in l) { var s = t as string; if (s == null || s.Trim().Length == 0 || s.Length > 100 || s.Any(c => c < 32)) return "A tag isn't valid."; }
            }
            if (it.ContainsKey("urls"))
            {
                var l = it["urls"] as ArrayList; if (l == null || l.Count > 30) return "Too many web addresses.";
                foreach (var u in l) { var s = u as string; if (s == null || s.Length > 2000 || s.Any(c => c < 32) || (s.Trim().Length > 0 && Domain.Parse(s.Trim()) == null && !s.Trim().StartsWith("androidapp://", StringComparison.OrdinalIgnoreCase))) return "\"" + (s ?? "?") + "\" isn't a web address."; }
            }
            var totp = Str(it, "totp"); if (totp.Trim().Length > 0 && Totp.Parse(totp) == null) return "The 2FA key isn't valid.";
            if (it.ContainsKey("vault"))
            {
                var vid = Str(it, "vault"); var v = Vaults.All(d).FirstOrDefault(x => x.Id == (vid.Length == 0 ? Vaults.PersonalId : vid));
                if (v == null || v.Deleted) return "That vault doesn't exist (any more).";
            }
            if (type != "login" && (it.ContainsKey("user") || it.ContainsKey("pw") || it.ContainsKey("urls") || it.ContainsKey("totp"))) return "Login fields on an item that isn't a login.";
            if (type != "card" && (it.ContainsKey("cardHolder") || it.ContainsKey("cardNumber") || it.ContainsKey("expiry") || it.ContainsKey("cvc") || it.ContainsKey("pin"))) return "Card fields on an item that isn't a card.";
            if (type != "identity" && (it.ContainsKey("name") || it.ContainsKey("email") || it.ContainsKey("phone") || it.ContainsKey("address") || it.ContainsKey("city") || it.ContainsKey("postCode") || it.ContainsKey("country"))) return "Contact fields on an item that isn't contact info.";
            if (it.ContainsKey("fields"))
            {
                // 2.20: {id, value} changes a field the item has. v2.24: a field the item hasn't got yet - {id (new, 32 hex), key (a field of the
                // item's kind, on a new item) or label + kind (your own field), value}; and {id, label} renames one of your own fields
                var l = it["fields"] as ArrayList; if (l == null || l.Count > 100) return "The fields are damaged.";
                var td = ItemTypes.Get(type); var newIds = new HashSet<string>(); var keys = new HashSet<string>();
                if (cur != null && cur.Fields.Count + l.Count > 200) return "Too many fields.";
                foreach (var o in l)
                {
                    var f = o as Dictionary<string, object>; if (f == null || f.Keys.Any(k => k != "id" && k != "value" && k != "label" && k != "kind" && k != "key")) return "The fields are damaged.";
                    if (f.Values.Any(x => !(x is string))) return "The fields are damaged.";
                    var id = Str(f, "id"); var val = f.ContainsKey("value") ? f["value"] as string : null; if (val == null) return "A field has no value.";
                    var cf = cur == null || r.Op == "add" ? null : cur.Fields.FirstOrDefault(x => x.Id == id);
                    string kind, label;
                    if (cf != null)
                    {
                        if (ItemTypes.IsSeed(cur, cf)) return "A field the phone sent isn't on this item.";
                        var def = ItemTypes.Def(cur, cf);
                        if (def != null && def.Computed) return "\"" + cf.Label + "\" is worked out by Hallow Keys.";
                        if (f.ContainsKey("key") && Str(f, "key") != cf.Key) return "The phone can't change what a field is.";
                        if (f.ContainsKey("kind") && Str(f, "kind") != cf.Kind) return "The phone can't change what kind of field \"" + cf.Label + "\" is.";
                        if (f.ContainsKey("label") && Str(f, "label") != cf.Label && ItemTypes.IsBuiltIn(cur, cf)) return "\"" + cf.Label + "\" belongs to the item's kind - its name can't change.";
                        kind = cf.Kind; label = f.ContainsKey("label") ? Str(f, "label") : cf.Label;
                    }
                    else
                    {
                        // a new field (v2.24): a fresh id, and either one of the kind's own fields (new items) or one of yours
                        if (!f.ContainsKey("label") && !f.ContainsKey("key") && !f.ContainsKey("kind")) return "A field the phone sent isn't on this item.";   // 2.20's {id, value} for a field that isn't there
                        if (!IsHex32(id)) return "A new field needs a new id.";
                        if (!newIds.Add(id) || (cur != null && cur.Fields.Any(x => x.Id == id))) return "A new field needs a new id.";
                        var key = Str(f, "key");
                        if (key.Length > 0)
                        {
                            var def = r.Op == "add" && td != null && !td.Legacy ? td.Fields.FirstOrDefault(x => x.Key == key) : null;
                            if (def == null || def.Computed) return "\"" + key + "\" isn't a field of a " + ItemTypes.Name(type).ToLowerInvariant() + ".";
                            if (!keys.Add(key)) return "\"" + def.Label + "\" is there twice.";
                            if (f.ContainsKey("kind") && Str(f, "kind") != def.Kind) return "The phone can't change what kind of field \"" + def.Label + "\" is.";
                            kind = def.Kind; label = f.ContainsKey("label") ? Str(f, "label") : def.Label;
                            if (label != def.Label) return "\"" + def.Label + "\" belongs to the item's kind - its name can't change.";
                        }
                        else
                        {
                            kind = Str(f, "kind"); label = Str(f, "label");
                            if (!ItemTypes.Kinds.Contains(kind)) return "A new field needs a kind (text, hidden, web address, date, 2FA code, email or phone).";
                        }
                    }
                    if ((cf == null || f.ContainsKey("label")) && (label.Trim().Length == 0 || label.Length > 100 || label.Any(c => c < 32))) return "A field needs a short name.";   // a new or renamed field (2.20's edits keep whatever name the field has)
                    bool multi = kind == "note" || kind == "secretnote";
                    if (val.Length > (multi ? 100000 : 4000) || val.Any(c => c < 32 && !(multi && (c == '\n' || c == '\r' || c == '\t')))) return "\"" + label + "\" isn't valid.";
                    if (kind == "totp" && val.Trim().Length > 0 && Totp.Parse(val) == null) return "\"" + label + "\" isn't a valid 2FA key.";
                    if (kind == "url" && val.Trim().Length > 0 && Domain.Parse(val.Trim()) == null) return "\"" + label + "\" isn't a web address.";
                }
            }
            if (it.ContainsKey("photos")) { var pe = Wallet.CheckPhotos(it["photos"], type); if (pe != null) return pe; }   // v2.29: card photos from the phone
            // v2.25 (Hallow Keys for Android 1.9): a 2FA code on its own always has its key - a new one brings it, an edit never empties it
            if (type == Codes225.Type)
            {
                var l = it.ContainsKey("fields") ? ((ArrayList)it["fields"]).OfType<Dictionary<string, object>>().ToList() : new List<Dictionary<string, object>>();
                var keyId = cur == null ? null : cur.Fields.Where(x => x.Key == "totp").Select(x => x.Id).FirstOrDefault();
                var sent = l.FirstOrDefault(f => r.Op == "add" ? Str(f, "key") == "totp" : Str(f, "id") == keyId);
                if (r.Op == "add" ? sent == null || Str(sent, "value").Trim().Length == 0 : sent != null && Str(sent, "value").Trim().Length == 0) return "A 2FA code needs its 2FA key.";
                if (sent != null && Codes225.Problem(Str(sent, "value")) != null) return "A 2FA code needs its 2FA key.";
            }
            return null;
        }

        // ---- v2.22: a passkey made on the phone (Hallow Keys for Android 1.5): only "add" (passkeys are still changed on the PC only).
        // The key pair must belong together (ES256 / P-256: a test signature made with the private key checks out with the public key),
        // the rpId must be a site name by the PC's own passkey rules (Passkeys.RpIdProblem), the credential id 16-255 bytes and new to the
        // vault; an older passkey for the same account (user handle) on the same rpId goes to the trash, as when the PC makes one.
        public static readonly string[] PasskeyKeys = { "title", "folder", "vault", "fav", "notes", "rpId", "userName", "displayName", "userHandle", "credentialId", "publicKey", "privateKey", "algorithm" };
        static readonly string[] PasskeyAlgorithms = { "", "ES256", "ES256 (P-256)", "-7" };
        public static string CheckPasskey(Dictionary<string, object> it, VaultData d)
        {
            foreach (var k in it.Keys) if (!PasskeyKeys.Contains(k)) return "Unknown field \"" + k + "\" on a passkey.";
            foreach (var k in it.Keys)
            {
                if (k == "fav") { if (!(it[k] is bool)) return "\"fav\" isn't true / false."; continue; }
                var v = it[k] as string; if (v == null) return "\"" + k + "\" isn't text.";
                int max = k == "notes" ? 100000 : k == "title" ? 300 : k == "userName" || k == "displayName" ? 256 : k == "folder" ? 200 : 4000;
                if (v.Length > max) return "\"" + k + "\" is too long.";
                if (v.Any(c => c < 32 && !(k == "notes" && (c == '\n' || c == '\r' || c == '\t')))) return "\"" + k + "\" has control characters.";
            }
            if (it.ContainsKey("title") && Str(it, "title").Trim().Length == 0) return "The item needs a title.";
            if (it.ContainsKey("vault"))
            {
                var vid = Str(it, "vault"); var vi = Vaults.All(d).FirstOrDefault(x => x.Id == (vid.Length == 0 ? Vaults.PersonalId : vid));
                if (vi == null || vi.Deleted) return "That vault doesn't exist (any more).";
            }
            var rp = Str(it, "rpId");
            if (rp.Length == 0 || Passkeys.NormalRpId(rp) != rp || !rp.Contains('.') || Domain.IsMultiSuffix(rp) || Passkeys.RpIdProblem(rp, "https://" + rp + "/") != null) return "The passkey's site name (rpId) isn't valid.";
            var uh = Passkeys.FromB64u(Str(it, "userHandle")); if (uh == null || uh.Length < 1 || uh.Length > 64) return "The passkey's user handle isn't valid.";
            var cred = Passkeys.FromB64u(Str(it, "credentialId")); if (cred == null || cred.Length < 16 || cred.Length > 255) return "The passkey's credential id isn't valid.";
            var credText = Passkeys.B64u(cred);
            if (d.Items.Concat(d.Trash).Any(i => i.Type == "passkey" && Passkeys.Val(i, "credentialId") == credText)) return "A passkey with that credential id is already in the vault.";
            if (!PasskeyAlgorithms.Contains(Str(it, "algorithm"))) return "Hallow Keys keeps ES256 passkeys only.";
            var pt = Passkeys.FromB64u(Str(it, "publicKey")); var key = Passkeys.FromB64u(Str(it, "privateKey"));
            try
            {
                if (pt == null || pt.Length != 65 || pt[0] != 4 || key == null || key.Length != 32) return "The passkey's keys aren't valid.";
                bool pair; try { var data = Rng.Bytes(32); pair = Passkeys.Verify(pt, data, Passkeys.Sign(key, pt, data)); } catch { pair = false; }
                if (!pair) return "The passkey's private key doesn't match its public key.";
            }
            finally { if (key != null) Array.Clear(key, 0, key.Length); }
            return null;
        }
        static void PasskeyInto(Item p, Dictionary<string, object> it)
        {
            var rp = Str(it, "rpId");
            ItemTypes.Ensure(p);
            if (!it.ContainsKey("title")) p.Title = rp;
            p.Urls = new List<string> { "https://" + rp };
            ItemTypes.Set(p, "rpId", rp); ItemTypes.Set(p, "userName", Str(it, "userName")); ItemTypes.Set(p, "displayName", Str(it, "displayName"));
            foreach (var k in new[] { "userHandle", "credentialId", "publicKey", "privateKey" }) ItemTypes.Set(p, k, Passkeys.B64u(Passkeys.FromB64u(Str(it, k))));
            ItemTypes.Set(p, "algorithm", "ES256 (P-256)");
        }

        // ---- the phone's version of an item: the PC's current copy (or a new item) with the phone's fields put in, the way the PC edits
        public static Item PhoneVersion(Record r, Item cur, VaultData d)
        {
            var when = r.When.ToLocalTime();
            Item p;
            if (r.Op == "add" || cur == null)
            {
                if (r.Op == "trash" || r.Op == "restore") return null;
                p = new Item { Id = r.Id, Type = cur != null ? cur.Type : (AddTypes224.Contains(r.Type) || r.Type == "passkey" ? r.Type : "login"), Created = when, Updated = when, PasswordChanged = when };
                if (r.Op == "add" && ItemTypes.IsNew(p.Type) && p.Type != "passkey") ItemTypes.Ensure(p);   // v2.24: the kind's own fields first (ids from the phone below)
            }
            else p = ItemTypes.Clone(cur, false);
            p.Id = r.Id;
            if (r.Op == "trash") { p.Deleted = when; }
            else if (r.Op == "restore") { p.Deleted = null; Vaults.FixRestored(d, p); }
            else
            {
                var it = r.Item; Func<string, bool> has = k => it.ContainsKey(k);
                if (has("title")) p.Title = Str(it, "title").Trim();
                if (has("folder")) p.Folder = Str(it, "folder").Trim();
                if (has("vault")) Vaults.Put(p, Str(it, "vault"));
                if (has("fav")) p.Favorite = (bool)it["fav"];
                if (has("tags")) p.Tags = ((ArrayList)it["tags"]).Cast<string>().Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (has("user")) p.Username = Str(it, "user");
                if (has("pw")) { var pw = Str(it, "pw"); if (pw != p.Password) { if (p.Password.Length > 0) Organize.RecordOldPassword(p, p.Password, when); p.Password = pw; p.PasswordChanged = when; } }
                if (has("urls")) p.Urls = ((ArrayList)it["urls"]).Cast<string>().Select(u => u.Trim()).Where(u => u.Length > 0).ToList();
                if (has("totp")) p.Totp = Str(it, "totp").Trim();
                if (has("notes")) p.Notes = Str(it, "notes");
                if (has("cardHolder")) p.CardHolder = Str(it, "cardHolder"); if (has("cardNumber")) p.CardNumber = Str(it, "cardNumber"); if (has("expiry")) p.Expiry = Str(it, "expiry"); if (has("cvc")) p.Cvc = Str(it, "cvc"); if (has("pin")) p.Pin = Str(it, "pin");
                if (has("name")) p.FullName = Str(it, "name"); if (has("email")) p.Email = Str(it, "email"); if (has("phone")) p.Phone = Str(it, "phone");
                if (has("address")) p.Address = Str(it, "address"); if (has("city")) p.City = Str(it, "city"); if (has("postCode")) p.PostCode = Str(it, "postCode"); if (has("country")) p.Country = Str(it, "country");
                if (has("fields"))
                    foreach (Dictionary<string, object> f in (ArrayList)it["fields"])
                    {
                        var cf = p.Fields.FirstOrDefault(x => x.Id == Str(f, "id")); var val = (string)f["value"];
                        if (cf == null && Str(f, "key").Length > 0)   // v2.24: one of the new item's own fields - it takes the phone's id
                        {
                            cf = p.Fields.FirstOrDefault(x => x.Key == Str(f, "key"));
                            if (cf != null) { cf.Id = Str(f, "id"); cf.Value = val; }
                            continue;
                        }
                        if (cf == null)   // v2.24: a field of your own, added on the phone (after the item's other fields)
                        {
                            p.Fields.Add(new CustomField { Id = Str(f, "id"), Label = Str(f, "label").Trim(), Kind = Str(f, "kind"), Value = val });
                            continue;
                        }
                        if (f.ContainsKey("label") && !ItemTypes.IsBuiltIn(p, cf)) cf.Label = Str(f, "label").Trim();   // v2.24: your own field renamed
                        if (cf.Value == val) continue;
                        if (ItemTypes.IsHidden(cf) && cf.Value.Length > 0) { cf.Old.Insert(0, cf.Value); cf.OldDates.Insert(0, when.ToString("o")); while (cf.Old.Count > 10) { cf.Old.RemoveAt(10); if (cf.OldDates.Count > 10) cf.OldDates.RemoveAt(10); } }
                        cf.Value = val;
                    }
                if (has("order")) Phone233.ApplyOrder(p, ((ArrayList)it["order"]).Cast<string>());   // v2.33: your own fields in the phone's order
                if (has("photos")) Wallet.PutPhotos(p, (ArrayList)it["photos"]);   // v2.29: the Wallet's card photos
                if (r.Op == "add" && p.Type == "passkey") PasskeyInto(p, it);   // v2.22
                p.Updated = when;
            }
            p.Sync = new SyncMeta { Vv = VersionVector.Bump(r.Base, r.Dev), Time = r.When.Ticks, Dev = r.Dev, DevName = r.Name };
            return p;
        }

        // ---- one round (inside SyncFolder.Run, after the folder's copies are merged in)
        public class Result
        {
            public int Applied, Conflicts, Refused, Waiting, Skipped, Quarantined;
            public bool Changed;
            public List<string> Names = new List<string>();      // the phones' names
            public HashSet<string> Phones = new HashSet<string>();
            public string Error;
        }
        // v2.21: where a phone's records come from - a file in phone-changes\<phone>\ (2.20), or one record inside an outbox file
        class Src { public string File = ""; public byte[] Bytes; public bool Outbox; }
        public static Result Apply(Vault v, string syncFolder, byte[] dataKey, DateTime nowUtc)
        {
            var res = new Result();
            if (!On || string.IsNullOrEmpty(syncFolder) || !Directory.Exists(syncFolder)) return res;
            var root = Path.Combine(syncFolder, FolderName);
            var vaultHex = Hex(v.VaultId); var key = Key(dataKey, v.VaultId);
            try
            {
                var byPhone = new SortedDictionary<string, List<Src>>(StringComparer.Ordinal);
                // 2.20: phone-changes\<phone>\*.hkchange
                string[] dirs = new string[0]; try { if (Directory.Exists(root)) dirs = Directory.GetDirectories(root); } catch { }
                foreach (var dir in dirs.OrderBy(x => x, StringComparer.Ordinal))
                {
                    var dev = Path.GetFileName(dir);
                    if (!IsHex32(dev)) continue;   // not a phone's folder: left alone
                    try
                    {
                        var files = Directory.GetFiles(dir, "*" + Ext).Where(f => Path.GetFileName(f).EndsWith(Ext, StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal).Take(MaxFilesPerPhone);
                        foreach (var f in files) Phone(byPhone, dev).Add(new Src { File = f });
                    }
                    catch { }
                }
                // 2.21: every outbox file (and its cloud conflict copies) - its records are grouped by the phone that claimed it
                var boxes = PhoneOutbox.Read(syncFolder, vaultHex);
                PhoneOutbox.Last = boxes.Select(t => t.Item1).ToList();
                foreach (var t in boxes.Where(t => t.Item2 != null))
                    foreach (var rec in t.Item2.Records) Phone(byPhone, t.Item2.Dev).Add(new Src { File = t.Item1.File, Bytes = rec, Outbox = true });
                foreach (var kv in byPhone.Take(MaxPhones))
                {
                    try { ApplyPhone(v, kv.Key, kv.Value, key, vaultHex, nowUtc, res); }
                    catch (Exception e) { res.Error = e.Message; }
                }
            }
            finally { Gcm.Wipe(key); }
            return res;
        }
        static List<Src> Phone(SortedDictionary<string, List<Src>> m, string dev) { List<Src> l; if (!m.TryGetValue(dev, out l)) m[dev] = l = new List<Src>(); return l; }
        static PhoneDevice DeviceOf(VaultData d, string dev)
        {
            if (d.PhoneDevices == null) d.PhoneDevices = new List<PhoneDevice>();
            var p = d.PhoneDevices.FirstOrDefault(x => x.Id == dev);
            if (p == null) { p = new PhoneDevice { Id = dev, Name = "your phone" }; d.PhoneDevices.Add(p); }
            return p;
        }
        static void ApplyPhone(Vault v, string dev, List<Src> srcs, byte[] key, string vaultHex, DateTime nowUtc, Result res)
        {
            if (srcs.Count == 0) return;
            var recs = new List<Record>();
            foreach (var s in srcs)
            {
                byte[] b = s.Bytes;
                try
                {
                    if (!s.Outbox)
                    {
                        var len = new FileInfo(s.File).Length;
                        if (len > MaxBytes || len == 0) throw new Refused(len == 0 ? "empty" : "too big", false, 0);
                        try { b = File.ReadAllBytes(s.File); } catch (IOException) { continue; }   // still being written by the cloud client: next round
                    }
                    var r = Open(b, key, vaultHex, dev); r.File = s.File; r.Raw = b; r.InOutbox = s.Outbox; recs.Add(r);
                }
                catch (Refused e)
                {
                    // opened with the key but damaged inside: it still uses up its number (refused, and the phone is told)
                    if (e.Authentic) recs.Add(new Record { Dev = dev, Seq = e.Seq, Id = "damaged", File = s.File, Raw = b, InOutbox = s.Outbox, Damaged = true, Name = "your phone" });
                    if (Quarantine(s.File, b, s.Outbox, dev, e.Message)) res.Quarantined++;
                }
            }
            if (recs.Count == 0) return;
            var phone = DeviceOf(v.Data, dev);
            // v2.21: the same number from two places (an outbox and its conflict copy, or an outbox and phone-changes) is one change: a good one wins
            recs = recs.GroupBy(x => x.Seq).Select(g => g.FirstOrDefault(x => !x.Damaged) ?? g.First()).ToList();
            foreach (var r in recs.OrderBy(x => x.Seq))
            {
                if (r.Seq <= phone.Seq) continue;                     // already applied (here or on another PC): deleted after the next write
                if (r.Seq > phone.Seq + 1)
                {
                    // a number is missing: wait for it (OneDrive may still be bringing it), then skip it and say so
                    if (!WaitedLongEnough(dev + "|gap" + (phone.Seq + 1), nowUtc)) { res.Waiting++; break; }
                    if (phone.Skipped == null) phone.Skipped = new List<long>();
                    for (var s = phone.Seq + 1; s < r.Seq && phone.Skipped.Count < 1000; s++) { phone.Skipped.Add(s); res.Skipped++; }
                    while (phone.Skipped.Count > 50) phone.Skipped.RemoveAt(0);
                    phone.Seq = r.Seq - 1; res.Changed = true;
                }
                var state = ApplyOne(v, r, phone, nowUtc, res);
                if (state == "wait") { res.Waiting++; break; }
                phone.Seq = r.Seq; if (!r.Damaged) phone.Name = r.Name; res.Changed = true;
                if (!res.Names.Contains(r.Name)) res.Names.Add(r.Name);
                res.Phones.Add(dev);
            }
        }
        static bool WaitedLongEnough(string k, DateTime nowUtc)
        {
            lock (waiting)
            {
                DateTime t; if (!waiting.TryGetValue(k, out t)) { waiting[k] = nowUtc; t = nowUtc; }
                if (nowUtc - t < GapWait) return false;
                waiting.Remove(k); return true;
            }
        }
        static void Refuse(VaultData d, PhoneDevice p, long seq, string why)
        {
            if (p.Rejected == null) p.Rejected = new List<string>();
            p.Rejected.Add(seq + "|" + why); while (p.Rejected.Count > 20) p.Rejected.RemoveAt(0);
            Log(d, DateTime.Now, "refused a change from " + p.Name + ": " + why);
        }
        static void Log(VaultData d, DateTime when, string text)
        {
            if (d.PhoneLog == null) d.PhoneLog = new List<PhoneLogEntry>();
            if (d.PhoneLog.Any(x => x.When == when && x.Text == text)) return;   // two PCs that both applied it write the same line
            d.PhoneLog.Insert(0, new PhoneLogEntry { When = when, Text = text });
            while (d.PhoneLog.Count > 100) d.PhoneLog.RemoveAt(100);
        }
        // "ok", "wait" (try again next round) or "refused"
        static string ApplyOne(Vault v, Record r, PhoneDevice phone, DateTime nowUtc, Result res)
        {
            var d = v.Data;
            if (r.Damaged) { Refuse(d, phone, r.Seq, "The change is damaged."); res.Refused++; return "refused"; }
            if (r.When > nowUtc.AddDays(1)) { Refuse(d, phone, r.Seq, "The phone's clock is wrong (the change is dated in the future)."); res.Refused++; if (Quarantine(r.File, r.Raw, r.InOutbox, r.Dev, "dated in the future")) res.Quarantined++; return "refused"; }
            if (r.When > nowUtc.AddMinutes(10)) return "wait";
            var cur = d.Items.Concat(d.Trash).FirstOrDefault(i => i.Id == r.Id);
            var tomb = d.Tombstones.FirstOrDefault(t => t.Id == r.Id);
            if (r.Op == Phone233.FolderOp)   // v2.33: a folder's look - about no item: checked, then merged into the vault's list (the latest wins)
            {
                var fe = Check(r, d, null);
                if (fe != null) { Refuse(d, phone, r.Seq, fe); res.Refused++; if (Quarantine(r.File, r.Raw, r.InOutbox, r.Dev, "refused: " + fe)) res.Quarantined++; return "refused"; }
                var fl = Phone233.ApplyFolder(d, r);
                if (fl != null) Log(d, r.When.ToLocalTime(), fl);
                res.Applied++; phone.Count++; phone.Applied = nowUtc.Ticks;
                return "ok";
            }
            if (r.Op != "add" && cur == null && tomb == null)
            {
                // the phone saw an item this PC hasn't got yet (made on another PC): wait for sync to bring it
                if (!WaitedLongEnough(r.Dev + "|" + r.Seq, nowUtc)) return "wait";
                Refuse(d, phone, r.Seq, "That item isn't on your PCs (any more)."); res.Refused++; return "refused";
            }
            if (cur != null && r.Op != "add" && r.Op != "notsite" && r.Op != NotHere231.Op)
            {
                var c = VersionVector.Compare(cur.Sync == null ? "" : cur.Sync.Vv, r.Base);
                if ((c == -1 || c == 2) && !WaitedLongEnough(r.Dev + "|" + r.Seq, nowUtc)) return "wait";   // the phone saw a newer copy than this PC has: let sync catch up first
            }
            var err = Check(r, d, cur);
            if (err != null) { Refuse(d, phone, r.Seq, err); res.Refused++; if (Quarantine(r.File, r.Raw, r.InOutbox, r.Dev, "refused: " + err)) res.Quarantined++; return "refused"; }
            if (r.Op == "notsite")   // v2.24: the vault's "Not a website" list (newer than what the vault holds, or nothing changes)
            {
                var on = (bool)r.Item["on"];
                if (Shared224.SetNotSite(d, r.Id, on, r.When.Ticks, r.Dev)) Log(d, r.When.ToLocalTime(), "from " + r.Name + ": " + (on ? "\"" + cur.Title + "\" isn't a website" : "ask again about a website for \"" + cur.Title + "\""));
                res.Applied++; phone.Count++; phone.Applied = nowUtc.Ticks;
                return "ok";
            }
            if (r.Op == NotHere231.Op)   // v2.31: the vault's "Not on this site" list, by its merge rule (the latest wins)
            {
                var line = NotHere231.ApplyPhone(d, r, cur);
                if (line != null) Log(d, r.When.ToLocalTime(), line);
                res.Applied++; phone.Count++; phone.Applied = nowUtc.Ticks;
                return "ok";
            }
            var p = PhoneVersion(r, cur, d);
            var wp = p != null && p.Deleted == null && (r.Op == "add" || r.Op == "edit") ? Wallet.PhoneProblem(p) : null;   // v2.29: a wallet card as the phone left it (barcode, colour, balance)
            if (wp != null) { Refuse(d, phone, r.Seq, wp); res.Refused++; if (Quarantine(r.File, r.Raw, r.InOutbox, r.Dev, "refused: " + wp)) res.Quarantined++; return "refused"; }
            var title = p != null ? p.Title : cur != null ? cur.Title : "?";
            if (p != null)
            {
                var remote = new Vault { Data = new VaultData() };
                if (p.Deleted == null) remote.Data.Items.Add(p); else remote.Data.Trash.Add(p);
                if (p.Folder.Length > 0) remote.Data.Folders.Add(p.Folder);
                var rep = SyncMerge.Merge(v, remote, Device.Id, Device.Name);
                if (r.Op == "add" && p.Type == "passkey" && p.Deleted == null)   // v2.22: the same account saved again on this site - the older passkey goes to the trash
                    foreach (var old in d.Items.Where(i => i.Type == "passkey" && i.Id != p.Id && Passkeys.Val(i, "rpId") == Passkeys.Val(p, "rpId") && Passkeys.Val(i, "userHandle") == Passkeys.Val(p, "userHandle")).ToList()) Organize.MoveToTrash(d, old, DateTime.Now);
                res.Conflicts += rep.Conflicts;
                Log(d, r.When.ToLocalTime(), "from " + r.Name + ": " + (rep.Conflicts > 0 ? "conflict on \"" + title + "\" - both versions kept" : r.Op == "add" ? "added \"" + title + "\"" : r.Op == "trash" ? "moved \"" + title + "\" to the trash" : r.Op == "restore" ? "restored \"" + title + "\" from the trash" : "changed \"" + title + "\""));
            }
            res.Applied++; phone.Count++; phone.Applied = nowUtc.Ticks;
            return "ok";
        }
        static void Delete(string f) { try { File.Delete(f); } catch { } }
        // a file from phone-changes is moved aside; a record inside an outbox is COPIED aside, once (the phone owns the file; it stays there and
        // is never applied - its number is used up or waited for). True when something new was set aside.
        static bool Quarantine(string f, byte[] raw, bool outbox, string dev, string why)
        {
            if (!outbox) { Quarantine(f, dev, why); return true; }
            try
            {
                if (raw == null) return false;
                var hash = PhoneOutbox.ShaHex(raw);
                Directory.CreateDirectory(QuarantineDir);
                var seenFile = Path.Combine(QuarantineDir, "outbox-seen.txt");
                var seen = File.Exists(seenFile) ? File.ReadAllLines(seenFile) : new string[0];
                if (seen.Contains(hash)) return false;
                var name = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + (dev.Length >= 8 ? dev.Substring(0, 8) : "unknown") + "-outbox-" + hash.Substring(0, 12) + Ext;
                File.WriteAllBytes(Path.Combine(QuarantineDir, name), raw.Length > MaxBytes ? raw.Take(MaxBytes).ToArray() : raw);
                File.AppendAllText(seenFile, hash + "\r\n");
                File.AppendAllText(Path.Combine(QuarantineDir, "quarantine.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + name + "  (a copy - from " + Path.GetFileName(f) + ")  " + why + "\r\n");
                return true;
            }
            catch { return false; }
        }
        static void Quarantine(string f, string dev, string why)
        {
            try
            {
                Directory.CreateDirectory(QuarantineDir);
                var dest = Path.Combine(QuarantineDir, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + dev.Substring(0, 8) + "-" + Path.GetFileName(f));
                File.Move(f, dest);
                File.AppendAllText(Path.Combine(QuarantineDir, "quarantine.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + Path.GetFileName(dest) + "  " + why + "\r\n");
            }
            catch { Delete(f); }
        }
        public static int QuarantinedCount() { try { return Directory.Exists(QuarantineDir) ? Directory.GetFiles(QuarantineDir, "*" + Ext).Length : 0; } catch { return 0; } }

        // ---- after a vault containing them is in the sync folder: the applied records go, and each phone gets its receipt
        public static void Finish(Vault v, string syncFolder, byte[] dataKey)
        {
            var root = Path.Combine(syncFolder ?? "", FolderName);
            if (string.IsNullOrEmpty(syncFolder) || !Directory.Exists(root) || v.Data.PhoneDevices == null) return;
            var vaultHex = Hex(v.VaultId); var key = Key(dataKey, v.VaultId);
            try
            {
                foreach (var p in v.Data.PhoneDevices)
                {
                    var dir = Path.Combine(root, p.Id); if (!IsHex32(p.Id) || !Directory.Exists(dir)) continue;
                    try
                    {
                        foreach (var f in Directory.GetFiles(dir, "*" + Ext))
                        {
                            byte[] b; try { b = File.ReadAllBytes(f); } catch { continue; }
                            try { var r = Open(b, key, vaultHex, p.Id); if (r.Seq <= p.Seq) Delete(f); } catch (Refused) { }
                        }
                        WriteReceipt(dir, key, vaultHex, p);
                    }
                    catch { }
                }
            }
            finally { Gcm.Wipe(key); }
        }
        public static byte[] SealReceipt(byte[] key, string vaultHex, PhoneDevice p, long atMs, string pc)
        {
            var inner = new Dictionary<string, object> { { "applied", p.Seq }, { "count", p.Count }, { "pc", pc },
                { "rejected", (p.Rejected ?? new List<string>()).Select(x => { var i = x.IndexOf('|'); long s; long.TryParse(x.Substring(0, Math.Max(0, i)), out s); return (object)new Dictionary<string, object> { { "seq", s }, { "why", i >= 0 ? x.Substring(i + 1) : x } }; }).ToList() },
                { "skipped", (p.Skipped ?? new List<long>()).Cast<object>().ToList() } };
            var aad = Encoding.UTF8.GetBytes(ReceiptAad + "|" + vaultHex + "|" + p.Id + "|" + p.Seq + "|" + atMs);
            var iv = Rng.Bytes(Gcm.NonceSize); byte[] c, t; var plain = Encoding.UTF8.GetBytes(js.Serialize(inner));
            Gcm.EncryptRaw(key, iv, plain, aad, out c, out t);
            var outer = new Dictionary<string, object> { { "v", 1 }, { "kind", "hallow-keys-phone-receipt" }, { "vault", vaultHex }, { "dev", p.Id }, { "applied", p.Seq }, { "at", atMs }, { "iv", Convert.ToBase64String(iv) }, { "ct", Convert.ToBase64String(c.Concat(t).ToArray()) } };
            return Encoding.UTF8.GetBytes(js.Serialize(outer));
        }
        static void WriteReceipt(string dir, byte[] key, string vaultHex, PhoneDevice p)
        {
            var path = Path.Combine(dir, ReceiptName);
            var stamp = p.Seq + "|" + (p.Rejected == null ? 0 : p.Rejected.Count) + "|" + (p.Skipped == null ? 0 : p.Skipped.Count) + "|" + p.Count;
            // which receipt this PC last wrote (so it isn't rewritten every minute) - kept on this PC, not in the folder
            var local = Path.Combine(KeysSettings.Dir, "phone-receipts"); Directory.CreateDirectory(local);
            var markFile = Path.Combine(local, p.Id + ".txt");
            try { if (File.Exists(path) && File.Exists(markFile) && File.ReadAllText(markFile) == stamp) return; } catch { }
            var atMs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            if (SyncFolder.WriteShared(path, SealReceipt(key, vaultHex, p, atMs, Device.Name), Device.Id)) try { File.WriteAllText(markFile, stamp); } catch { }
        }

        // ---- sync: phones are merged by the highest number; the Activity list keeps both PCs' lines
        public static void Merge(VaultData local, VaultData remote)
        {
            if (remote.PhoneDevices != null)
            {
                if (local.PhoneDevices == null) local.PhoneDevices = new List<PhoneDevice>();
                foreach (var r in remote.PhoneDevices.Where(x => IsHex32(x.Id)))
                {
                    var l = local.PhoneDevices.FirstOrDefault(x => x.Id == r.Id);
                    if (l == null) { local.PhoneDevices.Add(r.Clone()); continue; }
                    if (r.Seq > l.Seq || (r.Seq == l.Seq && r.Applied > l.Applied)) { l.Name = r.Name; }
                    l.Seq = Math.Max(l.Seq, r.Seq); l.Applied = Math.Max(l.Applied, r.Applied); l.Count = Math.Max(l.Count, r.Count);
                    if (r.Rejected != null) { l.Rejected = (l.Rejected ?? new List<string>()).Union(r.Rejected).OrderBy(x => { long s; long.TryParse(x.Split('|')[0], out s); return s; }).ToList(); while (l.Rejected.Count > 20) l.Rejected.RemoveAt(0); }
                    if (r.Skipped != null) { l.Skipped = (l.Skipped ?? new List<long>()).Union(r.Skipped).OrderBy(x => x).ToList(); while (l.Skipped.Count > 50) l.Skipped.RemoveAt(0); }
                }
                local.PhoneDevices = local.PhoneDevices.OrderBy(x => x.Id, StringComparer.Ordinal).ToList();
            }
            if (remote.PhoneLog != null && remote.PhoneLog.Count > 0)
            {
                if (local.PhoneLog == null) local.PhoneLog = new List<PhoneLogEntry>();
                foreach (var e in remote.PhoneLog) if (!local.PhoneLog.Any(x => x.When == e.When && x.Text == e.Text)) local.PhoneLog.Add(e);
                local.PhoneLog = local.PhoneLog.OrderByDescending(x => x.When).Take(100).ToList();
            }
        }
        public static string Digest(VaultData d)
        {
            if (d.PhoneDevices == null) return "";
            return "|p" + string.Join(",", d.PhoneDevices.OrderBy(x => x.Id, StringComparer.Ordinal).Select(x => x.Id + ":" + x.Seq + ":" + (x.Rejected == null ? 0 : x.Rejected.Count) + ":" + (x.Skipped == null ? 0 : x.Skipped.Count)));
        }
        // the phone that made an item's latest change, if it was a phone ("from Pixel 8" in the item's details)
        public static string PhoneName(VaultData d, Item it)
        {
            if (it == null || it.Sync == null || d.PhoneDevices == null || it.Sync.Dev.Length == 0) return null;
            var p = d.PhoneDevices.FirstOrDefault(x => x.Id == it.Sync.Dev);
            return p == null ? null : (it.Sync.DevName.Length > 0 ? it.Sync.DevName : p.Name);
        }
    }
}
