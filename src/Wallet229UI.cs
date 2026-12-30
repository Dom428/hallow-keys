// Hallow Keys 2.29 - the Wallet page (Wallet229.cs has the parts without a window):
//  - the cards, section by section (Payment, Loyalty and membership, Gift cards, Passes and tickets, Other), each drawn as a card in its
//    brand's colour with its logo; search; filter pills; drag a .pkpass file onto the page to add a pass
//  - a card opened: the card large, its barcode on white as big as it fits (integer modules - crisp), "Show number large" for typing it at
//    the till, Copy, the details; payment cards show the last 4 digits until Show; gift cards Spend / Add money with the history; photos
//  - Add card: a loyalty card, gift card, pass, ID / insurance card or payment card (the usual editor), Import a pass (.pkpass), or a QR code
//    read from a picture (other barcodes: type the number - or scan it with Hallow Keys on your phone)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace HallowKeys
{
    public partial class MainWindow
    {
        string walletOpen, walletSection = "all", walletSearch = ""; bool walletBig, walletReveal, walletReturn; double snapWidth;   // walletReturn: the editor goes back to the Wallet
        public static string LastWalletNote;   // tests: what the page last said
        static readonly Dictionary<string, string> photoColors = new Dictionary<string, string>();

        int WalletCount() { return vault == null ? 0 : Scope().Items.Count(Wallet.InWallet); }
        void WalletSay(string text, bool bad) { LastWalletNote = text; Toast(text, bad); }

        // ---- the card's colour: own, brand, network, else its front photo's main colour, else its folder's, else the section's
        string CardColor(Item it)
        {
            var c = Wallet.ColorWithoutPhoto(it); if (c != null) return c;
            var ph = Wallet.Photo(it, "front") ?? Wallet.Photo(it, "strip") ?? Wallet.Photo(it, "logo");
            if (ph != null) { var pc = PhotoColor(it.Id, ph.Data); if (pc != null) return pc; }
            return Wallet.FolderColor(vault.Data, it) ?? Wallet.SectionColor(Wallet.SectionOf(it));
        }
        // the photo's main colour: the most common colour (4 bits a channel) among the saturated, not-too-dark, not-too-light pixels of a small copy
        public static string PhotoColor(string key, byte[] data)
        {
            if (data == null) return null; var k = key + "|" + data.Length + "|" + (data.Length > 40 ? data[data.Length / 2] + data[data.Length / 3] * 256 : 0);
            string c; if (photoColors.TryGetValue(k, out c)) return c;
            c = null;
            try
            {
                var img = Decode(data, 32); if (img != null)
                {
                    var bgra = new FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0); int w = bgra.PixelWidth, h = bgra.PixelHeight; var px = new byte[w * h * 4]; bgra.CopyPixels(px, w * 4, 0);
                    var bins = new Dictionary<int, double[]>();
                    for (int i = 0; i < px.Length; i += 4)
                    {
                        int b = px[i], g = px[i + 1], r = px[i + 2], a = px[i + 3]; if (a < 128) continue;
                        int mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)); double sat = mx == 0 ? 0 : (mx - mn) / (double)mx;
                        if (mx < 40 || (mn > 225) ) continue;
                        double wgt = 0.25 + sat * 2;
                        int bin = (r >> 4) << 8 | (g >> 4) << 4 | (b >> 4); double[] acc; if (!bins.TryGetValue(bin, out acc)) bins[bin] = acc = new double[4];
                        acc[0] += r * wgt; acc[1] += g * wgt; acc[2] += b * wgt; acc[3] += wgt;
                    }
                    if (bins.Count > 0)
                    {
                        var best = bins.Values.OrderByDescending(v => v[3]).First();
                        c = "#" + ((int)(best[0] / best[3])).ToString("X2") + ((int)(best[1] / best[3])).ToString("X2") + ((int)(best[2] / best[3])).ToString("X2");
                    }
                }
            }
            catch { c = null; }
            photoColors[k] = c; return c;
        }
        static BitmapSource Decode(byte[] data, int width)
        {
            try
            {
                var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (width > 0) bi.DecodePixelWidth = width; bi.StreamSource = new MemoryStream(data); bi.EndInit(); bi.Freeze(); return bi;
            }
            catch { return null; }
        }
        static Color Shade(Color c, double f)   // f > 0 lighter, < 0 darker
        {
            Func<byte, byte> s = v => (byte)Math.Max(0, Math.Min(255, f >= 0 ? v + (255 - v) * f : v * (1 + f)));
            return Color.FromRgb(s(c.R), s(c.G), s(c.B));
        }
        static Color Hex(string h) { try { return (Color)ColorConverter.ConvertFromString(h); } catch { return Color.FromRgb(0x5E, 0x66, 0x70); } }

        // ---- one card, drawn (w wide; credit-card shape)
        FrameworkElement WalletFace(Item it, double w, bool big = false)
        {
            double h = Math.Round(w / 1.586), k = w / 320.0;
            var hex = CardColor(it); var col = Hex(hex); bool light = Wallet.IsLight(hex);
            Brush ink = new SolidColorBrush(light ? Color.FromRgb(0x1C, 0x1F, 0x24) : Colors.White);
            Brush soft = new SolidColorBrush(light ? Color.FromArgb(0xA8, 0x1C, 0x1F, 0x24) : Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF));
            var bg = new LinearGradientBrush(Shade(col, 0.10), Shade(col, -0.22), new Point(0, 0), new Point(1, 1));
            var card = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(14 * k), Background = bg, ClipToBounds = true, Tag = "wallet-card:" + it.Id, SnapsToDevicePixels = true };
            card.Effect = new DropShadowEffect { BlurRadius = 16 * k, ShadowDepth = 3 * k, Opacity = 0.28, Direction = 270 };
            var g = new Grid { Clip = new RectangleGeometry(new Rect(0, 0, w, h), 14 * k, 14 * k) };   // rounded corners for the light and the strip too
            card.Child = g;
            // a soft light from the top left, and the pass's strip picture along the top when it has one
            g.Children.Add(new Border { Background = new RadialGradientBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF), Color.FromArgb(0, 0xFF, 0xFF, 0xFF)) { Center = new Point(0.15, 0.0), GradientOrigin = new Point(0.15, 0.0), RadiusX = 0.9, RadiusY = 1.1 } });
            var strip = it.Type == Wallet.Pass ? Wallet.Photo(it, "strip") : null;
            if (strip != null) { var si = Decode(strip.Data, (int)(w * 2)); if (si != null) { var im = new Image { Source = si, Stretch = Stretch.UniformToFill, Height = h * 0.42, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0.9 }; g.Children.Add(im); g.Children.Add(new Border { Height = h * 0.42, VerticalAlignment = VerticalAlignment.Bottom, Background = new LinearGradientBrush(Color.FromArgb(0xC0, col.R, col.G, col.B), Color.FromArgb(0x10, col.R, col.G, col.B), 90) }); } }
            var inner = new Grid { Margin = new Thickness(18 * k, 15 * k, 18 * k, 14 * k) };
            inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); inner.RowDefinitions.Add(new RowDefinition()); inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.Children.Add(inner);
            // top: logo + brand, and the kind / network on the right
            var top = new DockPanel();
            var right = TopRight(it, k, ink, soft); DockPanel.SetDock(right, Dock.Right); top.Children.Add(right);
            var pillE = ExpiryPill(it, k); if (pillE != null) { pillE.Margin = new Thickness(0, 0, 8 * k, 0); DockPanel.SetDock(pillE, Dock.Right); top.Children.Add(pillE); }   // in the top row
            var logo = Logo(it, 26 * k, ink, light, col); logo.Margin = new Thickness(0, 0, 9 * k, 0); top.Children.Add(logo);
            top.Children.Add(new TextBlock { Text = Wallet.Brand(it), Foreground = ink, FontSize = 14.5 * k, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            inner.Children.Add(top);
            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; Grid.SetRow(mid, 1); inner.Children.Add(mid);
            var bottom = new Grid(); Grid.SetRow(bottom, 2); inner.Children.Add(bottom);
            bottom.ColumnDefinitions.Add(new ColumnDefinition()); bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Func<string, string, double, FrameworkElement> cap = (label, value, size) =>
            {
                var sp = new StackPanel();
                if (label != null) sp.Children.Add(new TextBlock { Text = label, Foreground = soft, FontSize = 8.5 * k, FontWeight = FontWeights.SemiBold });
                sp.Children.Add(new TextBlock { Text = value, Foreground = ink, FontSize = size * k, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                return sp;
            };
            Action<FrameworkElement, int> put = (e, col2) => { Grid.SetColumn(e, col2); if (col2 == 1) e.HorizontalAlignment = HorizontalAlignment.Right; e.VerticalAlignment = VerticalAlignment.Bottom; bottom.Children.Add(e); };
            var exp = Wallet.ExpiryOf(it);
            switch (it.Type)
            {
                case "card":
                    {
                        var chip = new Border { Width = 34 * k, Height = 25 * k, CornerRadius = new CornerRadius(5 * k), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8 * k),
                            Background = new LinearGradientBrush(Color.FromRgb(0xE9, 0xD3, 0x8B), Color.FromRgb(0xB8, 0x95, 0x4A), 45), BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)), BorderThickness = new Thickness(0.6) };
                        chip.Child = new Border { BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x6B, 0x52, 0x1E)), BorderThickness = new Thickness(0, 0.8 * k, 0, 0.8 * k), Margin = new Thickness(0, 8 * k, 0, 8 * k) };
                        mid.Children.Add(chip);
                        var num = walletReveal && walletOpen == it.Id ? Wallet.Grouped(it.CardNumber.Replace(" ", "")) : "••••  ••••  ••••  " + Last4(it.CardNumber);
                        mid.Children.Add(new TextBlock { Text = num, Foreground = ink, FontSize = 17 * k, FontFamily = new FontFamily("Consolas"), FontWeight = FontWeights.SemiBold });
                        put(cap(null, it.CardHolder.Length > 0 ? it.CardHolder.ToUpperInvariant() : it.Title, 10.5), 0);
                        if (it.Expiry.Length > 0) put(cap("VALID THRU", it.Expiry, 11), 1);
                        break;
                    }
                case Wallet.Gift:
                    {
                        mid.Children.Add(new TextBlock { Text = "BALANCE", Foreground = soft, FontSize = 8.5 * k, FontWeight = FontWeights.SemiBold });
                        var bal = ItemTypes.Val(it, "balance"); mid.Children.Add(new TextBlock { Text = bal.Length > 0 ? bal : "—", Foreground = ink, FontSize = 26 * k, FontWeight = FontWeights.SemiBold });
                        var n = ItemTypes.Val(it, "number"); put(cap(null, n.Length > 0 ? Wallet.Masked(n) : it.Title, 10.5), 0);
                        if (exp != null) put(cap("EXPIRES", exp.Value.ToString("MM/yy"), 11), 1);
                        break;
                    }
                case Wallet.Pass:
                    {
                        var ev = ItemTypes.Val(it, "event"); var kind = ItemTypes.Val(it, "kind");
                        if (kind.Length > 0) mid.Children.Add(new TextBlock { Text = kind.ToUpperInvariant(), Foreground = soft, FontSize = 8.5 * k, FontWeight = FontWeights.SemiBold });
                        mid.Children.Add(new TextBlock { Text = ev.Length > 0 ? ev : it.Title, Foreground = ink, FontSize = 21 * k, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                        var when = Wallet.When(it);
                        put(cap(when != null ? "WHEN" : null, when != null ? when.Value.ToString(when.Value.TimeOfDay == TimeSpan.Zero ? "d MMM yyyy" : "d MMM, HH:mm", CultureInfo.InvariantCulture) : ItemTypes.Val(it, "ref"), 11), 0);
                        var seat = ItemTypes.Val(it, "seat"); var gate = ItemTypes.Val(it, "gate");
                        var sg = new StackPanel { Orientation = Orientation.Horizontal };
                        if (gate.Length > 0) { var x = cap("GATE", gate, 11); x.Margin = new Thickness(0, 0, 14 * k, 0); sg.Children.Add(x); }
                        if (seat.Length > 0) sg.Children.Add(cap("SEAT", seat, 11));
                        put(sg, 1);
                        break;
                    }
                default:
                    {
                        var num = Wallet.ShownNumber(it);
                        if (num.Length > 0) mid.Children.Add(new TextBlock { Text = it.Type == Wallet.Loyalty || it.Type == "membership" ? Wallet.Grouped(num) : num, Foreground = ink, FontSize = 17 * k, FontFamily = new FontFamily("Consolas"), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                        var who = ItemTypes.Val(it, "name"); var pts = ItemTypes.Val(it, "points");
                        if (it.Type == Wallet.IdCard || it.Type == "driving") put(cap(null, (who.Length > 0 ? who : ItemTypes.Val(it, "kind")).ToUpperInvariant(), 10.5), 0);
                        else put(cap(null, who.Length > 0 ? who.ToUpperInvariant() : it.Title, 10.5), 0);
                        if (pts.Length > 0) put(cap("POINTS / TIER", pts, 11), 1); else if (exp != null) put(cap("EXPIRES", exp.Value.ToString("MM/yy"), 11), 1);
                        break;
                    }
            }
            return card;
        }
        // "Expires in 6 days" / "Expired": a small amber / red pill (30 days before)
        static FrameworkElement ExpiryPill(Item it, double k)
        {
            var exp = Wallet.ExpiryOf(it); if (exp == null) return null;
            int left = (int)(exp.Value - DateTime.Now.Date).TotalDays; if (left > 30) return null;
            var pill = new Border { CornerRadius = new CornerRadius(9 * k), Background = new SolidColorBrush(left < 0 ? Color.FromRgb(0xE0, 0x47, 0x4C) : Color.FromRgb(0xF0, 0xBE, 0x5A)), Padding = new Thickness(8 * k, 2 * k, 8 * k, 2 * k), VerticalAlignment = VerticalAlignment.Center };
            pill.Child = new TextBlock { Text = left < 0 ? "Expired" : left == 0 ? "Expires today" : "Expires in " + left + (left == 1 ? " day" : " days"), FontSize = 9.5 * k, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x1C, 0x1F, 0x24)) };
            return pill;
        }
        static string Last4(string n) { var d = new string((n ?? "").Where(char.IsDigit).ToArray()); return d.Length >= 4 ? d.Substring(d.Length - 4) : d; }
        FrameworkElement TopRight(Item it, double k, Brush ink, Brush soft)
        {
            if (it.Type == "card")
            {
                var net = Wallet.Network(it.CardNumber); var logo = Wallet.NetworkLogo(net);
                if (logo != null) { var gl = Brands.Glyph(logo); if (gl != null) return new System.Windows.Shapes.Path { Data = gl, Fill = ink, Stretch = Stretch.Uniform, Height = 26 * k, Width = 40 * k, VerticalAlignment = VerticalAlignment.Center }; }
                return new TextBlock { Text = Wallet.NetworkName(net), Foreground = ink, FontSize = 12 * k, FontWeight = FontWeights.Bold, FontStyle = FontStyles.Italic, VerticalAlignment = VerticalAlignment.Center };
            }
            var td = ItemTypes.Get(it.Type); var ic = Icons.Make(td != null ? td.Icon : "wallet", 15 * k, soft); ic.VerticalAlignment = VerticalAlignment.Center; return ic;
        }
        FrameworkElement Logo(Item it, double size, Brush ink, bool light, Color col)
        {
            var lp = Wallet.Photo(it, "logo");
            if (lp != null) { var li = Decode(lp.Data, (int)(size * 3)); if (li != null) return new Image { Source = li, Height = size, MaxWidth = size * 3.2, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center }; }
            var b = Wallet.BrandOf(it); var gl = b != null && b.Logo != null ? Brands.Glyph(b.Logo) : null;
            var tile = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = new SolidColorBrush(light ? Color.FromArgb(0x1E, 0, 0, 0) : Color.FromArgb(0x2C, 0xFF, 0xFF, 0xFF)), VerticalAlignment = VerticalAlignment.Center };
            if (gl != null) tile.Child = new System.Windows.Shapes.Path { Data = gl, Fill = ink, Stretch = Stretch.Uniform, Margin = new Thickness(size * 0.22) };
            else if (it.Type == "card") tile.Child = Icons.Make("credit-card", size * 0.5, ink);
            else
            {
                var name = Wallet.Brand(it); var ch = name.FirstOrDefault(char.IsLetterOrDigit);
                tile.Child = new TextBlock { Text = ch == default(char) ? "?" : char.ToUpperInvariant(ch).ToString(), Foreground = ink, FontSize = size * 0.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
            if (tile.Child is FrameworkElement) { ((FrameworkElement)tile.Child).HorizontalAlignment = HorizontalAlignment.Center; ((FrameworkElement)tile.Child).VerticalAlignment = VerticalAlignment.Center; }
            return tile;
        }

        // ---- a barcode as an image: whole pixels per module (sharp on a till's scanner), black on white with its quiet zone
        public static BitmapSource BarcodeBitmap(BarcodeSymbol s, int maxW, int maxH)
        {
            int q = s.QuietModules, cols = s.Cols + 2 * q, rows = s.Linear ? 1 : s.Rows + 2 * q;
            int scale = Math.Max(1, Math.Min(maxW / cols, s.Linear ? int.MaxValue : maxH / rows));
            int w = cols * scale, h = s.Linear ? Math.Max(40, Math.Min(maxH, (int)(w * 0.32))) : rows * scale;
            var px = new byte[w * h]; for (int i = 0; i < px.Length; i++) px[i] = 255;
            for (int y = 0; y < h; y++)
            {
                int r = s.Linear ? 0 : y / scale - q;
                if (r < 0 || r >= s.Rows) continue;
                for (int c = 0; c < s.Cols; c++) if (s.M[r, c]) { int x0 = (c + q) * scale; for (int x = x0; x < x0 + scale; x++) px[y * w + x] = 0; }
            }
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Gray8, null, px, w); bmp.Freeze(); return bmp;
        }
        FrameworkElement BarcodePanel(Item it, double maxW, double maxH)
        {
            string fmt, val;
            var box = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(16), Padding = new Thickness(18, 16, 18, 12), HorizontalAlignment = HorizontalAlignment.Left, Width = maxW, Tag = "wallet-barcode" };
            var sp = new StackPanel(); box.Child = sp;
            if (!Wallet.BarcodeOf(it, out fmt, out val))
            {
                sp.Children.Add(new TextBlock { Text = "No barcode on this card", Foreground = new SolidColorBrush(Color.FromRgb(0x30, 0x33, 0x38)), FontSize = 14, FontWeight = FontWeights.SemiBold });
                sp.Children.Add(new TextBlock { Text = "Edit it to add the barcode's value and format - or show the number large for typing at the till.", Foreground = new SolidColorBrush(Color.FromRgb(0x6A, 0x6F, 0x76)), TextWrapping = TextWrapping.Wrap, MaxWidth = maxW - 36, Margin = new Thickness(0, 4, 0, 0) });
                return box;
            }
            var sym = Barcodes.Make(fmt, val);
            var bmp = BarcodeBitmap(sym, (int)(maxW - 36), (int)(maxH - 60));
            var img = new Image { Source = bmp, Stretch = Stretch.None, SnapsToDevicePixels = true, HorizontalAlignment = HorizontalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
            sp.Children.Add(img);
            var human = sym.Linear ? sym.Human : (it.Type == Wallet.Pass ? ItemTypes.Val(it, "ref") : Wallet.ShownNumber(it));
            sp.Children.Add(new TextBlock { Text = (human.Length > 0 ? human + "   ·   " : "") + Barcodes.Name(fmt), Foreground = new SolidColorBrush(Color.FromRgb(0x50, 0x55, 0x5C)), FontFamily = new FontFamily("Consolas"), FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) });
            return box;
        }

        // ---- the page
        UIElement WalletPage()
        {
            if (walletOpen != null) { var it = vault.Data.Items.FirstOrDefault(x => x.Id == walletOpen && IsShown(x)); if (it != null) return WalletOpenPage(it); walletOpen = null; }
            var sp = new StackPanel();
            var root = new Grid { Margin = new Thickness(24, 20, 24, 20) };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1000, GridUnitType.Star), MaxWidth = 1100 }); root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.Children.Add(sp);
            var sv = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, AllowDrop = true, Background = Brushes.Transparent };
            sv.DragOver += (s, e) => { e.Effects = PkpassFiles(e.Data).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            sv.Drop += (s, e) => { foreach (var f in PkpassFiles(e.Data)) WalletImportFile(f); };
            var head = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            head.ColumnDefinitions.Add(new ColumnDefinition()); head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ht = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            ht.Children.Add(new TextBlock { Text = "Wallet", FontSize = 22, FontWeight = FontWeights.SemiBold });
            ht.Children.Add(new TextBlock { Text = "Your cards, passes and tickets - click one to show its barcode. Drop a .pkpass file here to add a pass.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            head.Children.Add(ht);
            var add = new Button { Content = "Add card", Style = St("Accent"), Padding = new Thickness(14, 8, 16, 8), Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Tag = "wallet-add" };
            add.Click += (s, e) => WalletAddMenu(add);
            Grid.SetColumn(add, 1); head.Children.Add(add);
            sp.Children.Add(head);
            var all = Scope().Items.Where(Wallet.InWallet).ToList();
            if (all.Count == 0) { sp.Children.Add(WalletEmpty()); return sv; }
            // search and the section pills
            var sg = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            var box = new TextBox { Style = St("Search"), Text = walletSearch, Tag = "wallet-search" };
            var mag = Icons.Make("magnifying-glass", 13, Muted); mag.HorizontalAlignment = HorizontalAlignment.Left; mag.VerticalAlignment = VerticalAlignment.Center; mag.Margin = new Thickness(13, 0, 0, 0); mag.IsHitTestVisible = false;
            var ph = new TextBlock { Text = "Search your cards", Foreground = Muted, Margin = new Thickness(36, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Visibility = walletSearch.Length == 0 ? Visibility.Visible : Visibility.Collapsed };
            sg.Children.Add(box); sg.Children.Add(mag); sg.Children.Add(ph); sp.Children.Add(sg);
            var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) }; sp.Children.Add(pills);
            var list = new StackPanel(); sp.Children.Add(list);
            Action fill = null;
            Action pillsFill = () =>
            {
                pills.Children.Clear();
                foreach (var sec in new[] { "all" }.Concat(Wallet.Sections))
                {
                    int n = sec == "all" ? all.Count : all.Count(i => Wallet.SectionOf(i) == sec); if (n == 0 && sec != "all") continue;
                    var id = sec; var p = new Button { Content = (sec == "all" ? "All" : Short(sec)) + "  " + n, Style = St(walletSection == sec ? "PillOn" : "Pill"), Padding = new Thickness(11, 4, 11, 4), FontSize = 11.5, Margin = new Thickness(0, 0, 4, 4), Tag = "wallet-pill:" + sec };
                    p.Click += (s, e) => { walletSection = id; fill(); };
                    pills.Children.Add(p);
                }
            };
            fill = () => { pillsFill(); WalletFill(list, all); };
            box.TextChanged += (s, e) => { walletSearch = box.Text; ph.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; WalletFill(list, all); };
            box.KeyDown += (s, e) => { if (e.Key == Key.Escape && box.Text.Length > 0) { box.Text = ""; e.Handled = true; } };
            fill();
            return sv;
        }
        static string Short(string sec) { return sec == "payment" ? "Payment" : sec == "loyalty" ? "Loyalty" : sec == "gift" ? "Gift cards" : sec == "pass" ? "Passes" : "Other"; }
        static bool WalletMatch(Item it, string q)
        {
            if (string.IsNullOrWhiteSpace(q)) return true;
            var hay = (it.Title + " " + it.Folder + " " + Wallet.Brand(it) + " " + string.Join(" ", it.Tags) + " " + string.Join(" ", it.Fields.Where(f => !ItemTypes.IsHidden(f) && f.Key != "barcode" && f.Key != "history").Select(f => f.Value)) + " " + (ItemTypes.Get(it.Type) != null ? ItemTypes.Get(it.Type).Name : "")).ToLowerInvariant();
            return q.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).All(hay.Contains);
        }
        void WalletFill(StackPanel list, List<Item> all)
        {
            list.Children.Clear();
            var shown = all.Where(i => (walletSection == "all" || Wallet.SectionOf(i) == walletSection) && WalletMatch(i, walletSearch)).ToList();
            if (shown.Count == 0)
            {
                var none = new StackPanel { Margin = new Thickness(4, 24, 0, 0) };
                none.Children.Add(new TextBlock { Text = "No cards match", FontSize = 15, FontWeight = FontWeights.SemiBold });
                none.Children.Add(new TextBlock { Text = "Try another word, or pick All.", Foreground = Muted, Margin = new Thickness(0, 4, 0, 0) });
                list.Children.Add(none); return;
            }
            double avail = (ActualWidth > 0 ? ActualWidth : snapWidth > 0 ? snapWidth : 1100) - 240 - 48;
            int ncol = Math.Max(1, Math.Min(4, (int)((avail - 14) / (270 + 22))));   // as many cards a row as fit at 270 px or more (the scroll bar and margins left out)
            double cw = Math.Min(340, Math.Floor((avail - 14) / ncol - 22));
            foreach (var sec in Wallet.Sections)
            {
                var items = shown.Where(i => Wallet.SectionOf(i) == sec).OrderByDescending(i => i.Favorite).ThenBy(i => SortKey(i)).ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (items.Count == 0) continue;
                list.Children.Add(new TextBlock { Text = Wallet.SectionName(sec).ToUpperInvariant() + "  ·  " + items.Count, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Muted, Margin = new Thickness(4, 6, 0, 10) });
                var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
                foreach (var it in items)
                {
                    var one = it; var cell = new StackPanel { Margin = new Thickness(0, 0, 22, 18), Width = cw };
                    var face = WalletFace(one, cw);
                    var btn = new Button { Content = face, Cursor = Cursors.Hand, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), FocusVisualStyle = null, ToolTip = "Show " + one.Title };
                    btn.Template = FlatTemplate();
                    btn.Click += (s, e) => { walletOpen = one.Id; walletBig = false; walletReveal = false; ShowMain(); };
                    btn.MouseEnter += (s, e) => face.RenderTransform = new TranslateTransform(0, -3); btn.MouseLeave += (s, e) => face.RenderTransform = null;
                    cell.Children.Add(btn);
                    cell.Children.Add(new TextBlock { Text = one.Title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 10, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
                    var sub = Caption(one); if (sub.Length > 0) cell.Children.Add(new TextBlock { Text = sub, Foreground = Muted, FontSize = 11.5, Margin = new Thickness(4, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
                    wrap.Children.Add(cell);
                }
                list.Children.Add(wrap);
            }
        }
        static ControlTemplate FlatTemplate() { var t = new ControlTemplate(typeof(Button)); t.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)); return t; }
        static string SortKey(Item it) { var w = Wallet.When(it); return w != null ? w.Value.ToString("yyyyMMddHHmm") : "~"; }
        string Caption(Item it)
        {
            var exp = Wallet.ExpiryOf(it);
            switch (it.Type)
            {
                case "card": return Wallet.NetworkName(Wallet.Network(it.CardNumber)) + (exp != null ? "  ·  " + Expiry.Describe((int)(exp.Value - DateTime.Now.Date).TotalDays) : "");
                case Wallet.Gift: { var h = Wallet.History(it).FirstOrDefault(); decimal b; string p, s; Wallet.ParseMoney(ItemTypes.Val(it, "balance"), out b, out p, out s); return h != null ? Wallet.Describe(h, p, s) + "  ·  " + h.Date.ToString("d MMM", CultureInfo.InvariantCulture) : "Gift card"; }
                case Wallet.Pass: { var w = Wallet.When(it); return w != null ? Wallet.ShowWhen(w.Value) : ItemTypes.Val(it, "kind"); }
                case Wallet.IdCard: return "For reference" + (ItemTypes.Val(it, "kind").Length > 0 ? "  ·  " + ItemTypes.Val(it, "kind") : "");
            }
            return ItemTypes.Get(it.Type) != null ? ItemTypes.Get(it.Type).Name : "";
        }
        FrameworkElement WalletEmpty()
        {
            var b = new Border { Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(16), Padding = new Thickness(28, 26, 28, 26), Tag = "wallet-empty" };
            var sp = new StackPanel(); b.Child = sp;
            var icons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            foreach (var n in new[] { "credit-card", "store", "gift", "ticket", "id-badge" }) { var ic = Icons.Make(n, 22, Muted); ic.Margin = new Thickness(0, 0, 16, 0); icons.Children.Add(ic); }
            sp.Children.Add(icons);
            sp.Children.Add(new TextBlock { Text = "Your wallet is empty", FontSize = 17, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(new TextBlock { Text = "Add loyalty and membership cards, gift cards with their balance, boarding passes and tickets, and ID or insurance cards for reference. Your payment cards already appear here. Everything stays in your encrypted vault and syncs with your phone.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left });
            sp.Children.Add(new TextBlock { Text = Wallet.NoTapToPay, Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left, Tag = "wallet-no-tap" });
            return b;
        }

        // ---- one card, opened
        UIElement WalletOpenPage(Item it)
        {
            var sp = new StackPanel();
            var root = new Grid { Margin = new Thickness(24, 16, 24, 20) }; root.Children.Add(sp);
            var sv = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var bar = new DockPanel { Margin = new Thickness(-10, 0, 0, 12) };
            var back = new Button { Content = new TextBlock { Text = "‹  Wallet", FontSize = 13 }, Style = St("Ghost"), Padding = new Thickness(10, 6, 12, 6), Tag = "wallet-back", ToolTip = "Back to all your cards" }; back.HorizontalAlignment = HorizontalAlignment.Left; back.Click += (s, e) => { walletOpen = null; walletBig = false; walletReveal = false; ShowMain(); };
            bar.Children.Add(back);
            var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Action<string, string, Action> tool = (label, tag, go) => { var b = new Button { Content = label, Style = St("Ghost"), Padding = new Thickness(10, 6, 10, 6), Tag = tag, Margin = new Thickness(2, 0, 0, 0) }; b.Click += (s, e) => go(); tools.Children.Add(b); };
            var number = it.Type == "card" ? it.CardNumber.Replace(" ", "") : it.Type == Wallet.Pass ? ItemTypes.Val(it, "ref") : ItemTypes.Val(it, "number");
            if (number.Length > 0) tool(walletBig ? "Hide the big number" : "Show number large", "wallet-big", () => { walletBig = !walletBig; if (it.Type == "card" && walletBig) walletReveal = true; ShowMain(); });
            if (number.Length > 0) tool("Copy number", "wallet-copy", () => { if (SafeClip.Copy(number)) WalletSay("Copied the number - the clipboard clears in " + SafeClip.ClearText + ".", false); });
            if (it.Type == Wallet.Gift) { tool("Spent...", "wallet-spend", () => WalletBalance(it, false)); tool("Add money...", "wallet-topup", () => WalletBalance(it, true)); }
            tool("Edit", "wallet-edit", () => { walletOpen = null; selected = it; walletReturn = true; StartEdit(it, false); });
            DockPanel.SetDock(tools, Dock.Right); bar.Children.Insert(0, tools);
            sp.Children.Add(bar);
            double avail = (ActualWidth > 0 ? ActualWidth : snapWidth > 0 ? snapWidth : 1100) - 240 - 48;
            bool wide = avail >= 820;
            var cols = new Grid();
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); cols.ColumnDefinitions.Add(new ColumnDefinition());
            double faceW = wide ? Math.Min(420, avail * 0.46) : Math.Min(420, avail);
            var left = new StackPanel { Width = faceW, HorizontalAlignment = HorizontalAlignment.Left }; cols.Children.Add(left);
            left.Children.Add(WalletFace(it, faceW, true));
            left.Children.Add(new TextBlock { Text = it.Title, FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 16, 0, 0), TextWrapping = TextWrapping.Wrap });
            left.Children.Add(new TextBlock { Text = Caption(it), Foreground = Muted, Margin = new Thickness(2, 2, 0, 0), TextWrapping = TextWrapping.Wrap });
            var rightCol = new StackPanel { Margin = wide ? new Thickness(28, 0, 0, 0) : new Thickness(0, 22, 0, 0) };
            if (wide) Grid.SetColumn(rightCol, 1); else { Grid.SetRow(rightCol, 1); Grid.SetColumnSpan(rightCol, 2); cols.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); cols.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); }
            cols.Children.Add(rightCol);
            double rw = wide ? Math.Max(320, avail - faceW - 28) : avail;
            if (walletBig && number.Length > 0)
            {
                var big = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(16), Padding = new Thickness(24, 22, 24, 22), Tag = "wallet-bignumber", HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = rw };
                var bs = new StackPanel(); big.Child = bs;
                bs.Children.Add(new TextBlock { Text = it.Type == Wallet.Pass ? "BOOKING REFERENCE" : "CARD NUMBER", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x6A, 0x6F, 0x76)) });
                bs.Children.Add(new TextBlock { Text = Wallet.Grouped(number), FontSize = Math.Max(26, Math.Min(46, rw / Math.Max(8, Wallet.Grouped(number).Length) * 1.55)), FontFamily = new FontFamily("Consolas"), FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(0x12, 0x14, 0x18)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
                rightCol.Children.Add(big);
            }
            else if (it.Type != "card") rightCol.Children.Add(BarcodePanel(it, Math.Min(rw, 640), wide ? 380 : 320));
            WalletDetails(it, rightCol, rw);
            sp.Children.Add(cols);
            return sv;
        }
        void WalletDetails(Item it, StackPanel sp, double w)
        {
            var panel = (Brush)FindResource("Panel");
            Func<string, StackPanel> section = title =>
            {
                var b = new Border { Background = panel, CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 14, 0, 0), Width = Math.Min(w, 640), HorizontalAlignment = HorizontalAlignment.Left };
                var s = new StackPanel(); b.Child = s; s.Children.Add(new TextBlock { Text = title, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Muted, Margin = new Thickness(0, 0, 0, 6) }); sp.Children.Add(b); return s;
            };
            Action<StackPanel, string, string> row = (s, l, v) =>
            {
                if (string.IsNullOrWhiteSpace(v)) return;
                var d = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                d.Children.Add(new TextBlock { Text = l, Foreground = Muted, Width = 130 });
                d.Children.Add(new TextBlock { Text = v, TextWrapping = TextWrapping.Wrap });
                s.Children.Add(d);
            };
            if (it.Type == "card")
            {
                var s = section("PAYMENT CARD");
                var d = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                d.Children.Add(new TextBlock { Text = "Card number", Foreground = Muted, Width = 130, VerticalAlignment = VerticalAlignment.Center });
                var show = new Button { Content = walletReveal ? "Hide" : "Show", Style = St("Ghost"), Padding = new Thickness(8, 3, 8, 3), Tag = "wallet-reveal" };
                show.Click += (x, y) => { walletReveal = !walletReveal; ShowMain(); };
                DockPanel.SetDock(show, Dock.Right); d.Children.Add(show);
                d.Children.Add(new TextBlock { Text = walletReveal ? Wallet.Grouped(it.CardNumber.Replace(" ", "")) : Wallet.Masked(it.CardNumber), FontFamily = new FontFamily("Consolas"), VerticalAlignment = VerticalAlignment.Center });
                s.Children.Add(d);
                row(s, "Name on card", it.CardHolder); row(s, "Expires", it.Expiry); row(s, "Network", Wallet.NetworkName(Wallet.Network(it.CardNumber)));
                if (it.Cvc.Length > 0) row(s, "Security code", walletReveal ? it.Cvc : "•••");
                sp.Children.Add(new TextBlock { Text = Wallet.NoTapToPay, Foreground = Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 12, 0, 0), MaxWidth = Math.Min(w, 640), HorizontalAlignment = HorizontalAlignment.Left });
            }
            else if (it.Type == Wallet.Gift)
            {
                var s = section("BALANCE");
                var bal = ItemTypes.Val(it, "balance");
                s.Children.Add(new TextBlock { Text = bal.Length > 0 ? bal : "Not set", FontSize = 26, FontWeight = FontWeights.SemiBold, Tag = "wallet-balance" });
                decimal b; string p, x; Wallet.ParseMoney(bal, out b, out p, out x);
                var hist = Wallet.History(it);
                if (hist.Count == 0) s.Children.Add(new TextBlock { Text = "Spent... and Add money... keep a history here.", Foreground = Muted, Margin = new Thickness(0, 4, 0, 0) });
                foreach (var h in hist.Take(12))
                {
                    var d = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
                    var amt = new TextBlock { Text = (h.Amount < 0 ? "-" : "+") + Wallet.Money(Math.Abs(h.Amount), p, x), FontWeight = FontWeights.SemiBold, Foreground = h.Amount < 0 ? (Brush)FindResource("Text") : B("#3FA66B") };
                    DockPanel.SetDock(amt, Dock.Right); d.Children.Add(amt);
                    var l = new StackPanel(); l.Children.Add(new TextBlock { Text = h.Amount < 0 ? "Spent" + (h.Note.Length > 0 ? " - " + h.Note : "") : "Added" + (h.Note.Length > 0 ? " - " + h.Note : "") });
                    l.Children.Add(new TextBlock { Text = h.Date.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture), Foreground = Muted, FontSize = 11 }); d.Children.Add(l);
                    s.Children.Add(d);
                }
                var c = section("CARD");
                row(c, "Store", ItemTypes.Val(it, "store")); row(c, "Card number", ItemTypes.Val(it, "number")); row(c, "PIN", ItemTypes.Val(it, "pin").Length > 0 ? "•••• (Edit shows it)" : "");
                var e = Wallet.ExpiryOf(it); if (e != null) row(c, "Expires", e.Value.ToString("d MMM yyyy", CultureInfo.InvariantCulture) + "  (" + Expiry.Describe((int)(e.Value - DateTime.Now.Date).TotalDays) + ")");
            }
            else if (it.Type == Wallet.Pass)
            {
                var s = section((ItemTypes.Val(it, "kind").Length > 0 ? ItemTypes.Val(it, "kind") : "Pass").ToUpperInvariant());
                var wn = Wallet.When(it); row(s, "When", wn != null ? Wallet.ShowWhen(wn.Value) : ItemTypes.Val(it, "when"));
                foreach (var k in new[] { "event", "place", "to", "gate", "seat", "ref", "name", "org" }) row(s, ItemTypes.Field(it, k) != null ? ItemTypes.Field(it, k).Label : k, ItemTypes.Val(it, k));
            }
            else
            {
                var s = section(it.Type == Wallet.IdCard || it.Type == "driving" ? "FOR REFERENCE - NOT AN OFFICIAL DOCUMENT" : "CARD");
                foreach (var f in ItemTypes.Ordered(it).Where(f => f.Key != "barcode" && f.Key != "format" && f.Key != "color" && !string.IsNullOrEmpty(f.Value)))
                    row(s, f.Label, ItemTypes.IsHidden(f) ? "•••• (Edit shows it)" : f.Kind == "date" ? Dates.Show(f.Value) : f.Value);
            }
            // photos: front and back (a pass's pictures come from the pass)
            if (it.Type == Wallet.Pass) { if (it.Notes.Length > 0) { var pn = section("NOTES"); pn.Children.Add(new TextBlock { Text = it.Notes.Length > 1200 ? it.Notes.Substring(0, 1200) + "..." : it.Notes, TextWrapping = TextWrapping.Wrap }); } return; }
            var ps = section("PHOTOS");
            var pr = new WrapPanel(); ps.Children.Add(pr);
            foreach (var which in new[] { "front", "back" })
            {
                var w2 = which; var ph = Wallet.Photo(it, which);
                var cell = new StackPanel { Margin = new Thickness(0, 4, 14, 4) };
                if (ph != null) { var im = Decode(ph.Data, 320); if (im != null) cell.Children.Add(new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true, Child = new Image { Source = im, Width = 150, Height = 95, Stretch = Stretch.UniformToFill } }); }
                else cell.Children.Add(new Border { Width = 150, Height = 95, CornerRadius = new CornerRadius(12), Background = (Brush)FindResource("PanelHi"), Child = new TextBlock { Text = which == "front" ? "Front" : "Back", Foreground = Muted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
                var b = new Button { Content = ph == null ? "Add photo..." : "Change...", Style = St("Ghost"), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(-8, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Tag = "wallet-photo-" + which };
                b.Click += (x, y) => WalletPickPhoto(it, w2); cell.Children.Add(b);
                pr.Children.Add(cell);
            }
            if (it.Notes.Length > 0) { var n = section("NOTES"); n.Children.Add(new TextBlock { Text = it.Notes.Length > 1200 ? it.Notes.Substring(0, 1200) + "..." : it.Notes, TextWrapping = TextWrapping.Wrap }); }
        }

        // ---- Add card
        void WalletAddMenu(Button anchor)
        {
            var m = new ContextMenu();
            Action<string, string, Action> mi = (text, icon, go) => { var x = new MenuItem { Header = text, Icon = Icons.Make(icon, 13, Muted) }; x.Click += (s, e) => go(); m.Items.Add(x); };
            foreach (var t in new[] { Wallet.Loyalty, Wallet.Gift, Wallet.Pass, Wallet.IdCard, "card" })
            {
                var type = t; var td = ItemTypes.Get(t);
                mi(t == "card" ? "Payment card" : td.Name, td.Icon, () => WalletNew(type));
            }
            m.Items.Add(new Separator());
            mi("Import a pass (.pkpass)...", "file-import", () => WalletImportPick());
            mi("From a picture of its QR code...", "qrcode", () => WalletFromPicture(null));
            m.PlacementTarget = anchor; m.Placement = PlacementMode.Bottom; m.IsOpen = true;
        }
        void WalletNew(string type)
        {
            var it = type == "card" ? new Item { Type = "card" } : Wallet.New(type);
            if (type == Wallet.Loyalty || type == Wallet.Gift) ItemTypes.Set(it, "format", "Code 128");
            Vaults.Put(it, Vaults.DefaultFor(vault.Data, curVault, Travel));
            walletOpen = null; walletReturn = true; StartEdit(it, true);
        }
        static List<string> PkpassFiles(IDataObject d)
        {
            var o = new List<string>();
            try { var f = d.GetData(DataFormats.FileDrop) as string[]; if (f != null) o.AddRange(f.Where(x => x.EndsWith(".pkpass", StringComparison.OrdinalIgnoreCase))); } catch { }
            return o;
        }
        void WalletImportPick()
        {
            string path = KeysSettings.TestDir != null ? Environment.GetEnvironmentVariable("HALLOW_KEYS_TEST_PKPASS") : null;
            if (KeysSettings.TestDir == null)
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Import a pass", Filter = "Apple Wallet pass (*.pkpass)|*.pkpass|All files (*.*)|*.*" };
                if (dlg.ShowDialog(this) != true) return; path = dlg.FileName;
            }
            if (!string.IsNullOrEmpty(path)) WalletImportFile(path);
        }
        public string WalletImportFile(string path)
        {
            byte[] b;
            try { var fi = new FileInfo(path); if (fi.Length > PkPass.MaxZipBytes) { WalletSay("That pass file is too big.", true); return null; } b = File.ReadAllBytes(path); }
            catch (Exception ex) { WalletSay("Couldn't read the pass file: " + ex.Message, true); return null; }
            return WalletImportBytes(b);
        }
        public string WalletImportBytes(byte[] b)
        {
            Item it;
            try { it = PkPass.Read(b); }
            catch (PkPassException ex) { WalletSay(ex.Message, true); return null; }
            var dupe = vault.Data.Items.FirstOrDefault(x => x.Type == it.Type && ItemTypes.DuplicateKey(x) == ItemTypes.DuplicateKey(it) && ItemTypes.Val(x, "barcode") == ItemTypes.Val(it, "barcode"));
            if (dupe != null) { walletOpen = dupe.Id; WalletSay("That pass is already in your wallet - nothing was added.", true); ShowMain(); return dupe.Id; }
            Vaults.Put(it, Vaults.DefaultFor(vault.Data, curVault, Travel)); it.Created = it.Updated = DateTime.Now;
            vault.Data.Items.Add(it); walletOpen = it.Id; view = "cardwallet";
            LastWalletNote = "Added the pass \"" + it.Title + "\".";
            SaveVault(LastWalletNote); ShowMain();
            return it.Id;
        }
        // a QR code read from a picture (Keys' own reader, QrRead222.cs) becomes a loyalty card with the picture as its front photo
        public string WalletFromPicture(string path)
        {
            if (path == null && KeysSettings.TestDir != null) path = Environment.GetEnvironmentVariable("HALLOW_KEYS_TEST_PICTURE");
            if (path == null)
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Pick a picture of the card's QR code", Filter = "Pictures (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg|All files (*.*)|*.*" };
                if (dlg.ShowDialog(this) != true) return null; path = dlg.FileName;
            }
            byte[] b; try { b = File.ReadAllBytes(path); } catch (Exception ex) { WalletSay("Couldn't read the picture: " + ex.Message, true); return null; }
            List<string> found; try { found = QrRead.Read(QrRead.FromBytes(b)); } catch { found = new List<string>(); }
            if (found.Count == 0) { WalletSay("No QR code found in that picture. Hallow Keys on the PC reads QR codes from pictures - for other barcodes type the number, or scan the card with Hallow Keys on your phone.", true); return null; }
            var it = Wallet.New(Wallet.Loyalty); it.Title = "New card"; ItemTypes.Set(it, "barcode", found[0]); ItemTypes.Set(it, "format", "qr");
            var photo = Shrink(b, 1000); if (photo != null) it.Files.Add(new Attachment { Name = "card-front.jpg", Data = photo });
            Vaults.Put(it, Vaults.DefaultFor(vault.Data, curVault, Travel));
            walletOpen = null; walletReturn = true; WalletSay("Read the QR code - give the card its name and store, then Save.", false); StartEdit(it, true);
            return it.Id;
        }
        // a photo as a JPEG at most `maxSide` pixels and Wallet.MaxPhotoBytes (lower quality until it fits)
        public static byte[] Shrink(byte[] data, int maxSide)
        {
            try
            {
                var full = Decode(data, 0); if (full == null) return null;
                double f = Math.Min(1.0, maxSide / (double)Math.Max(full.PixelWidth, full.PixelHeight));
                BitmapSource src = f < 1 ? new TransformedBitmap(full, new ScaleTransform(f, f)) : full;
                foreach (var q in new[] { 85, 75, 60, 45 })
                {
                    var enc = new JpegBitmapEncoder { QualityLevel = q }; enc.Frames.Add(BitmapFrame.Create(src));
                    using (var ms = new MemoryStream()) { enc.Save(ms); if (ms.Length <= Wallet.MaxPhotoBytes) return ms.ToArray(); }
                }
            }
            catch { }
            return null;
        }
        void WalletPickPhoto(Item it, string which)
        {
            string path = KeysSettings.TestDir != null ? Environment.GetEnvironmentVariable("HALLOW_KEYS_TEST_PICTURE") : null;
            if (KeysSettings.TestDir == null)
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Pick a photo of the card's " + which, Filter = "Pictures (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg" };
                if (dlg.ShowDialog(this) != true) return; path = dlg.FileName;
            }
            if (string.IsNullOrEmpty(path)) return;
            byte[] b; try { b = File.ReadAllBytes(path); } catch (Exception ex) { WalletSay("Couldn't read the photo: " + ex.Message, true); return; }
            var jpg = Shrink(b, 1000); if (jpg == null) { WalletSay("That isn't a picture Hallow Keys can read.", true); return; }
            it.Files.RemoveAll(f => f.Name.StartsWith("card-" + which + ".")); it.Files.Add(new Attachment { Name = "card-" + which + ".jpg", Data = jpg }); it.Updated = DateTime.Now;
            SaveVault("Saved the " + which + " photo."); ShowMain();
        }

        // ---- gift cards: Spent... / Add money...
        void WalletBalance(Item it, bool add)
        {
            string amountText, note;
            if (KeysSettings.TestDir != null && Environment.GetEnvironmentVariable("HALLOW_KEYS_TEST_BALANCE") != null) { if (!TestBalanceAsk(out amountText, out note)) return; }   // tests: the amount and note typed
            else
            {
                var d = Dlg.Make(add ? "Add money" : "Spent", add ? "How much was added to the card?" : "How much did you spend? The balance goes down and the history keeps it.", null, "question", new DlgButton(add ? "Add" : "Take it off", "accent"), new DlgButton("Cancel", "plain"));
                d.CancelIndex = 1; d.FocusIndex = 0; d.EnterIndex = 0;
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock { Text = "Amount", Foreground = Muted, Margin = new Thickness(0, 0, 0, 4) });
                var amt = new TextBox { Style = St("Field"), Tag = "wallet-amount" }; sp.Children.Add(amt);
                sp.Children.Add(new TextBlock { Text = "What for (optional)", Foreground = Muted, Margin = new Thickness(0, 10, 0, 4) });
                var nt = new TextBox { Style = St("Field"), Tag = "wallet-note" }; sp.Children.Add(nt);
                d.Extra = sp; d.FirstFocus = amt;
                if (Dlg.Show(this, d) != 0) return;
                amountText = amt.Text; note = nt.Text;
            }
            decimal v; string p, s;
            if (!Wallet.ParseMoney(amountText, out v, out p, out s) || v <= 0) { WalletSay("Type an amount, like 8.20.", true); return; }
            var why = Wallet.ChangeBalance(it, add ? v : -v, note, DateTime.Now);
            if (why != null) { WalletSay(why, true); return; }
            it.Updated = DateTime.Now; SaveVault(LastWalletNote = (add ? "Added " : "Spent ") + Wallet.Money(v, "", "") + " - the balance is now " + ItemTypes.Val(it, "balance") + "."); ShowMain();
        }
        bool TestBalanceAsk(out string amount, out string note) { var t = Environment.GetEnvironmentVariable("HALLOW_KEYS_TEST_BALANCE") ?? ""; var i = t.IndexOf('|'); amount = i < 0 ? t : t.Substring(0, i); note = i < 0 ? "" : t.Substring(i + 1); return amount.Length > 0; }

        // ---- reminders (CheckExpiry calls this) and the Hub status
        void CheckWallet()
        {
            if (vault == null || !S.ExpiryReminders) return;
            if (S.WalletLowSeen == null) S.WalletLowSeen = new List<string>();
            var before = string.Join(",", S.WalletLowSeen);
            var msg = Wallet.DueMessage(Shown(), DateTime.Now, S.ExpiryDays, S.WalletLowSeen);
            if (string.Join(",", S.WalletLowSeen) != before && !KeysSettings.Frozen) S.Save();
            if (msg == null) return;
            SaveVault(null);
            TestLog("wallet notify: " + msg);
            Notify("Hallow Keys - wallet", msg);
        }
        Dictionary<string, object> WalletStatus()
        {
            if (vault == null) return null;
            var d = Shown(); var line = Wallet.HubLine(d, DateTime.Now);
            return new Dictionary<string, object> { { "cards", Wallet.Cards(d).Count }, { "expiringSoon", Wallet.ExpiringSoon(d, DateTime.Now) }, { "line", line } };
        }

        // ---- pictures for the snapshots and the tests: made up in code (never a real card)
        public static byte[] MadeUpPicture(int w, int h, string c1, string c2, string text, bool round)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                if (round) dc.DrawEllipse(new SolidColorBrush(Hex(c1)), null, new Point(w / 2.0, h / 2.0), w / 2.0, h / 2.0);
                else dc.DrawRectangle(new LinearGradientBrush(Hex(c1), Hex(c2), 30), null, new Rect(0, 0, w, h));
                if (!round) for (int i = 0; i < 6; i++) dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)), null, new Point(w * (0.2 + i * 0.15), h * 0.8), h * 0.25, h * 0.25);
                var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), h * (round ? 0.36 : 0.16), Brushes.White, 1.0);
                dc.DrawText(ft, new Point((w - ft.Width) / 2, (h - ft.Height) / 2));
            }
            var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); bmp.Render(dv);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }
        // a made-up Apple Wallet pass (pass.json + logo + strip), the way the snapshots and tests import one
        public static byte[] MadeUpPkpass(string passJson, byte[] logo, byte[] strip, string strings = null)
        {
            using (var ms = new MemoryStream())
            {
                using (var z = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
                {
                    Action<string, byte[]> add = (n, b) => { var e = z.CreateEntry(n); using (var s = e.Open()) s.Write(b, 0, b.Length); };
                    add("pass.json", System.Text.Encoding.UTF8.GetBytes(passJson));
                    if (logo != null) add("logo@2x.png", logo);
                    if (strip != null) add("strip.png", strip);
                    if (strings != null) add("en.lproj/pass.strings", System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes(strings)).ToArray());
                    add("manifest.json", System.Text.Encoding.UTF8.GetBytes("{}"));
                }
                return ms.ToArray();
            }
        }
        public const string SamplePassJson = "{\"formatVersion\":1,\"passTypeIdentifier\":\"pass.example.test\",\"serialNumber\":\"ZQ-0001\",\"organizationName\":\"Example Air\",\"description\":\"Boarding pass\"," +
            "\"logoText\":\"Example Air\",\"backgroundColor\":\"rgb(31, 58, 104)\",\"foregroundColor\":\"rgb(255, 255, 255)\",\"relevantDate\":\"2026-12-24T18:30:00Z\"," +
            "\"barcodes\":[{\"format\":\"PKBarcodeFormatPDF417\",\"message\":\"M1EXAMPLE/PAT        EZQ7K2P LHRJFKEX 0123 358Y014A0042 100\",\"messageEncoding\":\"iso-8859-1\"}]," +
            "\"boardingPass\":{\"transitType\":\"PKTransitTypeAir\",\"headerFields\":[{\"key\":\"gate\",\"label\":\"GATE\",\"value\":\"B32\"}],\"primaryFields\":[{\"key\":\"origin\",\"label\":\"London\",\"value\":\"LHR\"},{\"key\":\"destination\",\"label\":\"New York\",\"value\":\"JFK\"}]," +
            "\"secondaryFields\":[{\"key\":\"passenger\",\"label\":\"PASSENGER\",\"value\":\"Pat Example\"}],\"auxiliaryFields\":[{\"key\":\"seat\",\"label\":\"SEAT\",\"value\":\"14A\"},{\"key\":\"confirmation\",\"label\":\"BOOKING\",\"value\":\"ZQ7K2P\"}]," +
            "\"backFields\":[{\"key\":\"terms\",\"label\":\"Terms\",\"value\":\"Made-up pass for testing only.\"}]}}";
        public static VaultData FakeData229()
        {
            var d = new VaultData(); var now = DateTime.Now;
            Func<string, string, Item> mk = (type, title) => { var it = type == "card" ? new Item { Type = "card" } : Wallet.New(type); it.Title = title; d.Items.Add(it); return it; };
            var v = mk("card", "Everyday Visa"); v.CardHolder = "Pat Example"; v.CardNumber = "4111 1111 1111 1111"; v.Expiry = now.AddDays(20).ToString("MM/yy"); v.Cvc = "123";
            var m = mk("card", "Travel Mastercard"); m.CardHolder = "Pat Example"; m.CardNumber = "5555 5555 5555 4444"; m.Expiry = "08/29"; m.Cvc = "456";
            var a = mk("card", "Amex Gold (test)"); a.CardHolder = "Pat Example"; a.CardNumber = "3782 822463 10005"; a.Expiry = "03/28";
            var l = mk(Wallet.Loyalty, "Greenleaf Grocers"); ItemTypes.Set(l, "store", "Greenleaf Grocers"); ItemTypes.Set(l, "name", "Pat Example"); ItemTypes.Set(l, "number", "6301 2345 6789");
            ItemTypes.Set(l, "barcode", "630123456789"); ItemTypes.Set(l, "format", "Code 128"); ItemTypes.Set(l, "points", "1,240 pts - Gold");
            l.Files.Add(new Attachment { Name = "card-front.jpg", Data = MadeUpPicture(600, 378, "#2E8B57", "#1E5E3A", "GREENLEAF", false) });
            var i = mk(Wallet.Loyalty, "IKEA Family"); ItemTypes.Set(i, "store", "IKEA"); ItemTypes.Set(i, "number", "6275 9800 1234 5678"); ItemTypes.Set(i, "barcode", "6275980012345678"); ItemTypes.Set(i, "format", "QR code");
            var lib = mk("membership", "City Library"); ItemTypes.Ensure(lib); ItemTypes.Set(lib, "org", "City Library"); ItemTypes.Set(lib, "name", "Pat Example"); ItemTypes.Set(lib, "number", "LIB-004217");
            var g = mk(Wallet.Gift, "Northwind Books"); ItemTypes.Set(g, "store", "Northwind Books"); ItemTypes.Set(g, "number", "6006 4912 3456 7890"); ItemTypes.Set(g, "pin", "4821");
            ItemTypes.Set(g, "balance", "$42.50"); ItemTypes.Set(g, "barcode", "6006491234567890"); ItemTypes.Set(g, "format", "Code 128"); ItemTypes.Set(g, "expires", now.AddYears(1).ToString("yyyy-MM-dd")); ItemTypes.Set(g, "color", "#8C3B5E");
            Wallet.ChangeBalance(g, -8.20m, "Coffee and cake", now.AddDays(-12)); Wallet.ChangeBalance(g, -17.00m, "Two paperbacks", now.AddDays(-3));
            var s = mk(Wallet.Gift, "Steam gift card"); ItemTypes.Set(s, "store", "Steam"); ItemTypes.Set(s, "number", "ZQ4X-7K2P-9QLM"); ItemTypes.Set(s, "balance", "$4.50");
            var p = mk(Wallet.Pass, "Example Air LHR → JFK"); foreach (var kv in new[] { "kind|Flight", "org|Example Air", "event|LHR → JFK", "place|LHR", "to|JFK", "gate|B32", "seat|14A", "ref|ZQ7K2P", "name|Pat Example", "format|pdf417", "color|#1F3A68" }) ItemTypes.Set(p, kv.Split('|')[0], kv.Split('|')[1]);
            ItemTypes.Set(p, "when", now.Date.AddDays(22).AddHours(18.5).ToString("yyyy-MM-dd HH:mm")); ItemTypes.Set(p, "barcode", "M1EXAMPLE/PAT        EZQ7K2P LHRJFKEX 0123 358Y014A0042 100");
            p.Files.Add(new Attachment { Name = "pass-logo.png", Data = MadeUpPicture(120, 120, "#FFFFFF", "#FFFFFF", "", true) });
            var c = mk(Wallet.Pass, "Winter Lights Concert"); foreach (var kv in new[] { "kind|Event", "org|Example Arena", "event|Winter Lights Concert", "place|Example Arena, Hall 2", "seat|Block C, Row 4, 12", "ref|WL-88213", "format|aztec", "barcode|WL-88213-ZQ-ADMIT-ONE", "color|#5B2A86" }) ItemTypes.Set(c, kv.Split('|')[0], kv.Split('|')[1]);
            ItemTypes.Set(c, "when", now.Date.AddDays(10).AddHours(19.5).ToString("yyyy-MM-dd HH:mm"));
            var h = mk(Wallet.IdCard, "Health insurance"); foreach (var kv in new[] { "kind|Health insurance", "issuer|Example Health", "name|Pat Example", "number|ZQ123456789", "group|GRP-0042", "phone|+1 555 0100" }) ItemTypes.Set(h, kv.Split('|')[0], kv.Split('|')[1]);
            d.Items.Add(new Item { Type = "login", Title = "Example login", Username = "pat@example.com", Password = "made-up-pass-229" });
            return d;
        }
        void Snap229(MainWindow unused)
        {
            var dir = snapDir; Func<string, string> at = n => Path.Combine(dir, n + ".png");
            var keep = Dlg.Answer; Dlg.Answer = dd => -1;
            try
            {
                foreach (var width in new[] { 1240, 980 })
                {
                    var sfx = width < 1000 ? "-narrow" : "";
                    var w = new MainWindow(false, true); w.vault = new Vault { Data = FakeData229() }; w.S.SyncOn = false; w.snapWidth = width;
                    w.S.SafetySnoozeUntil = DateTime.Now.AddDays(7).ToString("o"); w.S.OrganizeCardUntil = DateTime.Now.AddDays(7).ToString("o");
                    Func<string, Item> by = t => w.vault.Data.Items.First(x => x.Title == t);
                    w.view = "cardwallet"; w.ShowMain(); Snap.Save(w, at("v229-wallet" + sfx), width, 1900);
                    w.ShowMain(); Snap.Save(w, at("v229-wallet-top" + sfx), width, 780);
                    w.walletSection = "gift"; w.ShowMain(); Snap.Save(w, at("v229-wallet-gift-pill" + sfx), width, 700); w.walletSection = "all";
                    w.walletOpen = by("Greenleaf Grocers").Id; w.ShowMain(); Snap.Save(w, at("v229-loyalty-open" + sfx), width, 960);
                    w.walletOpen = by("IKEA Family").Id; w.ShowMain(); Snap.Save(w, at("v229-loyalty-qr-open" + sfx), width, 960);
                    w.walletOpen = by("Northwind Books").Id; w.ShowMain(); Snap.Save(w, at("v229-gift-open" + sfx), width, 1100);
                    w.walletOpen = by("Example Air LHR → JFK").Id; w.ShowMain(); Snap.Save(w, at("v229-boarding-open" + sfx), width, 1000);
                    w.walletOpen = by("Winter Lights Concert").Id; w.ShowMain(); Snap.Save(w, at("v229-event-open" + sfx), width, 960);
                    w.walletOpen = by("Everyday Visa").Id; w.ShowMain(); Snap.Save(w, at("v229-payment-open" + sfx), width, 900);
                    w.walletOpen = by("Greenleaf Grocers").Id; w.walletBig = true; w.ShowMain(); Snap.Save(w, at("v229-bignumber" + sfx), width, 760); w.walletBig = false;
                    w.walletOpen = by("Health insurance").Id; w.ShowMain(); Snap.Save(w, at("v229-idcard-open" + sfx), width, 900);
                    // add flows: a new loyalty card in the editor, the Spent dialog, a pass imported from a .pkpass file
                    w.walletOpen = null; w.WalletNew(Wallet.Loyalty); Snap.Save(w, at("v229-add-loyalty" + sfx), width, 1100); w.editing = null;
                    w.view = "cardwallet"; w.walletOpen = by("Northwind Books").Id; w.ShowMain();
                    var sd = Dlg.Make("Spent", "How much did you spend? The balance goes down and the history keeps it.", null, "question", new DlgButton("Take it off", "accent"), new DlgButton("Cancel", "plain"));
                    sd.CancelIndex = 1; sd.FocusIndex = 0; var ssp = new StackPanel(); ssp.Children.Add(new TextBlock { Text = "Amount", Foreground = w.Muted, Margin = new Thickness(0, 0, 0, 4) }); ssp.Children.Add(new TextBox { Style = w.St("Field"), Text = "8.20" });
                    ssp.Children.Add(new TextBlock { Text = "What for (optional)", Foreground = w.Muted, Margin = new Thickness(0, 10, 0, 4) }); ssp.Children.Add(new TextBox { Style = w.St("Field"), Text = "Coffee" }); sd.Extra = ssp; Dlg.Build(sd);
                    SnapDialog(w, sd, at("v229-spend-dialog" + sfx), width, 900);
                    var pk = MadeUpPkpass(SamplePassJson.Replace("Example Air", "Northwind Air").Replace("rgb(31, 58, 104)", "rgb(176, 69, 52)"), MadeUpPicture(160, 160, "#FFFFFF", "#FFFFFF", "", true), MadeUpPicture(750, 246, "#D9774B", "#8C3424", "", false));
                    w.view = "cardwallet"; w.walletOpen = null; w.WalletImportBytes(pk); Snap.Save(w, at("v229-pkpass-import" + sfx), width, 1000);
                    var e = new MainWindow(false, true); e.vault = new Vault { Data = new VaultData() }; e.S.SyncOn = false; e.snapWidth = width; e.view = "cardwallet"; e.ShowMain(); Snap.Save(e, at("v229-wallet-empty" + sfx), width, 640);
                }
            }
            finally { Dlg.Answer = keep; }
        }
    }
}
