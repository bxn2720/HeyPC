using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HeyPC
{
    /// <summary>One thing the PC should do. Type is one of the names in Command.Types.</summary>
    public class Command
    {
        /// <summary>
        /// Presses Enter in the Claude app. Not in Types on purpose: only the user can say it,
        /// Claude cannot ask for it.
        /// </summary>
        public const string SendToClaude = "send_to_claude";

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

        /// <summary>These never run without a click on "Run".</summary>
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

    /// <summary>What the built-in commands sound like in one language.</summary>
    public class Phrases
    {
        public Dictionary<string, Command> Fixed = new Dictionary<string, Command>(StringComparer.CurrentCultureIgnoreCase);
        /// <summary>Spoken folder name -> English name, which Executor uses.</summary>
        public Dictionary<string, string> Folders = new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);

        // For the speech grammar
        // The two article lists must differ: System.Speech throws "rule reference _1" when a grammar
        // contains the same optional list twice.
        public string[] Open, OpenArticles, Close, CloseArticles, Volume, FreeText;
        public string Percent;

        // For the parser. Group 1 is the interesting part.
        public string Polite, SetVolume, SearchYouTube, SearchWeb, Type;
        public string[] CloseApp, OpenAny;

        void Add(string type, string phrases)
        {
            foreach (var p in phrases.Split('|')) Fixed[p] = new Command(type);
        }

        public static readonly Phrases German = MakeGerman();
        public static readonly Phrases English = MakeEnglish();

        public static Phrases Current
        {
            get { return L.German ? German : English; }
        }

        static Phrases MakeGerman()
        {
            var p = new Phrases
            {
                Open = new[] { "öffne", "starte" },
                Close = new[] { "schließe", "beende" },
                OpenArticles = new[] { "den", "die", "das", "den Ordner" },
                CloseArticles = new[] { "den", "die", "das" },
                Volume = new[] { "Lautstärke auf", "stelle die Lautstärke auf" },
                FreeText = new[] { "suche nach", "suche im Internet nach", "suche auf Google nach", "suche auf YouTube nach", "schreibe" },
                Percent = "Prozent",
                Polite = @"^bitte\s+|\s+bitte$",
                SetVolume = @"^(?:stell(?:e)? die )?Lautstärke auf (\d{1,3})(?: ?%| Prozent)?$",
                SearchYouTube = @"^such(?:e)?(?: mal)?(?: (?:auf|bei|in))? YouTube nach (.+)$",
                SearchWeb = @"^(?:such(?:e)?(?: mal)?(?: im Internet| im Web| (?:auf|bei|in) Google)? nach|google(?: mal)?(?: nach)?) (.+)$",
                Type = @"^(?:schreib(?:e)?|tipp(?:e)?)[:,]? (.+)$",
                CloseApp = new[] { @"^(?:schließ(?:e)?|beende) (.+)$", @"^mach(?:e)? (.+) zu$" },
                OpenAny = new[] { @"^(?:öffne|starte|start|zeig(?:e)?(?: mir)?)(?: den| die| das| meine| meinen)? (?:Ordner )?(.+?)(?:[ -]Ordner)?$", @"^mach(?:e)? (.+) auf$" }
            };
            p.Add("volume_up", "lauter|mach lauter|mach es lauter|mach die Musik lauter|Lautstärke hoch");
            p.Add("volume_down", "leiser|mach leiser|mach es leiser|mach die Musik leiser|Lautstärke runter");
            p.Add("mute_toggle", "stumm|stumm schalten|schalte stumm|Ton aus|Ton an|mach den Ton aus|mach den Ton an");
            p.Add("media_playpause", "Pause|Musik an|Musik aus|Musik pausieren|Musik weiter|spiel weiter|Musik abspielen|Wiedergabe stoppen");
            p.Add("media_next", "nächstes Lied|nächster Song|nächster Titel|überspringen|Lied überspringen");
            p.Add("media_prev", "vorheriges Lied|letztes Lied|vorheriger Song|vorheriger Titel");
            p.Add("screenshot", "Screenshot|mach einen Screenshot|mache einen Screenshot|Bildschirmfoto|mach ein Bildschirmfoto");
            p.Add("show_desktop", "zeig den Desktop|zeige den Desktop|minimiere alles|alles minimieren|alle Fenster minimieren");
            p.Add("lock_pc", "sperre den PC|sperr den PC|PC sperren|sperre den Computer|Computer sperren|Bildschirm sperren");
            p.Add("tell_time", "wie spät ist es|wie viel Uhr ist es|Uhrzeit|sag mir die Uhrzeit");
            p.Add("tell_date", "welcher Tag ist heute|welches Datum ist heute|welches Datum haben wir|den wievielten haben wir heute");
            p.Add("shutdown", "fahr den PC herunter|fahre den PC herunter|PC herunterfahren|Computer herunterfahren|fahre den Computer herunter");
            p.Add("restart", "starte den PC neu|PC neu starten|Computer neu starten|starte den Computer neu");
            p.Add(Command.SendToClaude, "absenden|abschicken|schick es ab|sende es ab");
            foreach (var f in "Downloads=Downloads|Dokumente=Documents|Bilder=Pictures|Musik=Music|Videos=Videos|Desktop=Desktop".Split('|'))
                p.Folders[f.Split('=')[0]] = f.Split('=')[1];
            return p;
        }

        static Phrases MakeEnglish()
        {
            var p = new Phrases
            {
                Open = new[] { "open", "start" },
                Close = new[] { "close", "quit" },
                OpenArticles = new[] { "the", "my" },
                CloseArticles = new[] { "the" },
                Volume = new[] { "volume to", "set the volume to" },
                FreeText = new[] { "search for", "search the web for", "search Google for", "search YouTube for", "type" },
                Percent = "percent",
                Polite = @"^please\s+|,?\s+please$",
                SetVolume = @"^(?:set )?(?:the )?volume to (\d{1,3})(?: ?%| percent)?$",
                SearchYouTube = @"^search(?: on)? YouTube for (.+)$",
                SearchWeb = @"^(?:search(?: the web| online|(?: on)? Google)? for|google|look up) (.+)$",
                Type = @"^(?:type|write)[:,]? (.+)$",
                CloseApp = new[] { @"^(?:close|quit|exit) (.+)$" },
                OpenAny = new[] { @"^(?:open|start|launch|show me)(?: the| my)? (.+?)(?: folder)?$" }
            };
            p.Add("volume_up", "louder|volume up|turn it up|turn up the volume");
            p.Add("volume_down", "quieter|volume down|turn it down|turn down the volume");
            p.Add("mute_toggle", "mute|unmute|mute the sound|sound off|sound on");
            p.Add("media_playpause", "pause|play music|pause the music|resume the music|stop the music");
            p.Add("media_next", "next song|next track|skip this song");
            p.Add("media_prev", "previous song|previous track");
            p.Add("screenshot", "screenshot|take a screenshot");
            p.Add("show_desktop", "show the desktop|show desktop|minimize everything|minimize all windows");
            p.Add("lock_pc", "lock the computer|lock my computer|lock the PC|lock the screen");
            p.Add("tell_time", "what time is it|what's the time|tell me the time");
            p.Add("tell_date", "what day is it|what's the date|what's the date today");
            p.Add("shutdown", "shut down the computer|shut down the PC|turn off the computer");
            p.Add("restart", "restart the computer|restart the PC|reboot the computer");
            p.Add(Command.SendToClaude, "send it|send that|submit it");
            foreach (var f in "Downloads|Documents|Pictures|Music|Videos|Desktop".Split('|')) p.Folders[f] = f;
            return p;
        }
    }

    /// <summary>Understands the built-in commands. Works offline, without Claude.</summary>
    public class CommandParser
    {
        public static readonly Dictionary<string, string> Sites =
            new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase)
            {
                { "YouTube", "https://www.youtube.com" },
                // By ear, for the German recognizer
                { "Jutjub", "https://www.youtube.com" },
                { "Juhtjuhb", "https://www.youtube.com" },
                { "Google", "https://www.google.com" },
                { "GitHub", "https://github.com" },
                { "Wikipedia", "https://www.wikipedia.org" },
                { "Amazon", "https://www.amazon.com" },
                { "Netflix", "https://www.netflix.com" },
                { "Twitch", "https://www.twitch.tv" },
                { "Reddit", "https://www.reddit.com" },
                { "WhatsApp Web", "https://web.whatsapp.com" },
                { "Google Maps", "https://maps.google.com" }
            };

        readonly AppIndex apps;

        public CommandParser(AppIndex apps)
        {
            this.apps = apps;
        }

        /// <summary>Returns null when no built-in command matches.</summary>
        public Command Parse(string text)
        {
            Phrases p = Phrases.Current;
            string t = Regex.Replace(text ?? "", @"\s+", " ").Replace('’', '\'').Trim().TrimEnd('.', '!', '?').Trim();
            t = Regex.Replace(t, p.Polite, "", RegexOptions.IgnoreCase);
            if (t.Length == 0) return null;

            Command c;
            if (p.Fixed.TryGetValue(t, out c)) return new Command(c.Type);

            string v = Match(t, p.SetVolume);
            if (v != null) return new Command("volume_set", Math.Min(100, int.Parse(v)).ToString());
            v = Match(t, p.SearchYouTube);
            if (v != null) return new Command("youtube_search", v);
            v = Match(t, p.SearchWeb);
            if (v != null) return new Command("web_search", v);
            v = Match(t, p.Type);
            if (v != null) return new Command("type_text", v);

            v = Match(t, p.CloseApp);
            if (v != null)
            {
                string app = apps.Find(v) ?? apps.Find(Closest(v, apps.SpokenNames));
                return app == null ? null : new Command("close_app", app);
            }

            v = Match(t, p.OpenAny);
            return v == null ? null : Open(v) ?? Open(Closest(v, p.Folders.Keys.Concat(Sites.Keys).Concat(apps.SpokenNames)));
        }

        Command Open(string name)
        {
            string found;
            if (name == null) return null;
            if (Phrases.Current.Folders.TryGetValue(name, out found)) return new Command("open_folder", found);
            found = apps.Find(name);
            if (found != null) return new Command("open_app", found);
            return Sites.TryGetValue(name, out found) ? new Command("open_url", found) : null;
        }

        /// <summary>
        /// The name that differs by a letter or two, such as "Rechler" for "Rechner", or null.
        /// Short names have to be right, because there one letter makes another word.
        /// </summary>
        static string Closest(string spoken, IEnumerable<string> names)
        {
            spoken = spoken.ToLowerInvariant();
            int allowed = spoken.Length < 5 ? 0 : spoken.Length < 10 ? 1 : 2;
            if (allowed == 0) return null;
            var near = names.Where(n => Math.Abs(n.Length - spoken.Length) <= allowed)
                .Select(n => new { Name = n, Distance = Distance(spoken, n.ToLowerInvariant()) })
                .Where(n => n.Distance <= allowed).OrderBy(n => n.Distance).ToList();
            return near.Count == 0 || near.Count > 1 && near[0].Distance == near[1].Distance ? null : near[0].Name;
        }

        /// <summary>How many letters have to be changed, added or removed (Levenshtein).</summary>
        static int Distance(string a, string b)
        {
            var row = Enumerable.Range(0, b.Length + 1).ToArray();
            for (int i = 1; i <= a.Length; i++)
            {
                int diagonal = row[0];
                row[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int next = Math.Min(Math.Min(row[j], row[j - 1]) + 1, diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                    diagonal = row[j];
                    row[j] = next;
                }
            }
            return row[b.Length];
        }

        static string Match(string text, params string[] patterns)
        {
            return patterns.Select(p => Regex.Match(text, p, RegexOptions.IgnoreCase))
                .Where(m => m.Success).Select(m => m.Groups[1].Value.Trim()).FirstOrDefault();
        }
    }
}
