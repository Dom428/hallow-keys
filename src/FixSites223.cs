// Hallow Keys 2.23 - "Fix missing websites": one screen for every login without a website (the window parts; the suggestions are in
// Sites223.cs). Reached from a card on the Vault page ("12 logins have no website"), SMART > Missing website and Password Health.
//  - each row: the best website already filled in and editable, how sure Hallow Keys is and why ("From the title", "From your notes"),
//    other guesses one click away, Apply (ticked for sure and likely guesses), Skip, and "Not a website" (Wi-Fi, a game launcher's
//    account...: never asked again - "Ask again" at the bottom brings it back; 2.24: kept in the vault, shared with your other PCs and
//    the phone - Phone224.cs / Phone224UI.cs - with this PC's settings list as a mirror)
//  - Apply all: an encrypted snapshot of the vault first (Settings > Restore an older version), then one batch like Organize for me
//    (Tidy.Apply / Tidy.Undo): Undo puts every login back as a new change, so sync carries it to your other PCs, and leaves alone a
//    login you changed since
//  - Settings > Autofill and autosave > "Offer to add a website when you use a login that has none" (learn as you go, on by default)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowKeys
{
    public partial class MainWindow
    {
        class SiteFixRow { public string Id, Text; public bool On, Skipped, Touched; public List<SiteGuess> Guesses = new List<SiteGuess>(); public TextBlock Hint; public Border Box; }
        Dictionary<string, SiteFixRow> fixRows;   // the rows while the screen is open (what you typed and ticked)
        Tidy.Batch lastFixBatch;
        Button fixApply; TextBlock fixSummary;
        public const int FixMaxRows = 300;

        // logins without a website you can see (Travel Mode, the vault picked), and the ones you said aren't websites
        List<Item> MissingSiteItems() { return Scope().Items.Where(SiteSuggest.Missing).Where(i => !S.HintsOff.Contains("site:" + i.Id)).ToList(); }
        List<Item> NotWebsiteItems() { return Scope().Items.Where(SiteSuggest.Missing).Where(i => S.HintsOff.Contains("site:" + i.Id)).OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).ToList(); }
        // counts for the cards (worked out again only when the vault or the "not a website" list changed)
        Tuple<string, int, int> fixCountCache;
        void FixCounts(out int missing, out int suggested)
        {
            var list = MissingSiteItems();
            var key = saveSeq + "|" + vault.Data.Items.Count + "|" + list.Count + "|" + S.HintsOff.Count + "|" + (curVault ?? "") + "|" + Travel;
            if (fixCountCache == null || fixCountCache.Item1 != key)
            {
                var ix = SiteSuggest.MakeIndex(Scope().Items);
                fixCountCache = Tuple.Create(key, list.Count, list.Count(i => { var g = SiteSuggest.Best(i, ix); return g != null && g.Score >= SiteSuggest.Likely; }));
            }
            missing = fixCountCache.Item2; suggested = fixCountCache.Item3;
        }
        void OpenFixSites() { view = "fixsites"; selected = null; editing = null; fixRows = null; ShowMain(); }

        void PrepareFixRows()
        {
            var items = MissingSiteItems(); var ix = SiteSuggest.MakeIndex(Scope().Items);
            var old = fixRows ?? new Dictionary<string, SiteFixRow>(); var rows = new Dictionary<string, SiteFixRow>();
            foreach (var it in items)
            {
                SiteFixRow r;
                if (old.TryGetValue(it.Id, out r)) { rows[it.Id] = r; continue; }
                r = new SiteFixRow { Id = it.Id, Guesses = SiteSuggest.Guesses(it, ix) };
                var g = r.Guesses.FirstOrDefault();
                r.Text = g == null ? "" : g.Url; r.On = g != null && g.Score >= SiteSuggest.Likely;
                rows[it.Id] = r;
            }
            fixRows = rows;
        }
        static int FixRank(SiteFixRow r) { var g = r.Guesses.FirstOrDefault(); return g == null ? -1 : g.Score; }
        List<Item> FixOrder()
        {
            var byId = Scope().Items.Where(i => fixRows.ContainsKey(i.Id)).ToDictionary(i => i.Id);
            return fixRows.Values.Where(r => byId.ContainsKey(r.Id)).OrderByDescending(FixRank).ThenBy(r => byId[r.Id].Title, StringComparer.CurrentCultureIgnoreCase).Select(r => byId[r.Id]).ToList();
        }
        int FixApplyCount() { return fixRows == null ? 0 : FixOrder().Take(FixMaxRows).Count(i => { var r = fixRows[i.Id]; return r.On && !r.Skipped && SiteSuggest.Normalize(r.Text) != null; }); }
        void UpdateFixBar()
        {
            int n = FixApplyCount();
            if (fixApply != null) { fixApply.Content = "Apply all (" + n + ")"; fixApply.IsEnabled = n > 0; }
        }

        UIElement FixSitesPage()
        {
            ScrollViewer sv;
            var sp = Page("Fix missing websites", "Logins without a website don't fill in your browser. Hallow Keys suggests one for each from what it already knows - the title, your notes, the names of popular sites - nothing is looked up online. Check them, then Apply all; Undo puts everything back.", out sv);
            if (fixRows == null) PrepareFixRows();
            if (lastFixBatch != null)
            {
                var done = new DockPanel();
                var undo = new Button { Content = "Undo", Style = St("Btn"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), ToolTip = "Puts every login this changed back the way it was" };
                undo.Click += (s, e) => UndoFix();
                DockPanel.SetDock(undo, Dock.Right); done.Children.Add(undo);
                done.Children.Add(new TextBlock { Text = "Done: " + lastFixBatch.Summary, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = B("#6ED28C") });
                sp.Children.Add(Card(done));
            }
            var order = FixOrder();
            if (order.Count == 0)
            {
                sp.Children.Add(new TextBlock { Text = vault.Data.Items.Count == 0 ? "Nothing here yet - import from NordPass or add logins first." : "Every login has a website.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
                FixNotWebsitesSection(sp);
                return sv;
            }
            // the bar: Apply all (n) and what's in the list
            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            fixApply = new Button { Style = St("Accent"), Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(0, 0, 14, 4), ToolTip = "Adds the ticked websites (a snapshot of the vault is kept, and Undo puts them back)" };
            fixApply.Click += (s, e) => ApplyFix();
            bar.Children.Add(fixApply);
            int sure = order.Count(i => FixRank(fixRows[i.Id]) >= SiteSuggest.Sure), likely = order.Count(i => { var k = FixRank(fixRows[i.Id]); return k >= SiteSuggest.Likely && k < SiteSuggest.Sure; }), unsure = order.Count(i => { var k = FixRank(fixRows[i.Id]); return k >= 0 && k < SiteSuggest.Likely; }), none = order.Count(i => FixRank(fixRows[i.Id]) < 0);
            var parts = new List<string>(); if (sure > 0) parts.Add(sure + " sure"); if (likely > 0) parts.Add(likely + " likely"); if (unsure > 0) parts.Add(unsure + " not sure"); if (none > 0) parts.Add(none + " without a guess");
            fixSummary = new TextBlock { Text = order.Count + " login" + (order.Count == 1 ? "" : "s") + ": " + string.Join(", ", parts) + "." + (unsure > 0 ? " Not-sure guesses aren't ticked - check them first." : ""), Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 520, Margin = new Thickness(0, 0, 0, 4) };
            bar.Children.Add(fixSummary);
            sp.Children.Add(bar);
            foreach (var it in order.Take(FixMaxRows)) sp.Children.Add(FixRowView(it, fixRows[it.Id]));
            if (order.Count > FixMaxRows) sp.Children.Add(new TextBlock { Text = "Showing " + FixMaxRows + " of " + order.Count + ". Apply these, and the rest show up here.", Foreground = Muted, Margin = new Thickness(0, 4, 0, 12) });
            UpdateFixBar();
            FixNotWebsitesSection(sp);
            return sv;
        }
        static readonly Dictionary<string, string> LevelColor = new Dictionary<string, string> { { "sure", "#6ED28C" }, { "likely", "#F0BE5A" }, { "unsure", "#A98BE0" } };
        UIElement FixRowView(Item it, SiteFixRow r)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var tile = Tile(it, 28); tile.VerticalAlignment = VerticalAlignment.Top; tile.Margin = new Thickness(0, 2, 12, 0); g.Children.Add(tile);
            var mid = new StackPanel(); Grid.SetColumn(mid, 1); g.Children.Add(mid);
            mid.Children.Add(new TextBlock { Text = it.Title.Length > 0 ? it.Title : "(no title)", FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            if (it.Username.Length > 0) mid.Children.Add(new TextBlock { Text = it.Username, Foreground = Muted, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis });
            var box = new TextBox { Style = St("Field"), Text = r.Text, Margin = new Thickness(0, 6, 0, 0), ToolTip = "The website to add - change it if it's wrong" };
            mid.Children.Add(box);
            var foot = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            r.Hint = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5, Margin = new Thickness(0, 0, 12, 2), TextWrapping = TextWrapping.Wrap };
            foot.Children.Add(r.Hint);
            mid.Children.Add(foot);
            // other guesses
            var others = r.Guesses.Where(x => !string.Equals(x.Url, r.Text, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
            if (others.Count > 0)
            {
                var alt = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
                alt.Children.Add(new TextBlock { Text = "Or:", Foreground = Muted, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
                foreach (var o in others)
                {
                    var og = o; var b = new Button { Content = og.Site, Style = St("Ghost"), Padding = new Thickness(8, 2, 8, 2), FontSize = 11.5, ToolTip = SiteSuggest.LevelText(og.Level) + " - " + og.Why };
                    b.Click += (s, e) => { r.Text = og.Url; r.On = true; r.Skipped = false; r.Touched = true; ShowMain(); };
                    alt.Children.Add(b);
                }
                mid.Children.Add(alt);
            }
            // Apply / Skip / Not a website
            var right = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top, MinWidth = 112 }; Grid.SetColumn(right, 2); g.Children.Add(right);
            var tick = new SwitchBox { Content = "Apply", Style = St("Tick"), IsChecked = r.On && !r.Skipped, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Add this website when you click Apply all" };
            var tickRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 4), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
            var tickText = new TextBlock { Text = "Apply", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            tickRow.Children.Add(tick); tickRow.Children.Add(tickText);
            tickText.MouseLeftButtonUp += (s, e) => { tick.IsChecked = tick.IsChecked != true; tick.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, tick)); };
            right.Children.Add(tickRow);
            var skip = new Button { Content = r.Skipped ? "Skipped" : "Skip", Style = St("Ghost"), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 3, 8, 3), ToolTip = "Leave this login as it is for now" };
            var notSite = new Button { Content = "Not a website", Style = St("Ghost"), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 3, 8, 3), ToolTip = "Wi-Fi, a game launcher's account, a PIN... - never asked again (you can undo it at the bottom)" };
            right.Children.Add(skip); right.Children.Add(notSite);
            var card = new Border { Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 12, 12, 12), Margin = new Thickness(0, 0, 0, 8), Child = g, Opacity = r.Skipped ? 0.55 : 1, Tag = "fixrow:" + it.Id };
            r.Box = card;
            Action refresh = () =>
            {
                var norm = SiteSuggest.Normalize(r.Text); var top = r.Guesses.FirstOrDefault(x => string.Equals(x.Url, r.Text, StringComparison.OrdinalIgnoreCase));
                r.Hint.Inlines.Clear();
                if (r.Text.Trim().Length == 0) { r.Hint.Foreground = Muted; r.Hint.Text = r.Guesses.Count == 0 ? "No guess - type the website, or mark it Not a website" : "Type the website"; return; }
                if (norm == null) { r.Hint.Foreground = B("#F0BE5A"); r.Hint.Text = "That isn't a web address yet (for example example.com)"; return; }
                if (top != null && !r.Touched)
                {
                    var dot = new System.Windows.Documents.Run("●  ") { Foreground = B(LevelColor[top.Level]) };
                    r.Hint.Foreground = Muted; r.Hint.Inlines.Add(dot); r.Hint.Inlines.Add(new System.Windows.Documents.Run(SiteSuggest.LevelText(top.Level)) { Foreground = (Brush)FindResource("Text"), FontWeight = FontWeights.SemiBold });
                    r.Hint.Inlines.Add(new System.Windows.Documents.Run("  ·  " + top.Why));
                }
                else { r.Hint.Foreground = Muted; r.Hint.Text = top != null ? SiteSuggest.LevelText(top.Level) + "  ·  " + top.Why : "Your own address"; }
            };
            refresh();
            box.TextChanged += (s, e) =>
            {
                r.Text = box.Text; r.Touched = r.Guesses.FirstOrDefault() == null || !string.Equals(box.Text, r.Guesses[0].Url, StringComparison.OrdinalIgnoreCase);
                if (SiteSuggest.Normalize(r.Text) != null && !r.Skipped && !r.On) { r.On = true; tick.IsChecked = true; }   // typing an address ticks it
                refresh(); UpdateFixBar();
            };
            tick.Click += (s, e) => { r.On = tick.IsChecked == true; if (r.On) { r.Skipped = false; card.Opacity = 1; skip.Content = "Skip"; } UpdateFixBar(); };
            skip.Click += (s, e) => { r.Skipped = !r.Skipped; if (r.Skipped) r.On = false; ShowMain(); };
            notSite.Click += (s, e) => FixNotWebsite(it);
            return card;
        }
        void FixNotWebsitesSection(StackPanel sp)
        {
            var nots = NotWebsiteItems(); if (nots.Count == 0) return;
            sp.Children.Add(new TextBlock { Text = "NOT WEBSITES (" + nots.Count + ")", Foreground = Muted, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 2) });
            sp.Children.Add(new TextBlock { Text = "Kept in your vault - your other PCs and Hallow Keys for Android won't ask about these either.", Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });   // v2.24
            var wrap = new WrapPanel();
            foreach (var it in nots.Take(60))
            {
                var item = it; var row = new Border { Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 4, 4, 4), Margin = new Thickness(0, 0, 8, 8) };
                var d = new StackPanel { Orientation = Orientation.Horizontal };
                d.Children.Add(new TextBlock { Text = item.Title, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis });
                var again = new Button { Content = "Ask again", Style = St("Ghost"), Padding = new Thickness(8, 2, 8, 2), FontSize = 11.5, Margin = new Thickness(6, 0, 0, 0), ToolTip = "Show it in the list again" };
                again.Click += (s, e) => FixAskAgain(item);
                d.Children.Add(again); row.Child = d; wrap.Children.Add(row);
            }
            sp.Children.Add(wrap);
        }
        void FixNotWebsite(Item it)
        {
            SetNotSite(it, true);   // v2.24: the vault's shared list (and this PC's settings)
            if (fixRows != null) fixRows.Remove(it.Id);
            Toast("\"" + it.Title + "\" isn't a website - Hallow Keys won't ask about it again.");
            ShowMain();
        }
        void FixAskAgain(Item it)
        {
            SetNotSite(it, false); if (fixRows != null) fixRows.Remove(it.Id);
            if (view == "fixsites") { PrepareFixRows(); ShowMain(); }
        }
        // what Apply all adds: the ticked rows shown, with a web address
        List<Proposal> FixChosen()
        {
            var o = new List<Proposal>();
            foreach (var it in FixOrder().Take(FixMaxRows))
            {
                var r = fixRows[it.Id]; if (!r.On || r.Skipped || !SiteSuggest.Missing(it)) continue;
                var url = SiteSuggest.Normalize(r.Text); if (url == null) continue;
                o.Add(new Proposal { Kind = "website", Key = "w|" + it.Id, Url = url, Items = { it } });
            }
            return o;
        }
        Tidy.Batch ApplyFix()
        {
            if (fixRows == null) PrepareFixRows();
            var chosen = FixChosen(); if (chosen.Count == 0) return null;
            if (!Snap.On) Versions.MaybeKeep(vault.Path, true);   // an encrypted snapshot of the vault as it was (Settings > Restore an older version), besides Undo
            var b = Tidy.Apply(vault.Data, chosen, DateTime.Now);
            lastFixBatch = b; fixRows = null;
            AddActivity("websites", "added websites to " + b.Websites + " login" + (b.Websites == 1 ? "" : "s") + " (Fix missing websites)");
            TestLog("fixsites: " + b.Websites + " websites added");
            SaveVault(b.Summary + " Undo is at the top of Fix missing websites."); ShowMain();
            return b;
        }
        string UndoFix()
        {
            if (lastFixBatch == null) return "nothing to undo";
            int skipped; var n = Tidy.Undo(vault.Data, lastFixBatch, out skipped); lastFixBatch = null; fixRows = null;
            AddActivity("websites", "undid Fix missing websites (" + n + " login" + (n == 1 ? "" : "s") + ")");
            SaveVault("Undone: " + n + " login" + (n == 1 ? "" : "s") + " back as they were." + (skipped > 0 ? " " + skipped + " you changed since were left as they are." : "")); ShowMain();
            return n + " " + skipped;
        }

        // ---- the card on the Vault page (3 or more logins without a website), and on Password Health
        bool FixCardOn(out int missing, out int suggested)
        {
            missing = suggested = 0;
            if (vault == null || DateTime.Now < ParseTime(S.FixSitesCardUntil)) return false;
            FixCounts(out missing, out suggested);
            return missing >= 3;
        }
        static string FixCardText(int missing, int suggested)
        {
            return "They don't fill in your browser." + (suggested > 0 ? " Hallow Keys can suggest the website for " + (suggested == missing ? (missing == 1 ? "it" : "all of them") : suggested + " of them") + " - nothing is looked up online." : " Add them in one go - Hallow Keys suggests what it can.");
        }
        void FixHealthCard(StackPanel sp)
        {
            if (vault == null) return;
            int missing, suggested; FixCounts(out missing, out suggested); if (missing == 0) return;
            var d = new DockPanel();
            var b = new Button { Content = "Fix them", Style = St("Btn"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            b.Click += (s, e) => OpenFixSites(); DockPanel.SetDock(b, Dock.Right); d.Children.Add(b);
            FoldButtons(d, d, b);
            var ic = Icons.Make("link", 15, B(Program.AccentHex)); ic.VerticalAlignment = VerticalAlignment.Center; ic.Margin = new Thickness(0, 0, 12, 0); d.Children.Add(ic);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            tx.Children.Add(new TextBlock { Text = missing + " login" + (missing == 1 ? " has" : "s have") + " no website", FontWeight = FontWeights.SemiBold });
            tx.Children.Add(new TextBlock { Text = FixCardText(missing, suggested), Foreground = Muted, TextWrapping = TextWrapping.Wrap });
            d.Children.Add(tx);
            sp.Children.Add(Card(d));
        }

        // ---- developer snapshots (made-up data only, nothing fetched, nothing saved): the Fix screen with mixed rows, the Vault card
        public static VaultData FakeData223()
        {
            var d = new VaultData(); d.Folders.Add("Games");
            Func<string, string, string, Item> L = (title, url, user) => { var it = new Item { Title = title, Type = "login", Username = user, Password = "made-up-" + title.Length + "-pass" }; if (url != null) it.Urls.Add(url); d.Items.Add(it); return it; };
            L("Steam", "https://store.steampowered.com", "player.one@example.com").Folder = "Games";
            L("Discord", "https://discord.com/login", "player.one@example.com");
            L("GitHub", "https://github.com/login", "alex-example");
            var forumOld = L("ZQ Games forum", "https://forum.zqgames.example", "playerone"); forumOld.Password = "made-up-shared-pass";
            // from a NordPass import: names only
            L("netflix.com", null, "alex@example.com");
            L("My account - amazon.co.uk", null, "alex@example.com");
            L("Crunchyroll", null, "alex@example.com");
            L("Xbox Live", null, "player.one@example.com");
            L("Disney+ for the family", null, "alex@example.com");
            var bare = L("Board game club", null, "playerone"); bare.Notes = "Forum is at boards.zqclub.example";
            var notes = L("Old game forum", null, "playerone"); notes.Notes = "Signed up in 2019.\nLogin page: https://community.zqarcade.example/login";
            var field = L("ZQ Credit Union", null, "alex-cu"); field.Fields.Add(new CustomField { Label = "Website", Kind = "url", Value = "online.zqcu.example" });
            var shared = L("Games forum (old)", null, "playerone"); shared.Password = "made-up-shared-pass";
            L("Work VPN", null, "alex@zq-company.example");
            L("Home Wi-Fi", null, "");
            L("Router", null, "admin");
            L("Game launcher PIN", null, "player.one");
            return d;
        }
        void Snap223(MainWindow unused)
        {
            var w = new MainWindow(false, true); w.vault = new Vault { Data = FakeData223() }; w.S.SyncOn = false; w.S.SafetySnoozeUntil = DateTime.Now.AddDays(7).ToString("o"); w.S.OrganizeCardUntil = DateTime.Now.AddDays(7).ToString("o");
            w.S.HintsOff.Add("site:" + w.vault.Data.Items.First(i => i.Title == "Game launcher PIN").Id);
            var dir = snapDir;
            foreach (var width in new[] { 1180, 980 })
            {
                var sfx = width < 1000 ? "-narrow" : "";
                w.view = "all"; w.selected = null; w.lastSearch = ""; w.ShowMain(); Snap.Save(w, Path.Combine(dir, "v223-vault-card" + sfx + ".png"), width, 640);
                w.OpenFixSites(); Snap.Save(w, Path.Combine(dir, "v223-fix" + sfx + ".png"), width, 1900);
                // a typed address, a skipped row, a bad address
                var wifi = w.vault.Data.Items.First(i => i.Title == "Router"); w.fixRows[wifi.Id].Text = "192.168.1.1"; w.fixRows[wifi.Id].On = true; w.fixRows[wifi.Id].Touched = true;
                var vpn = w.vault.Data.Items.First(i => i.Title == "Work VPN"); w.fixRows[vpn.Id].Skipped = true;
                var x = w.vault.Data.Items.First(i => i.Title == "Home Wi-Fi"); w.fixRows[x.Id].Text = "not an address"; w.fixRows[x.Id].Touched = true;
                w.ShowMain(); Snap.Save(w, Path.Combine(dir, "v223-fix-edited" + sfx + ".png"), width, 1900);
                w.fixRows[x.Id].Text = ""; w.ApplyFix(); Snap.Save(w, Path.Combine(dir, "v223-fix-done" + sfx + ".png"), width, 900);
                w.UndoFix();
                w.view = "smart:noweb"; w.ShowMain(); Snap.Save(w, Path.Combine(dir, "v223-smart-noweb" + sfx + ".png"), width, 640);
                w.view = "health"; w.ShowMain(); Snap.Save(w, Path.Combine(dir, "v223-health" + sfx + ".png"), width, 1400);
                w.view = "autofill"; w.ShowMain(); Snap.Save(w, Path.Combine(dir, "v223-autofill" + sfx + ".png"), width, 1100);
            }
            w.Close();
        }
    }
}
