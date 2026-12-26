// Hallow Keys 2.16 - more control over autofill, clipboard and unlock:
//  - the clipboard clears after 10 s, 20 s (the default, as before), 1 min or 5 min - never "never"
//  - Autofill and autosave (its own page): switches for Logins, 2FA codes, Cards, Contact info (new: off by default) and for
//    offering to save new logins / update changed passwords. The app enforces them on every request from the browser extension
//    (Native.cs) and tells the extension, which then shows nothing for a turned-off kind
//  - Instant login (off by default): a fill that also signs in, only on https pages whose registrable domain is the login's own, only
//    for logins where you allowed it (or every login if you pick "all sites"); the extension also refuses on pages with more than one
//    password box and in frames (content.js)
//  - two-step unlock (off by default, only offered when Windows Hello works): after the master password, Windows Hello confirms it's
//    you. The recovery code still opens the vault on its own; if Windows Hello isn't available any more, the app says so and asks for
//    the recovery code after the master password instead (it never locks you out)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowKeys
{
    public static class Autofill
    {
        public static readonly int[] ClipChoices = { 10, 20, 60, 300 };
        public static int ClipSeconds(KeysSettings s) { return s != null && ClipChoices.Contains(s.ClipSeconds) ? s.ClipSeconds : 20; }
        public static string Duration(int sec) { return sec < 60 ? sec + " seconds" : sec == 60 ? "1 minute" : (sec / 60) + " minutes"; }
        public static void ApplyClip(KeysSettings s) { SafeClip.ClearSeconds = ClipSeconds(s); }

        // null = allowed; otherwise why not (kind: login, totp, card, identity, save-new, save-update)
        public static string Off(KeysSettings s, string kind)
        {
            if (s == null) return null;
            switch (kind)
            {
                case "login": return s.FillLogins ? null : "Login autofill is off in Hallow Keys (Autofill and autosave)";
                case "totp": return s.FillTotp ? null : "2FA code autofill is off in Hallow Keys (Autofill and autosave)";
                case "card": return s.FillCards ? null : "Card autofill is off in Hallow Keys (Autofill and autosave)";
                case "identity": return s.FillContacts ? null : "Contact info autofill is off in Hallow Keys (Autofill and autosave)";
                case "save-new": return s.SaveNew ? null : "off";
                case "save-update": return s.SaveUpdate ? null : "off";
            }
            return null;
        }
        public static Dictionary<string, object> Prefs(KeysSettings s)
        {
            return new Dictionary<string, object> { { "logins", s.FillLogins }, { "totp", s.FillTotp }, { "cards", s.FillCards }, { "contacts", s.FillContacts }, { "saveNew", s.SaveNew }, { "saveUpdate", s.SaveUpdate }, { "instant", s.InstantLogin }, { "autoTotp", s.AutoTotp } };   // v2.32: autoTotp
        }
        // may this fill also sign in? Instant login on, allowed for this login (or every login), an https page on the login's own registrable domain
        public static bool InstantAllowed(KeysSettings s, Item it, string pageUrl)
        {
            if (s == null || !s.InstantLogin || it == null || it.Type != "login") return false;
            if (!it.InstantLogin && !s.InstantLoginAll) return false;
            var p = Domain.Parse(pageUrl); if (p == null || p.Scheme != "https") return false;
            var reg = Domain.Registrable(p.Host); if (string.IsNullOrEmpty(reg)) return false;
            return it.Urls.Any(u =>
            {
                var x = Domain.Parse(u);
                return x != null && x.Scheme == "https" && Domain.Matches(u, pageUrl) && string.Equals(Domain.Registrable(x.Host), reg, StringComparison.OrdinalIgnoreCase);
            });
        }
    }

    public static class TwoStep
    {
        public enum Next { Open, AskHello, AskRecovery }
        // after the master password opened the vault
        public static Next After(KeysSettings s, bool helloAvailable) { return s == null || !s.HelloTwoStep ? Next.Open : helloAvailable ? Next.AskHello : Next.AskRecovery; }
    }

    public partial class MainWindow
    {
        Vault twoStepPending; string twoStepState = "";   // "", "hello", "recovery", "refused"

        // ---- two-step unlock: what happens once the master password has opened the vault
        void OpenedWithPassword(Vault v)
        {
            if (Snap.On) { Unlocked(v); return; }
            var next = TwoStep.After(S, Hello.Available());
            if (next == TwoStep.Next.Open) { Unlocked(v); return; }
            if (next == TwoStep.Next.AskHello)
            {
                twoStepState = "hello"; if (lockStatus != null) Busy("Master password OK - now confirm it's you with Windows Hello...");
                new Thread(() =>
                {
                    string err; var ok = Hello.Verify("Confirm it's you to unlock Hallow Keys", out err);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (ok) { twoStepState = ""; TestLog("twostep: hello ok"); Unlocked(v); return; }
                        twoStepState = "refused"; TestLog("twostep: hello refused"); v.Dispose();
                        if (lockStatus != null) { lockStatus.Text = "Windows Hello didn't confirm it's you, so the vault stays locked. Try again - or, if Windows Hello doesn't work on this PC any more, use your recovery code."; lockStatus.Foreground = B("#F0BE5A"); }
                    }));
                }) { IsBackground = true }.Start();
                return;
            }
            // Windows Hello isn't available (any more): the recovery code confirms it's you instead - never locked out
            twoStepPending = v; twoStepState = "recovery"; TestLog("twostep: hello unavailable, asking for the recovery code");
            if (lockStatus != null) { lockStatus.Text = "Two-step unlock is on, but Windows Hello isn't available on this PC right now. Type your recovery code to confirm it's you (then you can turn two-step unlock off in Settings)."; lockStatus.Foreground = B("#F0BE5A"); }
            if (TestNoShow) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var code = Ask.Text(this, "Confirm with your recovery code", "Windows Hello isn't available, so type the recovery code from your Emergency Kit to finish unlocking (dashes don't matter).", "Recovery code");
                var r = code == null ? CancelTwoStep() : TwoStepRecovery(code);
                if (r.StartsWith("error") && lockStatus != null) { lockStatus.Text = r.Substring(6); lockStatus.Foreground = B("#F0BE5A"); }
            }));
        }
        string TwoStepRecovery(string code)
        {
            if (twoStepPending == null) return "error nothing is waiting for the recovery code";
            if (!twoStepPending.IsRecoveryCode(code ?? "")) { TestLog("twostep: wrong recovery code"); return "error That isn't the recovery code - the vault stays locked."; }
            var v = twoStepPending; twoStepPending = null; twoStepState = ""; TestLog("twostep: recovery code ok");
            Unlocked(v); Toast("Unlocked with your recovery code because Windows Hello wasn't available. If it's gone for good, turn two-step unlock off in Settings > Windows Hello.", true);
            return "ok";
        }
        string CancelTwoStep() { if (twoStepPending != null) { twoStepPending.Dispose(); twoStepPending = null; } twoStepState = ""; return "error Not unlocked."; }

        // ---- the Autofill and autosave page
        UIElement AutofillPage()
        {
            ScrollViewer sv;
            var sp = Page("Autofill and autosave", "What the Hallow Keys browser extension may fill and offer to save. Hallow Keys checks these itself on every request, so a turned-off kind is never sent to the browser.", out sv);
            var a = new StackPanel();
            a.Children.Add(new TextBlock { Text = "Autofill", FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 4) });
            a.Children.Add(new TextBlock { Text = "Filled only when you pick an item under a box, the key icon or the extension's popup - never on its own.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            a.Children.Add(Switch("Logins - usernames and passwords", S.FillLogins, v => { S.FillLogins = v; S.Save(); ShowMain(); }));
            a.Children.Add(Switch("2FA codes - with the password and on the next page of the same site", S.FillTotp, v => { S.FillTotp = v; S.Save(); }));
            AutoTotpCard(a);   // v2.32
            a.Children.Add(Switch("Cards - on secure (https) checkout pages", S.FillCards, v => { S.FillCards = v; S.Save(); }));
            a.Children.Add(Switch("Contact info - name, email, phone and address from your Contact info items, when you pick one", S.FillContacts, v => { S.FillContacts = v; S.Save(); }));
            sp.Children.Add(Card(a));
            var il = new StackPanel();
            il.Children.Add(new TextBlock { Text = "Instant login", FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 4) });
            il.Children.Add(new TextBlock { Text = "Fill and sign in with one click. Off by default, because a page can be made to look like a sign-in form: Hallow Keys only signs in on a secure (https) page of the login's own site, never in a frame, and never on a page with more than one password box.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            il.Children.Add(Switch("Instant login", S.InstantLogin, v => { S.InstantLogin = v; if (!v) S.InstantLoginAll = false; S.Save(); ShowMain(); }));
            if (S.InstantLogin)
            {
                // v2.17: themed radio buttons (Theme.xaml), lined up under the switch's text
                var only = new SwitchRadio { Content = "Only for logins where I allow it (Edit a login > Instant login on this site)", IsChecked = !S.InstantLoginAll, Margin = new Thickness(52, 6, 0, 4) };
                var all = new SwitchRadio { Content = "On all sites", IsChecked = S.InstantLoginAll, Margin = new Thickness(52, 4, 0, 4) };
                only.Checked += (s, e) => { S.InstantLoginAll = false; S.Save(); }; all.Checked += (s, e) => { S.InstantLoginAll = true; S.Save(); };
                il.Children.Add(only); il.Children.Add(all);
                var n = vault == null ? 0 : vault.Data.Items.Count(i => i.InstantLogin);
                il.Children.Add(new TextBlock { Text = n + " login" + (n == 1 ? "" : "s") + " allowed one by one.", Foreground = Muted, FontSize = 11.5, Margin = new Thickness(80, 2, 0, 0) });
            }
            sp.Children.Add(Card(il));
            var sv2 = new StackPanel();
            sv2.Children.Add(new TextBlock { Text = "Autosave", FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 4) });
            sv2.Children.Add(new TextBlock { Text = "When you sign in or sign up, the extension's icon shows a 1 and asks - nothing is saved without your OK.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            sv2.Children.Add(Switch("Offer to save new logins", S.SaveNew, v => { S.SaveNew = v; S.Save(); }));
            sv2.Children.Add(Switch("Offer to update a changed password", S.SaveUpdate, v => { S.SaveUpdate = v; S.Save(); }));
            sp.Children.Add(Card(sv2));
            // v2.23: learn as you go
            var ln = new StackPanel();
            ln.Children.Add(new TextBlock { Text = "Learn as you go", FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 4) });
            ln.Children.Add(new TextBlock { Text = "When you sign in with a login that has no website, or a page looks like one of those logins, the extension's popup (and Hallow Browser) asks once: Add example.com to it? Only the secure (https) page you are on, only when you click Add.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            ln.Children.Add(Switch("Offer to add a website when you use a login that has none", S.LearnSites, v => { S.LearnSites = v; S.Save(); }));
            var fixb = new Button { Content = "Fix missing websites", Style = St("Ghost"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) }; fixb.Click += (s, e) => OpenFixSites(); ln.Children.Add(fixb);
            sp.Children.Add(Card(ln));
            return sv;
        }
        // the clipboard time (Settings > Locking)
        UIElement ClipChooser()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            row.Children.Add(new TextBlock { Text = "Clear copied passwords after", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            var cb = new ComboBox { Width = 140, Style = St("Combo"), ItemsSource = Autofill.ClipChoices.Select(Autofill.Duration).ToList() };
            cb.SelectedIndex = Math.Max(0, Array.IndexOf(Autofill.ClipChoices, Autofill.ClipSeconds(S)));
            cb.SelectionChanged += (s, e) => { if (cb.SelectedIndex < 0) return; S.ClipSeconds = Autofill.ClipChoices[cb.SelectedIndex]; S.Save(); Autofill.ApplyClip(S); Toast("Copied passwords now leave the clipboard after " + SafeClip.ClearText + "."); };
            row.Children.Add(cb);
            return row;
        }
        // the per-login switch in the editor
        void InstantEditor(StackPanel sp, Item e, List<Action> fields)
        {
            var cb = new SwitchBox { Content = new TextBlock { Text = "Instant login on this site - fill and sign in with one click" + (S.InstantLogin ? "" : " (turn on Instant login in Autofill and autosave)"), TextWrapping = TextWrapping.Wrap }, IsChecked = e.InstantLogin, Style = St("Switch"), Margin = new Thickness(0, 10, 0, 0) };   // v2.17: a switch, like Favourite
            sp.Children.Add(cb); fields.Add(() => e.InstantLogin = cb.IsChecked == true);
        }
        // two-step unlock (Settings > Windows Hello)
        void TwoStepSwitch(StackPanel wh)
        {
            bool avail = Snap.On || Hello.Available();
            if (!avail && !S.HelloTwoStep) { wh.Children.Add(new TextBlock { Text = "Two-step unlock (master password + Windows Hello) needs Windows Hello on this PC.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) }); return; }
            wh.Children.Add(new TextBlock { Text = "Stronger unlock: after your master password, Windows Hello confirms it's you - someone who learns your password still can't open the vault on this PC. Your recovery code still opens it on its own, and if Windows Hello stops working, Hallow Keys asks for the recovery code after the master password instead.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 6) });
            wh.Children.Add(Switch("Require Windows Hello as well as the master password", S.HelloTwoStep, v =>
            {
                if (v)
                {
                    string err; if (!Hello.Verify("Turn on two-step unlock for Hallow Keys", out err)) { Toast("Windows Hello didn't confirm it's you - two-step unlock stays off." + (err != null ? " " + err : ""), true); ShowMain(); return; }
                    S.HelloTwoStep = true; S.Save(); Toast("Two-step unlock is on: master password, then Windows Hello. Keep your recovery code safe."); ShowMain();
                }
                else { S.HelloTwoStep = false; S.Save(); Toast("Two-step unlock is off."); ShowMain(); }
            }));
        }

        // ---- developer tests only (inside HALLOW_KEYS_TESTDIR): settings and made-up items, never a secret
        string AftTestCmd(string cmd, string arg)
        {
            if (KeysSettings.TestDir == null) return "error unknown command";
            switch (cmd)
            {
                case "afttest-state":
                    return "ok " + Family.Json(new Dictionary<string, object> { { "clip", SafeClip.ClearSeconds }, { "clipText", SafeClip.ClearText }, { "prefs", Autofill.Prefs(S) }, { "instantAll", S.InstantLoginAll }, { "twoStep", S.HelloTwoStep },
                        { "twoStepState", twoStepState }, { "pending", twoStepPending != null }, { "locked", vault == null } });
                case "afttest-set":
                    {
                        var a = arg.Split(' '); if (a.Length != 2) return "error usage";
                        bool on = a[1] == "on";
                        switch (a[0])
                        {
                            case "logins": S.FillLogins = on; break; case "totp": S.FillTotp = on; break; case "cards": S.FillCards = on; break; case "contacts": S.FillContacts = on; break;
                            case "saveNew": S.SaveNew = on; break; case "saveUpdate": S.SaveUpdate = on; break; case "instant": S.InstantLogin = on; break; case "instantAll": S.InstantLoginAll = on; break;
                            case "twostep": S.HelloTwoStep = on; break;
                            case "learn": S.LearnSites = on; break;   // v2.23
                            case "autoTotp": S.AutoTotp = on; break;   // v2.32
                            case "clip": { int n; if (!int.TryParse(a[1], out n)) return "error number"; S.ClipSeconds = n; break; }
                            default: return "error unknown setting";
                        }
                        S.Save(); Autofill.ApplyClip(S); return "ok";
                    }
                case "afttest-instant":
                    {
                        if (vault == null) return "error locked";
                        var a = arg.Split('|'); var it = vault.Data.Items.FirstOrDefault(i => i.Title == a[0]); if (it == null) return "error no such item";
                        it.InstantLogin = a.Length > 1 && a[1] == "on"; it.Updated = DateTime.Now; SaveVault(null); return "ok";
                    }
                case "afttest-copy": { SafeClip.Copy("made-up text for the clipboard test"); return "ok " + SafeClip.ClearSeconds; }
                case "afttest-code": return TwoStepRecovery(arg);
                case "afttest-lock": if (vault != null) Lock("Locked."); return "ok";
                case "afttest-openfill":   // v2.32: the login's "Open and fill" button (tests never open a browser)
                    {
                        if (vault == null) return "error locked";
                        var it = vault.Data.Items.FirstOrDefault(i => i.Title == arg && i.Type == "login"); if (it == null) return "error no such item";
                        Uri u; if (it.Urls.Count == 0 || !Uri.TryCreate(it.Urls[0], UriKind.Absolute, out u)) return "error no website";
                        OpenAndFill(it, u); return "ok";
                    }
                case "afttest-unlock":
                    {
                        if (vault != null) return "error unlocked";
                        var b = System.Text.Encoding.UTF8.GetBytes(arg);
                        try { OpenedWithPassword(Vault.Open(KeysSettings.VaultPath, b)); } catch (Exception e) { return "error " + e.Message; } finally { Gcm.Wipe(b); }
                        return "ok";
                    }
            }
            return "error unknown command";
        }

        // ---- developer snapshots (made-up data only)
        void SnapExtra216(MainWindow w)
        {
            Action<string, double> save = (n, h) => Snap.Save(w, System.IO.Path.Combine(snapDir, n), 1280, h);
            w.view = "autofill"; w.ShowMain(); save("v216-autofill.png", 1000);
            w.S.InstantLogin = true; w.view = "autofill"; w.ShowMain(); save("v216-autofill-instant.png", 1000);
            w.S.ClipSeconds = 60; w.S.HelloTwoStep = true; Autofill.ApplyClip(w.S);
            w.view = "settings"; w.ShowMain(); save("v216-settings.png", 3900);
            var login = w.vault.Data.Items.FirstOrDefault(i => i.Type == "login");
            if (login != null) { w.view = "all"; w.selected = login; w.ShowMain(); w.StartEdit(login, false); save("v216-edit-instant.png", 1400); w.editing = null; }
            w.S.InstantLogin = false; w.S.ClipSeconds = 20; w.S.HelloTwoStep = false; Autofill.ApplyClip(w.S);
            var l = new MainWindow(false, true); l.snapVaultExists = true; l.ShowLock(); l.twoStepState = "recovery";
            l.lockStatus.Text = "Two-step unlock is on, but Windows Hello isn't available on this PC right now. Type your recovery code to confirm it's you (then you can turn two-step unlock off in Settings).";
            Snap.Save(l, System.IO.Path.Combine(snapDir, "v216-twostep-lock.png"), 1060, 700);
            SnapExtra217(w);   // v2.17: the calmer look - wide, narrowest window, More tools open, ticked rows
        }
    }
}
