// Hallow Keys 2.29 - the Wallet, the parts without a window (with Hallow Keys for Android 1.12):
//  - four new kinds of item (Types16.cs): Loyalty card, Gift card, Pass / ticket and ID / insurance card. Payment cards stay the "card" kind.
//    Everything lives in the item's own fields and files, so Hallow Keys 2.28 and the phone's 1.11 open, show and save them unchanged (an
//    unknown kind shows its fields as they are) - no new file format.
//  - card photos and pass pictures are the item's files with fixed names (card-front.jpg, card-back.jpg, pass-logo.png, pass-strip.png)
//  - the colour of each card: its own "Card colour" field, else the built-in brand table (offline), else the front photo's main colour
//    (Wallet229UI.cs), else its folder's colour (2.28), else the section's colour
//  - gift cards: the balance and its history ("2026-11-20 -8.20 Coffee" per line, newest first, in the "Balance history" field); Spend / Add
//  - Apple Wallet passes (.pkpass: a zip with pass.json and pictures): read into a pass, loyalty card or gift card - the barcode's message and
//    format, the fields, the colours, the logo and strip pictures. The pass's signature isn't checked: Hallow Keys only keeps what it shows.
//  - reminders: wallet cards 30 and 7 days before they expire (as well as the usual expiry reminder), gift cards running low; counts only
//  - Hub status: "1 card expires soon"
//  - the phone's changes (PhoneSync220.cs): level 4 = these kinds and their photos; Hallow Keys 2.28 refuses them with a reason
// Tap to pay at a till is not something Hallow Keys can do: it needs the card network's own tokens (Google / Samsung / Apple Pay).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowKeys
{
    public class StoreBrand { public string Name, Color, Logo; public string[] Words; }
    public class BalanceEntry { public DateTime Date; public decimal Amount; public string Note = ""; }

    public static class Wallet
    {
        public const string Loyalty = "loyalty", Gift = "giftcard", Pass = "pass", IdCard = "idcard";
        public static readonly string[] Kinds = { Loyalty, Gift, Pass, IdCard };
        public static readonly string[] Sections = { "payment", "loyalty", "gift", "pass", "other" };
        public const string NoTapToPay = "Paying by tapping your phone at a till isn't possible here - that needs your bank's card network (Google Pay, Samsung Pay or Apple Pay). Hallow Keys keeps your cards' details, barcodes and passes.";
        public const decimal LowBalance = 5m;
        public const int MaxPhotoBytes = 300 * 1024, MaxPhotos = 4;
        public static readonly string[] PhotoNames = { "card-front.jpg", "card-back.jpg", "card-front.png", "card-back.png", "pass-logo.png", "pass-strip.png" };

        public static string SectionOf(Item it)
        {
            if (it == null) return null;
            switch (it.Type)
            {
                case "card": return "payment";
                case Loyalty: case "membership": return "loyalty";
                case Gift: return "gift";
                case Pass: return "pass";
                case IdCard: case "driving": return "other";
            }
            return null;
        }
        public static bool InWallet(Item it) { return SectionOf(it) != null; }
        public static bool IsWalletKind(string type) { return Kinds.Contains(type); }
        public static string SectionName(string s) { return s == "payment" ? "Payment cards" : s == "loyalty" ? "Loyalty and membership" : s == "gift" ? "Gift cards" : s == "pass" ? "Passes and tickets" : "Other cards"; }
        public static string SectionColor(string s) { return s == "payment" ? "#2B4C7E" : s == "loyalty" ? "#2F8F6B" : s == "gift" ? "#B0457A" : s == "pass" ? "#3A5BA8" : "#5E6670"; }
        static string V(Item it, string k) { return ItemTypes.Val(it, k).Trim(); }

        // ---- what the card shows
        public static string Brand(Item it)
        {
            switch (it.Type)
            {
                case Loyalty: case Gift: return First(V(it, "store"), it.Title);
                case "membership": return First(V(it, "org"), it.Title);
                case Pass: return First(V(it, "org"), it.Title);
                case IdCard: return First(V(it, "issuer"), V(it, "kind"), it.Title);
                case "driving": return First(V(it, "country"), "Driving licence");
                case "card": return First(NetworkName(Network(it.CardNumber)), "Card");
            }
            return it.Title;
        }
        static string First(params string[] s) { return s.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? ""; }
        // the number shown on the card (payment cards masked)
        public static string ShownNumber(Item it)
        {
            switch (it.Type)
            {
                case "card": return Masked(it.CardNumber);
                case Loyalty: case Gift: case "membership": return V(it, "number");
                case IdCard: return V(it, "number").Length > 0 ? Masked(V(it, "number")) : "";
                case "driving": return V(it, "number").Length > 0 ? Masked(V(it, "number")) : "";
                case Pass: return V(it, "ref");
            }
            return "";
        }
        public static string Masked(string number)
        {
            var d = new string((number ?? "").Where(char.IsLetterOrDigit).ToArray());
            return d.Length == 0 ? "" : d.Length <= 4 ? "•••• " + d : "•••• " + d.Substring(d.Length - 4);
        }
        // the number to type at a till ("Show number large"), grouped in fours
        public static string Grouped(string number)
        {
            var d = (number ?? "").Trim(); if (d.Contains(' ') || !d.All(char.IsDigit)) return d;   // only plain digits are grouped ("LIB-004217" stays as it is)
            var sb = new StringBuilder(); for (int i = 0; i < d.Length; i++) { if (i > 0 && i % 4 == 0) sb.Append(' '); sb.Append(d[i]); }
            return sb.ToString();
        }

        // ---- payment card networks (from the number's first digits)
        public static string Network(string number)
        {
            var d = new string((number ?? "").Where(char.IsDigit).ToArray()); if (d.Length < 4) return "";
            int two = int.Parse(d.Substring(0, 2)), four = int.Parse(d.Substring(0, 4)), six = d.Length >= 6 ? int.Parse(d.Substring(0, 6)) : -1;
            if (d[0] == '4') return "visa";
            if ((two >= 51 && two <= 55) || (four >= 2221 && four <= 2720)) return "mastercard";
            if (two == 34 || two == 37) return "amex";
            if (four == 6011 || two == 65 || (six >= 622126 && six <= 622925) || (four >= 6440 && four <= 6499)) return "discover";
            if (four >= 3528 && four <= 3589) return "jcb";
            if (two == 36 || two == 38 || two == 39 || (four >= 3000 && four <= 3059)) return "diners";
            if (two == 62) return "unionpay";
            if (two == 50 || (two >= 56 && two <= 69)) return "maestro";
            return "";
        }
        public static string NetworkName(string n) { return n == "visa" ? "Visa" : n == "mastercard" ? "Mastercard" : n == "amex" ? "American Express" : n == "discover" ? "Discover" : n == "jcb" ? "JCB" : n == "diners" ? "Diners Club" : n == "unionpay" ? "UnionPay" : n == "maestro" ? "Maestro" : ""; }
        public static string NetworkLogo(string n) { return n == "visa" ? "cc-visa" : n == "mastercard" ? "cc-mastercard" : n == "amex" ? "cc-amex" : n == "discover" ? "cc-discover" : null; }
        public static string NetworkColor(string n) { return n == "visa" ? "#1A1F71" : n == "mastercard" ? "#2A2A2E" : n == "amex" ? "#2E77BC" : n == "discover" ? "#E2761B" : n == "jcb" ? "#0B4EA2" : n == "diners" ? "#0079BE" : n == "unionpay" ? "#C8102E" : null; }
        // a payment card's expiry: the last day of its month (null = none or unreadable)
        public static DateTime? CardExpiry(Item it)
        {
            string m, y; if (!FormData.ParseExpiry(it.Expiry, out m, out y)) return null;
            return new DateTime(int.Parse(y), int.Parse(m), 1).AddMonths(1).AddDays(-1);
        }
        public static DateTime? ExpiryOf(Item it)
        {
            if (it.Type == "card") return CardExpiry(it);
            DateTime d; return Dates.TryParse(V(it, "expires"), out d) ? d.Date : (DateTime?)null;
        }

        // ---- the built-in brand table (colours only; a logo where Font Awesome Free has one) - nothing is ever fetched
        public static readonly List<StoreBrand> Brands = new List<StoreBrand> {
            SB("Amazon", "#232F3E", "amazon"), SB("Apple", "#1D1D1F", "apple"), SB("Google", "#4285F4", "google"), SB("Google Play", "#01875F", "google-play"), SB("Steam", "#171A21", "steam"),
            SB("PlayStation", "#003791", "playstation"), SB("Xbox", "#107C10", "xbox"), SB("Nintendo", "#E60012"), SB("eBay", "#0064D2", "ebay"), SB("Etsy", "#F1641E", "etsy"),
            SB("Spotify", "#1DB954", "spotify"), SB("Netflix", "#E50914"), SB("Uber", "#000000", "uber"), SB("Lyft", "#FF00BF", "lyft"), SB("Airbnb", "#FF5A5F", "airbnb"),
            SB("Starbucks", "#00704A"), SB("Costa", "#6D1F37", null, "costa coffee"), SB("Pret", "#862633", null, "pret a manger"), SB("Caffè Nero", "#1A1A1A", null, "caffe nero", "nero"),
            SB("Dunkin'", "#FF671F", null, "dunkin", "dunkin donuts"), SB("McDonald's", "#DA291C", null, "mcdonalds"), SB("Burger King", "#D62300"), SB("Subway", "#008C15"), SB("Domino's", "#006491", null, "dominos"),
            SB("Tesco", "#00539F", null, "tesco clubcard", "clubcard"), SB("Sainsbury's", "#F06C00", null, "sainsburys", "nectar"), SB("Asda", "#78BE20"), SB("Morrisons", "#00563F"), SB("Waitrose", "#5C8A2E"),
            SB("Lidl", "#0050AA", null, "lidl plus"), SB("Aldi", "#00005F"), SB("Co-op", "#00B1E7", null, "coop"), SB("Boots", "#05054B", null, "boots advantage"), SB("Superdrug", "#E5007E"),
            SB("Marks & Spencer", "#1F1F1F", null, "m&s", "marks and spencer", "sparks"), SB("IKEA", "#0058A3", null, "ikea family"), SB("H&M", "#E50010", null, "h and m"), SB("Zara", "#1A1A1A"), SB("Uniqlo", "#FF0000"),
            SB("Sephora", "#1A1A1A"), SB("Walmart", "#0071CE"), SB("Target", "#CC0000", null, "target circle"), SB("Costco", "#E31837"), SB("Kroger", "#0068B3"), SB("Safeway", "#E21A2C"),
            SB("Whole Foods", "#00674B"), SB("Trader Joe's", "#BA0C2F", null, "trader joes"), SB("CVS", "#CC0000", null, "cvs pharmacy", "extracare"), SB("Walgreens", "#E31837"), SB("Best Buy", "#0046BE"),
            SB("Home Depot", "#F96302", null, "the home depot"), SB("Lowe's", "#004990", null, "lowes"), SB("Macy's", "#E21A2C", null, "macys"), SB("Nordstrom", "#1A1A1A"),
            SB("Shell", "#F7C600"), SB("BP", "#009B3A"), SB("Esso", "#ED1C24"),
            SB("British Airways", "#075AAA", null, "executive club"), SB("Lufthansa", "#05164D", null, "miles & more"), SB("KLM", "#00A1DE", null, "flying blue"), SB("Air France", "#002157"),
            SB("Emirates", "#D71921", null, "skywards"), SB("Delta", "#003366", null, "skymiles"), SB("United", "#005DAA", null, "mileageplus"), SB("American Airlines", "#0078D2", null, "aadvantage"),
            SB("Southwest", "#304CB2"), SB("Ryanair", "#073590"), SB("easyJet", "#FF6600"), SB("Amtrak", "#004B87"), SB("Eurostar", "#0E1C3D"), SB("Deutsche Bahn", "#EC0016", null, "db", "bahncard"),
            SB("Trainline", "#00A88F"), SB("Hilton", "#104C97", null, "hilton honors"), SB("Marriott", "#8A0C2E", null, "marriott bonvoy", "bonvoy"), SB("IHG", "#F26B1D", null, "ihg one rewards"),
            SB("Hertz", "#FFD100"), SB("Avis", "#D4002A"), SB("PayPal", "#003087", "paypal"), SB("Shopify", "#5E8E3E", "shopify") };
        static StoreBrand SB(string name, string color, string logo = null, params string[] words)
        {
            return new StoreBrand { Name = name, Color = color, Logo = logo, Words = new[] { Key(name) }.Concat(words.Select(Key)).ToArray() };
        }
        static string Key(string s) { return new string((s ?? "").ToLowerInvariant().Replace("'", "").Replace("’", "").Replace("è", "e").Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '&').ToArray()).Trim(); }
        public static StoreBrand BrandOf(Item it)
        {
            foreach (var name in new[] { Brand(it), it.Title })
            {
                var k = Key(name); if (k.Length == 0) continue;
                var b = Brands.FirstOrDefault(x => x.Words.Contains(k)) ?? Brands.FirstOrDefault(x => x.Words.Any(w => w.Length >= 3 && (k.StartsWith(w + " ") || k.EndsWith(" " + w))));
                if (b != null) return b;
            }
            return null;
        }
        public static bool IsHex(string c) { return c != null && c.Length == 7 && c[0] == '#' && c.Skip(1).All(Uri.IsHexDigit); }
        // the card's colour without its photo (the UI asks the photo when this says null): own colour, brand, network
        public static string ColorWithoutPhoto(Item it)
        {
            var own = V(it, "color"); if (IsHex(own)) return own.ToUpperInvariant();
            var b = BrandOf(it); if (b != null) return b.Color;
            if (it.Type == "card") return NetworkColor(Network(it.CardNumber));
            return null;
        }
        public static string FolderColor(VaultData d, Item it) { var s = it.Folder.Length > 0 ? FolderStyles.Get(d, it.Folder) : null; return s != null && IsHex(s.Color) ? s.Color : null; }
        // dark text on light cards, white on dark ones
        public static bool IsLight(string hex)
        {
            if (!IsHex(hex)) return false;
            int r = Convert.ToInt32(hex.Substring(1, 2), 16), g = Convert.ToInt32(hex.Substring(3, 2), 16), b = Convert.ToInt32(hex.Substring(5, 2), 16);
            return (0.299 * r + 0.587 * g + 0.114 * b) > 170;
        }

        // ---- the barcode on a card: its format and value (loyalty and gift cards fall back to the card number as Code 128)
        public static bool BarcodeOf(Item it, out string format, out string value)
        {
            format = Barcodes.Normal(V(it, "format")); value = ItemTypes.Val(it, "barcode");
            if (value.Length == 0 && (it.Type == Loyalty || it.Type == Gift || it.Type == "membership")) value = V(it, "number").Replace(" ", "");
            if (value.Length == 0) return false;
            if (!Barcodes.Formats.Contains(format)) format = value.All(char.IsDigit) && value.Length == 13 && Barcodes.Problem("ean13", value) == null ? "ean13" : Barcodes.Problem("code128", value) == null ? "code128" : "qr";
            return Barcodes.Problem(format, value) == null;
        }

        // ---- gift cards: money and the balance history
        public static bool ParseMoney(string s, out decimal value, out string prefix, out string suffix)
        {
            value = 0; prefix = suffix = ""; s = (s ?? "").Trim(); if (s.Length == 0) return false;
            int a = 0; while (a < s.Length && !char.IsDigit(s[a]) && s[a] != '-') a++;
            int z = s.Length; while (z > a && !char.IsDigit(s[z - 1])) z--;
            if (z <= a) return false;
            prefix = s.Substring(0, a).Trim(); suffix = s.Substring(z).Trim();
            var num = s.Substring(a, z - a).Replace(" ", "").Replace(" ", "");
            int lc = num.LastIndexOf(','), ld = num.LastIndexOf('.');
            if (lc > ld && num.Length - lc - 1 == 2) num = num.Replace(".", "").Replace(',', '.'); else num = num.Replace(",", "");
            return decimal.TryParse(num, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        }
        public static string Money(decimal v, string prefix, string suffix)
        {
            var n = Math.Abs(v).ToString("0.00", CultureInfo.InvariantCulture);
            return (v < 0 ? "-" : "") + prefix + n + (suffix.Length > 0 ? " " + suffix : "");
        }
        public static List<BalanceEntry> History(Item it)
        {
            var o = new List<BalanceEntry>();
            foreach (var line in ItemTypes.Val(it, "history").Split('\n'))
            {
                var e = ParseHistoryLine(line); if (e != null) o.Add(e);
            }
            return o;
        }
        public static BalanceEntry ParseHistoryLine(string line)
        {
            var p = (line ?? "").Trim().Split(new[] { ' ' }, 3, StringSplitOptions.RemoveEmptyEntries);
            DateTime d; decimal a;
            if (p.Length < 2 || !DateTime.TryParseExact(p[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ||
                !decimal.TryParse(p[1], NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out a)) return null;
            return new BalanceEntry { Date = d, Amount = a, Note = p.Length > 2 ? p[2].Trim() : "" };
        }
        public static string HistoryLine(BalanceEntry e)
        {
            var note = new string((e.Note ?? "").Where(c => c >= 32).ToArray()).Trim(); if (note.Length > 60) note = note.Substring(0, 60);
            return e.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " " + (e.Amount >= 0 ? "+" : "-") + Math.Abs(e.Amount).ToString("0.00", CultureInfo.InvariantCulture) + (note.Length > 0 ? " " + note : "");
        }
        // "Spent $8.20" (amount < 0) / "Added $10.00": the balance moves, the line goes on top of the history. Null = done, else why not.
        public static string ChangeBalance(Item it, decimal amount, string note, DateTime when)
        {
            if (it.Type != Gift) return "Only gift cards have a balance.";
            if (amount == 0) return "Type an amount.";
            decimal bal; string pre, suf; var cur = V(it, "balance");
            if (cur.Length == 0) { bal = 0; pre = suf = ""; }
            else if (!ParseMoney(cur, out bal, out pre, out suf)) return "The card's balance isn't a number - fix it first.";
            ItemTypes.Ensure(it);
            if (bal + amount < 0) return "That's more than the balance (" + Money(bal, pre, suf) + ").";
            ItemTypes.Set(it, "balance", Money(bal + amount, pre, suf));
            var lines = ItemTypes.Val(it, "history").Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList();
            lines.Insert(0, HistoryLine(new BalanceEntry { Date = when.Date, Amount = amount, Note = note }));
            ItemTypes.Set(it, "history", string.Join("\n", lines.Take(200)));
            return null;
        }
        public static string Describe(BalanceEntry e, string prefix, string suffix)
        {
            return (e.Amount < 0 ? "Spent " : "Added ") + Money(Math.Abs(e.Amount), prefix, suffix) + (e.Note.Length > 0 ? " - " + e.Note : "");
        }
        public static bool LowBalanceOf(Item it, out decimal bal)
        {
            string p, s; bal = 0;
            return it.Type == Gift && ParseMoney(V(it, "balance"), out bal, out p, out s) && bal > 0 && bal <= LowBalance;
        }

        // ---- passes: when they are for
        public static DateTime? When(Item it)
        {
            var s = V(it, "when"); if (s.Length == 0) return null;
            DateTime d;
            if (DateTime.TryParseExact(s, new[] { "yyyy-MM-dd HH:mm", "yyyy-MM-dd H:mm", "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
            return Dates.TryParse(s, out d) ? d : (DateTime?)null;
        }
        public static string ShowWhen(DateTime d) { return d.TimeOfDay == TimeSpan.Zero ? d.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture) : d.ToString("ddd d MMM yyyy, HH:mm", CultureInfo.InvariantCulture); }

        // ---- checks on a wallet item the phone sent (after it's built - PhoneSync220): null = fine
        public static string PhoneProblem(Item it)
        {
            if (!IsWalletKind(it.Type) && it.Type != "card" && it.Type != "membership") return null;
            var f = ItemTypes.Val(it, "format").Trim(); var bc = ItemTypes.Val(it, "barcode");
            if (f.Length > 0 && !Barcodes.Formats.Contains(Barcodes.Normal(f))) return "\"" + f + "\" isn't a kind of barcode Hallow Keys knows.";
            if (f.Length > 0 && bc.Length > 0) { var p = Barcodes.Problem(f, bc); if (p != null) return p; }
            var c = V(it, "color"); if (c.Length > 0 && !IsHex(c)) return "The card colour isn't a colour (#RRGGBB).";
            decimal b; string pre, suf; var bal = V(it, "balance");
            if (it.Type == Gift && bal.Length > 0 && !ParseMoney(bal, out b, out pre, out suf)) return "The gift card's balance isn't an amount.";
            foreach (var line in ItemTypes.Val(it, "history").Split('\n').Where(l => l.Trim().Length > 0)) if (ParseHistoryLine(line) == null) return "A line of the balance history isn't valid.";
            if (it.Files.Count(x => PhotoNames.Contains(x.Name)) > MaxPhotos) return "Too many card photos.";
            return null;
        }
        // the phone's "photos": [{"name": "card-front.jpg", "data": <base64 JPEG / PNG, or "" to take it off>}] - null = fine
        public static string CheckPhotos(object o, string type)
        {
            if (!IsWalletKind(type) && type != "card" && type != "membership") return "Photos go on wallet cards only.";
            var l = o as ArrayList; if (l == null || l.Count > MaxPhotos) return "The card photos are damaged.";
            var seen = new HashSet<string>();
            foreach (var x in l)
            {
                var m = x as Dictionary<string, object>; if (m == null || m.Keys.Any(k => k != "name" && k != "data")) return "The card photos are damaged.";
                var name = m.ContainsKey("name") ? m["name"] as string : null; var data = m.ContainsKey("data") ? m["data"] as string : null;
                if (name == null || data == null || !PhotoNames.Contains(name) || !seen.Add(name)) return "A card photo has a name Hallow Keys doesn't take.";
                if (data.Length == 0) continue;
                byte[] b; try { b = Convert.FromBase64String(data); } catch { return "A card photo is damaged."; }
                if (b.Length > MaxPhotoBytes) return "A card photo is too big.";
                if (!IsImage(b)) return "A card photo isn't a JPEG or PNG picture.";
            }
            return null;
        }
        public static bool IsImage(byte[] b) { return b != null && ((b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) || (b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47)); }
        public static void PutPhotos(Item p, ArrayList l)
        {
            foreach (Dictionary<string, object> m in l)
            {
                var name = (string)m["name"]; var data = (string)m["data"];
                p.Files.RemoveAll(f => f.Name == name || (name.StartsWith("card-") && f.Name.StartsWith(name.Substring(0, name.Length - 4) + ".")));
                if (data.Length > 0) p.Files.Add(new Attachment { Name = name, Data = Convert.FromBase64String(data) });
            }
        }
        public static Attachment Photo(Item it, string which)   // "front", "back", "logo", "strip"
        {
            var pre = which == "logo" || which == "strip" ? "pass-" + which + "." : "card-" + which + ".";
            return it.Files.FirstOrDefault(f => f.Name.StartsWith(pre, StringComparison.OrdinalIgnoreCase) && IsImage(f.Data));
        }

        // ---- reminders (counts and kinds only, never names or numbers)
        public static List<Item> Cards(VaultData d) { return d.Items.Where(InWallet).ToList(); }
        public static int ExpiringSoon(VaultData d, DateTime now) { return Cards(d).Count(i => { var e = ExpiryOf(i); return e != null && (e.Value - now.Date).TotalDays >= 0 && (e.Value - now.Date).TotalDays <= 30; }); }
        public static string HubLine(VaultData d, DateTime now) { int n = ExpiringSoon(d, now); return n == 0 ? null : n == 1 ? "1 card expires soon" : n + " cards expire soon"; }
        // wallet reminders not shown yet: 30 days before (when the usual reminder comes later than that) and 7 days before; gift cards that
        // are running low (marks kept in [lowSeen], this PC's settings). Marks expiry stages in the vault (ExpiryNotified, as Expiry.DueMessage).
        public static string DueMessage(VaultData d, DateTime now, int usualDays, List<string> lowSeen)
        {
            var due30 = new List<Item>(); var due7 = new List<Item>(); var low = new List<Item>();
            var entries = Expiry.All(d, now);
            foreach (var it in Cards(d))
            {
                var exp = ExpiryOf(it); if (exp == null) continue;
                var e = entries.FirstOrDefault(x => x.Item == it && x.Date == exp.Value); if (e == null) continue;
                int left = e.DaysLeft; if (left < 0) continue;
                if (left <= 7 && usualDays > 7) { if (!d.ExpiryNotified.Contains(e.Key + "|w7")) { d.ExpiryNotified.Add(e.Key + "|w7"); if (!d.ExpiryNotified.Contains(e.Key + "|w30")) d.ExpiryNotified.Add(e.Key + "|w30"); due7.Add(it); } }
                else if (left <= 30 && usualDays < 30) { if (!d.ExpiryNotified.Contains(e.Key + "|w30")) { d.ExpiryNotified.Add(e.Key + "|w30"); due30.Add(it); } }
            }
            if (lowSeen != null)
            {
                var live = new HashSet<string>();
                foreach (var it in Cards(d))
                {
                    decimal bal; if (!LowBalanceOf(it, out bal)) continue;
                    var k = it.Id + "|" + bal.ToString("0.00", CultureInfo.InvariantCulture); live.Add(k);
                    if (!lowSeen.Contains(k)) { lowSeen.Add(k); low.Add(it); }
                }
                lowSeen.RemoveAll(k => !live.Contains(k));
            }
            var parts = new List<string>();
            Func<List<Item>, string> n = l => l.Count == 1 ? "1 card" : l.Count + " cards";
            if (due7.Count > 0) parts.Add(n(due7) + (due7.Count == 1 ? " expires" : " expire") + " within 7 days");
            if (due30.Count > 0) parts.Add(n(due30) + (due30.Count == 1 ? " expires" : " expire") + " within 30 days");
            if (low.Count > 0) parts.Add(low.Count == 1 ? "1 gift card is running low" : low.Count + " gift cards are running low");
            return parts.Count == 0 ? null : string.Join("; ", parts) + ". Open Hallow Keys > Wallet to see which.";
        }

        // ---- a new wallet item of a kind, with the kind's fields
        public static Item New(string type)
        {
            var it = new Item { Type = type }; ItemTypes.Ensure(it); return it;
        }
    }

    // ---- Apple Wallet passes (.pkpass)
    public class PkPassException : Exception { public PkPassException(string m) : base(m) { } }   // a plain-words reason (the zip library's own errors become "damaged")
    public static class PkPass
    {
        public const int MaxZipBytes = 10 * 1024 * 1024, MaxJsonBytes = 512 * 1024;
        public class Result { public Item Item; public string Style = ""; }
        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = MaxJsonBytes * 2, RecursionLimit = 30 };

        public static Item Read(byte[] zip) { return Parse(zip).Item; }
        public static Result Parse(byte[] zip)
        {
            if (zip == null || zip.Length < 22 || zip.Length > MaxZipBytes) throw new PkPassException("That isn't a pass file (.pkpass) - or it's too big.");
            Dictionary<string, object> pass; var images = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase); Dictionary<string, string> strings = null;
            try
            {
                using (var z = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
                {
                    var pj = z.Entries.FirstOrDefault(e => e.FullName == "pass.json"); if (pj == null) throw new PkPassException("That isn't a pass file (.pkpass): it has no pass.json.");
                    var json = ReadEntry(pj, MaxJsonBytes); if (json == null) throw new PkPassException("The pass is too big.");
                    pass = js.Deserialize<Dictionary<string, object>>(Decode(json));
                    foreach (var n in new[] { "logo@2x.png", "logo.png", "strip@2x.png", "strip.png" })
                    {
                        var e = z.Entries.FirstOrDefault(x => x.FullName == n); if (e == null) continue;
                        var b = ReadEntry(e, Wallet.MaxPhotoBytes); if (b != null && Wallet.IsImage(b)) images[n] = b;
                    }
                    var se = z.Entries.FirstOrDefault(x => x.FullName == "en.lproj/pass.strings") ?? z.Entries.FirstOrDefault(x => x.FullName.EndsWith(".lproj/pass.strings"));
                    if (se != null) { var b = ReadEntry(se, MaxJsonBytes); if (b != null) strings = Strings(Decode(b)); }
                }
            }
            catch (PkPassException) { throw; }
            catch (Exception) { throw new PkPassException("That pass file is damaged (or isn't a .pkpass file)."); }
            if (pass == null) throw new PkPassException("That pass file is damaged.");
            return FromJson(pass, images, strings);
        }
        static byte[] ReadEntry(ZipArchiveEntry e, int max)
        {
            if (e.Length > max) return null;
            using (var s = e.Open()) using (var ms = new MemoryStream())
            {
                var buf = new byte[8192]; int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > max) return null; }
                return ms.ToArray();
            }
        }
        static string Decode(byte[] b)
        {
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
            if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
            var s = Encoding.UTF8.GetString(b); return s.Length > 0 && s[0] == '﻿' ? s.Substring(1) : s;
        }
        // "key" = "value"; lines of a .strings file (no escapes beyond \" and \n)
        public static Dictionary<string, string> Strings(string text)
        {
            var o = new Dictionary<string, string>();
            foreach (var raw in text.Split('\n'))
            {
                var l = raw.Trim(); if (!l.StartsWith("\"")) continue;
                int i = 1; var k = Quoted(l, ref i); if (k == null) continue;
                while (i < l.Length && (l[i] == ' ' || l[i] == '=')) i++;
                if (i >= l.Length || l[i] != '"') continue; i++; var v = Quoted(l, ref i); if (v != null) o[k] = v;
            }
            return o;
        }
        static string Quoted(string l, ref int i)
        {
            var sb = new StringBuilder();
            for (; i < l.Length; i++)
            {
                if (l[i] == '\\' && i + 1 < l.Length) { i++; sb.Append(l[i] == 'n' ? '\n' : l[i]); continue; }
                if (l[i] == '"') { i++; return sb.ToString(); }
                sb.Append(l[i]);
            }
            return null;
        }
        static string S(Dictionary<string, object> m, string k) { object o; return m != null && m.TryGetValue(k, out o) && o != null ? Convert.ToString(o, CultureInfo.InvariantCulture) : ""; }
        public static string Color(string rgb)
        {
            var s = (rgb ?? "").Trim(); if (Wallet.IsHex(s)) return s.ToUpperInvariant();
            if (!s.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) || !s.EndsWith(")")) return "";
            var p = s.Substring(4, s.Length - 5).Split(','); if (p.Length != 3) return "";
            var v = new int[3]; for (int i = 0; i < 3; i++) if (!int.TryParse(p[i].Trim(), out v[i]) || v[i] < 0 || v[i] > 255) return "";
            return "#" + v[0].ToString("X2") + v[1].ToString("X2") + v[2].ToString("X2");
        }
        public static string Format(string pk) { return pk == "PKBarcodeFormatQR" ? "qr" : pk == "PKBarcodeFormatPDF417" ? "pdf417" : pk == "PKBarcodeFormatAztec" ? "aztec" : pk == "PKBarcodeFormatCode128" ? "code128" : ""; }
        // "2026-12-24T18:30-05:00" -> "2026-12-24 18:30" (local time); a date alone stays a date
        public static string Time(string iso)
        {
            iso = (iso ?? "").Trim(); if (iso.Length == 0) return "";
            DateTimeOffset o;
            if (iso.Length > 10 && DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out o)) return o.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            DateTime d; return DateTime.TryParseExact(iso.Substring(0, Math.Min(10, iso.Length)), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.ToString("yyyy-MM-dd") : "";
        }
        class F { public string Key = "", Label = "", Value = ""; }

        public static Result FromJson(Dictionary<string, object> pass, Dictionary<string, byte[]> images, Dictionary<string, string> strings)
        {
            Func<string, string> tr = s => { string t; return strings != null && s != null && strings.TryGetValue(s, out t) ? t : s ?? ""; };
            string style = new[] { "boardingPass", "eventTicket", "storeCard", "coupon", "generic" }.FirstOrDefault(pass.ContainsKey);
            if (style == null) throw new PkPassException("That pass has no kind Hallow Keys knows (boarding pass, event ticket, store card, coupon or generic).");
            var body = pass[style] as Dictionary<string, object> ?? new Dictionary<string, object>();
            var fields = new List<F>(); var back = new List<F>();
            foreach (var grp in new[] { "headerFields", "primaryFields", "secondaryFields", "auxiliaryFields", "backFields" })
            {
                var l = body.ContainsKey(grp) ? body[grp] as ArrayList : null; if (l == null) continue;
                foreach (var x in l.OfType<Dictionary<string, object>>())
                {
                    var f = new F { Key = S(x, "key"), Label = Clean(tr(S(x, "label")), 100), Value = Clean(tr(S(x, "value")), grp == "backFields" ? 2000 : 200) };
                    if (f.Value.Length == 0) continue;
                    (grp == "backFields" ? back : fields).Add(f);
                }
            }
            Func<string[], string> find = words => { var f = fields.FirstOrDefault(x => words.Any(w => x.Key.ToLowerInvariant().Contains(w) || x.Label.ToLowerInvariant().Contains(w))); return f == null ? "" : f.Value; };
            Func<string, string> prim = k => { var l = body.ContainsKey("primaryFields") ? (body["primaryFields"] as ArrayList ?? new ArrayList()).OfType<Dictionary<string, object>>().ToList() : new List<Dictionary<string, object>>(); return k == "0" ? (l.Count > 0 ? Clean(tr(S(l[0], "value")), 200) : "") : (l.Count > 1 ? Clean(tr(S(l[1], "value")), 200) : ""); };
            // the barcode: "barcodes" (iOS 9+) first, else "barcode"
            string msg = "", fmt = "", alt = "";
            var bl = pass.ContainsKey("barcodes") ? (pass["barcodes"] as ArrayList ?? new ArrayList()).OfType<Dictionary<string, object>>().ToList() : new List<Dictionary<string, object>>();
            if (pass.ContainsKey("barcode") && pass["barcode"] is Dictionary<string, object>) bl.Add((Dictionary<string, object>)pass["barcode"]);
            var bc = bl.FirstOrDefault(b => Format(S(b, "format")).Length > 0 && S(b, "message").Length > 0);
            if (bc != null) { msg = S(bc, "message"); fmt = Format(S(bc, "format")); alt = Clean(S(bc, "altText"), 100); if (Barcodes.Problem(fmt, msg) != null) { msg = ""; fmt = ""; } }
            var org = Clean(tr(S(pass, "organizationName")), 100); var desc = Clean(tr(S(pass, "description")), 200); var logoText = Clean(tr(S(pass, "logoText")), 100);
            bool gift = style == "storeCard" && fields.Any(f => f.Key.ToLowerInvariant().Contains("balance") || f.Label.ToLowerInvariant().Contains("balance"));
            var type = style == "storeCard" ? (gift ? Wallet.Gift : Wallet.Loyalty) : Wallet.Pass;
            var it = Wallet.New(type);
            Action<string, string> set = (k, v) => { if (!string.IsNullOrEmpty(v)) ItemTypes.Set(it, k, v); };
            set("barcode", msg); set("format", fmt); set("color", Color(S(pass, "backgroundColor")));
            var exp = Time(S(pass, "expirationDate")); if (exp.Length >= 10) set("expires", exp.Substring(0, 10));
            if (type == Wallet.Pass)
            {
                string kind = style == "eventTicket" ? "Event" : style == "coupon" ? "Coupon" : "Pass";
                if (style == "boardingPass") { var tt = S(body, "transitType"); kind = tt == "PKTransitTypeTrain" ? "Train" : tt == "PKTransitTypeBus" ? "Bus" : tt == "PKTransitTypeBoat" ? "Boat" : tt == "PKTransitTypeAir" ? "Flight" : "Travel"; }
                set("kind", kind); set("org", org.Length > 0 ? org : logoText);
                string from = prim("0"), to = prim("1");
                if (style == "boardingPass" && from.Length > 0 && to.Length > 0) { set("place", from); set("to", to); set("event", from + " → " + to); }
                else { set("event", from.Length > 0 ? from : desc); set("place", find(new[] { "venue", "location", "where", "place" })); }
                set("when", Time(S(pass, "relevantDate")));
                set("seat", find(new[] { "seat" })); set("gate", find(new[] { "gate" }));
                set("ref", find(new[] { "confirmation", "booking", "record", "pnr", "reference", "ticket" }));
                set("name", find(new[] { "passenger", "name", "attendee", "holder" }));
                it.Title = Clean(((org.Length > 0 ? org : logoText) + " " + ItemTypes.Val(it, "event")).Trim(), 300);
            }
            else
            {
                set("store", org.Length > 0 ? org : logoText);
                set("number", alt.Length > 0 ? alt : find(new[] { "number", "member", "card" }));
                if (type == Wallet.Loyalty) { set("name", find(new[] { "name", "member" }) == ItemTypes.Val(it, "number") ? "" : find(new[] { "name" })); set("points", find(new[] { "points", "tier", "level", "status", "balance" })); }
                else set("balance", find(new[] { "balance" }));
                it.Title = Clean(org.Length > 0 ? org + (desc.Length > 0 && !desc.Equals(org, StringComparison.OrdinalIgnoreCase) && desc.Length <= 40 ? " " + desc : "") : desc, 300);
            }
            if (it.Title.Length == 0) it.Title = ItemTypes.Name(type);
            var notes = back.Select(f => (f.Label.Length > 0 ? f.Label + ": " : "") + f.Value).ToList();
            if (notes.Count > 0) it.Notes = Clean(string.Join("\n\n", notes), 8000, true);
            Func<string, string, byte[]> img = (a, b) => images != null && images.ContainsKey(a) ? images[a] : images != null && images.ContainsKey(b) ? images[b] : null;
            var logo = img("logo@2x.png", "logo.png"); if (logo != null) it.Files.Add(new Attachment { Name = "pass-logo.png", Data = logo });
            var strip = img("strip@2x.png", "strip.png"); if (strip != null) it.Files.Add(new Attachment { Name = "pass-strip.png", Data = strip });
            return new Result { Item = it, Style = style };
        }
        static string Clean(string s, int max, bool multi = false)
        {
            s = new string((s ?? "").Where(c => c >= 32 || (multi && c == '\n')).ToArray()).Trim();
            return s.Length > max ? s.Substring(0, max) : s;
        }
    }
}
