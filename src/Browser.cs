// Hallow Keys v1.1 - the Browser page and the app's side of the extension link.
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace HallowKeys
{
    public partial class MainWindow
    {
        NativeServer native;
        void StartNative()
        {
            native = new NativeServer(f => OnUi(f), () => vault, () => { if (TestNoShow) TestLog("native: open asked"); else ShowFromTray(); }, msg => { SaveVault(msg); if (selected == null) ShowMain(); else FillList(); Notify("Hallow Keys", msg); });
            native.Visible = i => IsShown(i); native.Used = MarkUsedId; native.NewVaultId = () => vault == null ? null : Vaults.DefaultFor(vault.Data, curVault, Travel);   // v2.1
            native.HelloOn = () => S.UseHello && Hello.Enabled; native.Prefs = () => S;   // v2.16: Autofill and autosave
            native.Log = s => TestLog(s); RelatedOrigins.Log = s => TestLog(s);   // v2.3, v2.12
            native.NotSite = (i, on) => SetNotSite(i, on);   // v2.24: "Never for this login" goes into the vault's shared list
            Wire230();   // v2.30: "open" with an id, the Activity list, this PC's id for "Not on this site" (Browser230.cs)
            native.Start();
        }
        partial void OnQuit() { if (native != null) native.Stop(); }
        partial void SnapExtraImpl(Action<MainWindow, string> save) { view = "browser"; ShowMain(); save(this, "browser.png"); SnapExtra2(save); }
        partial void SnapExtra2(Action<MainWindow, string> save);
        static string ExtensionFolder { get { return Path.Combine(Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), "extension"); } }

        partial void ExtraNavImpl(StackPanel nav, Action<string, string, string, int> navBtn) { navBtn("browser", "puzzle-piece", "Browser", -1); ExtraNav2(nav, navBtn); }
        partial void ExtraNav2(StackPanel nav, Action<string, string, string, int> navBtn);
        partial void ExtraPageImpl(string v, DockPanel dock, ref bool handled)
        {
            if (v == "browser") { dock.Children.Add(BrowserPage()); handled = true; return; }
            ExtraPage2(v, dock, ref handled);
        }
        partial void ExtraPage2(string v, DockPanel dock, ref bool handled);

        UIElement BrowserPage()
        {
            ScrollViewer sv; var sp = Page("Browser autofill", "Fill logins, cards and addresses in Chrome, Edge, Brave, Opera, Opera GX, Vivaldi, Arc, Chromium, Yandex and Firefox. Hallow Keys fills only when you pick something - in the suggestions under a box, the key icon or the extension button - never by itself, never into hidden boxes, logins only on the site they were saved for, and cards and addresses only on secure (https) pages.", out sv);
            var s1 = new StackPanel();
            s1.Children.Add(new TextBlock { Text = "1. Connect your browsers", FontWeight = FontWeights.SemiBold, FontSize = 14 });
            s1.Children.Add(new TextBlock { Text = "Lets the Hallow Keys extension talk to this app (a small setting for your Windows account; nothing in the browsers is changed).", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var con = new Button { Content = "Connect browsers", Style = St(NativeHost.Registered ? "Btn" : "Accent"), Margin = new Thickness(0, 0, 8, 0) };
            con.Click += (s, e) => { try { NativeHost.Register(System.Reflection.Assembly.GetExecutingAssembly().Location); Toast("Connected - every browser installed here can now reach Hallow Keys."); ShowMain(); } catch (Exception ex) { Toast("Couldn't connect: " + ex.Message, true); } };
            row.Children.Add(con);
            row.Children.Add(new TextBlock { Text = NativeHost.Registered ? "Connected" : "Not connected yet", Foreground = NativeHost.Registered ? B("#6ED28C") : B("#F0BE5A"), VerticalAlignment = VerticalAlignment.Center });
            s1.Children.Add(row); sp.Children.Add(Card(s1));
            sp.Children.Add(BrowserTable());   // v2.2: every browser, installed / connected
            var s2 = new StackPanel();
            s2.Children.Add(new TextBlock { Text = "2. Add the extension (you do this in the browser)", FontWeight = FontWeights.SemiBold, FontSize = 14 });
            s2.Children.Add(new TextBlock { Text = "In Chrome, Edge, Brave, Opera, Opera GX, Vivaldi, Arc, Chromium or Yandex: open its extensions page (listed above), turn on Developer mode, click Load unpacked and pick this folder. Then pin Hallow Keys next to the address bar. (Opera: Developer mode is a switch at the top right of opera://extensions.)", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });
            var fr = new DockPanel();
            var cp = new Button { Content = "Copy folder path", Style = St("Btn"), Margin = new Thickness(8, 0, 0, 0) }; cp.Click += (s, e) => { Clipboard.SetText(ExtensionFolder); Toast("Copied: " + ExtensionFolder); };
            DockPanel.SetDock(cp, Dock.Right); fr.Children.Add(cp);
            fr.Children.Add(new TextBox { Style = St("Field"), Text = ExtensionFolder, IsReadOnly = true });
            s2.Children.Add(fr);
            if (!Directory.Exists(ExtensionFolder)) s2.Children.Add(new TextBlock { Text = "The extension folder is missing - reinstall Hallow Keys.", Foreground = B("#F0BE5A"), Margin = new Thickness(0, 6, 0, 0) });
            sp.Children.Add(Card(s2));
            sp.Children.Add(Card(FirefoxRow()));   // v1.5
            var s3 = new StackPanel();
            s3.Children.Add(new TextBlock { Text = "3. Use it", FontWeight = FontWeights.SemiBold, FontSize = 14 });
            s3.Children.Add(new TextBlock { Text = "Click into a username, password, card or address box: your matching items show under it (arrow keys and Enter, or a click; Esc closes). The key icon and the Hallow Keys button work too. A card's security code is filled after a second click (or always, if you turn that on in the extension). Sign-ins split over two pages remember your pick, and a 2FA code is filled on the next page by itself when the login has one. After you sign in or sign up somewhere new, the button shows a 1 - click it to save the login. On a site's 2FA setup page, the button's Scan QR code on this page adds the site's 2FA key to its login. The extension only works while Hallow Keys is running and unlocked. After updating Hallow Keys, click the reload button on the extension in the browser's extensions page.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            sp.Children.Add(Card(s3));
            var dis = new Button { Content = "Disconnect browsers", Style = St("Btn"), HorizontalAlignment = HorizontalAlignment.Left, Visibility = NativeHost.Registered ? Visibility.Visible : Visibility.Collapsed };
            dis.Click += (s, e) => { NativeHost.Unregister(); Toast("Disconnected."); ShowMain(); };
            sp.Children.Add(dis);
            return sv;
        }
        static string FirefoxFolder { get { return Path.Combine(Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), "extension-firefox"); } }
        // v1.5: Firefox - same app link (Connect browsers registers it too), its own add-on build
        UIElement FirefoxRow()
        {
            var s = new StackPanel();
            s.Children.Add(new TextBlock { Text = "Firefox", FontWeight = FontWeights.SemiBold, FontSize = 14 });
            var st = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            st.Children.Add(new TextBlock { Text = "Link to Hallow Keys: ", Foreground = Muted });
            st.Children.Add(new TextBlock { Text = NativeHost.FirefoxRegistered ? "Connected" : "Not connected yet (click Connect browsers above)", Foreground = NativeHost.FirefoxRegistered ? B("#6ED28C") : B("#F0BE5A") });
            s.Children.Add(st);
            s.Children.Add(new TextBlock { Text = "Firefox only keeps add-ons signed by Mozilla. To try it now: open about:debugging > This Firefox > Load Temporary Add-on and pick manifest.json in this folder (it stays until Firefox closes). To keep it, sign it once for free with your own Mozilla add-ons account - the steps are in README.txt. After adding it, open about:addons > Hallow Keys > Permissions and allow it on all websites.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 8) });
            var fr = new DockPanel();
            var cp = new Button { Content = "Copy folder path", Style = St("Btn"), Margin = new Thickness(8, 0, 0, 0) }; cp.Click += (x, e) => { Clipboard.SetText(FirefoxFolder); Toast("Copied: " + FirefoxFolder); };
            DockPanel.SetDock(cp, Dock.Right); fr.Children.Add(cp);
            fr.Children.Add(new TextBox { Style = St("Field"), Text = FirefoxFolder, IsReadOnly = true });
            s.Children.Add(fr);
            if (!Directory.Exists(FirefoxFolder)) s.Children.Add(new TextBlock { Text = "The Firefox folder is missing - reinstall Hallow Keys.", Foreground = B("#F0BE5A"), Margin = new Thickness(0, 6, 0, 0) });
            return s;
        }
    }
}
