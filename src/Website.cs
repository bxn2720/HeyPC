using System;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace HeyPC
{
    /// <summary>"ruf die Rockstar Store Webseite auf": finds the address with DuckDuckGo's jump to the first result.</summary>
    public static class Website
    {
        /// <summary>Only the self test changes this.</summary>
        public static string Url = "https://duckduckgo.com/";

        const string GermanVerb = @"^(?:ruf\w*|öffne\w*|zeig\w*|geh\w*|start\w*|lad\w*|besuch\w*|bring\w*)(?: mir| mich| uns| mal| bitte| doch)*";
        const string GermanSite = @"(?:(?:Web|Internet|Home)[ -]?(?:Seite|Site|Page)|Seite|Website|Homepage)";
        static readonly string[] German =
        {
            // "öffne die Webseite von Media Markt", "geh auf die Seite der Deutschen Bahn"
            GermanVerb + @"(?: auf| zu| zur)?(?: die| der| eine)?(?: offizielle\w*)? " + GermanSite + @"(?: namens| von| vom| des| für| zu| zum| zur)?(?: der| dem| den| die| das)? (?<name>.+?)(?: auf| an)?$",
            // "ruf die Rockstar Store Webseite auf"
            GermanVerb + @"(?: auf| zu| zur)?(?: die| der| den| das| dem)? (?<name>.+?)[ -]?" + GermanSite + "(?: auf| an| öffnen| aufrufen)?$",
            "^(?:die |der |das )?(?<name>.+?)[ -]?" + GermanSite + "(?: bitte)? (?:öffnen|aufrufen|aufmachen|anzeigen|zeigen)$",
            // "ruf Netflix auf", "geh auf Netflix"
            "^ruf\\w*(?: mal| bitte| mir)*(?: den| die| das)? (?<name>.+?) auf$",
            "^geh\\w*(?: mal| bitte)* (?:auf|zu|zur|zum)(?: die| den| das)? (?<name>.+)$"
        };
        const string EnglishSite = @"(?:web ?site|web ?page|home ?page|site|page)";
        static readonly string[] English =
        {
            "^(?:open|show me|show|go to|visit|bring up|pull up|load)(?: up)?(?: the| a)?(?: official)? " + EnglishSite + "(?: of| for| from| called)?(?: the)? (?<name>.+)$",
            "^(?:open|show me|show|go to|visit|bring up|pull up|load)(?: up)?(?: the)? (?<name>.+?) " + EnglishSite + "$",
            "^(?:go to|visit|bring up|pull up)(?: the)? (?<name>.+)$"
        };
        // Not in the internet, or not a name.
        const string GermanNo = @"^(?:neue?\w*|leere?\w*|letzte\w*|nächste\w*|vorherige\w*|eine?|die|der|das|mein\w*|dies\w*|andere\w*|Pause|Vollbild|weg|weiter|zurück|schlafen|Start\w*|erste\w*|zweite\w*|oben|unten|es|sie|ihn|mich|Mama|Papa)\b|\b(?:Datei\w*|Ordner\w*|Verzeichnis|Fenster|Tür|Dokument\w*|Tab|Einstellung\w*|an)$";
        const string EnglishNo = @"^(?:new|blank|last|next|previous|a|the|my|this|that|sleep|back|first|second|it|top|bottom|bed)\b|\b(?:files?|folders?|window|door|documents?|tab|settings)$";

        /// <summary>The name or the address of a website, or null.</summary>
        public static string Read(string text)
        {
            text = Regex.Replace(text, L.T(@"(?<=\w) dot (?=\w)", @"(?<=\w) (?:Punkt|dot) (?=\w)"), ".", RegexOptions.IgnoreCase);
            Match address = Regex.Match(text, L.T(@"^(?:open|go to|visit|show me|show)", GermanVerb) + @"(?: auf)?(?: die| the)? (?:https?://)?(?<name>(?:[\w-]+\.)+(?:de|com|net|org|io|tv|gg|eu|at|ch|info|app|dev|ai|co|me|fm|uk))(?: auf)?$", RegexOptions.IgnoreCase);
            if (address.Success) return address.Groups["name"].Value.ToLowerInvariant();
            foreach (string pattern in L.German ? German : English)
            {
                Match m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                string name = m.Groups["name"].Value.Trim(' ', '-', '"', '„', '“', ',');
                if (name.Length < 2 || name.Split(' ').Length > 6 || Regex.IsMatch(name, L.T(EnglishNo, GermanNo), RegexOptions.IgnoreCase)) return null;
                return name;
            }
            return null;
        }

        /// <summary>"öffne Rockstar Store", when there is no such app: probably a website.</summary>
        public static string Guess(string text)
        {
            Match m = Regex.Match(text.Trim().TrimEnd('.', '!', '?'), L.T("^open(?: up)?(?: the)? (.+)$", "^öffnet?(?: mir| mal| bitte)*(?: den| die| das)? (.+)$"), RegexOptions.IgnoreCase);
            string name = m.Success ? m.Groups[1].Value.Trim() : "";
            return name.Length < 3 || name.Split(' ').Length > 4 || Regex.IsMatch(name, L.T(EnglishNo, GermanNo) + L.T(@"|\b(?:and|with|on|in)\b", @"|\b(?:und|mit|auf|im|in|von|aus)\b"), RegexOptions.IgnoreCase) ? null : name;
        }

        /// <summary>The address that fits, or null. DuckDuckGo gets the name and nothing else.</summary>
        public static Uri Find(string name)
        {
            Uri found;
            if (Regex.IsMatch(name, @"^[\w.-]+\.[a-z]{2,4}$") && Uri.TryCreate("https://" + name, UriKind.Absolute, out found)) return found;
            string page;
            // "!ducky" jumps to the first result. kp=1: nothing for adults when a name was misheard.
            try { page = Encoding.UTF8.GetString(People.Load(Url + "?kp=1&kl=" + L.T("us-en", "de-de") + "&q=" + Uri.EscapeDataString("!ducky " + name), 3000000)); }
            catch (WebException) { return null; }
            return Target(page);
        }

        public static Uri Target(string page)
        {
            Uri found;
            Match m = Regex.Match(page, "uddg=([^&\"'<> ]+)");
            return m.Success && Uri.TryCreate(Uri.UnescapeDataString(m.Groups[1].Value), UriKind.Absolute, out found) && (found.Scheme == "https" || found.Scheme == "http")
                && !found.Host.EndsWith("duckduckgo.com") ? found : null;
        }
    }
}
