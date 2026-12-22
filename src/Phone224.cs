// Hallow Keys 2.24 - what the PCs and the phone (Hallow Keys for Android 1.8) share inside the vault, the parts without a window:
//  - "Not a website" (Fix missing websites, 2.23) moves from this PC's settings into the vault: one mark per login (on / off and when),
//    merged by the latest change, so a login you marked on one PC or the phone isn't asked about anywhere. The old setting (HintsOff
//    "site:<id>") is kept as a mirror - older copies of Hallow Keys on this PC still read it - and any entry in it the vault hasn't heard of
//    (made before 2.24, or by an older Hallow Keys) is moved into the vault at the next unlock or sync.
//  - Related origins (2.12) the PC learned: when it fetches https://<rpId>/.well-known/webauthn for a passkey request anyway, the site's list
//    (the origins the spec's five-label rule lets through) is kept in the vault for that rpId - only for rpIds the vault has a passkey for -
//    so the phone, which has no internet, can use the same passkey on the site's other domains. Newest list wins; the phone ignores lists
//    older than 90 days. Nothing new is ever fetched for this.
//  - Which Hallow Keys each PC runs ("Pcs": device, name, version, last seen, what it accepts from a phone), so the phone can say plainly
//    "update Hallow Keys on your PC" before it makes something an older PC would refuse (PhoneLevel 2 = passkeys made on the phone, the
//    other kinds of item, your own fields, Not a website; 3 = 2.25: 2FA codes on their own, Auth225.cs).
// Older versions keep these lists untouched as data they don't know (VaultData is extensible), and never need them.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;

