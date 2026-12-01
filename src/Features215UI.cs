// Hallow Keys 2.15 - the window parts of "logos for popular sites and organize for me":
//  - tiles: the fetched site icon (only if Settings > Site icons is on and it's cached), then the built-in brand logo, then the letter tile
//  - on an item: "Add the website steampowered.com?" for a login with no website whose title names a brand, and "Put in Gaming?" after
//    saving a new item without a folder - each changes the item only when clicked
//  - the Organize for me page (folders by category, websites, duplicates to merge; tick boxes, Apply selected, Undo) and its card on a
//    cluttered Vault page
//  - SMART in the sidebar: Recently used, Missing website, Duplicates, Not in a folder (counts; hidden when empty)
//  - the Sort menu (Name, Recently used, Recently changed, Folder - remembered), Remove tag for ticked items
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace HallowKeys
{
    public partial class MainWindow
    {
        bool sortLoaded; string folderHintFor; Tidy.Batch lastBatch;
        readonly HashSet<string> orgOff = new HashSet<string>();   // proposals you unticked (item or group keys)

        // ---- tiles
        FrameworkElement BrandTile(Item it, double size)
        {
            var b = Brands.For(it);
            return b == null ? null : Brands.Tile(b, size);
        }

        // ---- sort (remembered in settings)
        void LoadSort()
        {
            if (sortLoaded) return; sortLoaded = true;
            sortCol = Tidy.Sorts.Contains(S.ListSort) ? S.ListSort : null; sortDesc = sortCol != null && S.ListSortDesc;
        }
        void SetSort(string col, bool desc)
        {
            sortCol = Tidy.Sorts.Contains(col) ? col : null; sortDesc = sortCol != null && desc; sortLoaded = true;
            S.ListSort = sortCol ?? ""; S.ListSortDesc = sortDesc; S.Save();
        }
        string EffectiveSort() { return sortCol ?? (view == "smart:recent" ? "used" : null); }
        bool EffectiveDesc() { return sortCol != null ? sortDesc : view == "smart:recent"; }
        Button SortButton()
        {
            var c = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Icons.Make("sort", 11, Muted); ic.VerticalAlignment = VerticalAlignment.Center; ic.Margin = new Thickness(0, 0, 7, 0); c.Children.Add(ic);
            c.Children.Add(new TextBlock { Text = "Sort: " + Tidy.SortName(sortCol) });
            var b = new Button { Style = St("Ghost"), Content = c, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(11, 6, 12, 6), ToolTip = "How the list is sorted (remembered)" };
            b.Click += (s, e) =>
            {
                var m = new ContextMenu();
                foreach (var col in new[] { null, "title", "used", "modified", "folder" })
                {
                    var k = col; var mi = new MenuItem { Header = Tidy.SortName(k), IsCheckable = true, IsChecked = sortCol == k };
                    mi.Click += (a, z) => { SetSort(k, Tidy.DescFirst(k)); ShowMain(); };
                    m.Items.Add(mi);
                }
                m.PlacementTarget = b; m.Placement = PlacementMode.Bottom; m.IsOpen = true;
            };
            return b;
        }

        // ---- SMART in the sidebar
        void SmartNav(StackPanel nav, Action<string, string, string, int> navBtn, VaultData scope)
        {
            var counts = Tidy.SmartCounts(scope, Vaults.UsageMap(vault.Data), DateTime.Now);
            if (counts.Values.All(n => n == 0) && !view.StartsWith("smart:")) return;
            nav.Children.Add(SideLabel("SMART"));   // v2.17
            var icons = new Dictionary<string, string> { { "recent", "clock-rotate-left" }, { "noweb", "link" }, { "dupes", "clone" }, { "nofolder", "folder-open" } };
            foreach (var v in Tidy.SmartViews) if (counts[v] > 0 || view == "smart:" + v) navBtn("smart:" + v, icons[v], Tidy.SmartName(v), counts[v]);
        }
        IEnumerable<Item> SmartItems(IEnumerable<Item> items, string id) { return Tidy.SmartFilter(items, id, Scope(), usageMap.Count > 0 ? usageMap : Vaults.UsageMap(vault.Data), DateTime.Now); }

        // ---- a card above the list: the Organize for me offer on a cluttered vault, or what a smart view can do
        void OrganizeBanner(DockPanel main)
        {
            if (vault == null || !string.IsNullOrEmpty(lastSearch)) return;
            string text = null, button = null; Action go = null; string second = null; Action go2 = null; string head = view == "all" ? "Tidy up your vault" : null, icon = "wand-magic-sparkles";
            if (view == "smart:dupes")
            {
                var m = Tidy.MergeGroups(BaseItems(), Tidy.SharedFolders(vault.Data)).Count;
                text = "The same account saved more than once." + (m > 0 ? " Organize for me can merge the copies of " + m + " login" + (m == 1 ? "" : "s") + " (same site and username) - nothing is lost, the extra copies go to the Trash." : "");
                if (m > 0) { button = "Merge in Organize for me"; go = () => { view = "organize"; ShowMain(); }; }
                second = "Review copies one by one"; go2 = () => { view = "duplicates"; ShowMain(); };
            }
            else if (view == "smart:noweb")
            {
                // v2.23: Fix missing websites - every login here in one list, with a suggestion for most
                int missing, suggested; FixCounts(out missing, out suggested);
                if (missing == 0) return;
                text = "Logins without a website don't fill in your browser. " + (suggested > 0 ? "Hallow Keys can suggest the website for " + suggested + " of these - check them and apply them in one go." : "Add them in one list, in one go.");
                button = "Fix them"; go = OpenFixSites; icon = "link";
            }
            else if (view == "all")
            {
                int fm, fs;
                if (FixCardOn(out fm, out fs))   // v2.23: 3 or more logins without a website - this card first
                {
                    head = fm + " logins have no website"; icon = "link"; text = FixCardText(fm, fs);
                    button = "Fix them"; go = OpenFixSites;
                    second = "Not now"; go2 = () => { S.FixSitesCardUntil = DateTime.Now.AddDays(14).ToString("o"); S.Save(); ShowMain(); };
                }
            }
            if (view == "all" && text == null)
            {
                if (DateTime.Now < ParseTime(S.OrganizeCardUntil)) return;
                var shown = BaseItems().ToList();
                var ps = Tidy.Propose(vault.Data, shown, HintsOffIds("site:"));
                int loose = shown.Count(i => i.Folder.Length == 0), sugg = ps.Sum(p => p.Kind == "folder" ? p.Items.Count : 1);
                if (sugg < 3 || (loose < 8 && vault.Data.Folders.Count > 0)) return;
                text = OrganizeSummary(ps) + " Nothing changes until you say so.";
                button = "Organize for me"; go = () => { view = "organize"; selected = null; ShowMain(); };
                second = "Not now"; go2 = () => { S.OrganizeCardUntil = DateTime.Now.AddDays(14).ToString("o"); S.Save(); ShowMain(); };
            }
            if (text == null) return;
            var card = new Border { Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 12, 14, 12), Margin = new Thickness(0, 0, 0, 12) };
            var d = new DockPanel(); card.Child = d;
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            if (button != null) { var b1 = new Button { Content = button, Style = St("Btn") }; b1.Click += (s, e) => go(); btns.Children.Add(b1); }   // v2.17: Create item is the one accent here
            if (second != null) { var b2 = new Button { Content = second, Style = St("Ghost"), Margin = new Thickness(6, 0, 0, 0) }; b2.Click += (s, e) => go2(); btns.Children.Add(b2); }
            DockPanel.SetDock(btns, Dock.Right); d.Children.Add(btns);
            FoldButtons(card, d, btns);   // v2.17: the buttons go under the text when the card is narrow
            var ic = Icons.Make(icon, 18, B(Program.AccentHex)); ic.VerticalAlignment = VerticalAlignment.Center; ic.Margin = new Thickness(0, 0, 12, 0); d.Children.Add(ic);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (head != null) tx.Children.Add(new TextBlock { Text = head, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            tx.Children.Add(new TextBlock { Text = text, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
            d.Children.Add(tx);
            DockPanel.SetDock(card, Dock.Top); main.Children.Add(card);
        }
        static string Lower1(string s) { return s.StartsWith("Today") || s.StartsWith("Yesterday") ? char.ToLowerInvariant(s[0]) + s.Substring(1) : s; }
        static DateTime ParseTime(string s) { DateTime t; return DateTime.TryParse(s, null, System.Globalization.DateTimeStyles.RoundtripKind, out t) ? t : DateTime.MinValue; }
        HashSet<string> HintsOffIds(string prefix) { return new HashSet<string>(S.HintsOff.Where(h => h.StartsWith(prefix)).Select(h => h.Substring(prefix.Length))); }
        static string OrganizeSummary(List<Proposal> ps)
        {
            var parts = new List<string>();
            int fi = ps.Where(p => p.Kind == "folder").Sum(p => p.Items.Count), fc = ps.Count(p => p.Kind == "folder"), w = ps.Count(p => p.Kind == "website"), m = ps.Count(p => p.Kind == "merge");
            if (fc > 0) parts.Add(fi + " item" + (fi == 1 ? "" : "s") + " into " + fc + " folder" + (fc == 1 ? "" : "s"));
            if (w > 0) parts.Add(w + " missing website" + (w == 1 ? "" : "s"));
            if (m > 0) parts.Add(m + " duplicate" + (m == 1 ? "" : "s") + " to merge");
            return parts.Count == 0 ? "Nothing to tidy." : "Organize for me suggests " + Join(parts) + ".";
        }
        static string Join(List<string> p) { return p.Count == 1 ? p[0] : string.Join(", ", p.Take(p.Count - 1)) + " and " + p[p.Count - 1]; }

        // ---- on an item: the website and folder suggestions (one click; "x" says no and it isn't asked again)
        void DetailHints(StackPanel sp, Item it)
        {
            var b = S.HintsOff.Contains("site:" + it.Id) ? null : Brands.SuggestSite(it);
            if (b != null)
                sp.Children.Add(HintChip(Brands.Tile(b, 18), "Add the website " + b.Site + "?", "Add", "So it fills in your browser and shows its logo. Nothing changes unless you click Add.",
                    () => { AddSuggestedSite(it, b); },
                    () => { SetNotSite(it, true); ShowDetail(); }));   // v2.24: the vault's shared list (and the settings mirror)
            else if (!S.HintsOff.Contains("site:" + it.Id) && SiteSuggest.Missing(it))   // v2.23: a sure guess from the title, a website field or the notes
            {
                var g = SiteSuggest.Best(it, SiteSuggest.MakeIndex(Scope().Items));
                if (g != null && g.Score >= SiteSuggest.Sure)
                    sp.Children.Add(HintChip(Icons.Make("link", 14, B(Program.AccentHex)), "Add the website " + g.Host + "?", "Add", g.Why + ". So it fills in your browser. Nothing changes unless you click Add.",
                        () => { if (SiteSuggest.Missing(it)) { it.Urls.RemoveAll(u => u.Trim().Length == 0); it.Urls.Add(g.Url); it.Updated = DateTime.Now; SaveVault("Added " + g.Host + " to \"" + it.Title + "\"."); ShowMain(); } },
                        () => { SetNotSite(it, true); ShowDetail(); }));
            }
            var cat = FolderHint(it);
            if (cat != null)
            {
                var folder = Tidy.FolderFor(cat, vault.Data.Folders);
                sp.Children.Add(HintChip(Icons.Make("folder", 14, B(Program.AccentHex)), "Put in " + folder + "?", "Move", vault.Data.Folders.Contains(folder) ? "Moves it into your " + folder + " folder." : "Makes a " + folder + " folder and moves it there.",
                    () => { var n = Tidy.SetFolder(vault.Data, new List<Item> { it }, folder, DateTime.Now); folderHintFor = null; SaveVault("\"" + it.Title + "\" is in " + folder + "."); ShowMain(); },
                    () => { folderHintFor = null; ShowDetail(); }));
            }
        }
        // the category of a new item saved without a folder (only right after saving it)
        string FolderHint(Item it) { return it != null && folderHintFor == it.Id && it.Folder.Length == 0 ? Tidy.CategoryOf(it) : null; }
        void AfterNewItemSaved(Item e) { folderHintFor = e.Folder.Length == 0 && Tidy.CategoryOf(e) != null ? e.Id : null; }
        string AddSuggestedSite(Item it, Brand b)
        {
            if (it.Urls.Any(u => Domain.HostOf(u) != null)) return null;
            it.Urls.RemoveAll(u => u.Trim().Length == 0); it.Urls.Add(b.Url); it.Updated = DateTime.Now;
            SaveVault("Added " + b.Site + " to \"" + it.Title + "\"."); ShowMain();
            return b.Url;
        }
        Border HintChip(FrameworkElement icon, string text, string action, string tip, Action yes, Action no)
        {
            var d = new DockPanel();
            var x = new Button { Style = St("Nav"), Padding = new Thickness(6, 4, 6, 4), Content = Icons.Make("xmark", 10, Muted), ToolTip = "No thanks", VerticalAlignment = VerticalAlignment.Center };
            x.Click += (s, e) => no(); DockPanel.SetDock(x, Dock.Right); d.Children.Add(x);
            var add = new Button { Content = action, Style = St("Btn"), Padding = new Thickness(10, 2, 10, 2), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0) };
            add.Click += (s, e) => yes(); DockPanel.SetDock(add, Dock.Right); d.Children.Add(add);
            icon.Margin = new Thickness(0, 0, 9, 0); icon.VerticalAlignment = VerticalAlignment.Center; d.Children.Add(icon);
            d.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            return new Border { Background = (Brush)FindResource("PanelHi"), CornerRadius = new CornerRadius(9), Padding = new Thickness(10, 6, 6, 6), Margin = new Thickness(0, 0, 0, 10), Child = d, ToolTip = tip };
        }

        // ---- the Organize for me page
        int ProposalCount() { return CurrentProposals().Sum(p => p.Kind == "folder" ? p.Items.Count : 1); }   // the same number Apply selected shows
        List<Proposal> CurrentProposals() { return Tidy.Propose(vault.Data, Scope().Items, HintsOffIds("site:")); }
        static string ItemKey(Proposal p, Item it) { return p.Kind == "folder" ? "f|" + it.Id : p.Key; }
        UIElement OrganizePage()
        {
            ScrollViewer sv;
            var sp = Page("Organize for me", "Suggestions to tidy your vault: folders for the kind of site, websites for logins that have none, and duplicates to merge. Nothing changes until you tick what you want and click Apply selected - and Undo puts it all back.", out sv);
            if (lastBatch != null)
            {
                var done = new DockPanel();
                var undo = new Button { Content = "Undo", Style = St("Btn"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), ToolTip = "Puts every item this changed back the way it was" };
                undo.Click += (s, e) => UndoOrganize();
                DockPanel.SetDock(undo, Dock.Right); done.Children.Add(undo);
                done.Children.Add(new TextBlock { Text = "Done: " + lastBatch.Summary, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = B("#6ED28C") });
                sp.Children.Add(Card(done));
            }
            var ps = CurrentProposals();
            if (ps.Count == 0) { sp.Children.Add(new TextBlock { Text = vault.Data.Items.Count == 0 ? "Nothing here yet - import from NordPass or add items first." : "Nothing to tidy - your items have folders, logins have websites and there are no duplicates to merge.", Foreground = Muted, TextWrapping = TextWrapping.Wrap }); return sv; }
            // the bar: Apply selected (n), tick / untick all
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            var keys = ps.SelectMany(p => p.Kind == "folder" ? p.Items.Select(i => ItemKey(p, i)) : new[] { p.Key }).ToList();
            int on = keys.Count(k => !orgOff.Contains(k));
            var apply = new Button { Content = "Apply selected (" + on + ")", Style = St("Accent"), IsEnabled = on > 0, Padding = new Thickness(16, 7, 16, 7) };
            apply.Click += (s, e) => ApplyOrganize(ps);
            bar.Children.Add(apply);
            var all = new Button { Content = on == keys.Count ? "Untick all" : "Tick all", Style = St("Btn"), Margin = new Thickness(8, 0, 0, 0) };
            all.Click += (s, e) => { if (on == keys.Count) foreach (var k in keys) orgOff.Add(k); else orgOff.Clear(); ShowMain(); };
            bar.Children.Add(all);
            bar.Children.Add(new TextBlock { Text = OrganizeSummary(ps), Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(bar);
            // folders
            var fps = ps.Where(p => p.Kind == "folder").ToList();
            if (fps.Count > 0)
            {
                sp.Children.Add(Section("Folders", "folder", "By the kind of site. Only items that aren't in a folder yet."));
                foreach (var p in fps)
                {
                    var prop = p; var box = new StackPanel();
                    var ik = prop.Items.Select(i => ItemKey(prop, i)).ToList(); int n = ik.Count(k => !orgOff.Contains(k));
                    var head = new CheckBox { Style = St("Tick"), IsChecked = n == ik.Count ? true : n == 0 ? false : (bool?)null, VerticalAlignment = VerticalAlignment.Center };
                    head.Click += (s, e) => { if (n == ik.Count) foreach (var k in ik) orgOff.Add(k); else foreach (var k in ik) orgOff.Remove(k); ShowMain(); };
                    var hr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                    hr.Children.Add(head);
                    var fi = Icons.Make("folder", 15, B(Program.AccentHex)); fi.Margin = new Thickness(8, 0, 8, 0); fi.VerticalAlignment = VerticalAlignment.Center; hr.Children.Add(fi);
                    hr.Children.Add(new TextBlock { Text = prop.Folder + "  -  " + (prop.NewFolder ? "new folder, " : "your folder, ") + prop.Items.Count + " item" + (prop.Items.Count == 1 ? "" : "s"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                    box.Children.Add(hr);
                    var wrap = new WrapPanel { Margin = new Thickness(26, 0, 0, 0) };
                    foreach (var it in prop.Items) wrap.Children.Add(ItemTick(ItemKey(prop, it), it, null, 236));
                    box.Children.Add(wrap);
                    sp.Children.Add(Card(box));
                }
            }
            // websites
            var wps = ps.Where(p => p.Kind == "website").ToList();
            if (wps.Count > 0)
            {
                sp.Children.Add(Section("Websites", "link", "Logins without a website, matched by their name. With a website they fill in your browser."));
                var box = new StackPanel();
                foreach (var p in wps) box.Children.Add(ItemTick(p.Key, p.Items[0], "add " + p.Brand.Site, 0));
                sp.Children.Add(Card(box));
            }
            // duplicates
            var mps = ps.Where(p => p.Kind == "merge").ToList();
            if (mps.Count > 0)
            {
                sp.Children.Add(Section("Duplicates", "clone", "The same site and username saved more than once. Merging keeps the newest copy with the newest password; the other passwords go into its password history, and websites, tags, notes, your own fields, files and 2FA keys are combined. The extra copies go to the Trash."));
                foreach (var p in mps)
                {
                    var prop = p; var box = new StackPanel();
                    var hr = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                    var t = new CheckBox { Style = St("Tick"), IsChecked = !orgOff.Contains(prop.Key), VerticalAlignment = VerticalAlignment.Center };
                    t.Click += (s, e) => { if (!orgOff.Remove(prop.Key)) orgOff.Add(prop.Key); ShowMain(); };
                    hr.Children.Add(t);
                    var tile = Tile(prop.Items[0], 24); tile.Margin = new Thickness(8, 0, 10, 0); hr.Children.Add(tile);
                    bool samePw = prop.Items.All(x => x.Password == prop.Items[0].Password);
                    hr.Children.Add(new TextBlock { Text = "Merge " + prop.Items.Count + " copies of " + prop.Items[0].Title + (prop.Items[0].Username.Length > 0 ? " (" + prop.Items[0].Username + ")" : "") + (samePw ? "  -  same password" : "  -  different passwords: the newest stays"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                    box.Children.Add(hr);
                    bool first = true;
                    foreach (var it in prop.Items)
                    {
                        box.Children.Add(new TextBlock { Text = (first ? "Kept:  " : "To the Trash:  ") + it.Title + "  -  " + (it.Host ?? "") + "  -  changed " + Lower1(WhenText(it.Updated)) + (it.Totp.Length > 0 ? "  -  2FA" : "") + (it.Files.Count > 0 ? "  -  " + it.Files.Count + " file(s)" : ""), Foreground = first ? (Brush)FindResource("Text") : Muted, Margin = new Thickness(60, 1, 0, 1), TextTrimming = TextTrimming.CharacterEllipsis });
                        first = false;
                    }
                    // v2.25: a copy saved for another site too: merging adds that site to the kept login - said out loud, never silently
                    var keepIt = prop.Items.OrderByDescending(x => x.Updated).First(); var extraSites = SiteNote225.Added(keepIt, prop.Items.Where(x => x != keepIt));
                    if (extraSites.Count > 0)
                        box.Children.Add(new TextBlock { Text = "Also adds " + string.Join(", ", extraSites) + " to your " + string.Join(" / ", SiteNote225.Sites(keepIt).Take(2)) + " login (a copy has it saved) - untick if that site isn't this account.", Foreground = B("#F0BE5A"), Margin = new Thickness(60, 4, 0, 1), TextWrapping = TextWrapping.Wrap });
                    sp.Children.Add(Card(box));
                }
            }
            return sv;
        }
        UIElement Section(string title, string icon, string sub)
        {
            var s = new StackPanel { Margin = new Thickness(0, 6, 0, 8) };
            s.Children.Add(Icons.WithText(icon, title, 14, (Brush)FindResource("Text"))); ((StackPanel)s.Children[0]).Children.OfType<TextBlock>().First().FontWeight = FontWeights.SemiBold;
            ((StackPanel)s.Children[0]).Children.OfType<TextBlock>().First().FontSize = 15;
            s.Children.Add(new TextBlock { Text = sub, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            return s;
        }
        FrameworkElement ItemTick(string key, Item it, string extra, double width)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 12, 3) };
            if (width > 0) row.Width = width;
            var t = new CheckBox { Style = St("Tick"), IsChecked = !orgOff.Contains(key), VerticalAlignment = VerticalAlignment.Center };
            t.Click += (s, e) => { if (!orgOff.Remove(key)) orgOff.Add(key); ShowMain(); };
            row.Children.Add(t);
            var tile = Tile(it, 22); tile.Margin = new Thickness(8, 0, 8, 0); row.Children.Add(tile);
            if (extra != null) { var ex = new TextBlock { Text = extra, Foreground = B(Program.AccentHex), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) }; DockPanel.SetDock(ex, Dock.Right); row.Children.Add(ex); }
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            tx.Children.Add(new TextBlock { Text = it.Title, TextTrimming = TextTrimming.CharacterEllipsis });
            var sub = Subtitle(it); if (sub.Length > 0) tx.Children.Add(new TextBlock { Text = sub, Foreground = Muted, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
            row.Children.Add(tx);
            if (extra != null) row.HorizontalAlignment = HorizontalAlignment.Stretch;
            return row;
        }
        // what's ticked, as proposals (a folder proposal with only its ticked items)
        List<Proposal> Chosen(List<Proposal> ps)
        {
            var o = new List<Proposal>();
            foreach (var p in ps)
            {
                if (p.Kind == "folder")
                {
                    var items = p.Items.Where(i => !orgOff.Contains(ItemKey(p, i))).ToList();
                    if (items.Count > 0) o.Add(new Proposal { Kind = p.Kind, Key = p.Key, Category = p.Category, Folder = p.Folder, NewFolder = p.NewFolder, Items = items });
                }
                else if (!orgOff.Contains(p.Key)) o.Add(p);
            }
            return o;
        }
        Tidy.Batch ApplyOrganize(List<Proposal> ps)
        {
            var chosen = Chosen(ps); if (chosen.Count == 0) return null;
            if (!Snap.On) Versions.MaybeKeep(vault.Path, true);   // an encrypted snapshot of the vault as it was (Settings > Restore an older version), besides Undo
            var b = Tidy.Apply(vault.Data, chosen, DateTime.Now);
            if (selected != null && !vault.Data.Items.Contains(selected)) selected = null;
            lastBatch = b; orgOff.Clear(); picked.Clear();
            TestLog("organize: " + b.Moved + " moved, " + b.Websites + " websites, " + b.Merged + " merged");
            SaveVault(b.Summary + " Undo is on the Organize for me page."); ShowMain();
            return b;
        }
        string UndoOrganize()
        {
            if (lastBatch == null) return "nothing to undo";
            int skipped; var n = Tidy.Undo(vault.Data, lastBatch, out skipped); lastBatch = null;
            if (selected != null && !vault.Data.Items.Contains(selected)) selected = null;
            SaveVault("Undone: " + n + " item" + (n == 1 ? "" : "s") + " back as they were." + (skipped > 0 ? " " + skipped + " you changed since were left as they are." : "")); ShowMain();
            return n + " " + skipped;
        }

        // ---- bulk: Remove tag (a menu of the ticked items' tags)
        void BulkRemoveTagMenu(Button b)
        {
            var list = PickedItems(); var tags = list.SelectMany(i => i.Tags).GroupBy(t => t, StringComparer.CurrentCultureIgnoreCase).Select(g => g.First()).OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase).ToList();
            var m = new ContextMenu();
            foreach (var t in tags) { var tag = t; var mi = new MenuItem { Header = "#" + tag }; mi.Click += (s, e) => BulkRemoveTag(tag); m.Items.Add(mi); }
            m.PlacementTarget = b; m.Placement = PlacementMode.Bottom; m.IsOpen = true;
        }
        void BulkRemoveTag(string tag)
        {
            var list = PickedItems(); var n = Tidy.RemoveTag(list, tag, DateTime.Now);
            SaveVault("Removed #" + tag + " from " + n + " item" + (n == 1 ? "" : "s") + "."); ShowMain();
        }

        // ---- developer tests only (inside HALLOW_KEYS_TESTDIR): counts and titles of made-up items, never a secret
        string OrgTestCmd(string cmd, string arg)
        {
            if (KeysSettings.TestDir == null) return "error unknown command";
            if (vault == null) return "error locked";
            Func<string, Item> byTitle = t => vault.Data.Items.FirstOrDefault(i => i.Title == t);
            switch (cmd)
            {
                case "orgtest-state":
                    {
                        view = "all"; tab = "all"; lastSearch = ""; selected = null; editing = null; ShowMain();
                        int brand = 0, letters = 0;
                        foreach (var row in listPanel.Children.OfType<FrameworkElement>()) foreach (var bd in Walk(row).OfType<Border>()) { var tg = bd.Tag as string; if (tg == null) continue; if (tg == "brand:letter") letters++; else if (tg.StartsWith("brand:")) brand++; }
                        var ps = CurrentProposals(); var sc = Tidy.SmartCounts(Scope(), Vaults.UsageMap(vault.Data), DateTime.Now);
                        return "ok " + Family.Json(new Dictionary<string, object> {
                            { "items", vault.Data.Items.Count }, { "trash", vault.Data.Trash.Count }, { "folders", vault.Data.Folders.Count }, { "rows", listPanel.Children.Count }, { "brandTiles", brand }, { "brandLetters", letters },
                            { "fetches", SiteIcons.Fetches }, { "siteIcons", S.SiteIcons }, { "sort", sortCol ?? "" }, { "desc", sortDesc },
                            { "recent", sc["recent"] }, { "noweb", sc["noweb"] }, { "dupes", sc["dupes"] }, { "nofolder", sc["nofolder"] },
                            { "pFolders", ps.Count(p => p.Kind == "folder") }, { "pFolderItems", ps.Where(p => p.Kind == "folder").Sum(p => p.Items.Count) }, { "pWebsites", ps.Count(p => p.Kind == "website") }, { "pMerges", ps.Count(p => p.Kind == "merge") },
                            { "folderNames", ps.Where(p => p.Kind == "folder").Select(p => (object)p.Folder).ToList() }, { "undo", lastBatch != null }, { "first", lastList.Count > 0 ? lastList[0].Title : "" } });
                    }
                case "orgtest-apply":
                    {
                        var ps = CurrentProposals(); orgOff.Clear();
                        if (arg.Length > 0 && arg != "all") foreach (var p in ps) if (!arg.Split(',').Contains(p.Kind)) { if (p.Kind == "folder") foreach (var i in p.Items) orgOff.Add(ItemKey(p, i)); else orgOff.Add(p.Key); }
                        view = "organize"; ShowMain();
                        var b = ApplyOrganize(ps); if (b == null) return "error nothing chosen";
                        return "ok " + Family.Json(new Dictionary<string, object> { { "moved", b.Moved }, { "folders", b.Folders }, { "websites", b.Websites }, { "merged", b.Merged }, { "before", b.Before.Count } });
                    }
                case "orgtest-undo": { view = "organize"; ShowMain(); var r = UndoOrganize(); return r.StartsWith("nothing") ? "error " + r : "ok " + r; }
                case "orgtest-sort": { var a = arg.Split(' '); SetSort(a[0] == "none" ? null : a[0], a.Length > 1 ? a[1] == "desc" : Tidy.DescFirst(a[0])); ShowMain(); return "ok"; }
                case "orgtest-addsite": { var it = byTitle(arg); if (it == null) return "error no such item"; var b = S.HintsOff.Contains("site:" + it.Id) ? null : Brands.SuggestSite(it); if (b == null) return "error no suggestion"; return "ok " + AddSuggestedSite(it, b); }
                case "orgtest-nosite": { var it = byTitle(arg); if (it == null) return "error no such item"; SetNotSite(it, true); return "ok"; }
                case "orgtest-newitem":
                    {
                        var it = new Item { Title = arg, Type = "login", Username = "made-up-user" }; Vaults.Put(it, Vaults.DefaultFor(vault.Data, curVault, Travel));
                        vault.Data.Items.Add(it); AfterNewItemSaved(it); selected = it; SaveVault(null); ShowMain();
                        var cat = FolderHint(it); return "ok " + (cat == null ? "none" : Tidy.FolderFor(cat, vault.Data.Folders));
                    }
                case "orgtest-bulk":
                    {
                        var a = arg.Split('|'); if (a.Length < 3) return "error usage";
                        picked.Clear(); foreach (var t in a[2].Split(',')) { var it = byTitle(t); if (it != null) picked.Add(it.Id); }
                        if (a[0] == "folder") BulkFolder(a[1]);
                        else if (a[0] == "addtag") { var list = PickedItems(); var n = Tidy.AddTags(list, Organize.ParseTags(a[1]), DateTime.Now); SaveVault(null); }
                        else if (a[0] == "removetag") BulkRemoveTag(a[1]);
                        else if (a[0] == "fav") { var list = PickedItems(); Tidy.SetFavourite(list, a[1] == "on", DateTime.Now); SaveVault(null); }
                        else return "error unknown op";
                        picked.Clear(); return "ok";
                    }
            }
            return "error unknown command";
        }
        static IEnumerable<DependencyObject> Walk(DependencyObject d)
        {
            yield return d;
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) foreach (var x in Walk(c)) yield return x;
        }

        // ---- developer snapshots (made-up data only, nothing fetched, nothing saved)
        public static VaultData FakeData215()
        {
            var d = new VaultData(); d.Folders.Add("Games");
            Func<string, string, string, string, Item> L = (title, url, user, folder) => { var it = new Item { Title = title, Type = "login", Username = user, Password = "made-up-" + title.Length + "-pass", Folder = folder ?? "" }; if (url != null) it.Urls.Add(url); d.Items.Add(it); return it; };
            L("Steam", "https://store.steampowered.com", "player.one@example.com", "Games").Favorite = true;
            L("Discord", "https://discord.com/login", "player.one@example.com", null);
            L("GitHub", "https://github.com/login", "alex-example", null);
            L("Spotify", "https://accounts.spotify.com", "alex@example.com", null);
            L("PayPal", "https://www.paypal.com", "alex@example.com", null);
            L("Amazon", "https://www.amazon.co.uk", "alex@example.com", null);
            L("Gmail", "https://mail.google.com", "alex.example@gmail.com", null);
            L("Microsoft account", "https://login.live.com", "alex@example.com", null);
            L("Netflix", "https://www.netflix.com", "alex@example.com", null);
            L("Twitch", "https://www.twitch.tv", "playerone", null);
            L("Reddit", "https://www.reddit.com", "player_one", null);
            L("Example Credit Union", "https://online.examplecu.example", "alex-cu", null);
            L("Example Bank", "https://www.examplebank.example", "alex-bank", null);
            // from a NordPass import: names, no website
            L("Xbox Live", null, "player.one@example.com", null);
            L("PSN", null, "player.one@example.com", null);
            L("Epic Games", null, "player.one@example.com", null);
            L("Battle.net", null, "player.one@example.com", null);
            L("My router", null, "admin", null);
            // the same Discord saved twice (an older copy with another password)
            var old = L("Discord", "https://discord.com", "Player.One@example.com ", null); old.Updated = DateTime.Now.AddDays(-200); old.PasswordChanged = DateTime.Now.AddDays(-400); old.Password = "made-up-older-pass"; old.Tags.Add("chat");
            var now = DateTime.UtcNow; int k = 0;
            foreach (var it in d.Items.Take(9)) { Vaults.MarkUsed(d, it.Id, now.AddHours(-(k * k * 9 + 1))); k++; }
            return d;
        }
        void SnapExtra215(MainWindow unused)
        {
            Action<MainWindow, string> big = (w, n) => Snap.Save(w, Path.Combine(snapDir, n), 1280, 760);
            Action<MainWindow, string> tall = (w, n) => Snap.Save(w, Path.Combine(snapDir, n), 1280, 1500);
            var w5 = new MainWindow(false, true); w5.vault = new Vault { Data = FakeData215() }; w5.S.SyncOn = false; w5.S.SafetySnoozeUntil = DateTime.Now.AddDays(7).ToString("o");
            w5.view = "all"; w5.ShowMain(); big(w5, "v215-logos.png");
            w5.selected = w5.vault.Data.Items.First(i => i.Title == "PSN"); w5.ShowMain(); big(w5, "v215-website-hint.png");
            var nw = w5.vault.Data.Items.First(i => i.Title == "Twitch"); w5.folderHintFor = nw.Id; w5.selected = nw; w5.ShowMain(); big(w5, "v215-folder-hint.png"); w5.folderHintFor = null;
            w5.selected = null; w5.view = "organize"; w5.ShowMain(); tall(w5, "v215-organize.png");
            w5.orgOff.Add("f|" + w5.vault.Data.Items.First(i => i.Title == "Reddit").Id); w5.ShowMain(); big(w5, "v215-organize-unticked.png"); w5.orgOff.Clear();
            w5.ApplyOrganize(w5.CurrentProposals()); w5.view = "organize"; w5.ShowMain(); big(w5, "v215-organize-done.png");
            w5.view = "all"; w5.ShowMain(); big(w5, "v215-after-organize.png");
            w5.UndoOrganize();
            foreach (var v in Tidy.SmartViews) { w5.view = "smart:" + v; w5.ShowMain(); big(w5, "v215-smart-" + v + ".png"); }
            w5.view = "all"; w5.sortCol = "used"; w5.sortDesc = true; w5.ShowMain(); big(w5, "v215-sort-used.png"); w5.sortCol = null;
            foreach (var it in w5.vault.Data.Items.Where(i => i.Title == "Discord")) { w5.picked.Add(it.Id); it.Tags.Add("chat"); }
            w5.ShowMain(); big(w5, "v215-bulk-bar.png"); w5.picked.Clear();
            w5.view = "settings"; w5.ShowMain(); Snap.Save(w5, Path.Combine(snapDir, "v215-settings.png"), 1280, 2600);
        }
    }
}
