// Hallow Keys 2.27 - Get a new Secret Key (when someone may have seen yours: a photo, a screen share).
//  - The vault's data key and items stay the same; only the master wrap changes: the same master password + a NEW Secret Key (Argon2id,
//    HKDF as always). The old Secret Key's id goes on the vault's retired list (inside the encrypted part), and a key wrap that uses a
//    retired Secret Key is never taken from another copy again (AdoptKeysFrom) - so a PC that changes the password before it synced
//    can't bring the old key back: the newest wrap with a current key wins on every PC.
//  - The recovery code is a second, separate wrap of the same data key (PBKDF2 of the code alone; it never involved the Secret Key), so
//    it keeps working. You can ask for a new one at the same time (if the photo showed your whole Emergency Kit).
//  - Step by step, nothing half done: the master password is checked against the vault in memory; a copy of the vault file as it was is
//    kept on this PC (vault-before-new-secret-key-<time>.hkvault and a snapshot in versions\); the new key is written to this PC's key
//    file (DPAPI, atomic) and read back; the vault is saved twice (so vault.hkvault.bak holds the new wrap too); then the file on disk is
//    opened with the new key (the same data key must come out), the old key must be refused and the recovery code must still open it.
//    Anything failing puts the old wrap and the old key file back - the old Secret Key keeps working and nothing changed.
//  - Other PCs: a sync round that finds the folder's copy wrapped with a newer Secret Key this PC doesn't have merges nothing and writes
//    nothing (SecretKeyChange.Elsewhere) - the PC asks "Your Secret Key changed on another PC - type or scan the new one", checks the
//    typed key against the copy's Secret Key id, keeps it, and syncs on. Hallow Keys 2.26.4 and older don't ask: an unlocked one takes
//    the new wrap and the new key from inside the encrypted vault, as they always did for a password change (nothing is lost or reverted).
//  - Copies made before - off-PC backups, automatic backups, snapshots, OneDrive's version history - still open with the old Secret Key
//    and your master password. Keys says so, offers "Back up now with the new key" and lists the older off-PC backups to delete (asked
//    first; on a USB drive or NAS that's for good).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HallowKeys
{
    public partial class Vault
    {
        public bool RefusedRetired;   // the last AdoptKeysFrom kept this copy's wrap because the other one used a retired Secret Key

        static string IdHex(byte[] id) { return BitConverter.ToString(id, 0, 8).Replace("-", "").ToLowerInvariant(); }
        void Retire(byte[] id)
        {
            if (id == null || id.Length != 8 || id.All(b => b == 0)) return;
            if (Data.RetiredSecretKeys == null) Data.RetiredSecretKeys = new List<string>();
            var h = IdHex(id); if (!Data.RetiredSecretKeys.Contains(h)) Data.RetiredSecretKeys.Add(h);
            if (Data.RetiredSecretKeys.Count > 64) Data.RetiredSecretKeys.RemoveRange(0, Data.RetiredSecretKeys.Count - 64);
        }
        public bool IsRetired(byte[] id) { return id != null && id.Length == 8 && Data.RetiredSecretKeys != null && Data.RetiredSecretKeys.Contains(IdHex(id)); }
        public static void MergeRetired(VaultData local, VaultData remote)
        {
            if (remote == null || remote.RetiredSecretKeys == null || remote.RetiredSecretKeys.Count == 0) return;
            if (local.RetiredSecretKeys == null) local.RetiredSecretKeys = new List<string>();
            foreach (var h in remote.RetiredSecretKeys) if (!string.IsNullOrEmpty(h) && h.Length == 16 && !local.RetiredSecretKeys.Contains(h)) local.RetiredSecretKeys.Add(h);
        }

        // is this the master password (with this PC's Secret Key)? Unwraps the data key in memory and compares - nothing is changed
        public bool CheckPassword(byte[] password)
        {
            if (dataKey == null) throw new VaultException("The vault is locked.");
            var sk = CurrentSecretKey();
            if (UsesSecretKey && sk == null) throw new SecretKeyNeededException("This PC doesn't have this vault's Secret Key - type it from your Emergency Kit first.");
            byte[] kek = null, dk = null;
            try { kek = MasterKek(password, sk); dk = Gcm.Open(kek, masterWrap, AadMaster()); return dk.Length == dataKey.Length && dk.SequenceEqual(dataKey); }
            catch (AuthFailedException) { return false; }
            finally { Gcm.Wipe(sk); if (kek != null) Gcm.Wipe(kek); if (dk != null) Gcm.Wipe(dk); }
        }

        // the key blocks, to put back if anything fails half way
        class KeyState
        {
            public byte kdf, flags; public int iterations, argM, argT, argP, recIterations; public long masterTime, recTime;
            public byte[] salt, masterWrap, skId, recSalt, recWrap, accountKey; public RecoveryCheck check; public List<string> retired;
        }
        KeyState Keep()
        {
            return new KeyState { kdf = kdf, flags = flags, iterations = iterations, argM = argM, argT = argT, argP = argP, recIterations = recIterations, masterTime = masterTime, recTime = recTime,
                salt = Copy(salt), masterWrap = Copy(masterWrap), skId = Copy(skId), recSalt = Copy(recSalt), recWrap = Copy(recWrap), accountKey = Copy(Data.AccountKey), check = Data.RecoveryCheck,
                retired = Data.RetiredSecretKeys == null ? null : Data.RetiredSecretKeys.ToList() };
        }
        void Put(KeyState k)
        {
            kdf = k.kdf; flags = k.flags; iterations = k.iterations; argM = k.argM; argT = k.argT; argP = k.argP; recIterations = k.recIterations; masterTime = k.masterTime; recTime = k.recTime;
            salt = Copy(k.salt); masterWrap = Copy(k.masterWrap); skId = Copy(k.skId); recSalt = Copy(k.recSalt); recWrap = Copy(k.recWrap); Data.AccountKey = Copy(k.accountKey); Data.RecoveryCheck = k.check;
            Data.RetiredSecretKeys = k.retired == null ? null : k.retired.ToList();
        }
        static byte[] Copy(byte[] b) { return b == null ? null : (byte[])b.Clone(); }

        public class Rotated { public byte[] NewKey; public string RecoveryCode, Kept, Warning; public DateTime When; }   // Warning: a check after the save failed and the old wrap couldn't be written back - the new key is in use
        public static Action<string> RotateFailAt;   // developer tests only (a test folder): throws at that step, to prove the old key keeps working
        static void Step(string name) { if (RotateFailAt != null && KeysSettings.TestDir != null) RotateFailAt(name); }

        // v2.27: Get a new Secret Key. The master password must be the vault's (checked here). Returns the new key (the caller shows the
        // Emergency Kit and wipes it) and, when asked for, a new recovery code. Throws with nothing changed if anything fails.
        public Rotated RotateSecretKey(byte[] password, bool newRecoveryCode)
        {
            if (dataKey == null) throw new VaultException("The vault is locked.");
            if (!UsesSecretKey) throw new VaultException("This vault doesn't use a Secret Key yet - upgrade its protection first (Settings > Sync).");
            if (string.IsNullOrEmpty(Path) || !File.Exists(Path)) throw new VaultException("The vault file isn't there - nothing was changed.");
            var oldSk = CurrentSecretKey();
            if (oldSk == null) throw new SecretKeyNeededException("This PC doesn't have this vault's Secret Key - unlock with it first.");
            byte[] newSk = null; KeyState before = null, after = null; var res = new Rotated { When = DateTime.Now };
            try
            {
                if (!CheckPassword(password)) throw new VaultException("Wrong master password - nothing was changed.");
                // 1. a copy of the vault as it is now (it opens with the old Secret Key + master password, the recovery code, or Restore an older version)
                Directory.CreateDirectory(KeysSettings.Dir);
                res.Kept = System.IO.Path.Combine(KeysSettings.Dir, "vault-before-new-secret-key-" + res.When.ToString("yyyyMMdd-HHmmss") + ".hkvault");
                File.Copy(Path, res.Kept, true);
                if (!ReadFile(res.Kept).SequenceEqual(ReadFile(Path))) throw new VaultException("The copy of your vault couldn't be checked - nothing was changed.");
                if (KeepVersions) Versions.MaybeKeep(Path, true);
                Step("kept");
                // 2. the new wrap, in memory
                before = Keep();
                do { Gcm.Wipe(newSk); newSk = SecretKey.New(); } while (SecretKey.Id(newSk).SequenceEqual(skId));
                SetMaster(password, newSk, KdfArgon2id);   // retires the old Secret Key's id
                Data.AccountKey = (byte[])newSk.Clone();
                if (newRecoveryCode) res.RecoveryCode = NewRecoveryCode();
                after = Keep();
                Step("wrapped");
                // 3. this PC's key file (atomic replace), read back
                SecretKey.Store(vaultId, newSk);
                var back = SecretKey.Load(vaultId, skId);
                bool same = back != null && back.SequenceEqual(newSk); Gcm.Wipe(back);
                if (!same) throw new VaultException("The new Secret Key couldn't be kept on this PC.");
                Step("stored");
                // 4. saved twice: vault.hkvault and its .bak both have the new wrap (the copy from step 1 keeps the old one)
                Save(); Step("saved"); Save();
                // 5. the file as it is on disk: the new key opens it to the same data key, the old key is refused, the recovery code still opens it
                var file = ReadFile(Path);
                using (var chk = OpenBytes(null, file, password, false, null, newSk)) { var k = chk.DataKeyCopy(); bool ok = k.SequenceEqual(dataKey); Gcm.Wipe(k); if (!ok) throw new VaultException("The saved vault didn't open with the new Secret Key."); }
                bool oldRefused = false;
                try { OpenBytes(null, file, password, false, null, oldSk).Dispose(); } catch (SecretKeyNeededException) { oldRefused = true; }
                if (!oldRefused) throw new VaultException("The old Secret Key still opened the saved vault.");
                var hdr = PeekHeader(file);
                if (hdr == null || hdr.recWrap == null || !hdr.recWrap.SequenceEqual(recWrap)) throw new VaultException("The recovery code's part of the vault didn't survive the save.");
                if (res.RecoveryCode != null) { var rb = RecoveryBytes(res.RecoveryCode); try { using (var rc = OpenBytes(null, file, rb, true, null)) { var k = rc.DataKeyCopy(); bool ok = k.SequenceEqual(dataKey); Gcm.Wipe(k); if (!ok) throw new VaultException("The new recovery code didn't open the saved vault."); } } finally { Gcm.Wipe(rb); } }
                Step("checked");
                res.NewKey = newSk; newSk = null;
                return res;
            }
            catch (Exception e)
            {
                if (before != null)
                {
                    // put the old wrap back on disk and in memory, and this PC's key file with whichever key the file on disk now wants
                    Put(before);
                    try { Save(); } catch { }
                    Vault onDisk = null; try { onDisk = PeekHeader(ReadFile(Path)); } catch { }
                    if (onDisk != null && after != null && onDisk.skId.SequenceEqual(after.skId) && newSk != null)
                    {
                        // the old wrap couldn't be written back: the new one stays in use (never a vault this PC can't open)
                        Put(after); try { SecretKey.Store(vaultId, newSk); } catch { }
                        res.NewKey = newSk; newSk = null; res.Warning = e.Message;
                        return res;
                    }
                    try { SecretKey.Store(vaultId, oldSk); } catch { }
                }
                if (e is VaultException && e.Message.EndsWith("nothing was changed.")) throw;
                throw new VaultException("Couldn't get a new Secret Key (" + e.Message.TrimEnd('.') + ") - nothing was changed: your old Secret Key still works.");
            }
            finally { Gcm.Wipe(oldSk); Gcm.Wipe(newSk); }
        }

        // v2.27: before a password change or the password after the recovery code: take the sync folder's newer key blocks first (a Secret Key
        // changed on another PC), so the new wrap uses the current Secret Key - never a retired one. Opens the copy with the data key.
        public bool PullKeysFrom(string folder)
        {
            if (dataKey == null || string.IsNullOrEmpty(folder)) return false;
            try
            {
                var main = SyncFolder.MainPath(folder); if (!File.Exists(main)) return false;
                var bytes = ReadFile(main); var h = PeekHeader(bytes);
                if (h == null || !h.vaultId.SequenceEqual(vaultId) || (h.masterTime <= masterTime && h.recTime <= recTime && !(UsesSecretKey && IsRetired(skId)))) return false;
                using (var r = OpenBytes(main, bytes, null, false, dataKey))
                {
                    var changed = AdoptKeysFrom(r);
                    if (changed) { var k = CurrentSecretKey(); Gcm.Wipe(k); }   // the new Secret Key (inside the vault) is kept on this PC
                    return changed;
                }
            }
            catch { return false; }
        }
    }

    public static class SecretKeyChange
    {
        // does this copy's header ask for a Secret Key this PC doesn't have, changed on another PC after this PC's own key blocks?
        // (Not for a vault that never had one here - the upgrade to a Secret Key is taken from inside the vault, as before.)
        public static bool Elsewhere(Vault local, Vault hdr)
        {
            if (local == null || hdr == null || !local.UsesSecretKey || !hdr.UsesSecretKey || !hdr.VaultId.SequenceEqual(local.VaultId)) return false;
            var want = hdr.SecretKeyId;
            if (want.SequenceEqual(local.SecretKeyId)) return false;
            if (hdr.MasterTime <= local.MasterTime) return false;   // older: the merge keeps this PC's wrap
            if (local.IsRetired(want)) return false;                 // an old key coming back: the merge refuses it
            return !SecretKey.Has(local.VaultId, want);
        }
        public static SyncResult Wait(SyncResult res, string prov)
        {
            res.State = "waiting"; res.NeedKey = true;
            res.Message = Words;
            return res;
        }
        public const string Words = "Your Secret Key changed on another PC - type or scan the new one";

        // the sync folder's copy, when it wants a newer Secret Key than this PC has: its header (no key needed) - for the lock screen and the prompt
        public static Vault FolderWants(string folder, byte[] vaultId, byte[] haveSkId, long haveMasterTime)
        {
            try
            {
                if (string.IsNullOrEmpty(folder)) return null;
                var main = SyncFolder.MainPath(folder); if (!File.Exists(main)) return null;
                var h = Vault.PeekHeader(Vault.ReadFile(main));
                if (h == null || !h.UsesSecretKey || vaultId == null || !h.VaultId.SequenceEqual(vaultId)) return null;
                if (haveSkId != null && h.SecretKeyId.SequenceEqual(haveSkId)) return null;
                if (h.MasterTime <= haveMasterTime) return null;
                return SecretKey.Has(vaultId, h.SecretKeyId) ? null : h;
            }
            catch { return null; }
        }
        // the typed (or scanned) key: is it the one the folder's copy wants? (by its id - no password needed, nothing is opened)
        public static string Check(string typed, Vault wants, out byte[] key)
        {
            key = null; string err;
            var k = SecretKey.Parse(typed, out err);
            if (k == null) return err;
            if (wants != null && !SecretKey.Id(k).SequenceEqual(wants.SecretKeyId)) { Gcm.Wipe(k); return "That isn't your new Secret Key - use the one on the Emergency Kit printed when it was changed (a newer kit replaces older ones)."; }
            key = k; return null;
        }

        // ---- backups made before: which ones still open with an old Secret Key
        public class Copy { public string Path, Where; public DateTime When; public long Bytes; public bool OldKey; }
        public static List<Copy> OffsiteCopies(KeysSettings s, byte[] vaultId, byte[] currentSkId, out string where, out bool reachable)
        {
            var o = new List<Copy>(); where = Offsite.Describe(s); reachable = false;
            if (string.IsNullOrEmpty(s.OffsiteKind) || vaultId == null) return o;
            var t = Offsite.Resolve(s); where = t.Display; reachable = t.Reachable;
            if (!t.Reachable || string.IsNullOrEmpty(t.Folder)) return o;
            return Classify(AutoBackup.List(t.Folder, vaultId), t.Display, currentSkId);
        }
        public static List<Copy> LocalCopies(KeysSettings s, byte[] vaultId, byte[] currentSkId)
        {
            return vaultId == null ? new List<Copy>() : Classify(AutoBackup.List(AutoBackup.Folder(s), vaultId), AutoBackup.Folder(s), currentSkId);
        }
        static List<Copy> Classify(List<AutoBackup.Entry> list, string where, byte[] currentSkId)
        {
            var o = new List<Copy>();
            foreach (var e in list)
            {
                Vault h = null; try { h = Vault.PeekHeader(Vault.ReadFile(e.Path)); } catch { }
                o.Add(new Copy { Path = e.Path, Where = where, When = e.When, Bytes = e.Bytes, OldKey = h == null || !h.UsesSecretKey || currentSkId == null || !h.SecretKeyId.SequenceEqual(currentSkId) });
            }
            return o;
        }
        // deletes the older off-PC copies the person ticked (only ones with an old key, only when a copy with the current key is there too).
        // A test folder never touches the real Recycle Bin: the files are moved into <test folder>\recycle-bin-standin instead.
        public static int DeleteOld(KeysSettings s, byte[] vaultId, byte[] currentSkId, IEnumerable<string> paths, out string error)
        {
            error = null; string where; bool reach;
            var all = OffsiteCopies(s, vaultId, currentSkId, out where, out reach);
            if (!reach) { error = "The off-PC backup place can't be reached right now."; return 0; }
            if (!all.Any(c => !c.OldKey)) { error = "Make a backup with the new Secret Key first (Back up now) - then the older ones can go."; return 0; }
            int n = 0; var want = new HashSet<string>(paths ?? new string[0], StringComparer.OrdinalIgnoreCase);
            foreach (var c in all.Where(c => c.OldKey && want.Contains(c.Path)))
            {
                try
                {
                    if (KeysSettings.TestDir != null) { var bin = System.IO.Path.Combine(KeysSettings.TestDir, "recycle-bin-standin"); Directory.CreateDirectory(bin); File.Move(c.Path, System.IO.Path.Combine(bin, System.IO.Path.GetFileName(c.Path))); }
                    else if (s.OffsiteKind == "folder" && !c.Path.StartsWith(@"\\")) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(c.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    else File.Delete(c.Path);   // a USB drive or a NAS has no Recycle Bin - the dialog said "for good"
                    n++;
                }
                catch (Exception e) { error = "Couldn't delete " + System.IO.Path.GetFileName(c.Path) + ": " + e.Message.TrimEnd('.'); }
            }
            return n;
        }
    }
}
