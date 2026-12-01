// Hallow Keys 2.25 - the Authenticator screen (the parts without a window are in Auth225.cs):
//  - every 2FA code you can see (Travel Mode, the vault picked) in one list: the big code, a ring counting down (amber in the last 5 s),
//    the name and the account, favourites on top; click a code to copy it (SafeClip: the clipboard clears like every copy in Hallow Keys);
//    "Hide codes" shows dots until you click a code (the next click copies it); "next 123 456" in the last 10 seconds of a code
//  - Add a code: scan the QR code on your screen or a copied QR picture, paste an otpauth:// link, or type the setup key (SHA-1 / 256 / 512,
//    6 or 8 digits, 30 or 60 s) - a 2FA code on its own, without a login. The same key twice is never added.
//  - Import from Hallow Authenticator (its encrypted backup file and password) or a Google Authenticator export (the QR code or its
//    otpauth-migration:// link): each code goes into the login it belongs to, the rest become 2FA codes on their own - you check the list first.
// A 2FA code on its own is a normal item: it opens, edits and goes to the Trash like any other, syncs, and the phone shows it too.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace HallowKeys
{
    public partial class MainWindow
    {
        public static Func<long> AuthClock = Totp.Now;          // tests and --snap pictures use a fixed time
        string authSearch = "", authPanel;                     // authPanel: null, "add", "import"
        string authNote; bool authNoteBad;                     // the add card's last message
        List<AuthImport225.Row> authRows; string authSource;   // the import being checked ("Hallow Authenticator backup" / "Google Authenticator export")
        byte[] authFile; string authFileName;                  // a backup file waiting for its password (in memory only)
        readonly HashSet<string> authShown = new HashSet<string>();   // codes revealed while "Hide codes" is on (until you leave the screen)
        readonly List<Action> authTicks = new List<Action>(); DispatcherTimer authTimer;
        public static string LastAuthNote;                     // tests: what the screen last said (never a code or a key)

        int AuthCount() { return vault == null ? 0 : Codes225.All(Scope().Items).Count; }
        void OpenAuth() { view = "codes"; selected = null; editing = null; ShowMain(); }
        void AuthSay(string text, bool bad) { LastAuthNote = text; Toast(text, bad); }

        UIElement AuthPage()
        {
            authTicks.Clear(); if (authTimer != null) authTimer.Stop();
            ScrollViewer sv;
            var sp = Page("Authenticator", "Every 2FA code in your vault in one place - your logins' codes, 2FA fields and codes on their own. Click a code to copy it; the clipboard clears in " + SafeClip.ClearText + ".", out sv);
            sp.MaxWidth = 820;
            if (authPanel == "add") sp.Children.Add(AuthAddCard());
            else if (authPanel == "import") sp.Children.Add(AuthImportCard());
            // the bar: search, Hide codes, Add a code
            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var add = new Button { Style = St(authPanel == null ? "Accent" : "Ghost"), Padding = new Thickness(14, 7, 16, 7), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Scan a QR code, paste a link or type a setup key - or import from Hallow Authenticator or Google Authenticator" };
            var ac = new StackPanel { Orientation = Orientation.Horizontal }; var pl = Icons.Make("plus", 12, authPanel == null ? (Brush)FindResource("Bg") : Muted);   // one accent button per screen: the open card has its own pl.Margin = new Thickness(0, 0, 8, 0); pl.VerticalAlignment = VerticalAlignment.Center; ac.Children.Add(pl); ac.Children.Add(new TextBlock { Text = "Add a code" }); add.Content = ac;
            add.Click += (s, e) => AuthAddMenu(add);
            DockPanel.SetDock(add, Dock.Right); bar.Children.Add(add);
            var hide = new Button { Style = St("Ghost"), Padding = new Thickness(10, 7, 12, 7), VerticalAlignment = VerticalAlignment.Center, ToolTip = S.AuthHide ? "Show the codes" : "Show dots until you click a code (handy when someone can see your screen)" };
            var hc = new StackPanel { Orientation = Orientation.Horizontal }; var hi = Icons.Make(S.AuthHide ? "eye" : "eye-slash", 13, Muted); hi.Margin = new Thickness(0, 0, 7, 0); hi.VerticalAlignment = VerticalAlignment.Center; hc.Children.Add(hi); hc.Children.Add(new TextBlock { Text = S.AuthHide ? "Show codes" : "Hide codes" }); hide.Content = hc;
            hide.Click += (s, e) => { S.AuthHide = !S.AuthHide; authShown.Clear(); if (!KeysSettings.Frozen) S.Save(); ShowMain(); };
            DockPanel.SetDock(hide, Dock.Right); bar.Children.Add(hide);
            var sg = new Grid();
            var box = new TextBox { Style = St("Search"), Text = authSearch, ToolTip = "Search names, accounts and websites (never the keys)" };
            var mag = Icons.Make("magnifying-glass", 13, Muted); mag.HorizontalAlignment = HorizontalAlignment.Left; mag.VerticalAlignment = VerticalAlignment.Center; mag.Margin = new Thickness(13, 0, 0, 0); mag.IsHitTestVisible = false;
            var ph = new TextBlock { Text = "Search your codes", Foreground = Muted, Margin = new Thickness(36, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Visibility = authSearch.Length == 0 ? Visibility.Visible : Visibility.Collapsed };
            sg.Children.Add(box); sg.Children.Add(mag); sg.Children.Add(ph); bar.Children.Add(sg);
            sp.Children.Add(bar);
            var list = new StackPanel();
            sp.Children.Add(list);
            Action fill = () => AuthFill(list);
            box.TextChanged += (s, e) => { authSearch = box.Text; ph.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; fill(); };
            box.KeyDown += (s, e) => { if (e.Key == Key.Escape && box.Text.Length > 0) { box.Text = ""; e.Handled = true; } };
            fill();
            if (authTimer == null)
            {
                authTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                authTimer.Tick += (s, e) => { if (view != "codes" || vault == null) { authTimer.Stop(); authTicks.Clear(); return; } foreach (var t in authTicks.ToList()) t(); };
            }
            if (!Snap.On) authTimer.Start();
            return sv;
        }

        void AuthFill(StackPanel list)
        {
            list.Children.Clear(); authTicks.Clear();
            var all = Codes225.All(Scope().Items); var shown = Codes225.Search(all, authSearch);
            if (all.Count == 0)
            {
                var e = new StackPanel { Margin = new Thickness(4, 8, 4, 8) };
                e.Children.Add(new TextBlock { Text = "No 2FA codes yet", FontSize = 15, FontWeight = FontWeights.SemiBold });
                e.Children.Add(new TextBlock { Text = "Add a code with Add a code: scan the QR code a site shows when you turn on two-step sign-in, paste its setup key, or bring your codes over from Hallow Authenticator or Google Authenticator. Codes you add to your logins show up here too.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
                list.Children.Add(Card(e)); return;
            }
            if (shown.Count == 0) { list.Children.Add(new TextBlock { Text = "No code matches \"" + authSearch.Trim() + "\".", Foreground = Muted, Margin = new Thickness(4, 6, 0, 6) }); return; }
            var card = new StackPanel();
            bool favs = shown.Any(c => c.Fav), others = shown.Any(c => !c.Fav);
            if (favs && others) card.Children.Add(AuthLabel("FAVOURITES"));
            bool labelled = false;
            foreach (var c in shown)
            {
                if (favs && others && !c.Fav && !labelled) { card.Children.Add(AuthLabel("ALL CODES")); labelled = true; }
                card.Children.Add(AuthRow(c));
            }
            list.Children.Add(new Border { Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(6), Child = card });
            list.Children.Add(new TextBlock { Text = shown.Count + " of " + all.Count + " code" + (all.Count == 1 ? "" : "s") + (S.AuthHide ? "  -  codes hidden: click one to see it, again to copy it" : ""), Foreground = Muted, FontSize = 11, Margin = new Thickness(6, 8, 0, 0) });
        }
        TextBlock AuthLabel(string t) { return new TextBlock { Text = t, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Muted, Margin = new Thickness(10, 8, 0, 4) }; }

        // one code: ring | name and account | the code (and the next one) | more
        FrameworkElement AuthRow(AuthCode c)
        {
            var row = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 8, 6, 8), Cursor = Cursors.Hand, Tag = c.Key };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Action<double, int, bool> setRing; var ring = Ring(34, out setRing); ring.Margin = new Thickness(0, 0, 14, 0); ring.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(ring);
            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(mid, 1); g.Children.Add(mid);
            var tr = new StackPanel { Orientation = Orientation.Horizontal };
            if (c.Fav) { var st = Icons.Make("star", 11, B("#F0BE5A")); st.Margin = new Thickness(0, 0, 6, 0); st.VerticalAlignment = VerticalAlignment.Center; tr.Children.Add(st); }
            tr.Children.Add(new TextBlock { Text = c.Title.Length > 0 ? c.Title : "(no name)", FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            mid.Children.Add(tr);
            var sub = c.Account + (c.Kind == "code" ? "" : (c.Account.Length > 0 ? "  -  " : "") + (c.Kind == "login" ? "login" : "2FA field of " + ItemTypes.Name(c.Item.Type).ToLowerInvariant()));
            if (sub.Length > 0) mid.Children.Add(new TextBlock { Text = sub, Foreground = Muted, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis });
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 0, 4, 0), MinWidth = 120 }; Grid.SetColumn(right, 2); g.Children.Add(right);
            var code = new TextBlock { FontSize = 22, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Consolas"), HorizontalAlignment = HorizontalAlignment.Right };
            var next = new TextBlock { FontSize = 11, Foreground = Muted, HorizontalAlignment = HorizontalAlignment.Right };
            right.Children.Add(code); right.Children.Add(next);
            var more = new Button { Style = St("Ghost"), Padding = new Thickness(7, 5, 7, 5), Content = Icons.Make("ellipsis", 13, Muted), VerticalAlignment = VerticalAlignment.Center, ToolTip = "More" };
            more.Click += (s, e) => { AuthMore(c, more); e.Handled = true; };
            Grid.SetColumn(more, 3); g.Children.Add(more);
            row.Child = g;
            Func<bool> hidden = () => S.AuthHide && !authShown.Contains(c.Key);
            Action tick = () =>
            {
                var now = AuthClock(); var left = Codes225.Left(c.Spec, now);
                setRing(left / (double)c.Spec.Period, left, left <= Codes225.WarnSeconds);
                if (hidden()) { code.Text = c.Spec.Digits == 8 ? "•••• ••••" : "••• •••"; code.Foreground = Muted; next.Text = "Click to reveal"; return; }
                code.Text = Codes225.Group(Totp.Code(c.Spec, now)); code.Foreground = left <= Codes225.WarnSeconds ? B("#F0BE5A") : (Brush)FindResource("Text");
                next.Text = Codes225.ShowNext(c.Spec, now) ? "next " + Codes225.Group(Codes225.Next(c.Spec, now)) : "";
            };
            tick(); authTicks.Add(tick);
            row.ToolTip = S.AuthHide ? "Click to reveal, click again to copy" : "Click to copy";
            row.MouseEnter += (s, e) => row.Background = (Brush)FindResource("PanelHi");
            row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (s, e) => { AuthClick(c); tick(); };
            return row;
        }
        // a click on a code: reveal it (Hide codes), or copy it
        public void AuthClick(AuthCode c)
        {
            if (S.AuthHide && !authShown.Contains(c.Key)) { authShown.Add(c.Key); LastAuthNote = "revealed"; return; }
            var now = AuthClock();
            if (SafeClip.Copy(Totp.Code(c.Spec, now))) { MarkUsed(c.Item); AuthSay("Copied the code for " + c.Title + " - the clipboard clears in " + SafeClip.ClearText + ".", false); }
        }
        void AuthMore(AuthCode c, Button anchor)
        {
            var m = new ContextMenu();
            Action<string, string, Action> mi = (icon, text, go) => { var x = new MenuItem { Header = text, Icon = Icons.Make(icon, 13, Muted) }; x.Click += (s, e) => go(); m.Items.Add(x); };
            mi("copy", "Copy code", () => { authShown.Add(c.Key); AuthClick(c); });
            mi("copy", "Copy the next code", () => { if (SafeClip.Copy(Codes225.Next(c.Spec, AuthClock()))) AuthSay("Copied the next code for " + c.Title + " - it works from the next " + c.Spec.Period + "-second step.", false); });
            mi("vault", "Open in your vault", () => { view = "all"; tab = "all"; lastSearch = ""; selected = c.Item; editing = null; ShowMain(); });
            mi("pen", "Edit", () => StartEdit(c.Item, false));
            if (c.Kind == "code")
            {
                m.Items.Add(new Separator());
                mi("trash-can", "Move to Trash", () => { TrashItem(c.Item); ShowMain(); });
            }
            m.PlacementTarget = anchor; m.Placement = PlacementMode.Bottom; m.IsOpen = true;
        }
        // the countdown ring: a full circle in PanelHi, the time left in the accent (amber in the last seconds), the seconds in the middle
        FrameworkElement Ring(double size, out Action<double, int, bool> set)
        {
            var g = new Grid { Width = size, Height = size };
            g.Children.Add(new Ellipse { Stroke = (Brush)FindResource("PanelHi"), StrokeThickness = 3 });
            var arc = new Path { StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            g.Children.Add(arc);
            var num = new TextBlock { FontSize = 10.5, Foreground = Muted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(num);
            var accent = B(Program.AccentHex); var warn = B("#F0BE5A");
            set = (frac, left, w) =>
            {
                frac = Math.Max(0.001, Math.Min(0.999, frac)); double r = (size - 3) / 2, cx = size / 2, cy = size / 2;
                double a = 2 * Math.PI * frac; var end = new Point(cx + r * Math.Sin(a), cy - r * Math.Cos(a));
                var fig = new PathFigure { StartPoint = new Point(cx, cy - r), IsClosed = false };
                fig.Segments.Add(new ArcSegment { Point = end, Size = new Size(r, r), SweepDirection = SweepDirection.Clockwise, IsLargeArc = frac > 0.5 });
                arc.Data = new PathGeometry(new[] { fig }); arc.Stroke = w ? warn : accent;
                num.Text = left.ToString(); num.Foreground = w ? warn : Muted;
            };
            return g;
        }

        // ---- Add a code
        void AuthAddMenu(Button anchor)
        {
            var m = new ContextMenu();
            Action<string, string, Action> mi = (icon, text, go) => { var x = new MenuItem { Header = text, Icon = Icons.Make(icon, 13, Muted) }; x.Click += (s, e) => go(); m.Items.Add(x); };
            mi("expand", "Scan a QR code on your screen", () => { authPanel = "add"; authNote = null; ShowMain(); AuthScan(GrabScreen()); });
            mi("clipboard", "Use a copied QR picture", () => { authPanel = "add"; authNote = null; ShowMain(); AuthScan(ClipboardPicture()); });
            mi("keyboard", "Paste a link or type a setup key", () => { authPanel = "add"; authNote = null; authAddKey = ""; ShowMain(); });
            m.Items.Add(new Separator());
            mi("file-import", "Import from Hallow Authenticator...", AuthPickBackup);
            mi("link", "Import a Google Authenticator export...", () => { authPanel = "add"; authNote = "Scan the export QR code (Google Authenticator: Transfer accounts > Export) or paste its otpauth-migration:// link, then Add."; authNoteBad = false; ShowMain(); });
            m.PlacementTarget = anchor; m.Placement = PlacementMode.Bottom; m.IsOpen = true;
        }
        string authAddKey = "", authAddName = "", authAddAccount = "", authAddAlgo = "SHA1"; int authAddDigits = 6, authAddPeriod = 30;
        UIElement AuthAddCard()
        {
            var s = new StackPanel();
            s.Children.Add(new TextBlock { Text = "Add a 2FA code", FontSize = 15, FontWeight = FontWeights.SemiBold });
            s.Children.Add(new TextBlock { Text = "A code on its own, without a login - for the sites you only keep 2FA for. To add a code to a login, edit the login.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) });
            var scan = new WrapPanel { Margin = new Thickness(-8, 0, 0, 6) };
            Func<string, string, Button> sb = (icon, text) => { var b = new Button { Style = St("Ghost"), Padding = new Thickness(8, 4, 10, 4), Margin = new Thickness(0, 0, 6, 0) }; var c = new StackPanel { Orientation = Orientation.Horizontal }; var ic = Icons.Make(icon, 12, Muted); ic.Margin = new Thickness(0, 0, 6, 0); c.Children.Add(ic); c.Children.Add(new TextBlock { Text = text, FontSize = 12 }); b.Content = c; scan.Children.Add(b); return b; };
            var scr = sb("expand", "Scan QR from screen"); scr.ToolTip = "Reads the QR code showing anywhere on your screens (Hallow Keys steps aside for a moment)";
            var clip = sb("clipboard", "Use a copied QR picture"); clip.ToolTip = "Reads a QR code from a picture you copied (for example with Win+Shift+S)";
            var imp = sb("file-import", "Import from Hallow Authenticator");
            s.Children.Add(scan);
            Func<string, string, TextBox> field = (label, val) => { s.Children.Add(new TextBlock { Text = label, Foreground = Muted, FontSize = 11.5, Margin = new Thickness(0, 6, 0, 3) }); var t = new TextBox { Style = St("Field"), Text = val }; s.Children.Add(t); return t; };
            var key = field("Setup key or otpauth:// link (a Google Authenticator export link works too)", authAddKey); key.FontFamily = new FontFamily("Consolas");
            var name = field("Name (the site or app)", authAddName);
            var acct = field("Account (optional)", authAddAccount);
            // for a typed setup key: the settings the site gave (most use SHA-1, 6 digits, 30 seconds)
            s.Children.Add(new TextBlock { Text = "For a typed setup key (a link brings its own)", Foreground = Muted, FontSize = 11.5, Margin = new Thickness(0, 8, 0, 3) });
            var pills = new WrapPanel();
            Action keep = () => { authAddKey = key.Text; authAddName = name.Text; authAddAccount = acct.Text; };
            Action<string, bool, Action> pill = (text, on, go) => { var p = new Button { Content = text, Style = St(on ? "PillOn" : "Pill"), Padding = new Thickness(11, 4, 11, 4), FontSize = 11.5, Margin = new Thickness(0, 0, 4, 4) }; p.Click += (x, y) => { keep(); go(); ShowMain(); }; pills.Children.Add(p); };
            foreach (var a in new[] { "SHA1", "SHA256", "SHA512" }) { var al = a; pill(al.Replace("SHA", "SHA-"), authAddAlgo == al, () => authAddAlgo = al); }
            pills.Children.Add(new Border { Width = 10 });
            foreach (var d in new[] { 6, 8 }) { var dd = d; pill(dd + " digits", authAddDigits == dd, () => authAddDigits = dd); }
            pills.Children.Add(new Border { Width = 10 });
            foreach (var p in new[] { 30, 60 }) { var pp = p; pill(pp + " s", authAddPeriod == pp, () => authAddPeriod = pp); }
            s.Children.Add(pills);
            if (!string.IsNullOrEmpty(authNote)) s.Children.Add(new TextBlock { Text = authNote, Foreground = authNoteBad ? B("#F0BE5A") : Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
            var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            var go2 = new Button { Content = "Add code", Style = St("Accent"), MinWidth = 100, Margin = new Thickness(0, 0, 8, 0) };
            var cancel = new Button { Content = "Cancel", Style = St("Ghost") };
            go2.Click += (x, y) => { keep(); AuthAddNow(); };
            cancel.Click += (x, y) => { authPanel = null; authNote = null; authAddKey = authAddName = authAddAccount = ""; ShowMain(); };
            scr.Click += (x, y) => { keep(); AuthScan(GrabScreen()); };
            clip.Click += (x, y) => { keep(); AuthScan(ClipboardPicture()); };
            imp.Click += (x, y) => { keep(); AuthPickBackup(); };
            btns.Children.Add(go2); btns.Children.Add(cancel); s.Children.Add(btns);
            return Card(s);
        }
        // a picture read for the add card: a 2FA link or a Google Authenticator export goes into the key box
        public void AuthScan(GrayImage g)
        {
            authPanel = "add";
            if (g == null) { authNote = "There's no picture to read - copy the QR code first (Win+Shift+S), or show it on the screen."; authNoteBad = true; AuthSay(authNote, true); ShowMain(); return; }
            var texts = QrRead.Read(g);
            var mig = texts.FirstOrDefault(Migration225.Is);
            if (mig != null) { authAddKey = mig; authNote = "Found a Google Authenticator export - Add shows its codes before anything is saved."; authNoteBad = false; LastAuthNote = authNote; ShowMain(); return; }
            var f = QrScan.Classify(texts);
            if (f.Uri == null) { authNote = f.Why; authNoteBad = true; AuthSay(f.Why, true); ShowMain(); return; }
            authAddKey = f.Uri; authAddName = (f.Spec.Issuer ?? "").Trim(); authAddAccount = (f.Spec.Account ?? "").Trim();
            authNote = "Found the 2FA QR code" + (authAddName.Length > 0 ? " for " + authAddName : "") + ". Add keeps it, then type the code into the site."; authNoteBad = false; LastAuthNote = authNote;
            ShowMain();
        }
        public void AuthAddNow()
        {
            var text = (authAddKey ?? "").Trim();
            Action<string> bad = m => { authNote = m; authNoteBad = true; AuthSay(m, true); ShowMain(); };
            if (Migration225.Is(text))
            {
                List<Migration225.Entry> list;
                try { list = Migration225.Parse(text); } catch (FormatException ex) { bad(ex.Message); return; }
                AuthStartImport(Migration225.AsEntries(list), "Google Authenticator export"); return;
            }
            var why = Codes225.Problem(text); if (why != null) { bad(why); return; }
            string link;
            if (text.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase)) link = text;
            else
            {
                var sec = Totp.Base32(text); if (sec == null || sec.Length < 5) { bad("That setup key isn't valid - it's letters A-Z and digits 2-7."); return; }
                link = Codes225.Link(authAddName, authAddAccount, Codes225.Base32(sec), authAddAlgo, authAddDigits, authAddPeriod);
            }
            var spec = Totp.Parse(link); if (spec == null) { bad("That code's settings aren't ones Hallow Keys can use."); return; }
            var have = Codes225.Holder(vault.Data.Items, spec);
            if (have != null) { bad("That code is already in \"" + have.Title + "\" - nothing was added."); return; }
            var it = Codes225.NewCode(authAddName, authAddAccount, link, "", "");
            Vaults.Put(it, Vaults.DefaultFor(vault.Data, curVault, Travel)); vault.Data.Items.Add(it);
            authPanel = null; authNote = null; authAddKey = authAddName = authAddAccount = ""; authAddAlgo = "SHA1"; authAddDigits = 6; authAddPeriod = 30;
            LastAuthNote = "Added the 2FA code for " + it.Title + ".";
            SaveVault(LastAuthNote); ShowMain();
        }

        // ---- Import (Hallow Authenticator's backup file, or a Google Authenticator export): check the list, then add
        void AuthPickBackup()
        {
            string path = KeysSettings.TestDir != null ? Environment.GetEnvironmentVariable("HALLOW_KEYS_TEST_AUTHFILE") : null;
            if (KeysSettings.TestDir == null)
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Pick a Hallow Authenticator backup", Filter = "Hallow Authenticator backup (*.hallowauth;*.json)|*.hallowauth;*.json|All files (*.*)|*.*" };
                if (dlg.ShowDialog(this) != true) return; path = dlg.FileName;
            }
            if (string.IsNullOrEmpty(path)) return;
            byte[] bytes;
            try { var fi = new System.IO.FileInfo(path); if (fi.Length > AuthImport225.MaxBytes) { AuthSay("That file is too big to be a Hallow Authenticator backup.", true); return; } bytes = System.IO.File.ReadAllBytes(path); }
            catch (Exception ex) { AuthSay("Couldn't read the file: " + ex.Message, true); return; }
            if (AuthImport225.Kind(bytes) == null) { AuthSay("That isn't a Hallow Authenticator backup - in Hallow Authenticator, Settings > Save a backup file makes one.", true); return; }
            authFile = bytes; authFileName = System.IO.Path.GetFileName(path); authRows = null; authPanel = "import"; authNote = null; ShowMain();
        }
        public void AuthOpenBackup(string password)
        {
            if (authFile == null) return;
            try { var entries = AuthImport225.Read(authFile, password); authFile = null; AuthStartImport(entries, "Hallow Authenticator backup"); }
            catch (AuthImport225.WrongPassword ex) { authNote = ex.Message; authNoteBad = true; AuthSay(ex.Message, true); ShowMain(); }
            catch (AuthImport225.FileProblem ex) { authNote = ex.Message; authNoteBad = true; authFile = null; AuthSay(ex.Message, true); ShowMain(); }
        }
        void AuthStartImport(List<AuthImport225.Entry> entries, string source)
        {
            authRows = AuthImport225.Plan(entries, Scope().Items.ToList()); authSource = source; authPanel = "import"; authNote = null; authAddKey = "";
            LastAuthNote = authRows.Count + " codes read"; ShowMain();
        }
        public List<AuthImport225.Row> AuthRows { get { return authRows; } }
        UIElement AuthImportCard()
        {
            var s = new StackPanel();
            if (authRows == null)   // the backup's password
            {
                s.Children.Add(new TextBlock { Text = "Import from Hallow Authenticator", FontSize = 15, FontWeight = FontWeights.SemiBold });
                var passcode = authFile != null && AuthImport225.Kind(authFile) == "passcode";
                s.Children.Add(new TextBlock { Text = (authFileName ?? "The backup") + " is locked with " + (passcode ? "the Authenticator passcode it had when it was made" : "its backup password") + ". It's opened here, in memory only - nothing is sent anywhere.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) });
                var pb = new PasswordBox { Style = St("Pwd") }; s.Children.Add(pb);
                if (!string.IsNullOrEmpty(authNote)) s.Children.Add(new TextBlock { Text = authNote, Foreground = authNoteBad ? B("#F0BE5A") : Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
                var br = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
                var open = new Button { Content = "Open the backup", Style = St("Accent"), Margin = new Thickness(0, 0, 8, 0) }; open.Click += (x, y) => { var p = pb.Password; pb.Clear(); AuthOpenBackup(p); };
                pb.KeyDown += (x, y) => { if (y.Key == Key.Enter) { var p = pb.Password; pb.Clear(); AuthOpenBackup(p); } };
                var cancel = new Button { Content = "Cancel", Style = St("Ghost") }; cancel.Click += (x, y) => { authFile = null; authPanel = null; authNote = null; ShowMain(); };
                br.Children.Add(open); br.Children.Add(cancel); s.Children.Add(br);
                Dispatcher.BeginInvoke(new Action(() => pb.Focus()), DispatcherPriority.Input);
                return Card(s);
            }
            var rows = authRows; var items = vault.Data.Items;
            s.Children.Add(new TextBlock { Text = "Check what comes in - " + authSource, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            int into = rows.Count(r => r.State == AuthImport225.State.Into), nw = rows.Count(r => r.State == AuthImport225.State.New), rep = rows.Count(r => r.State == AuthImport225.State.Replace),
                already = rows.Count(r => r.State == AuthImport225.State.Already || r.State == AuthImport225.State.Duplicate), cant = rows.Count(r => r.State == AuthImport225.State.Cant);
            var parts = new List<string>();
            if (into > 0) parts.Add(into + " into your logins"); if (nw > 0) parts.Add(nw + " on their own"); if (rep > 0) parts.Add(rep + " would replace a login's key");
            if (already > 0) parts.Add(already + " already in Hallow Keys"); if (cant > 0) parts.Add(cant + " can't come in");
            s.Children.Add(new TextBlock { Text = rows.Count + " code" + (rows.Count == 1 ? "" : "s") + ": " + string.Join(", ", parts) + ". Ticked ones are added when you click Add; nothing is saved before.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 10) });
            foreach (var r in rows)
            {
                var row = r; var line = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var t = new CheckBox { Style = St("Tick"), IsChecked = r.On && AuthImport225.CanTick(r), IsEnabled = AuthImport225.CanTick(r), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 10, 0) };
                t.Click += (x, y) => { row.On = t.IsChecked == true; ShowMain(); };
                line.Children.Add(t);
                if (AuthImport225.CanTick(r) && r.Candidates.Count > 0)
                {
                    var cb = new ComboBox { Style = St("Combo"), MinWidth = 150, MaxWidth = 220, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10, 0, 0, 0), ToolTip = "Where this code goes" };
                    cb.Items.Add(new ComboBoxItem { Content = "On its own", Tag = "" });
                    foreach (var id in r.Candidates) { var li = items.FirstOrDefault(i => i.Id == id); if (li != null) cb.Items.Add(new ComboBoxItem { Content = li.Title + (li.Username.Length > 0 ? " (" + li.Username + ")" : ""), Tag = id }); }
                    cb.SelectedItem = cb.Items.OfType<ComboBoxItem>().FirstOrDefault(x => (string)x.Tag == (r.TargetId ?? "")) ?? cb.Items[0];
                    cb.SelectionChanged += (x, y) => { var tag = (string)((ComboBoxItem)cb.SelectedItem).Tag; var i = authRows.IndexOf(row); if (i >= 0) authRows[i] = AuthImport225.Retarget(row, tag.Length == 0 ? null : tag, vault.Data.Items); ShowMain(); };
                    DockPanel.SetDock(cb, Dock.Right); line.Children.Add(cb);
                }
                var tx = new StackPanel();
                tx.Children.Add(new TextBlock { Text = (r.Entry.Name.Length > 0 ? r.Entry.Name : "(no name)") + (r.Entry.Issuer.Length > 0 && r.Entry.Label.Length > 0 ? "  -  " + r.Entry.Label : ""), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                var ok = r.State == AuthImport225.State.Into || r.State == AuthImport225.State.New;
                tx.Children.Add(new TextBlock { Text = r.Why, Foreground = ok ? Muted : r.State == AuthImport225.State.Replace ? B("#F0BE5A") : Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Opacity = AuthImport225.CanTick(r) ? 1 : 0.8 });
                line.Children.Add(tx);
                s.Children.Add(line);
            }
            int n = rows.Count(r => r.On && AuthImport225.CanTick(r));
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            var add = new Button { Content = "Add " + n + " code" + (n == 1 ? "" : "s"), Style = St("Accent"), IsEnabled = n > 0, Margin = new Thickness(0, 0, 8, 0) };
            add.Click += (x, y) => AuthApplyImport();
            var cancel2 = new Button { Content = "Cancel", Style = St("Ghost") }; cancel2.Click += (x, y) => { authRows = null; authPanel = null; ShowMain(); };
            bar.Children.Add(add); bar.Children.Add(cancel2); s.Children.Add(bar);
            return Card(s);
        }
        public void AuthApplyImport()
        {
            if (authRows == null) return;
            var res = AuthImport225.Apply(vault.Data, authRows, Vaults.DefaultFor(vault.Data, curVault, Travel), DateTime.Now);
            authRows = null; authPanel = null;
            var parts = new List<string>(); if (res.Into > 0) parts.Add(res.Into + " into logins"); if (res.New > 0) parts.Add(res.New + " on their own"); if (res.Replaced > 0) parts.Add(res.Replaced + " replaced (the old keys are kept in the logins)");
            LastAuthNote = parts.Count == 0 ? "Nothing was added." : "Added 2FA codes: " + string.Join(", ", parts) + ".";
            if (parts.Count > 0) SaveVault(LastAuthNote); else Toast(LastAuthNote);
            ShowMain();
        }

        // ---- --snap pictures (made-up codes only, a fixed time, nothing saved)
        void Snap225(MainWindow unused)
        {
            var w = new MainWindow(false, true); var d = FakeData();
            Func<string, string, string, bool, Item> code = (title, acct, link, fav) => { var it = Codes225.NewCode(title, acct, link, "", ""); it.Favorite = fav; d.Items.Add(it); return it; };
            code("GitHub", "alex-example", "otpauth://totp/GitHub:alex-example?secret=JBSWY3DPEHPK3PXQ&issuer=GitHub", true);
            code("ZQ Bank", "pat", "otpauth://totp/ZQ%20Bank:pat?secret=NBSWY3DPO5XXE3DE&issuer=ZQ%20Bank&digits=8", false);
            code("Dropbox", "pat@example.com", "otpauth://totp/Dropbox:pat%40example.com?secret=GEZDGNBVGY3TQOJQGEZDGNBV&issuer=Dropbox&algorithm=SHA256&period=60", false);
            code("A very long name for a game launcher's two-step sign-in", "player.one.with.a.long.address@example.com", "otpauth://totp/x?secret=ONSWG4TFORZWK5DT", false);
            w.vault = new Vault { Data = d }; w.S.SyncOn = false; w.S.SafetySnoozeUntil = DateTime.Now.AddDays(7).ToString("o"); w.S.OrganizeCardUntil = DateTime.Now.AddDays(7).ToString("o");
            var keepClock = AuthClock; var dir = snapDir;
            try
            {
                foreach (var width in new[] { 1180, 980 })
                {
                    var sfx = width < 1000 ? "-narrow" : "";
                    AuthClock = () => 1767225600L + 12;   // 18 s left: no "next" yet
                    w.view = "codes"; w.authPanel = null; w.authSearch = ""; w.S.AuthHide = false; w.ShowMain(); Snap.Save(w, System.IO.Path.Combine(dir, "v225-auth" + sfx + ".png"), width, 900);
                    AuthClock = () => 1767225600L + 26;   // 4 s left: the next code and the amber ring
                    w.ShowMain(); Snap.Save(w, System.IO.Path.Combine(dir, "v225-auth-next" + sfx + ".png"), width, 900);
                    w.S.AuthHide = true; w.authShown.Clear(); w.authShown.Add(Codes225.All(d.Items).First(c => c.Title == "GitHub").Key); w.ShowMain(); Snap.Save(w, System.IO.Path.Combine(dir, "v225-auth-hidden" + sfx + ".png"), width, 900); w.S.AuthHide = false;
                    w.authSearch = "bank"; w.ShowMain(); Snap.Save(w, System.IO.Path.Combine(dir, "v225-auth-search" + sfx + ".png"), width, 700); w.authSearch = "";
                    w.authPanel = "add"; w.authAddKey = "otpauth://totp/ZQ%20Forum:playerone?secret=KRSXG5CTMVRXEZLU&issuer=ZQ%20Forum"; w.authAddName = "ZQ Forum"; w.authAddAccount = "playerone";
                    w.authNote = "Found the 2FA QR code for ZQ Forum. Add keeps it, then type the code into the site."; w.authNoteBad = false;
                    w.ShowMain(); Snap.Save(w, System.IO.Path.Combine(dir, "v225-auth-add" + sfx + ".png"), width, 1200);
                    w.authPanel = "import"; w.authRows = null; w.authFile = System.Text.Encoding.UTF8.GetBytes("{\"format\":\"hallow-authenticator-backup\"}"); w.authFileName = "made-up.hallowauth"; w.authNote = null;
                    w.ShowMain(); Snap.Save(w, System.IO.Path.Combine(dir, "v225-auth-password" + sfx + ".png"), width, 900);
                    var entries = new List<AuthImport225.Entry> {
                        new AuthImport225.Entry { Issuer = "Steam", Label = "player.one", Secret = "JBSWY3DPEHPK3PXA" },
                        new AuthImport225.Entry { Issuer = "Example Mail", Label = "me@example.com", Secret = "KRSXG5CTMVRXEZLV" },
                        new AuthImport225.Entry { Issuer = "Netflix", Label = "alex@example.com", Secret = "MFRGGZDFMZTWQ2LK" },
                        new AuthImport225.Entry { Issuer = "GitHub", Label = "alex-example", Secret = "JBSWY3DPEHPK3PXQ" },
                        new AuthImport225.Entry { Type = "hotp", Issuer = "ZQ Token", Label = "pat", Secret = "IFBEGRCFIZDUQSKK" },
                        new AuthImport225.Entry { Type = "steam", Issuer = "Steam", Label = "player.one", Secret = "AAECAwQ=", SecretFormat = "base64" } };
                    w.authFile = null; w.AuthStartImport(entries, "Hallow Authenticator backup"); Snap.Save(w, System.IO.Path.Combine(dir, "v225-auth-import" + sfx + ".png"), width, 1300);
                    w.authRows = null; w.authPanel = null;
                    w.view = "all"; w.tab = "all"; w.selected = d.Items.First(i => i.Type == Codes225.Type && i.Title == "GitHub"); w.ShowMain(); Snap.Save(w, System.IO.Path.Combine(dir, "v225-code-detail" + sfx + ".png"), width, 800);
                    w.StartEdit(w.selected, false); Snap.Save(w, System.IO.Path.Combine(dir, "v225-code-edit" + sfx + ".png"), width, 1300); w.editing = null;
                    // Organize for me: a merge that would add another site says so
                    var a = new Item { Type = "login", Title = "microsoft.com", Username = "pat@example.com", Password = "made-up-1", Urls = { "https://login.microsoftonline.com" }, Updated = DateTime.Now };
                    var b2 = new Item { Type = "login", Title = "microsoft.com", Username = "pat@example.com", Password = "made-up-1", Urls = { "https://login.microsoftonline.com", "https://chatgpt.com" }, Updated = DateTime.Now.AddDays(-30) };
                    d.Items.Add(a); d.Items.Add(b2);
                    w.view = "organize"; w.ShowMain(); Snap.Save(w, System.IO.Path.Combine(dir, "v225-organize-merge-site" + sfx + ".png"), width, 2400);
                    d.Items.Remove(a); d.Items.Remove(b2);
                }
                var empty = new MainWindow(false, true); empty.vault = new Vault { Data = new VaultData() }; empty.S.SyncOn = false; empty.S.SafetySnoozeUntil = DateTime.Now.AddDays(7).ToString("o");
                empty.view = "codes"; empty.ShowMain(); Snap.Save(empty, System.IO.Path.Combine(dir, "v225-auth-empty.png"), 1060, 600); empty.Close();
            }
            finally { AuthClock = keepClock; }
            w.Close();
        }
    }
}
