// Hallow Keys 2.32 - site icons in every autofill list, and on the phone.
//  - The vault: with Site icons on (Settings > Site icons - the same privacy rules: only https addresses with a public name, fetched by
//    this PC from the site itself), each fetched icon is also kept ON THE LOGIN as "SiteIcon": { "Png": "<base64 PNG, at most 64 x 64 and
//    8 KB>", "T": <UTC ticks of the fetch>, "Host": "<the site it came from>" }. "Png": "" is a removal mark (Site icons turned off on a
//    PC, or the login's website changed): the latest T wins on sync, field by field, apart from the item's revision - an icon is not an
//    edit (no revision, no conflict copy, not in the item's hash). Older versions (2.31 and before) and the phone (Hallow Keys for Android
//    1.14) keep it as data they don't know; the phone has no internet, so this is its only way to show a site's real icon.
//  - Turning Site icons off deletes the icon cache (as before) and marks every login's icon removed (synced to the other PCs and phones).
//  - The autofill lists: "match" and "search" rows carry "origin" (the saved address's scheme://host[:port], so Hallow Browser can find its
//    own favicon for a local device's port) and, when the request says icons:true, "icon" (a data:image/png;base64 URI, at most 8 KB) with
//    "iconKind": "site" (the stored / fetched icon - Site icons on) or "logo" (a built-in logo, drawn here: no network). No icon = the
//    coloured letter. Capability "icons"; Hallow Browser 1.29 never asks, so it gets no icons (it ignores "origin").
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowKeys
{
    [DataContract] public class SiteIconData : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Png = "";     // base64 PNG ("" = removed)
        [DataMember] public long T;              // UTC ticks of the fetch / removal (the latest wins)
        [DataMember(EmitDefaultValue = false)] public string Host;   // the site it came from
        public SiteIconData Clone() { return new SiteIconData { Png = Png, T = T, Host = Host, ExtensionData = ExtensionData }; }
        [OnDeserialized] void Fix(StreamingContext c) { if (Png == null) Png = ""; }
    }

    public static class Icons232
    {
        public const int MaxBytes = 8 * 1024, MaxPx = 64;
        // a PNG that may go into the vault / a list: PNG, at most 64 x 64 and 8 KB
        public static bool Fits(byte[] png)
        {
            if (png == null || png.Length < 8 || png.Length > MaxBytes) return false;
            if (!(png[0] == 0x89 && png[1] == 0x50 && png[2] == 0x4E && png[3] == 0x47)) return false;
            try
            {
                var d = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                var f = d.Frames[0]; return f.PixelWidth >= 1 && f.PixelHeight >= 1 && f.PixelWidth <= MaxPx && f.PixelHeight <= MaxPx;
            }
            catch { return false; }
        }
        // the login's stored icon, if it's for the site the login has now (null = none / removed / another site)
        public static byte[] Stored(Item it, string host)
        {
            var s = it == null ? null : it.SiteIcon;
            if (s == null || string.IsNullOrEmpty(s.Png) || host == null || !string.Equals(s.Host ?? "", host, StringComparison.OrdinalIgnoreCase)) return null;
            try { var b = Convert.FromBase64String(s.Png); return Fits(b) ? b : null; } catch { return null; }
        }
        // a fetched icon onto the login (only newer than what it has, only if it changed). True if the item changed.
        public static bool Put(Item it, string host, byte[] png, long ticksUtc)
        {
            if (it == null || host == null || !Fits(png)) return false;
            var b64 = Convert.ToBase64String(png); var s = it.SiteIcon;
            if (s != null && s.T >= ticksUtc) return false;
            if (s != null && s.Png == b64 && string.Equals(s.Host, host, StringComparison.OrdinalIgnoreCase)) return false;
            it.SiteIcon = new SiteIconData { Png = b64, T = ticksUtc, Host = host }; return true;
        }
        // a removal mark (Site icons off, or the login's website changed). True if the item changed.
        public static bool Remove(Item it, long ticksUtc)
        {
            if (it == null || it.SiteIcon == null || it.SiteIcon.Png.Length == 0 || it.SiteIcon.T >= ticksUtc) return false;
            it.SiteIcon = new SiteIconData { Png = "", T = ticksUtc, Host = it.SiteIcon.Host }; return true;
        }
        // sync: the latest of the two copies' icons goes onto the merged item (whichever copy's content won)
        public static void MergeOnto(Item merged, Item l, Item r)
        {
            if (merged == null) return;
            SiteIconData best = null;
            foreach (var x in new[] { l, r }) { if (x == null || x.SiteIcon == null) continue; if (best == null || x.SiteIcon.T > best.T || (x.SiteIcon.T == best.T && string.CompareOrdinal(x.SiteIcon.Png, best.Png) > 0)) best = x.SiteIcon; }
            if (best != null && (merged.SiteIcon == null || merged.SiteIcon.T != best.T || merged.SiteIcon.Png != best.Png)) merged.SiteIcon = best.Clone();
        }
        // in the sync digest only when present (vaults without icons digest exactly as before)
        public static string Digest(VaultData d)
        {
            var l = d.Items.Concat(d.Trash).Where(i => i.SiteIcon != null).OrderBy(i => i.Id, StringComparer.Ordinal).Select(i => i.Id + ":" + i.SiteIcon.T + ":" + i.SiteIcon.Png.Length).ToList();
            return l.Count == 0 ? "" : "|si" + string.Join(",", l);
        }
        public static string DataUri(byte[] png) { return png == null ? null : "data:image/png;base64," + Convert.ToBase64String(png); }

        // a built-in logo as a PNG (32 x 32, drawn here from the compiled glyph - no file, no network); null for a brand without a logo
        static readonly Dictionary<string, byte[]> logos = new Dictionary<string, byte[]>();
        public static byte[] LogoPng(Brand b)
        {
            if (b == null || b.Icon == null) return null;
            lock (logos)
            {
                byte[] png; if (logos.TryGetValue(b.Name, out png)) return png;
                try
                {
                    var tile = Brands.Tile(b, 32); tile.ToolTip = null;
                    tile.Measure(new Size(32, 32)); tile.Arrange(new Rect(0, 0, 32, 32)); tile.UpdateLayout();
                    var rt = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32); rt.Render(tile);
                    var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rt));
                    using (var ms = new MemoryStream()) { enc.Save(ms); png = ms.ToArray(); }
                    if (!Fits(png)) png = null;
                }
                catch { png = null; }
                logos[b.Name] = png; return png;
            }
        }
    }

    public partial class NativeServer
    {
        // the row's icon: (data URI, "site" | "logo"), or null (the coloured letter). Set by the window (it knows Site icons and the cache).
        public Func<Item, Tuple<string, string>> RowIcon = it => { var b = Brands.For(it); var png = Icons232.LogoPng(b); return png == null ? null : Tuple.Create(Icons232.DataUri(png), "logo"); };
        [ThreadStatic] static bool iconsWanted;
        // where the login is saved: "https://nas.example:9443" (scheme, host, a port only when one was typed)
        public static string OriginOf232(Item i)
        {
            foreach (var u in i.Urls) { var p = Domain.Parse(u); if (p == null) continue; var h = Domain.Ascii(p.Host); if (h == null) continue; return p.Scheme + "://" + h + (Domain.HasExplicitPort(u) ? ":" + p.Port : ""); }
            return null;
        }
        void Icon232(Dictionary<string, object> o, Item i)
        {
            var org = OriginOf232(i); if (org != null) o["origin"] = org;
            if (!iconsWanted) return;
            Tuple<string, string> ic = null; try { ic = RowIcon(i); } catch { }
            if (ic != null && ic.Item1 != null && ic.Item1.Length <= 12000) { o["icon"] = ic.Item1; o["iconKind"] = ic.Item2; }
        }
    }

    public partial class MainWindow
    {
        // the window's answer for a row: this PC's fetched icon or the login's stored one (Site icons on), else the built-in logo
        Tuple<string, string> RowIcon232(Item it)
        {
            if (S.SiteIcons)
            {
                var h = SiteIcons.HostFor(it);
                if (h != null)
                {
                    byte[] png = null; bool k, f;
                    if (icons != null) { png = icons.Get(h, out k, out f); if (!Icons232.Fits(png)) png = null; }
                    if (png == null) png = Icons232.Stored(it, h);
                    if (png != null) return Tuple.Create(Icons232.DataUri(png), "site");
                }
            }
            var logo = Icons232.LogoPng(Brands.For(it));
            return logo == null ? null : Tuple.Create(Icons232.DataUri(logo), "logo");
        }
        // the login's stored icon for the list (fetched on another PC) when this PC's cache has none
        ImageSource VaultIconImage(Item it, string host)
        {
            var png = Icons232.Stored(it, host); if (png == null) return null;
            try { var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = new MemoryStream(png); bi.EndInit(); bi.Freeze(); return bi; } catch { return null; }
        }
        // the fetched icons onto the logins (Site icons on): newer fetches only; a login whose website changed gets a removal mark
        int IconsToVault232()
        {
            if (!S.SiteIcons || vault == null || icons == null) return 0;
            int n = 0; var now = DateTime.UtcNow.Ticks;
            foreach (var it in vault.Data.Items.Concat(vault.Data.Trash).Where(i => i.Type == "login"))
            {
                var h = SiteIcons.HostFor(it);
                if (h == null) { if (Icons232.Remove(it, now)) n++; continue; }
                if (it.SiteIcon != null && it.SiteIcon.Png.Length > 0 && !string.Equals(it.SiteIcon.Host, h, StringComparison.OrdinalIgnoreCase) && Icons232.Remove(it, now)) n++;
                byte[] png; long t; if (!icons.TryGet(h, out png, out t) || png == null) continue;
                if (Icons232.Put(it, h, png, t)) n++;
            }
            return n;
        }
        void SaveIconsToVault232()
        {
            var n = IconsToVault232(); if (n == 0) return;
            TestLog("icons: " + n + " stored in the vault");
            try { vault.Save(); saveSeq++; if (S.SyncOn) SyncSoon(1500); } catch { }   // quietly: an icon isn't an edit
        }
        // Site icons turned off: every stored icon gets a removal mark
        void ClearVaultIcons232()
        {
            if (vault == null) return; int n = 0; var now = DateTime.UtcNow.Ticks;
            foreach (var it in vault.Data.Items.Concat(vault.Data.Trash)) if (Icons232.Remove(it, now)) n++;
            if (n == 0) return;
            TestLog("icons: " + n + " removed from the vault");
            try { vault.Save(); saveSeq++; if (S.SyncOn) SyncSoon(1500); } catch { }
        }
    }
}
