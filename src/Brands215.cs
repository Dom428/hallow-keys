// Hallow Keys 2.15 - built-in logos for popular sites, with no network at all:
//  - a table of well-known services: name, Font Awesome Free brand icon (path data in Brands.g.cs, made by tools\gen-brands.ps1),
//    brand colour, a category (for "Organize for me"), their sites (registrable domains, a few exact hosts such as mail.google.com,
//    and "amazon.*" for every country site) and the names people give them ("PSN", "Xbox Live", "Gmail")
//  - Brands.For(item): a login's site -> its brand; a login with no website -> its title matched against the names (whole words;
//    names marked "=" only when they are the whole title, so "Line rental" is never LINE)
//  - Brands.Tile: the brand glyph on a tile in the brand colour (white glyph, or a dark one on a light colour), the letter tile's shape
// The icons are drawn from path data compiled into the program - nothing is fetched, nothing is sent anywhere. Logos are trademarks of
// their owners, shown only to recognise the site.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HallowKeys
{
    public class Brand
    {
        public string Name, Icon, Color, Category;
        public string[] Domains, Aliases;
        public string Site { get { return Domains.Length > 0 ? Domains[0] : null; } }   // the address "Add the website" suggests
        public string Url { get { return Site == null ? null : "https://" + Site; } }
        public override string ToString() { return Name; }
    }

    public static class Brands
    {
        public const string Gaming = "Gaming", Social = "Social", Email = "Email", Shopping = "Shopping", Money = "Money", Streaming = "Streaming & music",
            Work = "Work & productivity", Travel = "Travel", Home = "Utilities & telecom", Other = "Other";
        // v2.28: more kinds for Organize for me (Work & dev is now Developer & cloud + Work & productivity; Utilities & home is Utilities & telecom +
        // Rent & home - folders with the 2.15 names are still used for them)
        public const string Crypto = "Crypto", Dev = "Developer & cloud", Learning = "Learning", Security = "Security & identity", Cars = "Cars & transport",
            Food = "Food & delivery", Health = "Health", Gov = "Government & taxes", Rent = "Rent & home", Kids = "Kids & family";
        public static readonly string[] Categories = { Gaming, Social, Email, Shopping, Money, Crypto, Streaming, Dev, Work, Learning, Security, Travel, Cars, Food, Health, Gov, Home, Rent, Kids };

        // B(name, Font Awesome brand icon or null, colour, category or null, "sites", "names|names|=exact only")
        static Brand B(string name, string icon, string color, string cat, string domains, string aliases)
        {
            return new Brand { Name = name, Icon = icon, Color = color, Category = cat, Domains = domains.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), Aliases = aliases.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries) };
        }
        public static readonly List<Brand> All = new List<Brand> {
            // ---- gaming
            B("Steam", "steam", "#1B2838", Gaming, "steampowered.com steamcommunity.com steam.com", "steam|steam account|valve"),
            B("Xbox", "xbox", "#107C10", Gaming, "xbox.com", "xbox|xbox live|xbox network|xbox game pass|game pass"),
            B("PlayStation", "playstation", "#003791", Gaming, "playstation.com sonyentertainmentnetwork.com", "playstation|playstation network|=psn|psn account|ps plus|playstation plus|sony entertainment network"),
            B("Battle.net", "battle-net", "#148EFF", Gaming, "battle.net blizzard.com", "battle net|battlenet|blizzard"),
            B("Twitch", "twitch", "#9146FF", Gaming, "twitch.tv", "twitch"),
            B("itch.io", "itch-io", "#FA5C5C", Gaming, "itch.io", "itch io|itchio|=itch"),
            B("TeamSpeak", "teamspeak", "#2580C3", Gaming, "teamspeak.com", "teamspeak"),
            B("Epic Games", null, "#2A2A2A", Gaming, "epicgames.com", "epic games|=epic|epic games store|fortnite|unreal engine"),
            B("EA", null, "#FF4747", Gaming, "ea.com", "=ea|ea app|ea account|electronic arts|=origin|ea play"),
            B("Ubisoft", null, "#0070FF", Gaming, "ubisoft.com", "ubisoft|uplay|ubisoft connect"),
            B("GOG", null, "#86328A", Gaming, "gog.com", "=gog|gog galaxy|gog com"),
            B("Riot Games", null, "#D13639", Gaming, "riotgames.com leagueoflegends.com playvalorant.com", "riot games|=riot|riot account|league of legends|valorant"),
            B("Nintendo", null, "#E60012", Gaming, "nintendo.com", "nintendo|nintendo account|nintendo switch|switch online"),
            B("Rockstar Games", null, "#F2A900", Gaming, "rockstargames.com", "rockstar games|=rockstar|rockstar social club|social club"),
            B("Minecraft", null, "#3C8527", Gaming, "minecraft.net", "minecraft|mojang"),
            B("Roblox", null, "#E2231A", Gaming, "roblox.com", "roblox"),
            B("Bethesda", null, "#1A1A1A", Gaming, "bethesda.net", "bethesda"),
            B("Humble Bundle", null, "#CC2929", Gaming, "humblebundle.com", "humble bundle|=humble"),
            B("FACEIT", null, "#FF5500", Gaming, "faceit.com", "faceit"),
            B("Hi-Rez", null, "#C8102E", Gaming, "hirezstudios.com", "hi rez|hirez|rogue company|smite|paladins"),
            // ---- social and chat
            B("Discord", "discord", "#5865F2", Social, "discord.com discordapp.com discord.gg", "discord"),
            B("Facebook", "facebook", "#0866FF", Social, "facebook.com fb.com", "facebook|=fb"),
            B("Messenger", "facebook-messenger", "#0084FF", Social, "messenger.com", "facebook messenger|=messenger"),
            B("Instagram", "instagram", "#E4405F", Social, "instagram.com", "instagram|=insta"),
            B("WhatsApp", "whatsapp", "#25D366", Social, "whatsapp.com whatsapp.net", "whatsapp|whats app"),
            B("TikTok", "tiktok", "#111111", Social, "tiktok.com", "tiktok|tik tok"),
            B("X (Twitter)", "x-twitter", "#111111", Social, "x.com twitter.com", "twitter|=x|x twitter|x com"),
            B("LinkedIn", "linkedin", "#0A66C2", Social, "linkedin.com", "linkedin|linked in"),
            B("Snapchat", "snapchat", "#FFFC00", Social, "snapchat.com", "snapchat|=snap"),
            B("Pinterest", "pinterest", "#BD081C", Social, "pinterest.com", "pinterest"),
            B("Reddit", "reddit", "#FF4500", Social, "reddit.com", "reddit"),
            B("Tumblr", "tumblr", "#36465D", Social, "tumblr.com", "tumblr"),
            B("Telegram", "telegram", "#26A5E4", Social, "telegram.org t.me", "telegram"),
            B("Signal", "signal-messenger", "#3A76F0", Social, "signal.org", "signal messenger|=signal"),
            B("Mastodon", "mastodon", "#6364FF", Social, "joinmastodon.org mastodon.social", "mastodon"),
            B("Threads", "threads", "#111111", Social, "threads.net threads.com", "=threads|threads app"),
            B("Bluesky", "bluesky", "#0085FF", Social, "bsky.app bsky.social", "bluesky|bsky"),
            B("Meta", "meta", "#0081FB", Social, "meta.com", "meta account|=meta|oculus|meta quest"),
            B("VK", "vk", "#0077FF", Social, "vk.com", "=vk|vkontakte"),
            B("Weibo", "weibo", "#E6162D", Social, "weibo.com", "weibo"),
            B("WeChat", "weixin", "#07C160", Social, "wechat.com", "wechat|weixin"),
            B("LINE", "line", "#06C755", Social, "line.me", "=line|line messenger"),
            B("Viber", "viber", "#7360F2", Social, "viber.com", "viber"),
            B("QQ", "qq", "#1EBAFC", Social, "qq.com", "=qq"),
            B("Quora", "quora", "#B92B27", Social, "quora.com", "quora"),
            B("Medium", "medium", "#111111", Social, "medium.com", "=medium|medium com"),
            B("Skype", "skype", "#00AFF0", Social, "skype.com", "skype"),
            B("DeviantArt", "deviantart", "#05CC47", Social, "deviantart.com", "deviantart|deviant art"),
            B("Flickr", "flickr", "#0063DC", Social, "flickr.com", "flickr"),
            B("Letterboxd", "letterboxd", "#202830", Social, "letterboxd.com", "letterboxd"),
            B("Goodreads", "goodreads", "#553B08", Social, "goodreads.com", "goodreads"),
            B("Yelp", "yelp", "#D32323", Social, "yelp.com", "yelp"),
            // ---- email and accounts
            B("Gmail", "google", "#EA4335", Email, "gmail.com googlemail.com mail.google.com", "gmail|google mail"),
            B("Google", "google", "#4285F4", Email, "google.com google.* accounts.google.com", "google|google account"),
            B("Outlook", "microsoft", "#0078D4", Email, "outlook.com hotmail.com outlook.live.com", "outlook|hotmail|windows live|outlook com"),
            B("Microsoft", "microsoft", "#0078D4", Email, "microsoft.com live.com microsoftonline.com office.com account.microsoft.com", "microsoft|microsoft account|microsoft 365|office 365|microsoft teams|=msn"),
            B("Yahoo", "yahoo", "#6001D2", Email, "yahoo.com yahoo.* ymail.com", "yahoo|yahoo mail"),
            B("iCloud", "apple", "#3693F3", Email, "icloud.com me.com", "icloud|icloud mail"),
            B("Proton", null, "#6D4AFF", Email, "proton.me protonmail.com", "proton|protonmail|proton mail|proton account"),
            B("AOL", null, "#3A3A3A", Email, "aol.com", "=aol|aol mail"),
            B("GMX", null, "#1C449B", Email, "gmx.com gmx.net", "=gmx|gmx mail"),
            B("Zoho Mail", null, "#E42527", Email, "zoho.com", "zoho|zoho mail"),
            // ---- shopping and deliveries
            B("Amazon", "amazon", "#FF9900", Shopping, "amazon.com amazon.*", "amazon|amazon prime|amazon account"),
            B("eBay", "ebay", "#E53238", Shopping, "ebay.com ebay.*", "ebay"),
            B("Etsy", "etsy", "#F16521", Shopping, "etsy.com", "etsy"),
            B("Shopify", "shopify", "#5E8E3E", Shopping, "shopify.com", "shopify"),
            B("Kickstarter", "kickstarter", "#05CE78", Shopping, "kickstarter.com", "kickstarter"),
            B("Patreon", "patreon", "#FF424D", Shopping, "patreon.com", "patreon"),
            B("FedEx", "fedex", "#4D148C", Shopping, "fedex.com", "fedex|fed ex"),
            B("UPS", "ups", "#351C15", Shopping, "ups.com", "=ups|ups account|ups my choice"),
            B("USPS", "usps", "#333366", Shopping, "usps.com", "usps|informed delivery"),
            B("DHL", "dhl", "#FFCC00", Shopping, "dhl.com", "=dhl|dhl express"),
            B("AliExpress", null, "#E62E04", Shopping, "aliexpress.com", "aliexpress|ali express"),
            B("Walmart", null, "#0071CE", Shopping, "walmart.com", "walmart"),
            B("Target", null, "#CC0000", Shopping, "target.com", "=target|target com|target circle"),
            B("Best Buy", null, "#0046BE", Shopping, "bestbuy.com", "best buy|bestbuy"),
            B("IKEA", null, "#0058A3", Shopping, "ikea.com", "ikea"),
            B("Temu", null, "#FB7701", Shopping, "temu.com", "temu"),
            B("Argos", null, "#D42114", Shopping, "argos.co.uk", "argos"),
            B("Tesco", null, "#00539F", Shopping, "tesco.com", "tesco|tesco clubcard|clubcard"),
            // ---- money
            B("PayPal", "paypal", "#003087", Money, "paypal.com paypal.me paypal.*", "paypal|pay pal"),
            B("Stripe", "stripe", "#635BFF", Money, "stripe.com", "stripe|stripe dashboard"),
            B("Visa", "cc-visa", "#1A1F71", Money, "visa.com", "=visa|visa card"),
            B("Mastercard", "cc-mastercard", "#EB001B", Money, "mastercard.com", "mastercard|master card"),
            B("American Express", "cc-amex", "#2E77BC", Money, "americanexpress.com", "american express|amex"),
            B("Discover", "cc-discover", "#FF6000", Money, "discover.com", "=discover|discover card"),
            B("Bitcoin", "bitcoin", "#F7931A", Money, "bitcoin.org", "bitcoin|=btc"),
            B("Ethereum", "ethereum", "#3C3C3D", Money, "ethereum.org", "ethereum|=eth"),
            B("Google Pay", "google-pay", "#4285F4", Money, "pay.google.com", "google pay|=gpay|google wallet"),
            B("Alipay", "alipay", "#1677FF", Money, "alipay.com", "alipay"),
            B("Revolut", null, "#191C1F", Money, "revolut.com", "revolut"),
            B("Monzo", null, "#FF4F40", Money, "monzo.com", "monzo"),
            B("Wise", null, "#9FE870", Money, "wise.com transferwise.com", "=wise|wise account|transferwise"),
            B("Coinbase", null, "#0052FF", Money, "coinbase.com", "coinbase"),
            B("Binance", null, "#F0B90B", Money, "binance.com", "binance"),
            B("Kraken", null, "#5741D9", Money, "kraken.com", "=kraken|kraken exchange"),
            B("Venmo", null, "#008CFF", Money, "venmo.com", "venmo"),
            B("Cash App", null, "#00D632", Money, "cash.app", "cash app|cashapp"),
            B("Klarna", null, "#FFA8CD", Money, "klarna.com", "klarna"),
            B("Chase", null, "#117ACA", Money, "chase.com", "=chase|chase bank"),
            B("Bank of America", null, "#E31837", Money, "bankofamerica.com", "bank of america|bofa"),
            B("Wells Fargo", null, "#D71E28", Money, "wellsfargo.com", "wells fargo"),
            B("Capital One", null, "#004977", Money, "capitalone.com", "capital one"),
            B("Barclays", null, "#00AEEF", Money, "barclays.co.uk barclays.com", "barclays|barclaycard"),
            B("HSBC", null, "#DB0011", Money, "hsbc.com hsbc.co.uk", "hsbc"),
            B("Robinhood", null, "#00C805", Money, "robinhood.com", "robinhood"),
            B("Fidelity", null, "#368727", Money, "fidelity.com", "=fidelity|fidelity investments"),
            B("Vanguard", null, "#96151D", Money, "vanguard.com", "vanguard"),
            // ---- streaming, music, video
            B("YouTube", "youtube", "#FF0000", Streaming, "youtube.com youtu.be", "youtube|youtube premium|youtube music|you tube"),
            B("Spotify", "spotify", "#1DB954", Streaming, "spotify.com", "spotify"),
            B("Deezer", "deezer", "#A238FF", Streaming, "deezer.com", "deezer"),
            B("SoundCloud", "soundcloud", "#FF5500", Streaming, "soundcloud.com", "soundcloud|sound cloud"),
            B("Vimeo", "vimeo", "#1AB7EA", Streaming, "vimeo.com", "vimeo"),
            B("Last.fm", "lastfm", "#D51007", Streaming, "last.fm", "last fm|lastfm"),
            B("Bandcamp", "bandcamp", "#408294", Streaming, "bandcamp.com", "bandcamp"),
            B("Mixcloud", "mixcloud", "#5000FF", Streaming, "mixcloud.com", "mixcloud"),
            B("IMDb", "imdb", "#F5C518", Streaming, "imdb.com", "imdb"),
            B("Audible", "audible", "#F8991C", Streaming, "audible.com audible.*", "audible"),
            B("Bilibili", "bilibili", "#00A1D6", Streaming, "bilibili.com", "bilibili"),
            B("Netflix", null, "#E50914", Streaming, "netflix.com", "netflix"),
            B("Disney+", null, "#113CCF", Streaming, "disneyplus.com", "disney+|disney plus|disneyplus"),
            B("Hulu", null, "#1CE783", Streaming, "hulu.com", "hulu"),
            B("Prime Video", null, "#00A8E1", Streaming, "primevideo.com", "prime video|amazon prime video"),
            B("Max", null, "#002BE7", Streaming, "max.com hbomax.com", "hbo max|=hbo|=max"),
            B("Crunchyroll", null, "#F47521", Streaming, "crunchyroll.com", "crunchyroll"),
            B("Paramount+", null, "#0064FF", Streaming, "paramountplus.com", "paramount+|paramount plus"),
            B("Peacock", null, "#111111", Streaming, "peacocktv.com", "peacock|peacock tv"),
            B("TIDAL", null, "#111111", Streaming, "tidal.com", "=tidal|tidal music"),
            B("Plex", null, "#E5A00D", Streaming, "plex.tv", "plex"),
            // ---- work and developer
            B("GitHub", "github", "#181717", Work, "github.com", "github|git hub"),
            B("GitLab", "gitlab", "#FC6D26", Work, "gitlab.com", "gitlab"),
            B("Bitbucket", "bitbucket", "#0052CC", Work, "bitbucket.org", "bitbucket"),
            B("Docker", "docker", "#2496ED", Work, "docker.com", "docker|docker hub"),
            B("npm", "npm", "#CB3837", Work, "npmjs.com", "=npm|npmjs"),
            B("Slack", "slack", "#4A154B", Work, "slack.com", "slack"),
            B("Trello", "trello", "#0052CC", Work, "trello.com", "trello"),
            B("Jira", "jira", "#0052CC", Work, "atlassian.net", "jira|confluence"),
            B("Atlassian", "atlassian", "#0052CC", Work, "atlassian.com", "atlassian|atlassian account"),
            B("Figma", "figma", "#F24E1E", Work, "figma.com", "figma"),
            B("Cloudflare", "cloudflare", "#F38020", Work, "cloudflare.com", "cloudflare"),
            B("DigitalOcean", "digital-ocean", "#0080FF", Work, "digitalocean.com", "digitalocean|digital ocean"),
            B("AWS", "aws", "#232F3E", Work, "aws.amazon.com aws.com", "=aws|amazon web services|aws console"),
            B("Salesforce", "salesforce", "#00A1E0", Work, "salesforce.com", "salesforce"),
            B("HubSpot", "hubspot", "#FF7A59", Work, "hubspot.com", "hubspot"),
            B("Mailchimp", "mailchimp", "#FFE01B", Work, "mailchimp.com", "mailchimp"),
            B("WordPress", "wordpress", "#21759B", Work, "wordpress.com wordpress.org", "wordpress"),
            B("Squarespace", "squarespace", "#111111", Work, "squarespace.com", "squarespace"),
            B("Wix", "wix", "#0C6EFC", Work, "wix.com", "=wix|wix com"),
            B("Blogger", "blogger", "#FF5722", Work, "blogger.com", "blogger"),
            B("Stack Overflow", "stack-overflow", "#F58025", Work, "stackoverflow.com stackexchange.com", "stack overflow|stackoverflow|stack exchange"),
            B("DEV", "dev", "#0A0A0A", Work, "dev.to", "dev to|dev community"),
            B("CodePen", "codepen", "#111111", Work, "codepen.io", "codepen"),
            B("PyPI", "python", "#3776AB", Work, "pypi.org python.org", "pypi"),
            B("Kaggle", "kaggle", "#20BEFF", Work, "kaggle.com", "kaggle"),
            B("HackerRank", "hackerrank", "#00EA64", Work, "hackerrank.com", "hackerrank"),
            B("Keybase", "keybase", "#33A0FF", Work, "keybase.io", "keybase"),
            B("Dropbox", "dropbox", "#0061FF", Work, "dropbox.com", "dropbox"),
            B("Google Drive", "google-drive", "#1FA463", Work, "drive.google.com", "google drive"),
            B("Evernote", "evernote", "#00A82D", Work, "evernote.com", "evernote"),
            B("Ubuntu", "ubuntu", "#E95420", Work, "ubuntu.com launchpad.net", "ubuntu|ubuntu one|launchpad"),
            B("Red Hat", "redhat", "#EE0000", Work, "redhat.com", "red hat|redhat"),
            B("Fedora", "fedora", "#51A2DA", Work, "fedoraproject.org", "fedora account"),
            B("Unity", "unity", "#222C37", Work, "unity.com unity3d.com", "unity id|unity hub|=unity"),
            B("Dribbble", "dribbble", "#EA4C89", Work, "dribbble.com", "dribbble"),
            B("Behance", "behance", "#1769FF", Work, "behance.net", "behance"),
            B("Zoom", null, "#0B5CFF", Work, "zoom.us zoom.com", "=zoom|zoom meetings|zoom us"),
            B("Notion", null, "#111111", Work, "notion.so notion.com", "notion"),
            B("ChatGPT", null, "#10A37F", Work, "chatgpt.com openai.com", "chatgpt|chat gpt|openai"),
            B("Adobe", null, "#DA1F26", Work, "adobe.com", "adobe|adobe account|creative cloud"),
            B("Canva", null, "#00C4CC", Work, "canva.com", "canva"),
            // ---- travel
            B("Airbnb", "airbnb", "#FF5A5F", Travel, "airbnb.com airbnb.*", "airbnb"),
            B("Uber", "uber", "#111111", Travel, "uber.com", "=uber|uber eats|uber account"),
            B("Lyft", "lyft", "#FF00BF", Travel, "lyft.com", "lyft"),
            B("Booking.com", null, "#003580", Travel, "booking.com", "booking com|=booking"),
            B("Expedia", null, "#1E243A", Travel, "expedia.com expedia.*", "expedia"),
            B("Tripadvisor", null, "#34E0A1", Travel, "tripadvisor.com", "tripadvisor|trip advisor"),
            B("Hotels.com", null, "#D32F2F", Travel, "hotels.com", "hotels com"),
            B("Ryanair", null, "#073590", Travel, "ryanair.com", "ryanair"),
            B("easyJet", null, "#FF6600", Travel, "easyjet.com", "easyjet|easy jet"),
            B("British Airways", null, "#075AAA", Travel, "britishairways.com ba.com", "british airways|executive club"),
            B("Delta", null, "#003366", Travel, "delta.com", "delta air lines|delta airlines|skymiles"),
            B("United", null, "#002244", Travel, "united.com", "united airlines|mileageplus"),
            B("American Airlines", null, "#0078D2", Travel, "aa.com", "american airlines|aadvantage"),
            B("Trainline", null, "#01C3A7", Travel, "thetrainline.com", "trainline"),
            B("Skyscanner", null, "#0770E3", Travel, "skyscanner.net skyscanner.com", "skyscanner"),
            // ---- utilities and home
            B("Xfinity", null, "#6138F5", Home, "xfinity.com comcast.com comcast.net", "xfinity|comcast"),
            B("Verizon", null, "#CD040B", Home, "verizon.com", "verizon"),
            B("AT&T", null, "#00A8E0", Home, "att.com", "at t|=att"),
            B("T-Mobile", null, "#E20074", Home, "t-mobile.com", "t mobile|tmobile"),
            B("Vodafone", null, "#E60000", Home, "vodafone.com vodafone.co.uk", "vodafone"),
            B("BT", null, "#5514B4", Home, "bt.com", "=bt|bt broadband|bt account"),
            B("Sky", null, "#0072C9", Home, "sky.com", "=sky|sky broadband|my sky"),
            B("Virgin Media", null, "#ED1A3B", Home, "virginmedia.com", "virgin media"),
            B("Octopus Energy", null, "#E0007A", Home, "octopus.energy", "octopus energy"),
            B("British Gas", null, "#0099DD", Home, "britishgas.co.uk", "british gas"),
            B("Spectrum", null, "#0099D8", Home, "spectrum.net spectrum.com", "=spectrum|spectrum internet"),
            // ---- everything else people sign in to (no category: never put in a folder by Organize for me)
            B("Apple", "apple", "#1D1D1F", null, "apple.com appleid.apple.com", "apple|apple id|apple account|itunes|app store"),
            B("Windows", "windows", "#0078D4", null, "windows.com", "windows account"),
            B("Android", "android", "#3DDC84", null, "android.com", "android"),
            B("Chrome", "chrome", "#4285F4", null, "chrome.google.com", "google chrome|=chrome"),
            B("Edge", "edge", "#0078D7", null, "microsoftedge.com", "microsoft edge|=edge"),
            B("Firefox", "firefox-browser", "#FF7139", null, "firefox.com mozilla.org", "firefox|mozilla|firefox account"),
            B("Opera", "opera", "#FF1B2D", null, "opera.com", "=opera|opera gx|opera account"),
            B("Brave", "brave", "#FB542B", null, "brave.com", "=brave|brave browser|brave rewards"),
            B("Google Play", "google-play", "#01875F", null, "play.google.com", "google play|play store"),
            B("Wikipedia", "wikipedia-w", "#111111", null, "wikipedia.org wikimedia.org", "wikipedia"),
        };

        // ---- lookups: exact sites ("mail.google.com", "steampowered.com") and "label.*" for every country site
        static Dictionary<string, Brand> bySite, byLabel;
        static List<Tuple<string[], bool, Brand>> names;   // (alias words, whole title only, brand)
        static void Build()
        {
            if (bySite != null) return;
            var s = new Dictionary<string, Brand>(StringComparer.OrdinalIgnoreCase); var l = new Dictionary<string, Brand>(StringComparer.OrdinalIgnoreCase);
            var n = new List<Tuple<string[], bool, Brand>>();
            foreach (var b in All)
            {
                foreach (var d in b.Domains) { if (d.EndsWith(".*")) { if (!l.ContainsKey(d.Substring(0, d.Length - 2))) l[d.Substring(0, d.Length - 2)] = b; } else if (!s.ContainsKey(d)) s[d] = b; }
                foreach (var a in b.Aliases) { bool exact = a.StartsWith("="); var w = Words(exact ? a.Substring(1) : a); if (w.Length > 0) n.Add(Tuple.Create(w, exact, b)); }
            }
            byLabel = l; names = n; bySite = s;
        }
        public static int WithLogos { get { return All.Count(b => b.Icon != null); } }

        // a host -> its brand: the host itself, then its parents down to the registrable domain, then "label.*"
        public static Brand ForHost(string host)
        {
            host = Domain.Ascii(host); if (string.IsNullOrEmpty(host)) return null;
            Build();
            if (host.StartsWith("www.")) host = host.Substring(4);
            var reg = Domain.Registrable(host) ?? host;
            Brand b;
            for (var h = host; h != null; h = h.Length > reg.Length && h.Contains(".") ? h.Substring(h.IndexOf('.') + 1) : null)
            {
                if (bySite.TryGetValue(h, out b)) return b;
                if (h.Length <= reg.Length) break;
            }
            var label = reg.Split('.')[0];
            return byLabel.TryGetValue(label, out b) && reg.Contains(".") ? b : null;
        }
        // a title -> the brand it names (the longest name that matches wins); a title that is a site ("steampowered.com") goes by the site
        public static Brand ForName(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;
            Build();
            var t = title.Trim();
            if (t.Contains(".") && !t.Contains(" ")) { var h = Domain.HostOf(t); if (h != null && h.Contains(".")) { var hb = ForHost(h); if (hb != null) return hb; } }
            var tw = Words(t); if (tw.Length == 0) return null;
            var whole = string.Join(" ", tw); var squash = string.Concat(tw);
            Brand best = null; int score = 0;
            foreach (var a in names)
            {
                var aw = a.Item1; var aj = string.Join(" ", aw);
                bool hit = a.Item2 ? whole == aj || squash == string.Concat(aw) : Contains(tw, aw) || (aw.Length > 1 && squash == string.Concat(aw)) || (aw.Length == 1 && squash == aw[0]);
                if (!hit) continue;
                var sc = aw.Length * 100 + aj.Length;
                if (sc > score) { score = sc; best = a.Item3; }
            }
            return best;
        }
        // a login: by its site (a site Hallow Keys doesn't know has no logo, whatever its title says); a login with no site: by its title
        public static Brand For(Item it)
        {
            if (it == null || it.Type != "login") return null;
            var h = it.Host;
            return h != null ? ForHost(h) : ForName(it.Title);
        }
        // a login with no website whose title names a brand: the website to suggest
        public static Brand SuggestSite(Item it)
        {
            if (it == null || it.Type != "login" || it.Urls.Any(u => Domain.HostOf(u) != null)) return null;
            var b = ForName(it.Title); return b != null && b.Site != null ? b : null;
        }
        public static string[] Words(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var ch in (s ?? "").ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormKD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
                sb.Append(char.IsLetterOrDigit(ch) || ch == '+' ? ch : ' ');
            }
            return sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }
        static bool Contains(string[] hay, string[] needle)
        {
            for (int i = 0; i + needle.Length <= hay.Length; i++)
            {
                int k = 0; while (k < needle.Length && hay[i + k] == needle[k]) k++;
                if (k == needle.Length) return true;
            }
            return false;
        }

        // ---- drawing: compiled path data only (Brands.g.cs) - no files, no network
        static readonly Dictionary<string, Geometry> glyphs = new Dictionary<string, Geometry>();
        public static Geometry Glyph(string icon)
        {
            if (icon == null) return null;
            Geometry g;
            if (!glyphs.TryGetValue(icon, out g))
            {
                string d; if (!Icons.BrandData.TryGetValue(icon, out d)) return null;
                g = Geometry.Parse(d); g.Freeze(); glyphs[icon] = g;
            }
            return g;
        }
        // white on dark colours, near-black on light ones (Snapchat yellow, IMDb, DHL)
        public static bool LightColor(string hex)
        {
            try
            {
                var c = (Color)ColorConverter.ConvertFromString(hex);
                Func<byte, double> lin = v => { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); };
                return 0.2126 * lin(c.R) + 0.7152 * lin(c.G) + 0.0722 * lin(c.B) > 0.45;
            }
            catch { return false; }
        }
        static Brush Br(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
        // the tile: the brand's glyph (or its first letter when Font Awesome has no logo for it) on the brand colour, the letter tile's shape
        public static FrameworkElement Tile(Brand b, double size)
        {
            var fg = LightColor(b.Color) ? Br("#1A1A1A") : Brushes.White;
            var g = Glyph(b.Icon);
            FrameworkElement child;
            if (g != null) child = new Path { Data = g, Fill = fg, Stretch = Stretch.Uniform, Width = size * 0.58, Height = size * 0.58, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = true };
            else
            {
                var ch = b.Name.FirstOrDefault(char.IsLetterOrDigit);
                child = new TextBlock { Text = ch == '\0' ? "?" : char.ToUpperInvariant(ch).ToString(), Foreground = fg, FontWeight = FontWeights.Bold, FontSize = size * 0.46, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.24), Background = Br(b.Color), Child = child, VerticalAlignment = VerticalAlignment.Center, ToolTip = b.Name, Tag = "brand:" + (b.Icon ?? "letter") };
        }
    }
}
