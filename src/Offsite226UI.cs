// Hallow Keys 2.26 - the window's side of "What if I lose OneDrive?" (Offsite226.cs has the rest):
//  - the off-PC backup: Settings > Off-PC backup and Don't lose access step 3 - a USB drive (picked from the plugged-in ones, known by its
//    serial number), a NAS / network folder or any folder; automatic when it's plugged in / reachable (a hidden window hears Windows' "a drive
//    arrived" message; a quiet timer looks every 10 minutes), never while a game or a full-screen program runs; Back up now; keep N
//  - Move sync to another folder (Settings > Sync, and Don't lose access > If you lose OneDrive): copy, check, switch - and the phone steps
//  - Restore from a backup on the first screen / the lock screen: a backup becomes this PC's vault (a new PC, or after losing everything)
//  - the Emergency Kit: Print and Save as PDF side by side, and "not in OneDrive"
//  - the family pipe's "open backup" opens Don't lose access (Hallow Hub's checkup uses it)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace HallowKeys
{
    // Windows tells every top-level window when a drive arrives or goes (WM_DEVICECHANGE); this hidden one listens (no hook, nothing installed)
    class DeviceWatch226 : WF.NativeWindow
    {
        readonly Action arrived, removed;
        public DeviceWatch226(Action arrived, Action removed) { this.arrived = arrived; this.removed = removed; CreateHandle(new WF.CreateParams { Caption = "Hallow Keys drive watch" }); }
        protected override void WndProc(ref WF.Message m)
        {
            try
            {
                if (m.Msg == 0x0219 && m.LParam != IntPtr.Zero)   // WM_DEVICECHANGE
                {
                    int ev = m.WParam.ToInt32();
                    if ((ev == 0x8000 || ev == 0x8004) && Marshal.ReadInt32(m.LParam, 4) == 2) { if (ev == 0x8000) arrived(); else removed(); }   // DBT_DEVICEARRIVAL / REMOVECOMPLETE of a volume
                }
            }
            catch { }
            base.WndProc(ref m);
        }
    }

    public partial class MainWindow
    {
        bool? offsiteReachable; bool offsiteBusy, offsiteArrivalHeld; DispatcherTimer offsiteTimer; DeviceWatch226 deviceWatch; string pendingView;
        static readonly List<Offsite.Drive> testDrives = new List<Offsite.Drive>();   // developer tests only: stand-in USB drives (temp folders)

        void Init226()   // from ExtraInit (TestHooks.cs)
        {
            if (Snap.On) return;
            if (KeysSettings.TestDir != null)
            {
                Offsite.TestDrives = () => { lock (testDrives) return testDrives.ToList(); };   // tests never look at the real drives
                if (TestNoShow) KitOutput.PrintSink = (v, t) => { v.Measure(new Size(700, double.PositiveInfinity)); TestLog("print: " + t + " (" + (int)v.DesiredSize.Width + "x" + (int)v.DesiredSize.Height + ")"); return true; };   // nothing reaches a printer
            }
            offsiteTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(KeysSettings.TestDir != null ? 1 : 10) };
            offsiteTimer.Tick += (s, e) => OffsiteSoon(offsiteArrivalHeld ? "arrival" : "auto", null);
            offsiteTimer.Start();
            var first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(KeysSettings.TestDir != null ? 4 : 60) };
            first.Tick += (s, e) => { first.Stop(); OffsiteSoon("auto", null); };
            first.Start();
            if (KeysSettings.TestDir == null)
                try { deviceWatch = new DeviceWatch226(() => Dispatcher.BeginInvoke(new Action(DriveArrived)), () => Dispatcher.BeginInvoke(new Action(() => OffsiteSoon("look", null)))); } catch { deviceWatch = null; }
        }
        void DriveArrived()
        {
            if (string.IsNullOrEmpty(S.OffsiteKind)) { if (vault != null && view == "safety") ShowMain(); return; }   // the list of drives on the page
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(KeysSettings.TestDir != null ? 0.2 : 3) };   // give Windows a moment to mount it
            t.Tick += (s, e) => { t.Stop(); OffsiteSoon("arrival", null); };
            t.Start();
        }
        void AfterUnlock226()
        {
            if (pendingView != null) { view = pendingView; pendingView = null; selected = null; editing = null; ShowMain(); }
        }
        // automatic backups wait while a game or a full-screen program runs (like the safety reminder); Back up now never waits
        string OffsiteHold()
        {
            var appData = KeysSettings.TestDir ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            try { if (DesktopFill.ReadGameState(appData, DateTime.Now).Running) return "game"; } catch { }
            try { if (fgApi != null) { var fg = fgApi.Get(); if (fg != null && fg.Ok && fg.Fullscreen) return "full screen"; } } catch { }
            return null;
        }
        // in the background: "auto", "arrival", "force" (Back up now) - or "look" (only whether the target can be reached)
        void OffsiteSoon(string mode, Action<Offsite.Result> done)
        {
            if (Snap.On || offsiteBusy || string.IsNullOrEmpty(S.OffsiteKind) || (!S.OffsiteOn && mode != "force")) { if (done != null) done(null); return; }
            if (mode == "auto" || mode == "arrival")
            {
                var hold = OffsiteHold();
                if (hold != null) { if (mode == "arrival") offsiteArrivalHeld = true; TestLog("offsite held: " + hold); if (done != null) done(null); return; }
            }
            offsiteBusy = true; var key = mode == "look" || vault == null ? null : vault.DataKeyCopy();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Offsite.Result r = null; bool reach = false;
                try { lock (S) { if (mode == "look") reach = Offsite.Resolve(S).Reachable; else r = Offsite.Run(S, key, DateTime.Now, mode); } }
                catch { }
                finally { Gcm.Wipe(key); }
                Dispatcher.BeginInvoke(new Action(() => { offsiteBusy = false; if (mode == "arrival" && r != null) offsiteArrivalHeld = false; OffsiteAfter(r, mode == "look" ? (bool?)reach : null); if (done != null) done(r); }));
            });
        }
        void OffsiteAfter(Offsite.Result r, bool? looked)
        {
            var was = offsiteReachable;
            if (looked != null) offsiteReachable = looked;
            else if (r != null && (r.Wrote || r.Confirmed || r.Waiting || r.Error != null || r.Skipped == "up to date" || r.Skipped == "one every 6 hours")) offsiteReachable = !r.Waiting;
            if (r != null && (r.Wrote || r.Confirmed || r.Error != null))
            {
                TestLog(r.Wrote ? "offsite: wrote " + r.File + " (" + r.Verified + ")" : r.Confirmed ? "offsite: confirmed " + r.File : "offsite failed: " + r.Error);
                SafetyChanged();   // saves the settings and status.json
            }
            else if (was != offsiteReachable) WriteStatus();
        }
        Offsite.Result OffsiteRunNow(string mode)   // the developer tests: the same, but at once
        {
            var key = vault == null ? null : vault.DataKeyCopy(); Offsite.Result r;
            try { lock (S) r = Offsite.Run(S, key, DateTime.Now, mode); } finally { Gcm.Wipe(key); }
            OffsiteAfter(r, null); return r;
        }
        Dictionary<string, object> OffsiteStatus() { return Snap.On ? null : Offsite.Status(S, offsiteReachable, DateTime.Now); }
        string OpenBackupCmd()
        {
            if (TestNoShow) TestLog("open: backup"); else ShowFromTray();
            if (vault != null) { view = "safety"; selected = null; editing = null; ShowMain(); } else pendingView = "safety";   // locked: there after the unlock
            return "ok";
        }

        // ---- choosing the target
        string SetOffsiteTarget(string kind, string path)
        {
            string f;
            try { f = Path.GetFullPath(path); } catch { Toast("That isn't a folder path.", true); return "error not a path"; }
            if (SyncMove.Inside(f, KeysSettings.Dir)) { Toast("Pick a folder outside Hallow Keys' own folder.", true); return "error inside the data folder"; }
            if (!string.IsNullOrEmpty(S.SyncFolder) && SyncMove.Inside(f, S.SyncFolder)) { Toast("That's your sync folder - an off-PC backup mustn't depend on it. Pick a USB drive or your NAS.", true); return "error the sync folder"; }
            var cloud = KitOutput.Risky(f, null);
            if (cloud == "OneDrive") { Toast("That's inside OneDrive - if you lose OneDrive you'd lose this too. Pick a USB drive or your NAS.", true); return "error OneDrive"; }
            Offsite.Drive usb; var found = Offsite.KindOf(f, out usb); var k = kind ?? found;
            if (k == "usb")
            {
                if (usb == null) { Toast("That isn't on a USB drive that's plugged in.", true); return "error no such drive"; }
                var rel = f.Length > usb.Root.TrimEnd('\\').Length ? f.Substring(usb.Root.TrimEnd('\\').Length).Trim('\\') : "";
                try { Directory.CreateDirectory(Path.Combine(usb.Root, rel.Length > 0 ? rel : Offsite.Sub)); } catch (Exception e) { Toast("Can't write to that drive: " + e.Message, true); return "error " + e.Message; }
                if (S.OffsiteKind != "usb" || S.OffsiteVolume != usb.Serial) S.OffsiteSince = DateTime.Now.ToString("o");
                S.OffsiteVolume = usb.Serial; S.OffsiteLabel = Offsite.Show(usb); S.OffsiteSub = rel == Offsite.Sub ? "" : rel; S.OffsiteFolder = "";
            }
            else
            {
                if (!Directory.Exists(f))
                {
                    if (k == "nas") { Toast("Can't reach " + f + " - is the NAS on?", true); return "error can't reach it"; }
                    try { Directory.CreateDirectory(f); } catch (Exception e) { Toast("Can't use that folder: " + e.Message, true); return "error " + e.Message; }
                }
                if (S.OffsiteKind != k || !string.Equals(S.OffsiteFolder, f, StringComparison.OrdinalIgnoreCase)) S.OffsiteSince = DateTime.Now.ToString("o");
                S.OffsiteFolder = f; S.OffsiteVolume = ""; S.OffsiteLabel = ""; S.OffsiteSub = "";
                if (k == "folder" && string.Equals(Path.GetPathRoot(f), Path.GetPathRoot(Path.GetFullPath(KeysSettings.Dir)), StringComparison.OrdinalIgnoreCase))
                    Toast("Note: that folder is on the same drive as your vault - it won't survive a dead drive or a stolen PC. A USB drive or your NAS is better.", true);
            }
            S.OffsiteKind = k; S.OffsiteOn = true; S.OffsiteError = ""; S.OffsiteFailedSince = ""; S.OffsiteLastHash = ""; S.Save();
            TestLog("offsite target: " + k); offsiteReachable = true;
            OffsiteSoon("force", r => { if (r != null && r.Wrote) Toast("Off-PC backup set up - the first copy is on " + Offsite.Describe(S) + " and checked."); if (vault != null) ShowMain(); });
            if (vault != null) ShowMain();
            return "ok " + k;
        }
        string SetOffsiteUsb(Offsite.Drive d) { return SetOffsiteTarget("usb", Path.Combine(d.Root, Offsite.Sub)); }
        void ChooseOffsiteFolder()
        {
            using (var dlg = new WF.FolderBrowserDialog { Description = "Pick a folder on a USB drive, your NAS (network) or another drive for Hallow Keys' encrypted off-PC backups - not OneDrive", ShowNewFolderButton = true })
            {
                if (S.OffsiteFolder.Length > 0 && Directory.Exists(S.OffsiteFolder)) dlg.SelectedPath = S.OffsiteFolder;
                if (dlg.ShowDialog() == WF.DialogResult.OK) SetOffsiteTarget(null, dlg.SelectedPath);
            }
        }

        // ---- the card (Settings) and the controls (Settings and Don't lose access step 3)
        void OffsiteCard(StackPanel sp)
        {
            var box = new StackPanel();
            box.Children.Add(new TextBlock { Text = "Off-PC backup", FontWeight = FontWeights.SemiBold, FontSize = 14 });
            box.Children.Add(new TextBlock { Text = "An encrypted copy of your vault on a USB drive or your NAS, so losing your OneDrive account, a dead PC or a stolen laptop can't take your passwords with it.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4) });
            OffsiteControls(box, false);
            sp.Children.Add(Card(box));
        }
        string OffsiteLine(out string tone)
        {
            var now = DateTime.Now; var st = Offsite.State(S, offsiteReachable, now); var last = Offsite.Last(S); tone = "muted";
            var where = Offsite.Describe(S); bool usb = S.OffsiteKind == "usb";
            if (string.IsNullOrEmpty(S.OffsiteKind)) { tone = Offsite.SyncOnly(S) ? "warn" : "muted"; return Offsite.SyncOnly(S) ? "Not set up - your only copy outside this PC is in " + SyncFolder.Provider(S.SyncFolder) + "." : "Not set up yet."; }
            switch (st)
            {
                case "ok": tone = "good"; return "Last off-PC backup " + Safety.Ago(last.Value, now) + " to " + where + (S.OffsiteVerified == "decrypts" ? " - checked: it opens with your vault's key." : " - read back and checked.");
                case "due": tone = "warn"; return "Overdue: " + (last == null ? "no off-PC backup has been made yet" : "the last off-PC backup was " + Safety.Ago(last.Value, now)) + ". " + (usb ? "Plug in " + where + " - the backup is made by itself." : "Check that " + where + " can be reached.");
                case "failed": tone = "warn"; return "The last off-PC backup failed: " + S.OffsiteError + ".";
                case "waiting":
                    if (last == null) return "Waiting for " + where + " - " + (usb ? "plug it in" : "it can't be reached right now") + "; the first backup is made then.";
                    return "Waiting for " + where + " (last backup " + Safety.Ago(last.Value, now) + "). " + (usb ? "Plug it in now and then - the backup is made by itself." : "It's tried again by itself.");
            }
            return "Automatic backups are off (" + where + " is chosen).";
        }
        string OffsiteDueText()
        {
            var st = Offsite.State(S, offsiteReachable, DateTime.Now); if (st != "due" && st != "failed") return null;
            string tone; return OffsiteLine(out tone);
        }
        void OffsiteControls(StackPanel host, bool inSafety)
        {
            string tone; var text = OffsiteLine(out tone);
            var line = new DockPanel { Margin = new Thickness(0, 8, 0, 4) };
            var ic = Icons.Make(tone == "good" ? "check" : tone == "warn" ? "triangle-exclamation" : "clock", 13, tone == "good" ? B("#6ED28C") : tone == "warn" ? B("#F0BE5A") : Muted);
            ic.Margin = new Thickness(0, 2, 8, 0); ic.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(ic, Dock.Left); line.Children.Add(ic);
            line.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = tone == "good" ? B("#6ED28C") : tone == "warn" ? B("#F0BE5A") : (Brush)FindResource("Text") });
            host.Children.Add(line);
            if (!string.IsNullOrEmpty(S.OffsiteKind))
            {
                var sw = Switch("Back up by itself whenever it's plugged in or reachable (quietly, never during a game)", S.OffsiteOn, v => { S.OffsiteOn = v; if (v && S.OffsiteSince.Length == 0) S.OffsiteSince = DateTime.Now.ToString("o"); SafetyChanged(); if (v) OffsiteSoon("arrival", r => ShowMain()); else ShowMain(); });
                host.Children.Add(sw);
            }
            // USB drives plugged in now
            host.Children.Add(new TextBlock { Text = "USB DRIVES", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Muted, Margin = new Thickness(0, 10, 0, 4) });
            var drives = Offsite.Drives();
            if (drives.Count == 0) host.Children.Add(new TextBlock { Text = "No USB drive is plugged in. Plug one in and it shows up here - it's recognised by its serial number, whatever letter Windows gives it.", Foreground = Muted, TextWrapping = TextWrapping.Wrap });
            foreach (var d0 in drives)
            {
                var d = d0; bool chosen = S.OffsiteKind == "usb" && string.Equals(S.OffsiteVolume, d.Serial, StringComparison.OrdinalIgnoreCase);
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                if (!chosen) { var use = new Button { Content = "Use this drive", Style = St("Btn"), Padding = new Thickness(10, 3, 10, 3) }; use.Click += (s, e) => SetOffsiteUsb(d); DockPanel.SetDock(use, Dock.Right); row.Children.Add(use); }
                var di = Icons.Make("floppy-disk", 13, chosen ? B(Program.AccentHex) : Muted); di.Margin = new Thickness(0, 0, 8, 0); di.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(di, Dock.Left); row.Children.Add(di);
                var tb = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                tb.Inlines.Add(new Run(Offsite.Show(d)) { FontWeight = chosen ? FontWeights.SemiBold : FontWeights.Normal });
                tb.Inlines.Add(new Run("   " + Offsite.Size(d.Size) + (chosen ? "  -  backups go here" : "")) { Foreground = Muted });
                row.Children.Add(tb); host.Children.Add(row);
            }
            // a NAS / any folder
            host.Children.Add(new TextBlock { Text = "NAS OR ANOTHER FOLDER", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Muted, Margin = new Thickness(0, 10, 0, 4) });
            var nas = new DockPanel();
            var useNas = new Button { Content = "Use", Style = St("Btn"), Margin = new Thickness(8, 0, 0, 0), MinWidth = 60 }; DockPanel.SetDock(useNas, Dock.Right);
            var browse = new Button { Content = "Choose...", Style = St("Btn"), Margin = new Thickness(8, 0, 0, 0) }; DockPanel.SetDock(browse, Dock.Right);
            var nasBox = new TextBox { Style = St("Field"), Text = S.OffsiteKind == "nas" || S.OffsiteKind == "folder" ? S.OffsiteFolder : "", ToolTip = @"A network folder like \\nas\backups\keys, or a folder on another drive" };
            useNas.Click += (s, e) => { var p = nasBox.Text.Trim(); if (p.Length == 0) { Toast(@"Type a folder like \\nas\backups first - or use Choose...", true); return; } SetOffsiteTarget(p.StartsWith(@"\\") ? "nas" : null, p); };
            browse.Click += (s, e) => ChooseOffsiteFolder();
            nas.Children.Add(useNas); nas.Children.Add(browse); nas.Children.Add(nasBox); host.Children.Add(nas);
            if (string.IsNullOrEmpty(S.OffsiteKind) || S.OffsiteKind == "usb") host.Children.Add(new TextBlock { Text = @"For example \\nas\backups\Hallow Keys - or Choose... to browse (a NAS shows under Network).", Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            // back up now, keep N
            var row2 = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            var st = Offsite.State(S, offsiteReachable, DateTime.Now);
            var now = new Button { Content = "Back up now", Style = St(!string.IsNullOrEmpty(S.OffsiteKind) && st != "ok" ? "Accent" : "Btn"), Margin = new Thickness(0, 0, 12, 6), IsEnabled = !string.IsNullOrEmpty(S.OffsiteKind) && !offsiteBusy };
            now.Click += (s, e) => { now.IsEnabled = false; OffsiteSoon("force", r => { if (r != null && r.Wrote) Toast("Off-PC backup saved and checked: " + r.File); else if (r != null && r.Error != null) Toast("Off-PC backup failed: " + r.Error, true); ShowMain(); }); };
            row2.Children.Add(now);
            var kr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            kr.Children.Add(new TextBlock { Text = "Keep the newest", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            var kc = new ComboBox { Width = 80, Style = St("Combo"), ItemsSource = Offsite.KeepChoices.Select(x => x.ToString()).ToArray(), SelectedIndex = Math.Max(0, Array.IndexOf(Offsite.KeepChoices, S.OffsiteKeep)) };
            kc.SelectionChanged += (s, e) => { S.OffsiteKeep = Offsite.KeepChoices[kc.SelectedIndex]; S.Save(); };
            kr.Children.Add(kc); kr.Children.Add(new TextBlock { Text = "there", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
            row2.Children.Add(kr); host.Children.Add(row2);
            host.Children.Add(new TextBlock { Text = "Each backup is the vault file exactly as it's encrypted on this PC (\"Hallow Keys backup <date>.hkbackup\") - it opens only with your master password and Secret Key, or your recovery code. Never a readable export.", Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        }

        // ---- the Emergency Kit: printed, or a PDF on a USB stick - not in OneDrive
        void KitAdvice(StackPanel host)
        {
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            t.Inlines.Add(new Run("Keep it on paper, or as a PDF on a USB stick in a drawer - not in OneDrive. ") { FontWeight = FontWeights.SemiBold });
            t.Inlines.Add(new Run("If you lose your OneDrive account, the kit and a backup are how you get back in - so they can't live there. Not in email or photos either.") { Foreground = Muted });
            host.Children.Add(t);
        }
        bool PrintKitNow(Window owner, string code, string secretKey)
        {
            if (!KitOutput.Print(owner, KitVisual(code, secretKey, S.SyncFolder), secretKey != null ? "Hallow Keys Emergency Kit" : "Hallow Keys recovery sheet")) return false;
            if (vault != null) { MarkKit(); if (code != null) MarkRecovery("kit"); }
            return true;
        }
        void SaveKitPdf(Window owner, FrameworkElement visual, bool kit)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Title = kit ? "Save your Emergency Kit as a PDF" : "Save your recovery sheet as a PDF", FileName = kit ? "Hallow Keys Emergency Kit.pdf" : "Hallow Keys recovery sheet.pdf", Filter = "PDF (*.pdf)|*.pdf", InitialDirectory = KitOutput.StartFolder() };
            if (dlg.ShowDialog(owner) != true) return;
            var r = WriteKitPdf(dlg.FileName, visual, owner);
            if (r.StartsWith("ok")) Toast("Saved as a PDF. Print it or keep it on a USB stick somewhere safe, and delete any copy on this PC - then tick \"I've printed it / saved it offline\" in Don't lose access.");
            else if (r != "error cancelled") Toast("Couldn't save the PDF: " + r.Substring(6), true);
        }
        string WriteKitPdf(string path, FrameworkElement visual, Window ask)
        {
            var risky = KitOutput.Risky(path, S.SyncFolder);
            if (risky != null && ask != null && !Dlg.Confirm(ask, "That folder is in " + risky, "Your Emergency Kit holds your Secret Key and recovery code. If you lose your " + (risky == "your sync folder" ? "cloud" : risky) + " account it's gone with it - and anyone who gets into that account gets the kit. A USB stick in a drawer, or paper, is the place for it.\n\nSave it there anyway?", "Save it there", "Cancel", tone: "warning")) return "error cancelled";
            try { var b = KitOutput.Pdf(visual); File.WriteAllBytes(path, b); TestLog("kit pdf saved" + (risky != null ? " (in " + risky + ")" : "")); return "ok " + Family.Json(new Dictionary<string, object> { { "bytes", b.Length }, { "risky", risky } }); }
            catch (Exception e) { return "error " + e.Message; }
        }

        // ---- "If you lose OneDrive" (Don't lose access)
        void LoseCloudCard(StackPanel sp)
        {
            var s = new StackPanel();
            s.Children.Add(new TextBlock { Text = "If you lose " + (S.SyncOn && S.SyncFolder.Length > 0 ? SyncFolder.Provider(S.SyncFolder) : "your cloud account"), FontWeight = FontWeights.SemiBold, FontSize = 14 });
            s.Children.Add(new TextBlock { Text = "Your vault is safe on this PC either way - only syncing stops. Move sync to another folder (Google Drive, Dropbox, your NAS...): Hallow Keys copies its sync files there, checks them, switches, and tells you what to do on your phone. The old folder is left as it is. On a new PC, Restore from a backup on the first screen starts from your off-PC backup.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });
            var row = new WrapPanel();
            var mv = new Button { Content = "Move sync to another folder...", Style = St("Btn"), Margin = new Thickness(0, 0, 8, 6), IsEnabled = vault != null };
            mv.Click += (x, e) => MoveSyncDialog(null); row.Children.Add(mv);
            var rb = new Button { Content = "Bring back items from a backup...", Style = St("Ghost"), Margin = new Thickness(0, 0, 8, 6), ToolTip = "Opens a backup (needs its master password and Secret Key) and adds its items to this vault" };
            rb.Click += (x, e) => RestoreBackup(); row.Children.Add(rb);
            s.Children.Add(row);
            if (S.SyncOldFolder.Length > 0) s.Children.Add(new TextBlock { Text = "Sync moved from " + S.SyncOldFolder + " - that folder was left as it was; remove it yourself once everything works.", Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            sp.Children.Add(Card(s));
        }

        // ---- Move sync to another folder: a small guided dialog
        string moveSnapTo; SyncMove.Report moveSnapReport; List<string> moveSnapPreview; bool? moveSnapOldReach;
        void MoveSyncDialog(string preset)
        {
            if (vault == null) return;
            var w = new Window { Title = "Hallow Keys - move sync", Width = 560, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = IsVisible ? this : null, Background = (Brush)FindResource("Bg"), Foreground = (Brush)FindResource("Text"), FontFamily = new FontFamily("Segoe UI"), FontSize = 12.5 }; Look.Track(w);
            var old = S.SyncFolder;
            var sp = new StackPanel { Margin = new Thickness(22, 18, 22, 18) }; w.Content = sp;
            sp.Children.Add(new TextBlock { Text = "Move sync to another folder", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            var body = new StackPanel(); sp.Children.Add(body);
            body.Children.Add(new TextBlock { Text = "Lost your OneDrive account, or leaving it? Pick a new folder - another cloud (Google Drive, Dropbox), your NAS or a USB stick. Hallow Keys copies its sync files there, checks every copy and then switches. The old folder is left exactly as it is: nothing is deleted.", TextWrapping = TextWrapping.Wrap, Foreground = Muted, Margin = new Thickness(0, 0, 0, 10) });
            bool oldReach = Snap.On ? moveSnapOldReach ?? true : old.Length > 0 && Directory.Exists(old);
            body.Children.Add(new TextBlock { Text = "NOW", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Muted });
            body.Children.Add(new TextBlock { Text = (old.Length > 0 ? old + "  (" + SyncFolder.Provider(old) + ")" : "no sync folder") + (oldReach ? "" : " - can't be reached right now"), TextWrapping = TextWrapping.Wrap, Foreground = oldReach ? (Brush)FindResource("Text") : B("#F0BE5A"), Margin = new Thickness(0, 2, 0, 10) });
            body.Children.Add(new TextBlock { Text = "NEW FOLDER", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Muted, Margin = new Thickness(0, 0, 0, 4) });
            var fr = new DockPanel();
            var choose = new Button { Content = "Choose...", Style = St("Btn"), Margin = new Thickness(8, 0, 0, 0) }; DockPanel.SetDock(choose, Dock.Right); fr.Children.Add(choose);
            var box = new TextBox { Style = St("Field"), Text = preset ?? (Snap.On ? moveSnapTo ?? "" : "") }; fr.Children.Add(box); body.Children.Add(fr);
            choose.Click += (s, e) => { using (var d = new WF.FolderBrowserDialog { Description = "Pick the new sync folder (Google Drive, Dropbox, a NAS, a USB stick...) - an empty folder is best", ShowNewFolderButton = true }) { if (d.ShowDialog() == WF.DialogResult.OK) box.Text = d.SelectedPath; } };
            var preview = Snap.On ? moveSnapPreview ?? new List<string>() : SyncMove.Preview(old);
            body.Children.Add(new TextBlock { Text = "WHAT'S COPIED", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Muted, Margin = new Thickness(0, 12, 0, 4) });
            if (oldReach && preview.Count > 0) foreach (var p in preview) body.Children.Add(new TextBlock { Text = "-  " + p, TextWrapping = TextWrapping.Wrap });
            else body.Children.Add(new TextBlock { Text = "The old folder can't be reached, so this PC's own copy of your vault goes into the new folder - it has everything this PC has." + (vault.Data.PhoneDevices != null && vault.Data.PhoneDevices.Count > 0 ? " A new outbox file is made there for your phone." : ""), TextWrapping = TextWrapping.Wrap });
            var msg = new TextBlock { Foreground = B("#F0BE5A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) }; sp.Children.Add(msg);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            var go = new Button { Content = "Copy and switch", Style = St("Accent"), IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
            var cancel = new Button { Content = "Cancel", Style = St("Btn"), IsCancel = true, MinWidth = 90 };
            btns.Children.Add(go); btns.Children.Add(cancel); sp.Children.Add(btns);
            cancel.Click += (s, e) => w.Close();
            go.Click += (s, e) =>
            {
                var to = box.Text.Trim(); var err = SyncMove.CheckTarget(old, to);
                if (err != null) { msg.Text = err; return; }
                msg.Foreground = Muted; msg.Text = "Copying and checking..."; go.IsEnabled = false;
                var r = MoveSyncNow(to);
                if (r.Error != null) { msg.Foreground = B("#F0BE5A"); msg.Text = r.Error; go.IsEnabled = true; return; }
                MoveSyncDone(w, sp, body, msg, btns, r, Path.GetFullPath(to), old);
            };
            Fit.Pin(w, sp, 1, 1);
            if (Snap.On)
            {
                if (moveSnapReport != null) MoveSyncDone(w, sp, body, msg, btns, moveSnapReport, moveSnapTo, old);
                Snap.Save(w, Path.Combine(snapDir, moveSnapReport != null ? "v226-move-done.png" : oldReach ? "v226-move.png" : "v226-move-unreachable.png"), 560, 0); return;
            }
            if (TestNoShow) { TestLog("move sync dialog shown"); return; }
            Fit.ShowDialog(w);
        }
        SyncMove.Report MoveSyncNow(string to)
        {
            var old = S.SyncFolder;
            var r = SyncMove.Copy(old, to, vault);
            if (r.Error != null) { TestLog("sync move refused: " + r.Error); return r; }
            S.SyncOldFolder = old; S.SyncFolder = Path.GetFullPath(to); S.SyncOn = true; S.Save();
            PhoneOutbox.Last = new List<PhoneOutbox.Status>();   // v2.26.4: those were the old folder's; the first round in the new one reads its own (and makes one waiting for a phone if it has none)
            StopSync(); syncState = "off"; StartSync(); WriteStatus();
            TestLog("sync moved: " + r.Copied.Count + " copied, " + r.Already.Count + " already there");
            return r;
        }
        void MoveSyncDone(Window w, StackPanel sp, StackPanel body, TextBlock msg, StackPanel btns, SyncMove.Report r, string to, string old)
        {
            body.Children.Clear(); msg.Text = "";
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            var ic = Icons.Make("check", 14, B("#6ED28C")); ic.Margin = new Thickness(0, 0, 8, 0); ic.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(ic);
            head.Children.Add(new TextBlock { Text = "Sync now uses " + SyncFolder.Provider(to), FontWeight = FontWeights.SemiBold, Foreground = B("#6ED28C"), VerticalAlignment = VerticalAlignment.Center });
            body.Children.Add(head);
            body.Children.Add(new TextBlock { Text = to, TextWrapping = TextWrapping.Wrap, Foreground = Muted, Margin = new Thickness(0, 0, 0, 8) });
            foreach (var c in r.Copied) body.Children.Add(new TextBlock { Text = "-  " + c + (c == SyncFolder.FileName && r.OwnVault ? " - this PC's copy" : "") + " - copied and checked", TextWrapping = TextWrapping.Wrap });
            foreach (var c in r.Already) body.Children.Add(new TextBlock { Text = "-  " + c + " - already there, left as it was", TextWrapping = TextWrapping.Wrap, Foreground = Muted });
            if (r.MadeOutbox) body.Children.Add(new TextBlock { Text = "-  " + r.Outboxes[0] + " - a new outbox for your phone", TextWrapping = TextWrapping.Wrap });
            body.Children.Add(new TextBlock { Text = string.IsNullOrEmpty(old) ? "" : "The old folder (" + old + ") wasn't changed - nothing was deleted. Remove it yourself once everything works.", TextWrapping = TextWrapping.Wrap, Foreground = Muted, Margin = new Thickness(0, 6, 0, 0) });
            Action<string> label = t => body.Children.Add(new TextBlock { Text = t, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Muted, Margin = new Thickness(0, 12, 0, 4) });
            label("ON YOUR PHONE (HALLOW KEYS FOR ANDROID)");
            int n = 1; foreach (var p in SyncMove.PhoneSteps(r, to)) body.Children.Add(new TextBlock { Text = (n++) + ".  " + p, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
            label("ON YOUR OTHER PCS");
            body.Children.Add(new TextBlock { Text = "Settings > Sync > Choose folder, and pick the same new folder. Each PC's own copy merges in - nothing is lost.", TextWrapping = TextWrapping.Wrap });
            label("YOUR EMERGENCY KIT");
            body.Children.Add(new TextBlock { Text = "Your printed kit names the old sync folder - print a new one (Don't lose access > Print or save as PDF).", TextWrapping = TextWrapping.Wrap });
            btns.Children.Clear();
            var done = new Button { Content = "Done", Style = St("Accent"), IsDefault = true, MinWidth = 100 }; done.Click += (s, e) => { w.Close(); if (vault != null) ShowMain(); };
            btns.Children.Add(done);
        }

        // ---- Restore from a backup: the first screen / the lock screen
        string restoreFile;
        void ShowRestoreStart()
        {
            var exists = snapVaultExists ?? File.Exists(KeysSettings.VaultPath);
            var card = new Border { Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(12), Padding = new Thickness(30, 26, 30, 26), Width = 520, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel(); card.Child = sp;
            sp.Children.Add(TitleRow(26));
            sp.Children.Add(new TextBlock { Text = "Restore from a backup", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 4) });
            sp.Children.Add(new TextBlock { Text = "Start again from an encrypted backup - on your USB drive, your NAS or anywhere else. You need the master password it was made with and the Secret Key from your Emergency Kit (or your recovery code). It becomes this PC's vault" + (exists ? "; the vault here now is kept next to it as a file - nothing is deleted." : "."), Foreground = Muted, TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(new TextBlock { Text = "Backup file", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 6) });
            var fr = new DockPanel();
            var browse = new Button { Content = "Choose", Style = St("Btn"), Margin = new Thickness(8, 0, 0, 0) }; DockPanel.SetDock(browse, Dock.Right); fr.Children.Add(browse);
            var fileBox = new TextBox { Style = St("Field"), Text = restoreFile ?? "" }; fr.Children.Add(fileBox); sp.Children.Add(fr);
            List<Offsite.Found> found; try { found = Offsite.FindBackups(Snap.On ? null : S); } catch { found = new List<Offsite.Found>(); }
            foreach (var f0 in found.Take(3))
            {
                var f = f0; var t = new TextBlock { Text = "Found: " + f.When.ToString("d MMM yyyy, HH:mm") + " on " + f.Where, Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = f.Path }; QuietLink(t);
                t.MouseLeftButtonUp += (s, e) => { fileBox.Text = f.Path; restoreFile = f.Path; };
                sp.Children.Add(t);
            }
            if (found.Count == 0) sp.Children.Add(new TextBlock { Text = "Plug in the USB drive with your backups (they're named \"Hallow Keys backup <date>.hkbackup\") - or pick one on your NAS.", Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            sp.Children.Add(new TextBlock { Text = "Master password", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 6) });
            var pb = new PasswordBox { Style = St("Pwd") }; sp.Children.Add(pb);
            sp.Children.Add(new TextBlock { Text = "Secret Key", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) });
            var skBox = SecretKeyBox(); sp.Children.Add(skBox.Item1); sp.Children.Add(skBox.Item2);
            browse.Click += (s, e) =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Pick a Hallow Keys backup", Filter = "Hallow Keys backup (*.hkbackup;*.hkvault)|*.hkbackup;*.hkvault|All files|*.*" };
                var start = found.Count > 0 ? Path.GetDirectoryName(found[0].Path) : Offsite.Drives().Select(d => d.Root).FirstOrDefault(); if (start != null) dlg.InitialDirectory = start;
                if (dlg.ShowDialog(this) == true) { fileBox.Text = dlg.FileName; restoreFile = dlg.FileName; }
            };
            var btns = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
            var go = new Button { Content = "Restore", Style = St("Accent"), IsDefault = true, MinWidth = 110, Margin = new Thickness(0, 0, 8, 0) };
            var back = new Button { Content = "Back", Style = St("Btn") };
            btns.Children.Add(go); btns.Children.Add(back); sp.Children.Add(btns);
            var rec = new TextBlock { Margin = new Thickness(0, 12, 0, 0), Text = "No Secret Key? Use your recovery code" }; QuietLink(rec); sp.Children.Add(rec);
            lockStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Foreground = B("#F0BE5A") }; sp.Children.Add(lockStatus);
            back.Click += (s, e) => ShowLock();
            go.Click += (s, e) => RestoreStart(fileBox.Text.Trim(), pb, skBox.Item1, false);
            rec.MouseLeftButtonUp += (s, e) => RestoreStart(fileBox.Text.Trim(), pb, skBox.Item1, true);
            root.Child = new Grid { Children = { new ScrollViewer { Content = card, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } } };
        }
        void RestoreStart(string file, PasswordBox pb, TextBox skBox, bool withRecovery)
        {
            if (file.Length == 0 || !File.Exists(file)) { lockStatus.Text = "Pick the backup file first."; return; }
            string code = null; byte[] sk = null, pw = null;
            if (withRecovery)
            {
                code = Ask.Text(this, "Use your recovery code", "Type the recovery code from your Emergency Kit or recovery sheet (dashes don't matter). It opens the backup without the Secret Key; you'll pick a new master password next.", "Recovery code");
                if (string.IsNullOrWhiteSpace(code)) return;
            }
            else
            {
                if (pb.SecurePassword.Length == 0) { lockStatus.Text = "Type the master password the backup was made with."; return; }
                if (skBox.Text.Trim().Length > 0) { string err; sk = SecretKey.Parse(skBox.Text, out err); if (sk == null) { lockStatus.Text = err; return; } }
                pw = Bytes(pb); pb.Clear();
            }
            Busy(withRecovery ? "Checking the recovery code..." : "Opening the backup...");
            RestoreRun(file, pw, sk, code);
        }
        void RestoreRun(string file, byte[] pw, byte[] sk, string code)
        {
            IsEnabled = false;
            byte[] before = null; try { if (File.Exists(KeysSettings.VaultPath)) { var h = Vault.PeekHeader(Vault.ReadFile(KeysSettings.VaultPath)); if (h != null) before = h.VaultId; } } catch { }
            new Thread(() =>
            {
                Vault v = null; string err = null;
                try { v = Offsite.RestoreAsVault(file, pw, sk, code, DateTime.Now); }
                catch (Exception e) { err = e.Message; }
                finally { Gcm.Wipe(pw); Gcm.Wipe(sk); }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    IsEnabled = true;
                    if (v == null) { TestLog("restore failed: " + err); if (lockStatus != null) { lockStatus.Text = err; lockStatus.Foreground = B("#F0BE5A"); } return; }
                    if (before != null && !before.SequenceEqual(v.VaultId) && S.UseHello) { Hello.Disable(); S.UseHello = false; S.Save(); }   // the saved Windows Hello key was the other vault's
                    TestLog("restore: ok " + v.Data.Items.Count(i => i.Deleted == null) + " items");
                    pendingView = "safety"; Unlocked(v);
                    if (code != null) ChangeMasterPassword(true);
                    else Toast("Restored from the backup - this PC uses it now. Set up sync and the off-PC backup again below.");
                }));
            }) { IsBackground = true }.Start();
        }

        // ---- developer tests only (inside HALLOW_KEYS_TESTDIR): no item data, never a key or a password back
        string OffsiteTestCmd(string cmd, string arg)
        {
            if (KeysSettings.TestDir == null) return "error unknown command";
            var a = arg.Split('\t');
            switch (cmd)
            {
                case "offsitetest-state":
                    {
                        var st = SafetyNow(); var t = Offsite.Resolve(S); int backups = -1;
                        try { if (t.Reachable && File.Exists(KeysSettings.VaultPath)) { var h = Vault.PeekHeader(Vault.ReadFile(KeysSettings.VaultPath)); backups = AutoBackup.List(t.Folder, h.VaultId).Count; } } catch { }
                        return "ok " + Family.Json(new Dictionary<string, object> { { "status", Offsite.Status(S, offsiteReachable, DateTime.Now) }, { "step", st.Offsite }, { "left", st.Left }, { "of", Safety.State.Steps }, { "done", st.Done },
                            { "banner", vault != null && !st.Done && !st.Snoozed }, { "due", OffsiteDueText() }, { "kind", S.OffsiteKind }, { "volume", S.OffsiteVolume }, { "folder", t.Folder }, { "reachable", t.Reachable }, { "error", S.OffsiteError },
                            { "verified", S.OffsiteVerified }, { "backups", backups }, { "view", view }, { "locked", vault == null }, { "syncFolder", S.SyncFolder }, { "syncOld", S.SyncOldFolder }, { "syncOn", S.SyncOn }, { "keep", S.OffsiteKeep } });
                    }
                case "offsitetest-drive":
                    {
                        if (a[0] == "add" && a.Length >= 4) { lock (testDrives) { testDrives.RemoveAll(d => d.Serial == a[1]); testDrives.Add(new Offsite.Drive { Serial = a[1], Label = a[2], Root = a[3].TrimEnd('\\') + "\\", Size = 32L << 30 }); } DriveArrived(); return "ok"; }
                        if (a[0] == "remove" && a.Length >= 2) { lock (testDrives) testDrives.RemoveAll(d => d.Serial == a[1]); OffsiteSoon("look", null); return "ok"; }
                        return "error add|remove";
                    }
                case "offsitetest-target": return a.Length < 2 ? "error kind and path" : SetOffsiteTarget(a[0] == "auto" ? null : a[0], a[1]);
                case "offsitetest-usb": { var d = Offsite.Drives().FirstOrDefault(x => x.Serial == arg); return d == null ? "error no such drive" : SetOffsiteUsb(d); }
                case "offsitetest-run":
                    {
                        if (arg == "auto" || arg == "arrival") { var hold = OffsiteHold(); if (hold != null) { TestLog("offsite held: " + hold); return "held " + hold; } }
                        var r = OffsiteRunNow(arg);
                        return "ok " + Family.Json(new Dictionary<string, object> { { "wrote", r.Wrote }, { "confirmed", r.Confirmed }, { "waiting", r.Waiting }, { "file", r.File }, { "error", r.Error }, { "skipped", r.Skipped }, { "verified", r.Verified } });
                    }
                case "offsitetest-age": { double d; if (!double.TryParse(arg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) return "error days"; var t = DateTime.Now.AddDays(-d).ToString("o"); if (S.OffsiteLast.Length > 0) S.OffsiteLast = t; S.OffsiteSince = t; S.Save(); WriteStatus(); return "ok"; }
                case "offsitetest-on": S.OffsiteOn = arg == "on"; S.Save(); WriteStatus(); return "ok";
                case "offsitetest-keep": { int k; if (!int.TryParse(arg, out k)) return "error n"; S.OffsiteKeep = k; S.Save(); return "ok"; }
                case "offsitetest-error": S.OffsiteError = arg; if (arg.Length > 0 && S.OffsiteFailedSince.Length == 0) S.OffsiteFailedSince = DateTime.Now.ToString("o"); S.Save(); WriteStatus(); return "ok";
                case "offsitetest-move":
                    {
                        if (vault == null) return "error locked";
                        var r = MoveSyncNow(arg);
                        return (r.Error != null ? "error " + r.Error : "ok ") + (r.Error != null ? "" : Family.Json(new Dictionary<string, object> { { "copied", r.Copied }, { "already", r.Already }, { "outboxes", r.Outboxes }, { "ownVault", r.OwnVault }, { "oldReachable", r.OldReachable }, { "madeOutbox", r.MadeOutbox }, { "phoneFiles", r.PhoneFiles }, { "update", r.Update }, { "steps", SyncMove.PhoneSteps(r, arg) } }));
                    }
                case "offsitetest-restore":
                    {
                        if (a.Length < 4) return "error file, password, key, code";
                        if (vault != null) return "error unlocked";   // like the window: only from the first screen or the lock screen
                        byte[] sk = null; if (a[2] != "-") { string err; sk = SecretKey.Parse(a[2], out err); if (sk == null) return "error " + err; }
                        RestoreRun(a[0], a[1] == "-" ? null : System.Text.Encoding.UTF8.GetBytes(a[1]), sk, a[3] == "-" ? null : a[3]);
                        return "ok started";
                    }
                case "offsitetest-kitpdf":
                    {
                        if (vault == null) return "error locked";
                        var k = vault.CurrentSecretKey(); if (k == null) return "error no secret key";
                        var text = SecretKey.Format(k); Gcm.Wipe(k);
                        return WriteKitPdf(arg, KitVisual(null, text, S.SyncFolder), null);
                    }
                case "offsitetest-kitprint":
                    {
                        if (vault == null) return "error locked";
                        var k = vault.CurrentSecretKey(); if (k == null) return "error no secret key";
                        var text = SecretKey.Format(k); Gcm.Wipe(k);
                        return PrintKitNow(this, null, text) ? "ok" : "error not printed";
                    }
            }
            return "error unknown command";
        }

        // ---- developer snapshots (made-up data only): every new screen, dark / light by the test theme, normal and narrow
        void Snap226(MainWindow unused)
        {
            var dir = snapDir;
            var fake = new List<Offsite.Drive> { new Offsite.Drive { Root = @"E:\", Serial = "1A2B3C4D", Label = "BACKUP", Size = 64L << 30 }, new Offsite.Drive { Root = @"F:\", Serial = "99887766", Label = "", Size = 16L << 30 } };
            Offsite.TestDrives = () => fake;
            foreach (var width in new[] { 1180, 980 })
            {
                var sfx = width < 1000 ? "-narrow" : "";
                Func<MainWindow> mk = () =>
                {
                    var w = new MainWindow(false, true); w.vault = Vault.Pretend(FakeData(), true); w.S.SyncOn = true; w.S.SyncFolder = @"C:\Users\you\OneDrive\Hallow Keys"; w.syncState = "synced"; w.lastSyncOk = DateTime.Now.AddMinutes(-3);
                    w.S.OrganizeCardUntil = DateTime.Now.AddDays(7).ToString("o"); w.S.FixSitesCardUntil = DateTime.Now.AddDays(7).ToString("o"); return w;
                };
                // nothing set up yet: the only copy outside the PC is OneDrive
                var a = mk(); a.view = "safety"; a.ShowMain(); Snap.Save(a, Path.Combine(dir, "v226-safety-new" + sfx + ".png"), width, 2300);
                a.view = "settings"; a.ShowMain(); Snap.Save(a, Path.Combine(dir, "v226-settings" + sfx + ".png"), width, 2000);
                // a USB drive, backed up 2 hours ago (it decrypts); a recovery code checked
                var b = mk(); b.S.OffsiteOn = true; b.S.OffsiteKind = "usb"; b.S.OffsiteVolume = "1A2B3C4D"; b.S.OffsiteLabel = "\"BACKUP\" (E:)"; b.S.OffsiteLast = DateTime.Now.AddHours(-2).ToString("o"); b.S.OffsiteVerified = "decrypts"; b.offsiteReachable = true;
                b.S.SafetyRecovery = "0"; b.view = "safety"; b.ShowMain(); Snap.Save(b, Path.Combine(dir, "v226-safety-usb" + sfx + ".png"), width, 2300);
                // overdue: unplugged for 34 days - the card on the Vault page says so
                var c = mk(); c.S.OffsiteOn = true; c.S.OffsiteKind = "usb"; c.S.OffsiteVolume = "55555555"; c.S.OffsiteLabel = "\"KEYS\" (G:)"; c.S.OffsiteLast = DateTime.Now.AddDays(-34).ToString("o"); c.offsiteReachable = false;
                c.view = "all"; c.ShowMain(); Snap.Save(c, Path.Combine(dir, "v226-home-due" + sfx + ".png"), width, 760);
                c.view = "safety"; c.ShowMain(); Snap.Save(c, Path.Combine(dir, "v226-safety-due" + sfx + ".png"), width, 1500);
                // a NAS that failed
                var d = mk(); d.S.OffsiteOn = true; d.S.OffsiteKind = "nas"; d.S.OffsiteFolder = @"\\nas\backups\Hallow Keys"; d.S.OffsiteLast = DateTime.Now.AddDays(-3).ToString("o"); d.S.OffsiteError = "the network name can't be found"; d.offsiteReachable = false;
                d.view = "settings"; d.ShowMain(); Snap.Save(d, Path.Combine(dir, "v226-settings-nas-failed" + sfx + ".png"), width, 1500);
                // the first screen and the restore page
                var e1 = new MainWindow(false, true); e1.snapVaultExists = false; e1.ShowLock(); Snap.Save(e1, Path.Combine(dir, "v226-create" + sfx + ".png"), width, 760);
                var e2 = new MainWindow(false, true); e2.snapVaultExists = true; e2.ShowLock(); Snap.Save(e2, Path.Combine(dir, "v226-lock" + sfx + ".png"), width, 700);
                var e3 = new MainWindow(false, true); e3.snapVaultExists = false; e3.restoreFile = @"E:\Hallow Keys backups\Hallow Keys backup 2026-12-01 093000 1a2b3c4d.hkbackup"; e3.ShowRestoreStart(); Snap.Save(e3, Path.Combine(dir, "v226-restore" + sfx + ".png"), width, 860);
            }
            // the dialogs (their own width)
            var m = new MainWindow(false, true); m.vault = Vault.Pretend(FakeData(), true); m.S.SyncOn = true; m.S.SyncFolder = @"C:\Users\you\OneDrive\Hallow Keys";
            m.moveSnapTo = @"C:\Users\you\Google Drive\Hallow Keys"; m.moveSnapPreview = new List<string> { "vault.hkvault", "Hallow Keys phone outbox.hkoutbox", "Hallow Keys for Android update.hkupdate", "phone-changes (3 files)" }; m.moveSnapOldReach = true;
            m.MoveSyncDialog(null);
            m.moveSnapOldReach = false; m.moveSnapTo = @"\\nas\sync\Hallow Keys"; m.MoveSyncDialog(null);
            m.moveSnapOldReach = true; m.moveSnapTo = @"C:\Users\you\Google Drive\Hallow Keys";
            m.moveSnapReport = new SyncMove.Report { OldReachable = true, Update = true, PhoneFiles = 3, Copied = { "vault.hkvault", "Hallow Keys phone outbox.hkoutbox", "Hallow Keys for Android update.hkupdate", "phone-changes\\4f2a\\15.hkchange" }, Outboxes = { "Hallow Keys phone outbox.hkoutbox" } };
            m.MoveSyncDialog(null); m.moveSnapReport = null;
            var fakeSk = SecretKey.Format(new byte[] { 1, 35, 69, 103, 137, 171, 205, 239, 254, 220, 186, 152, 118, 84, 50, 16 });   // made up
            var keep = snapDir; snapDir = Path.Combine(dir, "v226-kit"); m.ShowEmergencyKit(null, fakeSk, "show"); snapDir = keep;
            Offsite.TestDrives = null;
        }
    }
}