namespace HallowKeys
{
    [DataContract] public class NotSiteMark : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Id = "";        // the login's id
        [DataMember] public bool On;               // true = "Not a website"; false = "Ask again"
        [DataMember] public long T;                // UTC ticks of the change (the latest wins)
        [DataMember(EmitDefaultValue = false)] public string Dev;   // the PC or phone that made it
        [OnDeserialized] void Fix(StreamingContext c) { if (Id == null) Id = ""; }
        public NotSiteMark Clone() { return new NotSiteMark { Id = Id, On = On, T = T, Dev = Dev, ExtensionData = ExtensionData }; }
    }
    [DataContract] public class RelatedSite : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string RpId = "";
        [DataMember] public List<string> Origins = new List<string>();   // exact origins ("https://login.live.com"), already cut to the five-label rule
        [DataMember] public long T;                                      // UTC ticks it was fetched
        [OnDeserialized] void Fix(StreamingContext c) { if (RpId == null) RpId = ""; if (Origins == null) Origins = new List<string>(); }
        public RelatedSite Clone() { return new RelatedSite { RpId = RpId, Origins = Origins.ToList(), T = T, ExtensionData = ExtensionData }; }
    }
    [DataContract] public class PcInfo : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Dev = "";
        [DataMember] public string Name = "";
        [DataMember] public string Ver = "";       // "2.24"
        [DataMember] public long Seen;             // UTC ticks, refreshed at most once a day
        [DataMember] public int Phone;             // what it accepts from a phone (Shared224.PhoneLevel)
        [OnDeserialized] void Fix(StreamingContext c) { if (Dev == null) Dev = ""; if (Name == null) Name = ""; if (Ver == null) Ver = ""; }
        public PcInfo Clone() { return new PcInfo { Dev = Dev, Name = Name, Ver = Ver, Seen = Seen, Phone = Phone, ExtensionData = ExtensionData }; }
    }

    public static class Shared224
    {
        public const int PhoneLevel = 6;           // 1 = 2.22 / 2.23 (passkey adds only, never written down); 2 = 2.24; 3 = 2.25 (2FA codes on their own); 4 = 2.29 (the Wallet: its cards and their photos); 5 = 2.31 ("Not on this site / app" marks - Phone231.cs); 6 = 2.33 (folder colours / icons and your fields' order - Phone233.cs)
        public const int MaxMarks = 5000, MaxSites = 200, MaxOrigins = 64, MaxPcs = 20;
        public const string HintPrefix = "site:";

        // ---- Not a website
        public static NotSiteMark Mark(VaultData d, string id) { return d.NotSites == null ? null : d.NotSites.FirstOrDefault(m => m.Id == id); }
        public static bool IsNotSite(VaultData d, string id) { var m = Mark(d, id); return m != null && m.On; }
        // a change (from this PC's screens or a phone): applied only if it's newer than what the vault holds. True if the vault changed.
        public static bool SetNotSite(VaultData d, string id, bool on, long ticksUtc, string dev)
        {
            if (string.IsNullOrEmpty(id)) return false;
            if (d.NotSites == null) d.NotSites = new List<NotSiteMark>();
            var m = Mark(d, id);
            if (m == null) { if (d.NotSites.Count >= MaxMarks) Prune(d); d.NotSites.Add(new NotSiteMark { Id = id, On = on, T = ticksUtc, Dev = dev }); return true; }
            if (ticksUtc < m.T || (ticksUtc == m.T && m.On == on)) return false;
            if (ticksUtc == m.T && !on) return false;   // the same moment: "not a website" wins (as when merging)
            m.On = on; m.T = ticksUtc; m.Dev = dev; return true;
        }
        static void Prune(VaultData d)
        {
            var ids = new HashSet<string>(d.Items.Concat(d.Trash).Select(i => i.Id));
            d.NotSites = d.NotSites.Where(m => ids.Contains(m.Id)).OrderByDescending(m => m.T).Take(MaxMarks - 1).ToList();
        }
        // HintsOff "site:<id>" entries for logins of this vault that the vault has no mark for (made before 2.24 or by an older Hallow Keys) ->
        // marks. The settings entries stay. Returns how many were moved in.
        public static int MoveIn(VaultData d, IList<string> hintsOff, long nowTicksUtc, string dev)
        {
            if (hintsOff == null) return 0;
            var ids = new HashSet<string>(d.Items.Concat(d.Trash).Select(i => i.Id)); int n = 0;
            foreach (var h in hintsOff.ToList())
            {
                if (!h.StartsWith(HintPrefix, StringComparison.Ordinal)) continue;
                var id = h.Substring(HintPrefix.Length);
                if (!ids.Contains(id) || Mark(d, id) != null) continue;
                if (SetNotSite(d, id, true, nowTicksUtc, dev)) n++;
            }
            return n;
        }
        // the settings list follows the vault (so older copies of Hallow Keys and the 2.15 / 2.23 code that reads it see the same). True if it changed.
        public static bool Mirror(VaultData d, IList<string> hintsOff)
        {
            if (d.NotSites == null || hintsOff == null) return false;
            bool changed = false;
            foreach (var m in d.NotSites)
            {
                var h = HintPrefix + m.Id; bool has = hintsOff.Contains(h);
                if (m.On && !has) { hintsOff.Add(h); changed = true; }
                else if (!m.On && has) { while (hintsOff.Remove(h)) { } changed = true; }
            }
            return changed;
        }

        // ---- related origins the PC learned
        // the origins of a /.well-known/webauthn document that the spec's rule lets through (the same walk as RelatedOrigins.Listed); null if it isn't one
        public static List<string> Effective(string json)
        {
            object[] origins;
            try
            {
                var o = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = RelatedOrigins.MaxBytes * 2 }.DeserializeObject(json) as Dictionary<string, object>;
                if (o == null || !o.ContainsKey("origins")) return null;
                origins = o["origins"] as object[]; if (origins == null) return null;
            }
            catch { return null; }
            var seen = new HashSet<string>(); var outList = new List<string>();
            foreach (var x in origins)
            {
                var s = x as string; if (s == null) continue;
                var origin = Passkeys.OriginOf(s); if (origin == null) continue;
                var label = RelatedOrigins.Label(Domain.HostOf(origin)); if (string.IsNullOrEmpty(label)) continue;
                if (seen.Count >= RelatedOrigins.MaxLabels && !seen.Contains(label)) continue;
                if (!outList.Contains(origin)) outList.Add(origin);
                if (seen.Count < RelatedOrigins.MaxLabels) seen.Add(label);
                if (outList.Count >= MaxOrigins) break;
            }
            return outList;
        }
        // keeps a fetched list for an rpId the vault has a passkey for. True if the vault changed.
        public static bool Learn(VaultData d, string rpId, List<string> origins, long nowTicksUtc)
        {
            if (origins == null || string.IsNullOrEmpty(rpId) || !RelatedOrigins.RpIdShape(rpId)) return false;
            if (!d.Items.Any(i => i.Type == "passkey" && Passkeys.Val(i, "rpId") == rpId)) return false;
            if (d.RelatedOrigins == null) d.RelatedOrigins = new List<RelatedSite>();
            var e = d.RelatedOrigins.FirstOrDefault(x => x.RpId == rpId);
            var list = origins.Take(MaxOrigins).ToList();
            if (e != null)
            {
                bool same = e.Origins.SequenceEqual(list);
                if (same && nowTicksUtc - e.T < TimeSpan.TicksPerDay) return false;   // refreshed at most once a day when nothing changed
                if (nowTicksUtc <= e.T) return false;
                e.Origins = list; e.T = nowTicksUtc; return true;
            }
            d.RelatedOrigins.Add(new RelatedSite { RpId = rpId, Origins = list, T = nowTicksUtc });
            if (d.RelatedOrigins.Count > MaxSites) d.RelatedOrigins = d.RelatedOrigins.OrderByDescending(x => x.T).Take(MaxSites).ToList();
            return true;
        }

        // ---- this PC's line
        public static bool TouchPc(VaultData d, string dev, string name, string ver, long nowTicksUtc)
        {
            if (string.IsNullOrEmpty(dev)) return false;
            if (d.Pcs == null) d.Pcs = new List<PcInfo>();
            var p = d.Pcs.FirstOrDefault(x => x.Dev == dev);
            if (p != null && p.Ver == ver && p.Name == (name ?? "") && p.Phone == PhoneLevel && nowTicksUtc - p.Seen < TimeSpan.TicksPerDay && nowTicksUtc >= p.Seen) return false;
            if (p == null) { p = new PcInfo { Dev = dev }; d.Pcs.Add(p); }
            p.Name = name ?? ""; p.Ver = ver ?? ""; p.Seen = nowTicksUtc; p.Phone = PhoneLevel;
            if (d.Pcs.Count > MaxPcs) d.Pcs = d.Pcs.OrderByDescending(x => x.Seen).Take(MaxPcs).ToList();
            return true;
        }

        // ---- sync: each list merged entry by entry (the latest wins), the same on every PC
        public static void Merge(VaultData local, VaultData remote)
        {
            if (remote.NotSites != null)
            {
                if (local.NotSites == null) local.NotSites = new List<NotSiteMark>();
                foreach (var r in remote.NotSites)
                {
                    var l = Mark(local, r.Id);
                    if (l == null) local.NotSites.Add(r.Clone());
                    else if (r.T > l.T || (r.T == l.T && r.On && !l.On)) { l.On = r.On; l.T = r.T; l.Dev = r.Dev; }
                }
                local.NotSites = local.NotSites.OrderBy(m => m.Id, StringComparer.Ordinal).ToList();
            }
            if (remote.RelatedOrigins != null)
            {
                if (local.RelatedOrigins == null) local.RelatedOrigins = new List<RelatedSite>();
                foreach (var r in remote.RelatedOrigins)
                {
                    var l = local.RelatedOrigins.FirstOrDefault(x => x.RpId == r.RpId);
                    if (l == null) local.RelatedOrigins.Add(r.Clone());
                    else if (r.T > l.T || (r.T == l.T && string.CompareOrdinal(string.Join(" ", r.Origins), string.Join(" ", l.Origins)) < 0)) { l.Origins = r.Origins.ToList(); l.T = r.T; }
                }
                local.RelatedOrigins = local.RelatedOrigins.OrderByDescending(x => x.T).Take(MaxSites).OrderBy(x => x.RpId, StringComparer.Ordinal).ToList();
            }
            if (remote.Pcs != null)
            {
                if (local.Pcs == null) local.Pcs = new List<PcInfo>();
                foreach (var r in remote.Pcs.Where(x => !string.IsNullOrEmpty(x.Dev)))
                {
                    var l = local.Pcs.FirstOrDefault(x => x.Dev == r.Dev);
                    if (l == null) local.Pcs.Add(r.Clone());
                    else if (r.Seen > l.Seen) { l.Name = r.Name; l.Ver = r.Ver; l.Seen = r.Seen; l.Phone = r.Phone; }
                }
                local.Pcs = local.Pcs.OrderByDescending(x => x.Seen).Take(MaxPcs).OrderBy(x => x.Dev, StringComparer.Ordinal).ToList();
            }
        }
        // in the sync digest only when present (vaults without them digest exactly as before)
        public static string Digest(VaultData d)
        {
            var sb = new StringBuilder();
            if (d.NotSites != null && d.NotSites.Count > 0) sb.Append("|n").Append(string.Join(",", d.NotSites.OrderBy(m => m.Id, StringComparer.Ordinal).Select(m => m.Id + ":" + (m.On ? 1 : 0) + ":" + m.T)));
            if (d.RelatedOrigins != null && d.RelatedOrigins.Count > 0) sb.Append("|r").Append(string.Join(",", d.RelatedOrigins.OrderBy(x => x.RpId, StringComparer.Ordinal).Select(x => x.RpId + ":" + x.T + ":" + string.Join(" ", x.Origins))));
            if (d.Pcs != null && d.Pcs.Count > 0) sb.Append("|c").Append(string.Join(",", d.Pcs.OrderBy(x => x.Dev, StringComparer.Ordinal).Select(x => x.Dev + ":" + x.Ver + ":" + x.Seen + ":" + x.Phone)));
            return sb.ToString();
        }
    }
}
