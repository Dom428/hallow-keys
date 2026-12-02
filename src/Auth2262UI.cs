// Hallow Keys 2.26.2 - the Authenticator, redesigned (the page itself is in Auth225UI.cs):
//  - the header: the title and one line, search, a real "Hide codes" switch (the Keys switch with its knob; on = dots until you click a
//    code) and one accent "+ Add code" button (the same add menu: scan the screen, a copied QR picture, paste a link / type a setup key, imports)
//  - each code is a card: the site's icon (the icon cache when Site icons is on, a built-in logo, else a letter), the name with the account
//    underneath, the big code grouped "740 014" with a Copy button (a click on the code copies too), the next code in the last 10 seconds,
//    a 30 px ring with the seconds inside (amber in the last 5) and the always-visible more button; favourites in their own section with a star
//  - an empty state and a "no results" state; arrows move between codes, Enter copies
// Before 2.26.2 "Hide codes" was a plain button whose label named what a click would do ("Hide codes" while the codes showed), so it read
// as a switch that was on while every code was visible.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowKeys
{
    public partial class MainWindow
    {
        readonly List<Border> authCards = new List<Border>();   // the cards shown, in order (the keyboard moves through them)
        List<AuthCode> authList = new List<AuthCode>();          // the codes shown, in the same order
        int authSel = -1;                                         // the card the arrows picked (-1: none yet)
        TextBox authBox;

        // the line under the name: the account (or the issuer), and what a 2FA field belongs to
        static string AuthSub(AuthCode c)
        {
            var who = c.Account.Length > 0 ? c.Account : !string.Equals(c.Issuer, c.Title, StringComparison.OrdinalIgnoreCase) ? c.Issuer : "";
            if (c.Kind == "field") who += (who.Length > 0 ? "  ·  " : "") + "2FA field of " + ItemTypes.Name(c.Item.Type).ToLowerInvariant();
            return who;
        }
        // the code's icon: a login's own tile (its site icon when Site icons is on, a built-in logo, its letter); a code on its own goes by its
        // website, then its name or issuer (a built-in logo), else a letter - never a fetch
        FrameworkElement AuthTile(AuthCode c, double size)
        {
            var it = c.Item;
            if (it.Type == "login" && it.Host != null) return Tile(it, size);
            var host = it.Type == Codes225.Type ? Domain.HostOf(ItemTypes.Val(it, "url")) : it.Host;
            if (host != null && S.SiteIcons)
            {
                var img = IconImage(Domain.Ascii(host) ?? host);
                if (img != null) return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.24), Background = B("#F4F2F8"), Child = new Image { Source = img, Width = size * 0.7, Height = size * 0.7, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, VerticalAlignment = VerticalAlignment.Center };
            }
            var b = host != null ? Brands.ForHost(host) : null;
            if (b == null) b = Brands.ForName(c.Title);
            if (b == null && c.Issuer.Length > 0) b = Brands.ForName(c.Issuer);
            if (b != null) return Brands.Tile(b, size);
            var reg = host != null ? Domain.Registrable(host) ?? host : null;
            var src = reg ?? (c.Title.Length > 0 ? c.Title : c.Issuer);
            if (src.StartsWith("www.")) src = src.Substring(4);
            var ch = src.FirstOrDefault(char.IsLetterOrDigit);
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.24), Background = B(SiteIcons.TileColor(reg ?? src)), VerticalAlignment = VerticalAlignment.Center, Tag = "letter",
                Child = new TextBlock { Text = ch == '\0' ? "?" : char.ToUpperInvariant(ch).ToString(), Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = size * 0.46, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        }

        // no codes at all: what the page is for and the quick ways in (the accent "Add code" stays the one main action)
        UIElement AuthEmpty()
        {
            var e = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 480, Margin = new Thickness(24, 36, 24, 32) };
            var ic = Icons.Make("shield-halved", 24, B(Program.AccentHex)); ic.HorizontalAlignment = HorizontalAlignment.Center; ic.VerticalAlignment = VerticalAlignment.Center;
            e.Children.Add(new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(28), Background = (Brush)FindResource("PanelHi"), Child = ic, HorizontalAlignment = HorizontalAlignment.Center });
            e.Children.Add(new TextBlock { Text = "No 2FA codes yet", FontSize = 17, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) });
            e.Children.Add(new TextBlock { Text = "When a site turns on two-step sign-in, it shows a QR code or a setup key - add it here and Hallow Keys makes the codes. Codes you add to your logins show up here too.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 6, 0, 14) });
            var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            Action<string, string, string> btn = (icon, text, how) =>
            {
                var b = new Button { Style = St("Ghost"), Padding = new Thickness(10, 6, 12, 6), Margin = new Thickness(3, 0, 3, 4) };
                var c = new StackPanel { Orientation = Orientation.Horizontal }; var i = Icons.Make(icon, 12, Muted); i.Margin = new Thickness(0, 0, 7, 0); i.VerticalAlignment = VerticalAlignment.Center; c.Children.Add(i); c.Children.Add(new TextBlock { Text = text });
                b.Content = c; b.Click += (s, x) => AuthGo(how); row.Children.Add(b);
            };
            btn("expand", "Scan a QR code", "scan"); btn("keyboard", "Type a setup key", "type"); btn("file-import", "Import codes", "import");
            e.Children.Add(row);
            return new Border { Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(10), Child = e };
        }
        // a search that finds nothing
        UIElement AuthNoResults(Action clear)
        {
            var e = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 440, Margin = new Thickness(24, 28, 24, 24) };
            var ic = Icons.Make("magnifying-glass", 20, Muted); ic.HorizontalAlignment = HorizontalAlignment.Center; ic.VerticalAlignment = VerticalAlignment.Center;
            e.Children.Add(new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(24), Background = (Brush)FindResource("PanelHi"), Child = ic, HorizontalAlignment = HorizontalAlignment.Center });
            e.Children.Add(new TextBlock { Text = "No code matches \"" + authSearch.Trim() + "\"", FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 12, 0, 0) });
            e.Children.Add(new TextBlock { Text = "Search looks at names, accounts and websites.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 4, 0, 12) });
            var b = new Button { Content = "Clear search", Style = St("Ghost"), Padding = new Thickness(12, 6, 12, 6), HorizontalAlignment = HorizontalAlignment.Center };
            b.Click += (s, x) => clear();
            e.Children.Add(b);
            return new Border { Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(10), Child = e };
        }

        // ---- the keyboard: Down / Up move between the codes (Up from the first goes back to search), Home / End, Enter copies
        // (with Hide codes on: the first Enter shows it, the next copies - like a click). From the search box: Down picks the first, Enter copies it.
        public bool AuthKey(Key k)
        {
            if (authList == null || authList.Count == 0) return false;
            int n = authList.Count;
            switch (k)
            {
                case Key.Down: authSel = Math.Min(n - 1, authSel + 1); AuthMark(true); return true;
                case Key.Up: if (authSel <= 0) { authSel = -1; AuthMark(false); if (authBox != null) authBox.Focus(); return true; } authSel--; AuthMark(true); return true;
                case Key.Home: authSel = 0; AuthMark(true); return true;
                case Key.End: authSel = n - 1; AuthMark(true); return true;
                case Key.Enter:
                    if (authSel < 0) authSel = 0;
                    AuthClick(authList[authSel]); foreach (var t in authTicks.ToList()) t(); AuthMark(true); return true;
            }
            return false;
        }
        public int AuthSelected { get { return authSel; } }
        // the picked card: a lighter card with a thin accent edge (keyboard focus follows it)
        void AuthMark(bool focus)
        {
            var panel = (Brush)FindResource("Panel"); var hi = (Brush)FindResource("PanelHi"); var edge = B(Program.AccentHex);
            for (int i = 0; i < authCards.Count; i++)
            {
                var on = i == authSel;
                authCards[i].Background = on ? hi : panel; authCards[i].BorderBrush = on ? edge : Brushes.Transparent;
            }
            if (focus && authSel >= 0 && authSel < authCards.Count && !Snap.On) { authCards[authSel].Focus(); authCards[authSel].BringIntoView(); }
        }

        // ---- --snap pictures (made-up codes only, a fixed time, nothing saved): 1, 6 and 20 codes, hidden, the last 5 seconds, empty, no results
        static readonly string[][] AuthSnapCodes = {
            // title, account, website (empty: a code on its own), favourite
            new[] { "GitHub", "alex-example", "https://github.com", "fav" },
            new[] { "ZQ Bank", "pat", "", "" },
            new[] { "Discord", "player.one@example.com", "https://discord.com", "fav" },
            new[] { "Steam", "player.one", "https://store.steampowered.com", "" },
            new[] { "Example Mail", "me@example.com", "https://mail.example.com", "" },
            new[] { "A very long name for a game launcher's two-step sign-in", "player.one.with.a.long.address@example.com", "", "" },
            new[] { "Microsoft", "alex@example.com", "https://login.microsoftonline.com", "" },
            new[] { "Dropbox", "pat@example.com", "https://www.dropbox.com", "" },
            new[] { "Reddit", "u_example", "https://www.reddit.com", "" },
            new[] { "Twitch", "playerone", "https://www.twitch.tv", "fav" },
            new[] { "Example Forum", "playerone", "https://forum.example.org", "" },
            new[] { "Epic Games", "player.one@example.com", "https://www.epicgames.com", "" },
            new[] { "Battle.net", "playerone#1234", "https://battle.net", "" },
            new[] { "Amazon", "alex@example.com", "https://www.amazon.com", "" },
            new[] { "Home NAS", "admin", "", "" },
            new[] { "Cloudflare", "alex@example.com", "https://dash.cloudflare.com", "" },
            new[] { "Example Shop", "me@example.com", "https://shop.example.net", "" },
            new[] { "Proton", "alex@example.com", "https://account.proton.me", "" },
            new[] { "Work VPN", "a.example", "", "" },
            new[] { "Nintendo", "playerone", "https://accounts.nintendo.com", "" } };
        static string AuthSnapSecret(string seed) { using (var sha = SHA1.Create()) return Codes225.Base32(sha.ComputeHash(Encoding.UTF8.GetBytes("made-up " + seed))); }
        static MainWindow AuthSnapWindow(int n)
        {
            var w = new MainWindow(false, true); var d = new VaultData();
            for (int i = 0; i < n && i < AuthSnapCodes.Length; i++)
            {
                var r = AuthSnapCodes[i]; var digits = r[0] == "ZQ Bank" ? 8 : 6;
                var link = Codes225.Link(r[0], r[1], AuthSnapSecret(r[0]), "SHA1", digits, 30);
                Item it;
                if (r[2].Length > 0 && i % 4 != 1) it = new Item { Type = "login", Title = r[0], Username = r[1], Password = "made-up-" + i, Urls = { r[2] }, Totp = link };
                else it = Codes225.NewCode(r[0], r[1], link, r[2], "");
                it.Favorite = r[3] == "fav"; d.Items.Add(it);
            }
            w.vault = new Vault { Data = d }; w.S.SyncOn = false; w.S.SafetySnoozeUntil = DateTime.Now.AddDays(7).ToString("o"); w.S.OrganizeCardUntil = DateTime.Now.AddDays(7).ToString("o");
            w.view = "codes"; w.authPanel = null; w.authSearch = ""; w.S.AuthHide = false;
            return w;
        }
        void Snap2262(MainWindow unused)
        {
            var dir = snapDir; var keepClock = AuthClock;
            Func<string, string> at = name => System.IO.Path.Combine(dir, name + ".png");
            try
            {
                foreach (var width in new[] { 1180, 980 })
                {
                    var sfx = width < 1000 ? "-narrow" : "";
                    foreach (var n in new[] { 1, 6, 20 })
                    {
                        var w = AuthSnapWindow(n);
                        AuthClock = () => 1767225600L + 12;   // 18 s left
                        w.ShowMain(); Snap.Save(w, at("v2262-codes" + n + sfx), width, n == 20 ? 2100 : 900);
                        if (n == 6)
                        {
                            AuthClock = () => 1767225600L + 26;   // 4 s left: the next code, amber
                            w.ShowMain(); Snap.Save(w, at("v2262-codes6-last5s" + sfx), width, 900);
                            AuthClock = () => 1767225600L + 12;
                            w.S.AuthHide = true; w.authShown.Clear(); w.authShown.Add(Codes225.All(w.vault.Data.Items).First(c => c.Title == "Steam").Key);
                            w.ShowMain(); Snap.Save(w, at("v2262-codes6-hidden" + sfx), width, 900); w.S.AuthHide = false; w.authShown.Clear();
                            w.authSearch = "zzz"; w.ShowMain(); Snap.Save(w, at("v2262-codes6-noresults" + sfx), width, 700);
                            w.authSearch = "mail"; w.ShowMain(); Snap.Save(w, at("v2262-codes6-search" + sfx), width, 700); w.authSearch = "";
                        }
                        w.Close();
                    }
                    var empty = AuthSnapWindow(0); empty.ShowMain(); Snap.Save(empty, at("v2262-empty" + sfx), width, 700); empty.Close();
                }
            }
            finally { AuthClock = keepClock; }
        }
    }
}
