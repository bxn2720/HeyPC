using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HeyPC
{
    /// <summary>
    /// "was heißt Hallo auf Englisch". Sends only the words to translate to the service from the settings:
    /// MyMemory works without an account, DeepL and Google need the user's own key.
    /// </summary>
    public class Translator
    {
        public const string MyMemory = "mymemory", DeepL = "deepl", Google = "google";
        const int MaxLength = 450; // MyMemory takes 500 bytes

        /// <summary>Only the self test changes these.</summary>
        public string MyMemoryUrl = "https://api.mymemory.translated.net/get", GoogleUrl = "https://translation.googleapis.com/language/translate/v2",
            DeepLUrl = "https://api.deepl.com/v2/translate", DeepLFreeUrl = "https://api-free.deepl.com/v2/translate";

        // Code, German and English name. In German an ending can follow: "ins Englische".
        static readonly string[][] Languages = ("en Englisch English|de Deutsch German|fr Französisch French|es Spanisch Spanish|it Italienisch Italian|pt Portugiesisch Portuguese|" +
            "nl Niederländisch Dutch|nl Holländisch Dutch|pl Polnisch Polish|tr Türkisch Turkish|ru Russisch Russian|uk Ukrainisch Ukrainian|sv Schwedisch Swedish|da Dänisch Danish|" +
            "no Norwegisch Norwegian|fi Finnisch Finnish|cs Tschechisch Czech|sk Slowakisch Slovak|hu Ungarisch Hungarian|ro Rumänisch Romanian|bg Bulgarisch Bulgarian|el Griechisch Greek|" +
            "hr Kroatisch Croatian|sl Slowenisch Slovenian|sr Serbisch Serbian|et Estnisch Estonian|lv Lettisch Latvian|lt Litauisch Lithuanian|ar Arabisch Arabic|he Hebräisch Hebrew|" +
            "hi Hindi Hindi|ja Japanisch Japanese|ko Koreanisch Korean|zh Chinesisch Chinese|vi Vietnamesisch Vietnamese|th Thailändisch Thai|id Indonesisch Indonesian|la Latein Latin|la Lateinisch Latin")
            .Split('|').Select(s => s.Split(' ')).ToArray();

        static readonly string GermanTo = @"(?:auf|in|ins|im|zu)(?: das| dem)? (?<to>" + string.Join("|", Languages.Select(l => l[1])) + ")(?:e[ns]?)?";
        static readonly string EnglishTo = "(?:in|into|to) (?<to>" + string.Join("|", Languages.Select(l => l[2])) + ")";
        const string GermanWord = "(?:(?:das Wort|den Satz|der Satz|den Text|das|den|mir|mal|bitte|denn|eigentlich|noch ?mal)[:,]? )*";

        static readonly string[] German =
        {
            "^(?:und )?(?:was|wie) (?:heißt|bedeutet|heisst) " + GermanWord + "(?<text>.+?),? " + GermanTo + "$",
            "^(?:und )?(?:was|wie) (?:heißt|bedeutet|heisst) (?:denn |eigentlich )?" + GermanTo + "[:,]? " + GermanWord + "(?<text>.+)$",
            "^(?:und )?wie sag(?:t man|e ich|st du|en wir) " + GermanWord + "(?<text>.+?),? " + GermanTo + "$",
            "^(?:und )?wie sag(?:t man|e ich|st du|en wir) (?:denn |eigentlich )?" + GermanTo + "[:,]? " + GermanWord + "(?<text>.+)$",
            "^übersetz(?:e|en|t|te)? (?:mir |mal |bitte )*" + GermanTo + "[:,]? " + GermanWord + "(?<text>.+)$",
            "^übersetz(?:e|en|t|te)? " + GermanWord + "(?<text>.+?),? " + GermanTo + "$",
            "^(?:kannst|könntest) du " + GermanWord + "(?<text>.+?),? " + GermanTo + " übersetzen$",
            "^(?:was|wie) (?:ist|wäre|lautet) " + GermanWord + @"(?<text>\S+(?: \S+){0,3}?),? " + GermanTo + "$",
            // Just "Schmetterling auf Spanisch", but not "erzähl einen Witz auf Englisch"
            @"^(?!(?:spiel|such|öffne|start|schreib|erzähl|sag|sprich|sprech|red|antwort|mach|gib|stell|schalt|lies|les|zeig|erklär|schau|hör|nenn|sing|kann|könn|wechsel|ändere)\w*\b|(?:was|wie|wer|wo|wann|warum|welche\w*|und|ich|du|wir)\b)" + GermanWord + @"(?<text>\S+(?: \S+){0,3}?),? " + GermanTo + "$"
        };
        static readonly string[] English =
        {
            "^(?:and )?how (?:do|would|can) (?:you|I|we) (?:say|spell) (?:the word )?(?<text>.+?),? " + EnglishTo + "$",
            "^(?:and )?how (?:do|would|can) (?:you|I|we) say " + EnglishTo + "[:,]? (?<text>.+)$",
            "^(?:and )?(?:what does|what do) (?:the word )?(?<text>.+?) mean " + EnglishTo + "$",
            "^translate " + EnglishTo + "[:,]? (?<text>.+)$",
            "^(?:can you |could you )?translate (?:the word |the sentence )?(?<text>.+?),? " + EnglishTo + "$",
            @"^(?:and )?(?:what is|what's|whats) (?:the word )?(?<text>\S+(?: \S+){0,3}?),? " + EnglishTo + "$",
            @"^(?!(?:play|search|open|start|write|tell|say|speak|talk|answer|show|watch|type|set|turn|change|switch|read|explain|sing|make|give|find|look|can|could|what|how|who|where|when|why|which|and|I|you|we|is|are)\b)(?:the word )?(?<text>\S+(?: \S+){0,3}?),? " + EnglishTo + "$"
        };

        readonly Config config;
        readonly JavaScriptSerializer json = new JavaScriptSerializer();

        public Translator(Config config)
        {
            this.config = config;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        /// <summary>"en | Hallo", or null when it is no such question.</summary>
        public static string Read(string text)
        {
            // "wie sagt man, guten Morgen auf Französisch"
            if (L.German) text = Regex.Replace(text, @"\bHalo\b", "Hallo", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, L.T(@"^((?:how (?:do|would|can) (?:you|I|we) say|translate)),(?= )", @"^((?:und )?(?:wie sag(?:t man|e ich)|was heißt|wie heißt|übersetz\w*(?: mir)?)),(?= )"), "$1", RegexOptions.IgnoreCase);
            foreach (string pattern in L.German ? German : English)
            {
                Match m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                string what = m.Groups["text"].Value.Trim(' ', '"', '„', '“', '”', '»', '«', '\'', ',', ':', '.', '?', '!');
                // "was heißt das auf Englisch" needs to know what was said before.
                if (what.Length == 0 || Regex.IsMatch(what, "^(?:das|es|dies|dieses|this|that|it)$|Unterschied|difference", RegexOptions.IgnoreCase)) return null;
                string to = m.Groups["to"].Value;
                return Languages.First(l => l[L.German ? 1 : 2].Equals(to, StringComparison.CurrentCultureIgnoreCase))[0] + " | " + what;
            }
            return null;
        }

        public static string Name(string code)
        {
            string[] found = Languages.FirstOrDefault(l => l[0] == code);
            return found == null ? code : found[L.German ? 1 : 2];
        }

        /// <summary>The service that will be used. Without a key it is MyMemory.</summary>
        public string Service
        {
            get { return (config.TranslateWith == DeepL || config.TranslateWith == Google) && config.GetKey(config.TranslateWith).Length > 0 ? config.TranslateWith : MyMemory; }
        }

        /// <param name="request">What Read returned.</param>
        public Reply Answer(string request)
        {
            int cut = request.IndexOf(" | ");
            string to = request.Substring(0, cut), text = request.Substring(cut + 3), own = L.T("en", "de");
            if (Encoding.UTF8.GetByteCount(text) > MaxLength) throw new UserError(L.T("That is too long to translate at once.", "Das ist zu lang, um es auf einmal zu übersetzen."));
            // Into the own language it can come from any other one.
            string from = to == own ? "" : own;
            string service = Service;
            string result = service == DeepL ? AskDeepL(text, from, to) : service == Google ? AskGoogle(text, from, to) : AskMyMemory(text, from, to);
            result = result.Trim();
            if (result.Length == 0) throw new UserError(L.T("I found no translation.", "Ich habe keine Übersetzung gefunden."));
            string shown = char.ToUpper(text[0]) + text.Substring(1);
            return new Reply
            {
                Question = shown + " → " + Name(to), Text = result, Language = to, Foreign = result,
                Speech = shown + L.T(" in " + Name(to) + " is:", " heißt auf " + Name(to) + ":")
            };
        }

        /// <summary>
        /// Without a given language, MyMemory translates by machine, which is good. But it takes "Gift" for English.
        /// Then its collection of translations by people is better, which has mistakes in other places.
        /// </summary>
        string AskMyMemory(string text, string from, string to)
        {
            string detected;
            string result = AskMyMemory(text, "Autodetect", to, out detected);
            if (result != null && (from.Length == 0 || detected == from)) return result;
            string second = AskMyMemory(text, from.Length > 0 ? from : "en", to, out detected);
            if (second == null && result == null) throw new UserError(L.T("MyMemory could not translate that.", "MyMemory konnte das nicht übersetzen."));
            return second ?? result;
        }

        /// <summary>Null when it does not want to, for example because it takes both languages for the same.</summary>
        string AskMyMemory(string text, string from, string to, out string detected)
        {
            detected = "";
            string body = "q=" + Uri.EscapeDataString(text) + "&langpair=" + Uri.EscapeDataString(from + "|" + (to == "zh" ? "zh-CN" : to));
            var answer = Send(MyMemoryUrl, body, "application/x-www-form-urlencoded", null, "MyMemory");
            string status = Convert.ToString(answer["responseStatus"]);
            if (status == "429") throw TooMany("MyMemory");
            if (status != "200") return null;
            var data = (Dictionary<string, object>)answer["responseData"];
            string first = WebUtility.HtmlDecode(data["translatedText"] as string ?? "");
            if (first.StartsWith("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase)) throw TooMany("MyMemory");
            object language;
            if (data.TryGetValue("detectedLanguage", out language)) detected = language as string ?? "";

            // Volunteers wrote many of these, so take what most of them agree on.
            var all = new List<string>();
            object matches;
            if (answer.TryGetValue("matches", out matches) && matches is IEnumerable)
                foreach (var m in ((IEnumerable)matches).OfType<Dictionary<string, object>>())
                    if (m.ContainsKey("match") && Convert.ToDouble(m["match"], System.Globalization.CultureInfo.InvariantCulture) >= 0.98)
                        all.Add(WebUtility.HtmlDecode(m["translation"] as string ?? ""));
            return Best(first, all);
        }

        public static string Best(string first, IEnumerable<string> all)
        {
            Func<string, string> letters = s => Regex.Replace(s.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();
            var group = new[] { first }.Concat(all).Where(s => letters(s).Length > 0).GroupBy(letters).OrderByDescending(g => g.Count()).FirstOrDefault();
            if (group == null) return first.Trim();
            // The variant without strange capitals and blanks: "I am hungry" and not "I am Hungry !"
            return group.OrderBy(s => s.Skip(1).Count(char.IsUpper) + Regex.Matches(s, @"\s[!?.,]|\s\s|[<>{}|]").Count).First().Trim();
        }

        string AskDeepL(string text, string from, string to)
        {
            string key = config.GetKey(DeepL);
            var body = new Dictionary<string, object> { { "text", new[] { text } }, { "target_lang", to == "en" ? "EN-US" : to == "pt" ? "PT-PT" : to == "no" ? "NB" : to.ToUpperInvariant() } };
            if (from.Length > 0) body["source_lang"] = from.ToUpperInvariant();
            var answer = Send(key.EndsWith(":fx") ? DeepLFreeUrl : DeepLUrl, json.Serialize(body), "application/json", r => r.Headers["Authorization"] = "DeepL-Auth-Key " + key, "DeepL");
            return FirstOf(answer["translations"], "text");
        }

        string AskGoogle(string text, string from, string to)
        {
            var body = new Dictionary<string, object> { { "q", new[] { text } }, { "target", to == "zh" ? "zh-CN" : to }, { "format", "text" } };
            if (from.Length > 0) body["source"] = from;
            var answer = Send(GoogleUrl, json.Serialize(body), "application/json", r => r.Headers["X-goog-api-key"] = config.GetKey(Google), "Google");
            return FirstOf(((Dictionary<string, object>)answer["data"])["translations"], "translatedText");
        }

        static string FirstOf(object list, string field)
        {
            return ((IEnumerable)list).Cast<Dictionary<string, object>>().First()[field] as string ?? "";
        }

        static UserError TooMany(string service)
        {
            return new UserError(service + L.T(" allows no more translations for now. Try again later.", " lässt gerade keine weiteren Übersetzungen zu. Versuch es später noch einmal."));
        }

        Dictionary<string, object> Send(string url, string body, string type, Action<HttpWebRequest> addKey, string service)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "POST";
            request.ContentType = type;
            request.Timeout = request.ReadWriteTimeout = 10000;
            request.AllowAutoRedirect = false; // a key goes to this address only
            if (addKey != null) addKey(request);
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(body);
                using (var s = request.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
                using (var r = request.GetResponse())
                using (var reader = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                    return json.Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
            }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                if (r == null) throw new UserError(L.T("I cannot reach " + service + ". Check your internet connection.", "Ich erreiche " + service + " gerade nicht. Prüf deine Internetverbindung."));
                int status = (int)r.StatusCode;
                string detail;
                using (var reader = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) detail = reader.ReadToEnd();
                if (status == 429 || status == 456) throw TooMany(service);
                if (addKey != null && (status == 401 || status == 403 || detail.Contains("API_KEY_INVALID")))
                    throw new UserError(L.T(service + " does not accept the key. Check it in the settings.", service + " nimmt den Schlüssel nicht an. Prüf ihn in den Einstellungen."));
                throw new UserError(L.T(service + " could not translate that (error ", service + " konnte das nicht übersetzen (Fehler ") + status + ").");
            }
        }
    }
}
