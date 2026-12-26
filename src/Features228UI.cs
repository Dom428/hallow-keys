// Hallow Keys 2.28 - the window parts of the smarter "Organize for me" and folder colours and icons (the logic is in Organize228.cs):
//  - Organize for me: one card per folder (its icon and colour, the name you can change before applying, "new folder" / "your folder",
//    n of m ticked, Select all / Deselect all, every item with why it goes there), "Leave the rest" (the items no folder fits for sure, each
//    with Move to folder..., or several ticked and moved together) and "X of Y items without a folder would get one". Apply and Undo as 2.15.
//  - folders: a colour and an icon each - the sidebar's right-click menu ("Colour and icon..."), the New folder question, the folders
//    Organize for me makes (the kind's look), shown in the sidebar, the list's Folder column, the folder buttons when you edit an item and
//    the Organize page
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowKeys
{
    public partial class MainWindow
    {
        readonly Dictionary<string, string> orgRename = new Dictionary<string, string>();   // proposal key -> the folder name typed in its card
        readonly Dictionary<string, string> orgAssign = new Dictionary<string, string>();   // item id -> a folder picked by hand under Leave the rest
        readonly HashSet<string> restPicked = new HashSet<string>();                          // ticked under Leave the rest
        bool restAll;                                                                          // Leave the rest: every item shown (not the first 60)
        const int RestShown = 60;

        // ---- a folder's look: its own, else (for a folder Organize for me would make) the kind's; null colour = the quiet default
        string[] FolderLook(string folder, string category)
        {
            var s = vault == null ? null : FolderStyles.Get(vault.Data, folder);
            if (s != null) return new[] { string.IsNullOrEmpty(s.Icon) ? "folder" : s.Icon, s.Color };
            var d = category != null && (vault == null || !vault.Data.Folders.Contains(folder)) ? FolderStyles.DefaultFor(category) : null;
            return d != null ? new[] { d[0], d[1] } : new[] { "folder", null };
        }
        Brush LookBrush(string color, Brush fallback) { return string.IsNullOrEmpty(color) ? fallback : B(color); }
        // the glyph alone (sidebar, list, menus)
        FrameworkElement FolderGlyph(string folder, double size, Brush fallback, string category = null)
        {
            var l = FolderLook(folder, category); var g = Icons.Make(Icons.Get(l[0]) != null ? l[0] : "folder", size, LookBrush(l[1], fallback));
            g.VerticalAlignment = VerticalAlignment.Center; g.Tag = "folderglyph:" + (l[1] ?? "") + ":" + l[0]; return g;
        }
        // a soft square with the glyph in the colour (Organize cards, the picker's preview)
        FrameworkElement LookTile(string icon, string color, double size)
        {
            var g = Icons.Make(Icons.Get(icon) != null ? icon : "folder", size * 0.5, LookBrush(color, B(Program.AccentHex))); g.HorizontalAlignment = HorizontalAlignment.Center; g.VerticalAlignment = VerticalAlignment.Center;
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.28), Background = (Brush)FindResource("PanelHi"), Child = g, VerticalAlignment = VerticalAlignment.Center };
        }
        // the list's Folder column and the folder buttons on the edit form
        FrameworkElement FolderLabel(string folder, Brush text, double glyph)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            if (folder.Length > 0 && FolderStyles.Get(vault.Data, folder) != null) { var g = FolderGlyph(folder, glyph, Muted); g.Margin = new Thickness(0, 0, 6, 0); sp.Children.Add(g); }
            sp.Children.Add(new TextBlock { Text = folder.Length > 0 ? folder : "-", Foreground = text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            return sp;
        }

        // ---- the sidebar: a folder row in its colour, with a right-click menu
        void FolderNav(StackPanel nav, Func<string, string, string, int, Button> navMake, string f, int count)
        {
            var id = "folder:" + f; bool on = id == view;
            var b = navMake(id, "folder", f, count);
            var l = FolderLook(f, null);
            b.Content = NavContent(Icons.Get(l[0]) != null ? l[0] : "folder", f, count, on, string.IsNullOrEmpty(l[1]) ? null : B(l[1]));
            var m = new ContextMenu();
            var ci = new MenuItem { Header = "Colour and icon...", Icon = Icons.Make("palette", 12, Muted) }; ci.Click += (s, e) => EditFolderLook(f); m.Items.Add(ci);
            var nf = new MenuItem { Header = "New folder...", Icon = Icons.Make("folder-plus", 12, Muted) }; nf.Click += (s, e) => NewFolder(); m.Items.Add(nf);
            b.ContextMenu = m; b.ToolTip = "Right-click for its colour and icon";
            nav.Children.Add(b);
        }

        // ---- the colour and icon picker (the New folder question and "Colour and icon...")
        class LookPick { public string Color, Icon; public bool Touched; public Action Redraw; public Action Changed; }
        FrameworkElement LookPicker(LookPick st)
        {
            var sp = new StackPanel { Tag = "look-picker" };
            Func<string, TextBlock> label = t => new TextBlock { Text = t, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Muted, Margin = new Thickness(0, 10, 0, 6) };
            sp.Children.Add(label("COLOUR"));
            var colors = new WrapPanel(); sp.Children.Add(colors);
            sp.Children.Add(label("ICON"));
            var icons = new WrapPanel { MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left }; sp.Children.Add(icons);
            Action draw = null;
            draw = () =>
            {
                colors.Children.Clear(); icons.Children.Clear();
                var opts = new List<string[]> { new[] { "None", "" } }; opts.AddRange(FolderStyles.Palette);
                foreach (var c in opts)
                {
                    var hex = c[1]; bool sel = string.Equals(st.Color ?? "", hex, StringComparison.OrdinalIgnoreCase);
                    var dot = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = hex.Length > 0 ? B(hex) : (Brush)FindResource("PanelHi"), BorderBrush = hex.Length > 0 ? Brushes.Transparent : (Brush)FindResource("Line"), BorderThickness = new Thickness(hex.Length > 0 ? 0 : 1.5) };
                    if (hex.Length == 0) dot.Child = new System.Windows.Shapes.Line { X1 = 5, Y1 = 15, X2 = 15, Y2 = 5, Stroke = Muted, StrokeThickness = 1.5 };
                    var ring = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), BorderBrush = sel ? (Brush)FindResource("Text") : Brushes.Transparent, Child = dot };
                    var b = new Button { Style = St("Ghost"), Padding = new Thickness(2), Margin = new Thickness(0, 0, 2, 2), Content = ring, ToolTip = c[0], Tag = "color:" + hex };
                    b.Click += (s, e) => { st.Color = hex.Length > 0 ? hex : null; st.Touched = true; draw(); if (st.Changed != null) st.Changed(); };
                    colors.Children.Add(b);
                }
                foreach (var ic in FolderStyles.IconChoices)
                {
                    var name = ic; bool sel = (st.Icon ?? "folder") == name;
                    var g = Icons.Make(name, 15, LookBrush(st.Color, (Brush)FindResource("Text"))); g.HorizontalAlignment = HorizontalAlignment.Center; g.VerticalAlignment = VerticalAlignment.Center;
                    var box = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(8), Background = sel ? (Brush)FindResource("PanelHi") : Brushes.Transparent, BorderBrush = sel ? B(Program.AccentHex) : Brushes.Transparent, BorderThickness = new Thickness(1.5), Child = g };
                    var b = new Button { Style = St("Ghost"), Padding = new Thickness(0), Margin = new Thickness(0, 0, 3, 3), Content = box, ToolTip = name.Replace('-', ' '), Tag = "icon:" + name };
                    b.Click += (s, e) => { st.Icon = name == "folder" ? null : name; st.Touched = true; draw(); if (st.Changed != null) st.Changed(); };
                    icons.Children.Add(b);
                }
            };
            st.Redraw = draw; draw();
            return sp;
        }
        // "Colour and icon..." on a folder
        KeysDialog FolderLookDialog(string folder, LookPick st)
        {
            var d = Dlg.Make("Colour and icon for " + folder, "Shown in the sidebar, on its items and in Organize for me. Synced to your other PCs.", null, "question", new DlgButton("Save", "accent"), new DlgButton("Cancel", "plain"));
            d.CancelIndex = 1; d.FocusIndex = 0; d.EnterIndex = 0;
            var sp = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
            var tileHost = new ContentControl(); head.Children.Add(tileHost);
            head.Children.Add(new TextBlock { Text = folder, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(head);
            Action tile = () => tileHost.Content = LookTile(st.Icon ?? "folder", st.Color, 34);
            st.Changed = tile; tile();
            sp.Children.Add(LookPicker(st));
            d.Extra = sp;
            return d;
        }
        void EditFolderLook(string folder)
        {
            if (vault == null || !vault.Data.Folders.Contains(folder)) return;
            var cur = FolderStyles.Get(vault.Data, folder);
            var st = new LookPick { Color = cur != null ? cur.Color : null, Icon = cur != null ? cur.Icon : null };
            if (Dlg.Show(this, FolderLookDialog(folder, st)) != 0) return;
            SetFolderLook(folder, st.Color, st.Icon);
        }
        string SetFolderLook(string folder, string color, string icon)
        {
            if (!FolderStyles.Set(vault.Data, folder, color, icon, DateTime.UtcNow.Ticks, Device.Id)) return "unchanged";
            SaveVault(string.IsNullOrEmpty(color) && string.IsNullOrEmpty(icon) ? folder + " has the plain folder look again." : folder + " has its new colour and icon - on your other PCs too after a sync."); ShowMain();
            return "ok";
        }
        // New folder: a name, and its colour and icon (a guess from the name - "School" -> graduation cap, purple - until you pick)
        KeysDialog NewFolderDialog(LookPick st, out TextBox name)
        {
            var d = Dlg.Make("New folder", "A name, and if you like a colour and an icon - you can change them later (right-click the folder).", null, "question", new DlgButton("Make the folder", "accent"), new DlgButton("Cancel", "plain"));
            d.CancelIndex = 1; d.FocusIndex = 0; d.EnterIndex = 0;
            var sp = new StackPanel();
            var row = new DockPanel();
            var tileHost = new ContentControl { Margin = new Thickness(0, 0, 10, 0) }; row.Children.Add(tileHost);
            var tb = new TextBox { Style = St("Field"), Tag = "newfolder-name", VerticalAlignment = VerticalAlignment.Center }; row.Children.Add(tb);
            sp.Children.Add(row);
            Action tile = () => tileHost.Content = LookTile(st.Icon ?? "folder", st.Color, 34);
            st.Changed = tile;
            tb.TextChanged += (s, e) =>
            {
                if (st.Touched) return;
                var g = FolderStyles.GuessFor(tb.Text); st.Icon = g != null ? g[0] : null; st.Color = g != null ? g[1] : null;
                if (st.Redraw != null) st.Redraw(); tile();
            };
            sp.Children.Add(LookPicker(st)); tile();
            d.Extra = sp; d.FirstFocus = tb; name = tb;
            return d;
        }
        void NewFolder()
        {
            var st = new LookPick(); TextBox tb;
            if (Dlg.Show(this, NewFolderDialog(st, out tb)) != 0) return;
            var n = (tb.Text ?? "").Trim(); if (n.Length == 0) { Toast("A folder needs a name - nothing made.", true); return; }
            MakeFolder(n, st.Color, st.Icon);
        }
        void MakeFolder(string n, string color, string icon)
        {
            if (!vault.Data.Folders.Contains(n)) vault.Data.Folders.Add(n);
            if (!string.IsNullOrEmpty(color) || !string.IsNullOrEmpty(icon)) FolderStyles.Set(vault.Data, n, color, icon, DateTime.UtcNow.Ticks, Device.Id);
            view = "folder:" + n; selected = null; editing = null; SaveVault("Folder \"" + n + "\" is ready - move items into it with the tick boxes, or pick it when you edit an item."); ShowMain();
        }

        // ---- Organize for me (2.28): the folder cards, Leave the rest, the counts
        string ProposedName(Proposal p) { string n; return orgRename.TryGetValue(p.Key, out n) && n.Trim().Length > 0 ? n.Trim() : p.Folder; }
        List<Item> OrgRest(List<Proposal> ps) { return Tidy.Rest(Scope().Items, ps); }
        // the items picked by hand under Leave the rest that are still there and still without a folder
        Dictionary<Item, string> OrgAssigned(List<Proposal> ps)
        {
            var o = new Dictionary<Item, string>();
            foreach (var it in OrgRest(ps)) { string f; if (orgAssign.TryGetValue(it.Id, out f) && !string.IsNullOrEmpty(f)) o[it] = f; }
            return o;
        }
        // ticked folder items + picked by hand, of every item without a folder
        int[] OrgCoverage(List<Proposal> ps)
        {
            int ticked = ps.Where(p => p.Kind == "folder").Sum(p => p.Items.Count(i => !orgOff.Contains(ItemKey(p, i))));
            return new[] { ticked + OrgAssigned(ps).Count, Scope().Items.Count(i => i.Deleted == null && string.IsNullOrEmpty(i.Folder)) };
        }
        void OrganizeFolderCards(StackPanel sp, List<Proposal> fps)
        {
            sp.Children.Add(Section("Folders", "folder", "By the kind of site, and like the logins you already put in folders. Only items that aren't in a folder yet. You can change a folder's name before you apply."));
            foreach (var p in fps)
            {
                var prop = p; var box = new StackPanel();
                var ik = prop.Items.Select(i => ItemKey(prop, i)).ToList(); int n = ik.Count(k => !orgOff.Contains(k));
                var hr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var head = new SwitchBox { Style = St("Tick"), IsChecked = n == ik.Count ? true : n == 0 ? false : (bool?)null, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Tick or untick all of this folder" };
                head.Click += (s, e) => { if (n == ik.Count) foreach (var k in ik) orgOff.Add(k); else foreach (var k in ik) orgOff.Remove(k); ShowMain(); };
                hr.Children.Add(head);
                var selAll = new Button { Style = St("Ghost"), Padding = new Thickness(8, 4, 8, 4), VerticalAlignment = VerticalAlignment.Center, Content = new TextBlock { Text = n == ik.Count ? "Deselect all" : "Select all", FontSize = 12 } };
                selAll.Click += (s, e) => { if (n == ik.Count) foreach (var k in ik) orgOff.Add(k); else foreach (var k in ik) orgOff.Remove(k); ShowMain(); };
                DockPanel.SetDock(selAll, Dock.Right); hr.Children.Add(selAll);
                var name = ProposedName(prop); var look = FolderLook(name, prop.Category);
                var tile = LookTile(look[0], look[1], 30); tile.Margin = new Thickness(8, 0, 10, 0); hr.Children.Add(tile);
                var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var nameBox = new TextBox { Style = St("Field"), Text = name, FontWeight = FontWeights.SemiBold, MaxWidth = 300, MinWidth = 150, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(6, 3, 6, 3), ToolTip = "The folder's name - change it before you apply (an existing folder's name puts them there)", Tag = "orgname:" + prop.Key };
                var sub = new TextBlock { Foreground = Muted, FontSize = 11.5, Margin = new Thickness(1, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
                Action subText = () =>
                {
                    var nn = (nameBox.Text ?? "").Trim(); if (nn.Length == 0) nn = prop.Folder;
                    sub.Text = (vault.Data.Folders.Contains(nn) ? "your folder" : "new folder") + "  -  " + n + " of " + ik.Count + " ticked";
                };
                nameBox.TextChanged += (s, e) => { var v = (nameBox.Text ?? "").Trim(); if (v.Length == 0 || v == prop.Folder) orgRename.Remove(prop.Key); else orgRename[prop.Key] = v; subText(); };
                subText();
                tx.Children.Add(nameBox); tx.Children.Add(sub); hr.Children.Add(tx);
                box.Children.Add(hr);
                var wrap = new WrapPanel { Margin = new Thickness(26, 0, 0, 0) };
                foreach (var it in prop.Items)
                {
                    var row = ItemTick(ItemKey(prop, it), it, null, 236); string why;
                    if (prop.Why.TryGetValue(it.Id, out why)) ((FrameworkElement)row).ToolTip = (prop.Sure.Contains(it.Id) ? "" : "A guess: ") + Upper1(why);
                    wrap.Children.Add(row);
                }
                box.Children.Add(wrap);
                sp.Children.Add(Card(box));
            }
        }
        static string Upper1(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }
        void OrganizeRest(StackPanel sp, List<Proposal> ps)
        {
            var rest = OrgRest(ps); if (rest.Count == 0) return;
            restPicked.IntersectWith(rest.Select(i => i.Id));
            var fps = ps.Where(p => p.Kind == "folder").ToList();
            sp.Children.Add(Section("Leave the rest", "box-archive", rest.Count + " item" + (rest.Count == 1 ? "" : "s") + " no folder fits for sure. They stay as they are - or pick a folder for some (tick several to move them together). Nothing moves until you apply."));
            var box = new StackPanel();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var all = new SwitchBox { Style = St("Tick"), IsChecked = restPicked.Count == 0 ? false : restPicked.Count == rest.Count ? true : (bool?)null, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Tick or untick them all" };
            all.Click += (s, e) => { if (restPicked.Count == rest.Count) restPicked.Clear(); else foreach (var i in rest) restPicked.Add(i.Id); ShowMain(); };
            top.Children.Add(all);
            var move = new Button { Style = St("Btn"), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(10, 0, 0, 0), IsEnabled = restPicked.Count > 0, Tag = "rest-move",
                Content = Icons.WithText("folder", restPicked.Count > 0 ? "Move " + restPicked.Count + " ticked to folder..." : "Move ticked to folder...", 12, (Brush)FindResource("Text")) };
            move.Click += (s, e) => FolderPickMenu(move, fps, f => { foreach (var id in restPicked) { if (f == null) orgAssign.Remove(id); else orgAssign[id] = f; } restPicked.Clear(); ShowMain(); });
            top.Children.Add(move);
            var assigned = rest.Count(i => orgAssign.ContainsKey(i.Id));
            top.Children.Add(new TextBlock { Text = assigned > 0 ? assigned + " picked" : "", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
            box.Children.Add(top);
            foreach (var it in restAll ? rest : rest.Take(RestShown))
            {
                var item = it; var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var t = new SwitchBox { Style = St("Tick"), IsChecked = restPicked.Contains(item.Id), VerticalAlignment = VerticalAlignment.Center };
                t.Click += (s, e) => { if (!restPicked.Remove(item.Id)) restPicked.Add(item.Id); ShowMain(); };
                row.Children.Add(t);
                string f; orgAssign.TryGetValue(item.Id, out f);
                var pick = new Button { Style = St("Ghost"), Padding = new Thickness(8, 4, 8, 4), VerticalAlignment = VerticalAlignment.Center, Tag = "rest-pick:" + item.Title };
                if (f != null)
                {
                    var c = new StackPanel { Orientation = Orientation.Horizontal };
                    var g = FolderGlyph(f, 12, B(Program.AccentHex), Tidy.CategoryOfFolder(f)); g.Margin = new Thickness(0, 0, 6, 0); c.Children.Add(g);
                    c.Children.Add(new TextBlock { Text = f, FontSize = 12, FontWeight = FontWeights.SemiBold, MaxWidth = 160, TextTrimming = TextTrimming.CharacterEllipsis });
                    pick.Content = c; pick.ToolTip = "Goes into " + f + " when you apply - click to change";
                }
                else pick.Content = new TextBlock { Text = "Move to folder...", FontSize = 12, Foreground = Muted };
                pick.Click += (s, e) => FolderPickMenu(pick, fps, nf => { if (nf == null) orgAssign.Remove(item.Id); else orgAssign[item.Id] = nf; ShowMain(); });
                DockPanel.SetDock(pick, Dock.Right); row.Children.Add(pick);
                var tile = Tile(item, 22); tile.Margin = new Thickness(8, 0, 8, 0); row.Children.Add(tile);
                var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                tx.Children.Add(new TextBlock { Text = item.Title, TextTrimming = TextTrimming.CharacterEllipsis });
                var subt = Subtitle(item); if (subt.Length > 0) tx.Children.Add(new TextBlock { Text = subt, Foreground = Muted, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
                row.Children.Add(tx);
                box.Children.Add(row);
            }
            if (!restAll && rest.Count > RestShown)
            {
                var more = new Button { Style = St("Ghost"), Padding = new Thickness(8, 4, 8, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(26, 6, 0, 0), Content = new TextBlock { Text = "Show all " + rest.Count, FontSize = 12 } };
                more.Click += (s, e) => { restAll = true; ShowMain(); };
                box.Children.Add(more);
            }
            sp.Children.Add(Card(box));
        }
        // a menu of folders: yours (with their look), the new ones proposed above, New folder..., Leave it
        void FolderPickMenu(FrameworkElement at, List<Proposal> fps, Action<string> pick)
        {
            var m = new ContextMenu();
            foreach (var f in vault.Data.Folders.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase))
            { var name = f; var mi = new MenuItem { Header = name, Icon = FolderGlyph(name, 12, Muted) }; mi.Click += (s, e) => pick(name); m.Items.Add(mi); }
            var fresh = fps.Select(p => new { n = ProposedName(p), c = p.Category }).Where(x => !vault.Data.Folders.Contains(x.n)).GroupBy(x => x.n).Select(g => g.First()).ToList();
            fresh.AddRange(orgAssign.Values.Where(v => !vault.Data.Folders.Contains(v) && !fresh.Any(x => x.n == v)).Distinct().Select(v => new { n = v, c = Tidy.CategoryOfFolder(v) }));
            if (fresh.Count > 0) m.Items.Add(new Separator());
            foreach (var x in fresh) { var name = x.n; var mi = new MenuItem { Header = name + "  (new)", Icon = FolderGlyph(name, 12, Muted, x.c) }; mi.Click += (s, e) => pick(name); m.Items.Add(mi); }
            m.Items.Add(new Separator());
            var nf = new MenuItem { Header = "New folder...", Icon = Icons.Make("folder-plus", 12, Muted) };
            nf.Click += (s, e) => { var n = Ask.Text(this, "New folder", "A name for the folder (it's made when you apply):", "Folder"); if (!string.IsNullOrWhiteSpace(n)) pick(n.Trim()); };
            m.Items.Add(nf);
            var leave = new MenuItem { Header = "Leave it" }; leave.Click += (s, e) => pick(null); m.Items.Add(leave);
            m.PlacementTarget = at; m.Placement = PlacementMode.Bottom; m.IsOpen = true;
        }
        // what's ticked, with the names typed and the items picked by hand (several proposals for one folder become one)
        List<Proposal> Chosen228(List<Proposal> ps)
        {
            var o = new List<Proposal>(); var byFolder = new Dictionary<string, Proposal>();
            Action<string, string, IEnumerable<Item>> add = (folder, cat, items) =>
            {
                var list = items.ToList(); if (list.Count == 0) return;
                Proposal p; if (!byFolder.TryGetValue(folder, out p)) { p = new Proposal { Kind = "folder", Key = "f|" + folder, Folder = folder, Category = cat ?? Tidy.CategoryOfFolder(folder), NewFolder = !vault.Data.Folders.Contains(folder) }; byFolder[folder] = p; o.Add(p); }
                foreach (var i in list) if (!p.Items.Contains(i)) p.Items.Add(i);
            };
            foreach (var p in ps)
            {
                if (p.Kind == "folder") add(ProposedName(p), p.Category, p.Items.Where(i => !orgOff.Contains(ItemKey(p, i))));
                else if (!orgOff.Contains(p.Key)) o.Add(p);
            }
            foreach (var kv in OrgAssigned(ps)) add(kv.Value, null, new[] { kv.Key });
            return o;
        }
        void ClearOrganizePicks() { orgOff.Clear(); orgRename.Clear(); orgAssign.Clear(); restPicked.Clear(); restAll = false; }

        // ---- developer tests only (inside HALLOW_KEYS_TESTDIR): made-up items' titles and folder names, never a secret
        string OrgTestCmd228(string cmd, string arg)
        {
            if (KeysSettings.TestDir == null) return "error unknown command";
            if (vault == null) return "error locked";
            Func<string, Item> byTitle = t => vault.Data.Items.FirstOrDefault(i => i.Title == t);
            switch (cmd)
            {
                case "orgtest-plan":
                    {
                        view = "organize"; selected = null; ShowMain();
                        var ps = CurrentProposals(); var cov = OrgCoverage(ps); var rest = OrgRest(ps);
                        return "ok " + Family.Json(new Dictionary<string, object> {
                            { "folders", ps.Where(p => p.Kind == "folder").Select(p => (object)new Dictionary<string, object> { { "folder", ProposedName(p) }, { "proposed", p.Folder }, { "new", !vault.Data.Folders.Contains(ProposedName(p)) }, { "category", p.Category ?? "" },
                                { "items", p.Items.Select(i => (object)i.Title).ToList() }, { "sure", p.Sure.Count }, { "on", p.Items.Count(i => !orgOff.Contains(ItemKey(p, i))) } }).ToList() },
                            { "rest", rest.Select(i => (object)i.Title).ToList() }, { "assigned", OrgAssigned(ps).ToDictionary(kv => kv.Key.Title, kv => (object)kv.Value) },
                            { "would", cov[0] }, { "unfiled", cov[1] }, { "coverText", CoverText(cov) },
                            { "cards", Walk(root).OfType<TextBox>().Count(t => (t.Tag as string ?? "").StartsWith("orgname:")) }, { "restRows", Walk(root).OfType<Button>().Count(b => (b.Tag as string ?? "").StartsWith("rest-pick:")) } });
                    }
                case "orgtest-rename": { var a = arg.Split('|'); if (a.Length < 2) return "error usage"; var p = CurrentProposals().FirstOrDefault(x => x.Kind == "folder" && x.Folder == a[0]); if (p == null) return "error no such proposal"; orgRename[p.Key] = a[1]; view = "organize"; ShowMain(); return "ok"; }
                case "orgtest-assign": { var a = arg.Split('|'); if (a.Length < 2) return "error usage"; var it = byTitle(a[0]); if (it == null) return "error no such item"; if (a[1].Length == 0) orgAssign.Remove(it.Id); else orgAssign[it.Id] = a[1]; view = "organize"; ShowMain(); return "ok"; }
                case "orgtest-untick": { var it = byTitle(arg); if (it == null) return "error no such item"; orgOff.Add("f|" + it.Id); view = "organize"; ShowMain(); return "ok"; }
                case "orgtest-applyui":
                    {
                        var ps = CurrentProposals(); view = "organize"; ShowMain();
                        var b = ApplyOrganize(ps); if (b == null) return "error nothing chosen";
                        return "ok " + Family.Json(new Dictionary<string, object> { { "moved", b.Moved }, { "folders", b.Folders }, { "websites", b.Websites }, { "merged", b.Merged }, { "styled", b.AddedStyles.Count } });
                    }
                case "orgtest-where": { var it = byTitle(arg); return it == null ? "error no such item" : "ok " + it.Folder; }
                case "orgtest-styles":
                    return "ok " + Family.Json(new Dictionary<string, object> { { "folders", vault.Data.Folders.Select(f => (object)f).ToList() },
                        { "styles", (vault.Data.FolderStyles ?? new List<FolderStyle>()).Where(s => s.IsSet).ToDictionary(s => s.Name, s => (object)((s.Color ?? "") + " " + (s.Icon ?? ""))) } });
                case "orgtest-style": { var a = arg.Split('|'); if (a.Length < 3) return "error usage"; if (!vault.Data.Folders.Contains(a[0])) return "error no such folder"; return SetFolderLook(a[0], a[1], a[2]); }
                case "orgtest-newfolder": { var a = arg.Split('|'); if (a.Length < 3) return "error usage"; MakeFolder(a[0], a[1], a[2]); return "ok"; }
                case "orgtest-lookdialog":
                    {
                        // the real "Colour and icon..." question, answered by clicking a colour and an icon in it (made-up folder names only)
                        var a = arg.Split('|'); if (a.Length < 3) return "error usage";
                        var keep = Dlg.Answer; string seen = "";
                        Dlg.Answer = dd =>
                        {
                            var btns = Walk(dd.Extra).OfType<Button>().ToList();
                            var cb = btns.FirstOrDefault(b => (b.Tag as string) == "color:" + a[1]); var ib = btns.FirstOrDefault(b => (b.Tag as string) == "icon:" + a[2]);
                            seen = btns.Count(b => (b.Tag as string ?? "").StartsWith("color:")) + " colours, " + btns.Count(b => (b.Tag as string ?? "").StartsWith("icon:")) + " icons";
                            if (cb != null) cb.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); if (ib != null) ib.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            return a.Length > 3 && a[3] == "cancel" ? 1 : 0;
                        };
                        try { EditFolderLook(a[0]); } finally { Dlg.Answer = keep; }
                        var s = FolderStyles.Get(vault.Data, a[0]);
                        return "ok " + seen + " | " + (s == null ? "none" : (s.Color ?? "") + " " + (s.Icon ?? ""));
                    }
                case "orgtest-newfolderdialog":
                    {
                        // the real New folder question: types the name, takes the guessed look (or picks an icon), Make the folder
                        var a = arg.Split('|'); var keep = Dlg.Answer;
                        Dlg.Answer = dd =>
                        {
                            var tb = Walk(dd.Extra).OfType<TextBox>().First(); tb.Text = a[0];
                            if (a.Length > 1 && a[1].Length > 0) { var ib = Walk(dd.Extra).OfType<Button>().FirstOrDefault(b => (b.Tag as string) == "icon:" + a[1]); if (ib != null) ib.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
                            return 0;
                        };
                        try { NewFolder(); } finally { Dlg.Answer = keep; }
                        var s = FolderStyles.Get(vault.Data, a[0]);
                        return "ok " + (vault.Data.Folders.Contains(a[0]) ? "made" : "not made") + " | " + (s == null ? "none" : (s.Color ?? "") + " " + (s.Icon ?? ""));
                    }
                case "orgtest-sidebar":
                    {
                        view = "all"; ShowMain();
                        var glyphs = Walk(root).OfType<FrameworkElement>().Select(x => x.Tag as string).Where(t => t != null && t.StartsWith("folderglyph:")).ToList();
                        var navs = Walk(root).OfType<Button>().Where(b => b.ContextMenu != null && b.ContextMenu.Items.OfType<MenuItem>().Any(mi => (mi.Header as string) == "Colour and icon...")).Count();
                        return "ok " + Family.Json(new Dictionary<string, object> { { "folderMenus", navs }, { "glyphs", glyphs.Select(g => (object)g).ToList() } });
                    }
            }
            return "error unknown command";
        }
        static string CoverText(int[] cov) { return cov[1] == 0 ? "Every item is in a folder." : cov[0] + " of " + cov[1] + " item" + (cov[1] == 1 ? "" : "s") + " without a folder would get one"; }

        // ---- developer snapshots (made-up data only, nothing fetched, nothing saved): the Organize page, Leave the rest, the folder look
        public static VaultData FakeData228()
        {
            var d = new VaultData(); d.Folders.AddRange(new[] { "Games", "Dev", "School" });
            Func<string, string, string, string, Item> L = (title, url, user, folder) => { var it = new Item { Title = title, Type = "login", Username = user, Password = "made-up-" + title.Length + "-pass", Folder = folder ?? "" }; if (url != null) it.Urls.Add(url); d.Items.Add(it); return it; };
            L("Steam", "https://store.steampowered.com", "player.one@example.com", "Games");
            L("GitHub", "https://github.com/login", "alex-example", "Dev");
            L("Canvas", "https://canvas.instructure.com", "alex.example", "School");
            L("MongoDB Atlas", "https://account.mongodb.com", "alex@example.com", null);
            L("GitLab", "https://gitlab.com/users/sign_in", "alex-example", null);
            L("AWS console", "https://signin.aws.amazon.com", "alex@example.com", null);
            L("Vercel", "https://vercel.com/login", "alex@example.com", null);
            L("Postman", "https://identity.getpostman.com", "alex@example.com", null);
            L("Pluralsight", "https://app.pluralsight.com", "alex@example.com", null);
            L("Udemy", "https://www.udemy.com", "alex@example.com", null);
            L("Duolingo", "https://www.duolingo.com", "alex.example", null);
            L("State University portal", "https://my.example.edu", "aexample", null);
            L("Aura", "https://my.aura.com", "alex@example.com", null);
            L("NordVPN", "https://my.nordaccount.com", "alex@example.com", null);
            L("Bitwarden", "https://vault.bitwarden.com", "alex@example.com", null);
            L("Bilt Rewards", "https://www.bilt.com", "alex@example.com", null);
            L("Zillow", "https://www.zillow.com", "alex@example.com", null);
            L("Riverside Apartments resident portal", "https://riverside.residentportal.com", "alex-4b", null);
            L("DoorDash", "https://www.doordash.com", "alex@example.com", null);
            L("Uber Eats", "https://www.ubereats.com", "alex@example.com", null);
            L("MyChart", "https://mychart.examplehealth.org", "alexexample", null);
            L("CVS Pharmacy", "https://www.cvs.com", "alex@example.com", null);
            L("IRS", "https://sa.www4.irs.gov", "alex-example", null);
            L("TurboTax", "https://myturbotax.intuit.com", "alex@example.com", null);
            L("Discord", "https://discord.com/login", "player.one@example.com", null);
            L("Reddit", "https://www.reddit.com", "player_one", null);
            L("Xbox", "https://account.xbox.com", "player.one@example.com", null);
            L("Slack", "https://example-team.slack.com", "alex@example.com", null);
            L("Zoom", "https://zoom.us/signin", "alex@example.com", null);
            L("Verizon", "https://www.verizon.com", "alex-example", null);
            L("Coinbase", "https://www.coinbase.com", "alex@example.com", null);
            L("Built", null, "alex@example.com", null);   // which one? left alone
            L("Example garden club", "https://gardenclub.example", "alex", null);
            L("My router", null, "admin", null);
            L("Old forum account", "https://boards.example.net", "alex_1999", null);
            d.FolderStyles = new List<FolderStyle> { new FolderStyle { Name = "Dev", Color = "#3A7FE6", Icon = "code", T = 1 }, new FolderStyle { Name = "School", Color = "#9558E0", Icon = "graduation-cap", T = 1 } };
            return d;
        }
        void Snap228(MainWindow unused)
        {
            var dir = snapDir; Func<string, string> at = n => Path.Combine(dir, n + ".png");
            var keep = Dlg.Answer; Dlg.Answer = dd => -1;
            try
            {
                foreach (var width in new[] { 1240, 980 })
                {
                    var sfx = width < 1000 ? "-narrow" : "";
                    var w = new MainWindow(false, true); w.vault = new Vault { Data = FakeData228() }; w.S.SyncOn = false;
                    w.S.SafetySnoozeUntil = DateTime.Now.AddDays(7).ToString("o"); w.S.OrganizeCardUntil = DateTime.Now.AddDays(7).ToString("o");
                    w.view = "organize"; w.ShowMain(); Snap.Save(w, at("v228-organize" + sfx), width, 2900);
                    w.ShowMain(); Snap.Save(w, at("v228-organize-top" + sfx), width, 760);
                    // a folder renamed, two items picked by hand, one ticked under Leave the rest
                    var ps = w.CurrentProposals(); var sec = ps.FirstOrDefault(p => p.Kind == "folder" && p.Category == Brands.Security);
                    if (sec != null) w.orgRename[sec.Key] = "Privacy & passwords";
                    var garden = w.vault.Data.Items.First(i => i.Title == "Example garden club"); var forum = w.vault.Data.Items.First(i => i.Title == "Old forum account");
                    w.orgAssign[garden.Id] = "Hobbies"; w.orgAssign[forum.Id] = "Dev"; w.restPicked.Add(w.vault.Data.Items.First(i => i.Title == "My router").Id);
                    w.ShowMain(); Snap.Save(w, at("v228-organize-picked" + sfx), width, 2900);
                    w.ApplyOrganize(w.CurrentProposals()); w.view = "all"; w.ShowMain(); Snap.Save(w, at("v228-sidebar-after" + sfx), width, 900);
                    w.view = "folder:Dev"; w.ShowMain(); Snap.Save(w, at("v228-folder-dev" + sfx), width, 760);
                    w.UndoOrganize(); w.ClearOrganizePicks();
                    // the look picker: Colour and icon... on School, and New folder (typing "Work" guesses a briefcase)
                    w.view = "all"; w.ShowMain();
                    var st = new LookPick { Color = "#9558E0", Icon = "graduation-cap" }; var ld = w.FolderLookDialog("School", st); Dlg.Build(ld); SnapDialog(w, ld, at("v228-look-dialog" + sfx), width, 860);
                    var ns = new LookPick(); TextBox tb; var nd = w.NewFolderDialog(ns, out tb); Dlg.Build(nd); tb.Text = "Work"; SnapDialog(w, nd, at("v228-new-folder" + sfx), width, 860);
                    // the edit form's folder buttons
                    w.StartEdit(w.vault.Data.Items.First(i => i.Title == "Vercel"), false); Snap.Save(w, at("v228-edit-folders" + sfx), width, 1100);
                }
            }
            finally { Dlg.Answer = keep; }
        }
    }
}
