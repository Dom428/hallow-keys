// Hallow Keys 2.23 - websites for logins that have none (many come from a NordPass import with only a name). All offline: nothing is
// looked up on the internet, nothing is sent anywhere.
//  - SiteSuggest.Guesses(item): every website Hallow Keys can think of for a login, best first, each with how sure it is and why:
//      the title is a site ("netflix.com") or holds one ("My account - amazon.co.uk")                       sure      "From the title"
//      a known name: the 125 services with logos (Brands215.cs), then ~1,500 popular sites (SiteList, made
//      by tools\gen-sites.ps1 from tools\sites.txt) - whole words, "=" names only as the whole title       sure / likely "Known name: Netflix"
//      a web address in a website field or in your notes (NordPass imports often put it there)            sure      "From your notes"
//      a bare site name in the notes ("forum.example.org")                                                 likely    "From your notes"
//      another login with the same name (and username) that has a website, or the same username and a
//      shared password (current or in the history)                                                        not sure
//      the username's email domain when it's a company's, not free mail (gmail, outlook, proton...)      not sure  "From your email address"
//    Sites are compared by registrable domain with the PC's own rules (Domain.cs: punycode, co.uk / github.io...); the same site from
//    several clues counts once, a little surer. A bare public suffix ("co.uk") or a file name ("setup.exe") is never a site.
//  - "Not a website" (Wi-Fi, a game launcher's account...) is remembered per login in settings (HintsOff "site:<id>", the same list the
//    2.15 "Add the website?" hint uses) and never asked again.
//  - Learn as you go (the pipe): "match" / "save-check" with learn:true add "nosite" - a login without a website that this https page
//    looks like (by the clues above, or because you just signed in with its password) - and "add-website" puts the page's site into it
//    after your click, through the normal vault save. See NativeServer.Learn223 below and README (Hallow Browser channel).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace HallowKeys
{
    public class SiteGuess
    {
        public string Url, Host, Site, Why, Kind;   // Kind: title, name, field, notes, notes-bare, related, email
        public int Score;                           // 0-99
        public string Level { get { return SiteSuggest.LevelOf(Score); } }
        public override string ToString() { return Site + " " + Score + " " + Why; }
    }

    // the built-in list of popular sites (Sites.g.cs)
    public static partial class SiteList
    {
        class Name { public string[] Words; public string Joined, Squash, Site, Shown; public bool Exact; }
        static Dictionary<string, List<Name>> byFirst, bySquash;   // looked up by a title's words, and by the whole title squashed ("bestbuy")
        static int count;
        static readonly object gate = new object();
        static void Build()
        {
            lock (gate)
            {
                if (byFirst != null) return;
                var f = new Dictionary<string, List<Name>>(StringComparer.Ordinal); var q = new Dictionary<string, List<Name>>(StringComparer.Ordinal); int n = 0;
                Action<Dictionary<string, List<Name>>, string, Name> put = (d, k, v) => { List<Name> l; if (!d.TryGetValue(k, out l)) d[k] = l = new List<Name>(); l.Add(v); };
                foreach (var line in Data.Split('\n'))
                {
                    var parts = line.Trim().Split('|'); if (parts.Length < 2) continue;
                    var site = parts[0]; var shown = parts[1].TrimStart('=');
                    for (int i = 1; i < parts.Length; i++)
                    {
                        var a = parts[i].Trim(); bool exact = a.StartsWith("="); var w = Brands.Words(exact ? a.Substring(1) : a);
                        if (w.Length == 0) continue;
                        var nm = new Name { Words = w, Joined = string.Join(" ", w), Squash = string.Concat(w), Site = site, Shown = shown, Exact = exact };
                        put(f, w[0], nm); put(q, nm.Squash, nm); n++;
                    }
                }
                count = n; bySquash = q; byFirst = f;
            }
        }
        public static int Names { get { Build(); return count; } }
        // a title -> the site it names (the longest name that matches wins); whole = the name is the whole title
        public static bool Find(string title, out string site, out string name, out bool whole)
        {
            site = name = null; whole = false;
            if (string.IsNullOrWhiteSpace(title)) return false;
            Build();
            var tw = Brands.Words(title); if (tw.Length == 0) return false;
            var all = string.Join(" ", tw); var squash = string.Concat(tw);
            var cands = new List<Name>(); List<Name> l;
            foreach (var x in tw.Distinct()) if (byFirst.TryGetValue(x, out l)) cands.AddRange(l);
            if (bySquash.TryGetValue(squash, out l)) cands.AddRange(l);
            int best = 0;
            foreach (var a in cands)
            {
                bool w = all == a.Joined || squash == a.Squash;
                bool hit = a.Exact ? w : w || Has(tw, a.Words);
                if (!hit) continue;
                var sc = a.Words.Length * 100 + a.Joined.Length + (w ? 1000 : 0);
                if (sc > best) { best = sc; site = a.Site; name = a.Shown; whole = w; }
            }
            return site != null;
        }
        static bool Has(string[] hay, string[] needle)
        {
            for (int i = 0; i + needle.Length <= hay.Length; i++) { int k = 0; while (k < needle.Length && hay[i + k] == needle[k]) k++; if (k == needle.Length) return true; }
            return false;
        }
    }

    public static class SiteSuggest
    {
        public const int Sure = 80, Likely = 55;
        public static string LevelOf(int score) { return score >= Sure ? "sure" : score >= Likely ? "likely" : "unsure"; }
        public static string LevelText(string level) { return level == "sure" ? "Sure" : level == "likely" ? "Likely" : "Not sure"; }

        // ---- what counts as a site name in text
        static readonly HashSet<string> Tlds = new HashSet<string>(("com net org edu gov mil int info biz name mobi pro aero coop museum jobs travel app dev page io ai co me tv cc gg xyz online site " +
            "store shop tech blog cloud live games game club fun art design email link news one plus top vip win wiki world zone space website digital network media social " +
            "solutions services systems software studio agency company group life today energy bank insurance money finance financial capital credit pay market markets trade " +
            "deals sale family health care clinic school academy education university law legal city london nyc paris berlin tokyo amsterdam eu asia africa run chat team work " +
            "works tools support center host hosting download film movie music radio video photo photos pics red blue green pink black gold mobile phone mail tickets events " +
            "community church charity foundation global international expert guru ninja rocks lol wtf moe fan fans fit fitness golf football soccer tennis bike surf ski " +
            "garden house homes kitchen recipes cafe coffee pizza wine beer bar restaurant hotel flights cars auto car parts tools build land estate realty property rent " +
            "watch fashion shoes clothing jewelry beauty hair makeup skin dental doctor vet pet dog cat horse farm earth eco bio solar engineering consulting management " +
            "example test partners ventures holdings industries enterprises inc llc ltd gmbh srl sarl limited bot gay best cool click help how new now run sex xxx porn adult").Split(' '), StringComparer.Ordinal);
        static readonly HashSet<string> NotTld = new HashSet<string>(StringComparer.Ordinal) { "js", "cs", "db", "gz", "ts", "vb", "rb", "py", "md", "sh" };   // file names ("app.js", "notes.md"), not sites
        static readonly HashSet<string> FileExt = new HashSet<string>(("exe msi dll bat cmd ps1 txt log ini cfg conf json xml yml yaml csv tsv pdf doc docx xls xlsx ppt pptx odt rtf " +
            "jpg jpeg png gif bmp webp svg ico mp3 wav flac mp4 mkv avi mov zip rar 7z tar gz iso img html htm php css js ts key pem crt").Split(' '), StringComparer.Ordinal);   // never a site, typed or not
        static readonly Regex SiteToken = new Regex(@"(?<![\w@./-])(?:https?://)?[\p{L}\p{N}](?:[\p{L}\p{N}-]{0,62})(?:\.[\p{L}\p{N}](?:[\p{L}\p{N}-]{0,62}))+(?::\d{1,5})?(?:/[^\s""'<>]*)?(?![\w@-])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex UrlToken = new Regex(@"(?:\bhttps?://|(?<![\w@./-])www\.)[^\s""'<>`]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // "My Site.co.uk", "https://Accounts.Example.com/login" -> "accounts.example.com" (punycode, lower case); null if it isn't a site name
        public static string HostOf(string token) { return HostOf(token, false); }
        // typed = an address you typed or wrote out as a link, or one from the built-in list: any top-level domain of letters is fine there
        public static string HostOf(string token, bool typed)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;
            var t = token.Trim().Trim('.', ',', ';', ':', '!', '?', '(', ')', '[', ']', '<', '>', '"', '\'', '*', '{', '}');
            if (t.Contains("@") || t.Contains(" ")) return null;
            int i = t.IndexOf("://");
            if (i >= 0) { var sch = t.Substring(0, i).ToLowerInvariant(); if (sch != "http" && sch != "https") return null; t = t.Substring(i + 3); }
            var end = t.IndexOfAny(new[] { '/', '?', '#' }); if (end >= 0) t = t.Substring(0, end);
            var colon = t.LastIndexOf(':'); if (colon >= 0) { int port; if (!int.TryParse(t.Substring(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out port) || port <= 0 || port > 65535) return null; t = t.Substring(0, colon); }
            t = t.TrimEnd('.'); if (!t.Contains(".")) return null;
            var host = Domain.Ascii(t); if (host == null) return null;
            System.Net.IPAddress ip; if (System.Net.IPAddress.TryParse(host, out ip)) return null;   // addresses only from a written-out http(s):// link
            var labels = host.Split('.');
            foreach (var l in labels) if (l.Length == 0 || l.Length > 63 || l.StartsWith("-") || l.EndsWith("-") || l.Any(c => !(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '-')) return null;
            var tld = labels[labels.Length - 1];
            bool okTld = tld.StartsWith("xn--") || Tlds.Contains(tld) || (typed && tld.Length >= 2 && tld.Length <= 24 && tld.All(c => c >= 'a' && c <= 'z')) || (tld.Length == 2 && tld.All(c => c >= 'a' && c <= 'z') && !NotTld.Contains(tld));
            if (!okTld || FileExt.Contains(tld)) return null;
            if (Domain.IsMultiSuffix(host)) return null;                    // "co.uk", "github.io" alone are nobody's site
            var reg = Domain.Registrable(host); if (reg == null || !reg.Contains(".") || Domain.IsMultiSuffix(reg)) return null;
            return host;
        }
        // a written-out web address (http(s)://..., www....) -> "scheme://host[:port]" (an IP address is fine here); null if it isn't one
        public static string OriginOf(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            var t = url.Trim().TrimEnd('.', ',', ';', ')', ']', '>', '!', '?', '"', '\'');
            if (!t.Contains("://")) { if (!t.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) return null; t = "https://" + t; }
            var u = Domain.Parse(t); if (u == null) return null;
            var host = Domain.Ascii(u.Host); if (host == null) return null;
            System.Net.IPAddress ip; bool isIp = System.Net.IPAddress.TryParse(host.Trim('[', ']'), out ip);
            if (!isIp && HostOf(host, true) == null) return null;
            return u.Scheme + "://" + host + (u.IsDefaultPort ? "" : ":" + u.Port);
        }
        public static IEnumerable<string> HostsIn(string text)
        {
            if (string.IsNullOrEmpty(text)) yield break;
            foreach (Match m in SiteToken.Matches(text)) { var h = HostOf(m.Value); if (h != null) yield return h; }
        }
        public static IEnumerable<string> OriginsIn(string text)
        {
            if (string.IsNullOrEmpty(text)) yield break;
            foreach (Match m in UrlToken.Matches(text)) { var o = OriginOf(m.Value); if (o != null) yield return o; }
        }

        // ---- email domains: a company's, not free mail
        static readonly HashSet<string> FreeExact = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "gmail.com", "googlemail.com", "msn.com", "ymail.com", "rocketmail.com", "icloud.com", "me.com", "mac.com", "proton.me", "protonmail.com", "protonmail.ch", "pm.me",
            "tutanota.com", "tutanota.de", "tuta.io", "tuta.com", "keemail.me", "fastmail.com", "fastmail.fm", "hey.com", "zoho.com", "zohomail.com", "mail.com", "email.com", "usa.com",
            "web.de", "t-online.de", "freenet.de", "posteo.de", "mailbox.org", "mail.ru", "inbox.ru", "list.ru", "bk.ru", "rambler.ru", "qq.com", "163.com", "126.com", "yeah.net", "sina.com",
            "naver.com", "daum.net", "hanmail.net", "rediffmail.com", "btinternet.com", "sky.com", "virginmedia.com", "talktalk.net", "ntlworld.com", "blueyonder.co.uk", "comcast.net",
            "verizon.net", "att.net", "sbcglobal.net", "bellsouth.net", "cox.net", "charter.net", "earthlink.net", "optonline.net", "orange.fr", "wanadoo.fr", "free.fr", "laposte.net",
            "sfr.fr", "libero.it", "virgilio.it", "tiscali.it", "alice.it", "seznam.cz", "wp.pl", "o2.pl", "interia.pl", "onet.pl", "bigpond.com", "optusnet.com.au", "shaw.ca", "rogers.com",
            "sympatico.ca", "uol.com.br", "bol.com.br", "terra.com.br", "duck.com", "skiff.com", "startmail.com", "mailfence.com", "runbox.com", "hushmail.com", "gmx.com", "gmx.net",
            "example.com", "example.org", "example.net" };
        static readonly HashSet<string> FreeLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "yahoo", "hotmail", "outlook", "live", "gmx", "yandex", "aol", "windowslive", "passport" };
        public static bool FreeMail(string domain)
        {
            var d = Domain.Ascii(domain); if (d == null) return true;
            var reg = Domain.Registrable(d) ?? d;
            if (FreeExact.Contains(d) || FreeExact.Contains(reg)) return true;
            if (FreeLabels.Contains(reg.Split('.')[0])) return true;
            return d == "localhost" || d.EndsWith(".local") || d.EndsWith(".invalid") || d.EndsWith(".localhost");
        }
        // "alex@mail.zq-company.co.uk" -> "zq-company.co.uk" when it's a company's domain; null for free mail or not an email address
        public static string CompanyDomain(string email)
        {
            if (string.IsNullOrWhiteSpace(email)) return null;
            var e = email.Trim(); int at = e.LastIndexOf('@'); if (at <= 0 || at == e.Length - 1 || e.IndexOf(' ') >= 0) return null;
            var host = HostOf(e.Substring(at + 1)); if (host == null || FreeMail(host)) return null;
            return Domain.Registrable(host);
        }

        // ---- what you typed in the Fix screen's box -> the address to save ("example.com" -> "https://example.com"); null if it isn't one
        public static string Normalize(string typed)
        {
            if (string.IsNullOrWhiteSpace(typed)) return null;
            var t = typed.Trim(); if (t.Contains(" ")) return null;
            if (!t.Contains("://")) t = "https://" + t;
            var u = Domain.Parse(t); if (u == null) return null;
            var host = Domain.Ascii(u.Host); if (host == null) return null;
            System.Net.IPAddress ip; bool isIp = System.Net.IPAddress.TryParse(host.Trim('[', ']'), out ip);
            if (!isIp && HostOf(host, true) == null) return null;
            var path = u.AbsolutePath == "/" && !t.TrimEnd().EndsWith("/") ? "" : u.PathAndQuery;
            return u.Scheme + "://" + host + (u.IsDefaultPort ? "" : ":" + u.Port) + (path == "/" ? "" : path);
        }

        // ---- other logins that have a website, by name and by username (built once for a whole list)
        public class Index
        {
            internal readonly Dictionary<string, List<Item>> ByTitle = new Dictionary<string, List<Item>>(StringComparer.Ordinal);
            internal readonly Dictionary<string, List<Item>> ByUser = new Dictionary<string, List<Item>>(StringComparer.Ordinal);
        }
        static string Key(string title) { return string.Join(" ", Brands.Words(title)); }
        public static Index MakeIndex(IEnumerable<Item> all)
        {
            var ix = new Index();
            foreach (var i in all ?? new Item[0])
            {
                if (i == null || i.Type != "login" || i.Deleted != null || i.Host == null) continue;
                var k = Key(i.Title); if (k.Length > 0) { List<Item> l; if (!ix.ByTitle.TryGetValue(k, out l)) ix.ByTitle[k] = l = new List<Item>(); l.Add(i); }
                var u = (i.Username ?? "").Trim().ToLowerInvariant(); if (u.Length > 0) { List<Item> l; if (!ix.ByUser.TryGetValue(u, out l)) ix.ByUser[u] = l = new List<Item>(); l.Add(i); }
            }
            return ix;
        }
        public static bool Missing(Item i) { return i != null && i.Deleted == null && Tidy.MissingWebsite(i); }

        // ---- every website for one login, best first (one per site)
        public static List<SiteGuess> Guesses(Item it, IEnumerable<Item> all) { return Guesses(it, MakeIndex(all)); }
        public static List<SiteGuess> Guesses(Item it, Index ix)
        {
            var raw = new List<SiteGuess>();
            if (it == null || it.Type != "login") return raw;
            Action<string, string, int, string, string> add = (host, url, score, why, kind) =>
            {
                if (host == null) return; var site = Domain.Registrable(host) ?? host;
                raw.Add(new SiteGuess { Host = host, Site = site, Url = url ?? "https://" + host, Score = score, Why = why, Kind = kind });
            };
            var title = (it.Title ?? "").Trim();
            // the title is a site, or holds one
            var whole = title.Contains(" ") ? null : HostOf(title);
            if (whole != null) add(whole, title.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "http://" + whole : null, 95, "From the title", "title");
            else foreach (var h in HostsIn(title).Distinct()) add(h, null, 90, "From the title", "title");
            // a known name
            var b = Brands.ForName(title);
            if (b != null && b.Site != null)
            {
                var tk = Key(title); bool exact = Key(b.Name) == tk || b.Aliases.Any(a => Key(a.TrimStart('=')) == tk);
                add(b.Site, b.Url, exact ? 88 : 75, "Known name: " + b.Name, "name");
            }
            else
            {
                string site, name; bool w;
                if (SiteList.Find(title, out site, out name, out w)) add(HostOf(site, true) ?? site, "https://" + site, w ? 85 : 70, "Known name: " + name, "name");
            }
            // web addresses in its fields and notes
            foreach (var f in it.Fields)
            {
                if (f == null || string.IsNullOrEmpty(f.Value)) continue;
                var lbl = (f.Label ?? "").Trim(); if (lbl.Length > 30) lbl = lbl.Substring(0, 30) + "...";
                var why = lbl.Length > 0 ? "From the field \"" + lbl + "\"" : "From a field";
                if (f.Kind == "url") { var o = OriginOf(f.Value) ?? OriginOf("https://" + f.Value.Trim()); if (o != null) add(Domain.HostOf(o), o, 88, why, "field"); }
                else if (f.Kind == "text" || f.Kind == "note") foreach (var o in OriginsIn(f.Value)) add(Domain.HostOf(o), o, 84, why, "field");
            }
            var fromUrls = new HashSet<string>();
            foreach (var o in OriginsIn(it.Notes).Distinct()) { var h = Domain.HostOf(o); fromUrls.Add(h); add(h, o, 82, "From your notes", "notes"); }
            foreach (var h in HostsIn(it.Notes).Distinct()) if (!fromUrls.Contains(h)) add(h, null, 62, "From your notes", "notes-bare");
            // other logins with a website: the same name (and username), or the same username and a password they share
            if (ix != null)
            {
                var user = (it.Username ?? "").Trim().ToLowerInvariant(); List<Item> l;
                if (ix.ByTitle.TryGetValue(Key(title), out l) && Key(title).Length > 0)
                    foreach (var o in l.Where(o => o.Id != it.Id))
                    {
                        bool sameUser = user.Length > 0 && (o.Username ?? "").Trim().ToLowerInvariant() == user;
                        add(o.Host, OriginOf(o.Urls.First(u => Domain.HostOf(u) != null)) ?? "https://" + o.Host, sameUser ? 50 : 40, sameUser ? "Another login with this name and username has it" : "Another login with this name has it", "related");
                    }
                if (user.Length > 0 && ix.ByUser.TryGetValue(user, out l))
                {
                    var mine = new HashSet<string>(new[] { it.Password }.Concat(it.OldPasswords).Where(p => !string.IsNullOrEmpty(p)), StringComparer.Ordinal);
                    foreach (var o in l.Where(o => o.Id != it.Id && Key(o.Title) != Key(title)))
                        if (mine.Count > 0 && new[] { o.Password }.Concat(o.OldPasswords).Any(p => !string.IsNullOrEmpty(p) && mine.Contains(p)))
                            add(o.Host, OriginOf(o.Urls.First(u => Domain.HostOf(u) != null)) ?? "https://" + o.Host, 45, "Same username and password as \"" + o.Title + "\"", "related");
                }
            }
            // the username's (or an email field's) company domain
            foreach (var e in new[] { it.Username, it.Email }.Concat(it.Fields.Where(f => f != null && f.Kind == "email").Select(f => f.Value)))
            {
                var d = CompanyDomain(e); if (d != null) add(d, null, 35, "From your email address (@" + d + ")", "email");
            }
            // one per site: the best clue; more kinds of clues for the same site make it a little surer
            return raw.GroupBy(g => g.Site, StringComparer.OrdinalIgnoreCase).Select(g =>
            {
                var best = g.OrderByDescending(x => x.Score).First(); int kinds = g.Select(x => x.Kind == "notes-bare" ? "notes" : x.Kind).Distinct().Count();
                return new SiteGuess { Host = best.Host, Site = best.Site, Url = best.Url, Why = best.Why, Kind = best.Kind, Score = Math.Min(99, best.Score + 5 * (kinds - 1)) };
            }).OrderByDescending(g => g.Score).ThenBy(g => g.Site, StringComparer.Ordinal).ToList();
        }
        public static SiteGuess Best(Item it, Index ix) { return Guesses(it, ix).FirstOrDefault(); }

        // a sure clue for another site than this page's: never offer to add this page's site to it (a look-alike page, or the wrong site)
        public static bool Contradicts(List<SiteGuess> gs, string pageSite) { return gs.Any(g => g.Score >= Likely && !string.Equals(g.Site, pageSite, StringComparison.OrdinalIgnoreCase)); }
    }

    // ---- learn as you go: the pipe side (the extension's popup and Hallow Browser)
    public partial class NativeServer
    {
        // "Not now" for a login on a site: not offered again there until Hallow Keys restarts
        static readonly HashSet<string> notNow223 = new HashSet<string>(StringComparer.Ordinal);
        public static void ForgetNotNow() { lock (notNow223) notNow223.Clear(); }
        static bool NotNow(string id, string site) { lock (notNow223) return notNow223.Contains(id + "|" + site); }
        bool LearnOn() { var p = Prefs(); return (p == null || p.LearnSites) && Autofill.Off(p, "login") == null; }
        bool HintOff(Item i) { var p = Prefs(); return p != null && p.HintsOff.Contains("site:" + i.Id); }
        static string PageSite(string url) { var p = Domain.Parse(url); if (p == null || p.Scheme != "https") return null; var h = Domain.Ascii(p.Host); return h == null ? null : Domain.Registrable(h); }
        static Dictionary<string, object> Hint(Item i, string site, string host, string why)
        {
            return new Dictionary<string, object> { { "id", i.Id }, { "title", i.Title }, { "username", i.Username }, { "site", site }, { "host", host ?? site }, { "why", why ?? "" } };
        }
        // "match" with learn:true - the login without a website that this https page looks like (titles and usernames only, one at most)
        Dictionary<string, object> NoSiteForPage(List<Item> shown, string url)
        {
            var site = PageSite(url); if (site == null || !LearnOn()) return null;
            var ix = SiteSuggest.MakeIndex(shown); Item best = null; SiteGuess bg = null;
            foreach (var i in shown.Where(SiteSuggest.Missing))
            {
                if (HintOff(i) || NotNow(i.Id, site)) continue;
                var gs = SiteSuggest.Guesses(i, ix); var top = gs.FirstOrDefault();
                if (top == null || top.Score < SiteSuggest.Likely || !string.Equals(top.Site, site, StringComparison.OrdinalIgnoreCase)) continue;
                if (bg == null || top.Score > bg.Score || (top.Score == bg.Score && StringComparer.CurrentCultureIgnoreCase.Compare(i.Title, best.Title) < 0)) { best = i; bg = top; }
            }
            return best == null ? null : Hint(best, site, Domain.HostOf(url), bg.Why);
        }
        // "save-check" with learn:true - you just signed in with the password of a login that has no website (and the same username, or none)
        Dictionary<string, object> NoSiteForSignIn(List<Item> shown, string url, string user, string pw)
        {
            var site = PageSite(url); if (site == null || !LearnOn() || string.IsNullOrEmpty(pw)) return null;
            var ix = SiteSuggest.MakeIndex(shown); user = (user ?? "").Trim();
            foreach (var i in shown.Where(SiteSuggest.Missing).OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase))
            {
                if (HintOff(i) || NotNow(i.Id, site) || i.Password != pw) continue;
                if (user.Length > 0 && i.Username.Trim().Length > 0 && !string.Equals(i.Username.Trim(), user, StringComparison.OrdinalIgnoreCase)) continue;
                if (SiteSuggest.Contradicts(SiteSuggest.Guesses(i, ix), site)) continue;   // its name says another site: maybe a look-alike page - never offered
                return Hint(i, site, Domain.HostOf(url), "You signed in with its password");
            }
            return null;
        }
        // "add-website": { url: the tab's https address, top: true, id, action: "add" | "later" | "never" | "also" (v2.30: Browser230.cs) }
        Dictionary<string, object> AddWebsite223(Dictionary<string, object> m, Vault v, List<Item> shown, string via = null)
        {
            var url = S(m, "url"); var p = Domain.Parse(url);
            if (p == null) return No("Not a web page");
            if (p.Scheme != "https") return No("Websites are only added from secure (https) pages");
            if (!B(m, "top")) return No("Only the page itself can add its website - not a frame inside it");
            var prefs = Prefs();
            if (prefs != null && !prefs.LearnSites) { var r = No("Adding websites from the browser is off in Hallow Keys (Autofill and autosave)"); r["off"] = true; return r; }
            var off = Autofill.Off(prefs, "login"); if (off != null) { var r = No(off); r["off"] = true; return r; }
            if (v == null) return new Dictionary<string, object> { { "ok", false }, { "running", true }, { "locked", true }, { "msg", "Hallow Keys is locked - unlock it first" } };
            var it = shown.FirstOrDefault(i => i.Id == S(m, "id") && i.Type == "login" && i.Deleted == null);
            if (it == null) return No("That login isn't in Hallow Keys");
            var host = Domain.Ascii(p.Host); var site = host == null ? null : Domain.Registrable(host);
            if (site == null) return No("Not a web page");
            var action = S(m, "action"); if (action.Length == 0) action = "add";
            if (action == "later") { lock (notNow223) notNow223.Add(it.Id + "|" + site); return new Dictionary<string, object> { { "ok", true }, { "state", "later" } }; }
            if (action == "never")
            {
                if (prefs != null && !prefs.HintsOff.Contains("site:" + it.Id)) { prefs.HintsOff.Add("site:" + it.Id); prefs.Save(); }
                NotSite(it, true);   // v2.24: and the vault's list, shared with your other PCs and the phone
                return new Dictionary<string, object> { { "ok", true }, { "state", "never" } };
            }
            if (action == "also") return AlsoSite230(it, p, url, via);   // v2.30: "Also use this login on <host>" after a fill of another site's login
            if (action != "add") return No("Unknown request");
            if (!Tidy.MissingWebsite(it)) return new Dictionary<string, object> { { "ok", false }, { "state", "has" }, { "msg", "\"" + it.Title + "\" already has a website - nothing was changed" } };
            var gs = SiteSuggest.Guesses(it, shown);
            if (gs.Any(g => g.Score >= SiteSuggest.Sure && !string.Equals(g.Site, site, StringComparison.OrdinalIgnoreCase)))
                return No("\"" + it.Title + "\" looks like it's for " + gs.First(g => g.Score >= SiteSuggest.Sure).Site + ", not " + site + " - add the website in Hallow Keys if you're sure");
            var addr = "https://" + host + (p.IsDefaultPort ? "" : ":" + p.Port);
            it.Urls.RemoveAll(u => u.Trim().Length == 0); it.Urls.Add(addr); it.Updated = DateTime.Now;
            saved("Added " + site + " to \"" + it.Title + "\".");
            Log("learn: added a website to a login");
            return new Dictionary<string, object> { { "ok", true }, { "state", "added" }, { "id", it.Id }, { "title", it.Title }, { "site", site }, { "url", addr } };
        }
    }
}
