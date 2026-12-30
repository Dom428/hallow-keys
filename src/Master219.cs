// Hallow Keys 2.19 - stronger master passwords and readable passwords.
//  - The master password rule (new vault, Change master password, after the recovery code, and after Start over): at least 12 characters
//    with a letter, a number and a symbol. A live checklist and a strength meter under the box; Create / OK stay disabled until it passes.
//  - Vaults made before keep working: after an unlock with a master password that doesn't pass, one quiet card on the Vault page asks you
//    to change it ("Not now" hides it for 7 days). Unlock is never blocked. Only "passes or not" is kept, in memory - never the password,
//    its length or anything about it, and nothing is logged or written.
//  - Readable passwords (like NordPass): wherever a password is shown in clear, a monospace font (Consolas: a slashed zero, a 1 that
//    isn't an l or an I), digits in one colour, symbols in another, letters as text. Copy still copies the plain text.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace HallowKeys
{
    public static class MasterRule
    {
        public const int MinLength = 12;
        public struct Check { public bool Length, Letter, Digit, Symbol; public bool Passes { get { return Length && Letter && Digit && Symbol; } } }
        public static bool IsSymbol(char c) { return !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c) && !char.IsControl(c); }
        public static Check Of(string pw)
        {
            var c = new Check();
            if (string.IsNullOrEmpty(pw)) return c;
            int n = 0;
            foreach (var ch in pw) { if (char.IsLowSurrogate(ch)) continue; n++; if (char.IsLetter(ch)) c.Letter = true; else if (char.IsDigit(ch)) c.Digit = true; else if (IsSymbol(ch)) c.Symbol = true; }
            c.Length = n >= MinLength;
            return c;
        }
        public static bool Passes(string pw) { return Of(pw).Passes; }
        // the master password as UTF-8 bytes (the unlock path never makes a string of it): decoded into a char array that is wiped after
        public static bool Passes(byte[] utf8)
        {
            if (utf8 == null || utf8.Length == 0) return false;
            char[] chars = null;
            try
            {
                chars = System.Text.Encoding.UTF8.GetChars(utf8);
                var c = new Check(); int n = 0;
                foreach (var ch in chars) { if (char.IsLowSurrogate(ch)) continue; n++; if (char.IsLetter(ch)) c.Letter = true; else if (char.IsDigit(ch)) c.Digit = true; else if (IsSymbol(ch)) c.Symbol = true; }
                c.Length = n >= MinLength;
                return c.Passes;
            }
            catch { return false; }
            finally { if (chars != null) Array.Clear(chars, 0, chars.Length); }
        }
        public const string Rule = "At least 12 characters, with letters, a number and a symbol.";
        public const string Weak = "Your master password is weaker than Hallow Keys now asks for - change it";
    }

    public static class Readable
    {
        public const string Mono = "Consolas";   // a slashed zero; 1, l and I are clearly different
        public static string KindOf(char c) { return char.IsDigit(c) ? "digit" : char.IsLetter(c) ? "letter" : "symbol"; }
        static Brush Digit { get { return MainWindow.B(Look.IsLight ? "#1565C0" : "#5AB4F0"); } }
        static Brush Symbol { get { return MainWindow.B(Look.IsLight ? "#B0306A" : "#F07AAE"); } }
        // fills a TextBlock with the password as coloured runs (one run per group of the same kind)
        public static void Fill(TextBlock tb, string pw)
        {
            tb.Inlines.Clear(); tb.FontFamily = new FontFamily(Mono);
            if (string.IsNullOrEmpty(pw)) return;
            int i = 0;
            while (i < pw.Length)
            {
                var k = KindOf(pw[i]); int j = i + 1;
                while (j < pw.Length && KindOf(pw[j]) == k) j++;
                var r = new Run(pw.Substring(i, j - i));
                if (k == "digit") r.Foreground = Digit; else if (k == "symbol") r.Foreground = Symbol;
                tb.Inlines.Add(r); i = j;
            }
        }
        public static TextBlock Make(string pw, double size)
        {
            var tb = new TextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            Fill(tb, pw); return tb;
        }
        // the text of the runs again (tests: the colours never change the characters)
        public static string TextOf(TextBlock tb) { return string.Concat(tb.Inlines.OfType<Run>().Select(r => r.Text)); }
    }

    // the generator's output: the password drawn readable in a field-like box; Text is the plain text (Copy uses it)
    public class OutputBox
    {
        public readonly Border View; readonly TextBlock tb; string text = "";
        public string Text { get { return text; } set { text = value ?? ""; Readable.Fill(tb, text); } }
        public TextBlock Block { get { return tb; } }
        public OutputBox()
        {
            tb = new TextBlock { FontSize = 16, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            View = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 6, 12, 6), MinHeight = 38, Child = tb };
            View.SetResourceReference(Border.BackgroundProperty, "Bg"); View.SetResourceReference(Border.BorderBrushProperty, "Line");
            System.Windows.Automation.AutomationProperties.SetName(View, "Generated password");
        }
    }

    public partial class MainWindow
    {
        bool masterWeak;   // v2.19: the master password used for this unlock doesn't pass the rule (only this yes/no, in memory)

        // the checklist and meter under a new master password; enable = what may only be clicked once it passes
        public static StackPanel MasterChecklist(PasswordBox p1, Action<bool> enable)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            var bar = new Grid { Height = 4, Margin = new Thickness(0, 0, 0, 4) };
            var track = new Border { CornerRadius = new CornerRadius(2), Background = (Brush)Application.Current.FindResource("Line") };
            var fill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            bar.Children.Add(track); bar.Children.Add(fill); sp.Children.Add(bar);
            var rating = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.FindResource("Muted") }; sp.Children.Add(rating);
            var list = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; sp.Children.Add(list);
            Func<string, TextBlock> line = t => { var x = new TextBlock { FontSize = 12, Margin = new Thickness(0, 0, 14, 2) }; list.Children.Add(x); return x; };
            TextBlock l1 = line("12+ characters"), l2 = line("a letter"), l3 = line("a number"), l4 = line("a symbol");
            Action<TextBlock, bool, string> mark = (x, ok, t) => { x.Text = (ok ? "✓ " : "○ ") + t; x.Foreground = ok ? B("#6ED28C") : (Brush)Application.Current.FindResource("Muted"); };
            Action upd = () =>
            {
                var pw = p1.Password; var c = MasterRule.Of(pw);
                mark(l1, c.Length, "12+ characters"); mark(l2, c.Letter, "a letter"); mark(l3, c.Digit, "a number"); mark(l4, c.Symbol, "a symbol");
                var bits = pw.Length == 0 ? 0 : Health.Bits(pw);
                var frac = Math.Max(0, Math.Min(1, bits / 100.0));
                fill.Width = Math.Max(0, (bar.ActualWidth > 0 ? bar.ActualWidth : 300) * frac);
                fill.Background = B(!c.Passes ? "#F0BE5A" : bits < 60 ? "#E0A030" : "#6ED28C");
                rating.Text = pw.Length == 0 ? "Strength" : !c.Passes ? "Not yet - it needs all four below" : "Strength: " + Health.Rating(bits).ToLowerInvariant();
                pw = null;
                if (enable != null) enable(c.Passes);
            };
            p1.PasswordChanged += (s, e) => upd();
            bar.SizeChanged += (s, e) => upd();
            upd();
            return sp;
        }

        // the quiet card on the Vault page after an unlock with a master password that's weaker than the rule
        void WeakMasterBanner(DockPanel main)
        {
            if (vault == null || !masterWeak || !string.IsNullOrEmpty(lastSearch)) return;
            if (DateTime.Now < ParseTime(S.WeakMasterSnoozeUntil)) return;
            var card = new Border { Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 12, 14, 12), Margin = new Thickness(0, 0, 0, 12) };
            var d = new DockPanel(); card.Child = d;
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            var b1 = new Button { Content = "Change it", Style = St("Btn") }; b1.Click += (s, e) => ChangeMasterPassword(false); btns.Children.Add(b1);
            var b2 = new Button { Content = "Not now", Style = St("Ghost"), Margin = new Thickness(6, 0, 0, 0), ToolTip = "Hides this for 7 days" };
            b2.Click += (s, e) => { S.WeakMasterSnoozeUntil = DateTime.Now.AddDays(7).ToString("o"); S.Save(); ShowMain(); }; btns.Children.Add(b2);
            DockPanel.SetDock(btns, Dock.Right); d.Children.Add(btns);
            FoldButtons(card, d, btns);
            var ic = Icons.Make("shield-halved", 18, B("#F0BE5A")); ic.VerticalAlignment = VerticalAlignment.Center; ic.Margin = new Thickness(0, 0, 12, 0); d.Children.Add(ic);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            tx.Children.Add(new TextBlock { Text = MasterRule.Weak, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            tx.Children.Add(new TextBlock { Text = MasterRule.Rule + " Your vault works as it is - this only makes it harder to guess.", Foreground = Muted, TextWrapping = TextWrapping.Wrap });
            d.Children.Add(tx);
            DockPanel.SetDock(card, Dock.Top); main.Children.Add(card);
        }
    }
}
