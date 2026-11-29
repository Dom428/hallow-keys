// Hallow Keys 2.20 - the window's side of changes from Hallow Keys for Android (PhoneSync220.cs does the checking and applying):
//  - Settings > Sync: "Changes from your phone" (on by default - see below), when the last one was applied and from which phone, how many
//    were set aside (quarantined) - quietly, with a link to the folder - and Set up a phone
//  - Set up a phone: after your master password, your Secret Key as a QR code and as text (never the master password), with the steps
//  - 2.21: each phone and how its changes arrive (its outbox file - PhoneOutbox221.cs - or phone-changes); Set up a phone makes an outbox
//    file waiting for the next phone and names it in a fifth step
//  - an item changed on the phone says so in its details ("Changed 29 Nov 2026 from Pixel 8"); every change is in Activity
// Why on by default: a change record only opens with a key made from your vault's own data key, so nobody with just your cloud folder can
// make, change, replay or re-order one; anyone who has the data key could rewrite the vault file itself anyway, so "off" adds no safety -
// only a phone that silently waits. Nothing happens until a phone sends something, every change is listed in Activity, and a snapshot is
// kept before the first change of each sync round (Settings > Sync > Restore an older version undoes them).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowKeys
{
    public partial class MainWindow
    {
        string FromPhone(Item it) { var n = vault == null ? null : PhoneChanges.PhoneName(vault.Data, it); return n == null ? "" : " from " + n; }

        void AfterPhoneSync(SyncResult res)
        {
            var p = res.Phone; if (p == null) return;
            if (p.Applied > 0 || p.Refused > 0 || p.Quarantined > 0) TestLog("phone: applied " + p.Applied + " conflicts " + p.Conflicts + " refused " + p.Refused + " quarantined " + p.Quarantined + " waiting " + p.Waiting + " skipped " + p.Skipped);
            if (p.Applied > 0) Toast(p.Applied + " change" + (p.Applied == 1 ? "" : "s") + " from " + (p.Names.Count == 1 ? p.Names[0] : "your phone") + " applied" + (p.Conflicts > 0 ? " - " + p.Conflicts + " kept as a conflict copy" : "") + ".");
        }

        // Settings > Sync: changes from your phone
        void PhoneSyncBox(StackPanel box)
        {
            var b = new StackPanel { Margin = new Thickness(0, 10, 0, 2) };
            b.Children.Add(new TextBlock { Text = "CHANGES FROM YOUR PHONE", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Muted, Margin = new Thickness(0, 0, 0, 4) });
            b.Children.Add(new TextBlock { Text = "Hallow Keys for Android (1.3+) can add, change and move items to the trash. It never rewrites your vault: each change is sealed in the sync folder (in phone-changes, or in the phone's own outbox file) and only your vault's key can make one. This PC checks every one, applies it with the same rules as your other PCs and keeps a snapshot first.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
            b.Children.Add(Switch("Apply changes from your phone", S.PhoneChanges, v => { S.PhoneChanges = v; S.Save(); PhoneChanges.On = v; Toast(v ? "Changes from your phone are applied when this PC syncs." : "Changes from your phone wait in the sync folder until you turn this on again."); if (v) SyncSoon(500); ShowMain(); }));
            var phones = vault == null || vault.Data.PhoneDevices == null ? new List<PhoneDevice>() : vault.Data.PhoneDevices.Where(x => x.Applied > 0 || x.Seq > 0).OrderByDescending(x => x.Applied).ToList();
            string line;
            if (phones.Count == 0) line = "No phone has sent changes yet.";
            else
            {
                var p = phones[0]; var when = new DateTime(Math.Max(p.Applied, 1), DateTimeKind.Utc).ToLocalTime();
                line = (p.Applied > 0 ? "Last applied " + Ago(when) + " from " + p.Name : "From " + p.Name) + "  -  " + p.Count + " change" + (p.Count == 1 ? "" : "s") + " in all" + (phones.Count > 1 ? "  -  " + phones.Count + " phones" : "");
            }
            b.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
            PhoneOutboxLines(b, phones);   // v2.21
            var refused = phones.Sum(x => x.Rejected == null ? 0 : x.Rejected.Count);
            int q = Snap.On ? snapQuarantined : PhoneChanges.QuarantinedCount();
            if (q > 0 || refused > 0)
            {
                var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
                var t = new TextBlock { Text = (q > 0 ? q + " file" + (q == 1 ? " was" : "s were") + " set aside and not applied (it didn't check out)" : refused + " change" + (refused == 1 ? " was" : "s were") + " refused") + (refused > 0 && q > 0 ? " - see Activity" : ""), Foreground = B("#F0BE5A"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                row.Children.Add(t);
                if (q > 0)
                {
                    var open = new Button { Content = "Show the folder", Style = St("Ghost"), Padding = new Thickness(8, 2, 8, 2) };
                    open.Click += (s, e) => { if (TestNoShow || Snap.On) { TestLog("phone: quarantine folder asked"); return; } try { Directory.CreateDirectory(PhoneChanges.QuarantineDir); Process.Start("explorer.exe", "\"" + PhoneChanges.QuarantineDir + "\""); } catch (Exception ex) { Toast(ex.Message, true); } };
                    row.Children.Add(open);
                }
                b.Children.Add(row);
            }
            var setup = new Button { Content = "Set up a phone...", Style = St("Btn"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0), IsEnabled = vault != null && vault.UsesSecretKey, ToolTip = "Shows your Secret Key as a QR code for Hallow Keys for Android (asks for your master password first)" };
            setup.Click += (s, e) => ShowPhoneSetupAfterPassword();
            b.Children.Add(setup);
            box.Children.Add(b);
        }
        int snapQuarantined;
        List<PhoneOutbox.Status> snapOutboxes;   // --snap: made-up outbox files (the real folder is never read for pictures)

        // v2.21: each phone and how its changes arrive (its outbox file, or the phone-changes folder), and outbox files waiting for a phone -
        // from what the last sync round found (the window never reads the sync folder itself)
        void PhoneOutboxLines(StackPanel b, List<PhoneDevice> phones)
        {
            var boxes = Snap.On ? (snapOutboxes ?? new List<PhoneOutbox.Status>()) : PhoneOutbox.Last ?? new List<PhoneOutbox.Status>();
            var rows = new List<Tuple<string, bool>>();   // text, warn
            var devs = phones.Select(p => p.Id).Concat(boxes.Where(x => x.State == "ok").Select(x => x.Dev)).Distinct().ToList();
            foreach (var dev in devs)
            {
                var p = phones.FirstOrDefault(x => x.Id == dev);
                var name = p != null ? p.Name : "A new phone";
                var mine = boxes.Where(x => x.State == "ok" && x.Dev == dev).ToList();
                if (mine.Count == 0) { rows.Add(Tuple.Create(name + "  -  sends changes through the phone-changes folder", false)); continue; }
                var main = mine.OrderByDescending(x => x.At).First();
                var seq = p == null ? 0 : p.Seq;
                var waiting = mine.SelectMany(x => x.Seqs).Where(s => s > seq).Distinct().Count();
                var at = main.At > 0 ? Ago(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(main.At).ToLocalTime()) : "";
                rows.Add(Tuple.Create(name + "  -  outbox " + main.File + (at.Length > 0 ? ", written " + at : "") + "  -  " + (waiting == 0 ? "nothing waiting" : waiting + " change" + (waiting == 1 ? "" : "s") + " waiting for this PC") + (mine.Count > 1 ? "  -  " + (mine.Count - 1) + " cloud copy also read" : ""), false));
            }
            foreach (var x in boxes.Where(x => x.State != "ok"))
                rows.Add(Tuple.Create(x.File + "  -  " + (x.State == "waiting" ? "waiting for a phone to pick it" : x.State == "incomplete" ? "still syncing - read again next time" : x.State == "other vault" ? "belongs to a different vault (left alone)" : "isn't a Hallow Keys outbox (left alone)"), x.State == "incomplete" || x.State == "bad"));
            foreach (var r in rows)
                b.Children.Add(new TextBlock { Text = r.Item1, Foreground = r.Item2 ? B("#F0BE5A") : Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 1, 0, 1) });
        }

        void ShowPhoneSetupAfterPassword()
        {
            var pw = Ask.Password(this, "Set up a phone", "Your master password (your Secret Key is shown next, as a QR code for your phone):");
            if (pw == null) return;
            IsEnabled = false;
            new Thread(() =>
            {
                string err = null, text = null;
                try { using (Vault.Open(KeysSettings.VaultPath, pw)) { } var k = vault.CurrentSecretKey(); if (k == null) err = "This PC doesn't have the Secret Key."; else { text = SecretKey.Format(k); Gcm.Wipe(k); } }
                catch (Exception e) { err = e.Message; }
                finally { Gcm.Wipe(pw); }
                Dispatcher.BeginInvoke(new Action(() => { IsEnabled = true; if (err != null) Toast(err, true); else ShowPhoneSetup(text, null); }));
            }) { IsBackground = true }.Start();
        }
        // the Secret Key for the phone: a QR code (the phone's Scan Secret Key reads it with its camera, or it can be pasted) and the text itself. Never the master password.
        void ShowPhoneSetup(string secretKey, string snapName)
        {
            var w = new Window { Title = "Hallow Keys - Set up a phone", Width = snapName != null && snapName.Contains("narrow") ? 440 : 600, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = IsVisible ? this : null,
                Background = (Brush)FindResource("Bg"), Foreground = (Brush)FindResource("Text"), FontFamily = FontFamily }; Look.Track(w);
            var sp = new StackPanel { Margin = new Thickness(22, 16, 22, 16) };
            sp.Children.Add(new TextBlock { Text = "Set up a phone", FontSize = 17, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(new TextBlock { Text = "Hallow Keys for Android opens this vault from your sync folder, works offline and can send changes back here.", Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) });
            var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var qr = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(8), Padding = new Thickness(6), Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top, Child = new Image { Source = QrImage(secretKey, 5), Width = 170, Height = 170, SnapsToDevicePixels = true } };
            RenderOptions.SetBitmapScalingMode(qr.Child, BitmapScalingMode.NearestNeighbor);
            grid.Children.Add(qr);
            var steps = new StackPanel(); Grid.SetColumn(steps, 1);
            Action<string, string> step = (n, t) => { var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 7), FontSize = 12.5 }; tb.Inlines.Add(new System.Windows.Documents.Run(n + "  ") { FontWeight = FontWeights.SemiBold, Foreground = B(Program.AccentHex) }); tb.Inlines.Add(new System.Windows.Documents.Run(t)); steps.Children.Add(tb); };
            // v2.21: an outbox file waiting for a phone, for cloud apps that only let the phone pick single files (made now if there's none)
            string outbox = null;
            if (Snap.On) outbox = snapName != null ? PhoneOutbox.NameFor(1) : null;
            else if (S.SyncOn && vault != null) { try { outbox = PhoneOutbox.EnsureFree(S.SyncFolder, vault.VaultId); } catch { } TestLog("phone setup outbox: " + (outbox ?? "none")); }
            step("1", "Install Hallow Keys for Android and your cloud service's app (" + SyncFolder.Provider(S.SyncFolder) + ").");
            step("2", "Open it, tap Choose your sync folder and pick the folder this PC syncs to. If your cloud app only shows files (OneDrive, Google Drive), tap Or pick the vault file itself and choose vault.hkvault.");
            step("3", "In Hallow Keys on the phone, tap Scan Secret Key and point its camera at this code - or paste or type the Secret Key below.");
            step("4", "Type your master password on the phone. It is never shown here or put in the code.");
            step("5", outbox != null ? "Picked the vault file? Then tap Pick the outbox file on the phone and choose \"" + outbox + "\" - it's next to vault.hkvault. Your phone's changes reach this PC through it."
                : "To send changes from the phone, turn on sync first (Settings > Sync) - this PC then makes the phone's outbox file in the sync folder.");
            grid.Children.Add(steps);
            sp.Children.Add(grid);
            var block = new StackPanel();
            block.Children.Add(new TextBlock { Text = "SECRET KEY", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Muted, Margin = new Thickness(0, 0, 0, 2) });
            block.Children.Add(new TextBox { Text = secretKey, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = (Brush)FindResource("Text"), Padding = new Thickness(0), TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), FontSize = 17, FontWeight = FontWeights.Bold });
            sp.Children.Add(new Border { Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 10, 16, 10), Margin = new Thickness(0, 12, 0, 0), Child = block });
            sp.Children.Add(new TextBlock { Text = "Only your Secret Key is in the code - on its own it opens nothing. Close this when your phone has it.", Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
            var done = new Button { Content = "Done", Style = St("Accent"), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 90, Margin = new Thickness(0, 12, 0, 0) }; done.Click += (s, e) => w.Close();
            sp.Children.Add(done);
            w.Content = sp; Fit.Pin(w, sp, 1, 1);
            if (Snap.On && snapName != null) { Snap.Save(w, Path.Combine(snapDir, snapName), w.Width, 0); w.Close(); return; }
            if (TestNoShow) { TestLog("phone setup shown: " + (secretKey != null && secretKey.StartsWith("HK-") ? "Secret Key" : "?")); return; }
            Fit.ShowDialog(w);
        }

        // ---- --snap pictures (made-up data only)
        void Snap220(MainWindow w)
        {
            var fakeSk = SecretKey.Format(new byte[] { 1, 35, 69, 103, 137, 171, 205, 239, 254, 220, 186, 152, 118, 84, 50, 16 });   // made up
            var keepOn = w.S.SyncOn; var keepFolder = w.S.SyncFolder; var keepVault = w.vault; var keepState = w.syncState; var keepOk = w.lastSyncOk;
            w.S.SyncOn = true; w.S.SyncFolder = @"C:\Users\you\OneDrive\Hallow Keys"; w.syncState = "synced"; w.lastSyncOk = DateTime.Now.AddMinutes(-1);
            w.vault = Vault.Pretend(keepVault.Data, true);
            var dev = "0f1e2d3c4b5a69788796a5b4c3d2e1f0";
            foreach (var width in new[] { 1060, 980 })
            {
                var sfx = width < 1000 ? "-narrow" : "";
                // no phone yet
                w.vault.Data.PhoneDevices = null; w.snapQuarantined = 0; w.view = "settings"; w.ShowMain(); Snap.Save(w, Path.Combine(snapDir, "v220-settings-phone-none" + sfx + ".png"), width, 1100);
                // a phone that sent changes, one file set aside
                w.vault.Data.PhoneDevices = new List<PhoneDevice> { new PhoneDevice { Id = dev, Name = "Pixel 8", Seq = 14, Count = 14, Applied = DateTime.UtcNow.AddMinutes(-2).Ticks } };
                w.snapQuarantined = 1; w.ShowMain(); Snap.Save(w, Path.Combine(snapDir, "v220-settings-phone" + sfx + ".png"), width, 1100);
                // an item last changed on the phone
                var it = w.vault.Data.Items.FirstOrDefault(i => i.Type == "login");
                if (it != null)
                {
                    var keepSync = it.Sync; it.Sync = new SyncMeta { Vv = dev + ":1", Dev = dev, DevName = "Pixel 8", Time = DateTime.UtcNow.Ticks };
                    w.view = "all"; w.selected = it; w.editing = null; w.ShowMain(); Snap.Save(w, Path.Combine(snapDir, "v220-item-from-phone" + sfx + ".png"), width, 720);
                    it.Sync = keepSync; w.selected = null;
                }
            }
            w.vault.Data.PhoneDevices = null; w.snapQuarantined = 0;
            ShowPhoneSetup(fakeSk, "v220-phone-setup.png");
            ShowPhoneSetup(fakeSk, "v220-phone-setup-narrow.png");
            w.vault = keepVault; w.S.SyncOn = keepOn; w.S.SyncFolder = keepFolder; w.syncState = keepState; w.lastSyncOk = keepOk;
            w.view = "settings"; w.ShowMain();
        }

        // v2.21: Settings > Sync with phones sending through outbox files (and one waiting, one still syncing), and Set up a phone with the outbox step
        void Snap221(MainWindow w)
        {
            var fakeSk = SecretKey.Format(new byte[] { 1, 35, 69, 103, 137, 171, 205, 239, 254, 220, 186, 152, 118, 84, 50, 16 });   // made up
            var keepOn = w.S.SyncOn; var keepFolder = w.S.SyncFolder; var keepVault = w.vault; var keepState = w.syncState; var keepOk = w.lastSyncOk;
            w.S.SyncOn = true; w.S.SyncFolder = @"C:\Users\you\OneDrive\Hallow Keys"; w.syncState = "synced"; w.lastSyncOk = DateTime.Now.AddMinutes(-1);
            w.vault = Vault.Pretend(keepVault.Data, true);
            string d1 = "0f1e2d3c4b5a69788796a5b4c3d2e1f0", d2 = "a1b2c3d4e5f60718293a4b5c6d7e8f90";
            Func<double, long> ms = min => (long)(DateTime.UtcNow.AddMinutes(min) - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            foreach (var width in new[] { 1060, 980 })
            {
                var sfx = width < 1000 ? "-narrow" : "";
                w.vault.Data.PhoneDevices = new List<PhoneDevice> { new PhoneDevice { Id = d1, Name = "Pixel 8", Seq = 14, Count = 14, Applied = DateTime.UtcNow.AddMinutes(-2).Ticks },
                    new PhoneDevice { Id = d2, Name = "Galaxy A54", Seq = 3, Count = 3, Applied = DateTime.UtcNow.AddDays(-1).Ticks } };
                w.snapOutboxes = new List<PhoneOutbox.Status> {
                    new PhoneOutbox.Status { File = PhoneOutbox.NameFor(1), Dev = d1, State = "ok", At = ms(-3), Records = 2, Seqs = new List<long> { 14, 15 } },
                    new PhoneOutbox.Status { File = "Hallow Keys phone outbox (1).hkoutbox", Dev = d1, State = "ok", At = ms(-40), Records = 1, Seqs = new List<long> { 14 } },
                    new PhoneOutbox.Status { File = PhoneOutbox.NameFor(2), State = "waiting", At = ms(-60) },
                    new PhoneOutbox.Status { File = PhoneOutbox.NameFor(3), State = "incomplete" } };
                w.snapQuarantined = 0; w.view = "settings"; w.ShowMain(); Snap.Save(w, Path.Combine(snapDir, "v221-settings-phones" + sfx + ".png"), width, 1100);
                // one phone, all its changes applied, the phone-changes folder (2.20) for the other
                w.snapOutboxes = new List<PhoneOutbox.Status> { new PhoneOutbox.Status { File = PhoneOutbox.NameFor(1), Dev = d1, State = "ok", At = ms(-1), Records = 0 } };
                w.ShowMain(); Snap.Save(w, Path.Combine(snapDir, "v221-settings-phones-done" + sfx + ".png"), width, 1100);
            }
            w.vault.Data.PhoneDevices = null; w.snapOutboxes = null;
            ShowPhoneSetup(fakeSk, "v221-phone-setup.png");
            ShowPhoneSetup(fakeSk, "v221-phone-setup-narrow.png");
            w.vault = keepVault; w.S.SyncOn = keepOn; w.S.SyncFolder = keepFolder; w.syncState = keepState; w.lastSyncOk = keepOk;
            w.view = "settings"; w.ShowMain();
        }
    }
}
