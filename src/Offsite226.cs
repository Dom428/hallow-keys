// Hallow Keys 2.26 - "What if I lose OneDrive?":
//  - the off-PC backup: a USB drive (known by its volume serial number, so the same stick is recognised whatever letter Windows gives it),
//    a NAS / network folder, or any folder. Whenever it's reachable (a USB drive plugged in, the NAS online) Keys writes a dated copy of the
//    vault file exactly as it's encrypted on this PC (the same master password + Secret Key - or the recovery code - open it; never a
//    readable export), reads it back, checks it (with the open vault's key it must decrypt; while locked the header and every byte must
//    match), keeps the newest N (10) of this vault there and remembers the last success. 30 days without one: "due".
//    status.json "offsite" (numbers, times and fixed words only - never a path, share, drive label or file name):
//      { "on", "kind": usb|nas|folder|null, "last", "state": ok|due|failed|waiting|off, "syncOnly" }
//  - moving sync: copies the sync folder's files (vault.hkvault, the phones' outbox files, the .hkupdate file, phone-changes and
//    hallow-keys-android) into a new folder, checks every copy, then switches. The old folder is never changed or emptied.
//  - restoring a backup as this PC's vault (a new PC, or after losing everything): master password + Secret Key, or the recovery code.
//  - the Emergency Kit as a PDF (a picture of exactly what prints), with a warning when it would land in OneDrive or another cloud folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowKeys
{
    public static class Offsite
    {
        public const string Sub = "Hallow Keys backups";
        public const int DueDays = 30;
        public static readonly int[] KeepChoices = { 5, 10, 20, 30 };

        // ---- drives: USB sticks and USB disks (removable, or a fixed disk on the USB / SD bus)
        public class Drive { public string Root = "", Serial = "", Label = ""; public long Size; }
        public static Func<List<Drive>> TestDrives;   // developer tests and --snap only (a test folder): stand-ins - the real drives are never looked at
        public static List<Drive> Drives()
        {
            if (KeysSettings.TestDir != null || Snap.On) { try { return TestDrives != null ? TestDrives() ?? new List<Drive>() : new List<Drive>(); } catch { return new List<Drive>(); } }
            var o = new List<Drive>();
            try
            {
                var sys = Path.GetPathRoot(Environment.SystemDirectory);
                foreach (var d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (!d.IsReady || string.Equals(d.Name, sys, StringComparison.OrdinalIgnoreCase)) continue;
                        if (d.DriveType != DriveType.Removable && !(d.DriveType == DriveType.Fixed && OnUsbBus(d.Name))) continue;
                        var serial = Serial(d.Name); if (serial == null) continue;
                        o.Add(new Drive { Root = d.Name, Serial = serial, Label = d.VolumeLabel ?? "", Size = d.TotalSize });
                    }
                    catch { }
                }
            }
            catch { }
            return o;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetVolumeInformation(string root, StringBuilder name, int nameSize, out uint serial, out uint maxLen, out uint flags, StringBuilder fs, int fsSize);
        public static string Serial(string root)
        {
            uint s, m, f;
            try { if (GetVolumeInformation(root, new StringBuilder(261), 261, out s, out m, out f, new StringBuilder(261), 261)) return s.ToString("X8"); } catch { }
            return null;
        }
        // IOCTL_STORAGE_QUERY_PROPERTY (no access rights needed): which bus the disk is on
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(IntPtr h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int got, IntPtr ov);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        static bool OnUsbBus(string root)
        {
            var h = CreateFile(@"\\.\" + root.TrimEnd('\\'), 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h == new IntPtr(-1)) return false;
            try
            {
                var q = new byte[12]; var outb = new byte[1024]; int got;   // StorageDeviceProperty (0), PropertyStandardQuery (0)
                if (!DeviceIoControl(h, 0x002D1400, q, q.Length, outb, outb.Length, out got, IntPtr.Zero) || got < 32) return false;
                var bus = BitConverter.ToInt32(outb, 28);   // STORAGE_DEVICE_DESCRIPTOR.BusType
                return bus == 7 || bus == 12 || bus == 13;  // USB, SD, MMC
            }
            catch { return false; }
            finally { CloseHandle(h); }
        }
        public static string Show(Drive d) { return (d.Label.Length > 0 ? "\"" + d.Label + "\"" : "USB drive") + " (" + d.Root.TrimEnd('\\') + ")"; }
        public static string Size(long b) { return b >= 1L << 40 ? (b / (double)(1L << 40)).ToString("0.#") + " TB" : b >= 1L << 30 ? Math.Round(b / (double)(1L << 30)) + " GB" : Math.Max(1, b >> 20) + " MB"; }

        // ---- the target
        public class Target { public string Kind = "", Folder, Display = ""; public bool Reachable; }
        public static string KindOf(string folder, out Drive usb)
        {
            usb = null;
            var full = Path.GetFullPath(folder);
            if (full.StartsWith(@"\\")) return "nas";
            var root = Path.GetPathRoot(full);
            usb = Drives().FirstOrDefault(d => string.Equals(d.Root.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || full.StartsWith(d.Root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
            if (usb != null) return "usb";
            try { if (KeysSettings.TestDir == null && new DriveInfo(root).DriveType == DriveType.Network) return "nas"; } catch { }
            return "folder";
        }
        public static string SubOf(KeysSettings s) { return string.IsNullOrEmpty(s.OffsiteSub) ? Sub : s.OffsiteSub; }
        public static string Describe(KeysSettings s)
        {
            if (s.OffsiteKind == "usb") return "USB drive " + (s.OffsiteLabel.Length > 0 ? s.OffsiteLabel : "(serial " + s.OffsiteVolume + ")");
            if (s.OffsiteKind == "nas") return "network folder " + s.OffsiteFolder;
            if (s.OffsiteKind == "folder") return "folder " + s.OffsiteFolder;
            return "not set up";
        }
        public static int NasWaitMs = 4000;   // a NAS that doesn't answer in time counts as offline (retried later)
        public static Target Resolve(KeysSettings s)
        {
            var t = new Target { Kind = s.OffsiteKind ?? "", Display = Describe(s) };
            if (t.Kind == "usb")
            {
                var d = Drives().FirstOrDefault(x => string.Equals(x.Serial, s.OffsiteVolume, StringComparison.OrdinalIgnoreCase));
                if (d != null) { t.Folder = Path.Combine(d.Root, SubOf(s)); t.Reachable = true; t.Display = "USB drive " + Show(d); }
                return t;
            }
            if (t.Kind != "nas" && t.Kind != "folder" || string.IsNullOrEmpty(s.OffsiteFolder)) return t;
            t.Folder = s.OffsiteFolder;
            if (t.Kind == "nas")
            {
                bool ok = false; var f = s.OffsiteFolder;
                var th = new System.Threading.Thread(() => { try { ok = Directory.Exists(f); } catch { } }) { IsBackground = true };   // an offline share can take half a minute to say so
                th.Start(); if (!th.Join(NasWaitMs)) ok = false;
                t.Reachable = ok;
            }
            else t.Reachable = Directory.Exists(t.Folder);
            return t;
        }

        // ---- one backup
        public class Result { public bool Wrote, Confirmed, Waiting; public string File, Error, Skipped, Verified; }
        // mode: "auto" (the timer: a changed vault at most every 6 hours, an unchanged one re-checked once a day), "arrival" (the drive was
        // just plugged in: a changed vault at once), "force" (Back up now: always a new copy)
        public static Result Run(KeysSettings s, byte[] dataKey, DateTime now, string mode)
        {
            var r = new Result();
            if (string.IsNullOrEmpty(s.OffsiteKind)) { r.Skipped = "not set up"; if (mode == "force") r.Error = "choose a USB drive, a NAS or a folder first"; return r; }
            if (!s.OffsiteOn && mode != "force") { r.Skipped = "off"; return r; }
            var t = Resolve(s);
            if (!t.Reachable) { r.Waiting = true; r.Skipped = "waiting"; if (mode == "force") r.Error = (s.OffsiteKind == "usb" ? "the USB drive isn't plugged in" : s.OffsiteKind == "nas" ? "the network folder can't be reached" : "the folder isn't there") + " - plug it in or check it, then try again"; return r; }
            try
            {
                if (!File.Exists(KeysSettings.VaultPath)) { r.Skipped = "no vault"; return r; }
                var bytes = Vault.ReadFile(KeysSettings.VaultPath);
                var head = Vault.PeekHeader(bytes); if (head == null) { r.Error = "the vault file couldn't be read"; return Fail(s, r, now); }
                var hash = Sha(bytes);
                var folder = t.Folder;
                var mine = AutoBackup.List(folder, head.VaultId);
                DateTime last; bool hasLast = DateTime.TryParse(s.OffsiteLast, out last);
                if (mode != "force" && hash == s.OffsiteLastHash && mine.Count > 0)
                {
                    if (mode == "auto" && hasLast && (now - last).TotalHours < 20) { r.Skipped = "up to date"; return r; }
                    // nothing changed: the newest copy there still is the vault - check it's intact and count it as a current off-PC copy
                    byte[] there = null; try { there = File.ReadAllBytes(mine[0].Path); } catch { }
                    if (there != null && Sha(there) == hash)
                    {
                        s.OffsiteLast = now.ToString("o"); s.OffsiteError = ""; s.OffsiteFailedSince = ""; r.Confirmed = true; r.File = Path.GetFileName(mine[0].Path); r.Verified = "same";
                        return r;
                    }
                }
                else if (mode == "auto" && hasLast && (now - last).TotalHours < 6 && mine.Count > 0) { r.Skipped = "one every 6 hours"; return r; }
                Directory.CreateDirectory(folder);
                var name = AutoBackup.Prefix + now.ToString("yyyy-MM-dd HHmmss", System.Globalization.CultureInfo.InvariantCulture) + " " + AutoBackup.TagOf(head.VaultId) + ".hkbackup";
                var dest = Path.Combine(folder, name); var tmp = Path.Combine(folder, "~" + name + ".tmp");
                using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)) { f.Write(bytes, 0, bytes.Length); f.Flush(true); }
                var back = File.ReadAllBytes(tmp);   // read it back: a USB stick or NAS that drops writes is caught here
                string why = Check(back, bytes, head.VaultId, dataKey, out r.Verified);
                if (why != null) { try { File.Delete(tmp); } catch { } r.Error = why; return Fail(s, r, now); }
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(tmp, dest);
                r.Wrote = true; r.File = name;
                s.OffsiteLast = now.ToString("o"); s.OffsiteLastHash = hash; s.OffsiteError = ""; s.OffsiteFailedSince = ""; s.OffsiteVerified = r.Verified;
                foreach (var old in AutoBackup.List(folder, head.VaultId).Skip(Math.Max(1, s.OffsiteKeep))) try { File.Delete(old.Path); } catch { }   // only this vault's own dated backups
            }
            catch (UnauthorizedAccessException) { r.Error = "no permission to write there" + (s.OffsiteKind == "usb" ? " (is the drive write-protected?)" : ""); return Fail(s, r, now); }
            catch (Exception e) { r.Error = e.Message.TrimEnd('.'); return Fail(s, r, now); }
            return r;
        }
        static Result Fail(KeysSettings s, Result r, DateTime now) { s.OffsiteError = r.Error; if (string.IsNullOrEmpty(s.OffsiteFailedSince)) s.OffsiteFailedSince = now.ToString("o"); return r; }
        // the copy read back: the same bytes, the same vault - and with the open vault's key, it decrypts (header and items authenticated)
        public static string Check(byte[] back, byte[] want, byte[] vaultId, byte[] dataKey, out string how)
        {
            how = null;
            if (back == null || back.Length != want.Length || Sha(back) != Sha(want)) return "the copy on the drive didn't match - check the drive";
            var h = Vault.PeekHeader(back);
            if (h == null || !h.VaultId.SequenceEqual(vaultId)) return "the copy on the drive isn't readable as this vault";
            if (dataKey == null) { how = "header"; return null; }
            try { using (var v = Vault.OpenBytes(null, back, null, false, dataKey)) { v.Data = new VaultData(); } how = "decrypts"; return null; }
            catch (Exception e) { return "the copy doesn't open with this vault's key: " + e.Message.TrimEnd('.'); }
        }
        public static string Sha(byte[] b) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant(); }

        // ---- the state (the checklist step, the card, status.json)
        public static DateTime? Last(KeysSettings s) { DateTime t; return DateTime.TryParse(s.OffsiteLast, out t) ? t : (DateTime?)null; }
        public static bool StepDone(KeysSettings s, DateTime now)
        {
            var l = Last(s);
            return s.OffsiteOn && !string.IsNullOrEmpty(s.OffsiteKind) && l != null && (now - l.Value).TotalDays <= DueDays && string.IsNullOrEmpty(s.OffsiteError);
        }
        // reachable: what the last look found (null = not looked yet)
        public static string State(KeysSettings s, bool? reachable, DateTime now)
        {
            if (!s.OffsiteOn || string.IsNullOrEmpty(s.OffsiteKind)) return "off";
            if (!string.IsNullOrEmpty(s.OffsiteError)) return "failed";
            DateTime since; var l = Last(s);
            var from = l ?? (DateTime.TryParse(s.OffsiteSince, out since) ? since : now);
            if ((now - from).TotalDays > DueDays) return "due";      // 30 days without a success (or since it was set up)
            if (l == null || reachable == false) return "waiting";   // not plugged in / offline right now (or the first one is still to come)
            return "ok";
        }
        public static bool SyncOnly(KeysSettings s) { return (!s.OffsiteOn || Last(s) == null) && s.SyncOn && !string.IsNullOrEmpty(s.SyncFolder); }
        public static Dictionary<string, object> Status(KeysSettings s, bool? reachable, DateTime now)
        {
            var l = Last(s); var kind = s.OffsiteKind == "usb" || s.OffsiteKind == "nas" || s.OffsiteKind == "folder" ? s.OffsiteKind : null;
            return new Dictionary<string, object> { { "on", s.OffsiteOn && kind != null }, { "kind", kind }, { "last", l == null ? null : Family.Time(l.Value) }, { "state", State(s, reachable, now) }, { "syncOnly", SyncOnly(s) } };
        }

        // ---- backups to restore from: the off-PC target, Keys' own backups and any USB drive's "Hallow Keys backups" folder (newest first)
        public class Found { public string Path, Where; public DateTime When; }
        public static List<Found> FindBackups(KeysSettings s)
        {
            var o = new List<Found>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string, string> add = (folder, where) =>
            {
                foreach (var e in AutoBackup.List(folder, null)) if (seen.Add(e.Path)) o.Add(new Found { Path = e.Path, When = e.When, Where = where });
            };
            foreach (var d in Drives()) add(Path.Combine(d.Root, Sub), "USB drive " + Show(d));
            if (s != null && s.OffsiteKind == "usb") { var t = Resolve(s); if (t.Reachable) add(t.Folder, t.Display); }
            if (s != null && s.OffsiteKind == "folder" && Directory.Exists(s.OffsiteFolder)) add(s.OffsiteFolder, s.OffsiteFolder);
            if (s != null) add(AutoBackup.Folder(s), AutoBackup.Folder(s));
            return o.OrderByDescending(f => f.When).ToList();
        }
        // a backup becomes this PC's vault (a new PC, or after losing everything). The vault already here, if any, is kept next to it as a file.
        public static Vault RestoreAsVault(string file, byte[] pw, byte[] sk, string recoveryCode, DateTime now)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) throw new VaultException("Pick the backup file first.");
            var v = recoveryCode != null ? Vault.OpenWithRecovery(file, recoveryCode) : Vault.Open(file, pw, sk);
            try
            {
                v.Path = KeysSettings.VaultPath;
                if (sk != null) SecretKey.Store(v.VaultId, sk); else { var k = v.CurrentSecretKey(); Gcm.Wipe(k); }
                Directory.CreateDirectory(KeysSettings.Dir);
                if (File.Exists(KeysSettings.VaultPath)) File.Copy(KeysSettings.VaultPath, Path.Combine(KeysSettings.Dir, "vault-before-restore-" + now.ToString("yyyyMMdd-HHmmss") + ".hkvault"), true);
                v.Save();
                return v;
            }
            catch { v.Dispose(); throw; }
        }
    }

    // ---- moving sync to another folder: copy, check, switch - the old folder is left exactly as it was
    public static class SyncMove
    {
        public class Report
        {
            public List<string> Copied = new List<string>(), Already = new List<string>(), Outboxes = new List<string>();
            public bool OwnVault, OldReachable, Update, MadeOutbox; public int PhoneFiles; public string Error;
        }
        public static readonly string[] Dirs = { PhoneChanges.FolderName, "hallow-keys-android" };
        public static bool Inside(string a, string b) { try { var x = Path.GetFullPath(a).TrimEnd('\\') + "\\"; var y = Path.GetFullPath(b).TrimEnd('\\') + "\\"; return x.StartsWith(y, StringComparison.OrdinalIgnoreCase) || y.StartsWith(x, StringComparison.OrdinalIgnoreCase); } catch { return false; } }
        // what's in the old folder to move (names only), for the dialog
        public static List<string> Preview(string from)
        {
            var o = new List<string>();
            try
            {
                if (string.IsNullOrEmpty(from) || !Directory.Exists(from)) return o;
                if (File.Exists(SyncFolder.MainPath(from))) o.Add(SyncFolder.FileName);
                foreach (var f in Files(from)) o.Add(Path.GetFileName(f));
                foreach (var d in Dirs) { var p = Path.Combine(from, d); if (Directory.Exists(p)) { var n = Directory.GetFiles(p, "*", SearchOption.AllDirectories).Count(x => !Temp(x)); if (n > 0) o.Add(d + " (" + n + " file" + (n == 1 ? "" : "s") + ")"); } }
            }
            catch { }
            return o;
        }
        static bool Temp(string f) { var n = Path.GetFileName(f); return n.StartsWith("~") || n.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase); }
        static IEnumerable<string> Files(string from)
        {
            return Directory.GetFiles(from).Where(f => !Temp(f) && (f.EndsWith(PhoneOutbox.Ext, StringComparison.OrdinalIgnoreCase) || f.EndsWith(".hkupdate", StringComparison.OrdinalIgnoreCase))).OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
        }
        public static string CheckTarget(string from, string to)
        {
            if (string.IsNullOrWhiteSpace(to)) return "Pick the new folder first.";
            string full; try { full = Path.GetFullPath(to); } catch { return "That isn't a folder path."; }
            if (Inside(full, KeysSettings.Dir)) return "Pick a folder outside Hallow Keys' own data folder.";
            if (!string.IsNullOrEmpty(from) && string.Equals(full.TrimEnd('\\'), Path.GetFullPath(from).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "That's the folder sync uses now - pick a new one.";
            if (!string.IsNullOrEmpty(from) && Inside(full, from)) return "Pick a folder that isn't inside the old one (or around it).";
            return null;
        }
        // copies everything sync and the phones use; never overwrites a file that's already in the new folder
        public static Report Copy(string from, string to, Vault v)
        {
            var r = new Report();
            r.Error = CheckTarget(from, to); if (r.Error != null) return r;
            var key = v.DataKeyCopy();
            try
            {
                to = Path.GetFullPath(to); Directory.CreateDirectory(to);
                r.OldReachable = !string.IsNullOrEmpty(from) && Directory.Exists(from);
                // 1. the vault
                var dest = SyncFolder.MainPath(to);
                if (File.Exists(dest))
                {
                    var h = Vault.PeekHeader(Vault.ReadFile(dest));
                    if (h == null) { r.Error = "That folder already has a vault.hkvault that can't be read - pick an empty folder."; return r; }
                    if (!h.VaultId.SequenceEqual(v.VaultId)) { r.Error = "That folder already holds a different Hallow Keys vault - pick an empty folder."; return r; }
                    r.Already.Add(SyncFolder.FileName);   // the same vault: sync merges it
                }
                else
                {
                    byte[] bytes = null;
                    var old = r.OldReachable ? SyncFolder.MainPath(from) : null;
                    if (old != null && File.Exists(old))
                    {
                        try { var b = Vault.ReadFile(old); using (var o = Vault.OpenBytes(null, b, null, false, key)) { o.Data = new VaultData(); } bytes = b; } catch { bytes = null; }   // the folder's copy, if it's this vault and opens
                    }
                    if (bytes == null) { bytes = v.Serialize(); r.OwnVault = true; }   // the old folder is gone (or its copy unreadable): this PC's own copy
                    CopyBytes(bytes, dest);
                    var back = File.ReadAllBytes(dest); string how;
                    var why = Offsite.Check(back, bytes, v.VaultId, key, out how);
                    if (why != null) { r.Error = "The copy of the vault in the new folder didn't check out (" + why + ") - nothing was switched."; return r; }
                    r.Copied.Add(SyncFolder.FileName);
                }
                // 2. the phones' outbox files, the update file, phone-changes and the Android app's update folder
                if (r.OldReachable)
                {
                    foreach (var f in Files(from))
                    {
                        var n = Path.GetFileName(f); var why = CopyFile(f, Path.Combine(to, n), r);
                        if (why != null) { r.Error = "Couldn't copy " + n + ": " + why + " - nothing was switched."; return r; }
                        if (n.EndsWith(PhoneOutbox.Ext, StringComparison.OrdinalIgnoreCase)) r.Outboxes.Add(n); else r.Update = true;
                    }
                    foreach (var d in Dirs)
                    {
                        var src = Path.Combine(from, d); if (!Directory.Exists(src)) continue;
                        foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories).Where(x => !Temp(x)))
                        {
                            var rel = f.Substring(src.Length).TrimStart('\\'); var target = Path.Combine(to, d, rel);
                            Directory.CreateDirectory(Path.GetDirectoryName(target));
                            var why = CopyFile(f, target, r, d + "\\" + rel); if (why != null) { r.Error = "Couldn't copy " + d + "\\" + rel + ": " + why + " - nothing was switched."; return r; }
                            if (d == PhoneChanges.FolderName) r.PhoneFiles++;
                        }
                    }
                }
                else if (v.Data.PhoneDevices != null && v.Data.PhoneDevices.Count > 0)
                {
                    var made = PhoneOutbox.EnsureFree(to, v.VaultId);   // the old outbox is out of reach: a new empty one for the phone to pick
                    if (made != null) { r.Outboxes.Add(made); r.MadeOutbox = true; }
                }
            }
            catch (Exception e) { r.Error = "Couldn't copy into that folder: " + e.Message; }
            finally { Gcm.Wipe(key); }
            return r;
        }
        static void CopyBytes(byte[] bytes, string dest)
        {
            var tmp = Path.Combine(Path.GetDirectoryName(dest), "~" + Path.GetFileName(dest) + ".move.tmp");
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)) { f.Write(bytes, 0, bytes.Length); f.Flush(true); }
            File.Move(tmp, dest);
        }
        // one file: copied and read back; one that's already there is left alone (the same: "already there"; different: kept as it was)
        static string CopyFile(string src, string dest, Report r) { return CopyFile(src, dest, r, Path.GetFileName(dest)); }
        static string CopyFile(string src, string dest, Report r, string name)
        {
            byte[] b;
            try { using (var f = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { b = new byte[f.Length]; int got = 0; while (got < b.Length) { int n = f.Read(b, got, b.Length - got); if (n <= 0) break; got += n; } if (got != b.Length) Array.Resize(ref b, got); } }
            catch (Exception e) { return e.Message.TrimEnd('.'); }
            if (File.Exists(dest)) { r.Already.Add(name); return null; }
            try { CopyBytes(b, dest); } catch (Exception e) { return e.Message.TrimEnd('.'); }
            var back = File.ReadAllBytes(dest);
            if (Offsite.Sha(back) != Offsite.Sha(b)) return "the copy didn't match";
            r.Copied.Add(name);
            return null;
        }
        // what to do on the phone, the other PCs and the Emergency Kit afterwards
        public static List<string> PhoneSteps(Report r, string to)
        {
            var o = new List<string>();
            var prov = SyncFolder.Provider(to);
            bool cloud = prov != "the sync folder" && prov != "the network folder" && prov != "Syncthing";
            if (!cloud) o.Add("Your phone reaches the vault only through a cloud folder. If the new folder is a USB stick, a NAS or a folder only on this PC, the phone can't see it - move sync to a cloud folder (Google Drive, Dropbox...) for the phone.");
            o.Add("Install " + (cloud ? prov : "the new cloud service") + "'s app on the phone, sign in and wait until it shows vault.hkvault in the new folder.");
            o.Add("In Hallow Keys for Android: Settings > Vault & sync > Change folder, and pick the new folder (or, if the app only offers files, pick vault.hkvault in it).");
            if (r.Outboxes.Count > 0) o.Add("If you picked the file: on the same page, under Files in your sync folder, Outbox file > Change - pick \"" + r.Outboxes[0] + "\" in the new folder" + (r.Outboxes.Count > 1 ? " (or the outbox your phone used before)" : "") + "." + (r.Update ? " Update file > Change - pick \"Hallow Keys for Android update.hkupdate\" there too." : ""));
            else o.Add("If you picked the file and the phone asks for an outbox file: on this PC, Settings > Sync > Set up a phone makes one in the new folder.");
            o.Add(r.MadeOutbox ? "Changes the phone made that hadn't reached this PC stay on the phone, and it writes them into the new outbox once you pick it." : "Changes the phone made that hadn't reached this PC were copied with its outbox; newer ones stay on the phone until it points at the new folder.");
            return o;
        }
    }

    // ---- the Emergency Kit on paper or as a PDF
    public static class KitOutput
    {
        public static Func<FrameworkElement, string, bool> PrintSink;   // developer tests only (a test folder): the printer is never used
        public static bool Print(Window owner, FrameworkElement kit, string title)
        {
            if (PrintSink != null && KeysSettings.TestDir != null) return PrintSink(kit, title);
            var pd = new PrintDialog();
            if (pd.ShowDialog() != true) return false;
            kit.Measure(new Size(pd.PrintableAreaWidth, double.PositiveInfinity)); kit.Arrange(new Rect(new Point(40, 40), kit.DesiredSize));
            pd.PrintVisual(kit, title);
            return true;
        }
        // a cloud folder is no place for the Secret Key: OneDrive, the sync folder, Dropbox, Google Drive, iCloud
        public static string Risky(string path, string syncFolder)
        {
            try
            {
                var full = Path.GetFullPath(path);
                if (!string.IsNullOrEmpty(syncFolder) && SyncMove.Inside(full, syncFolder) && full.StartsWith(Path.GetFullPath(syncFolder).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return "your sync folder";
                foreach (var v in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
                {
                    var od = Environment.GetEnvironmentVariable(v);
                    if (!string.IsNullOrEmpty(od) && full.StartsWith(od.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return "OneDrive";
                }
                var low = full.ToLowerInvariant();
                if (low.Contains("\\onedrive")) return "OneDrive";
                if (low.Contains("\\dropbox")) return "Dropbox";
                if (low.Contains("\\google drive") || low.Contains("\\googledrive") || low.Contains("\\my drive")) return "Google Drive";
                if (low.Contains("\\icloud")) return "iCloud Drive";
            }
            catch { }
            return null;
        }
        // where Save as PDF starts: a USB drive if one is plugged in, otherwise Downloads (deleted after printing)
        public static string StartFolder()
        {
            var usb = Offsite.Drives().FirstOrDefault(); if (usb != null) return usb.Root;
            if (KeysSettings.TestDir != null) return KeysSettings.TestDir;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
        // the kit as one A4 page: a picture of exactly what prints (3x the screen's detail), JPEG inside a minimal PDF
        public static byte[] Pdf(FrameworkElement kit)
        {
            var paper = new Border { Background = Brushes.White, Child = kit };
            paper.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); var sz = paper.DesiredSize;
            paper.Arrange(new Rect(sz)); paper.UpdateLayout();
            const double scale = 3;
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(sz.Width * scale), (int)Math.Ceiling(sz.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bmp.Render(paper);
            var enc = new JpegBitmapEncoder { QualityLevel = 92 }; enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(bmp, PixelFormats.Bgr24, null, 0)));
            byte[] jpg; using (var ms = new MemoryStream()) { enc.Save(ms); jpg = ms.ToArray(); }
            paper.Child = null;
            // A4 in points, 36 pt margins; the picture keeps its shape
            double pw = 595, ph = 842, m = 36, w = sz.Width * 0.75, h = sz.Height * 0.75;
            var f = Math.Min(1, Math.Min((pw - 2 * m) / w, (ph - 2 * m) / h)); w *= f; h *= f;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var content = Encoding.ASCII.GetBytes(string.Format(ci, "q {0:0.##} 0 0 {1:0.##} {2:0.##} {3:0.##} cm /Im1 Do Q", w, h, m, ph - m - h));
            var outp = new MemoryStream(); var offs = new List<long>();
            Action<string> put = s => { var b = Encoding.ASCII.GetBytes(s); outp.Write(b, 0, b.Length); };
            Action<byte[]> putb = b => outp.Write(b, 0, b.Length);
            put("%PDF-1.4\n");
            offs.Add(outp.Position); put("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            offs.Add(outp.Position); put("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
            offs.Add(outp.Position); put("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /XObject << /Im1 5 0 R >> >> /Contents 4 0 R >>\nendobj\n");
            offs.Add(outp.Position); put("4 0 obj\n<< /Length " + content.Length + " >>\nstream\n"); putb(content); put("\nendstream\nendobj\n");
            offs.Add(outp.Position); put("5 0 obj\n<< /Type /XObject /Subtype /Image /Width " + bmp.PixelWidth + " /Height " + bmp.PixelHeight + " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length " + jpg.Length + " >>\nstream\n"); putb(jpg); put("\nendstream\nendobj\n");
            offs.Add(outp.Position); put("6 0 obj\n<< /Title (Hallow Keys Emergency Kit) /Producer (Hallow Keys " + Program.Version + ") >>\nendobj\n");
            var xref = outp.Position;
            put("xref\n0 7\n0000000000 65535 f \n"); foreach (var o in offs) put(o.ToString("0000000000") + " 00000 n \n");
            put("trailer\n<< /Size 7 /Root 1 0 R /Info 6 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
            return outp.ToArray();
        }
    }
}
