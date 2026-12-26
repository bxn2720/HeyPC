using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HeyPC
{
    /// <summary>One thing the PC should do. Type is one of the names in Command.Types.</summary>
    public class Command
    {
        public string Type;
        public string Value;

        public Command(string type, string value = "")
        {
            Type = type;
            Value = value ?? "";
        }

        public static readonly string[] Types =
        {
            "open_app", "close_app", "open_folder", "open_url", "web_search", "youtube_search",
            "volume_up", "volume_down", "volume_set", "mute_toggle",
            "media_playpause", "media_next", "media_prev",
            "type_text", "screenshot", "show_desktop", "lock_pc", "tell_time", "tell_date",
            "shutdown", "restart", "powershell"
        };

        /// <summary>These never run without a click on "Ausführen".</summary>
        public bool NeedsConfirmation
        {
            get { return Type == "powershell" || Type == "shutdown" || Type == "restart"; }
        }

        /// <summary>Contains freely spoken words, so a second opinion from Whisper is worth it.</summary>
        public bool HasFreeText
        {
            get { return Type == "web_search" || Type == "youtube_search" || Type == "type_text"; }
        }

        public override string ToString()
        {
            return Value.Length == 0 ? Type : Type + ": " + Value;
        }
    }

    /// <summary>Understands the built-in German commands. Works offline, without Claude.</summary>
    public class CommandParser
    {
        public static readonly Dictionary<string, string> Sites =
            new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase)
            {
                { "YouTube", "https://www.youtube.com" },
                // By ear, for the German recognizer
                { "Jutjub", "https://www.youtube.com" },
                { "Juhtjuhb", "https://www.youtube.com" },
                { "Google", "https://www.google.de" },
                { "GitHub", "https://github.com" },
                { "Wikipedia", "https://de.wikipedia.org" },
                { "Amazon", "https://www.amazon.de" },
                { "Netflix", "https://www.netflix.com" },
                { "Twitch", "https://www.twitch.tv" },
                { "Reddit", "https://www.reddit.com" },
                { "WhatsApp Web", "https://web.whatsapp.com" },
                { "Google Maps", "https://maps.google.de" }
            };

        public static readonly string[] Folders =
            { "Downloads", "Dokumente", "Bilder", "Musik", "Videos", "Desktop" };

        /// <summary>Fixed phrases. The speech grammar and the parser both use this table.</summary>
        static readonly Dictionary<string, Command> Fixed = BuildFixed();

        readonly AppIndex apps;

        public CommandParser(AppIndex apps)
        {
            this.apps = apps;
        }

        static Dictionary<string, Command> BuildFixed()
        {
            var d = new Dictionary<string, Command>(StringComparer.CurrentCultureIgnoreCase);
            Action<string, string> add = (type, phrases) =>
            {
                foreach (var p in phrases.Split('|')) d[p] = new Command(type);
            };
            add("volume_up", "lauter|mach lauter|mach es lauter|mach die Musik lauter|Lautstärke hoch");
            add("volume_down", "leiser|mach leiser|mach es leiser|mach die Musik leiser|Lautstärke runter");
            add("mute_toggle", "stumm|stumm schalten|schalte stumm|Ton aus|Ton an|mach den Ton aus|mach den Ton an");
            add("media_playpause", "Pause|Musik an|Musik aus|Musik pausieren|Musik weiter|spiel weiter|Musik abspielen|Wiedergabe stoppen");
            add("media_next", "nächstes Lied|nächster Song|nächster Titel|überspringen|Lied überspringen");
            add("media_prev", "vorheriges Lied|letztes Lied|vorheriger Song|vorheriger Titel");
            add("screenshot", "Screenshot|mach einen Screenshot|mache einen Screenshot|Bildschirmfoto|mach ein Bildschirmfoto");
            add("show_desktop", "zeig den Desktop|zeige den Desktop|minimiere alles|alles minimieren|alle Fenster minimieren");
            add("lock_pc", "sperre den PC|sperr den PC|PC sperren|sperre den Computer|Computer sperren|Bildschirm sperren");
            add("tell_time", "wie spät ist es|wie viel Uhr ist es|Uhrzeit|sag mir die Uhrzeit");
            add("tell_date", "welcher Tag ist heute|welches Datum ist heute|welches Datum haben wir|den wievielten haben wir heute");
            add("shutdown", "fahr den PC herunter|fahre den PC herunter|PC herunterfahren|Computer herunterfahren|fahre den Computer herunter");
            add("restart", "starte den PC neu|PC neu starten|Computer neu starten|starte den Computer neu");
            return d;
        }

        public static IEnumerable<string> FixedPhrases
        {
            get { return Fixed.Keys; }
        }

        /// <summary>Returns null when no built-in command matches.</summary>
        public Command Parse(string text)
        {
            string t = Regex.Replace(text ?? "", @"\s+", " ").Trim().TrimEnd('.', '!', '?').Trim();
            t = Regex.Replace(t, @"^bitte\s+|\s+bitte$", "", RegexOptions.IgnoreCase);
            if (t.Length == 0) return null;

            Command c;
            if (Fixed.TryGetValue(t, out c)) return new Command(c.Type);

            Match m = Regex.Match(t, @"^(?:stell(?:e)? die )?Lautstärke auf (\d{1,3})(?: ?%| Prozent)?$", RegexOptions.IgnoreCase);
            if (m.Success) return new Command("volume_set", Math.Min(100, int.Parse(m.Groups[1].Value)).ToString());

            m = Regex.Match(t, @"^such(?:e)?(?: mal)?(?: (?:auf|bei|in))? YouTube nach (.+)$", RegexOptions.IgnoreCase);
            if (m.Success) return new Command("youtube_search", m.Groups[1].Value);

            m = Regex.Match(t, @"^(?:such(?:e)?(?: mal)?(?: im Internet| im Web| (?:auf|bei|in) Google)? nach|google(?: mal)?(?: nach)?) (.+)$", RegexOptions.IgnoreCase);
            if (m.Success) return new Command("web_search", m.Groups[1].Value);

            m = Regex.Match(t, @"^(?:schreib(?:e)?|tipp(?:e)?)[:,]? (.+)$", RegexOptions.IgnoreCase);
            if (m.Success) return new Command("type_text", m.Groups[1].Value);

            m = Regex.Match(t, @"^(?:schließ(?:e)?|beende|mach (.+) zu$) ?(.*)$", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                string name = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                string app = apps.Find(name);
                return app == null ? null : new Command("close_app", app);
            }

            m = Regex.Match(t, @"^(?:öffne|starte|start|zeig(?:e)?(?: mir)?)(?: den| die| das| meine| meinen)? (?:Ordner )?(.+)$", RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match(t, @"^mach(?:e)? (.+) auf$", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                string target = m.Groups[1].Value.Trim();
                string folder = Folders.FirstOrDefault(f => Same(f, target) || Same(f + " Ordner", target) || Same(f + "-Ordner", target));
                if (folder != null) return new Command("open_folder", folder);

                string app = apps.Find(target);
                if (app != null) return new Command("open_app", app);
                if (Sites.ContainsKey(target)) return new Command("open_url", Sites[target]);
            }
            return null;
        }

        static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);
        }
    }
}
