// Hallow Keys 2.24 - the window's side of Phone224.cs (what the PCs and Hallow Keys for Android 1.8 share inside the vault):
//  - at unlock and after every sync: this PC's line in the vault's PC list (version, what it accepts from a phone - at most once a day),
//    "Not a website" entries from this PC's settings the vault hasn't heard of moved in, and the settings list made to follow the vault
//  - "Not a website" / "Ask again" (Fix missing websites, the item hints, the extension's "Never for this login") change the vault's list
//    (then sync carries it to the other PCs and the phone) and the settings mirror
//  - a related-origins list the PC fetched for a passkey request is kept in the vault for the phone (only for sites with a passkey there)
//  - the Passkeys on Windows page gets an "On your phone" card: passkeys made on the phone, and the sites that share passkeys the PC checked
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowKeys
{
    public partial class MainWindow
    {
        bool learnHooked224;
        void AfterUnlock224()
        {
            if (vault == null) return;
            if (!learnHooked224 && !Snap.On)
            {
                learnHooked224 = true;
                RelatedOrigins.Learned = (rp, origins) => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (vault == null) return;
                    if (Shared224.Learn(vault.Data, rp, origins, DateTime.UtcNow.Ticks)) { TestLog("passkey: kept a related-origins list for the phone"); SaveVault(null); }
                }));
            }
            bool changed = Shared224.TouchPc(vault.Data, Device.Id, Device.Name, Program.Version, DateTime.UtcNow.Ticks);
            changed |= NotSitesFollow224();
            if (changed) SaveVault(null);
        }
        // after a sync merged something in: the settings mirror follows the vault (and old settings entries move in). True if the vault changed.
        bool NotSitesFollow224()
        {
            if (vault == null) return false;
            int moved = Shared224.MoveIn(vault.Data, S.HintsOff, DateTime.UtcNow.Ticks, Device.Id);
            if (moved > 0) TestLog("notsites: moved " + moved + " from settings into the vault");
            if (Shared224.Mirror(vault.Data, S.HintsOff)) S.Save();
            fixCountCache = null;
            return moved > 0;
        }
        void AfterSync224() { if (NotSitesFollow224()) SaveVault(null); }

        // "Not a website" (on) or "Ask again" (off) for one login: the vault's list, then the settings mirror, then saved and synced
        void SetNotSite(Item it, bool on)
        {
            if (vault == null || it == null) return;
            var changed = Shared224.SetNotSite(vault.Data, it.Id, on, Math.Max(DateTime.UtcNow.Ticks, (Shared224.Mark(vault.Data, it.Id) ?? new NotSiteMark()).T + 1), Device.Id);
            var h = Shared224.HintPrefix + it.Id;
            if (on && !S.HintsOff.Contains(h)) S.HintsOff.Add(h);
            if (!on) S.HintsOff.RemoveAll(x => x == h);
            S.Save(); fixCountCache = null;
            if (changed) SaveVault(null);
        }

        // ---- the Passkeys on Windows page: the phone
        void PhonePasskeys224(StackPanel s)
        {
            Action<string> para = t => s.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            Action<string> muted = t => s.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = Muted, Margin = new Thickness(0, 0, 0, 6) });
            para("Hallow Keys for Android 1.8 signs in with the passkeys in your vault and saves new ones made on the phone: it sends each one sealed through your sync folder, and Hallow Keys on this PC checks it (the site name, the key pair, the ids) before it joins your vault - then it works in your browsers here too.");
            var learned = vault == null || vault.Data.RelatedOrigins == null ? new List<RelatedSite>() : vault.Data.RelatedOrigins.OrderBy(x => x.RpId, StringComparer.Ordinal).ToList();
            if (learned.Count == 0)
            {
                muted("Sites that share one passkey across their domains (like Microsoft's sign-in): when Hallow Keys checks a site's list for you here, it keeps the list in your vault, so your phone - which has no internet - can use the passkey on the same domains. None kept yet.");
                return;
            }
            muted("Sites that share one passkey across their domains - the lists Hallow Keys checked here, kept in your vault for your phone (it has no internet). Refreshed whenever a sign-in here checks them again; your phone stops using a list after 90 days without one.");
            var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int row = 0;
            foreach (var r in learned.Take(20))
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var name = new TextBlock { Text = r.RpId, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 16, 6), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 260 };
                Grid.SetRow(name, row); g.Children.Add(name);
                var others = r.Origins.Select(o => o.Replace("https://", "")).Where(o => o != r.RpId).ToList();
                var when = new DateTime(r.T, DateTimeKind.Utc).ToLocalTime();
                var t = new TextBlock { Text = (others.Count == 0 ? "no other domains" : string.Join(", ", others.Take(6)) + (others.Count > 6 ? " and " + (others.Count - 6) + " more" : "")) + "  ·  checked " + when.ToString("d MMM yyyy"), Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
                Grid.SetRow(t, row); Grid.SetColumn(t, 1); g.Children.Add(t);
                row++;
            }
            s.Children.Add(g);
            if (learned.Count > 20) muted("And " + (learned.Count - 20) + " more.");
        }

        // ---- developer snapshots (made-up data only, nothing fetched, nothing saved)
        void Snap224(MainWindow unused)
        {
            var w = new MainWindow(false, true); var d = FakeData223();
            var pk = new Item { Type = "passkey", Title = "Example sign-in" }; ItemTypes.Ensure(pk); ItemTypes.Set(pk, "rpId", "login.example.com"); ItemTypes.Set(pk, "userName", "alex@example.com"); d.Items.Add(pk);
            var now = DateTime.UtcNow.Ticks;
            d.RelatedOrigins = new List<RelatedSite> {
                new RelatedSite { RpId = "login.example.com", Origins = { "https://login.example.com", "https://login.example-mail.test", "https://account.example-mail.test", "https://login.example-work.test" }, T = now - TimeSpan.TicksPerDay * 3 },
                new RelatedSite { RpId = "id.zqgames.example", Origins = { "https://id.zqgames.example", "https://store.zqgames-eu.example" }, T = now - TimeSpan.TicksPerDay * 40 } };
            w.vault = new Vault { Data = d }; w.S.SyncOn = false; w.S.SafetySnoozeUntil = DateTime.Now.AddDays(7).ToString("o"); w.S.OrganizeCardUntil = DateTime.Now.AddDays(7).ToString("o");
            foreach (var t in new[] { "Game launcher PIN", "Home Wi-Fi" }) Shared224.SetNotSite(d, d.Items.First(i => i.Title == t).Id, true, now, "f00df00df00df00df00df00df00df00d");
            Shared224.Mirror(d, w.S.HintsOff);
            var dir = snapDir;
            foreach (var width in new[] { 1180, 980 })
            {
                var sfx = width < 1000 ? "-narrow" : "";
                w.OpenFixSites(); Snap.Save(w, Path.Combine(dir, "v224-fix-notsites" + sfx + ".png"), width, 1900);
                w.view = "passkeys-windows"; w.ShowMain(); Snap.Save(w, Path.Combine(dir, "v224-passkeys-windows" + sfx + ".png"), width, 2300);
            }
            w.Close();
        }
    }
}
