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
            "media_playpause", "media_next", "media_prev", "play_playlist", "shuffle_playlist",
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
            get { return Type == "web_search" || Type == "youtube_search" || Type == "type_text" || Type == "play_playlist" || Type == "shuffle_playlist"; }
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
        /// <summary>For the parser: what comes before the name of a game.</summary>
        public string[] GameStarts;

        // For the parser. Group 1 is the interesting part.
        public string Polite, SetVolume, SearchYouTube, SearchWeb, Type, OnSteam, Shuffled;
        public string[] CloseApp, OpenAny, PlayGame, PlayPlaylist;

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

        const string GermanPlay = @"^(?:spiel|spiele|starte|start|öffne|mach|mache|hör|höre)(?: mir)?(?: mal)?(?: bitte)?(?: meine| die| eine| den| das| the)?";
        // "ab" is short and often misheard.
        const string GermanOff = "(?: (?:ab|an|auf|ap|app|up|gab|hab|aber))?$";
        const string GermanPlayEnd = "(?: (?:auf|über|in|bei|mit|von|via) Apple Music)?" + GermanOff;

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
                GameStarts = "start|starte|startet|starte das Spiel|öffne|öffne das Spiel|spiel|spiele|spiel das Spiel|zocke".Split('|'),
                Polite = @"^bitte\s+|\s+bitte$",
                SetVolume = @"^(?:stell(?:e)? die )?Lautstärke auf (\d{1,3})(?: ?%| Prozent)?$",
                SearchYouTube = @"^such(?:e)?(?: mal)?(?: (?:auf|bei|in))? YouTube nach (.+)$",
                SearchWeb = @"^(?:such(?:e)?(?: mal)?(?: im Internet| im Web| (?:auf|bei|in) Google)? nach|google(?: mal)?(?: nach)?) (.+)$",
                Type = @"^(?:schreib(?:e)?|tipp(?:e)?)[:,]? (.+)$",
                CloseApp = new[] { @"^(?:schließ(?:e)?|beende) (.+)$", @"^mach(?:e)? (.+) zu$" },
                OpenAny = new[] { @"^(?:öffne|öffnet|starte|startet|start|zeig(?:e)?(?: mir)?)(?: mal)?(?: den| die| das| meine| meinen| the)? (?:Ordner |Spiel |App )?(.+?)(?:[ -]Ordner)?$", @"^mach(?:e)? (.+) auf$", @"^(.+) (?:öffnen|starten|spielen)$" },
                Shuffled = @"\s+(?:(?:auf|im|in|mit|per|als|und)\s+)?(?:Sc?h[ua]ff?(?:le|[aeu]ln?)|zufällig(?:er)?|Zufall|gemischt|gemixt)(?:[ -]?(?:Modus|Wiedergabe|Reihenfolge))?(?=\s|$)|\s+(?:auf|im|in|mit|per|als)\s+Zufallswiedergabe(?=\s|$)",
                OnSteam = @"\s+(?:über|auf|in|mit|bei|von|via) Steam(?=$|\s+(?:ab|an|auf|öffnen|starten|spielen)$)",
                PlayGame = new[] { @"^(?:spiel|spiele|zock|zocke)(?: mal)?(?: das)?(?: Spiel)? (.+)$" },
                PlayPlaylist = new[]
                {
                    GermanPlay + @"(?: Apple Music)? Playlist(?: namens)? (.+?)" + GermanPlayEnd,
                    GermanPlay + @"(?: Apple Music)? (.+?)[ -]Playlist" + GermanPlayEnd,
                    GermanPlay + " (.+?) (?:auf|über|in|bei|mit|von|via) Apple Music" + GermanOff,
                    @"^(?:meine |die )?(.+?)[ -]Playlist(?: (?:auf|über|in|bei|mit|von) Apple Music)? (?:abspielen|starten|spielen)$"
                }
            };
            p.Add("volume_up", "lauter|mach lauter|mach es lauter|mach die Musik lauter|Lautstärke hoch");
            p.Add("volume_down", "leiser|mach leiser|mach es leiser|mach die Musik leiser|Lautstärke runter");
            p.Add("mute_toggle", "stumm|stumm schalten|schalte stumm|Ton aus|Ton an|mach den Ton aus|mach den Ton an");
            p.Add("media_playpause", "Pause|Musik an|Musik aus|Musik pausieren|Musik weiter|spiel weiter|Musik abspielen|spiel Musik|spiele Musik|Wiedergabe stoppen");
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
                GameStarts = "start|start the game|open|launch|play".Split('|'),
                Polite = @"^please\s+|,?\s+please$",
                SetVolume = @"^(?:set )?(?:the )?volume to (\d{1,3})(?: ?%| percent)?$",
                SearchYouTube = @"^search(?: on)? YouTube for (.+)$",
                SearchWeb = @"^(?:search(?: the web| online|(?: on)? Google)? for|google|look up) (.+)$",
                Type = @"^(?:type|write)[:,]? (.+)$",
                CloseApp = new[] { @"^(?:close|quit|exit) (.+)$" },
                OpenAny = new[] { @"^(?:open|start|launch|show me)(?: the| my)? (?:game |app )?(.+?)(?: folder)?$" },
                Shuffled = @"\s+(?:(?:on|in|with)\s+)?(?:shuffled?|shuffle mode|random(?: order)?)(?=\s|$)",
                OnSteam = @"\s+(?:on|in|with|from|through|via) Steam$",
                PlayGame = new[] { @"^play(?: the)?(?: game)? (.+)$" },
                PlayPlaylist = new[]
                {
                    @"^(?:play|start|open)(?: my| the)?(?: Apple Music)? Playlist(?: called| named)? (.+?)(?: (?:on|in|with|from) Apple Music)?$",
                    @"^(?:play|start|open)(?: my| the)?(?: Apple Music)? (.+?)[ -]Playlist(?: (?:on|in|with|from) Apple Music)?$",
                    @"^(?:play|start)(?: my| the)? (.+?) (?:on|in|with|from) Apple Music$"
                }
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

            c = Playlist(t, p);
            if (c != null) return c;

            v = Match(t, p.CloseApp);
            if (v != null)
            {
                string app = apps.Find(v) ?? apps.Find(Names.Closest(v, apps.SpokenNames));
                return app == null ? null : new Command("close_app", app);
            }

            string without = Regex.Replace(t, p.OnSteam, "", RegexOptions.IgnoreCase);
            bool onSteam = without != t;
            v = Match(without, p.PlayGame);
            if (v == null && onSteam) v = Match(without, p.OpenAny);
            if (v != null)
            {
                string game = apps.FindGame(v) ?? Names.Closest(v, apps.Games, 1) ?? Names.Glued(without, p.GameStarts, apps.Games, 1);
                if (game != null) return new Command("open_app", game);
                // Claude could not start it either, so just say that it is not there.
                return onSteam ? new Command("open_app", v) : null;
            }

            v = Match(t, p.OpenAny);
            c = v == null ? null : Open(v) ?? Open(Names.Closest(v, p.Folders.Keys.Concat(Sites.Keys).Concat(apps.SpokenNames)));
            bool onlyGames = onSteam || Regex.IsMatch(without, "^(?:spiel|zock|play)", RegexOptions.IgnoreCase);
            return c ?? Open(Names.Glued(without, p.GameStarts, apps.Games, onlyGames ? 1 : 0));
        }

        static Command Playlist(string t, Phrases p)
        {
            // "Spiele, meine Sommer Playlist" and "die Playlist-Jazz"
            t = Regex.Replace(t.Replace(",", ""), @"\b(Playlists?)-(?=\w)", "$1 ", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"\bPlay[ -]?list(?:e|en|s)?\b", "Playlist", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"\bApple[ -]?Musi[ck]\b", "Apple Music", RegexOptions.IgnoreCase);
            if (Regex.IsMatch(t, @"\b(?:Spotify|YouTube)\b", RegexOptions.IgnoreCase)) return null;
            // "shuffle meine Sommer Playlist" and "spiel meine Sommer Playlist auf Shuffle"
            string plain = Regex.Replace(Regex.Replace(t, "^(?:shuffle|mische?)(?= )", L.T("play", "spiel"), RegexOptions.IgnoreCase), p.Shuffled, "", RegexOptions.IgnoreCase);
            bool shuffle = plain != t;
            string name = Match(plain, p.PlayPlaylist) ?? (shuffle ? Match(plain, p.PlayGame) : null);
            if (name == null) return null;
            if (shuffle) name = Regex.Replace(name, "^(?:meine|die|my|the) ", "", RegexOptions.IgnoreCase);
            name = name.Trim(' ', '-', '"', '„', '“', '”', '»', '«');
            return name.Length == 0 || Regex.IsMatch(name, "^(?:meine|die|eine|my|the|a|Musik|music)$", RegexOptions.IgnoreCase) ? null : new Command(shuffle ? "shuffle_playlist" : "play_playlist", name);
        }

        /// <summary>For the transcript: "öffne Juhtjuhb" is only how the German recognizer spells YouTube.</summary>
        public static string Spell(string text)
        {
            foreach (string pair in "Jutjub=YouTube|Juhtjuhb=YouTube|Diskord=Discord|Stiem=Steam|Spottifei=Spotify".Split('|'))
                text = Regex.Replace(text, @"\b" + pair.Split('=')[0] + @"\b", pair.Split('=')[1], RegexOptions.IgnoreCase);
            return text;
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

        static string Match(string text, params string[] patterns)
        {
            return patterns.Select(p => Regex.Match(text, p, RegexOptions.IgnoreCase))
                .Where(m => m.Success).Select(m => m.Groups[1].Value.Trim()).FirstOrDefault();
        }
    }
}
