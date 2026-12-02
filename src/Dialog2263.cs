// Hallow Keys 2.26.3 - Keys' own dialog instead of Windows' message box ("why is it not part of the app?").
//  - Inside a Keys window: the window dims and a card in the middle asks. It's an adorner over the window's content, so nothing in the
//    window is moved or rebuilt; the content is disabled until it's answered (no clicks, keys or shortcuts reach it). The code that asked
//    waits for the answer in a nested dispatcher frame - the way Window.ShowDialog and MessageBox wait - so every caller keeps its old
//    flow and answer.
//  - No visible Keys window (started in the tray, minimised, or a window that's itself disabled): a small borderless themed window with
//    the same card, shown modally (Fit.ShowDialog).
//  - Verb buttons ("Delete for good" / "Cancel"), never Yes / No. The safe button is focused first; permanent actions are red.
//    Esc, closing the window or Keys locking = the cancel answer; Enter = the focused button; Left / Right and Tab move between buttons.
//  - Light and dark from the theme brushes; the card fits narrow windows (the message scrolls, the buttons wrap and stay on the card).
//  - Tests: Dlg.Answer gets each dialog (built, never shown) and answers it. With a test folder and HALLOW_KEYS_TEST_NOSHOW nothing is
//    ever shown - the cancel answer comes back; --snap never shows one either.
//  The one MessageBox left in src is KeysGuard.Refuse (Guard2181.cs): a test build started without its test folder, before there is any
//  Application or theme to draw with - the documented last resort.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace HallowKeys
{
    // one button: its label (a verb) and how it looks
    public class DlgButton
    {
        public string Label = "";
        public string Kind = "plain";   // "accent": the one go-ahead; "danger": permanent or destructive (red); "plain": cancel / not now / OK
        public Button Control;          // the built button
        public DlgButton(string label, string kind) { Label = label; Kind = kind; }
    }

    public class KeysDialog
    {
        public string Title = "", Message = "", Details;
        public string Tone = "info";   // info, question, warning, danger, error - the icon by the title (none for info / question)
        public bool Mono;              // details in a fixed-width font (fingerprints, links)
        // v2.27: something to fill in on the card (the master password, a Secret Key) under the message - Enter in it answers EnterIndex
        // (-1: the focused button), arrows and Left / Right stay in it, and FirstFocus gets the focus instead of the safe button
        public FrameworkElement Extra;
        public UIElement FirstFocus;
        public int EnterIndex = -1;
        public readonly List<DlgButton> Buttons = new List<DlgButton>();
        public int CancelIndex;        // Esc, closing the window, locking
        public int FocusIndex;         // focused first: the safe one
        public int Current = -1;       // the button with the focus now
        public int Result = -1;        // the answer (a button's index)
        public Border Card;            // the built card (tests look at it)
        public Window Host;            // where it's shown
        internal Action<int> Done;

        public bool IsDanger { get { return Buttons.Any(b => b.Kind == "danger"); } }
        public DlgButton Focused { get { return Buttons[Current >= 0 ? Current : FocusIndex]; } }

        // the dialog's own keys (the tests press them too)
        public bool Press(Key k)
        {
            if (Buttons.Count == 0) return false;
            if (k == Key.Escape) { Answer(CancelIndex); return true; }
            if (k == Key.Enter) { Answer(Current >= 0 ? Current : FocusIndex); return true; }
            if (k == Key.Left || k == Key.Up) { Move(-1); return true; }
            if (k == Key.Right || k == Key.Down) { Move(1); return true; }
            return false;
        }
        public void Move(int by) { FocusButton(Math.Max(0, Math.Min(Buttons.Count - 1, (Current >= 0 ? Current : FocusIndex) + by))); }
        public void FocusButton(int i)
        {
            if (i < 0 || i >= Buttons.Count) return;
            Current = i; var c = Buttons[i].Control;
            if (c != null && c.IsVisible) { c.Focus(); Keyboard.Focus(c); }
        }
        public void Answer(int i)
        {
            if (Result >= 0 || i < 0 || i >= Buttons.Count) return;
            Result = i; if (Done != null) Done(i);
        }
    }

    public static class Dlg
    {
        // developer tests and --snap only (a test folder or --snap): gets each dialog, built but never shown, and answers it
        // (the index it returns, or a button it pressed itself; -1 = Esc)
        public static Func<KeysDialog, int> Answer;
        public static KeysDialog Last;   // the last dialog asked (tests)
        static readonly List<KeysDialog> open = new List<KeysDialog>();

        public static bool IsOpen(Window w) { return open.Any(d => d.Host == w); }
        // Keys locked (or the window went away): every open dialog gets its cancel answer
        public static void CancelAll() { foreach (var d in open.ToList()) d.Answer(d.CancelIndex); }
        static bool NoShow { get { return KeysSettings.TestDir != null && Environment.GetEnvironmentVariable("HALLOW_KEYS_TEST_NOSHOW") == "1"; } }

        // ---- the ways Keys asks
        // a question with a go-ahead (accent, or red when danger) and a safe answer (focused first, Esc). True = the go-ahead.
        public static bool Confirm(Window owner, string title, string message, string yes, string no = "Cancel", bool danger = false, string details = null, string tone = null, bool mono = false)
        {
            var d = Make(title, message, details, tone ?? (danger ? "danger" : "question"), new DlgButton(yes, danger ? "danger" : "accent"), new DlgButton(no, "plain"));
            d.CancelIndex = 1; d.FocusIndex = 1; d.Mono = mono;
            return Show(owner, d) == 0;
        }
        // something to read, with one OK
        public static void Info(Window owner, string title, string message, string details = null, string tone = "info", string ok = "OK", bool mono = false)
        {
            var d = Make(title, message, details, tone, new DlgButton(ok, "plain")); d.Mono = mono;
            Show(owner, d);
        }
        public static KeysDialog Make(string title, string message, string details, string tone, params DlgButton[] buttons)
        {
            var d = new KeysDialog { Title = title ?? "", Message = message ?? "", Details = details, Tone = tone ?? "info" };
            d.Buttons.AddRange(buttons);
            return d;
        }

        // shows it and waits for the answer (a button's index)
        public static int Show(Window owner, KeysDialog d)
        {
            Build(d); Last = d;
            if (Answer != null && (KeysSettings.TestDir != null || Snap.On))
            {
                int a = -1; try { a = Answer(d); } catch { }
                if (d.Result < 0) d.Answer(a >= 0 ? a : d.CancelIndex);
                return d.Result;
            }
            if (Snap.On || NoShow) return d.CancelIndex;   // never on the screen in pictures and tests
            var content = owner != null ? owner.Content as UIElement : null;
            bool inWindow = owner != null && content != null && owner.IsVisible && owner.IsEnabled && owner.WindowState != WindowState.Minimized && AdornerLayer.GetAdornerLayer(content) != null;
            int r = inWindow ? InWindow(owner, content, d) : OwnWindow(owner, d);
            return r >= 0 ? r : d.CancelIndex;
        }

        // ---- the card: title (with an icon for warnings), the message, optional details, the buttons
        public static void Build(KeysDialog d)
        {
            if (d.Buttons.Count == 0) d.Buttons.Add(new DlgButton("OK", "plain"));
            d.CancelIndex = Math.Max(0, Math.Min(d.Buttons.Count - 1, d.CancelIndex));
            d.FocusIndex = Math.Max(0, Math.Min(d.Buttons.Count - 1, d.FocusIndex));
            var card = new Border { Background = Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(24, 20, 24, 18), MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16), BorderBrush = Res("Line"), BorderThickness = new Thickness(Look.IsLight ? 1 : 0), Tag = "keys-dialog",
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Direction = 270, Opacity = Look.IsLight ? 0.18 : 0.45, Color = Colors.Black } };
            KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetControlTabNavigation(card, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetDirectionalNavigation(card, KeyboardNavigationMode.Cycle);
            AutomationProperties.SetName(card, d.Title);
            var g = new Grid(); card.Child = g;
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            // title
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            string icon = d.Tone == "danger" ? "trash-can" : d.Tone == "warning" || d.Tone == "error" ? "triangle-exclamation" : null;
            if (icon != null)
            {
                var ic = Icons.Make(icon, 17, MainWindow.B(d.Tone == "warning" ? "#F0BE5A" : "#FF6B6B")); ic.Margin = new Thickness(0, 2, 12, 0); ic.VerticalAlignment = VerticalAlignment.Top; ic.Tag = "tone-" + d.Tone;
                DockPanel.SetDock(ic, Dock.Left); head.Children.Add(ic);
            }
            head.Children.Add(new TextBlock { Text = d.Title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = Res("Text") });
            Grid.SetRow(head, 0); g.Children.Add(head);
            // message and details (scroll when the window is small)
            var body = new StackPanel();
            if (d.Message.Length > 0) body.Children.Add(new TextBlock { Text = d.Message, TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 19, Foreground = Res("Text") });
            if (!string.IsNullOrEmpty(d.Details))
            {
                var tb = new TextBox { Text = d.Details, IsReadOnly = true, IsTabStop = false, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Res("Text"), CaretBrush = Res("Text"), TextWrapping = TextWrapping.Wrap, FontSize = 12, Padding = new Thickness(0), Tag = "details" };
                if (d.Mono) { tb.FontFamily = new FontFamily("Consolas"); tb.FontSize = 12.5; }
                body.Children.Add(new Border { Background = Res("PanelHi"), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, d.Message.Length > 0 ? 12 : 0, 0, 0), Child = tb });
            }
            if (d.Extra != null) { if (d.Extra.Parent is Panel) ((Panel)d.Extra.Parent).Children.Remove(d.Extra); d.Extra.Margin = new Thickness(0, body.Children.Count > 0 ? 12 : 0, 0, 0); body.Children.Add(d.Extra); }   // v2.27
            var sv = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            Grid.SetRow(sv, 1); g.Children.Add(sv);
            // buttons: right-aligned, wrapping on a narrow card; the focused one gets an accent ring (always, not only after Tab)
            var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, -4, 0) };
            var ringOn = MainWindow.B(Program.AccentHex);
            for (int i = 0; i < d.Buttons.Count; i++)
            {
                var bd = d.Buttons[i]; int idx = i;
                var b = new Button { Content = bd.Label, Style = (Style)Application.Current.FindResource(bd.Kind == "danger" ? "Danger" : bd.Kind == "accent" ? "Accent" : "Btn"), MinWidth = 96, Padding = new Thickness(14, 7, 14, 7), FocusVisualStyle = null, Tag = "dlg-" + bd.Kind };
                var ring = new Border { BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(10), Padding = new Thickness(1), BorderBrush = Brushes.Transparent, Child = b, Margin = new Thickness(4, 4, 0, 0) };
                b.IsKeyboardFocusedChanged += (s, e) => { ring.BorderBrush = b.IsKeyboardFocused ? ringOn : Brushes.Transparent; if (b.IsKeyboardFocused) d.Current = idx; };
                b.Click += (s, e) => d.Answer(idx);
                bd.Control = b; row.Children.Add(ring);
            }
            Grid.SetRow(row, 2); g.Children.Add(row);
            card.PreviewKeyDown += (s, e) =>
            {
                var mods = Keyboard.Modifiers;
                if (mods != ModifierKeys.None) return;
                bool inExtra = d.Extra != null && d.Extra.IsKeyboardFocusWithin && !(Keyboard.FocusedElement is Button);   // v2.27: typing in the card's box
                if (inExtra && e.Key == Key.Enter) { var i = d.EnterIndex >= 0 ? d.EnterIndex : (d.Current >= 0 ? d.Current : d.FocusIndex); if (i >= 0 && i < d.Buttons.Count && d.Buttons[i].Control != null && !d.Buttons[i].Control.IsEnabled) { e.Handled = true; return; } d.Answer(i); e.Handled = true; return; }
                if (inExtra && e.Key != Key.Escape) return;
                if (e.Key == Key.Escape || e.Key == Key.Enter || e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down) { if (d.Press(e.Key)) e.Handled = true; }
            };
            d.Card = card;
        }
        // the dim over the window, with the card in the middle (also used for --snap pictures)
        public static FrameworkElement Overlay(KeysDialog d)
        {
            if (d.Card == null) Build(d);
            var dim = new Grid { Background = new SolidColorBrush(Look.IsLight ? Color.FromArgb(105, 30, 26, 38) : Color.FromArgb(150, 0, 0, 0)), Tag = "keys-dialog-dim" };
            TextElement.SetForeground(dim, Res("Text")); TextElement.SetFontFamily(dim, new FontFamily("Segoe UI")); TextElement.SetFontSize(dim, 12.5);
            dim.Children.Add(d.Card);
            return dim;
        }
        static Brush Res(string k) { return (Brush)Application.Current.FindResource(k); }

        // ---- in the Keys window: an adorner over its content, which is disabled meanwhile; a nested frame waits for the answer
        static int InWindow(Window host, UIElement content, KeysDialog d)
        {
            var layer = AdornerLayer.GetAdornerLayer(content);
            var overlay = Overlay(d);
            var ad = new DlgAdorner(content, overlay);
            var focusBefore = Keyboard.FocusedElement as UIElement;
            var below = open.LastOrDefault(x => x.Host == host);
            bool wasEnabled = content.IsEnabled;
            var frame = new DispatcherFrame();
            d.Host = host; d.Done = i => frame.Continue = false;
            CancelEventHandler closing = (s, e) => d.Answer(d.CancelIndex);   // the main window keeps itself open and only cancels (App.cs)
            DependencyPropertyChangedEventHandler hidden = (s, e) => { if (!host.IsVisible) d.Answer(d.CancelIndex); };
            EventHandler closed = (s, e) => d.Answer(d.CancelIndex);
            SizeChangedEventHandler resized = (s, e) => ad.InvalidateMeasure();
            host.Closing += closing; host.IsVisibleChanged += hidden; host.Closed += closed; host.SizeChanged += resized;
            open.Add(d);
            try
            {
                content.IsEnabled = false;
                if (below != null && below.Card != null) below.Card.IsEnabled = false;
                layer.Add(ad);
                host.Dispatcher.BeginInvoke(new Action(() => { if (d.Result < 0) { if (d.FirstFocus != null && d.FirstFocus.IsVisible) { d.FirstFocus.Focus(); Keyboard.Focus(d.FirstFocus); } else d.FocusButton(d.FocusIndex); } }), DispatcherPriority.Input);
                if (d.Result < 0) Dispatcher.PushFrame(frame);
            }
            finally
            {
                host.Closing -= closing; host.IsVisibleChanged -= hidden; host.Closed -= closed; host.SizeChanged -= resized;
                layer.Remove(ad); open.Remove(d);
                if (below != null && below.Card != null) below.Card.IsEnabled = true;
                content.IsEnabled = wasEnabled;
                if (below != null) below.FocusButton(below.Current >= 0 ? below.Current : below.FocusIndex);
                else if (focusBefore != null && focusBefore.IsVisible && PresentationSource.FromVisual(focusBefore) != null) Keyboard.Focus(focusBefore);
            }
            return d.Result;
        }

        // ---- no Keys window to dim: a small borderless themed window with the card (modal; on the taskbar when it has no owner)
        static int OwnWindow(Window owner, KeysDialog d)
        {
            var w = OwnWindowFor(owner, d);
            bool closing = false;
            d.Host = w; d.Done = i => { if (!closing) w.Close(); };
            w.Closing += (s, e) => { closing = true; if (d.Result < 0) d.Answer(d.CancelIndex); };
            w.Loaded += (s, e) => w.Dispatcher.BeginInvoke(new Action(() => { if (d.Result < 0) { w.Activate(); if (d.FirstFocus != null && d.FirstFocus.IsVisible) { d.FirstFocus.Focus(); Keyboard.Focus(d.FirstFocus); } else d.FocusButton(d.FocusIndex); } }), DispatcherPriority.Input);
            open.Add(d);
            try { Fit.ShowDialog(w); }
            finally { open.Remove(d); }
            return d.Result;
        }
        // the small window itself (also for --snap pictures): the card, a thin line around it, rounded corners on Windows 11, dragged by the card
        public static Window OwnWindowFor(Window owner, KeysDialog d)
        {
            if (d.Card == null) Build(d);
            bool owned = owner != null && owner.IsVisible && owner.WindowState != WindowState.Minimized;
            var w = new Window { Title = d.Title.Length > 0 ? d.Title : "Hallow Keys", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight,
                ShowInTaskbar = !owned, Owner = owned ? owner : null, WindowStartupLocation = owned ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = Res("Panel"), Foreground = Res("Text"), FontFamily = new FontFamily("Segoe UI"), FontSize = 12.5, BorderBrush = Res("Line"), BorderThickness = new Thickness(1) };
            try { w.Icon = MainWindow.AppIcon(); } catch { }
            var card = d.Card; card.Margin = new Thickness(0); card.Effect = null; card.BorderThickness = new Thickness(0); card.CornerRadius = new CornerRadius(0); card.Width = 440; card.MaxWidth = double.PositiveInfinity;
            w.Content = card; Look.Track(w);
            w.SourceInitialized += (s, e) => { try { int round = 2; DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 33, ref round, 4); } catch { } };   // Windows 11: rounded corners
            card.MouseLeftButtonDown += (s, e) => { try { if (e.ButtonState == MouseButtonState.Pressed) w.DragMove(); } catch { } };
            return w;
        }        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

        // the overlay as an adorner: drawn over the window's content, the same size, without moving the content
        class DlgAdorner : Adorner
        {
            readonly FrameworkElement child;
            public DlgAdorner(UIElement on, FrameworkElement c) : base(on) { child = c; AddVisualChild(c); }
            protected override int VisualChildrenCount { get { return 1; } }
            protected override Visual GetVisualChild(int index) { return child; }
            protected override Size MeasureOverride(Size constraint) { var s = AdornedElement.RenderSize; child.Measure(s); return s; }
            protected override Size ArrangeOverride(Size finalSize) { child.Arrange(new Rect(AdornedElement.RenderSize)); return AdornedElement.RenderSize; }
        }
    }
}

