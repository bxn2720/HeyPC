using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HeyPC
{
    /// <summary>A day, a month or only a year, as an encyclopedia knows it.</summary>
    public class LifeDate
    {
        public int Day, Month, Year; // the year is negative before Christ

        static readonly string[] German = "Januar Februar März April Mai Juni Juli August September Oktober November Dezember".Split(' ');
        static readonly string[] English = "January February March April May June July August September October November December".Split(' ');
        public static readonly string GermanMonths = "Jänner|Feber|" + string.Join("|", German), EnglishMonths = string.Join("|", English);

        public static int MonthOf(string name)
        {
            if (name == "Jänner") return 1;
            if (name == "Feber") return 2;
            return Math.Max(Array.IndexOf(German, name), Array.IndexOf(English, name)) + 1;
        }

        string YearText
        {
            get { return Year < 0 ? -Year + L.T(" BC", " v. Chr.") : Year.ToString(); }
        }

        public override string ToString()
        {
            if (Month == 0) return YearText;
            return L.German ? (Day > 0 ? Day + ". " : "") + German[Month - 1] + " " + YearText
                : English[Month - 1] + (Day > 0 ? " " + Day + "," : "") + " " + YearText;
        }

        /// <summary>"am 14. Juni 1946", "im Juni 1946", "1946"</summary>
        public string When
        {
            get { return (Day > 0 ? L.T("on ", "am ") : Month > 0 ? L.T("in ", "im ") : L.T("in ", "")) + this; }
        }

        /// <summary>Whole years up to another day, or -1 when that cannot be told.</summary>
        public int YearsUntil(LifeDate end)
        {
            if (Day == 0 || end.Day == 0 || Year < 0 || end.Year < 0) return -1;
            return end.Year - Year - (end.Month < Month || end.Month == Month && end.Day < Day ? 1 : 0);
        }
    }

    /// <summary>
    /// "wann ist Albert Einstein geboren", "wie alt ist …", "wer ist …": the answer with a small picture, from Wikipedia.
    /// Only the name is sent there.
    /// </summary>
    public class People
    {
        const string Born = "born", Died = "died", Age = "age", Who = "who";
        const int MaxPicture = 4000000;

        /// <summary>Only the self test changes these.</summary>
        public string Url = "", PictureHost = ".wikimedia.org";
        public Func<DateTime> Today = () => DateTime.Today;

        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 20000000 };
        readonly Dictionary<string, Person> known = new Dictionary<string, Person>(StringComparer.CurrentCultureIgnoreCase);

        class Person
        {
            public string Name, About, Intro, Page;
            public LifeDate Born, Died;
            public Bitmap Picture;
        }

        // "Dann wurde ... geboren" and "wann wurde ... gewonnen" are what Whisper makes of it.
        static readonly string[][] German =
        {
            // "Claude" can swallow the "wann" as well.
            new[] { Born, @"^(?:und )?(?:(?:wann|dann|wenn|van|in welchem Jahr) )?(?:ist|is|wurde|war)(?: denn| eigentlich| gerade)? (.+?)(?: eigentlich| denn)? (?:geboren|geborn|zur Welt gekommen)(?: worden)?$" },
            // "geworden", but not "Präsident geworden"
            new[] { Born, @"^(?:und )?(?:wann|dann|wenn) (?:ist|wurde|war)(?: denn| eigentlich)? (.+?)(?<!\b(?:\w*präsident\w*|\w*meister\w*|\w*kanzler\w*|\w*könig\w*|\w*sieger\w*|papst|chef\w*|berühmt|bekannt|reich|vater|mutter|star|profi|minister\w*|kaiser\w*|\w*champion|Trainer\w*|Millionär\w*|Milliardär\w*|alt|krank)) (?:geworden|gewonnen|geborgen|gebohrt|beworben)$" },
            new[] { Born, @"^(?:und )?(?:sag mir|weißt du|ich will wissen),? wann (.+?) (?:geboren|geworden) (?:ist|wurde)$" },
            new[] { Born, @"^(?:und )?(?:wann|dann|wenn) hat(?: denn| eigentlich)? (.+?)(?: eigentlich)? Geburtstag$" },
            new[] { Born, @"^(?:wann|was|wie) ist (?:der |das )?(?:Geburtstag|Geburtsdatum) von (.+)$" },
            new[] { Born, @"^(?:der |das )?(?:Geburtstag|Geburtsdatum) von (.+)$" },
            new[] { Died, @"^(?:und )?(?:wann|dann|wenn|in welchem Jahr) ist(?: denn| eigentlich)? (.+?)(?: eigentlich| denn)? (?:gestorben|verstorben)$" },
            new[] { Age, @"^(?:und )?wie alt (?:ist|war|wurde|wäre)(?: denn| eigentlich)? (.+?)(?: eigentlich| denn| jetzt| heute| geworden)*$" },
            new[] { Who, @"^(?:und )?wer (?:ist|war)(?: denn| eigentlich)? (.+?)(?: eigentlich| denn)?$" }
        };
        static readonly string[][] English =
        {
            new[] { Born, "^(?:and )?(?:when|what year|in what year) (?:was|is|were) (.+?) born$" },
            new[] { Born, "^(?:and )?(?:when|what) (?:is|was|'s) (.+?)(?:'s|s')? (?:birthday|birth ?date|date of birth)$" },
            new[] { Died, "^(?:and )?(?:when|in what year) did (.+?) die$" },
            new[] { Age, "^(?:and )?how old (?:is|was) (.+?)(?: now| today)?$" },
            new[] { Who, "^(?:and )?who (?:is|was) (.+)$" }
        };
        // Nobody Wikipedia knows, or a question that needs more than a name.
        const string GermanNobody = @"^(?:ich|du|er|sie|es|wir|ihr|man|das|der|die|da|dran|hier|mein\w*|dein\w*|sein\w*|ihre?\w*|unser\w*|euer|eure\w*|Claude|jemand|schuld|besser|größer|online|noch|alles)\b";
        const string EnglishNobody = @"^(?:I|you|he|she|it|we|they|that|this|there|the|a|an|my|your|his|her|our|their|Claude|someone|better|online|going|here)\b";

        /// <summary>"born | Albert Einstein", or null when it is no such question.</summary>
        public static string Read(string text)
        {
            foreach (string[] p in L.German ? German : English)
            {
                Match m = Regex.Match(text, p[1], RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                string name = m.Groups[1].Value.Trim(' ', '"', '„', '“', '”', ',', '\'');
                if (p[0] != Who) name = Regex.Replace(name, L.T("^the ", "^(?:der|die|das) (?=.)"), "", RegexOptions.IgnoreCase);
                int words = name.Split(' ').Length;
                if (name.Length < 3 || words > 5 || !name.Any(char.IsLetter) || Regex.IsMatch(name, L.T(EnglishNobody, GermanNobody), RegexOptions.IgnoreCase)) return null;
                return p[0] + " | " + name;
            }
            return null;
        }

        /// <param name="request">What Read returned.</param>
        /// <returns>Null when Wikipedia knows no such person.</returns>
        public Reply Answer(string request)
        {
            int cut = request.IndexOf(" | ");
            string what = request.Substring(0, cut), name = request.Substring(cut + 3);
            Person p;
            if (!known.TryGetValue(name, out p))
            {
                bool otherThing;
                p = Find(name, name, true, out otherThing);
                // Spelled by ear: "Merkl". Then the name has to be in the title.
                if (p == null && !otherThing) p = Find(name, string.Join(" ", Regex.Matches(name, @"[\p{L}\p{N}]+").Cast<Match>().Select(m => m.Value.Length > 3 ? m.Value + "~" : m.Value)), false, out otherThing);
                if (p != null) known[name] = p;
            }
            return p == null ? null : Tell(what, p);
        }

        Reply Tell(string what, Person p)
        {
            DateTime now = Today();
            var today = new LifeDate { Day = now.Day, Month = now.Month, Year = now.Year };
            int age = p.Born.YearsUntil(p.Died ?? today);
            string years = age < 0 ? "" : age + L.T(" years old", " Jahre alt"), life = "* " + p.Born + (p.Died == null ? "" : "   † " + p.Died);
            string became = age < 0 ? "" : p.Died == null ? years : L.T("lived to be " + age, "wurde " + age + " Jahre alt");
            var r = new Reply { Question = p.Name, Picture = p.Picture, Source = p.Page };
            if (what == Who)
            {
                r.Text = p.About.Length > 0 ? p.About : FirstSentence(p.Intro);
                r.Detail = life;
                r.Speech = FirstSentence(p.Intro);
            }
            else if (what == Died)
            {
                r.Text = p.Died == null ? L.T("still alive", "lebt noch") : p.Died.ToString();
                r.Detail = p.Died == null ? life : became;
                r.Speech = p.Died == null ? L.T("According to Wikipedia, " + p.Name + " is still alive.", "Laut Wikipedia lebt " + p.Name + " noch.")
                    : p.Name + L.T(" died " + p.Died.When + ".", " ist " + p.Died.When + " gestorben.");
            }
            else if (what == Age && age >= 0)
            {
                r.Text = p.Died == null ? years : became;
                r.Detail = life;
                r.Speech = p.Died == null ? p.Name + L.T(" is ", " ist ") + years + "." : p.Name + " " + became + L.T(" and died " + p.Died.When + ".", " und ist " + p.Died.When + " gestorben.");
            }
            else
            {
                r.Text = p.Born.ToString();
                r.Detail = p.Died == null ? became : "† " + p.Died;
                r.Speech = p.Name + L.T(" was born " + p.Born.When, " wurde " + p.Born.When + " geboren")
                    + (p.Died != null ? L.T(" and died " + p.Died.When, " und ist " + p.Died.When + " gestorben") : age >= 0 ? L.T(" and is " + years, " und ist " + years) : "") + ".";
            }
            return r;
        }

        // ---------- Wikipedia ----------

        /// <param name="otherThing">It is the name of something that is no person.</param>
        Person Find(string name, string search, bool alsoInText, out bool otherThing)
        {
            otherThing = false;
            string url = (Url.Length > 0 ? Url : "https://" + L.T("en", "de") + ".wikipedia.org/w/api.php") +
                "?action=query&format=json&formatversion=2&generator=search&gsrlimit=5&prop=extracts%7Cpageimages%7Cdescription&exintro=1&explaintext=1&exchars=900&exlimit=5&piprop=thumbnail&pilimit=5&pithumbsize=330&gsrsearch=" + Uri.EscapeDataString(search);
            Dictionary<string, object> answer;
            try { answer = json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Load(url, 5000000))); }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                if (r != null && (int)r.StatusCode == 429) throw new UserError(L.T("Wikipedia takes no more questions for now. Try again in a minute.", "Wikipedia nimmt gerade keine weiteren Fragen an. Versuch es in einer Minute noch einmal."));
                throw new UserError(L.T("I cannot reach Wikipedia. Check your internet connection.", "Ich erreiche Wikipedia gerade nicht. Prüf deine Internetverbindung."));
            }
            object query, pages;
            if (!answer.TryGetValue("query", out query) || !((Dictionary<string, object>)query).TryGetValue("pages", out pages)) return null;
            bool first = true;
            foreach (var page in ((IEnumerable)pages).Cast<Dictionary<string, object>>().OrderBy(x => x.ContainsKey("index") ? Convert.ToInt32(x["index"]) : 99))
            {
                string title = Text(page, "title"), intro = Text(page, "extract");
                Person p = ReadIntro(title, intro);
                if (p != null && Means(name, alsoInText ? title + " " + intro : title))
                {
                    p.About = Text(page, "description");
                    p.Page = "https://" + L.T("en", "de") + ".wikipedia.org/wiki/" + Uri.EscapeUriString(title.Replace(' ', '_'));
                    object picture;
                    if (page.TryGetValue("thumbnail", out picture)) p.Picture = LoadPicture(Text((Dictionary<string, object>)picture, "source"), PictureHost);
                    return p;
                }
                // "wie alt ist die Erde" is about the earth and not about someone who wrote about it.
                otherThing = first && p == null && Names.Same(title, name) && !Regex.IsMatch(Text(page, "description"), "Begriffsklärung|Wikimedia|disambiguation|name$", RegexOptions.IgnoreCase);
                if (otherThing) return null;
                first = false;
            }
            return null;
        }

        static string Text(Dictionary<string, object> from, string field)
        {
            object value;
            return from.TryGetValue(field, out value) ? value as string ?? "" : "";
        }

        /// <summary>Most of the words, and in any case the longest, although speech is never spelled like the name.</summary>
        static bool Means(string name, string text)
        {
            var there = Names.Simple(text).Split(' ').Distinct().ToList();
            var words = Names.Simple(name).Split(' ').Where(w => w.Length > 0).ToList();
            Func<string, bool> has = w => there.Any(t => t == w || w.Length > 3 && Math.Abs(t.Length - w.Length) < 3 && Names.Distance(w, t) <= (w.Length > 6 ? 2 : 1));
            return words.Count > 0 && has(words.OrderByDescending(w => w.Length).First()) && words.Count(has) * 2 >= words.Count;
        }

        /// <summary>Null when it is not about a person: only they have a date of birth in the first lines.</summary>
        static Person ReadIntro(string title, string intro)
        {
            string head = Regex.Replace(intro, @"\s+", " ");
            if (head.Length > 700) head = head.Substring(0, 700);
            LifeDate born = null, died = null;
            if (L.German)
            {
                // "* 21. Märzjul. / 31. März 1685greg."
                head = Regex.Replace(head, @"\d{1,2}\. ?(?:\p{L}+? ?)?(?:\d{3,4} ?)?jul\. ?/ ?(\d{1,2}\. ?\p{L}+?)(?: (\d{3,4}))? ?greg\.(?: (\d{3,4}))?", "$1 $2$3");
                string date = @"(?:(?:um|vor|vor dem|nach|getauft|wahrscheinlich|vermutlich) )*(?:(?:(?<d>\d{1,2})\. ?)?(?<m>" + LifeDate.GermanMonths + @") )?(?<y>\d{1,4})(?!\d|\.)(?<bc> v\. ?Chr)?";
                born = Date(Regex.Match(head, @"\* ?" + date));
                died = Date(Regex.Match(head, "† ?" + date));
            }
            else
            {
                Func<string, string> date = n => string.Format(@"(?:c\. ?|circa )?(?:(?<d{0}>\d{{1,2}}) (?<m{0}>{1}) |(?<m{0}>{1}) (?<d{0}>\d{{1,2}}), |(?<m{0}>{1}) )?(?<y{0}>\d{{1,4}})(?!\d)(?<bc{0}> BC)?", n, LifeDate.EnglishMonths);
                Match both = Regex.Match(head, date("1") + " ?[–-] ?" + date("2")), alive = Regex.Match(head, @"\([^()]*?\bborn (?:[^()]{0,60}?[;,] )??" + date("1") + @"[^()]*\)");
                if (alive.Success) born = Date(alive, "1");
                else if (both.Success && (both.Groups["m1"].Success || both.Groups["bc2"].Success))
                {
                    born = Date(both, "1");
                    died = Date(both, "2");
                    if (died.Year < 0 && born.Year > 0) born.Year = -born.Year;
                }
            }
            return born == null ? null : new Person { Name = Regex.Replace(title, @" \([^)]*\)$", ""), Intro = intro, Born = born, Died = died };
        }

        static LifeDate Date(Match m, string n = "")
        {
            if (!m.Success) return null;
            var d = new LifeDate { Year = int.Parse(m.Groups["y" + n].Value) };
            if (m.Groups["bc" + n].Success) d.Year = -d.Year;
            if (m.Groups["m" + n].Success) d.Month = LifeDate.MonthOf(m.Groups["m" + n].Value);
            if (m.Groups["d" + n].Success) d.Day = int.Parse(m.Groups["d" + n].Value);
            return d;
        }

        /// <summary>Without the brackets, which nobody would read aloud.</summary>
        public static string FirstSentence(string intro)
        {
            string t = Regex.Replace(intro, @"\s+", " ");
            for (string before = null; before != t;) { before = t; t = Regex.Replace(t, @" ?(?:\([^()]*\)|\[[^\[\]]*\])", ""); }
            Match end = Regex.Match(t, @"^.{30,}?(?<=\p{Ll}{3}|\p{Lu}{2}|\d\d)\.(?= \p{Lu}|$)");
            return (end.Success ? end.Value : t).Trim();
        }

        internal static Bitmap LoadPicture(string url, string host)
        {
            Uri from;
            if (!Uri.TryCreate(url, UriKind.Absolute, out from) || !from.Host.EndsWith(host) || from.Scheme != "https" && !from.IsLoopback) return null;
            try
            {
                using (var stream = new MemoryStream(Load(url, MaxPicture)))
                using (Image image = Image.FromStream(stream))
                    return image.Width > 2000 || image.Height > 3000 ? null : new Bitmap(image);
            }
            catch (Exception) { return null; } // then without
        }

        internal static byte[] Load(string url, int most)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "Mozilla/5.0 (compatible; VoiceControlApp/1.0)"; // Wikipedia refuses requests without a name
            request.Timeout = request.ReadWriteTimeout = 8000;
            request.AutomaticDecompression = DecompressionMethods.GZip;
            using (WebResponse response = request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            using (var all = new MemoryStream())
            {
                var part = new byte[32768];
                for (int n; (n = stream.Read(part, 0, part.Length)) > 0;)
                {
                    all.Write(part, 0, n);
                    if (all.Length > most) throw new InvalidDataException("Too large.");
                }
                return all.ToArray();
            }
        }
    }
}
