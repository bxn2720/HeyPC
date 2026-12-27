using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HeyPC
{
    /// <summary>
    /// "wie hoch ist der Eiffelturm", "Hauptstadt von Australien", "wer hat das Telefon erfunden": single facts from Wikidata,
    /// and "was ist ein schwarzes Loch" from Wikipedia. Only the name of the thing is sent there.
    /// </summary>
    public class Facts
    {
        class Kind
        {
            /// <summary>The numbers of Wikidata for it, the first one that is known counts.</summary>
            public string[] Properties;
            public string German, English;     // {0}: the thing, {1}: the answer
            public string[] AskGerman, AskEnglish;
            /// <summary>About how it began, so what is no longer true counts as well.</summary>
            public bool Earliest;
        }

        const string What = "what";
        const string Of = "(?: von| der| des| vom| in| aus)?(?: der| dem| den| des| die)? (?<name>.+?)";
        const string Extra = "(?: denn| eigentlich| ungefähr| genau| gerade| aktuell| momentan)*";

        static readonly Dictionary<string, Kind> Kinds = new Dictionary<string, Kind>
        {
            { "capital", new Kind { Properties = new[] { "P36" }, German = "Die Hauptstadt von {0} ist {1}.", English = "The capital of {0} is {1}.",
                AskGerman = new[] { "^(?:was|wie|welche Stadt|welches) (?:ist|heißt|lautet)" + Extra + " die Hauptstadt" + Of + "$", "^(?:die )?Hauptstadt" + Of + "$" },
                AskEnglish = new[] { "^(?:what is|what's|whats) the capital (?:city )?of (?:the )?(?<name>.+)$" } } },
            { "population", new Kind { Properties = new[] { "P1082" }, German = "{0} hat {1} Einwohner.", English = "{0} has {1} inhabitants.",
                AskGerman = new[] { "^wie ?viele? (?:Einwohner|Menschen|Leute|Bewohner) (?:hat|leben|wohnen|gibt es)" + Extra + "(?: in)?(?: der| den| dem| die)? (?<name>.+?)$", "^wie groß ist die Bevölkerung" + Of + "$" },
                AskEnglish = new[] { "^how many (?:people|inhabitants) (?:live in|are in|does) (?:the )?(?<name>.+?)(?: have)?$", "^(?:what is|what's) the population of (?:the )?(?<name>.+)$" } } },
            { "height", new Kind { Properties = new[] { "P2048", "P2044" }, German = "{0} ist {1} hoch.", English = "{0} is {1} high.",
                AskGerman = new[] { "^wie hoch ist" + Extra + "(?: der| die| das)? (?<name>.+?)$" }, AskEnglish = new[] { "^how (?:high|tall) is (?:the )?(?<name>.+)$" } } },
            { "size", new Kind { Properties = new[] { "P2048", "P2046" }, German = "{0} ist {1} groß.", English = "{0} is {1} in size.",
                AskGerman = new[] { "^wie groß ist" + Extra + "(?: der| die| das)? (?<name>.+?)$" }, AskEnglish = new[] { "^how (?:big|large) is (?:the )?(?<name>.+)$" } } },
            { "length", new Kind { Properties = new[] { "P2043" }, German = "{0} ist {1} lang.", English = "{0} is {1} long.",
                AskGerman = new[] { "^wie lang ist" + Extra + "(?: der| die| das)? (?<name>.+?)$" }, AskEnglish = new[] { "^how long is the (?<name>.+)$" } } },
            { "currency", new Kind { Properties = new[] { "P38" }, German = "Die Währung von {0} ist: {1}.", English = "The currency of {0} is {1}.",
                AskGerman = new[] { "^(?:welche|was für eine) Währung (?:hat|gibt es|gilt)(?: man)?(?: in)?(?: der| den| die)? (?<name>.+?)$", "^was ist die Währung" + Of + "$" },
                AskEnglish = new[] { "^(?:what is|what's) the currency (?:of|in) (?:the )?(?<name>.+)$" } } },
            { "founded", new Kind { Properties = new[] { "P571", "P1619" }, Earliest = true, German = "{0} entstand {1}.", English = "{0} dates from {1}.",
                AskGerman = new[] { "^(?:wann|in welchem Jahr) (?:ist|wurde|war)" + Extra + "(?: der| die| das)? (?<name>.+?) (?:gegründet|erfunden|entstanden)(?: worden)?$" },
                AskEnglish = new[] { "^when was (?:the )?(?<name>.+?) (?:founded|invented|created)$" } } },
            // For buildings the day they opened, and not the first day of work.
            { "built", new Kind { Properties = new[] { "P1619", "P571" }, German = "{0} entstand {1}.", English = "{0} dates from {1}.",
                AskGerman = new[] { "^(?:wann|in welchem Jahr) (?:ist|wurde|war)" + Extra + "(?: der| die| das)? (?<name>.+?) (?:gebaut|erbaut|errichtet|eröffnet|fertig(?:gestellt)?)(?: worden)?$" },
                AskEnglish = new[] { "^when was (?:the )?(?<name>.+?) (?:built|opened|finished)$" } } },
            { "released", new Kind { Properties = new[] { "P577" }, Earliest = true, German = "{0} ist {1} erschienen.", English = "{0} came out {1}.",
                AskGerman = new[] { "^(?:wann|in welchem Jahr) (?:ist|kam|wurde|kommt)" + Extra + "(?: der| die| das)?(?: Film| Spiel| Album| Buch)? (?<name>.+?) (?:erschienen|raus|heraus|rausgekommen|herausgekommen|veröffentlicht|ins Kino|in die Kinos)(?: worden| gekommen)?$" },
                AskEnglish = new[] { "^when (?:was|did) (?:the )?(?<name>.+?) (?:released|come out)$" } } },
            { "maker", new Kind { Properties = new[] { "P61", "P178", "P112", "P50", "P170", "P86", "P287" }, Earliest = true, German = "Das war {1}.", English = "That was {1}.",
                AskGerman = new[] { "^wer hat" + Extra + "(?: den| die| das)?(?: Spiel| Buch| Bild)? (?<name>.+?) (?:erfunden|entwickelt|gegründet|geschrieben|gemalt|gemacht|programmiert|komponiert|erschaffen)$", "^wer (?:ist|war) der (?:Erfinder|Gründer|Entwickler|Autor)" + Of + "$" },
                AskEnglish = new[] { "^who (?:invented|developed|founded|wrote|painted|made|created|composed) (?:the )?(?<name>.+)$" } } },
            { "boss", new Kind { Properties = new[] { "P169" }, German = "Chef von {0}: {1}.", English = "The head of {0} is {1}.",
                AskGerman = new[] { "^wer ist" + Extra + " (?:der |die )?(?:aktuelle )?(?:Chefin|Chef|CEO|Geschäftsführer)" + Of + "$" }, AskEnglish = new[] { "^who is the (?:CEO|head|boss) of (?<name>.+)$" } } },
            { "government", new Kind { Properties = new[] { "P6" }, German = "{0} wird regiert von {1}.", English = "The head of government of {0} is {1}.",
                AskGerman = new[] { "^wer ist" + Extra + " (?:der |die )?(?:aktuelle )?(?:Bundeskanzler(?:in)?|Kanzler(?:in)?|Premierminister(?:in)?|Ministerpräsident(?:in)?|Regierungschef(?:in)?|(?:Ober)?Bürgermeister(?:in)?)(?:" + Of + ")?$" },
                AskEnglish = new[] { "^who is the (?:prime minister|chancellor|mayor|head of government) of (?:the )?(?<name>.+)$" } } },
            { "president", new Kind { Properties = new[] { "P35" }, German = "Das Staatsoberhaupt von {0}: {1}.", English = "The head of state of {0} is {1}.",
                AskGerman = new[] { "^wer ist" + Extra + " (?:der |die )?(?:aktuelle )?(?:Bundespräsident(?:in)?|Präsident(?:in)?|Staatsoberhaupt|König(?:in)?)(?:" + Of + ")?$" },
                AskEnglish = new[] { "^who is the (?:president|king|queen|head of state) of (?:the )?(?<name>.+)$" } } }
        };

        static readonly string[] Define = { "^(?:was|wat) (?:ist|sind|bedeutet|war)" + Extra + "(?: ein| eine| der| die| das)? (?<name>.+?)(?: eigentlich| denn)?$", "^(?:erkläre?|erzähle?)(?: mir)?(?: mal| bitte)*(?: etwas| was)?(?: über| von)?(?: ein\\w*| der| die| das| den| dem)? (?<name>.+?)$" };
        static readonly string[] DefineEnglish = { "^(?:what is|what's|whats|what are|what was)(?: an?| the)? (?<name>.+)$", "^(?:explain|tell me about)(?: an?| the)? (?<name>.+)$" };
        // Questions about the here and now, or ones that need more than a name.
        const string GermanNo = @"\b(?:ich|du|er|wir|ihr|mein\w*|dein\w*|unser\w*|mir|dir|uns|hier|heute|gerade|los|passiert|neu|neues|besser|besten?|das|es|Unterschied|wichtig|falsch|richtig|dieser?|dieses|jetzt|wenn|dass|weil|Uhr|Sinn|Witz|Geschichte|Datei\w*|Ordner|PC|Computer hier)\b";
        const string EnglishNo = @"\b(?:I|you|he|we|my|your|our|me|here|today|now|going on|happening|new|better|best|difference|wrong|right|this|that|if|because|joke|story|files?|folders?|time|up)\b";

        /// <summary>Only the self test changes these.</summary>
        public string WikipediaUrl = "", WikidataUrl = "https://www.wikidata.org/w/api.php";

        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 20000000 };

        /// <summary>"height | Eiffelturm", or null when it is no such question.</summary>
        public static string Read(string text)
        {
            text = Regex.Replace(text, L.T("^(?:and|can you tell me|tell me|do you know),? ", "^(?:und|sag mir|sag mir mal|weißt du|kannst du mir sagen),? "), "", RegexOptions.IgnoreCase);
            foreach (var kind in Kinds)
            {
                string name = Name(text, L.German ? kind.Value.AskGerman : kind.Value.AskEnglish);
                // "wer ist Bundeskanzler" means the own country.
                if (name == "" && L.German && (kind.Key == "government" || kind.Key == "president") && Regex.IsMatch(text, "Bundeskanzler|Bundespräsident", RegexOptions.IgnoreCase)) name = "Deutschland";
                if (!string.IsNullOrEmpty(name) && name.Split(' ').Length <= 7 && !Regex.IsMatch(name, L.T(EnglishNo, GermanNo), RegexOptions.IgnoreCase)) return kind.Key + " | " + name;
            }
            string thing = Name(text, L.German ? Define : DefineEnglish);
            return string.IsNullOrEmpty(thing) || thing.Length < 2 || thing.Split(' ').Length > 4 || !thing.Any(char.IsLetter) || thing.Any(char.IsDigit) && thing.Length < 4
                || Regex.IsMatch(thing, L.T(EnglishNo, GermanNo), RegexOptions.IgnoreCase) ? null : What + " | " + thing;
        }

        static string Name(string text, string[] patterns)
        {
            foreach (string p in patterns)
            {
                Match m = Regex.Match(text, p, RegexOptions.IgnoreCase);
                if (m.Success) return m.Groups["name"].Value.Trim(' ', '"', '„', '“', ',', '\'');
            }
            return null;
        }

        /// <returns>Null when it is not known there.</returns>
        public Reply Answer(string request)
        {
            int cut = request.IndexOf(" | ");
            string what = request.Substring(0, cut), name = request.Substring(cut + 3);
            try { return Find(what, name); }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                if (r != null) return null; // it does not want to answer now, then Claude does
                throw new UserError(L.T("I cannot reach Wikipedia. Check your internet connection.", "Ich erreiche Wikipedia gerade nicht. Prüf deine Internetverbindung."));
            }
        }

        Reply Find(string what, string name)
        {
            string url = (WikipediaUrl.Length > 0 ? WikipediaUrl : "https://" + L.T("en", "de") + ".wikipedia.org/w/api.php") +
                "?action=query&format=json&formatversion=2&prop=extracts%7Cpageimages%7Cdescription%7Cpageprops&ppprop=wikibase_item%7Cdisambiguation&exintro=1&explaintext=1&exchars=700&exlimit=3&piprop=thumbnail&pilimit=3&pithumbsize=330";
            // Wikipedia knows other names as well: "GTA 5" leads to "Grand Theft Auto V".
            return Find(what, name, url + "&redirects=1&titles=" + Uri.EscapeDataString(name), true)
                ?? Find(what, name, url + "&generator=search&gsrlimit=3&gsrsearch=" + Uri.EscapeDataString(name), false);
        }

        Reply Find(string what, string name, string url, bool exact)
        {
            object query, pages, value;
            if (!Get(url).TryGetValue("query", out query) || !((Dictionary<string, object>)query).TryGetValue("pages", out pages)) return null;
            foreach (var page in ((IEnumerable)pages).Cast<Dictionary<string, object>>().OrderBy(x => x.ContainsKey("index") ? Convert.ToInt32(x["index"]) : 99))
            {
                string title = Text(page, "title"), intro = Text(page, "extract"), about = Text(page, "description");
                string plain = Regex.Replace(title, @" \([^)]*\)$", "");
                var props = page.TryGetValue("pageprops", out value) ? value as Dictionary<string, object> : null;
                if (props == null || props.ContainsKey("disambiguation") || !exact && !Fits(name, plain)) continue;
                var reply = new Reply { Question = plain, Source = "https://" + L.T("en", "de") + ".wikipedia.org/wiki/" + Uri.EscapeUriString(title.Replace(' ', '_')) };
                if (what == What)
                {
                    if (intro.Length < 40) continue;
                    string sentence = People.FirstSentence(intro);
                    reply.Text = sentence.Length > 260 && about.Length > 0 ? about : sentence;
                    reply.Speech = sentence;
                }
                else
                {
                    string item = Text(props, "wikibase_item");
                    Kind kind = Kinds[what];
                    string answer = item.Length == 0 ? null : Fact(item, kind);
                    if (answer == null) continue;
                    // "Der Eiffelturm", the way Wikipedia begins
                    Match article = Regex.Match(intro, "^(Der|Die|Das|The) (?=" + Regex.Escape(plain) + ")");
                    string thing = kind.German.StartsWith("{0}") && article.Success ? article.Value + plain : plain;
                    reply.Text = answer;
                    reply.Speech = string.Format(L.T(kind.English, kind.German), thing, answer);
                    if (what == "maker" && answer.Contains(L.T(" and ", " und "))) reply.Speech = L.T("Those were ", "Das waren ") + answer + ".";
                    if (what == "population") reply.Text += L.T(" inhabitants", " Einwohner");
                }
                object picture;
                if (page.TryGetValue("thumbnail", out picture)) reply.Picture = People.LoadPicture(Text((Dictionary<string, object>)picture, "source"), ".wikimedia.org");
                return reply;
            }
            return null;
        }

        /// <summary>The page has to be about just that: for "Mond" not "Liste der Mondkrater".</summary>
        static bool Fits(string name, string title)
        {
            string a = Names.Simple(name).Replace(" ", ""), b = Names.Simple(title).Replace(" ", "");
            if (a.Length == 0 || b.Length == 0) return false;
            // "schwarze Löcher" and "Schwarzes Loch", "Rocky Mountain" and "Rocky Mountains"
            int most = Math.Max(a.Length, b.Length) < 5 ? 0 : Math.Max(a.Length, b.Length) < 9 ? 1 : 3;
            return a == b || Math.Abs(a.Length - b.Length) <= most && Names.Distance(a, b) <= most;
        }

        // ---------- Wikidata ----------

        string Fact(string item, Kind kind)
        {
            // Countries have megabytes of facts, so only the one, unless it can be in many places.
            bool single = kind.Properties.Length < 3;
            object claims = null;
            foreach (string property in kind.Properties)
            {
                object list;
                if (single || claims == null)
                {
                    var from = single ? Get(WikidataUrl + "?action=wbgetclaims&format=json&entity=" + item + "&property=" + property) : Entity(item, "claims");
                    if (from == null || !from.TryGetValue("claims", out claims)) return null;
                }
                if (!(claims is Dictionary<string, object>) || !((Dictionary<string, object>)claims).TryGetValue(property, out list)) continue;
                var best = Best(((IEnumerable)list).Cast<Dictionary<string, object>>().ToList(), kind.Earliest);
                if (best.Count == 0) continue;
                object value = Value(best[0]);
                var fields = value as Dictionary<string, object>;
                if (fields == null) continue;
                if (fields.ContainsKey("time"))
                {
                    LifeDate date = Date(fields);
                    return date == null ? null : date.When;
                }
                if (fields.ContainsKey("amount")) return Amount(fields, property);
                if (fields.ContainsKey("id")) return Labels(best.Take(3).Select(b => (string)((Dictionary<string, object>)Value(b))["id"]).Distinct().ToList());
            }
            return null;
        }

        /// <summary>Wikidata keeps old values too. The preferred one counts, then what is still true, then the latest.</summary>
        static List<Dictionary<string, object>> Best(List<Dictionary<string, object>> all, bool earliest)
        {
            var known = all.Where(c => Value(c) != null && Text(c, "rank") != "deprecated").ToList();
            Func<Func<Dictionary<string, object>, bool>, bool> narrow = test =>
            {
                var some = known.Where(test).ToList();
                if (some.Count > 0) known = some;
                return some.Count > 0;
            };
            if (!earliest) narrow(c => Text(c, "rank") == "preferred");
            if (!earliest) narrow(c => Qualifier(c, "P582") == null);  // no end
            narrow(c => Qualifier(c, "P518") == null);  // not only a part of it
            if (earliest) return known.OrderBy(c => Time(Value(c) as Dictionary<string, object>)).ToList();
            if (known.Any(c => Qualifier(c, "P585") != null || Qualifier(c, "P580") != null))
                known = known.OrderByDescending(c => Time((Qualifier(c, "P585") ?? Qualifier(c, "P580")) as Dictionary<string, object>)).Take(1).ToList();
            return known;
        }

        static string Time(Dictionary<string, object> value)
        {
            return value == null ? "" : Text(value, "time");
        }

        static object Value(Dictionary<string, object> claim)
        {
            object snak;
            return claim.TryGetValue("mainsnak", out snak) ? Data(snak) : null;
        }

        static object Qualifier(Dictionary<string, object> claim, string property)
        {
            object all, list;
            if (!claim.TryGetValue("qualifiers", out all) || !((Dictionary<string, object>)all).TryGetValue(property, out list)) return null;
            object first = ((IEnumerable)list).Cast<object>().FirstOrDefault();
            return first == null ? null : Data(first) ?? new Dictionary<string, object>();
        }

        static object Data(object snak)
        {
            object data, value;
            return ((Dictionary<string, object>)snak).TryGetValue("datavalue", out data) && ((Dictionary<string, object>)data).TryGetValue("value", out value) ? value : null;
        }

        static LifeDate Date(Dictionary<string, object> value)
        {
            Match m = Regex.Match(Text(value, "time"), @"^([+-])(\d+)-(\d\d)-(\d\d)");
            int precision = Convert.ToInt32(value["precision"]);
            if (!m.Success || precision < 9) return null;
            var d = new LifeDate { Year = int.Parse(m.Groups[2].Value) * (m.Groups[1].Value == "-" ? -1 : 1) };
            if (precision >= 10) d.Month = int.Parse(m.Groups[3].Value);
            if (precision >= 11) d.Day = int.Parse(m.Groups[4].Value);
            return d;
        }

        static readonly Dictionary<string, string[]> Units = new Dictionary<string, string[]>
        {
            { "1", new[] { "", "" } }, { "Q11573", new[] { " Meter", " meters" } }, { "Q828224", new[] { " Kilometer", " kilometers" } }, { "Q174728", new[] { " Zentimeter", " centimeters" } },
            { "Q3710", new[] { " Fuß", " feet" } }, { "Q712226", new[] { " Quadratkilometer", " square kilometers" } }, { "Q25343", new[] { " Quadratmeter", " square meters" } },
            { "Q35852", new[] { " Hektar", " hectares" } }, { "Q174789", new[] { " Millimeter", " millimeters" } }, { "Q253276", new[] { " Meilen", " miles" } }, { "Q218593", new[] { " Zoll", " inches" } }
        };

        static string Amount(Dictionary<string, object> value, string property)
        {
            double number;
            string[] unit;
            if (!double.TryParse(Text(value, "amount"), NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return null;
            string id = Text(value, "unit").Split('/').Last();
            if (!Units.TryGetValue(id, out unit)) return null;
            // Nobody says "324 centimeters high", and feet are for others.
            if (id == "Q174728" && number >= 100) { number /= 100; unit = Units["Q11573"]; }
            if (id == "Q3710" && L.German) { number *= 0.3048; unit = Units["Q11573"]; }
            return Math.Round(number, number >= 100 ? 0 : 2).ToString("#,0.##", new CultureInfo(L.T("en-US", "de-DE"))) + unit[L.German ? 0 : 1];
        }

        string Labels(List<string> items)
        {
            var names = new List<string>();
            foreach (string item in items)
            {
                var entity = Entity(item, "labels");
                object labels, label;
                if (entity == null || !entity.TryGetValue("labels", out labels) || !(labels is Dictionary<string, object>)) continue;
                var all = (Dictionary<string, object>)labels;
                if (all.TryGetValue(L.T("en", "de"), out label) || all.TryGetValue("mul", out label) || all.TryGetValue("en", out label)) names.Add(Text((Dictionary<string, object>)label, "value"));
            }
            return names.Count == 0 ? null : names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + L.T(" and ", " und ") + names.Last();
        }

        Dictionary<string, object> Entity(string item, string part)
        {
            object entities, entity;
            var all = Get(WikidataUrl + "?action=wbgetentities&format=json&ids=" + item + "&props=" + part + (part == "labels" ? "&languages=de%7Cen%7Cmul" : ""));
            return all.TryGetValue("entities", out entities) && ((Dictionary<string, object>)entities).TryGetValue(item, out entity) ? entity as Dictionary<string, object> : null;
        }

        Dictionary<string, object> Get(string url)
        {
            return json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(People.Load(url, 15000000)));
        }

        static string Text(Dictionary<string, object> from, string field)
        {
            object value;
            return from.TryGetValue(field, out value) ? value as string ?? "" : "";
        }
    }
}
