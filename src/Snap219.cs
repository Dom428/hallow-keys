// Hallow Keys 2.19 - --snap pictures (made-up data only): the create-vault checklist (not yet passing, and passing), the weak master
// password card, the generator with its readable password, a revealed password on an item, and the generator history - normal and narrow.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace HallowKeys
{
    public partial class MainWindow
    {
        static IEnumerable<T> All<T>(DependencyObject d) where T : DependencyObject
        {
            if (d == null) yield break;
            var t = d as T; if (t != null) yield return t;
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) foreach (var x in All<T>(c)) yield return x;
        }
        static void Press(Button b) { if (b != null) b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, b)); }
        void Snap219(MainWindow w)
        {
            foreach (var width in new[] { 1060, 980 })
            {
                var sfx = width < 1000 ? "-narrow" : "";
                // the create screen with a made-up master password: first missing a symbol, then passing
                foreach (var pw in new[] { "made up horse 7", "made-up horse 7!" })
                {
                    var c = new MainWindow(false, true); c.snapVaultExists = false; c.ShowLock();
                    var boxes = All<PasswordBox>(c.root).ToList(); if (boxes.Count > 0) boxes[0].Password = pw; if (boxes.Count > 1) boxes[1].Password = pw;
                    Snap.Save(c, Path.Combine(snapDir, "v219-create-" + (pw.EndsWith("!") ? "pass" : "checklist") + sfx + ".png"), width, 760);
                    c.Close();
                }
                // the weak master password card on the Vault page
                w.masterWeak = true; w.view = "all"; w.lastSearch = ""; w.ShowMain(); Snap.Save(w, Path.Combine(snapDir, "v219-weak-card" + sfx + ".png"), width, 700); w.masterWeak = false;
                // a revealed password on an item, drawn readable
                var login = w.vault.Data.Items.FirstOrDefault(i => i.Type == "login" && i.Password.Length > 0);
                if (login != null) { var keepPw = login.Password; login.Password = "Gl0ry-0f-1ll1nois#42"; w.selected = login; w.ShowMain(); Press(All<Button>(w.detail).FirstOrDefault(b => (b.Content as string) == "Show")); Snap.Save(w, Path.Combine(snapDir, "v219-item-revealed" + sfx + ".png"), width, 700); login.Password = keepPw; }
                // the generator, then its history (made-up entries; the second one shown)
                w.genHistoryView = false; w.view = "generator"; w.ShowMain(); Snap.Save(w, Path.Combine(snapDir, "v219-generator" + sfx + ".png"), width, 700);
                var now = DateTime.Now;
                w.vault.Data.GenHistory = new List<GenEntry> {
                    new GenEntry { Password = "u7#Qe2!vLm9@xR4sTp0", Created = now.AddMinutes(-4), Used = GenHistory.OnlyCopied },
                    new GenEntry { Password = "Ox0-l1I|8vB%cW3nZq6", Created = now.AddHours(-3), Used = "Steam" },
                    new GenEntry { Password = "maple-orbit-crane-velvet-7", Created = now.AddDays(-1).AddHours(-2), Used = "store.example.com - saved from Hallow Browser" },
                    new GenEntry { Password = "Kd8$mN2#pQ5^wE9&", Created = now.AddDays(-9), Used = "Gym locker" } };
                w.genHistoryView = true; w.ShowMain();
                Press(All<Button>(w.root).Where(b => (b.ToolTip as string) == "Show").Skip(1).FirstOrDefault());
                Snap.Save(w, Path.Combine(snapDir, "v219-history" + sfx + ".png"), width, 700);
                w.vault.Data.GenHistory = null; w.genHistoryView = false;
            }
            var e = new MainWindow(false, true); e.vault = new Vault { Data = new VaultData() }; e.view = "generator"; e.genHistoryView = true; e.ShowMain();
            Snap.Save(e, Path.Combine(snapDir, "v219-history-empty.png"), 980, 500); e.Close();
            w.view = "settings"; w.ShowMain();
        }
    }
}
