// Hallow Keys 2.18 - every dialog fits the screen it opens on.
//  - Pin(): the title stays at the top and the action buttons (Print / I've saved it / OK / Cancel...) at the bottom; only the part in
//    between scrolls, so the buttons are always on the screen.
//  - Apply(): caps the dialog to the work area (the screen minus the taskbar) of the monitor its owner is on - or the one under the mouse
//    when it has no owner - less a small edge, with that monitor's own DPI scaling, and centres it there (over its owner when that fits).
//  - Show() / ShowDialog(): the only way Keys opens a dialog, so the developer tests can take the built dialog instead (nothing on the screen).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace HallowKeys
{
    public static class Fit
    {
        public const double Edge = 16;   // DIPs kept free between a dialog and the screen's edge (or the taskbar)
        // developer tests only: a made-up work area (DIPs) instead of the real monitor's, and a hook that gets each dialog instead of showing it
        public static Rect? TestWork;
        public static Func<Window, bool> Intercept;

        // the dialog's StackPanel becomes: its first `head` children pinned at the top, its last `foot` children pinned at the bottom,
        // the rest in a ScrollViewer between them. The StackPanel's margin moves to the whole layout.
        // scroll = false: the middle scrolls by itself (a list) - it goes straight into the row that gets the space left
        public static Grid Pin(Window w, StackPanel sp, int head, int foot, bool scroll = true)
        {
            var g = new Grid { Margin = sp.Margin };
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var top = new StackPanel(); var bottom = new StackPanel();
            var kids = new List<UIElement>(); foreach (UIElement c in sp.Children) kids.Add(c);
            if (w.Content == sp) w.Content = null;
            sp.Children.Clear(); sp.Margin = new Thickness(0);
            for (int i = 0; i < kids.Count; i++)
            {
                if (i < head) top.Children.Add(kids[i]);
                else if (i >= kids.Count - foot) bottom.Children.Add(kids[i]);
                else sp.Children.Add(kids[i]);
            }
            UIElement body;
            if (!scroll && sp.Children.Count == 1) { body = sp.Children[0]; sp.Children.Clear(); }
            else body = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Tag = "fit-body" };
            Grid.SetRow(top, 0); Grid.SetRow(body, 1); Grid.SetRow(bottom, 2);
            g.Children.Add(top); g.Children.Add(body); g.Children.Add(bottom);
            w.Content = g;
            Apply(w);
            return g;
        }

        // caps and centres the dialog on its monitor (call once, before it's shown; Pin() calls it)
        public static void Apply(Window w)
        {
            if (w.ReadLocalValue(AppliedProperty) != DependencyProperty.UnsetValue) return;
            w.SetValue(AppliedProperty, true);
            Rect work = Rect.Empty;
            w.SourceInitialized += (s, e) => { work = WorkArea(w); Limit(w, work); };
            w.Loaded += (s, e) => { if (work.IsEmpty) { work = WorkArea(w); Limit(w, work); } Place(w, work, true); };
            w.SizeChanged += (s, e) => { if (!work.IsEmpty && w.IsLoaded) Place(w, work, false); };   // grew (a message, a longer list): stay inside the screen
        }
        static readonly DependencyProperty AppliedProperty = DependencyProperty.RegisterAttached("FitApplied", typeof(bool), typeof(Fit));

        // the largest the dialog may be on this work area
        public static void Limit(Window w, Rect work)
        {
            w.MaxWidth = Math.Max(240, work.Width - 2 * Edge);
            w.MaxHeight = Math.Max(200, work.Height - 2 * Edge);
            if (!double.IsNaN(w.Width) && w.Width > w.MaxWidth) w.Width = w.MaxWidth;
            if (!double.IsNaN(w.Height) && w.Height > w.MaxHeight) w.Height = w.MaxHeight;
        }

        // where a dialog of this size goes: centred over its owner when given (or the work area), then moved fully inside the work area
        public static Point Spot(Rect work, Size size, Rect? owner)
        {
            double cx = owner.HasValue ? owner.Value.Left + owner.Value.Width / 2 : work.Left + work.Width / 2;
            double cy = owner.HasValue ? owner.Value.Top + owner.Value.Height / 2 : work.Top + work.Height / 2;
            double x = cx - size.Width / 2, y = cy - size.Height / 2;
            x = Math.Max(work.Left + Edge, Math.Min(x, work.Right - Edge - size.Width));
            y = Math.Max(work.Top + Edge, Math.Min(y, work.Bottom - Edge - size.Height));
            if (size.Width > work.Width - 2 * Edge) x = work.Left + Math.Max(0, (work.Width - size.Width) / 2);
            if (size.Height > work.Height - 2 * Edge) y = work.Top + Math.Max(0, (work.Height - size.Height) / 2);
            return new Point(x, y);
        }
        static void Place(Window w, Rect work, bool centre)
        {
            if (work.IsEmpty || w.ActualWidth <= 0) return;
            var size = new Size(w.ActualWidth, w.ActualHeight);
            Rect? own = null;
            var o = w.Owner;
            if (centre && o != null && o.IsVisible && o.WindowState == WindowState.Normal) own = new Rect(o.Left, o.Top, o.ActualWidth, o.ActualHeight);
            Point p;
            if (centre) p = Spot(work, size, own);
            else
            {
                // keep where it is, just inside the screen
                p = new Point(w.Left, w.Top);
                if (p.X + size.Width > work.Right - Edge) p.X = work.Right - Edge - size.Width;
                if (p.Y + size.Height > work.Bottom - Edge) p.Y = work.Bottom - Edge - size.Height;
                p.X = Math.Max(work.Left + Math.Min(Edge, Math.Max(0, (work.Width - size.Width) / 2)), p.X);
                p.Y = Math.Max(work.Top + Math.Min(Edge, Math.Max(0, (work.Height - size.Height) / 2)), p.Y);
            }
            if (Math.Abs(w.Left - p.X) > 0.5) w.Left = p.X;
            if (Math.Abs(w.Top - p.Y) > 0.5) w.Top = p.Y;
        }

        // the work area (DIPs) of the monitor the owner is on, or the one under the mouse; with that monitor's DPI
        public static Rect WorkArea(Window w)
        {
            if (TestWork.HasValue) return TestWork.Value;
            try
            {
                IntPtr mon = IntPtr.Zero;
                var o = w.Owner;
                if (o != null) { var h = new WindowInteropHelper(o).Handle; if (h != IntPtr.Zero) mon = MonitorFromWindow(h, 2); }
                if (mon == IntPtr.Zero) { POINT pt; if (GetCursorPos(out pt)) mon = MonitorFromPoint(pt, 2); }
                if (mon == IntPtr.Zero) { var h = new WindowInteropHelper(w).Handle; if (h != IntPtr.Zero) mon = MonitorFromWindow(h, 2); }
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi))
                {
                    double sx, sy; Scale(w, mon, out sx, out sy);
                    var r = mi.rcWork;
                    return Dips(r.Left, r.Top, r.Right, r.Bottom, sx * 96, sy * 96);
                }
            }
            catch { }
            return SystemParameters.WorkArea;   // the primary monitor's (system DPI)
        }
        // a work area in device pixels -> DIPs at that monitor's DPI (1920 x 1040 at 150% = 144 DPI -> 1280 x 693)
        public static Rect Dips(int left, int top, int right, int bottom, double dpiX, double dpiY)
        {
            double sx = dpiX > 0 ? dpiX / 96.0 : 1, sy = dpiY > 0 ? dpiY / 96.0 : 1;
            return new Rect(left / sx, top / sy, (right - left) / sx, (bottom - top) / sy);
        }
        // device pixels per DIP on that monitor: its own DPI (Windows 8.1+), else what WPF uses for this window
        static void Scale(Window w, IntPtr mon, out double sx, out double sy)
        {
            sx = sy = 0;
            try { uint dx, dy; if (GetDpiForMonitor(mon, 0, out dx, out dy) == 0 && dx > 0) { sx = dx / 96.0; sy = dy / 96.0; } } catch { }
            if (sx > 0) return;
            var src = PresentationSource.FromVisual(w) ?? (w.Owner != null ? PresentationSource.FromVisual(w.Owner) : null);
            if (src != null && src.CompositionTarget != null) { var m = src.CompositionTarget.TransformToDevice; sx = m.M11; sy = m.M22; }
            if (sx <= 0) { sx = sy = 1; }
        }

        // every dialog opens through these (the tests take it here instead - nothing on the screen)
        public static bool? ShowDialog(Window w) { Apply(w); if (Intercept != null && Intercept(w)) return null; return w.ShowDialog(); }
        public static void Show(Window w) { Apply(w); if (Intercept != null && Intercept(w)) return; w.Show(); }

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT pt);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr mon, int type, out uint dpiX, out uint dpiY);
    }
}
