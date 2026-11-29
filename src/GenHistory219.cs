// Hallow Keys 2.19 - generator history (like NordPass): every password the generator makes that you copy or use is kept in the vault
// (encrypted with everything else, synced like the rest), with its date and where it was used - the login it was saved to, or
// "Generator" when it was only copied (a login saved later from the Keys extension or Hallow Browser with that password marks it too).
// The Generator page has a History view: masked until you click the eye, copy, delete one, Clear history (asks first). The last 100 are
// kept (Settings: 25 to 500). An item's own password history is separate and unchanged.
// Sync: entries are merged by id (the newer change wins); a deleted entry is remembered by id and Clear history by its time, so another
// PC doesn't bring them back.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowKeys
{
    [DataContract]
    public class GenEntry
    {
        [DataMember] public string Id = Guid.NewGuid().ToString("N");
        [DataMember] public string Password = "";
        [DataMember] public DateTime Created = DateTime.Now;
        [DataMember] public DateTime Changed = DateTime.Now;
        [DataMember] public string Used = "";   // "Generator", or the login it went into ("Steam", "steampowered.com - saved from Hallow Browser")
    }

    public static class GenHistory
    {
        public const int DefaultKeep = 100;
        public static readonly int[] KeepChoices = { 25, 50, 100, 250, 500 };
        public const string OnlyCopied = "Generator";
        public static int Keep(KeysSettings s) { return s != null && KeepChoices.Contains(s.GenHistoryKeep) ? s.GenHistoryKeep : DefaultKeep; }
        public static int KeepNow = DefaultKeep;   // the setting, for the sync merge (set by the window)

        static List<GenEntry> List(VaultData d) { if (d.GenHistory == null) d.GenHistory = new List<GenEntry>(); return d.GenHistory; }
        // a generated password was copied or used: the newest first; the same password again updates its entry ("Generator" never
        // replaces a login it was already saved to)
        public static GenEntry Record(VaultData d, string pw, string used, int keep, DateTime now)
        {
            if (d == null || string.IsNullOrEmpty(pw)) return null;
            var l = List(d); var e = l.FirstOrDefault(x => x.Password == pw);
            if (e == null) { e = new GenEntry { Password = pw, Created = now, Changed = now, Used = used ?? OnlyCopied }; l.Insert(0, e); }
            else if (!string.IsNullOrEmpty(used) && (used != OnlyCopied || string.IsNullOrEmpty(e.Used))) { e.Used = used; e.Changed = now; }
            Trim(d, keep);
            return e;
        }
        // a login was saved with this password: if the generator made it, say where it went
        public static bool MarkUsed(VaultData d, string pw, string used, DateTime now)
        {
            if (d == null || d.GenHistory == null || string.IsNullOrEmpty(pw)) return false;
            var e = d.GenHistory.FirstOrDefault(x => x.Password == pw); if (e == null) return false;
            e.Used = used; e.Changed = now; return true;
        }
        public static void Trim(VaultData d, int keep)
        {
            if (d.GenHistory == null) return;
            keep = Math.Max(1, keep);
            if (d.GenHistory.Count > keep) d.GenHistory = d.GenHistory.OrderByDescending(x => x.Created).Take(keep).ToList();
        }
        public static bool Remove(VaultData d, string id)
        {
            if (d.GenHistory == null) return false;
            var e = d.GenHistory.FirstOrDefault(x => x.Id == id); if (e == null) return false;
            e.Password = ""; d.GenHistory.Remove(e);
            if (d.GenGone == null) d.GenGone = new List<string>();
            d.GenGone.Add(id); if (d.GenGone.Count > 1000) d.GenGone.RemoveRange(0, d.GenGone.Count - 1000);
            return true;
        }
        public static int Clear(VaultData d, DateTime now)
        {
            int n = d.GenHistory == null ? 0 : d.GenHistory.Count;
            if (d.GenHistory != null) { foreach (var e in d.GenHistory) e.Password = ""; d.GenHistory.Clear(); }
            d.GenClearedAt = now;
            return n;
        }
        // sync: both sides' entries by id (the newer change wins), without the deleted ones and those from before a Clear history
        public static void Merge(VaultData local, VaultData remote, int keep)
        {
            if (remote == null) return;
            var cleared = Max(local.GenClearedAt, remote.GenClearedAt);
            var gone = new HashSet<string>((local.GenGone ?? new List<string>()).Concat(remote.GenGone ?? new List<string>()));
            var all = new Dictionary<string, GenEntry>();
            foreach (var e in (local.GenHistory ?? new List<GenEntry>()).Concat(remote.GenHistory ?? new List<GenEntry>()))
            {
                if (e == null || gone.Contains(e.Id) || (cleared.HasValue && e.Created <= cleared.Value)) continue;
                GenEntry have; if (!all.TryGetValue(e.Id, out have) || e.Changed > have.Changed) all[e.Id] = e;
            }
            local.GenHistory = all.Values.OrderByDescending(x => x.Created).Take(Math.Max(1, keep)).ToList();
            if (local.GenHistory.Count == 0 && local.GenHistory != null && remote.GenHistory == null && cleared == null && gone.Count == 0) local.GenHistory = null;
            local.GenGone = gone.Count == 0 ? null : gone.Skip(Math.Max(0, gone.Count - 1000)).ToList();
            local.GenClearedAt = cleared;
        }
        static DateTime? Max(DateTime? a, DateTime? b) { return !a.HasValue ? b : !b.HasValue ? a : a.Value > b.Value ? a : b; }
        public static string When(DateTime t, DateTime now)
        {
            if (t.Date == now.Date) return "Today " + t.ToString("HH:mm");
            if (t.Date == now.Date.AddDays(-1)) return "Yesterday " + t.ToString("HH:mm");
            return t.ToString(t.Year == now.Year ? "d MMM HH:mm" : "d MMM yyyy");
        }
    }

    public partial class MainWindow
    {
        void GenRecord(string pw, string used)
        {
            if (vault == null || string.IsNullOrEmpty(pw)) return;
            GenHistory.Record(vault.Data, pw, used, GenHistory.Keep(S), DateTime.Now);
            try { vault.Save(); } catch { }
        }
        static string UsedFor(Item it) { var host = it.Urls.Count > 0 ? Domain.HostOf(it.Urls[0]) : null; return it.Title.Length > 0 ? it.Title : host ?? "a login"; }
        bool genHistoryView;   // the Generator page shows its History

        // the History view: back, the list (masked until the eye), copy, delete one, Clear history, how many to keep
        UIElement GenHistoryPage()
        {
            ScrollViewer sv; var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
            sv = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var head = new DockPanel();
            var back = new Button { Content = "←", Style = St("Ghost"), FontSize = 18, Padding = new Thickness(8, 0, 8, 2), Margin = new Thickness(0, 0, 8, 0), ToolTip = "Back to the generator" };
            back.Click += (s, e) => { genHistoryView = false; ShowMain(); };
            DockPanel.SetDock(back, Dock.Left); head.Children.Add(back);
            var list = vault == null ? new List<GenEntry>() : (vault.Data.GenHistory ?? new List<GenEntry>());
            if (list.Count > 0)
            {
                var clear = new Button { Content = "Clear history", Style = St("Ghost"), VerticalAlignment = VerticalAlignment.Center };
                clear.Click += (s, e) =>
                {
                    if (MessageBox.Show(this, "Clear the generator history?\n\nThe " + list.Count + " generated password" + (list.Count == 1 ? "" : "s") + " in it are removed from the vault (also on your other PCs when they sync). Your logins and their own password history aren't touched. This can't be undone.", "Clear history", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    var n = GenHistory.Clear(vault.Data, DateTime.Now); try { vault.Save(); } catch { }
                    Toast("Cleared " + n + " generated password" + (n == 1 ? "" : "s") + "."); ShowMain();
                };
                DockPanel.SetDock(clear, Dock.Right); head.Children.Add(clear);
            }
            head.Children.Add(new TextBlock { Text = "Generator history", FontSize = 22, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(head);
            sp.Children.Add(new TextBlock { Text = "Passwords the generator made that you copied or used - kept encrypted in your vault and synced with it. Your logins' own password history is separate.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 14) });
            if (list.Count == 0) sp.Children.Add(Card(new TextBlock { Text = "Nothing yet. Copy or use a generated password and it shows here.", Foreground = Muted, TextWrapping = TextWrapping.Wrap }));
            var rows = new StackPanel(); var now = DateTime.Now;
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 0) };
                var bs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var pwText = new TextBlock { Text = new string('•', 12), FontFamily = new FontFamily(Readable.Mono), FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
                bool shown = false;
                var eye = new Button { Style = St("Ghost"), ToolTip = "Show", Padding = new Thickness(6, 3, 6, 3), Content = Icons.Make("eye", 14, Muted) };
                eye.Click += (s, a) => { shown = !shown; if (shown) Readable.Fill(pwText, e.Password); else { pwText.Inlines.Clear(); pwText.Text = new string('•', 12); } eye.Content = Icons.Make(shown ? "eye-slash" : "eye", 14, Muted); eye.ToolTip = shown ? "Hide" : "Show"; };
                var cp = new Button { Style = St("Ghost"), ToolTip = "Copy", Padding = new Thickness(6, 3, 6, 3), Content = Icons.Make("copy", 14, Muted) };
                cp.Click += (s, a) => { if (SafeClip.Copy(e.Password)) Toast("Copied - the clipboard clears in " + SafeClip.ClearText + "."); };
                var del = new Button { Style = St("Ghost"), ToolTip = "Delete from the history", Padding = new Thickness(6, 3, 6, 3), Content = Icons.Make("trash-can", 14, Muted) };
                del.Click += (s, a) => { if (GenHistory.Remove(vault.Data, e.Id)) { try { vault.Save(); } catch { } Toast("Deleted from the generator history."); ShowMain(); } };
                bs.Children.Add(eye); bs.Children.Add(cp); bs.Children.Add(del);
                DockPanel.SetDock(bs, Dock.Right); row.Children.Add(bs);
                var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                tx.Children.Add(pwText);
                tx.Children.Add(new TextBlock { Text = GenHistory.When(e.Created, now) + "  -  " + (e.Used == GenHistory.OnlyCopied || string.IsNullOrEmpty(e.Used) ? "Generator (copied)" : e.Used), Foreground = Muted, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis });
                row.Children.Add(tx);
                var b = new Border { Padding = new Thickness(14, 9, 8, 9), Child = row, BorderThickness = new Thickness(0, i == 0 ? 0 : 1, 0, 0), BorderBrush = (Brush)FindResource("Line") };
                rows.Children.Add(b);
            }
            if (list.Count > 0) sp.Children.Add(new Border { Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(10), Child = rows, Margin = new Thickness(0, 0, 0, 12) });
            var keep = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            keep.Children.Add(new TextBlock { Text = "Keep the last", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            foreach (var n in GenHistory.KeepChoices)
            {
                var nn = n; var pill = new Button { Content = n.ToString(), Style = St(GenHistory.Keep(S) == n ? "PillOn" : "Pill"), Margin = new Thickness(0, 0, 6, 0) };
                pill.Click += (s, a) => { S.GenHistoryKeep = nn; S.Save(); GenHistory.KeepNow = nn; if (vault != null) { GenHistory.Trim(vault.Data, nn); try { vault.Save(); } catch { } } ShowMain(); };
                keep.Children.Add(pill);
            }
            sp.Children.Add(keep);
            return sv;
        }
    }
}
