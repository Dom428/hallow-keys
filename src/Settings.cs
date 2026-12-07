// Hallow Keys - settings (never secrets: the vault itself is the only place items live).
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace HallowKeys
{
    [DataContract]
    public class KeysSettings
    {
        [DataMember] public int AutoLockMinutes = 5;
        [DataMember] public bool LockOnSleep = true;
        [DataMember] public bool UseHello = false;          // Windows Hello unlock (off by default)
        [DataMember] public bool TrayOnClose = true;
        [DataMember] public bool UseHallowIcon = true;
        [DataMember] public bool UseHallowAccent = true;
        [DataMember] public int OldDays = 365;
        [DataMember] public string LastCrashShown = "";
        [DataMember] public string LastUpdateCheck = "";
        [DataMember] public int GenLength = 20; [DataMember] public bool GenLower = true, GenUpper = true, GenDigits = true, GenSymbols = true, GenAvoid = true;
        [DataMember] public bool GenWords; [DataMember] public int GenWordCount = 5;
        [DataMember] public bool PhoneCopy;            // v1.2: an encrypted copy for Hallow Remote's phone page
        [DataMember] public bool WeeklyLeakCheck;      // v1.2
        [DataMember] public string LastLeakCheck = "";
        [DataMember] public bool QuickSearchKey = false;            // v1.3: a global shortcut that opens quick search (left off if another app has it); off by default since 1.4
        [DataMember] public string QuickSearchCombo = "Ctrl+Shift+Space";
        [DataMember] public bool DesktopFill = false;                // v1.5: desktop app autofill (off by default)
        [DataMember] public string DesktopFillCombo = "";            // v1.5: its shortcut - none until you pick one, so nothing is grabbed
        [DataMember] public bool ExpiryReminders = true;             // v1.6: a tray notification before cards, passports, licences... expire
        [DataMember] public int ExpiryDays = 30;                     // v1.6: how many days before
        [DataMember] public bool WatchWeekly = false;                // v1.7: download the breached-sites and 2FA lists weekly (off: only on click)
        [DataMember] public string LastWatchUpdate = "";             // v1.7
        [DataMember] public bool SyncOn = false;                     // v2.0: sync through a folder (off until you turn it on)
        [DataMember] public string SyncFolder = "";                  // v2.0: the folder (OneDrive, Google Drive, Dropbox, a NAS, Syncthing...)
        [DataMember] public string LastSync = "";                    // v2.0: when it last synced
        [DataMember] public bool SiteIcons = false;                  // v2.1: fetch each login's icon from its own site (off until you turn it on)
        [DataMember] public bool TravelMode = false;                 // v2.1: Travel Mode on this PC (only vaults marked safe for travel are shown)
        [DataMember] public string TravelSince = "";                 // v2.1: when it was turned on
        [DataMember] public bool SshAgentOn = false;                 // v2.6: the SSH agent (off until you turn it on)
        [DataMember] public bool SshOwnPipe = false;                 // v2.6: serve Hallow Keys' own pipe instead of Windows' standard one
        [DataMember] public System.Collections.Generic.List<string> SshKeyIds = new System.Collections.Generic.List<string>();   // v2.6: the SSH key items on offer (ids only)
        [DataMember] public int ApproveMinutes = 10;                 // v2.6: the prompt offers "don't ask again for N minutes" for that program (0 = never offered)
        [DataMember] public bool ApproveWithHello = false;           // v2.6: approve with Windows Hello instead of the prompt
        [DataMember] public bool CliOn = false;                      // v2.6: the command line (--get, --env, --run) may ask (off until you turn it on)
        [DataMember] public bool PhoneEdit = false;                  // v2.7: the phone may send changes back (separate from the read-only phone copy)
        [DataMember] public string Look = "follow";                  // v2.9: follow Hallow (theme.json) / light / dark
        // v2.14: "Don't lose access" - the safety checklist (markers only, never the code or a key) and automatic encrypted backups
        [DataMember] public string SafetyRecovery = "";              // the recovery code's time (from the vault) when you confirmed it's saved ("" = not yet)
        [DataMember] public string SafetyRecoveryHow = "";           // "check" (typed characters / the whole code) or "kit" (you marked the printed kit)
        [DataMember] public string SafetyKit = "";                   // the recovery code's time + Secret Key id when you printed / marked the Emergency Kit
        [DataMember] public string SafetySnoozeUntil = "";           // the card and the reminder are hidden until then (7 days at a time)
        [DataMember] public string SafetyLastReminder = "";          // the day of the last reminder (at most one a day)
        [DataMember] public string SafetyDoneAt = "";                // all three were done once: never reminded again
        [DataMember] public bool AutoBackupOn = true;                // dated encrypted copies of the vault file (on by default)
        [DataMember] public string AutoBackupFolder = "";            // "" = HallowKeys\backups on this PC (pick another drive or a NAS)
        [DataMember] public bool AutoBackupPicked = false;           // you picked the folder yourself
        [DataMember] public int AutoBackupKeep = 14;                 // keep the newest N (of this vault)
        [DataMember] public string LastAutoBackup = "";              // when the last one was written
        [DataMember] public string LastAutoBackupHash = "";          // the vault file's SHA-256 then (no new copy when nothing changed)
        [DataMember] public string AutoBackupError = "";             // the last failure (shown; the checklist stays open)
        [DataMember] public string LastBackupTest = "";              // the last restore test: when
        [DataMember] public string LastBackupTestResult = "";        // and what it found
        [DataMember] public ImportCompare LastImport;                // the last import (counts only) for "Leaving NordPass"
        // v2.15: organizing - the list's sort, suggestions you turned down (item ids only), the "Organize for me" card hidden until
        [DataMember] public string ListSort = "";                    // title, used, modified, folder ("" = favourites first, then by title)
        [DataMember] public bool ListSortDesc = false;
        [DataMember] public System.Collections.Generic.List<string> HintsOff = new System.Collections.Generic.List<string>();   // "site:<id>" / "folder:<id>": suggestions you said no to
        [DataMember] public string OrganizeCardUntil = "";           // the card on the Vault page is hidden until then
        // v2.16: the clipboard time, Autofill and autosave, Instant login, two-step unlock (see Autofill216.cs)
        [DataMember] public int ClipSeconds = 20;                    // 10, 20, 60 or 300 (anything else = 20; never "never")
        [DataMember] public bool FillLogins = true, FillTotp = true, FillCards = true, FillContacts = false;   // what the browser extension may fill
        [DataMember] public bool SaveNew = true, SaveUpdate = true;  // what it may offer to save
        [DataMember] public bool InstantLogin = false, InstantLoginAll = false;   // fill and sign in: off; on = only logins allowed one by one, unless "all sites"
        [DataMember] public bool HelloTwoStep = false;               // master password, then Windows Hello
        // v2.32 (Totp232.cs): 2FA codes filled by themselves on the next page after a password fill (off = a one-click suggestion instead), and the
        // logins allowed to do that on a local device's plain http address ("<item id>|http://192.168.1.20:9999"; asked once per login in Keys' own window)
        [DataMember] public bool AutoTotp = true;
        [DataMember] public System.Collections.Generic.List<string> LocalTotpAllowed = new System.Collections.Generic.List<string>();
        // v2.19: how many generated passwords the generator history keeps (25-500), and the weak master password card hidden until
        [DataMember] public int GenHistoryKeep = 100;
        [DataMember] public string WeakMasterSnoozeUntil = "";
        [DataMember] public bool PhoneChanges = true;                // v2.20: apply changes from Hallow Keys for Android (sealed records in the sync folder) - on: only someone who can open the vault can make them
        // v2.23: learn as you go - offer (in the extension's popup / Hallow Browser) to add the page's website to a login that has none; the Vault page's "Fix missing websites" card hidden until
        [DataMember] public bool LearnSites = true;
        [DataMember] public bool AuthHide = false;                   // v2.25: the Authenticator hides codes until you click one (off by default; a settings file without it reads as off)
        [DataMember] public string FixSitesCardUntil = "";
        // v2.26: the off-PC backup (Offsite226.cs) - a USB drive (by its volume serial, whatever its letter), a NAS / network folder or any folder
        [DataMember] public bool OffsiteOn = false;                  // back up by itself whenever the target is reachable (off until you pick one)
        [DataMember] public string OffsiteKind = "";                 // "usb", "nas", "folder" ("" = not set up)
        [DataMember] public string OffsiteFolder = "";               // nas / folder: the folder
        [DataMember] public string OffsiteVolume = "";               // usb: the volume's serial number (hex)
        [DataMember] public string OffsiteLabel = "";                // usb: its name and letter when you picked it (shown in Keys only, never in status.json)
        [DataMember] public string OffsiteSub = "";                  // usb: the folder on the drive ("" = "Hallow Keys backups")
        [DataMember] public int OffsiteKeep = 10;                    // keep the newest N of this vault there
        [DataMember] public string OffsiteSince = "", OffsiteLast = "", OffsiteLastHash = "", OffsiteError = "", OffsiteFailedSince = "", OffsiteVerified = "";
        [DataMember] public string SyncOldFolder = "";               // v2.26: the folder sync moved away from (left exactly as it was)
        [DataMember] public string SecretKeyChangedAt = "";          // v2.27: when Get a new Secret Key last ran on this PC (null from older settings files = never)
        [DataMember] public System.Collections.Generic.List<string> WalletLowSeen = new System.Collections.Generic.List<string>();   // v2.29: gift cards already reminded about running low (item|balance) - null from older settings files = none yet
        [OnDeserializing] void D(StreamingContext c) { OffsiteOn = false; OffsiteKind = OffsiteFolder = OffsiteVolume = OffsiteLabel = OffsiteSub = OffsiteSince = OffsiteLast = OffsiteLastHash = OffsiteError = OffsiteFailedSince = OffsiteVerified = SyncOldFolder = ""; OffsiteKeep = 10; LearnSites = true; FixSitesCardUntil = ""; SafetyRecovery = SafetyRecoveryHow = SafetyKit = SafetySnoozeUntil = SafetyLastReminder = SafetyDoneAt = ""; AutoBackupOn = true; AutoBackupFolder = ""; AutoBackupKeep = 14; LastAutoBackup = LastAutoBackupHash = AutoBackupError = LastBackupTest = LastBackupTestResult = "";Look = "follow"; AutoLockMinutes = 5; LockOnSleep = true; TrayOnClose = true; UseHallowIcon = true; UseHallowAccent = true; OldDays = 365; LastCrashShown = ""; LastUpdateCheck = ""; GenLength = 20; GenLower = GenUpper = GenDigits = GenSymbols = GenAvoid = true; GenWordCount = 5; LastLeakCheck = ""; QuickSearchKey = false; QuickSearchCombo = "Ctrl+Shift+Space"; DesktopFill = false; DesktopFillCombo = ""; ExpiryReminders = true; ExpiryDays = 30; WatchWeekly = false; LastWatchUpdate = ""; SyncOn = false; SyncFolder = ""; LastSync = ""; SshKeyIds = new System.Collections.Generic.List<string>(); ApproveMinutes = 10; ListSort = OrganizeCardUntil = ""; ListSortDesc = false; HintsOff = new System.Collections.Generic.List<string>(); ClipSeconds = 20; FillLogins = FillTotp = FillCards = SaveNew = SaveUpdate = true; FillContacts = InstantLogin = InstantLoginAll = HelloTwoStep = false; GenHistoryKeep = 100; WeakMasterSnoozeUntil = ""; PhoneChanges = true; AutoTotp = true; LocalTotpAllowed = new System.Collections.Generic.List<string>(); }
        [OnDeserialized] void After26(StreamingContext c) { if (LocalTotpAllowed == null) LocalTotpAllowed = new System.Collections.Generic.List<string>(); if (WalletLowSeen == null) WalletLowSeen = new System.Collections.Generic.List<string>(); if (SshKeyIds == null) SshKeyIds = new System.Collections.Generic.List<string>(); if (HintsOff == null) HintsOff = new System.Collections.Generic.List<string>(); if (ListSort == null) ListSort = ""; if (OrganizeCardUntil == null) OrganizeCardUntil = ""; if (WeakMasterSnoozeUntil == null) WeakMasterSnoozeUntil = ""; if (FixSitesCardUntil == null) FixSitesCardUntil = ""; }

        // HALLOW_KEYS_TESTDIR (developer tests only): everything lives in that folder instead, so tests never touch the real vault
        public static string TestDir { get { var t = Environment.GetEnvironmentVariable("HALLOW_KEYS_TESTDIR"); return string.IsNullOrEmpty(t) ? null : t; } }
        // v2.27: HALLOW_KEYS_TEST_INSTANCE (with a test folder only): a second test copy running at the same time ("PC B" in the two-PC tests)
        // gets its own single-instance lock and pipe names - letters and digits only, never used without HALLOW_KEYS_TESTDIR
        public static string TestInstance { get { if (TestDir == null) return ""; var i = Environment.GetEnvironmentVariable("HALLOW_KEYS_TEST_INSTANCE"); return string.IsNullOrEmpty(i) ? "" : "." + new string(System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Take(System.Linq.Enumerable.Where(i, char.IsLetterOrDigit), 16))); } }
        // v2.18.1: the guard decides (Guard2181.cs) - the real folder only for the installed app without test variables; a test folder may
        // never be or sit inside the real one; anything else throws a KeysGuardException with a clear message instead of using the real vault
        public static string Dir { get { return KeysGuard.Dir; } }
        public static string VaultPath { get { return Path.Combine(Dir, "vault.hkvault"); } }
        static string FilePath { get { return Path.Combine(Dir, "settings.json"); } }
        public static bool Frozen;
        public static KeysSettings Load()
        {
            try { if (File.Exists(FilePath)) using (var f = File.OpenRead(FilePath)) return (KeysSettings)new DataContractJsonSerializer(typeof(KeysSettings)).ReadObject(f); } catch { }
            return new KeysSettings();
        }
        public void Save()
        {
            if (Frozen) return;
            try
            {
                Directory.CreateDirectory(Dir); var tmp = FilePath + ".tmp";
                using (var f = File.Create(tmp)) new DataContractJsonSerializer(typeof(KeysSettings)).WriteObject(f, this);
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            }
            catch { }
        }
    }

    // ---- the clipboard: kept out of Windows' clipboard history and cloud clipboard, and cleared after 20 s (v2.16: 10 s to 5 min, Settings > Locking) if nobody copied anything else
    public static class SafeClip
    {
        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
        static uint ours; static DispatcherTimer timer;
        public static int ClearSeconds = 20;
        public static string ClearText { get { return Autofill.Duration(ClearSeconds); } }   // v2.16: "20 seconds", "1 minute"
        public static event Action Copied;
        public static Func<string, bool> Sink;   // v2.25: tests only (with a test folder): where a copy goes instead of the clipboard
        public static bool Copy(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (Sink != null && KeysSettings.TestDir != null) { if (!Sink(text)) return false; if (Copied != null) try { Copied(); } catch { } return true; }   // v2.25: tests (a test folder only) never touch the real clipboard
            var d = new DataObject();
            d.SetData(DataFormats.UnicodeText, text);
            d.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[] { 0, 0, 0, 0 }));   // clipboard managers / history: skip this
            d.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0)));                    // Win+V history: no
            d.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));                      // cloud clipboard: no
            for (int i = 0; i < 5; i++) { try { Clipboard.SetDataObject(d, true); break; } catch { if (i == 4) return false; Thread.Sleep(60); } }
            ours = GetClipboardSequenceNumber();
            if (Copied != null) try { Copied(); } catch { }   // v2.1: the window counts it as a use of the item shown
            if (timer == null) { timer = new DispatcherTimer(); timer.Tick += (s, e) => { timer.Stop(); ClearIfOurs(); }; }
            timer.Stop(); timer.Interval = TimeSpan.FromSeconds(ClearSeconds); timer.Start();
            return true;
        }
        public static void ClearIfOurs()
        {
            if (ours != 0 && GetClipboardSequenceNumber() == ours) { try { Clipboard.Clear(); } catch { } }
            ours = 0;
        }
    }

    // ---- Windows Hello: convenience, not extra security. The data key is kept with DPAPI (this Windows account only)
    // and only handed back after Windows Hello says it's you. Anyone who can run programs as you could get it.
    public static class Hello
    {
        static string FilePath { get { return Path.Combine(KeysSettings.Dir, "hello.bin"); } }
        static readonly byte[] Entropy = System.Text.Encoding.ASCII.GetBytes("HallowKeys-Hello-v1");
        public static bool Enabled { get { return File.Exists(FilePath); } }
        public static void Enable(byte[] dataKey) { Directory.CreateDirectory(KeysSettings.Dir); File.WriteAllBytes(FilePath, ProtectedData.Protect(dataKey, Entropy, DataProtectionScope.CurrentUser)); }
        public static void Disable() { try { if (File.Exists(FilePath)) { File.WriteAllBytes(FilePath, new byte[256]); File.Delete(FilePath); } } catch { } }
        // test stub (developer tests only, in a test folder): HALLOW_KEYS_HELLO_STUB = ok | cancel
        static string Stub { get { return KeysSettings.TestDir != null ? Environment.GetEnvironmentVariable("HALLOW_KEYS_HELLO_STUB") : null; } }
        public static bool Available()
        {
            if (Stub != null) return Stub != "unavailable";   // v2.16: the tests can also say Windows Hello is gone
            try { var op = Windows.Security.Credentials.UI.UserConsentVerifier.CheckAvailabilityAsync(); return Wait(op, 5000) == Windows.Security.Credentials.UI.UserConsentVerifierAvailability.Available; }
            catch { return false; }
        }
        // asks Windows Hello (blocks this thread until answered) and returns the data key, or null
        public static byte[] Unlock(out string error)
        {
            error = null;
            if (!Enabled) { error = "Windows Hello isn't set up for Hallow Keys."; return null; }
            bool ok;
            if (Stub != null) ok = Stub == "ok";
            else
            {
                try { var op = Windows.Security.Credentials.UI.UserConsentVerifier.RequestVerificationAsync("Unlock Hallow Keys"); ok = Wait(op, 120000) == Windows.Security.Credentials.UI.UserConsentVerificationResult.Verified; }
                catch (Exception e) { error = "Windows Hello didn't work: " + e.Message; return null; }
            }
            if (!ok) { error = "Windows Hello didn't confirm it's you."; return null; }
            try { return ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Entropy, DataProtectionScope.CurrentUser); }
            catch { error = "The saved Windows Hello key can't be read - unlock with your master password and turn Windows Hello on again."; return null; }
        }
        // v2.3: just "is it you?" (passkeys, when Windows Hello unlock is on) - blocks this thread until answered
        public static bool Verify(string why, out string error)
        {
            error = null;
            if (Stub != null) return Stub == "ok";
            try { var op = Windows.Security.Credentials.UI.UserConsentVerifier.RequestVerificationAsync(why); return Wait(op, 120000) == Windows.Security.Credentials.UI.UserConsentVerificationResult.Verified; }
            catch (Exception e) { error = "Windows Hello didn't work: " + e.Message; return false; }
        }
        static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op, int ms)
        {
            var t0 = Environment.TickCount;
            while (op.Status == Windows.Foundation.AsyncStatus.Started && Environment.TickCount - t0 < ms) Thread.Sleep(20);
            return op.Status == Windows.Foundation.AsyncStatus.Completed ? op.GetResults() : default(T);
        }
    }
}
