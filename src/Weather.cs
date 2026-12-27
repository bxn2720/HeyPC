using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HeyPC
{
    /// <summary>"wie wird das Wetter morgen in Hamburg", from Open-Meteo. It is free and only gets the place.</summary>
    public class Weather
    {
        const string GermanDay = @"(?<day>heute|morgen|übermorgen|jetzt|gerade|aktuell|draußen)";
        const string GermanEnd = "(?: " + GermanDay + @"| (?:in|bei|auf|für) (?<place>(?!den |der |dem )\p{L}[\p{L} .'-]*?)| draußen| eigentlich| denn| so| Abend| früh| Nachmittag)*$";
        static readonly string[] German =
        {
            "^(?:wie|was) (?:wird|ist|war|sagt|macht)(?: denn| eigentlich)?(?: " + GermanDay + ")?(?: das| der)? Wetter(?:bericht)?" + GermanEnd,
            "^(?:das |der )?Wetter(?:bericht|vorhersage)?" + GermanEnd,
            "^(?:zeig|zeige|sag|sage)(?: mir)? (?:mal )?(?:das |den )?Wetter(?:bericht)?" + GermanEnd,
            "^(?:regnet|schneit|gewittert|stürmt|friert|regnets)(?: es| das)?" + GermanEnd,
            "^wird es" + GermanEnd.Replace(")*$", "| regnen| schneien| warm| kalt| heiß| sonnig)*$"),
            "^wie (?:warm|kalt|heiß|viel Grad)(?: ist| wird| sind| haben wir)?(?: es)?" + GermanEnd,
            "^(?:brauche?|brauch) ich(?: " + GermanDay + ")? (?:einen |eine |ne |nen )?(?:Regenschirm|Schirm|Jacke|Regenjacke)" + GermanEnd
        };
        const string EnglishEnd = @"(?: (?:be )?(?:like )?(?<day>today|tomorrow|the day after tomorrow|now|right now|outside)| (?:in|for|at) (?<place>\p{L}[\p{L} .'-]*?)| like| be)*$";
        static readonly string[] English =
        {
            "^(?:what is|what's|whats|what will|how is|how's)(?: the)? weather" + EnglishEnd,
            "^(?:the )?weather(?: forecast| report)?" + EnglishEnd,
            "^(?:is it|will it)(?: raining| rain| snowing| snow| be warm| be cold)" + EnglishEnd,
            "^how (?:warm|cold|hot) (?:is|will) it" + EnglishEnd,
            "^do I need an? (?:umbrella|jacket)" + EnglishEnd
        };

        /// <summary>Only the self test changes these.</summary>
        public string PlaceUrl = "https://geocoding-api.open-meteo.com/v1/search", Url = "https://api.open-meteo.com/v1/forecast";

        readonly Config config;
        readonly JavaScriptSerializer json = new JavaScriptSerializer();

        public Weather(Config config)
        {
            this.config = config;
        }

        /// <summary>"1 | Hamburg": days from today and the place, which can be empty. Null when it is no such question.</summary>
        public static string Read(string text)
        {
            foreach (string pattern in L.German ? German : English)
            {
                Match m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                string day = m.Groups["day"].Value.ToLowerInvariant();
                int days = day == "morgen" || day == "tomorrow" ? 1 : day == "übermorgen" || day == "the day after tomorrow" ? 2 : 0;
                return days + " | " + m.Groups["place"].Value.Trim();
            }
            return null;
        }

        public Reply Answer(string request)
        {
            int days = request[0] - '0';
            string asked = request.Substring(4), place = asked.Length > 0 ? asked : config.Place ?? "";
            if (place.Length == 0)
                throw new UserError(L.T("For which place? Say for example: What is the weather in Hamburg? I will remember it.", "Für welchen Ort? Sag zum Beispiel: Wie ist das Wetter in Hamburg? Den merke ich mir dann."));
            try
            {
                var found = List(Get(PlaceUrl + "?count=1&format=json&language=" + L.T("en", "de") + "&name=" + Uri.EscapeDataString(place)), "results").FirstOrDefault();
                if (found == null) throw new UserError(L.T("I do not know the place ", "Den Ort kenne ich nicht: ") + place + ".");
                string name = (string)found["name"];
                if (asked.Length > 0 && string.IsNullOrEmpty(config.Place))
                {
                    config.Place = name;
                    try { config.Save(); } catch (Exception) { /* then only until HeyPC closes */ }
                }
                var all = Get(Url + "?current=temperature_2m,weather_code&daily=temperature_2m_max,temperature_2m_min,precipitation_probability_max,weather_code&timezone=auto&forecast_days=3" +
                    (L.German ? "" : "&temperature_unit=celsius") + "&latitude=" + Number(found["latitude"]) + "&longitude=" + Number(found["longitude"]));
                return Tell(name, days, all);
            }
            catch (WebException) { throw new UserError(L.T("I cannot reach the weather service. Check your internet connection.", "Ich erreiche den Wetterdienst gerade nicht. Prüf deine Internetverbindung.")); }
        }

        static Reply Tell(string place, int days, Dictionary<string, object> all)
        {
            var daily = (Dictionary<string, object>)all["daily"];
            Func<string, object> day = field => ((IList)daily[field])[days];
            int high = Round(day("temperature_2m_max")), low = Round(day("temperature_2m_min")), rain = day("precipitation_probability_max") == null ? -1 : Round(day("precipitation_probability_max"));
            string sky = Sky(Convert.ToInt32(day("weather_code")));
            string range = low == high ? high + " °C" : low + L.T(" to ", " bis ") + high + " °C", chance = rain < 0 ? "" : L.T("Chance of rain ", "Regenrisiko ") + rain + " %";
            string when = days == 0 ? L.T("Today", "Heute") : days == 1 ? L.T("Tomorrow", "Morgen") : L.T("The day after tomorrow", "Übermorgen");
            var r = new Reply { Question = place + ", " + when.ToLower() };
            string spoken = L.T("In " + place + " it will be " + sky + " " + when.ToLower() + ", " + low + " to " + high + " degrees.", when + " wird es in " + place + " " + sky + ", bei " + low + " bis " + high + " Grad.");
            if (days == 0)
            {
                var now = (Dictionary<string, object>)all["current"];
                int degrees = Round(now["temperature_2m"]);
                string current = Sky(Convert.ToInt32(now["weather_code"]));
                r.Text = degrees + " °C, " + current;
                r.Detail = range + (chance.Length > 0 ? " · " + chance : "");
                r.Speech = L.T("In " + place + " it is " + degrees + " degrees and " + current + ". " + "Today: " + low + " to " + high + " degrees.", "In " + place + " sind es gerade " + degrees + " Grad, " + current + ". Heute " + low + " bis " + high + " Grad.");
            }
            else
            {
                r.Text = range + ", " + sky;
                r.Detail = chance;
                r.Speech = spoken;
            }
            if (rain >= 0) r.Speech += L.T(" The chance of rain is " + rain + " percent.", " Das Regenrisiko liegt bei " + rain + " Prozent.");
            return r;
        }

        static string Sky(int code)
        {
            return code == 0 ? L.T("clear", "klar") : code <= 2 ? L.T("partly cloudy", "leicht bewölkt") : code == 3 ? L.T("cloudy", "bewölkt") : code <= 48 ? L.T("foggy", "neblig")
                : code <= 57 ? L.T("drizzly", "nieselig") : code <= 67 || code >= 80 && code <= 82 ? L.T("rainy", "regnerisch") : code <= 77 || code <= 86 ? L.T("snowy", "winterlich mit Schnee") : L.T("stormy with thunder", "gewittrig");
        }

        static int Round(object number)
        {
            return (int)Math.Round(Convert.ToDouble(number, CultureInfo.InvariantCulture), MidpointRounding.AwayFromZero);
        }

        static string Number(object number)
        {
            return Convert.ToDouble(number, CultureInfo.InvariantCulture).ToString("0.####", CultureInfo.InvariantCulture);
        }

        Dictionary<string, object> Get(string url)
        {
            return json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(People.Load(url, 1000000)));
        }

        static IEnumerable<Dictionary<string, object>> List(Dictionary<string, object> from, string field)
        {
            object list;
            return from.TryGetValue(field, out list) && list is IEnumerable ? ((IEnumerable)list).OfType<Dictionary<string, object>>() : new Dictionary<string, object>[0];
        }
    }
}