namespace HallowKeys
{
    public partial class MainWindow
    {
        Action<Window, Button> snapEmergency;   // --snap only: gets the emergency package dialog instead of a picture of it

        // ---- --snap pictures (made-up items only; every dialog is answered Cancel, so nothing is deleted, exported or saved)
        void Snap2263(MainWindow unused)
        {
            var dir = snapDir; var keep = Dlg.Answer;
            KeysDialog got = null; Dlg.Answer = d => { got = d; return -1; };
            Func<string, string> at = n => System.IO.Path.Combine(dir, n + ".png");
            try
            {
                foreach (var width in new[] { 1180, 980 })
                {
                    var sfx = width < 1000 ? "-narrow" : "";
                    var w = new MainWindow(false, true); w.vault = new Vault { Data = FakeData() };
                    w.S.SyncOn = false; w.S.SafetySnoozeUntil = DateTime.Now.AddDays(7).ToString("o"); w.S.OrganizeCardUntil = DateTime.Now.AddDays(7).ToString("o");
                    // Trash: delete one item for good, then empty the trash (the red button, Cancel focused)
                    w.view = "trash"; w.ShowMain();
                    got = null; Press(All<Button>(w.root).FirstOrDefault(b => (b.Content as string) == "Delete forever")); SnapDialog(w, got, at("v2263-delete-for-good" + sfx), width, 700);
                    got = null; Press(All<Button>(w.root).FirstOrDefault(b => (b.Content as string) == "Empty trash")); SnapDialog(w, got, at("v2263-empty-trash" + sfx), width, 700);
                    // the list: two picked items to the trash (can be restored: the accent button)
                    w.view = "all"; w.picked.Add(w.vault.Data.Items[1].Id); w.picked.Add(w.vault.Data.Items[2].Id); w.ShowMain();
                    got = null; w.BulkTrash(); SnapDialog(w, got, at("v2263-move-to-trash" + sfx), width, 700); w.picked.Clear();
                    // a plain CSV export (a warning; the long text scrolls on a small window)
                    w.view = "transfer"; w.ShowMain(); got = null; w.ExportCsv(); SnapDialog(w, got, at("v2263-csv-export" + sfx), width, 700);
                    // a new recovery code
                    w.view = "safety"; w.ShowMain(); got = null; w.NewRecoverySheet(); SnapDialog(w, got, at("v2263-new-recovery-code" + sfx), width, 700);
                    // the lock screen: the crash notice over it
                    var l = new MainWindow(false, true); l.snapVaultExists = true; l.ShowLock();
                    got = null; l.AskCrashReport(); SnapDialog(l, got, at("v2263-crash-on-lock" + sfx), width, 700); l.Close();
                    // an error inside another dialog: the emergency package window dims, not the main one
                    w.snapEmergency = (ew, ok) => { got = null; Press(ok); SnapDialog(ew, got, at("v2263-emergency-error" + sfx), width < 1000 ? 460 : 560, 0); };
                    w.MakeEmergency(); w.snapEmergency = null;
                    w.Close();
                }
                // no Keys window to dim (started in the tray): the crash notice in its own small window
                var t = new MainWindow(false, true); got = null; t.AskCrashReport();
                var ow = Dlg.OwnWindowFor(null, got); Snap.Save(ow, at("v2263-own-window"), 442, 0); ow.Content = null; t.Close();
                // details (a fingerprint, a file path) and a tiny window: the card wraps, the message scrolls, the buttons stay
                var s = new MainWindow(false, true); s.vault = new Vault { Data = FakeData() }; s.view = "all"; s.ShowMain();
                var dd = Dlg.Make("Add Pat Example?", "Check the fingerprint: ask them to read out the one on their Sharing page. It must be exactly this - if it's different, someone may have swapped the card, so don't add it.", "7F3A 91C2 0B5E D4A8 66F1 2C9D", "question", new DlgButton("It matches - add", "accent"), new DlgButton("Cancel", "plain"));
                dd.Mono = true; dd.CancelIndex = 1; dd.FocusIndex = 1; Dlg.Build(dd);
                SnapDialog(s, dd, at("v2263-details"), 980, 600);
                got = null; s.view = "transfer"; s.ShowMain(); s.ExportCsv(); SnapDialog(s, got, at("v2263-tiny"), 380, 360);
                s.Close();
            }
            finally { Dlg.Answer = keep; }
        }
        // the window with the dim and the card over it, as it looks on the screen (the card's focus ring on the safe button)
        static void SnapDialog(Window w, KeysDialog d, string path, double width, double height)
        {
            if (d == null || d.Card == null) return;
            var safe = d.Buttons[d.FocusIndex].Control; var ring = safe != null ? safe.Parent as Border : null;
            if (ring != null) ring.BorderBrush = B(Program.AccentHex);   // focused first (nothing has real focus in a picture)
            var c = w.Content as UIElement; w.Content = null;
            var g = new Grid(); var ov = Dlg.Overlay(d);
            bool en = c.IsEnabled; c.IsEnabled = false;
            g.Children.Add(c); g.Children.Add(ov); w.Content = g;
            try { Snap.Save(w, path, width, height); }
            finally { w.Content = null; g.Children.Clear(); ((Grid)ov).Children.Clear(); c.IsEnabled = en; w.Content = c; if (ring != null) ring.BorderBrush = Brushes.Transparent; }
        }
    }
}
