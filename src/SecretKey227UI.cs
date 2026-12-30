// Hallow Keys 2.27 - the window's side of Get a new Secret Key (SecretKey227.cs):
//  - Settings > Security: "Get a new Secret Key" - Keys' own dialog asks for the master password (and, if you like, a new recovery code
//    too); then the new Emergency Kit (Print / Save as PDF, as after any new Secret Key) and the page "Your new Secret Key": the kit,
//    the copies made before that still open with the old key (with "Back up now with the new key" and the older off-PC backups to
//    delete - asked first, listed, for good on a USB drive or NAS), and what your other PCs and your phone will do.
//  - Another PC: when sync finds the folder's copy wrapped with a Secret Key this PC doesn't have, nothing is merged or written; the
//    sidebar says "Your Secret Key changed on another PC - type or scan the new one", Keys asks once (type, paste, or read the QR code
//    from the screen / a copied picture), checks it against the copy's Secret Key id, takes the new key blocks from the folder's copy
//    (opened with the data key) and syncs on. Locked: the lock screen asks for the new key the same way (or opens this PC's copy as it
//    is, if you leave it empty - sync then waits).
//  - A password change, and the new password after the recovery code, take the folder's newer key blocks first (Vault.PullKeysFrom),
//    so they never write a wrap with a retired Secret Key.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowKeys
{
    public partial class MainWindow
    {
        bool syncNeedKey, needKeyAsked, askingNewKey;   // the sync folder's copy wants a newer Secret Key (asked once per unlock; the sidebar keeps saying it)
        Vault.Rotated lastRotation;                     // this session's new Secret Key (for the page; never the key itself)

        // ---- Settings > Security: the button
        void SecurityButtons(WrapPanel row)
        {
            var nk = new Button { Content = "Get a new Secret Key", Style = St("Btn"), Margin = new Thickness(0, 0, 8, 6), IsEnabled = vault != null && vault.UsesSecretKey,
                ToolTip = vault != null && vault.UsesSecretKey ? "If someone may have seen your Secret Key (a photo, a screen share): a new one locks your vault, the old one stops opening it" : "Upgrade the protection first (Settings > Sync) - this vault has no Secret Key yet" };
            nk.Click += (s, e) => GetNewSecretKey();
            row.Children.Add(nk);
        }
        void SecurityAfter(StackPanel card)
        {
            DateTime t;
            if (!DateTime.TryParse(S.SecretKeyChangedAt, out t) || (DateTime.Now - t).TotalDays > 60) return;
            var l = new Button { Content = "Your new Secret Key (" + t.ToString("d MMM") + "): backups, other PCs, your phone", Style = St("Ghost"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-8, 0, 0, 0) };
            l.Click += (s, e) => { view = "newsk"; selected = null; editing = null; ShowMain(); };
            card.Children.Add(l);
        }

        // ---- the question: master password (+ a new recovery code too?)
        KeysDialog RotateDialog(out PasswordBox pb, out CheckBox cb, out TextBlock note)
        {
            var d = Dlg.Make("Get a new Secret Key?",
                "Do this if someone may have seen your Secret Key - in a photo, on a screen share. Hallow Keys makes a new one and locks your vault with it: the old one stops opening your vault, on this PC and in your sync folder. Your items, your master password and Windows Hello stay the same, and your recovery code keeps working.",
                null, "question", new DlgButton("Get a new Secret Key", "accent"), new DlgButton("Cancel", "plain"));
            d.CancelIndex = 1; d.FocusIndex = 1; d.EnterIndex = 0;
            var sp = new StackPanel { Tag = "rotate-extra" };
            sp.Children.Add(new TextBlock { Text = "Master password", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            pb = new PasswordBox { Style = St("Pwd"), Tag = "rotate-password" }; sp.Children.Add(pb);
            cb = new SwitchBox { Content = new TextBlock { Text = "Also make a new recovery code (if the photo showed your whole Emergency Kit)", TextWrapping = TextWrapping.Wrap }, IsChecked = false, Style = St("Switch"), Margin = new Thickness(0, 10, 0, 0), Tag = "rotate-newcode" };
            sp.Children.Add(cb);
            note = new TextBlock { Foreground = B("#F0BE5A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Tag = "rotate-note" }; sp.Children.Add(note);
            sp.Children.Add(new TextBlock { Text = "A copy of your vault as it is now is kept on this PC first. Next you print the new Emergency Kit.", Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
            d.Extra = sp; d.FirstFocus = pb;
            return d;
        }
        void GetNewSecretKey()
        {
            if (vault == null) return;
            if (!vault.UsesSecretKey) { Toast("This vault has no Secret Key yet - upgrade its protection in Settings > Sync first.", true); return; }
            if (syncNeedKey) { Toast("Your Secret Key was already changed on another PC - type the new one first (the sync line at the bottom right).", true); AskNewSecretKey(); return; }
            PasswordBox pb; CheckBox cb; TextBlock note; var d = RotateDialog(out pb, out cb, out note);
            while (true)
            {
                if (Dlg.Show(this, d) != 0) { pb.Clear(); return; }
                if (pb.SecurePassword.Length > 0) break;
                note.Text = "Type your master password."; d.Result = -1;
            }
            var pw = Bytes(pb); pb.Clear();
            RotateNow(pw, cb.IsChecked == true, null);
        }
        // the work, off the window's thread; done(error or null) for the tests
        void RotateNow(byte[] pw, bool newCode, Action<string> done)
        {
            if (vault == null || vaultBusy) { Gcm.Wipe(pw); if (done != null) done("error busy"); return; }
            IsEnabled = false; vaultBusy = true; Toast("Making your new Secret Key...");
            var v = vault; var folder = S.SyncOn ? S.SyncFolder : null;
            new Thread(() =>
            {
                Vault.Rotated r = null; string err = null;
                try
                {
                    if (!string.IsNullOrEmpty(folder)) v.PullKeysFrom(folder);   // a password change from another PC first (the newest wrap is the one replaced)
                    r = v.RotateSecretKey(pw, newCode);
                }
                catch (Exception e) { err = e.Message; }
                finally { Gcm.Wipe(pw); }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    IsEnabled = true; vaultBusy = false;
                    if (err != null) { TestLog("secret key: not changed - " + err); Toast(err, true); if (done != null) done("error " + err); return; }
                    lastRotation = r; S.SecretKeyChangedAt = r.When.ToString("o"); S.Save();
                    saveSeq++; WriteStatus(); AfterSave(); SafetyChanged(); if (S.SyncOn) SyncSoon(300);
                    TestLog("secret key: rotated" + (r.RecoveryCode != null ? " with a new recovery code" : "") + (r.Warning != null ? " (warning: " + r.Warning + ")" : ""));
                    var text = SecretKey.Format(r.NewKey); Gcm.Wipe(r.NewKey); r.NewKey = null;
                    var code = r.RecoveryCode; r.RecoveryCode = null;
                    view = "newsk"; selected = null; editing = null; ShowMain();
                    if (done != null) done(null);
                    ShowEmergencyKit(code, text, "rotated");
                    text = null; code = null;
                    if (vault != null && view == "newsk") ShowMain();   // printed: the page's kit step shows it
                }));
            }) { IsBackground = true, Name = "new secret key" }.Start();
        }

        // ---- the page after it: the kit, the copies made before, the other PCs and the phone
        UIElement NewKeyPage()
        {
            DateTime when; var has = DateTime.TryParse(S.SecretKeyChangedAt, out when);
            ScrollViewer sv; var sp = Page("Your new Secret Key", (has ? "Made " + when.ToString("d MMMM yyyy, HH:mm") + ". " : "") + "The old one no longer opens your vault - on this PC or in your sync folder.", out sv);
            var st = SafetyNow();
            // 1. the kit
            var c1 = Step(sp, st.Kit, "1. Print the new Emergency Kit", st.Kit ? "Printed or saved. Destroy the old kit - a newer kit replaces older ones." : "Print it (or save it as a PDF on a USB stick) and keep it somewhere safe and offline. Then destroy the old kit, and delete any photo of it.");
            var r1 = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var pk = new Button { Content = "Print or save as PDF", Style = St(st.Kit ? "Btn" : "Accent"), Margin = new Thickness(0, 0, 8, 6) }; pk.Click += (s, e) => ShowKitAfterPassword(); r1.Children.Add(pk);
            c1.Children.Add(r1);
            // 2. copies made before
            NewKeyCopies(sp, !st.Kit);
            // 3. the other PCs and the phone
            var c3 = Step(sp, true, "3. Your other PCs and your phone", "Each one asks for the new Secret Key the next time it syncs (\"Your Secret Key changed on another PC - type or scan the new one\"): type it from the new kit, or scan it on the phone. Until then they keep working with the copy they have, and nothing is merged or sent.");
            c3.Children.Add(new TextBlock { Text = "Hallow Keys 2.26 or older (on a PC you haven't updated) takes the new key by itself while it's unlocked. Your phone needs Hallow Keys for Android 1.10 to ask - an older one says the Secret Key isn't the one for this vault; scan the new one there.", Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
            var done = new Button { Content = "Done", Style = St("Btn"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 10) };
            done.Click += (s, e) => { view = "settings"; ShowMain(); }; sp.Children.Add(done);
            return sv;
        }
        // snap: made-up copies instead of the real places
        List<SecretKeyChange.Copy> snapOldCopies, snapLocalCopies; string snapCopiesWhere;
        void NewKeyCopies(StackPanel sp, bool kitFirst)
        {
            string where; bool reach; List<SecretKeyChange.Copy> off, local;
            if (Snap.On && snapOldCopies != null) { off = snapOldCopies; local = snapLocalCopies ?? new List<SecretKeyChange.Copy>(); where = snapCopiesWhere; reach = true; }
            else
            {
                var sk = vault != null ? vault.SecretKeyId : null; var id = vault != null ? vault.VaultId : null;
                off = SecretKeyChange.OffsiteCopies(S, id, sk, out where, out reach); local = SecretKeyChange.LocalCopies(S, id, sk);
            }
            int oldOff = off.Count(c => c.OldKey), newOff = off.Count(c => !c.OldKey), oldLocal = local.Count(c => c.OldKey);
            bool setUp = !string.IsNullOrEmpty(S.OffsiteKind) || (Snap.On && snapOldCopies != null);
            var c2 = Step(sp, setUp && newOff > 0, "2. Copies made before still open with the old key",
                "Anything copied before now still opens with your old Secret Key and your master password (or your recovery code): off-PC backups, the automatic backups on this PC, the snapshots in the versions folder, the copy kept just now, and older versions your cloud keeps (OneDrive's version history). Your master password still protects them - if you think it was seen too, change it as well (Settings > Security).");
            Func<string, TextBlock> line = t => new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            if (!setUp)
            {
                c2.Children.Add(line("No off-PC backup is set up. A backup made now - on a USB drive or a NAS - has the new key."));
                var go = new Button { Content = "Set up an off-PC backup", Style = St(kitFirst ? "Btn" : "Accent"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
                go.Click += (s, e) => { view = "safety"; ShowMain(); }; c2.Children.Add(go);
            }
            else if (!reach) c2.Children.Add(line("Your off-PC backup (" + where + ") can't be reached right now - plug in the drive (or wait for the NAS), then come back here."));
            else
            {
                c2.Children.Add(line("Off-PC backup, " + where + ": " + Count(newOff, "copy") + " with the new key, " + Count(oldOff, "copy") + " with the old one."));
                var r2 = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                var now = new Button { Content = "Back up now with the new key", Style = St(newOff == 0 && !kitFirst ? "Accent" : "Btn"), Margin = new Thickness(0, 0, 8, 6), Tag = "backup-new-key" };
                now.Click += (s, e) => { now.IsEnabled = false; OffsiteSoon("force", r => { if (r != null && r.Error != null) Toast("Back up didn't work: " + r.Error, true); else if (r != null && (r.Wrote || r.Confirmed)) Toast("Backed up with the new key."); if (vault != null && view == "newsk") ShowMain(); }); };
                r2.Children.Add(now);
                if (oldOff > 0)
                {
                    var del = new Button { Content = "Delete the older backups...", Style = St("Btn"), Margin = new Thickness(0, 0, 8, 6), IsEnabled = newOff > 0,
                        ToolTip = newOff > 0 ? "Lists the copies with the old key - asked first" : "Back up with the new key first - then the older ones can go" };
                    del.Click += (s, e) => DeleteOldBackups();
                    r2.Children.Add(del);
                }
                c2.Children.Add(r2);
                if (oldOff > 0 && newOff == 0) c2.Children.Add(new TextBlock { Text = "Back up with the new key first - then the older ones can go.", Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap });
            }
            if (oldLocal > 0) c2.Children.Add(new TextBlock { Text = Count(oldLocal, "automatic backup") + " on this PC still " + (oldLocal == 1 ? "has" : "have") + " the old key - newer ones replace them as you keep using Hallow Keys (the newest " + S.AutoBackupKeep + " are kept).", Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        }
        static string Count(int n, string what) { return n + " " + (n == 1 ? what : what.EndsWith("copy") ? what.Substring(0, what.Length - 1) + "ies" : what + "s"); }

        // the older off-PC backups: listed, asked first (for good on a USB drive or NAS), only with a copy with the new key there
        void DeleteOldBackups()
        {
            if (vault == null) return;
            string where; bool reach; var all = SecretKeyChange.OffsiteCopies(S, vault.VaultId, vault.SecretKeyId, out where, out reach);
            var old = all.Where(c => c.OldKey).ToList();
            if (!reach || old.Count == 0) { Toast(reach ? "There are no older backups there." : "The off-PC backup can't be reached right now.", !reach); return; }
            if (!all.Any(c => !c.OldKey)) { Toast("Back up with the new key first - then the older ones can go.", true); return; }
            bool forGood = S.OffsiteKind != "folder" || old.Any(c => c.Path.StartsWith(@"\\"));   // a USB drive or a network folder has no Recycle Bin
            var d = Dlg.Make("Delete " + Count(old.Count, "older backup") + "?",
                "These copies open with your old Secret Key and your master password (or your recovery code). Your newest backup, made with the new key, stays. " + (forGood ? "They're deleted for good - a USB drive or a network folder has no Recycle Bin." : "They go to the Recycle Bin."),
                string.Join("\n", old.Select(c => Path.GetFileName(c.Path) + "   (" + c.When.ToString("d MMM yyyy, HH:mm") + ")")), forGood ? "danger" : "warning",
                new DlgButton(forGood ? "Delete for good" : "Move to the Recycle Bin", forGood ? "danger" : "accent"), new DlgButton("Keep them", "plain"));
            d.CancelIndex = 1; d.FocusIndex = 1;
            if (Dlg.Show(this, d) != 0) return;
            string err; var n = SecretKeyChange.DeleteOld(S, vault.VaultId, vault.SecretKeyId, old.Select(c => c.Path), out err);
            TestLog("secret key: deleted " + n + " older backups" + (err != null ? " (" + err + ")" : ""));
            if (err != null) Toast(err, true); else Toast(Count(n, "older backup") + (forGood ? " deleted." : " moved to the Recycle Bin."));
            ShowMain();
        }

        // ---- another PC changed it: type (or scan) the new one
        void AskNewSecretKey()
        {
            if (vault == null || askingNewKey) return;
            var wants = SecretKeyChange.FolderWants(S.SyncFolder, vault.VaultId, vault.SecretKeyId, vault.MasterTime);
            if (wants == null) { syncNeedKey = false; UpdateSyncLine(); SyncSoon(200); return; }
            askingNewKey = true;
            try
            {
                TextBox tb; TextBlock note; var d = NewKeyDialog(out tb, out note);
                while (true)
                {
                    if (Dlg.Show(this, d) != 0 || vault == null) { TestLog("secret key: asked, later"); return; }
                    var err = UseNewSecretKey(tb.Text);
                    if (err == null) return;
                    note.Text = err; note.Foreground = B("#F0BE5A"); d.Result = -1;
                }
            }
            finally { askingNewKey = false; }
        }
        KeysDialog NewKeyDialog(out TextBox tb, out TextBlock note)
        {
            var d = Dlg.Make("Your Secret Key changed on another PC", "Type or scan the new one - it's on the new Emergency Kit printed where it was changed. Until then this PC keeps working with the copy it has, and sync waits: nothing is merged or sent.",
                null, "question", new DlgButton("Use the new Secret Key", "accent"), new DlgButton("Later", "plain"));
            d.CancelIndex = 1; d.FocusIndex = 1; d.EnterIndex = 0;
            var sp = new StackPanel { Tag = "newkey-extra" };
            var box = SecretKeyBox(); tb = box.Item1; tb.Tag = "newkey-box"; note = box.Item2;
            sp.Children.Add(new TextBlock { Text = "New Secret Key", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            sp.Children.Add(tb); sp.Children.Add(note);
            sp.Children.Add(ScanKeyRow(tb, note));
            d.Extra = sp; d.FirstFocus = tb;
            return d;
        }
        // "scan": a Secret Key QR code on the screen (Set up a phone on the other PC shows one) or in a copied picture - read on this PC, nothing kept
        UIElement ScanKeyRow(TextBox t, TextBlock n2)
        {
            var row = new WrapPanel { Margin = new Thickness(-8, 6, 0, 0) };
            Func<string, string, Button> btn = (icon, text) =>
            {
                var b = new Button { Style = St("Ghost"), Padding = new Thickness(8, 4, 10, 4), Margin = new Thickness(0, 0, 4, 0) };
                var c = new StackPanel { Orientation = Orientation.Horizontal };
                var ic = Icons.Make(icon, 12, Muted); ic.Margin = new Thickness(0, 0, 6, 0); c.Children.Add(ic); c.Children.Add(new TextBlock { Text = text, FontSize = 12 });
                b.Content = c; row.Children.Add(b); return b;
            };
            var scr = btn("expand", "Scan QR from screen"); scr.ToolTip = "Reads a Secret Key QR code showing on your screen (Set up a phone on the other PC shows one)";
            var clip = btn("clipboard", "Use a copied QR picture"); clip.ToolTip = "Reads a Secret Key QR code from a picture you copied";
            Action<GrayImage> read = g =>
            {
                var found = g == null ? null : QrRead.Read(g).Select(x => { string e; var k = SecretKey.Parse(x, out e); if (k == null) return null; var f = SecretKey.Format(k); Gcm.Wipe(k); return f; }).FirstOrDefault(x => x != null);
                if (found != null) { t.Text = found; n2.Text = "Read the Secret Key from the QR code."; n2.Foreground = B("#6ED28C"); }
                else { n2.Text = g == null ? "There's no picture to read - show the QR code on the screen, or copy it first." : "No Secret Key QR code there."; n2.Foreground = B("#F0BE5A"); }
            };
            scr.Click += (s, e) => read(GrabScreen());
            clip.Click += (s, e) => read(ClipboardPicture());
            return row;
        }
        bool lockSkOptional;   // the lock screen's Secret Key box may stay empty (changed on another PC: this PC's copy opens as it is)
        // the typed key: checked against the folder's copy (its Secret Key id), kept on this PC, and the folder's new key blocks taken at once
        // (so this PC's own vault file opens with it straight away); then sync goes on. null = done, else what's wrong (nothing changed).
        string UseNewSecretKey(string typed)
        {
            if (vault == null) return "Unlock first.";
            var wants = SecretKeyChange.FolderWants(S.SyncFolder, vault.VaultId, vault.SecretKeyId, vault.MasterTime);
            if (wants == null) { syncNeedKey = false; UpdateSyncLine(); SyncSoon(200); return null; }
            byte[] key; var err = SecretKeyChange.Check(typed, wants, out key);
            if (err != null) { TestLog("secret key: typed one refused"); return err; }
            var old = vault.CurrentSecretKey();
            try
            {
                SecretKey.Store(vault.VaultId, key);
                if (!vault.PullKeysFrom(S.SyncFolder) || !vault.SecretKeyId.SequenceEqual(SecretKey.Id(key)))
                {
                    if (old != null) SecretKey.Store(vault.VaultId, old);   // as it was
                    TestLog("secret key: folder copy couldn't be read");
                    return "The vault in your sync folder can't be read right now (is " + SyncFolder.Provider(S.SyncFolder) + " still copying it?) - try again in a moment.";
                }
                vault.Save(); saveSeq++;
            }
            catch (Exception e) { if (old != null) try { SecretKey.Store(vault.VaultId, old); } catch { } return "Couldn't keep it: " + e.Message; }
            finally { Gcm.Wipe(key); Gcm.Wipe(old); }
            syncNeedKey = false; needKeyAsked = false;
            TestLog("secret key: new one kept"); WriteStatus(); AfterSave(); SafetyChanged();
            Toast("This PC uses your new Secret Key now - syncing."); SyncSoon(200); UpdateSyncLine();
            return null;
        }
        // after a sync round (the window's thread)
        void AfterSync227(SyncResult res)
        {
            if (res.Merge.RetiredRefused)
            {
                TestLog("sync: a key change with an old Secret Key was refused");
                Toast("A password change made with your old Secret Key wasn't kept (the Secret Key was changed since). Your master password is the one you had when the new Secret Key was made - change it again here if you like.", true);
            }
            if (res.NeedKey)
            {
                syncNeedKey = true; TestLog("sync: needs the new secret key");
                if (!needKeyAsked) { needKeyAsked = true; Dispatcher.BeginInvoke(new Action(AskNewSecretKey)); }
            }
            else if (res.State == "synced") syncNeedKey = false;
        }
        // the lock screen: does the sync folder's copy want a Secret Key this PC doesn't have? (this PC's own copy opens with the old one)
        bool LockKeyChanged()
        {
            if (Snap.On) return snapKeyChanged;
            try
            {
                if (!S.SyncOn || string.IsNullOrEmpty(S.SyncFolder) || !File.Exists(KeysSettings.VaultPath)) return false;
                var h = Vault.PeekHeader(Vault.ReadFile(KeysSettings.VaultPath));
                if (h == null || !h.UsesSecretKey) return false;
                // the sync folder may be a NAS that's offline (Windows can take half a minute to say so): looked at for 1.5 s at most
                bool wants = false; var folder = S.SyncFolder;
                var th = new Thread(() => { wants = SecretKeyChange.FolderWants(folder, h.VaultId, h.SecretKeyId, h.MasterTime) != null; }) { IsBackground = true };
                th.Start(); return th.Join(1500) && wants;
            }
            catch { return false; }
        }
        bool snapKeyChanged;

        // ---- developer tests only (inside HALLOW_KEYS_TESTDIR): the same steps as the window, without anything on the screen
        string SecretKeyTestCmd(string cmd, string arg)
        {
            if (KeysSettings.TestDir == null) return "error unknown command";
            var a = arg.Split('\t');
            switch (cmd)
            {
                case "sktest-state":
                    {
                        Vault h = null; try { h = Vault.PeekHeader(Vault.ReadFile(KeysSettings.VaultPath)); } catch { }
                        Vault f = null; try { if (S.SyncFolder.Length > 0) f = Vault.PeekHeader(Vault.ReadFile(SyncFolder.MainPath(S.SyncFolder))); } catch { }
                        Func<byte[], string> hx = b => b == null ? null : BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
                        return "ok " + Family.Json(new Dictionary<string, object> { { "locked", vault == null }, { "view", view },
                            { "skId", vault != null ? hx(vault.SecretKeyId) : null }, { "fileSkId", h != null ? hx(h.SecretKeyId) : null }, { "folderSkId", f != null ? hx(f.SecretKeyId) : null },
                            { "retired", vault != null && vault.Data.RetiredSecretKeys != null ? vault.Data.RetiredSecretKeys.ToList() : new List<string>() },
                            { "needKey", syncNeedKey }, { "syncState", syncState }, { "syncText", vault == null ? "" : SyncText() }, { "lockAsks", vault == null && LockNeedsSecretKey() }, { "lockChanged", vault == null && LockKeyChanged() },
                            { "changedAt", S.SecretKeyChangedAt ?? "" }, { "kitStep", SafetyNow().Kit }, { "items", vault != null ? vault.Data.Items.Count : -1 } });
                    }
                case "sktest-rotate":   // <master password>\t<1 = also a new recovery code>
                    {
                        if (vault == null) return "error locked";
                        if (syncNeedKey) return "error the Secret Key was already changed on another PC";
                        RotateNow(System.Text.Encoding.UTF8.GetBytes(a[0]), a.Length > 1 && a[1] == "1", null);
                        return "ok started";
                    }
                case "sktest-dialog":   // the real dialog, answered by the test: <master password>\t<1 = new recovery code>\t<button 0/1>
                    {
                        if (vault == null) return "error locked";
                        var keep = Dlg.Answer; string seen = null;
                        Dlg.Answer = dd =>
                        {
                            seen = dd.Title + " | " + dd.Message + " | " + string.Join("/", dd.Buttons.Select(b => b.Label));
                            var pbx = Find<PasswordBox>(dd.Extra, "rotate-password"); var cbx = Find<CheckBox>(dd.Extra, "rotate-newcode");
                            if (pbx != null) pbx.Password = a[0]; if (cbx != null) cbx.IsChecked = a.Length > 1 && a[1] == "1";
                            return a.Length > 2 ? int.Parse(a[2]) : 0;
                        };
                        try { GetNewSecretKey(); } finally { Dlg.Answer = keep; }
                        return "ok " + Family.Json(new Dictionary<string, object> { { "dialog", seen } });
                    }
                case "sktest-type":     // the other PC: the typed (or scanned) key
                    {
                        if (vault == null) return "error locked";
                        var err = UseNewSecretKey(arg);
                        return err == null ? "ok" : "error " + err;
                    }
                case "sktest-ask":      // the other PC's dialog, answered by the test: <key>\t<button 0/1>
                    {
                        if (vault == null) return "error locked";
                        var keep = Dlg.Answer; string seen = null; int asked = 0;
                        Dlg.Answer = dd =>
                        {
                            asked++; seen = dd.Title + " | " + dd.Message + " | " + string.Join("/", dd.Buttons.Select(b => b.Label));
                            var tbx = Find<TextBox>(dd.Extra, "newkey-box"); if (tbx != null) tbx.Text = asked == 1 ? a[0] : "";
                            return asked > 1 ? 1 : a.Length > 1 ? int.Parse(a[1]) : 0;   // a refused key asks again: the test says Later then
                        };
                        try { AskNewSecretKey(); } finally { Dlg.Answer = keep; }
                        return "ok " + Family.Json(new Dictionary<string, object> { { "dialog", seen }, { "asked", asked } });
                    }
                case "sktest-copies":
                    {
                        if (vault == null) return "error locked";
                        string where; bool reach; var off = SecretKeyChange.OffsiteCopies(S, vault.VaultId, vault.SecretKeyId, out where, out reach); var local = SecretKeyChange.LocalCopies(S, vault.VaultId, vault.SecretKeyId);
                        return "ok " + Family.Json(new Dictionary<string, object> { { "reachable", reach }, { "offOld", off.Count(c => c.OldKey) }, { "offNew", off.Count(c => !c.OldKey) }, { "localOld", local.Count(c => c.OldKey) }, { "localNew", local.Count(c => !c.OldKey) },
                            { "page", PageText(NewKeyPage()) } });
                    }
                case "sktest-deleteold":   // the real dialog, answered by the test: <button 0/1>
                    {
                        if (vault == null) return "error locked";
                        var keep = Dlg.Answer; string seen = null;
                        Dlg.Answer = dd => { seen = dd.Title + " | " + dd.Message + " | " + dd.Details + " | " + string.Join("/", dd.Buttons.Select(b => b.Label + ":" + b.Kind)); return int.Parse(arg.Length > 0 ? arg : "1"); };
                        try { DeleteOldBackups(); } finally { Dlg.Answer = keep; }
                        return "ok " + Family.Json(new Dictionary<string, object> { { "dialog", seen } });
                    }
                case "sktest-settings":
                    {
                        if (vault == null) return "error locked";
                        return "ok " + Family.Json(new Dictionary<string, object> { { "text", PageText(SettingsPage()) } });
                    }
                case "sktest-unlock":   // the lock screen: <master password>\t<Secret Key or empty> through the same path as Unlock (OpenForUnlock)
                    {
                        if (vault != null) return "error unlocked";
                        byte[] sk = null;
                        if (a.Length > 1 && a[1].Trim().Length > 0) { string e1; sk = SecretKey.Parse(a[1], out e1); if (sk == null) return "error " + e1; }
                        else if (LockNeedsSecretKey()) return "error the Secret Key is needed";
                        var b = System.Text.Encoding.UTF8.GetBytes(a[0]);
                        try { var v = OpenForUnlock(b, sk); if (sk != null) SecretKey.Store(v.VaultId, sk); OpenedWithPassword(v); return "ok"; }
                        catch (Exception e) { return "error " + e.Message; }
                        finally { Gcm.Wipe(b); Gcm.Wipe(sk); }
                    }
                case "sktest-lock": Lock("Locked."); return "ok";
                case "sktest-changepw":   // <current>\t<new>: the password change (with the folder's newer key blocks taken first)
                    {
                        if (vault == null) return "error locked";
                        if (a.Length < 2) return "error current and new";
                        try
                        {
                            using (Vault.Open(KeysSettings.VaultPath, System.Text.Encoding.UTF8.GetBytes(a[0]))) { }
                            if (S.SyncOn) vault.PullKeysFrom(S.SyncFolder);
                            vault.ChangePassword(System.Text.Encoding.UTF8.GetBytes(a[1])); saveSeq++; WriteStatus(); SyncSoon(300);
                            return "ok";
                        }
                        catch (Exception e) { return "error " + e.Message; }
                    }
            }
            return "error unknown command";
        }
        static T Find<T>(DependencyObject root, string tag) where T : FrameworkElement
        {
            if (root == null) return null;
            var fe = root as T; if (fe != null && (tag == null || tag.Equals(fe.Tag))) return fe;
            foreach (var c in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()) { var r = Find<T>(c, tag); if (r != null) return r; }
            return null;
        }
        // every text on a page, in order (buttons as [label]) - for the tests
        static string PageText(object root)
        {
            var sb = new System.Text.StringBuilder();
            Action<object> walk = null;
            walk = o =>
            {
                var t = o as TextBlock; if (t != null) { var s = t.Text; if (string.IsNullOrEmpty(s)) s = string.Concat(t.Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text)); sb.Append(s).Append(" | "); return; }
                var b = o as Button; if (b != null && b.Content is string) { sb.Append("[").Append((string)b.Content).Append(b.IsEnabled ? "" : " (off)").Append("] | "); return; }
                var d = o as DependencyObject; if (d == null) return;
                foreach (var c in LogicalTreeHelper.GetChildren(d)) walk(c);
            };
            walk(root);
            return sb.ToString();
        }

        // ---- developer snapshots (made-up data only): Settings > Security, the question, the kit, the page, the other PC's question and lock screen
        void Snap227(MainWindow unused)
        {
            var dir = snapDir; var keep = Dlg.Answer;
            KeysDialog got = null; Dlg.Answer = dd => { got = dd; return -1; };
            var fakeSk = SecretKey.Format(new byte[] { 9, 81, 7, 200, 13, 66, 150, 3, 77, 240, 18, 99, 5, 170, 42, 11 });   // made up
            Func<string, string> at = n => Path.Combine(dir, n + ".png");
            try
            {
                foreach (var width in new[] { 1180, 980 })
                {
                    var sfx = width < 1000 ? "-narrow" : "";
                    var w = new MainWindow(false, true); w.vault = Vault.Pretend(FakeData(), true);
                    w.S.SyncOn = true; w.S.SyncFolder = @"C:\Users\you\OneDrive\Hallow Keys"; w.syncState = "synced"; w.lastSyncOk = DateTime.Now.AddMinutes(-2);
                    w.S.SafetySnoozeUntil = DateTime.Now.AddDays(7).ToString("o"); w.S.OrganizeCardUntil = DateTime.Now.AddDays(7).ToString("o"); w.S.SecretKeyChangedAt = DateTime.Now.AddMinutes(-3).ToString("o");
                    // Settings > Security
                    var sec = new StackPanel(); w.SecurityCardInto(sec);
                    var host = new MainWindow(false, true); host.Content = new Border { Padding = new Thickness(16), Child = sec };
                    Snap.Save(host, at("v227-settings-security" + sfx), width < 1000 ? 460 : 760, 0); host.Content = null; host.Close();
                    // the question
                    w.view = "settings"; w.ShowMain(); got = null; w.GetNewSecretKey(); SnapDialog(w, got, at("v227-rotate-ask" + sfx), width, 760);
                    // the page: an off-PC backup with old copies, one with the new key
                    w.S.OffsiteKind = "usb"; w.S.OffsiteOn = true; w.snapCopiesWhere = "USB drive \"BACKUP\" (E:)";
                    var t0 = DateTime.Now;
                    w.snapOldCopies = new List<SecretKeyChange.Copy> { new SecretKeyChange.Copy { Path = "a", When = t0.AddMinutes(-1), OldKey = false }, new SecretKeyChange.Copy { Path = "b", When = t0.AddDays(-2), OldKey = true }, new SecretKeyChange.Copy { Path = "c", When = t0.AddDays(-9), OldKey = true } };
                    w.snapLocalCopies = new List<SecretKeyChange.Copy> { new SecretKeyChange.Copy { Path = "d", When = t0.AddDays(-1), OldKey = true } };
                    w.view = "newsk"; w.ShowMain(); Snap.Save(w, at("v227-new-key-page" + sfx), width, 1150);
                    // ... before a backup with the new key
                    w.snapOldCopies = w.snapOldCopies.Where(c => c.OldKey).ToList(); w.ShowMain(); Snap.Save(w, at("v227-new-key-page-backup-first" + sfx), width, 1150);
                    // ... no off-PC backup set up
                    w.S.OffsiteKind = ""; w.snapOldCopies = null; w.ShowMain(); Snap.Save(w, at("v227-new-key-page-no-offsite" + sfx), width, 1150);
                    // delete the older backups: the question (listed, for good)
                    var dd = Dlg.Make("Delete 2 older backups?", "These copies open with your old Secret Key and your master password (or your recovery code). Your newest backup, made with the new key, stays. They're deleted for good - a USB drive or a network folder has no Recycle Bin.",
                        "Hallow Keys backup 2026-11-29 101500 1a2b3c4d.hkbackup   (29 Nov 2026, 10:15)\nHallow Keys backup 2026-11-22 093000 1a2b3c4d.hkbackup   (22 Nov 2026, 09:30)", "danger", new DlgButton("Delete for good", "danger"), new DlgButton("Keep them", "plain"));
                    dd.CancelIndex = 1; dd.FocusIndex = 1; Dlg.Build(dd); SnapDialog(w, dd, at("v227-delete-old" + sfx), width, 760);
                    // another PC: the sidebar line and the question
                    w.view = "all"; w.syncNeedKey = true; w.syncState = "waiting"; w.syncMsg = SecretKeyChange.Words; w.ShowMain(); Snap.Save(w, at("v227-other-pc-sidebar" + sfx), width, 760);
                    TextBox tb; TextBlock note; var nd = w.NewKeyDialog(out tb, out note); Dlg.Build(nd); SnapDialog(w, nd, at("v227-other-pc-ask" + sfx), width, 760);
                    tb.Text = "HK-ABCDEF-GHJKLM"; SnapDialog(w, nd, at("v227-other-pc-ask-typing" + sfx), width, 760);
                    tb.Text = fakeSk; note.Text = "That isn't your new Secret Key - use the one on the Emergency Kit printed when it was changed (a newer kit replaces older ones)."; note.Foreground = B("#F0BE5A");
                    SnapDialog(w, nd, at("v227-other-pc-ask-wrong" + sfx), width, 760);
                    // the lock screen of the other PC
                    var l = new MainWindow(false, true); l.snapVaultExists = true; l.snapKeyChanged = true; l.S.SyncOn = true; l.ShowLock(); Snap.Save(l, at("v227-lock-key-changed" + sfx), width, 760); l.Close();
                    w.Close();
                }
                // the new Emergency Kit (as after any new Secret Key), with and without a new recovery code
                var k = new MainWindow(false, true); k.vault = Vault.Pretend(FakeData(), true); k.S.SyncFolder = @"C:\Users\you\OneDrive\Hallow Keys";
                k.ShowEmergencyKit(null, fakeSk, "rotated");
                var keepDir = snapDir; snapDir = Path.Combine(dir, "with-new-code"); k.ShowEmergencyKit("ABCD-EFGH-JKLM-NPQR-STUV-WXYZ-2345-6789", fakeSk, "rotated"); snapDir = keepDir;
                k.Close();
            }
            finally { Dlg.Answer = keep; }
        }
    }
}
