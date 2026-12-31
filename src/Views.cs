// Hallow Keys - the unlocked window: sidebar, item list with search, and an item's details / editor.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowKeys
{
    public partial class MainWindow
    {
        string view = "all";        // all, fav, login, note, card, identity, folder:<name>, health, generator, transfer, settings
        Item selected, editing; bool isNew;
        TextBox search; StackPanel listPanel; Border detail; TextBlock toast; DispatcherTimer toastTimer, totpTimer;
        static readonly Dictionary<string, string> TypeIcon = ItemTypes.All.ToDictionary(t => t.Id, t => t.Icon);    // v1.6: every type (ItemTypes)
        static readonly Dictionary<string, string> TypeName = ItemTypes.All.ToDictionary(t => t.Id, t => t.Name);

        public void ShowMain()
        {
            if (vault == null) { ShowLock(); return; }
            Vaults.All(vault.Data); NormalizeView();   // v2.1: Personal is always there; old type views become category tabs
            detail = null; listPanel = null; search = null;
            var dock = new DockPanel();
            // ---- 2.35 (Graphite): the pages are icons in a bar on the left (Rail.cs), the tools used now and then behind More, Settings and Lock
            // at its bottom. The list pages have a slim column next to it: the vault switcher, Vault / Favourites / Trash, folders, tags, smart views
            var rail = new Rail(Icon, "Hallow Keys " + Program.Version); DockPanel.SetDock(rail, Dock.Left); dock.Children.Add(rail);
            bool lists = ListView(view);
            var side = new DockPanel { Width = 208 };
            var top = new StackPanel { Margin = new Thickness(12, 2, 8, 0) };
            VaultSwitcher(top);  // v2.1
            UpgradeOffer(top);   // v2.0: a 1.x vault is offered Argon2id + a Secret Key
            TravelBanner(top);   // v2.1
            DockPanel.SetDock(top, Dock.Top); side.Children.Add(top);
            Func<string, string, string, int, Button> navMake = (id, icon, label, count) =>
            {
                var b = new Button { Style = St("Nav"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Tag = id == view ? "on" : null, Content = NavContent(icon, label, count, id == view) };
                b.Click += (s, e) => { view = id; selected = null; editing = null; picked.Clear(); ShowMain(); };
                return b;
            };
            var nav = new StackPanel { Margin = new Thickness(8, 10, 4, 8) };
            var scope = Scope(); var items = scope.Items;
            var more = new Dictionary<string, MenuItem>(); int left = 0;
            Action<string, string, string, int> navBtn = (id, icon, label, count) =>
            {
                if (MoreTools.Contains(id)) { more[id] = MoreItem(id, icon, label, count); if (id == "safety") left = count; }   // v2.17: rarely used tools fold into "More tools"
                else if (RailTools.Contains(id)) rail.Pages.Children.Add(RailPage(id, icon, label, count));
                else nav.Children.Add(navMake(id, icon, label, count));
            };
            var home = RailPage("all", "vault", "Vault", -1); home.IsChecked = lists; rail.Pages.Children.Add(home);
            navBtn("all", "vault", "Vault", items.Count);
            navBtn("fav", "star", "Favourites", items.Count(i => i.Favorite));
            navBtn("codes", "clock", "Authenticator", AuthCount());   // v2.25: every 2FA code in one list (Auth225UI.cs)
            navBtn("cardwallet", "wallet", "Wallet", WalletCount());   // v2.29: cards, passes and tickets with their barcodes (Wallet229UI.cs)
            navBtn("trash", "trash-can", "Trash", scope.Trash.Count);
            // folders, with a + to make one
            var fh = new DockPanel { Margin = new Thickness(10, 14, 2, 2) };
            var addF = new Button { Style = St("Ghost"), Padding = new Thickness(6, 3, 6, 3), Content = Icons.Make("plus", 11, Muted), ToolTip = "New folder" };
            addF.Click += (s, e) => NewFolder();
            DockPanel.SetDock(addF, Dock.Right); fh.Children.Add(addF);
            var fl = SideLabel("FOLDERS"); fl.Margin = new Thickness(0); fl.VerticalAlignment = VerticalAlignment.Center; fh.Children.Add(fl);
            nav.Children.Add(fh);
            foreach (var f in vault.Data.Folders.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)) FolderNav(nav, navMake, f, items.Count(i => i.Folder == f));   // v2.28: its colour and icon, right-click to change them
            if (vault.Data.Folders.Count == 0) nav.Children.Add(new TextBlock { Text = "None yet - + makes one.", FontSize = 11.5, Foreground = Muted, Margin = new Thickness(10, 0, 0, 4) });
            var tags = Organize.AllTags(scope);
            if (tags.Count > 0)
            {
                nav.Children.Add(SideLabel("TAGS"));
                foreach (var t in tags) { var tag = t; navBtn("tag:" + tag, "tag", tag, items.Count(i => Organize.HasTag(i, tag))); }
            }
            SmartNav(nav, navBtn, scope);   // v2.15: Recently used, Missing website, Duplicates, Not in a folder
            navBtn("generator", "dice", "Password Generator", -1);
            var watch = WatchReport();   // v1.7: everything Password Health checks
            navBtn("health", "heart-pulse", "Password Health", watch.Rows.Count(x => x.Points > 0));
            navBtn("expiring", "hourglass-half", "Expiring", Expiry.Soon(scope, DateTime.Now, S.ExpiryDays).Count);   // v1.6
            navBtn("vaults", "layer-group", "Vaults and travel", Vaults.Live(vault.Data).Count(v => Vaults.Shown(vault.Data, new Item { VaultId = v.Id }, Travel)));   // v2.1
            navBtn("sharing", "users", "Sharing", vault.Data.Shared == null ? -1 : vault.Data.Shared.Count);   // v2.4
            navBtn("transfer", "file-import", "Import and export", -1);
            ExtraNav(nav, navBtn);
            if (pending != null)
            {
                var ub = new RailButton("Update to v" + Updater.Show(pending.Version), "download", null) { Badge = "1" }; ub.Click += (s, e) => { ub.IsChecked = false; InstallUpdate(); }; rail.End.Children.Add(ub);
            }
            rail.End.Children.Add(MoreButton(more, left));   // v2.17
            rail.End.Children.Add(RailPage("settings", "gear", "Settings", -1));
            var lockBtn = new RailButton("Lock now", "lock", "Lock Hallow Keys now"); lockBtn.Click += (s, e) => Lock("Locked."); rail.End.Children.Add(lockBtn);
            if (lists)
            {
                side.Children.Add(new ScrollViewer { Content = nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
                var sb = new Border { Child = side, BorderBrush = (Brush)FindResource("BarLine"), BorderThickness = new Thickness(0, 0, 1, 0) }; DockPanel.SetDock(sb, Dock.Left); dock.Children.Add(sb);
            }
            // ---- toast line at the bottom
            toast = new TextBlock { Margin = new Thickness(24, 6, 16, 8), Foreground = B("#6ED28C"), TextTrimming = TextTrimming.CharacterEllipsis };
            var foot = new DockPanel { MinHeight = 30 }; var sync = (FrameworkElement)SyncSidebar(); sync.Margin = new Thickness(12, 4, 20, 6); DockPanel.SetDock(sync, Dock.Right); foot.Children.Add(sync); foot.Children.Add(toast);   // v2.0: "Synced 2 min ago" - 2.35: at the bottom right of every page
            DockPanel.SetDock(foot, Dock.Bottom); dock.Children.Add(foot);
            if (!lists) VaultStrip(dock);
            // ---- pages
            if (view != "cardwallet") { walletOpen = null; walletBig = walletReveal = false; }   // v2.29: a card number shown in full is hidden again once you leave
            if (view != "codes") { authShown.Clear(); authSel = -1; }   // v2.25: codes revealed with "Hide codes" on are hidden again once you leave (v2.26.2: and the arrow keys start again from search)
            if (view == "health") dock.Children.Add(WatchPage());
            else if (view == "generator") dock.Children.Add(genHistoryView && vault != null ? GenHistoryPage() : GeneratorPage(null));   // v2.19: its History
            else if (view == "transfer") dock.Children.Add(TransferPage());
            else if (view == "settings") dock.Children.Add(SettingsPage());
            else if (view == "cardwallet") dock.Children.Add(WalletPage());   // v2.29
            else if (view == "expiring") dock.Children.Add(ExpiringPage());
            else if (view == "vaults") dock.Children.Add(VaultsPage());   // v2.1
            else if (view == "sharing") dock.Children.Add(SharingPage());   // v2.4
            else if (ExtraPage(view, dock)) { }
            else ListArea(dock);   // v2.1: search, title, category tabs, the sortable table and the details panel
            root.Child = dock;
        }
        // ---- 2.35: the bar on the left
        static bool ListView(string v) { return v == "all" || v == "fav" || v == "trash" || v.StartsWith("folder:") || v.StartsWith("tag:") || v.StartsWith("smart:"); }
        static readonly string[] RailTools = { "codes", "cardwallet", "generator", "health", "expiring", "organize", "autofill" };
        RailButton RailPage(string id, string icon, string label, int count)
        {
            var b = new RailButton(label, icon, count > 0 ? label + "  (" + count + ")" : label) { Tag = id, IsChecked = id == view };
            if (id == "health" || id == "expiring") b.Badge = RailButton.Count(count);   // only what needs you gets a number on the icon
            b.Click += (s, e) => { view = id; selected = null; editing = null; picked.Clear(); ShowMain(); };
            return b;
        }
        MenuItem MoreItem(string id, string icon, string label, int count)
        {
            var mi = new MenuItem { Header = count > 0 ? label + (id == "safety" ? "  -  " + count + " to do" : "  (" + count + ")") : label, Icon = Icons.Make(icon, 13, id == "safety" && count > 0 ? B("#F0BE5A") : Muted), FontWeight = id == view ? FontWeights.SemiBold : FontWeights.Normal };
            mi.Click += (s, e) => { view = id; selected = null; editing = null; picked.Clear(); ShowMain(); };
            return mi;
        }
        // v2.17: tools used now and then, behind "More tools" (its number: safety steps left, see "Don't lose access")
        static readonly string[] MoreTools = { "passkeys-windows", "sharing", "vaults", "browser", "transfer", "safety" };
        RailButton MoreButton(Dictionary<string, MenuItem> items, int left)
        {
            bool on = MoreTools.Contains(view);
            var b = new RailButton("More tools", "ellipsis", "Passkeys on Windows, Sharing, Vaults and travel, Browser, Import and export, Don't lose access" + (left > 0 ? "\n" + left + " safety step" + (left == 1 ? "" : "s") + " left" : "")) { IsChecked = on, Badge = RailButton.Count(left) };
            var m = new ContextMenu(); foreach (var id in MoreTools) { MenuItem mi; if (items.TryGetValue(id, out mi)) m.Items.Add(mi); }
            b.Click += (s, e) => { b.IsChecked = on; m.PlacementTarget = b; m.Placement = PlacementMode.Right; m.IsOpen = true; };
            return b;
        }
        // the pages without the folder column still say when they show one vault only, or that Travel Mode is on
        static readonly string[] WholeVault = { "settings", "generator", "vaults", "sharing", "browser", "autofill", "safety", "passkeys-windows" };
        void VaultStrip(DockPanel dock)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 0, 16, 0) };
            if (curVault != null && !WholeVault.Contains(view)) { var sw = new StackPanel { Margin = new Thickness(0, 0, 12, 0) }; VaultSwitcher(sw); row.Children.Add(sw); }
            if (Travel && view != "vaults")
            {
                var t = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
                var ic = Icons.Make("suitcase", 13, B("#F0BE5A")); ic.Margin = new Thickness(0, 0, 8, 0); ic.VerticalAlignment = VerticalAlignment.Center; t.Children.Add(ic);
                t.Children.Add(new TextBlock { Text = "Travel Mode is on", FontWeight = FontWeights.SemiBold, Foreground = B("#F0BE5A"), VerticalAlignment = VerticalAlignment.Center });
                var off = new Button { Content = "Turn off...", Style = St("Ghost"), Margin = new Thickness(8, 0, 0, 0) }; off.Click += (s, e) => TravelOff(); t.Children.Add(off); row.Children.Add(t);
            }
            if (row.Children.Count == 0) return;
            DockPanel.SetDock(row, Dock.Top); dock.Children.Add(row);
        }
        partial void ExtraNavImpl(StackPanel nav, Action<string, string, string, int> navBtn);
        void ExtraNav(StackPanel nav, Action<string, string, string, int> navBtn) { ExtraNavImpl(nav, navBtn); }
        bool ExtraPage(string v, DockPanel dock) { bool handled = false; ExtraPageImpl(v, dock, ref handled); return handled; }
        partial void ExtraPageImpl(string v, DockPanel dock, ref bool handled);
        HashSet<string> LeakedIds() { HashSet<string> h = null; LeakedImpl(ref h); return h; }
        partial void LeakedImpl(ref HashSet<string> ids);
        string lastSearch = "";

        // v2.17: quiet rows - a muted icon (the text colour on the open one), the label, a small muted count
        UIElement NavContent(string icon, string label, int count, bool on = false, Brush iconBrush = null)
        {
            var d = new DockPanel();   // 2.35.1: as wide as the column leaves it - a fixed width put the numbers under the scrollbar in a low window
            if (count >= 0) { var c = new TextBlock { Text = count.ToString(), Foreground = Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) }; DockPanel.SetDock(c, Dock.Right); d.Children.Add(c); }
            var ic = Icons.Make(icon, 14, iconBrush ?? (on ? (Brush)FindResource("Text") : Muted)); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center; d.Children.Add(ic);   // v2.28: iconBrush - a folder's own colour
            d.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal });
            return d;
        }
        // v2.17: small uppercase section labels in the sidebar (FOLDERS, TAGS, SMART, TOOLS)
        TextBlock SideLabel(string text) { return new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Muted, Margin = new Thickness(10, 16, 0, 6) }; }
        // --snap (made-up data only): the main screen wide and at the narrowest window, a tall one, a page behind More, ticked rows
        void SnapExtra217(MainWindow w)
        {
            Action<string, double, double> save = (n, wd, h) => Snap.Save(w, System.IO.Path.Combine(snapDir, n), wd, h);
            w.editing = null; w.picked.Clear(); w.lastSearch = ""; w.view = "all"; w.tab = "all"; w.curVault = null;
            w.selected = null; w.ShowMain(); save("v217-main-wide.png", 1280, 800);
            w.selected = w.vault.Data.Items[0]; w.ShowMain(); save("v217-main-detail.png", 1280, 800);
            w.selected = null; w.ShowMain(); save("v217-narrow.png", 980, 600);
            w.selected = w.vault.Data.Items[0]; w.ShowMain(); save("v217-narrow-detail.png", 980, 600);
            w.selected = null; w.ShowMain(); save("v217-tall.png", 1060, 1100);
            w.view = "vaults"; w.ShowMain(); save("v217-more-open.png", 980, 540); w.view = "all"; w.ShowMain();   // 2.35: the smallest window
            w.picked.Add(w.vault.Data.Items[1].Id); w.picked.Add(w.vault.Data.Items[2].Id); w.ShowMain(); save("v217-ticked.png", 1280, 800); w.picked.Clear();
            w.tab = "other"; w.ShowMain(); save("v217-tab-other.png", 1280, 800); w.tab = "all";
            w.view = "organize"; w.ShowMain(); save("v217-organize.png", 1280, 900);
            w.view = "generator"; w.ShowMain(); save("v217-generator.png", 1280, 800);
            w.view = "safety"; w.ShowMain(); save("v217-safety.png", 1280, 1100);
            w.view = "all"; w.ShowMain();
        }
        public void Toast(string text) { Toast(text, false); }
        public void Toast(string text, bool bad)
        {
            if (toast == null) { if (lockStatus != null) lockStatus.Text = text; return; }
            toast.Text = text; toast.Foreground = bad ? B("#F0BE5A") : B("#6ED28C");
            if (toastTimer == null) { toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) }; toastTimer.Tick += (s, e) => { toastTimer.Stop(); if (toast != null) toast.Text = ""; }; }
            toastTimer.Stop(); toastTimer.Start();
        }
        void SaveVault(string msg)
        {
            try { vault.Save(); saveSeq++; WriteStatus(); AfterSave(); AfterSave21(); if (msg != null) Toast(msg); if (S.SyncOn) SyncSoon(1500); }
            catch (Exception e) { Toast("Couldn't save the vault: " + e.Message, true); }
        }
        partial void AfterSaveImpl();
        void AfterSave() { AfterSaveImpl(); }

        // v2.1: Filtered() and FillList() are in Features21UI.cs (the table)
        static string Subtitle(Item i)
        {
            if (i.Type == "login") return string.Join(" - ", new[] { i.Username, i.Host }.Where(x => !string.IsNullOrEmpty(x)));
            if (i.Type == "card") return i.CardNumber.Length >= 4 ? "**** " + i.CardNumber.Replace(" ", "").Substring(Math.Max(0, i.CardNumber.Replace(" ", "").Length - 4)) : i.CardHolder;
            if (i.Type == "identity") return i.FullName;
            if (ItemTypes.IsNew(i.Type)) { var s = ItemTypes.Subtitle(i); return s.Length > 0 ? s : i.Folder; }
            return i.Folder;
        }
        void NewItemMenu(Button anchor)
        {
            var m = new ContextMenu();
            Action<Item> start = ni => { ni.Folder = view.StartsWith("folder:") ? view.Substring(7) : ""; ni.Favorite = view == "fav"; if (view.StartsWith("tag:")) ni.Tags.Add(view.Substring(4)); Vaults.Put(ni, Vaults.DefaultFor(vault.Data, curVault, Travel)); StartEdit(ni, true); };
            foreach (var td in ItemTypes.All)
            {
                if (td.Id == "passkey") continue;   // v2.3: passkeys are made by websites
                var t = td.Id; var mi = new MenuItem { Header = td.Name, Icon = Icons.Make(td.Icon, 13, Muted) }; mi.Click += (s, e) => start(new Item { Type = t }); m.Items.Add(mi);
                if (t == "identity") m.Items.Add(new Separator());
            }
            if (vault.Data.Templates.Count > 0)   // v1.6: your own templates
            {
                m.Items.Add(new Separator());
                foreach (var tp in vault.Data.Templates.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)) { var tpl = tp; var mi = new MenuItem { Header = tpl.Name + "  (template)", Icon = Icons.Make("layer-group", 13, Muted) }; mi.Click += (s, e) => start(ItemTypes.FromTemplate(tpl)); m.Items.Add(mi); }
            }
            m.PlacementTarget = anchor; m.Placement = PlacementMode.Bottom; m.IsOpen = true;
        }

        // ---- details
        void ShowDetail()
        {
            if (totpTimer != null) totpTimer.Stop(); totpTicks.Clear();
            if (detail == null) return;
            if (editing != null) { ShowDetailPanel(true); detail.Child = Editor(editing); return; }
            if (selected == null || !vault.Data.Items.Contains(selected) || !IsShown(selected)) { selected = null; detail.Child = null; ShowDetailPanel(false); return; }
            ShowDetailPanel(true);
            var it = selected;
            var sp = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
            var head = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };   // v2.1: title, then the buttons under it (the panel is narrower now)
            var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-10, 10, 0, 0) };   // v2.17: quiet ghost buttons, their text lined up with the title
            var fav = new Button { Content = it.Favorite ? "Unfavourite" : "Favourite", Style = St("Ghost"), Margin = new Thickness(0, 0, 2, 0) };
            fav.Click += (s, e) => { it.Favorite = !it.Favorite; it.Updated = DateTime.Now; SaveVault(null); FillList(); ShowDetail(); };
            var ed = new Button { Content = "Edit", Style = St("Ghost"), Margin = new Thickness(0, 0, 2, 0) }; ed.Click += (s, e) => StartEdit(it, false);
            var del = new Button { Content = "Delete", Style = St("Ghost"), ToolTip = "Moves it to the trash - you can restore it for " + Organize.TrashDays + " days" };
            del.Click += (s, e) => { TrashItem(it); ShowMain(); };
            btns.Children.Add(fav); btns.Children.Add(ed); btns.Children.Add(del);
            var ht = new StackPanel();
            var trow = new DockPanel();
            var close = new Button { Style = St("Ghost"), Padding = new Thickness(7, 5, 7, 5), Content = Icons.Make("xmark", 13, Muted), ToolTip = "Close (Esc)", VerticalAlignment = VerticalAlignment.Top };
            close.Click += (s, e) => { selected = null; FillList(); ShowDetail(); };
            DockPanel.SetDock(close, Dock.Right); trow.Children.Add(close);
            var tile = Tile(it, 40); tile.Margin = new Thickness(0, 0, 12, 0); trow.Children.Add(tile);
            var tt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(new TextBlock { Text = it.Title, FontSize = 18, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            tt.Children.Add(new TextBlock { Text = ItemTypes.Name(it.Type) + (it.Folder.Length > 0 ? "  -  " + it.Folder : "") + (Vaults.Several(vault.Data) ? "  -  " + Vaults.Of(vault.Data, it).Name + " vault" : ""), Foreground = Muted, TextTrimming = TextTrimming.CharacterEllipsis });
            trow.Children.Add(tt); ht.Children.Add(trow);
            if (it.Tags.Count > 0)
            {
                var tagRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                foreach (var t in it.Tags) { var tag = t; var c = new Button { Content = "#" + tag, Style = St("Btn"), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 0, 4, 4), FontSize = 11.5, ToolTip = "Show everything tagged " + tag }; c.Click += (s, e) => { view = "tag:" + tag; lastSearch = ""; ShowMain(); }; tagRow.Children.Add(c); }
                ht.Children.Add(tagRow);
            }
            head.Children.Add(ht); head.Children.Add(btns); sp.Children.Add(head);
            DetailHints(sp, it);   // v2.15: "Add the website steampowered.com?", "Put in Gaming?" - only when clicked
            if (it.Type == "login")
            {
                Field(sp, "Username", it.Username, false);
                Field(sp, "Password", it.Password, true, it.Password.Length > 0 ? Health.Rating(Health.Bits(it.Password)) : null);
                var spec = Totp.Parse(it.Totp);
                if (spec != null) TotpRow(sp, spec);
                else if (!string.IsNullOrEmpty(it.TotpOnPhone)) OnPhoneRow(sp, it);   // v2.11
                foreach (var u in it.Urls) UrlRow(sp, u);
                NotHereRows230(sp, it);   // v2.30: the sites Hallow Browser doesn't offer it on, each with Offer again
                AppsRow(sp, it);   // v1.5
                LoginPasskeys(sp, it);   // v2.3
                HistorySection(sp, it);
            }
            else if (it.Type == "card")
            {
                Field(sp, "Name on card", it.CardHolder, false); Field(sp, "Card number", it.CardNumber, true); Field(sp, "Expiry", it.Expiry, false); Field(sp, "Security code", it.Cvc, true); Field(sp, "PIN", it.Pin, true);
            }
            else if (it.Type == "identity")
            {
                Field(sp, "Full name", it.FullName, false); Field(sp, "Email", it.Email, false); Field(sp, "Phone", it.Phone, false); Field(sp, "Address", it.Address, false);
                Field(sp, "City", it.City, false); Field(sp, "Postcode", it.PostCode, false); Field(sp, "Country", it.Country, false);
            }
            if (it.Type == "passkey") PasskeyHead(sp, it);   // v2.3
            FieldsDetail(sp, it);   // v1.6: the new types' fields and your own fields
            if (it.Notes.Length > 0)
            {
                sp.Children.Add(new TextBlock { Text = it.Type == "note" ? "Note" : "Notes", Foreground = Muted, FontSize = 11.5, Margin = new Thickness(0, 10, 0, 4) });
                sp.Children.Add(new TextBox { Style = St("Area"), Text = it.Notes, IsReadOnly = true, MaxHeight = 220 });
            }
            if (it.Files.Count > 0)
            {
                sp.Children.Add(new TextBlock { Text = "Files", Foreground = Muted, FontSize = 11.5, Margin = new Thickness(0, 12, 0, 4) });
                foreach (var f in it.Files) { var file = f; var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) }; var sv = new Button { Content = "Save file", Style = St("Ghost") }; sv.Click += (s, e) => SaveAttachment(file); DockPanel.SetDock(sv, Dock.Right); row.Children.Add(sv); row.Children.Add(new TextBlock { Text = f.Name + "  (" + Size(f.Data.Length) + ")", VerticalAlignment = VerticalAlignment.Center }); sp.Children.Add(row); }
            }
            FieldHistorySection(sp, it);   // v1.6
            var used = Vaults.LastUsed(vault.Data, it.Id);   // v2.1
            sp.Children.Add(new TextBlock { Text = "Changed " + it.Updated.ToString("d MMM yyyy") + FromPhone(it) + (it.Type == "login" && it.Password.Length > 0 ? "  -  password set " + it.PasswordChanged.ToString("d MMM yyyy") : "") + "  -  " + (used.HasValue ? "last used " + WhenText(used.Value) : "not used yet"), Foreground = Muted, FontSize = 11, Margin = new Thickness(0, 16, 0, 0), TextWrapping = TextWrapping.Wrap });
            DetailExtraButtons(sp, it);    // v1.6: Duplicate, Save as template
            detail.Child = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
        static string Size(long b) { return b < 1024 ? b + " B" : b < 1048576 ? (b / 1024) + " KB" : (b / 1048576.0).ToString("0.0") + " MB"; }
        // one field: label, value (hidden for secrets until Show), Copy
        void Field(StackPanel sp, string label, string value, bool secret, string note = null)
        {
            if (string.IsNullOrEmpty(value)) return;
            sp.Children.Add(new TextBlock { Text = label + (note != null ? "  -  " + note : ""), Foreground = Muted, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 3) });
            var row = new DockPanel();
            var bs = new StackPanel { Orientation = Orientation.Horizontal };
            var tb = new TextBlock { Text = secret ? new string('\u2022', Math.Min(16, Math.Max(8, value.Length))) : value, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontFamily = secret ? new FontFamily("Consolas") : FontFamily };
            if (secret)
            {
                var show = new Button { Content = "Show", Style = St("Ghost"), Margin = new Thickness(0, 0, 6, 0) };
                show.Click += (s, e) => { bool shown = (string)show.Content == "Hide"; if (shown) { tb.Inlines.Clear(); tb.Text = new string('\u2022', Math.Min(16, Math.Max(8, value.Length))); } else Readable.Fill(tb, value); show.Content = shown ? "Show" : "Hide"; };   // v2.19: shown readable
                bs.Children.Add(show);
            }
            var copy = new Button { Content = "Copy", Style = St("Ghost") };
            copy.Click += (s, e) => { if (SafeClip.Copy(value)) Toast(label + " copied - the clipboard clears in " + SafeClip.ClearText + "."); };
            bs.Children.Add(copy);
            DockPanel.SetDock(bs, Dock.Right); row.Children.Add(bs); row.Children.Add(tb);
            sp.Children.Add(row);
        }
        void UrlRow(StackPanel sp, string url, string label = "Website")
        {
            sp.Children.Add(new TextBlock { Text = label, Foreground = Muted, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 3) });
            var row = new DockPanel(); var u = Domain.Parse(url);
            var bs = new StackPanel { Orientation = Orientation.Horizontal };
            if (u != null) { var open = new Button { Content = "Open", Style = St("Ghost"), Margin = new Thickness(0, 0, 6, 0) }; open.Click += (s, e) => { try { System.Diagnostics.Process.Start(u.AbsoluteUri); if (selected != null) MarkUsed(selected); } catch { } }; bs.Children.Add(open); }
            if (u != null && label == "Website" && selected != null && selected.Type == "login" && selected.Password.Length > 0) { var it0 = selected; var of = new Button { Content = "Open and fill", Style = St("Ghost"), Margin = new Thickness(0, 0, 6, 0), ToolTip = "Opens the site; the Hallow Keys extension or Hallow Browser fills this login there (and its 2FA code on the next page)" }; of.Click += (s, e) => OpenAndFill(it0, u); bs.Children.Add(of); }   // v2.32
            var copy = new Button { Content = "Copy", Style = St("Ghost") }; copy.Click += (s, e) => { Clipboard.SetText(url); Toast("Address copied."); }; bs.Children.Add(copy);
            DockPanel.SetDock(bs, Dock.Right); row.Children.Add(bs); row.Children.Add(new TextBlock { Text = url, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(row);
        }
        readonly List<Action> totpTicks = new List<Action>();   // v1.6: several live codes on one item (your own 2FA fields), one timer
        void TotpRow(StackPanel sp, Totp.Spec spec, string label = "2FA code")
        {
            sp.Children.Add(new TextBlock { Text = label, Foreground = Muted, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 3) });
            var row = new DockPanel();
            var code = new TextBlock { FontSize = 20, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Consolas"), VerticalAlignment = VerticalAlignment.Center };
            var left = new TextBlock { Foreground = Muted, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var copy = new Button { Content = "Copy", Style = St("Ghost") };
            Action tick = () => { var now = Totp.Now(); var c = Totp.Code(spec, now); code.Text = c.Length == 6 ? c.Substring(0, 3) + " " + c.Substring(3) : c.Substring(0, 4) + " " + c.Substring(4); left.Text = (spec.Period - now % spec.Period) + " s"; };
            copy.Click += (s, e) => { if (SafeClip.Copy(Totp.Code(spec, Totp.Now()))) Toast("2FA code copied."); };
            DockPanel.SetDock(copy, Dock.Right); row.Children.Add(copy);
            var lp = new StackPanel { Orientation = Orientation.Horizontal }; lp.Children.Add(code); lp.Children.Add(left); row.Children.Add(lp);
            sp.Children.Add(row); tick(); totpTicks.Add(tick);
            if (totpTimer == null) { totpTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; totpTimer.Tick += (s, e) => { foreach (var t in totpTicks.ToList()) t(); }; }
            totpTimer.Start();
        }
        void SaveAttachment(Attachment f)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { FileName = f.Name, Title = "Save the file (it's stored unencrypted wherever you save it)" };
            if (dlg.ShowDialog(this) != true) return;
            try { System.IO.File.WriteAllBytes(dlg.FileName, f.Data); Toast("Saved " + System.IO.Path.GetFileName(dlg.FileName) + "."); } catch (Exception e) { Toast("Couldn't save: " + e.Message, true); }
        }

        // ---- editor
        void StartEdit(Item it, bool fresh)
        {
            isNew = fresh;
            // edit a copy (every field, including ones this version doesn't know), so Cancel leaves the item as it was
            editing = ItemTypes.Clone(it, false); ItemTypes.Ensure(editing); maskedForEditor = null;
            if (detail == null) { view = "all"; tab = Vaults.TabOfType(it.Type); ShowMain(); }
            bool wasOpen = detail.Visibility == Visibility.Visible;
            ShowDetailPanel(true); detail.Child = Editor(editing);
            if (!wasOpen) FillList();
        }
        List<Action> editorFields = new List<Action>();   // v1.6: the open editor's box readers (run before the editor is rebuilt)
        UIElement Editor(Item e)
        {
            var sp = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
            sp.Children.Add(new TextBlock { Text = (isNew ? "New " : "Edit ") + (ItemTypes.Get(e.Type) != null ? ItemTypes.Get(e.Type).Lower : "item"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            var fields = new List<Action>(); editorFields = fields;
            Func<string, string, Action<string>, TextBox> text = (label, val, set) =>
            {
                sp.Children.Add(new TextBlock { Text = label, Foreground = Muted, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 3) });
                var tb = new TextBox { Style = St("Field"), Text = val }; sp.Children.Add(tb); fields.Add(() => set(tb.Text.Trim())); return tb;
            };
            var title = text("Title", e.Title, v => e.Title = v);
            if (e.Type == "login")
            {
                var userBox = text("Username or email", e.Username, v => e.Username = v); MaskedEditorRow(sp, userBox, e);   // v2.32: Use a masked email (Hallow Email)
                sp.Children.Add(new TextBlock { Text = "Password", Foreground = Muted, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 3) });
                var prow = new DockPanel();
                var gen = new Button { Content = "Generate", Style = St("Ghost"), Margin = new Thickness(6, 0, 0, 0) };
                var showP = new Button { Content = "Show", Style = St("Ghost"), Margin = new Thickness(6, 0, 0, 0) };
                DockPanel.SetDock(gen, Dock.Right); DockPanel.SetDock(showP, Dock.Right); prow.Children.Add(gen); prow.Children.Add(showP);
                var grid = new Grid();
                var pb = new PasswordBox { Style = St("Pwd"), Password = e.Password }; var tb = new TextBox { Style = St("Field"), Text = e.Password, Visibility = Visibility.Collapsed, FontFamily = new FontFamily("Consolas") };
                grid.Children.Add(pb); grid.Children.Add(tb); prow.Children.Add(grid); sp.Children.Add(prow);
                var meter = new TextBlock { Foreground = Muted, FontSize = 11, Margin = new Thickness(0, 3, 0, 0) }; sp.Children.Add(meter);
                Action<string> rate = p =>
                {
                    var b = Health.Bits(p); int reused = p.Length == 0 ? 0 : vault.Data.Items.Count(x => x.Id != e.Id && x.Type == "login" && x.Password == p);
                    bool before = p.Length > 0 && p != e.Password && e.OldPasswords.Contains(p);
                    meter.Text = p.Length == 0 ? "" : Health.Rating(b) + " (about " + (int)b + " bits)" + (reused > 0 ? " - also used by " + reused + " other login" + (reused == 1 ? "" : "s") : "") + (before ? " - you've used this one here before" : "");
                    meter.Foreground = b < 40 || reused > 0 || before ? B("#F0BE5A") : b < 60 ? Muted : B("#6ED28C");
                };
                pb.PasswordChanged += (s, a) => { if (tb.Visibility != Visibility.Visible) { tb.Text = pb.Password; rate(pb.Password); } };
                tb.TextChanged += (s, a) => { if (tb.Visibility == Visibility.Visible) { pb.Password = tb.Text; rate(tb.Text); } };
                showP.Click += (s, a) => { bool vis = tb.Visibility == Visibility.Visible; tb.Visibility = vis ? Visibility.Collapsed : Visibility.Visible; pb.Visibility = vis ? Visibility.Visible : Visibility.Collapsed; showP.Content = vis ? "Show" : "Hide"; };
                string generated = null;   // v2.19
                gen.Click += (s, a) => { var p = S.GenWords ? Generator.Passphrase(S.GenWordCount, "-", true, true) : Generator.Password(S.GenLength, S.GenLower, S.GenUpper, S.GenDigits, S.GenSymbols, S.GenAvoid); pb.Password = p; tb.Text = p; rate(p); generated = p; };
                rate(e.Password);
                if (pendingPassword != null) { var np0 = pendingPassword; pendingPassword = null; pb.Password = np0; tb.Text = np0; rate(np0); generated = np0; }   // v1.7: "New password" from Password Health
                fields.Add(() => { var np = pb.Password; if (np != e.Password) { Organize.RecordOldPassword(e, e.Password, DateTime.Now); e.Password = np; e.PasswordChanged = DateTime.Now; } if (generated != null && np == generated && vault != null) GenHistory.Record(vault.Data, np, UsedFor(e), GenHistory.Keep(S), DateTime.Now); });
                UrlsEditor(sp, e, fields);   // v1.6: several websites, one box each
                ScanQrRow(sp, text("2FA (an otpauth:// link or the setup key)", e.Totp, v => e.Totp = v));   // v2.22: Scan QR from screen / a copied QR picture
                AppsEditor(sp, e, fields);   // v1.5
                InstantEditor(sp, e, fields);   // v2.16: Instant login on this site
            }
            else if (e.Type == "card")
            {
                text("Name on card", e.CardHolder, v => e.CardHolder = v); text("Card number", e.CardNumber, v => e.CardNumber = v);
                text("Expiry (MM/YY)", e.Expiry, v => e.Expiry = v); text("Security code", e.Cvc, v => e.Cvc = v); text("PIN", e.Pin, v => e.Pin = v);
            }
            else if (e.Type == "identity")
            {
                text("Full name", e.FullName, v => e.FullName = v); text("Email", e.Email, v => e.Email = v); text("Phone", e.Phone, v => e.Phone = v);
                text("Address", e.Address, v => e.Address = v); text("City", e.City, v => e.City = v); text("Postcode", e.PostCode, v => e.PostCode = v); text("Country", e.Country, v => e.Country = v);
            }
            TypeFieldsEditor(sp, e);     // v1.6: the new types' own fields
            CustomFieldsEditor(sp, e);   // v1.6: your own fields (any item)
            var notes = text(e.Type == "note" ? "Note" : "Notes", e.Notes, v => e.Notes = v); notes.Style = St("Area"); notes.AcceptsReturn = true;
            VaultPicker(sp, e, fields);   // v2.1: which vault it is in
            // folder and favourite
            sp.Children.Add(new TextBlock { Text = "Folder (type a new name to make one)", Foreground = Muted, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 3) });
            var folder = new TextBox { Style = St("Field"), Text = e.Folder };
            sp.Children.Add(folder); fields.Add(() => e.Folder = (folder.Text ?? "").Trim());
            if (vault.Data.Folders.Count > 0)
            {
                var chips = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                foreach (var fn in vault.Data.Folders.OrderBy(x => x)) { var name = fn; var c = new Button { Content = FolderLabel(name, (Brush)FindResource("Text"), 11), Style = St("Btn"), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 4, 4) }; c.Click += (s, a) => folder.Text = name; chips.Children.Add(c); }
                var none = new Button { Content = "No folder", Style = St("Btn"), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 4, 4) }; none.Click += (s, a) => folder.Text = ""; chips.Children.Add(none);
                sp.Children.Add(chips);
            }
            // tags (v1.3)
            sp.Children.Add(new TextBlock { Text = "Tags (separate them with commas)", Foreground = Muted, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 3) });
            var tagBox = new TextBox { Style = St("Field"), Text = string.Join(", ", e.Tags) };
            sp.Children.Add(tagBox); fields.Add(() => e.Tags = Organize.ParseTags(tagBox.Text));
            var known = Organize.AllTags(Shown());
            if (known.Count > 0)
            {
                var tchips = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                foreach (var tn in known.Take(30))
                {
                    var name = tn; var c = new Button { Content = "#" + name, Style = St("Btn"), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 4, 4) };
                    c.Click += (s, a) => { var cur = Organize.ParseTags(tagBox.Text); if (!cur.Any(x => string.Equals(x, name, StringComparison.CurrentCultureIgnoreCase))) { cur.Add(name); tagBox.Text = string.Join(", ", cur); } };
                    tchips.Children.Add(c);
                }
                sp.Children.Add(tchips);
            }
            var favC = new SwitchBox { Content = new TextBlock { Text = "Favourite" }, IsChecked = e.Favorite, Style = St("Switch"), Margin = new Thickness(0, 10, 0, 0) }; sp.Children.Add(favC); fields.Add(() => e.Favorite = favC.IsChecked == true);
            // files
            sp.Children.Add(new TextBlock { Text = "Files (up to 10 MB each, kept encrypted in the vault)", Foreground = Muted, FontSize = 11.5, Margin = new Thickness(0, 12, 0, 3) });
            var filesPanel = new StackPanel(); sp.Children.Add(filesPanel);
            Action fillFiles = null;
            fillFiles = () =>
            {
                filesPanel.Children.Clear();
                foreach (var f in e.Files.ToList()) { var file = f; var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) }; var rm = new Button { Content = "Remove", Style = St("Ghost") }; rm.Click += (s, a) => { e.Files.Remove(file); fillFiles(); }; DockPanel.SetDock(rm, Dock.Right); row.Children.Add(rm); row.Children.Add(new TextBlock { Text = f.Name + "  (" + Size(f.Data.Length) + ")", VerticalAlignment = VerticalAlignment.Center }); filesPanel.Children.Add(row); }
                var add = new Button { Content = "Add file", Style = St("Ghost"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
                add.Click += (s, a) =>
                {
                    var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Add a file to this item" }; if (dlg.ShowDialog(this) != true) return;
                    var fi = new System.IO.FileInfo(dlg.FileName); if (fi.Length > Vault.MaxFileBytes) { Toast("That file is over 10 MB.", true); return; }
                    e.Files.Add(new Attachment { Name = fi.Name, Data = System.IO.File.ReadAllBytes(fi.FullName) }); fillFiles();
                };
                filesPanel.Children.Add(add);
            };
            fillFiles();
            // save / cancel
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) };
            var save = new Button { Content = "Save", Style = St("Accent"), MinWidth = 100, Margin = new Thickness(0, 0, 8, 0) };
            var cancel = new Button { Content = "Cancel", Style = St("Ghost") };
            save.Click += (s, a) =>
            {
                foreach (var f in fields) f();
                MaskedOnEditorSave(e);   // v2.32
                var problem = PrepareFields(e); if (problem != null) { Toast(problem, true); return; }   // v1.6: dates, 2FA fields, SSH fingerprint
                if (e.Title.Length == 0) e.Title = e.Type == "login" ? (Domain.HostOf(e.Urls.FirstOrDefault()) ?? e.Username) : ItemTypes.IsNew(e.Type) ? ItemTypes.Subtitle(e).Split(new[] { " - " }, StringSplitOptions.None)[0] : ItemTypes.Name(e.Type);
                if (e.Title.Length == 0) e.Title = ItemTypes.Name(e.Type);
                if (e.Totp.Length > 0 && Totp.Parse(e.Totp) == null) { Toast("The 2FA setting isn't an otpauth:// link or a valid setup key.", true); return; }
                var wp = Wallet.PhoneProblem(e); if (wp != null) { Toast(wp, true); return; }   // v2.29: a wallet card's barcode, colour and balance (the same checks as the phone's)
                e.Updated = DateTime.Now;
                if (e.Folder.Length > 0 && !vault.Data.Folders.Contains(e.Folder)) vault.Data.Folders.Add(e.Folder);
                var old = vault.Data.Items.FirstOrDefault(x => x.Id == e.Id);
                ItemTypes.RecordFieldChanges(old, e, DateTime.Now);   // v1.6: hidden fields keep their old values
                if (old != null) vault.Data.Items[vault.Data.Items.IndexOf(old)] = e; else { vault.Data.Items.Add(e); AfterNewItemSaved(e); }   // v2.15: a folder suggestion for a new item
                selected = e; editing = null; if (walletReturn) { walletReturn = false; view = "cardwallet"; walletOpen = e.Id; }   // v2.29: back to the card in the Wallet
                SaveVault("Saved."); ShowMain();
            };
            cancel.Click += (s, a) => { editing = null; if (walletReturn) { walletReturn = false; view = "cardwallet"; ShowMain(); return; } ShowDetail(); FillList(); };
            bar.Children.Add(save); bar.Children.Add(cancel); sp.Children.Add(bar);
            Dispatcher.BeginInvoke(new Action(() => title.Focus()), DispatcherPriority.Input);
            return new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
    }
}
