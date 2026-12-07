// Hallow Keys - a personal password manager for Windows. Everything stays on this PC, in one encrypted file.
// The window: lock screen, create a vault (with a recovery sheet), and the vault itself (Views.cs, Pages.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("Hallow Keys")]
[assembly: AssemblyProduct("Hallow Keys")]
[assembly: AssemblyDescription("A personal password manager that keeps everything on your PC")]
[assembly: AssemblyVersion("2.32.0.0")]
[assembly: AssemblyFileVersion("2.32.0.0")]

namespace HallowKeys
{
    public static class Program
    {
        public const string Version = "2.32";
        public static string AccentHex = Accent.Default;
        [STAThread]
        public static int Main(string[] args)
        {
            // v2.18.1: test builds never touch the real vault - a run without its test folder (or not from the installed app's folder) stops here
            bool background = args.Contains("--native-host") || args.Any(a => a.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase)) || args.Contains(NativeHost.FirefoxId) || (args.Length >= 2 && args[0].EndsWith(".json", StringComparison.OrdinalIgnoreCase)) || CliClient.IsCli(args) || args.Contains("--cmd");
            int snapAt = Array.IndexOf(args, "--snap");
            KeysGuard.SnapMode = !background && snapAt >= 0 && snapAt + 1 < args.Length;   // only a real snapshot run (a bare --snap is a normal start)
            var refused = KeysGuard.Error;
            if (refused != null) return KeysGuard.Refuse(refused, background);
            // v1.1: started by a browser as the native messaging host (no window, nothing else)
            if (args.Contains("--native-host") || args.Any(a => a.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase)) || args.Contains(NativeHost.FirefoxId) || (args.Length >= 2 && args[0].EndsWith(".json", StringComparison.OrdinalIgnoreCase))) return NativeHost.Run(args);   // v1.5: Firefox passes the manifest path, then the add-on ID
            if (CliClient.IsCli(args)) return CliClient.Run(args, true);   // v2.6: --get / --env / --run (asks the running app)
            int ci = Array.IndexOf(args, "--cmd");
            if (ci >= 0) return Family.RunCmd(ci + 1 < args.Length ? args[ci + 1] : "");
            int si = Array.IndexOf(args, "--snap");
            if (si >= 0 && si + 1 < args.Length)
            {
                Snap.On = true; KeysSettings.Frozen = true;
                var sa = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; LoadTheme(sa);
                MainWindow.SnapAll(args[si + 1]); return 0;
            }
            bool created;
            var mutex = new Mutex(true, @"Local\HallowKeys" + (KeysSettings.TestDir != null ? "Test" + KeysSettings.TestInstance : ""), out created);   // v2.27: a second test copy (the two-PC tests) has its own
            var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\HallowKeysShow" + (KeysSettings.TestDir != null ? "Test" + KeysSettings.TestInstance : ""));
            if (!created) { showEvent.Set(); return 0; }
            Crash.Install();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; LoadTheme(app);
            app.DispatcherUnhandledException += (s, e) => { Crash.Write(e.Exception); e.Handled = true; Environment.Exit(1); };
            var w = new MainWindow(args.Contains("--tray"));
            new Thread(() => { while (showEvent.WaitOne()) w.Dispatcher.BeginInvoke(new Action(w.ShowFromTray)); }) { IsBackground = true }.Start();
            app.Run();
            GC.KeepAlive(mutex);
            return 0;
        }
        public static void LoadTheme(Application app)
        {
            string xaml;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowKeys.Theme.xaml")) using (var r = new System.IO.StreamReader(s)) xaml = r.ReadToEnd();
            var ks = Snap.On ? null : KeysSettings.Load();
            AccentHex = Accent.Current(ks != null ? ks.UseHallowAccent : KeysSettings.TestDir != null);   // v2.10: --snap with a test folder uses its theme.json accent
            Look.IsLight = Look.Resolve(ks != null ? ks.Look : Look.Follow, Accent.FilePath);   // v2.9: light / dark (snaps follow the test theme.json)
            app.Resources.MergedDictionaries.Clear();
            app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(KeysLook.Build(xaml, AccentHex, Look.IsLight)));
        }
    }

    public partial class MainWindow : Window
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
        public static SolidColorBrush B(string hex)
        {
            if (Look.IsLight) hex = string.Equals(hex, Program.AccentHex, StringComparison.OrdinalIgnoreCase) ? Look.TextAccent(hex) : Look.Pick(hex, KeysLook.Code);   // v2.9: light mode
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }

        public readonly KeysSettings S;
        public Vault vault;                 // null while locked
        readonly bool startHidden; bool exiting, toldTray, hubHosts, balloonOwn;
        WF.NotifyIcon tray; Border root;

        public MainWindow(bool hidden) : this(hidden, false) { }
        MainWindow(bool hidden, bool snap)
        {
            S = snap ? new KeysSettings() : KeysSettings.Load(); startHidden = hidden;
            Title = "Hallow Keys"; Width = 1240; Height = 740; MinWidth = 980; MinHeight = 580;
            Background = (Brush)FindResource("Bg"); Foreground = (Brush)FindResource("Text"); FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            try { Icon = AppIcon(); } catch { }
            root = new Border(); Content = root;
            Look.Track(this);   // v2.9: the title bar follows light / dark
            if (snap) return;
            Crash.Scrub = ScrubSecrets;
            Closing += (s, e) =>
            {
                if (!exiting && Dlg.IsOpen(this)) { e.Cancel = true; Dlg.CancelAll(); return; }   // v2.26.3: closing with a dialog open answers it with Cancel first
                if (!exiting && S.TrayOnClose) { e.Cancel = true; Hide(); if (!toldTray) { toldTray = true; Notify("Hallow Keys", "Still running in the tray (it locks itself after " + S.AutoLockMinutes + " idle minutes)."); } }
                else Quit();
            };
            SetupTray(); Family.Serve("Keys", Command); WriteStatus();
            ShowLock();
            // auto-lock: idle minutes (no mouse or keyboard on this PC), Windows lock, sleep
            var idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            idle.Tick += (s, e) => { if (vault != null && S.AutoLockMinutes > 0 && Math.Min(IdleSeconds(), (DateTime.UtcNow - unlockedAt).TotalSeconds) >= S.AutoLockMinutes * 60) Lock("Locked after " + S.AutoLockMinutes + " idle minutes."); };   // v2.14: idle counts from the unlock at the earliest (an unlock by Windows Hello or a test made no keyboard input)
            idle.Start();
            SystemEvents.SessionSwitch += (s, e) => { if (e.Reason == SessionSwitchReason.SessionLock) Dispatcher.BeginInvoke(new Action(() => Lock("Locked because Windows was locked."))); };
            SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Suspend) Dispatcher.BeginInvoke(new Action(() => Lock("Locked because the PC went to sleep."))); };
            var host = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; host.Tick += (s, e) => CheckHost(); host.Start(); CheckHost();
            accentWatch = Accent.Watch(() => Dispatcher.BeginInvoke(new Action(ApplyAccent)));
            // v2.9: watch for theme.json's folder if it isn't there yet, and follow Windows' light / dark setting ("system")
            var aw = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) }; aw.Tick += (s, e) => { if (accentWatch == null) { accentWatch = Accent.Watch(() => Dispatcher.BeginInvoke(new Action(ApplyAccent))); if (accentWatch != null) ApplyAccent(); } }; aw.Start();
            Look.WatchSystem(Dispatcher, ApplyAccent);
            Loaded += (s, e) => ShowCrashNotice();
            if (startHidden) Dispatcher.BeginInvoke(new Action(ShowCrashNotice), DispatcherPriority.ApplicationIdle);
            if (KeysSettings.TestDir == null || Environment.GetEnvironmentVariable("HALLOW_KEYS_API") != null)
            {
                var upd = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
                upd.Tick += (s, e) => { upd.Interval = TimeSpan.FromHours(6); DateTime last; if (!DateTime.TryParse(S.LastUpdateCheck, out last) || (DateTime.Now - last).TotalHours >= 24 || KeysSettings.TestDir != null) CheckForUpdate(false); };
                upd.Start();
            }
            StartNative();
            StartHotkey();
            StartDesktopFill();
            ExtraInit();
            if (!startHidden) Show();
        }
        partial void ExtraInit();
        static uint IdleSeconds() { var i = new LASTINPUTINFO { cbSize = 8 }; return GetLastInputInfo(ref i) ? (uint)((uint)Environment.TickCount - i.dwTime) / 1000 : 0; }
        public static ImageSource AppIcon()
        {
            var ico = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            return Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        }
        Brush Muted { get { return (Brush)FindResource("Muted"); } }
        Style St(string k) { return (Style)FindResource(k); }

        // ---- lock screen / create vault
        TextBlock lockStatus;
        void ShowLock() { ShowLock(null); }
        void ShowLock(string message)
        {
            var exists = snapVaultExists ?? System.IO.File.Exists(KeysSettings.VaultPath);
            var card = new Border { Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(12), Padding = new Thickness(30, 26, 30, 26), Width = 440, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel(); card.Child = sp;
            sp.Children.Add(TitleRow(26));
            lockStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Foreground = B("#F0BE5A") };
            if (exists)
            {
                sp.Children.Add(new TextBlock { Text = "Master password", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 6) });
                var pb = new PasswordBox { Style = St("Pwd") }; sp.Children.Add(pb);
                TextBox skTb = null; lockSkOptional = false;
                if (LockNeedsSecretKey())   // v2.0: this PC doesn't have the vault's Secret Key (yet)
                {
                    sp.Children.Add(new TextBlock { Text = "Secret Key", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) });
                    var skb = SecretKeyBox(); skTb = skb.Item1; sp.Children.Add(skb.Item1); sp.Children.Add(skb.Item2);
                }
                else if (LockKeyChanged())   // v2.27: changed on another PC - the sync folder's copy wants the new one (this PC's copy still opens as it is)
                {
                    lockSkOptional = true;
                    sp.Children.Insert(1, new TextBlock { Text = SecretKeyChange.Words, FontWeight = FontWeights.SemiBold, Foreground = B("#F0BE5A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 0), Tag = "lock-key-changed" });
                    sp.Children.Add(new TextBlock { Text = "New Secret Key", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) });
                    var skb = SecretKeyBox(); skTb = skb.Item1; sp.Children.Add(skb.Item1); sp.Children.Add(skb.Item2);
                    sp.Children.Add(ScanKeyRow(skb.Item1, skb.Item2));
                    sp.Children.Add(new TextBlock { Text = "It's on the new Emergency Kit. Leave it empty to open this PC's copy as it is - sync then waits for it.", Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
                }
                var btns = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
                var unlock = new Button { Content = "Unlock", Style = St("Accent"), IsDefault = true, MinWidth = 110, Margin = new Thickness(0, 0, 8, 0) };
                unlock.Click += (s, e) => UnlockWith(pb, skTb);
                btns.Children.Add(unlock);
                if (S.UseHello && Hello.Enabled && !S.HelloTwoStep) { var hb = new Button { Content = "Windows Hello", Style = St("Btn"), Margin = new Thickness(0, 0, 8, 0) }; hb.Click += (s, e) => UnlockHello(); btns.Children.Add(hb); }
                sp.Children.Add(btns);
                var rec = new TextBlock { Margin = new Thickness(0, 14, 0, 0), Text = "Forgot it? Use your recovery code" }; QuietLink(rec);
                rec.MouseLeftButtonUp += (s, e) => UnlockRecovery();
                sp.Children.Add(rec);
                var over = new TextBlock { Margin = new Thickness(0, 8, 0, 0), Text = "Lost both? Start over" }; QuietLink(over);   // v2.11
                over.MouseLeftButtonUp += (s, e) => StartOverDialog();
                sp.Children.Add(over);
                var rb = new TextBlock { Margin = new Thickness(0, 8, 0, 0), Text = "Vault damaged or gone? Restore from a backup" }; QuietLink(rb);   // v2.26
                rb.MouseLeftButtonUp += (s, e) => ShowRestoreStart();
                sp.Children.Add(rb);
                Loaded += (s, e) => pb.Focus(); Dispatcher.BeginInvoke(new Action(() => pb.Focus()), DispatcherPriority.Input);
            }
            else
            {
                sp.Children.Add(new TextBlock { Text = "Create your vault", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 4) });
                sp.Children.Add(new TextBlock { Text = "Pick a master password you'll remember - a few random words work well. It's never stored, and nobody can reset it for you. You'll also get an Emergency Kit to print: your Secret Key (for adding another PC) and a recovery code.", Foreground = Muted, TextWrapping = TextWrapping.Wrap });
                sp.Children.Add(new TextBlock { Text = "Master password", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 6) });
                var p1 = new PasswordBox { Style = St("Pwd") }; sp.Children.Add(p1);
                var create = new Button { Content = "Create vault", Style = St("Accent"), IsDefault = true, Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = false };
                sp.Children.Add(MasterChecklist(p1, ok => create.IsEnabled = ok));   // v2.19: 12+ characters, a letter, a number, a symbol - Create stays off until then
                sp.Children.Add(new TextBlock { Text = "Type it again", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) });
                var p2 = new PasswordBox { Style = St("Pwd") }; sp.Children.Add(p2);
                create.Click += (s, e) => CreateVault(p1, p2);
                sp.Children.Add(create);
                var join = new TextBlock { Margin = new Thickness(0, 14, 0, 0), Text = "Already use Hallow Keys on another PC? Open a synced vault" }; QuietLink(join);   // v2.0
                join.MouseLeftButtonUp += (s, e) => ShowAddDevice();
                sp.Children.Add(join);
                var rb = new TextBlock { Margin = new Thickness(0, 8, 0, 0), Text = "Lost your PC or OneDrive? Restore from a backup (USB drive, NAS)" }; QuietLink(rb);   // v2.26
                rb.MouseLeftButtonUp += (s, e) => ShowRestoreStart();
                sp.Children.Add(rb);
            }
            sp.Children.Add(lockStatus);
            if (message != null) { lockStatus.Text = message; lockStatus.Foreground = Muted; }
            root.Child = new Grid { Children = { card } };
        }
        // v2.17: a quiet text link on the lock screen - muted, underlined under the mouse
        void QuietLink(TextBlock t)
        {
            t.Foreground = Muted; t.Cursor = Cursors.Hand;
            t.MouseEnter += (s, e) => { t.TextDecorations = TextDecorations.Underline; t.Foreground = (Brush)FindResource("Text"); };
            t.MouseLeave += (s, e) => { t.TextDecorations = null; t.Foreground = Muted; };
        }
        public StackPanel TitleRow(double size)
        {
            var t = new StackPanel { Orientation = Orientation.Horizontal };
            try { t.Children.Add(new Image { Source = AppIcon(), Width = size + 6, Height = size + 6, Margin = new Thickness(0, 0, 10, 0) }); } catch { }
            t.Children.Add(new TextBlock { Text = "HALLOW", FontSize = size * 0.85, FontWeight = FontWeights.Bold, Foreground = B(Program.AccentHex), VerticalAlignment = VerticalAlignment.Center });
            t.Children.Add(new TextBlock { Text = " KEYS", FontSize = size * 0.85, FontWeight = FontWeights.Light, VerticalAlignment = VerticalAlignment.Center });
            return t;
        }
        // the password's UTF-8 bytes from a PasswordBox (wiped by the caller)
        static byte[] Bytes(PasswordBox pb)
        {
            var ss = pb.SecurePassword; IntPtr p = IntPtr.Zero;
            try
            {
                p = Marshal.SecureStringToGlobalAllocUnicode(ss); var chars = new char[ss.Length]; Marshal.Copy(p, chars, 0, chars.Length);
                var b = System.Text.Encoding.UTF8.GetBytes(chars); Array.Clear(chars, 0, chars.Length); return b;
            }
            finally { if (p != IntPtr.Zero) Marshal.ZeroFreeGlobalAllocUnicode(p); ss.Dispose(); }
        }
        void Busy(string text) { lockStatus.Text = text; lockStatus.Foreground = Muted; }
        void UnlockWith(PasswordBox pb, TextBox skTb)
        {
            if (pb.SecurePassword.Length == 0) return;
            byte[] sk = null;
            if (skTb != null && !(lockSkOptional && skTb.Text.Trim().Length == 0))   // v2.27: optional when it changed on another PC
            {
                string err; sk = SecretKey.Parse(skTb.Text, out err);
                if (sk == null) { lockStatus.Text = err; lockStatus.Foreground = B("#F0BE5A"); return; }
            }
            var pw = Bytes(pb); pb.Clear(); Busy("Unlocking...");
            pendingWeak = !MasterRule.Passes(pw);   // v2.19: only whether it passes the rule (never the password or its length)
            RunKdf(() => { try { var v = OpenForUnlock(pw, sk); if (sk != null) SecretKey.Store(v.VaultId, sk); return v; } finally { Gcm.Wipe(sk); } }, pw, null, OpenedWithPassword);   // v2.16: two-step unlock
        }
        void UnlockHello()
        {
            if (S.HelloTwoStep) { lockStatus.Text = "Two-step unlock is on: type your master password first."; lockStatus.Foreground = B("#F0BE5A"); return; }   // v2.16
            Busy("Waiting for Windows Hello...");
            new Thread(() =>
            {
                string err; var key = Hello.Unlock(out err); Vault v = null;
                if (key != null) try { v = Vault.OpenWithDataKey(KeysSettings.VaultPath, key); } catch (Exception e) { err = e.Message; } finally { Gcm.Wipe(key); }
                Dispatcher.BeginInvoke(new Action(() => { if (v != null) Unlocked(v); else { lockStatus.Text = err; lockStatus.Foreground = B("#F0BE5A"); } }));
            }) { IsBackground = true }.Start();
        }
        void UnlockRecovery()
        {
            var code = Ask.Text(this, "Use your recovery code", "Type the recovery code from your recovery sheet (dashes don't matter). You'll pick a new master password next.", "Recovery code");
            if (string.IsNullOrWhiteSpace(code)) return;
            Busy("Checking the recovery code...");
            new Thread(() =>
            {
                Vault v = null; string err = null;
                try { v = Vault.OpenWithRecovery(KeysSettings.VaultPath, code); } catch (Exception e) { err = e.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (v == null) { lockStatus.Text = err; lockStatus.Foreground = B("#F0BE5A"); return; }
                    vault = v; Unlocked(v);
                    ChangeMasterPassword(true);
                }));
            }) { IsBackground = true }.Start();
        }
        void CreateVault(PasswordBox p1, PasswordBox p2)
        {
            if (!MasterRule.Passes(p1.Password)) { lockStatus.Text = MasterRule.Rule; lockStatus.Foreground = B("#F0BE5A"); return; }   // v2.19
            if (p1.Password != p2.Password) { lockStatus.Text = "The two passwords aren't the same."; lockStatus.Foreground = B("#F0BE5A"); return; }
            var pw = Bytes(p1); p1.Clear(); p2.Clear(); Busy("Creating your vault...");
            string code = null, skText = null;
            RunKdf(() => { byte[] sk; var v = Vault.Create(KeysSettings.VaultPath, pw, out code, out sk); try { SecretKey.Store(v.VaultId, sk); skText = SecretKey.Format(sk); } finally { Gcm.Wipe(sk); } v.Save(); return v; }, pw, () => { ShowEmergencyKit(code, skText, "new"); code = null; skText = null; });
        }
        // the key derivation takes a moment (600,000 rounds): off the window's thread
        void RunKdf(Func<Vault> work, byte[] wipe, Action after = null, Action<Vault> opened = null)
        {
            IsEnabled = false;
            new Thread(() =>
            {
                Vault v = null; string err = null;
                try { v = work(); } catch (VaultException e) { err = e.Message; } catch (Exception e) { err = "Couldn't open the vault: " + e.Message; }
                finally { Gcm.Wipe(wipe); }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    IsEnabled = true;
                    if (v == null) { lockStatus.Text = err; lockStatus.Foreground = B("#F0BE5A"); return; }
                    if (opened != null) { opened(v); return; }   // v2.16: the master password opened it - two-step unlock may ask more
                    Unlocked(v); if (after != null) after();
                }));
            }) { IsBackground = true }.Start();
        }
        bool pendingWeak;
        void Unlocked(Vault v)
        {
            masterWeak = pendingWeak; pendingWeak = false; GenHistory.KeepNow = GenHistory.Keep(S);   // v2.19
            vault = v; unlockedAt = DateTime.UtcNow; WriteStatus(); ShowMain(); OnUnlocked(); AfterUnlock13(); AfterUnlock16(); AfterUnlock17(); AfterUnlock20(); AfterUnlock21(); AfterUnlock224(); AfterUnlock226(); AfterUnlock230();
        }
        DateTime unlockedAt = DateTime.UtcNow;   // v2.14: when the vault was last unlocked (the idle auto-lock counts from here at the earliest)
        partial void OnUnlocked();
        partial void OnLocking();
        public void Lock(string why)
        {
            if (vault == null) return;
            Dlg.CancelAll();   // v2.26.3: an open question (delete, export...) is answered Cancel - nothing goes ahead after a lock
            CountHealth(true);   // v2.8: the counts a locked Keys keeps reporting
            OnLocking(); StopSync(); Lock21(); Lock26();
            SafeClip.ClearIfOurs();
            masterWeak = false; genHistoryView = false;   // v2.19
            vault.Dispose(); vault = null; selected = null; editing = null; showHistory = false; lastSearch = "";
            ShowLock(why); WriteStatus();
            GC.Collect();
        }

        // ---- tray, the Hallow icon, the family pipe
        void SetupTray()
        {
            tray = new WF.NotifyIcon { Text = "Hallow Keys", Visible = KeysSettings.TestDir == null };   // v2.28: a test copy (a test folder) never shows a tray icon
            try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch { tray.Icon = System.Drawing.SystemIcons.Application; }
            var menu = new WF.ContextMenuStrip();
            var open = new WF.ToolStripMenuItem("Open Hallow Keys"); open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold); open.Click += (s, e) => ShowFromTray(); menu.Items.Add(open);
            var lk = new WF.ToolStripMenuItem("Lock now"); lk.Click += (s, e) => Lock("Locked."); menu.Items.Add(lk);
            var gen = new WF.ToolStripMenuItem("Generate password (copies it)"); gen.Click += (s, e) => MenuInvoke("generate"); menu.Items.Add(gen);
            menu.Opening += (s, e) => lk.Enabled = vault != null;
            menu.Items.Add(new WF.ToolStripSeparator());
            var quit = new WF.ToolStripMenuItem("Quit"); quit.Click += (s, e) => Quit(); menu.Items.Add(quit);
            tray.ContextMenuStrip = menu;
            tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) ShowFromTray(); };
        }
        public void ShowFromTray() { Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); }
        void Quit() { exiting = true; Lock("Locked."); if (tray != null) { tray.Visible = false; tray.Dispose(); } StopHotkey(); StopDesktopFill(); StopSync(); OnQuit(); Quit26(); Application.Current.Shutdown(); }
        partial void OnQuit();

        // pipe commands: never any item data
        string Command(string line)
        {
            int sp = line.IndexOf(' '); var cmd = sp < 0 ? line : line.Substring(0, sp); var arg = sp < 0 ? "" : line.Substring(sp + 1).Trim();
            switch (cmd)
            {
                case "ping": return "ok " + Family.Json(new Dictionary<string, object> { { "app", "Keys" }, { "version", Program.Version } });
                case "status": return "ok " + OnUi(() => StatusJson());
                case "open": return OnUi(() => { if (arg == "backup") return OpenBackupCmd(); ShowFromTray(); return "ok"; });   // v2.26: "open backup" = Don't lose access (Hub's family checkup)
                case "menu": return OnUi(() => "ok " + Family.Json(new Dictionary<string, object> { { "app", "Keys" }, { "items", new List<object> {
                    new Dictionary<string, object> { { "id", "lock" }, { "label", "Lock now" }, { "enabled", vault != null } },
                    new Dictionary<string, object> { { "id", "generate" }, { "label", "Generate password" } } } } }));
                case "invoke": return OnUi(() => MenuInvoke(arg));
                case "phone-change": return OnUi(() => PhoneChangeCmd(arg));
                case "authtest-startover": return KeysSettings.TestDir == null ? "error unknown command" : OnUi(() => StartOverNow(arg));   // v2.11: developer tests only (test folder)
                case "safetytest-state": case "safetytest-check4": case "safetytest-checkall": case "safetytest-kit": case "safetytest-kitrec": case "safetytest-newcode": case "safetytest-folder": case "safetytest-backup": case "safetytest-verify": case "safetytest-remind": case "safetytest-snooze": case "safetytest-day": case "safetytest-import": case "safetytest-trash":
                    return KeysSettings.TestDir == null ? "error unknown command" : OnUi(() => SafetyTestCmd(cmd, arg));   // v2.14: developer tests only (test folder)
                case "offsitetest-state": case "offsitetest-drive": case "offsitetest-target": case "offsitetest-usb": case "offsitetest-run": case "offsitetest-age": case "offsitetest-move": case "offsitetest-restore": case "offsitetest-kitpdf": case "offsitetest-kitprint": case "offsitetest-on": case "offsitetest-keep": case "offsitetest-error":
                    return KeysSettings.TestDir == null ? "error unknown command" : OnUi(() => OffsiteTestCmd(cmd, arg));   // v2.26: developer tests only (test folder)
                case "sktest-state": case "sktest-rotate": case "sktest-dialog": case "sktest-type": case "sktest-ask": case "sktest-copies": case "sktest-deleteold": case "sktest-settings": case "sktest-changepw": case "sktest-unlock": case "sktest-lock":
                    return KeysSettings.TestDir == null ? "error unknown command" : OnUi(() => SecretKeyTestCmd(cmd, arg));   // v2.27: developer tests only (test folder)
                case "phonetest-outboxes": case "phonetest-newoutbox": case "phonetest-setup": case "phonetest-settings":
                    return KeysSettings.TestDir == null ? "error unknown command" : OnUi(() => PhoneTestCmd(cmd, arg));   // v2.26.4: developer tests only (test folder)
                case "orgtest-state": case "orgtest-apply": case "orgtest-undo": case "orgtest-sort": case "orgtest-addsite": case "orgtest-nosite": case "orgtest-newitem": case "orgtest-bulk":
                case "orgtest-plan": case "orgtest-rename": case "orgtest-assign": case "orgtest-untick": case "orgtest-applyui": case "orgtest-where": case "orgtest-styles": case "orgtest-style": case "orgtest-newfolder": case "orgtest-lookdialog": case "orgtest-newfolderdialog": case "orgtest-sidebar":   // v2.28
                    return KeysSettings.TestDir == null ? "error unknown command" : OnUi(() => OrgTestCmd(cmd, arg));   // v2.15: developer tests only (test folder)
                case "afttest-state": case "afttest-set": case "afttest-instant": case "afttest-copy": case "afttest-code": case "afttest-lock": case "afttest-unlock": case "afttest-openfill":
                    return KeysSettings.TestDir == null ? "error unknown command" : OnUi(() => AftTestCmd(cmd, arg));   // v2.16: developer tests only (test folder)
                case "authtest-send": case "authtest-state": case "authtest-mirror-on": case "authtest-mirror": return OnUi(() => AuthTestCmd(cmd, arg));   // v2.11: developer tests only (test folder)   // v2.7: a sealed change from the phone, passed on by Hallow Remote
                case "quit": new Thread(() => { Thread.Sleep(300); Dispatcher.BeginInvoke(new Action(Quit)); }) { IsBackground = true }.Start(); return "ok";
            }
            return "error unknown command";
        }
        string OnUi(Func<string> f)
        {
            string r = "error no answer in time";
            var op = Dispatcher.BeginInvoke(new Action(() => { try { r = f(); } catch (Exception e) { r = "error " + e.GetType().Name; } }));
            return op.Wait(TimeSpan.FromSeconds(5)) == DispatcherOperationStatus.Completed ? r : "error no answer in time";
        }
        string MenuInvoke(string id)
        {
            switch (id)
            {
                case "lock": Lock("Locked."); return "ok";
                case "open": ShowFromTray(); return "ok";
                case "generate":
                    var p = S.GenWords ? Generator.Passphrase(S.GenWordCount, "-", true, true) : Generator.Password(S.GenLength, S.GenLower, S.GenUpper, S.GenDigits, S.GenSymbols, S.GenAvoid);
                    SafeClip.Copy(p); GenRecord(p, GenHistory.OnlyCopied); Notify("Hallow Keys", "A new password is on the clipboard for " + SafeClip.ClearText + "."); return "ok";
            }
            return "error unknown item";
        }
        string StatusJson()
        {
            var t = Crash.LastTime();
            return Family.Json(new Dictionary<string, object> { { "app", "Keys" }, { "version", Program.Version }, { "updated", Family.Time(DateTime.Now) }, { "running", true },
                { "locked", vault == null }, { "items", vault == null ? (object)null : Shown().Items.Count }, { "hallowIcon", hubHosts }, { "lastCrash", t == null ? null : Family.Time(t.Value) },
                { "sync", SyncStatus() }, { "health", HealthStatus() }, { "safety", SafetyStatus() }, { "offsite", OffsiteStatus() }, { "wallet", WalletStatus() } });   // v2.29: wallet = counts and a fixed line ("1 card expires soon") only   // v2.26: offsite = the off-PC backup (numbers, times and fixed words only)   // v2.0: sync state only - never a path, key or item; v2.8: health = counts only
        }
        public void WriteStatus() { if (!Snap.On) Family.WriteStatus(StatusJson()); }

        void CheckHost()
        {
            if (tray == null) return;
            if (!S.UseHallowIcon) { SetHosted(false); return; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool on = false;
                try
                {
                    var r = Family.Send("Hub", "tray-host", 1500);
                    if (r != null && r.StartsWith("ok {")) { var d = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(r.Substring(3)); object o; on = d.TryGetValue("on", out o) && o is bool && (bool)o; }
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(() => SetHosted(on && S.UseHallowIcon)));
            });
        }
        void SetHosted(bool on) { var was = hubHosts; hubHosts = on; if (tray != null && !balloonOwn) tray.Visible = !on && KeysSettings.TestDir == null; if (was != on) WriteStatus(); }
        public void Notify(string title, string text)
        {
            if (tray == null) return;
            if (TestNoShow) { TestLog("notify: " + title); return; }   // developer tests: nothing on the screen
            if (!hubHosts) { tray.ShowBalloonTip(4000, title, text, WF.ToolTipIcon.None); return; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var r = Family.Send("Hub", "notify Keys\t" + title + "\t" + text, 2000);
                if (Family.Error(r, "no answer") == null) return;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (KeysSettings.TestDir != null) return; balloonOwn = true; tray.Visible = true; tray.ShowBalloonTip(4000, title, text, WF.ToolTipIcon.None);
                    var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) }; t.Tick += (s, e) => { t.Stop(); balloonOwn = false; SetHosted(hubHosts); }; t.Start();
                }));
            });
        }

        // ---- accent, crash notice, updates
        System.IO.FileSystemWatcher accentWatch;
        void ApplyAccent()
        {
            var a = Accent.Current(S.UseHallowAccent); if (a == Program.AccentHex && Look.Resolve(S.Look, Accent.FilePath) == Look.IsLight) return;   // v2.9: or the mode changed
            Program.LoadTheme(Application.Current);
            Background = (Brush)FindResource("Bg"); Foreground = (Brush)FindResource("Text"); Look.TitleBars();
            if (vault == null) ShowLock(); else ShowMain();
        }
        bool crashShown;
        void ShowCrashNotice()
        {
            if (crashShown) return; crashShown = true;
            var f = Crash.Last(); if (f == null) return;
            var name = System.IO.Path.GetFileName(f); if (name == S.LastCrashShown) return;
            S.LastCrashShown = name; S.Save();
            if (AskCrashReport())
                try { System.Diagnostics.Process.Start("notepad.exe", "\"" + f + "\""); } catch { }
        }
        // v2.26.3: Keys' own dialog - over the window, or its own small window when Keys started in the tray
        bool AskCrashReport() { return Dlg.Confirm(this, "Hallow Keys closed unexpectedly last time", "A short report was saved on this PC (no passwords or items are in it) - nothing was sent anywhere.\n\nOpen the report?", "Open the report", "Not now", tone: "warning"); }
        GhRelease pending;
        public void CheckForUpdate(bool manual)
        {
            new Thread(() =>
            {
                var r = Updater.Latest();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    S.LastUpdateCheck = DateTime.Now.ToString("o"); S.Save();
                    if (r == null) { if (manual) Toast("Couldn't reach the update server - try again later."); return; }
                    if (!Updater.IsNewer(r)) { if (manual) Toast("You have the newest version (v" + Program.Version + ")."); return; }
                    pending = r; if (vault != null) ShowMain();
                    if (!IsVisible) Notify("Hallow Keys", "Version " + Updater.Show(r.Version) + " is out - open Hallow Keys to update.");
                }));
            }) { IsBackground = true }.Start();
        }
        void InstallUpdate()
        {
            if (pending == null) return;
            if (!Dlg.Confirm(this, "Install Hallow Keys v" + Updater.Show(pending.Version) + " now?", "It downloads from Hallow's release page, checks the file against its published checksum, and reopens by itself. Your vault isn't touched.", "Install now", "Not now")) return;
            var r = pending;
            new Thread(() => { var err = Updater.Install(r); Dispatcher.BeginInvoke(new Action(() => { if (err != null) Toast(err); else Toast("Installing the update - Hallow Keys reopens in a few seconds."); })); }) { IsBackground = true }.Start();
        }

        // anything from the open vault that might appear in an error message is blanked out of crash reports
        string ScrubSecrets(string text)
        {
            var v = vault; if (v == null) return text;
            foreach (var it in v.Data.Items.Concat(v.Data.Trash).ToList())
                foreach (var s in new[] { it.Password, it.Username, it.Totp, it.CardNumber, it.Cvc, it.Pin, it.Notes, it.Title, it.Email, it.Phone, it.Address }.Concat(it.Urls).Concat(it.OldPasswords).Concat(it.Tags).Concat(ItemTypes.AllValues(it)))
                    if (!string.IsNullOrEmpty(s) && s.Length >= 3) text = text.Replace(s, "<hidden>");
            return text;
        }
    }
}
