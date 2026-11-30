// Hallow Keys 2.23 - two read-only requests for Hallow Browser (and the extension) on the same pipe, with the same caller checks:
//  - "generate": one password made with your own generator settings (Password generator page), only while unlocked. It is NOT put in
//    the generator history then - it waits in memory (10 minutes, 8 at most) and goes into the history only if it is saved into a login
//    through "save" (then marked "<site> - saved from Hallow Browser / Browser extension", like 2.19's history).
//  - "prefs": the Autofill and autosave switches (2.16) as booleans only - nothing else from the settings, nothing from the vault.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowKeys
{
    public partial class NativeServer
    {
        public const int GeneratedKeepMinutes = 10, GeneratedMax = 8;
        static readonly List<KeyValuePair<string, DateTime>> generated223 = new List<KeyValuePair<string, DateTime>>();
        public static Func<DateTime> GenNow = () => DateTime.Now;
        Dictionary<string, object> Generate223(Vault v)
        {
            if (v == null) return new Dictionary<string, object> { { "ok", false }, { "running", true }, { "locked", true }, { "msg", "Hallow Keys is locked - unlock it first" } };
            var s = Prefs() ?? new KeysSettings();
            var p = s.GenWords ? Generator.Passphrase(s.GenWordCount, "-", true, true) : Generator.Password(s.GenLength, s.GenLower, s.GenUpper, s.GenDigits, s.GenSymbols, s.GenAvoid);
            lock (generated223)
            {
                generated223.RemoveAll(x => x.Value < GenNow());
                while (generated223.Count >= GeneratedMax) generated223.RemoveAt(0);
                generated223.Add(new KeyValuePair<string, DateTime>(p, GenNow().AddMinutes(GeneratedKeepMinutes)));
            }
            return new Dictionary<string, object> { { "ok", true }, { "password", p } };
        }
        // a password "save" is about to store: was it one "generate" handed out (and not yet expired)? It's taken (once).
        static bool TakeGenerated(string pw)
        {
            if (string.IsNullOrEmpty(pw)) return false;
            lock (generated223)
            {
                generated223.RemoveAll(x => x.Value < GenNow());
                var i = generated223.FindIndex(x => x.Key == pw); if (i < 0) return false;
                generated223.RemoveAt(i); return true;
            }
        }
        public static int GeneratedWaiting { get { lock (generated223) return generated223.Count(x => x.Value >= GenNow()); } }
        Dictionary<string, object> Prefs223(Vault v)
        {
            var s = Prefs() ?? new KeysSettings();
            return new Dictionary<string, object> { { "ok", true }, { "running", true }, { "locked", v == null },
                { "logins", s.FillLogins }, { "totp", s.FillTotp }, { "cards", s.FillCards }, { "contacts", s.FillContacts },
                { "instantLogin", s.InstantLogin }, { "saveNew", s.SaveNew }, { "saveUpdate", s.SaveUpdate } };
        }
    }
}
