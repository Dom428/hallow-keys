// Hallow Keys 2.15 - "Organize for me", smart views, sort and bulk changes (the logic; the window parts are in Features215UI.cs).
//  - categories: a login's brand (Brands215.cs) or plain words in its title and site ("bank", "credit union", "mail", "shop"...); cards,
//    bank accounts and crypto wallets are Money. A folder is proposed for a category when 2 or more items without a folder fit (1 is
//    enough when you already have a folder for it - "Games" for Gaming). Items you already put in a folder are never moved.
//  - websites for logins that have none, from their title ("Steam" -> steampowered.com)
//  - duplicates: logins for the same site (www. ignored) with the same username (case and spaces ignored) in the same vault -> one merge
//    that never loses anything: the newest password stays, every other password goes into its history, websites, tags, notes, your own
//    fields, files, 2FA keys and programs are combined, and the merged-away copies go to the Trash (restorable for 30 days)
//  - nothing is applied on its own: the window shows the proposals with tick boxes, and Apply returns a Batch that Undo puts back
//    (each touched item as it was, as a new change so sync carries the undo to your other PCs; an item you changed since is left alone)
// No new fields in the vault: everything here uses the fields 1.x / 2.x already sync (folders, websites, tags, history, trash, last used).
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowKeys
{
    public class Proposal
    {
        public string Kind;            // folder, website, merge
        public string Key;             // stable id for the tick boxes
        public string Category, Folder; public bool NewFolder;   // folder
        public string Url; public Brand Brand;                    // website
        public List<Item> Items = new List<Item>();               // folder: the items; website: the one item; merge: the copies, newest first (the one kept)
        public Dictionary<string, string> Why = new Dictionary<string, string>();   // v2.28 folder: item id -> why it goes there
        public HashSet<string> Sure = new HashSet<string>();                         // v2.28 folder: the items that are a sure match
    }

    public static partial class Tidy
    {
        // ---- categories (v2.28: the kinds, the built-in site list and the matching are in Organize228.cs - Classify)
        public static string CategoryOf(Item it) { var m = Classify(it); return m == null ? null : m.Category; }
        // a folder you already have for a category ("Games" for Gaming, "Finance" for Money, "School" for Learning) - otherwise the category's
        // own name. v2.28: more kinds and names; names compare by their words ("💼 Work" is "work"); the 2.15 folder names still count.
        static readonly Dictionary<string, string[]> Synonyms = new Dictionary<string, string[]> {
            { Brands.Gaming, new[] { "gaming", "games", "game", "gamer", "gaming accounts" } }, { Brands.Social, new[] { "social", "social media", "socials", "chat", "social networks" } },
            { Brands.Email, new[] { "email", "e-mail", "mail", "emails", "email & accounts", "accounts" } }, { Brands.Shopping, new[] { "shopping", "shop", "shops", "stores", "online shopping" } },
            { Brands.Money, new[] { "money", "finance", "finances", "banking", "bank", "banks", "financial", "investing", "investments" } },
            { Brands.Crypto, new[] { "crypto", "cryptocurrency", "bitcoin", "web3" } },
            { Brands.Streaming, new[] { "streaming & music", "streaming", "music", "entertainment", "tv", "media", "movies", "video" } },
            { Brands.Dev, new[] { "developer & cloud", "dev", "development", "developer", "coding", "code", "programming", "cloud", "tech", "it", "work & dev", "hosting" } },
            { Brands.Work, new[] { "work & productivity", "work", "office", "business", "job", "jobs", "productivity", "work & dev", "career" } },
            { Brands.Learning, new[] { "learning", "school", "education", "study", "studies", "university", "uni", "college", "courses", "classes", "learn", "training" } },
            { Brands.Security, new[] { "security & identity", "security", "privacy", "vpn", "identity", "passwords", "password managers" } },
            { Brands.Travel, new[] { "travel", "trips", "vacation", "holidays", "flights" } },
            { Brands.Cars, new[] { "cars & transport", "cars", "car", "auto", "vehicles", "transport", "transportation" } },
            { Brands.Food, new[] { "food & delivery", "food", "delivery", "takeaway", "takeout", "restaurants", "dining", "groceries" } },
            { Brands.Health, new[] { "health", "medical", "fitness", "doctor", "doctors", "pharmacy", "wellness", "healthcare" } },
            { Brands.Gov, new[] { "government & taxes", "government", "gov", "taxes", "tax", "official" } },
            { Brands.Home, new[] { "utilities & telecom", "utilities & home", "utilities", "bills", "phone & internet", "telecom", "household" } },
            { Brands.Rent, new[] { "rent & home", "home", "house", "housing", "rent", "apartment", "property", "real estate" } },
            { Brands.Kids, new[] { "kids & family", "kids", "family", "children", "parenting" } } };
        public static string FolderFor(string category, IEnumerable<string> folders) { return ExistingFolderFor(category, folders) ?? category; }
        // ---- duplicates that can be merged: logins, same site (www. ignored), same username (case, spaces), same vault, not in a shared folder
        public static string MergeKey(Item it, HashSet<string> sharedFolders)
        {
            if (it == null || it.Type != "login" || it.Deleted != null) return null;
            if (sharedFolders != null && it.Folder.Length > 0 && sharedFolders.Contains(it.Folder)) return null;
            var h = it.Host; if (h == null) return null;
            if (h.StartsWith("www.")) h = h.Substring(4);
            return h + "|" + (it.Username ?? "").Trim().ToLowerInvariant() + "|" + (it.VaultId ?? "");
        }
        public static List<List<Item>> MergeGroups(IEnumerable<Item> items, HashSet<string> sharedFolders)
        {
            return items.Where(i => MergeKey(i, sharedFolders) != null).GroupBy(i => MergeKey(i, sharedFolders)).Where(g => g.Count() > 1)
                .Select(g => g.OrderByDescending(i => i.Updated).ToList())
                .Where(g => g[0].Username.Trim().Length > 0 || g.All(x => x.Password == g[0].Password))   // no username: only when the passwords are the same too
                .OrderBy(g => g[0].Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        public static HashSet<string> SharedFolders(VaultData d) { return new HashSet<string>(d.Shared == null ? new string[0] : d.Shared.Select(s => s.Folder).Where(f => !string.IsNullOrEmpty(f))); }

        // ---- the proposals for the items shown (Travel Mode, the vault picked); dismissed = item ids whose website hint you turned down
        public static List<Proposal> Propose(VaultData all, IEnumerable<Item> shown, ICollection<string> dismissed)
        {
            var list = shown.Where(i => i.Deleted == null).ToList(); var o = new List<Proposal>();
            // websites
            foreach (var it in list)
            {
                if (dismissed != null && dismissed.Contains(it.Id)) continue;
                var b = Brands.SuggestSite(it); if (b == null) continue;
                o.Add(new Proposal { Kind = "website", Key = "w|" + it.Id, Url = b.Url, Brand = b, Items = { it } });
            }
            // folders (v2.28: one proposal per folder - Organize228.cs)
            o.AddRange(FolderProposals(all, list));

            // merges
            foreach (var g in MergeGroups(list, SharedFolders(all))) o.Add(new Proposal { Kind = "merge", Key = "m|" + string.Join(",", g.Select(i => i.Id).OrderBy(x => x, StringComparer.Ordinal)), Items = g });
            return o.OrderBy(p => p.Kind == "folder" ? 0 : p.Kind == "website" ? 1 : 2).ThenByDescending(p => p.Kind == "folder" ? p.Items.Count : 0).ThenBy(p => CategoryOrder(p.Category)).ThenBy(p => p.Folder ?? "", StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // ---- merging copies of one login into the newest one; the others go to the trash. Returns the kept item.
        public static Item Merge(VaultData d, List<Item> group, DateTime now, Batch batch)
        {
            var copies = group.Where(i => d.Items.Contains(i)).Distinct().OrderByDescending(i => i.Updated).ToList();
            if (copies.Count < 2) return copies.FirstOrDefault();
            var keep = copies[0]; var others = copies.Skip(1).ToList();
            // passwords: the newest one stays; every other one (and every history entry) goes into the history
            var pwSrc = copies.Where(i => i.Password.Length > 0).OrderByDescending(i => i.PasswordChanged).ThenByDescending(i => i.Updated).FirstOrDefault();
            var hist = new List<KeyValuePair<string, string>>();
            foreach (var it in copies)
            {
                if (it != pwSrc && it.Password.Length > 0) hist.Add(new KeyValuePair<string, string>(it.Password, now.ToString("o")));
                for (int i = 0; i < it.OldPasswords.Count; i++) hist.Add(new KeyValuePair<string, string>(it.OldPasswords[i], i < it.OldPasswordDates.Count ? it.OldPasswordDates[i] ?? "" : ""));
            }
            if (pwSrc != null && pwSrc != keep) { keep.Password = pwSrc.Password; keep.PasswordChanged = pwSrc.PasswordChanged; }
            Func<string, DateTime> when = s => { DateTime t; return DateTime.TryParse(s, null, System.Globalization.DateTimeStyles.RoundtripKind, out t) ? t : DateTime.MinValue; };
            var merged = hist.Where(kv => kv.Key.Length > 0 && kv.Key != keep.Password).GroupBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(g => g.OrderByDescending(kv => when(kv.Value)).First()).OrderByDescending(kv => when(kv.Value)).ToList();
            keep.OldPasswords = merged.Select(kv => kv.Key).ToList(); keep.OldPasswordDates = merged.Select(kv => kv.Value).ToList();   // all of them - never cut to 10 here
            foreach (var o in others)
            {
                if (keep.Username.Length == 0 && o.Username.Length > 0) keep.Username = o.Username;
                foreach (var u in o.Urls) if (u.Trim().Length > 0 && !keep.Urls.Any(x => string.Equals(x.Trim(), u.Trim(), StringComparison.OrdinalIgnoreCase))) keep.Urls.Add(u);
                if (o.Totp.Length > 0 && o.Totp != keep.Totp && !keep.Fields.Any(f => f.Kind == "totp" && f.Value == o.Totp))
                {
                    if (keep.Totp.Length == 0) keep.Totp = o.Totp;
                    else keep.Fields.Add(new CustomField { Label = "2FA (from a merged copy)", Kind = "totp", Value = o.Totp });
                }
                if (string.IsNullOrEmpty(keep.TotpOnPhone) && !string.IsNullOrEmpty(o.TotpOnPhone) && keep.Totp.Length == 0) keep.TotpOnPhone = o.TotpOnPhone;
                var n = o.Notes.Trim();
                if (n.Length > 0 && keep.Notes.IndexOf(n, StringComparison.Ordinal) < 0) keep.Notes = keep.Notes.Trim().Length == 0 ? o.Notes : keep.Notes.TrimEnd() + "\n\n--- from a merged copy (" + o.Updated.ToString("d MMM yyyy") + ") ---\n" + o.Notes;
                foreach (var t in o.Tags) if (!keep.Tags.Any(x => string.Equals(x, t, StringComparison.CurrentCultureIgnoreCase))) keep.Tags.Add(t);
                foreach (var f in o.Fields)
                {
                    if (keep.Fields.Any(k => k.Label == f.Label && k.Kind == f.Kind && k.Value == f.Value)) continue;
                    var c = new CustomField { Id = keep.Fields.Any(k => k.Id == f.Id) ? Guid.NewGuid().ToString("N") : f.Id, Key = f.Key, Label = f.Label, Kind = f.Kind, Value = f.Value, Expires = f.Expires, Old = f.Old.ToList(), OldDates = f.OldDates.ToList() };
                    keep.Fields.Add(c);
                }
                foreach (var a in o.Files) if (!keep.Files.Any(k => k.Name == a.Name && k.Data.SequenceEqual(a.Data))) keep.Files.Add(new Attachment { Name = a.Name, Data = a.Data.ToArray() });
                foreach (var a in o.Apps) if (!keep.Apps.Any(x => string.Equals(x, a, StringComparison.OrdinalIgnoreCase))) keep.Apps.Add(a);
                if (o.Favorite) keep.Favorite = true;
                if (keep.Folder.Length == 0 && o.Folder.Length > 0) keep.Folder = o.Folder;
                if (o.Created < keep.Created) keep.Created = o.Created;
            }
            // last used: the latest of the copies (outside the item's revision, like every use)
            var usage = Vaults.UsageMap(d); DateTime lu;
            foreach (var o in others) if (usage.TryGetValue(o.Id, out lu)) Vaults.MarkUsed(d, keep.Id, lu.ToUniversalTime());
            if (pwSrc != null && pwSrc != keep && d.LeakedIds.Contains(pwSrc.Id) && !d.LeakedIds.Contains(keep.Id)) { d.LeakedIds.Add(keep.Id); if (batch != null) batch.AddedLeaked.Add(keep.Id); }
            keep.Updated = now;
            foreach (var o in others) Organize.MoveToTrash(d, o, now);
            return keep;
        }

        // ---- applying the ticked proposals, and undoing them
        public class Batch
        {
            public DateTime When;
            public List<Item> Before = new List<Item>();                                   // every touched item as it was (whole copies)
            public Dictionary<string, string> After = new Dictionary<string, string>();   // id -> its content hash right after applying
            public List<string> AddedFolders = new List<string>(), AddedLeaked = new List<string>(), AddedStyles = new List<string>();   // v2.28: folder looks Apply gave
            public int Folders, Websites, Merged, Moved;
            public string Summary
            {
                get
                {
                    var p = new List<string>();
                    if (Moved > 0) p.Add(Moved + " item" + (Moved == 1 ? "" : "s") + " into " + Folders + " folder" + (Folders == 1 ? "" : "s"));
                    if (Websites > 0) p.Add(Websites + " website" + (Websites == 1 ? "" : "s") + " added");
                    if (Merged > 0) p.Add(Merged + " duplicate" + (Merged == 1 ? "" : "s") + " merged (the extra copies are in the Trash)");
                    return p.Count == 0 ? "Nothing to change." : string.Join(", ", p) + ".";
                }
            }
        }
        public static Batch Apply(VaultData d, IEnumerable<Proposal> chosen, DateTime now)
        {
            var ps = chosen.ToList(); var b = new Batch { When = now };
            var touched = ps.SelectMany(p => p.Items).Where(i => d.Items.Contains(i)).Distinct().ToList();
            foreach (var it in touched) b.Before.Add(ItemTypes.Clone(it, false));
            foreach (var p in ps.Where(p => p.Kind == "website"))
            {
                var it = p.Items[0];
                if (!d.Items.Contains(it) || it.Urls.Any(u => Domain.HostOf(u) != null) || string.IsNullOrEmpty(p.Url)) continue;
                it.Urls.RemoveAll(u => u.Trim().Length == 0); it.Urls.Add(p.Url); it.Updated = now; b.Websites++;
            }
            foreach (var p in ps.Where(p => p.Kind == "folder"))
            {
                var items = p.Items.Where(i => d.Items.Contains(i) && string.IsNullOrEmpty(i.Folder)).ToList(); if (items.Count == 0) continue;
                if (!d.Folders.Contains(p.Folder)) { d.Folders.Add(p.Folder); b.AddedFolders.Add(p.Folder); StyleNewFolder(d, p, now, b); }   // v2.28: with the kind's colour and icon
                foreach (var it in items) { it.Folder = p.Folder; it.Updated = now; b.Moved++; }
                b.Folders++;
            }
            foreach (var p in ps.Where(p => p.Kind == "merge"))
            {
                var live = p.Items.Where(i => d.Items.Contains(i)).ToList(); if (live.Count < 2) continue;
                Merge(d, live, now, b); b.Merged += live.Count - 1;
            }
            foreach (var c in b.Before) { var cur = Find(d, c.Id); if (cur != null) b.After[c.Id] = Vault.ItemHash(cur); }
            return b;
        }
        static Item Find(VaultData d, string id) { return d.Items.FirstOrDefault(i => i.Id == id) ?? d.Trash.FirstOrDefault(i => i.Id == id); }
        // puts every touched item back as it was - unless you changed it since (then it's left as it is and counted in skipped)
        public static int Undo(VaultData d, Batch b, out int skipped)
        {
            skipped = 0; int done = 0;
            foreach (var before in b.Before)
            {
                var cur = Find(d, before.Id); string h;
                if (cur == null || !b.After.TryGetValue(before.Id, out h) || Vault.ItemHash(cur) != h) { skipped++; continue; }
                var back = ItemTypes.Clone(before, false); back.Sync = cur.Sync;   // the current revision: the undo is a new change on top of it
                int ix = d.Items.IndexOf(cur); if (ix >= 0) d.Items.RemoveAt(ix); else d.Trash.Remove(cur);
                if (back.Deleted == null) { if (ix >= 0) d.Items.Insert(ix, back); else d.Items.Add(back); } else d.Trash.Insert(0, back);
                done++;
            }
            foreach (var f in b.AddedFolders) if (!d.Items.Concat(d.Trash).Any(i => i.Folder == f)) { d.Folders.Remove(f); if (b.AddedStyles.Contains(f)) FolderStyles.Set(d, f, null, null, DateTime.UtcNow.Ticks, null); }
            foreach (var id in b.AddedLeaked) d.LeakedIds.Remove(id);
            return done;
        }

        // ---- smart views
        public const int RecentDays = 30;
        public static bool Recent(Dictionary<string, DateTime> usage, Item i, DateTime now) { DateTime t; return usage.TryGetValue(i.Id, out t) && (now - t).TotalDays <= RecentDays; }
        public static bool MissingWebsite(Item i) { return i.Type == "login" && !i.Urls.Any(u => Domain.HostOf(u) != null); }
        public static bool NotInFolder(Item i) { return string.IsNullOrEmpty(i.Folder); }
        public static HashSet<string> DuplicateIds(VaultData scope) { return new HashSet<string>(Organize.Duplicates(scope).SelectMany(g => g).Select(i => i.Id)); }
        public static readonly string[] SmartViews = { "recent", "noweb", "dupes", "nofolder" };
        public static string SmartName(string id) { return id == "recent" ? "Recently used" : id == "noweb" ? "Missing website" : id == "dupes" ? "Duplicates" : id == "nofolder" ? "Not in a folder" : id; }
        public static IEnumerable<Item> SmartFilter(IEnumerable<Item> items, string id, VaultData scope, Dictionary<string, DateTime> usage, DateTime now)
        {
            switch (id)
            {
                case "recent": return items.Where(i => Recent(usage, i, now));
                case "noweb": return items.Where(MissingWebsite);
                case "dupes": { var ids = DuplicateIds(scope); return items.Where(i => ids.Contains(i.Id)); }
                case "nofolder": return items.Where(NotInFolder);
            }
            return items;
        }
        public static Dictionary<string, int> SmartCounts(VaultData scope, Dictionary<string, DateTime> usage, DateTime now)
        {
            return SmartViews.ToDictionary(v => v, v => SmartFilter(scope.Items, v, scope, usage, now).Count());
        }

        // ---- sorting the list: title, used (recently used), modified (recently changed), folder; null = favourites first, then by title
        public static readonly string[] Sorts = { "title", "used", "modified", "folder" };
        public static string SortName(string col) { return col == "title" ? "Name" : col == "used" ? "Recently used" : col == "modified" ? "Recently changed" : col == "folder" ? "Folder" : "Favourites first"; }
        public static bool DescFirst(string col) { return col == "used" || col == "modified"; }
        public static IEnumerable<Item> Sort(IEnumerable<Item> items, string col, bool desc, Dictionary<string, DateTime> usage)
        {
            var cmp = StringComparer.CurrentCultureIgnoreCase;
            Func<Item, DateTime> used = i => { DateTime t; return usage != null && usage.TryGetValue(i.Id, out t) ? t : DateTime.MinValue; };
            switch (col)
            {
                case "title": return desc ? items.OrderByDescending(i => i.Title, cmp) : items.OrderBy(i => i.Title, cmp);
                case "used": return (desc ? items.OrderBy(i => used(i) == DateTime.MinValue ? 1 : 0).ThenByDescending(used) : items.OrderBy(i => used(i) == DateTime.MinValue ? 1 : 0).ThenBy(used)).ThenBy(i => i.Title, cmp);   // never used: last either way
                case "folder": return (desc ? items.OrderBy(i => i.Folder.Length == 0 ? 1 : 0).ThenByDescending(i => i.Folder, cmp) : items.OrderBy(i => i.Folder.Length == 0 ? 1 : 0).ThenBy(i => i.Folder, cmp)).ThenBy(i => i.Title, cmp);
                case "modified": return (desc ? items.OrderByDescending(i => i.Updated) : items.OrderBy(i => i.Updated)).ThenBy(i => i.Title, cmp);
                default: return items.OrderByDescending(i => i.Favorite).ThenBy(i => i.Title, cmp);
            }
        }

        // ---- bulk changes on the ticked items (each returns how many items changed)
        public static int SetFolder(VaultData d, List<Item> list, string name, DateTime now)
        {
            name = (name ?? "").Trim();
            if (name.Length > 0 && !d.Folders.Contains(name)) d.Folders.Add(name);
            int n = 0; foreach (var it in list) if (it.Folder != name) { it.Folder = name; it.Updated = now; n++; }
            return n;
        }
        public static int AddTags(List<Item> list, List<string> tags, DateTime now)
        {
            int n = 0;
            foreach (var it in list) { bool ch = false; foreach (var tg in tags) if (!it.Tags.Any(x => string.Equals(x, tg, StringComparison.CurrentCultureIgnoreCase))) { it.Tags.Add(tg); ch = true; } if (ch) { it.Updated = now; n++; } }
            return n;
        }
        public static int RemoveTag(List<Item> list, string tag, DateTime now)
        {
            int n = 0; foreach (var it in list) if (it.Tags.RemoveAll(x => string.Equals(x, tag, StringComparison.CurrentCultureIgnoreCase)) > 0) { it.Updated = now; n++; }
            return n;
        }
        public static int SetFavourite(List<Item> list, bool on, DateTime now)
        {
            int n = 0; foreach (var it in list) if (it.Favorite != on) { it.Favorite = on; it.Updated = now; n++; }
            return n;
        }
    }
}
