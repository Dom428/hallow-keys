// Hallow Keys v2.26.1 - password CHANGE pages for Hallow Browser 1.28.4 (real use: Gmail's "Change password" page has only "New password" and
// "Confirm new password" - no username box - so "save-check" with an empty username never matched the saved Gmail login: it said "new" (a
// second, nameless login) or, with "Offer to save new logins" off, nothing at all, and the new password was saved nowhere).
//  - "save-check" with "kind": "change" (and the new "password", optionally the page's "current" password): this site's logins - by the
//    usual match rules, so accounts.google.com and myaccount.google.com are both google.com - as titles and usernames only (no passwords),
//    "pick" = the one whose saved password is the "current" one typed on the page (only when exactly one has it), state "change" (pick one /
//    save new), "new" (no login for the site), "same" (one of them already has this password) or "off" (Offer to update / save new is off).
//    The answer carries "change": true so the browser knows this Keys understands it (an older Keys answers as a plain save-check).
//  - "save" with "kind": "change" and an "id": updates THAT login's password - only a login this PC shows that matches the page (another
//    site's id is refused); the old password goes into the login's password history. Without an id: the usual "save" (a new login with the
//    username you typed, or the update of that username's login).
// Nothing here is logged; the answer never holds a password.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowKeys
{
    public partial class NativeServer
    {
        public const int ChangeMax = 30;
        // the logins a change page may be for: this PC's logins that match the page
        public static List<Item> ChangeCandidates(IEnumerable<Item> shown, string url)
        {
            return shown.Where(i => i.Type == "login" && i.Urls.Any(u => Domain.Matches(u, url))).OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(i => i.Username, StringComparer.CurrentCultureIgnoreCase).Take(ChangeMax).ToList();
        }
        // the one login whose saved password is the page's "current password" (null when none or several have it)
        public static Item ChangePick(List<Item> cands, string current)
        {
            if (string.IsNullOrEmpty(current)) return null;
            var hit = cands.Where(i => i.Password == current).ToList();
            return hit.Count == 1 ? hit[0] : null;
        }
        // "save-check" / "save" with kind "change"; null = not a change request with an id (the usual save path goes on)
        Dictionary<string, object> Change2261(string type, Dictionary<string, object> m, Vault v, List<Item> shown, string url, string host, string via)
        {
            var pw = S(m, "password"); var cur = S(m, "current");
            if (pw.Length == 0 || pw.Length > 1000 || cur.Length > 1000) return new Dictionary<string, object> { { "ok", false } };
            var cands = ChangeCandidates(shown, url);
            if (type == "save-check")
            {
                var same = cands.FirstOrDefault(i => i.Password == pw);
                var pick = ChangePick(cands, cur);
                var state = same != null ? "same" : cands.Count == 0 ? "new" : "change";
                if ((state == "new" && Autofill.Off(Prefs(), "save-new") != null) || (state == "change" && Autofill.Off(Prefs(), "save-update") != null)) state = "off";   // v2.16: Autosave
                var items = cands.Select(i => (object)new Dictionary<string, object> { { "id", i.Id }, { "title", i.Title }, { "username", i.Username } }).ToList();
                return new Dictionary<string, object> { { "ok", true }, { "change", true }, { "state", state }, { "items", state == "off" ? new List<object>() : items }, { "pick", same != null ? same.Id : pick != null ? pick.Id : "" } };
            }
            var id = S(m, "id");
            if (id.Length == 0) return null;   // "Save as a new login": the usual save with the username you typed
            var it = cands.FirstOrDefault(i => i.Id == id);
            if (it == null) return new Dictionary<string, object> { { "ok", false }, { "msg", "That login isn't for this site" } };
            if (it.Password == pw) return new Dictionary<string, object> { { "ok", true }, { "change", true }, { "state", "same" } };
            if (Autofill.Off(Prefs(), "save-update") != null) return new Dictionary<string, object> { { "ok", true }, { "change", true }, { "state", "off" } };
            Organize.RecordOldPassword(it, it.Password, DateTime.Now); it.Password = pw; it.PasswordChanged = it.Updated = DateTime.Now;
            if (TakeGenerated(pw)) GenHistory.Record(v.Data, pw, host + " - saved from " + (via ?? "Browser extension"), GenHistory.KeepNow, DateTime.Now);
            GenHistory.MarkUsed(v.Data, pw, host + " - saved from " + (via ?? "Browser extension"), DateTime.Now);
            saved("Updated the password for " + (it.Username.Length > 0 ? it.Username + " on " : "") + host + ".");
            return new Dictionary<string, object> { { "ok", true }, { "change", true }, { "state", "update" }, { "id", it.Id } };
        }
    }
}
