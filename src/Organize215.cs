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
    }

    public static class Tidy
    {
        // ---- categories
        static readonly Dictionary<string, string> Words = new Dictionary<string, string> {
            { "bank", Brands.Money }, { "banking", Brands.Money }, { "credit", Brands.Money }, { "savings", Brands.Money }, { "invest", Brands.Money }, { "investing", Brands.Money }, { "investments", Brands.Money },
            { "broker", Brands.Money }, { "brokerage", Brands.Money }, { "crypto", Brands.Money }, { "mortgage", Brands.Money }, { "loan", Brands.Money }, { "loans", Brands.Money }, { "pension", Brands.Money },
            { "finance", Brands.Money }, { "financial", Brands.Money }, { "payments", Brands.Money }, { "wallet", Brands.Money }, { "card", Brands.Money },
            { "mail", Brands.Email }, { "email", Brands.Email }, { "webmail", Brands.Email }, { "inbox", Brands.Email },
            { "game", Brands.Gaming }, { "games", Brands.Gaming }, { "gaming", Brands.Gaming },
            { "shop", Brands.Shopping }, { "store", Brands.Shopping }, { "shopping", Brands.Shopping },
            { "airline", Brands.Travel }, { "airlines", Brands.Travel }, { "airways", Brands.Travel }, { "hotel", Brands.Travel }, { "hotels", Brands.Travel }, { "travel", Brands.Travel }, { "flights", Brands.Travel }, { "railway", Brands.Travel },
            { "energy", Brands.Home }, { "electric", Brands.Home }, { "electricity", Brands.Home }, { "water", Brands.Home }, { "broadband", Brands.Home }, { "utilities", Brands.Home }, { "council", Brands.Home }, { "insurance", Brands.Home },
            { "music", Brands.Streaming }, { "streaming", Brands.Streaming }, { "tv", Brands.Streaming },
        };
        // "credit" counts only in "credit union" / "credit card"
        public static string CategoryOf(Item it)
        {
            if (it == null) return null;
            if (it.Type == "card" || it.Type == "bank" || it.Type == "wallet") return Brands.Money;
            if (it.Type != "login") return null;
            var b = Brands.For(it);
            if (b != null) return b.Category;
            var words = Brands.Words(it.Title).ToList();
            var h = it.Host;
            if (h != null)
            {
                var reg = Domain.Registrable(h) ?? h; var labels = h.Split('.');
                foreach (var l in labels.Take(Math.Max(1, labels.Length - 1))) words.AddRange(Brands.Words(l));
                var first = reg.Split('.')[0];
                if (first.Contains("bank") || first.Contains("creditunion")) return Brands.Money;
            }
            for (int i = 0; i < words.Count; i++)
            {
                string c; if (!Words.TryGetValue(words[i], out c)) continue;
                if (words[i] == "credit" && !(i + 1 < words.Count && (words[i + 1] == "union" || words[i + 1] == "card"))) continue;
                if (words[i] == "card" && it.Type == "login" && !(i > 0 && (words[i - 1] == "credit" || words[i - 1] == "debit"))) continue;
                return c;
            }
            return null;
        }
        // a folder you already have for a category ("Games" for Gaming, "Finance" for Money) - otherwise the category's own name
        static readonly Dictionary<string, string[]> Synonyms = new Dictionary<string, string[]> {
            { Brands.Gaming, new[] { "gaming", "games", "game", "gamer" } }, { Brands.Social, new[] { "social", "social media", "socials" } },
            { Brands.Email, new[] { "email", "e-mail", "mail", "emails" } }, { Brands.Shopping, new[] { "shopping", "shop", "shops", "stores" } },
            { Brands.Money, new[] { "money", "finance", "finances", "banking", "bank", "banks", "financial" } },
            { Brands.Streaming, new[] { "streaming & music", "streaming", "music", "entertainment", "tv", "media" } },
            { Brands.Work, new[] { "work & dev", "work", "dev", "development", "developer", "coding" } }, { Brands.Travel, new[] { "travel", "trips" } },
            { Brands.Home, new[] { "utilities & home", "home", "utilities", "bills", "household" } } };
        public static string FolderFor(string category, IEnumerable<string> folders)
        {
            string[] syn; if (!Synonyms.TryGetValue(category, out syn)) return category;
            foreach (var s in syn) { var f = folders.FirstOrDefault(x => string.Equals(x.Trim(), s, StringComparison.CurrentCultureIgnoreCase)); if (f != null) return f; }
            return category;
        }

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
            // folders
            foreach (var g in list.Where(i => string.IsNullOrEmpty(i.Folder)).Select(i => new { i, c = CategoryOf(i) }).Where(x => x.c != null).GroupBy(x => x.c))
            {
                var folder = FolderFor(g.Key, all.Folders); bool isNew = !all.Folders.Contains(folder);
                var items = g.Select(x => x.i).OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (items.Count < (isNew ? 2 : 1)) continue;
                o.Add(new Proposal { Kind = "folder", Key = "f|" + g.Key, Category = g.Key, Folder = folder, NewFolder = isNew, Items = items });
            }
            // merges
            foreach (var g in MergeGroups(list, SharedFolders(all))) o.Add(new Proposal { Kind = "merge", Key = "m|" + string.Join(",", g.Select(i => i.Id).OrderBy(x => x, StringComparer.Ordinal)), Items = g });
            return o.OrderBy(p => p.Kind == "folder" ? 0 : p.Kind == "website" ? 1 : 2).ThenBy(p => Array.IndexOf(Brands.Categories, p.Category ?? "")).ToList();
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
            public List<string> AddedFolders = new List<string>(), AddedLeaked = new List<string>();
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
                if (!d.Folders.Contains(p.Folder)) { d.Folders.Add(p.Folder); b.AddedFolders.Add(p.Folder); }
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
            foreach (var f in b.AddedFolders) if (!d.Items.Concat(d.Trash).Any(i => i.Folder == f)) d.Folders.Remove(f);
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
