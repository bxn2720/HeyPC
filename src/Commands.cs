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
        /// Presses Enter in the Claude app or Discord after HeyPC filled something in. Not in Types on purpose: only the user can say it,
        /// Claude cannot ask for it.
        /// </summary>
        public const string Send = "send";

        /// <summary>Questions HeyPC answers itself, on the card below the waves. Claude has no need for them.</summary>
        public const string Calculate = "calculate", Translate = "translate", Person = "person", Fact = "fact", Forecast = "weather", Pc = "pc_info";

        /// <summary>A website by its name, for HeyPC to find.</summary>
        public const string Site = "open_site";

        public string Type;
        public string Value;
        /// <summary>For music: "Spotify", "Apple Music" or "" when none was named.</summary>
        public string App;
        /// <summary>For a question about a person: all that was said, in case nobody by that name is found.</summary>
        public string Said = "";

        public Command(string type, string value = "", string app = "")
        {
            Type = type;
            Value = value ?? "";
            App = app ?? "";
        }

        /// <summary>For Claude, which has only one value: "Party on Spotify".</summary>
        public static Command FromClaude(string type, string value)
        {
            Match m = Regex.Match(value ?? "", "^(.*?) ?\\bon (Spotify|Apple Music)$", RegexOptions.IgnoreCase);
            return IsMusic(type) && m.Success ? new Command(type, m.Groups[1].Value, m.Groups[2].Value) : new Command(type, value);
        }

        static bool IsMusic(string type)
        {
            return type == "play_song" || type == "play_playlist" || type == "shuffle_playlist" || type == "media_play" || type.StartsWith("shuffle_o");
        }

        public bool PlaysMusic
        {
            get { return IsMusic(Type); }
        }

        public static readonly string[] Types =
        {
            "open_app", "close_app", "open_folder", "open_url", "web_search", "youtube_search",
            "volume_up", "volume_down", "volume_set", "mute_toggle",
            "media_pause", "media_play", "media_playpause", "media_next", "media_prev", "shuffle_on", "shuffle_off",
            "play_song", "play_playlist", "shuffle_playlist", "discord_message", "type_text", "screenshot", "show_desktop", "lock_pc", "tell_time", "tell_date",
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
            get { return CanContinue || IsText || IsQuestion || Type == Site; }
        }

        public bool IsQuestion
        {
            get { return Type == Calculate || Type == Translate || Type == Person || Type == Fact || Type == Forecast || Type == Pc; }
        }

        /// <summary>"und" may belong to the name or begin the next command.</summary>
        public bool CanContinue
        {
            get { return Type == "web_search" || Type == "youtube_search" || Type == "play_song" || Type == "play_playlist" || Type == "shuffle_playlist"; }
        }

        /// <summary>Everything after it is text to write.</summary>
        public bool IsText
        {
            get { return Type == "type_text" || Type == "discord_message"; }
        }

        public override string ToString()
        {
            return Type + (Value.Length == 0 ? "" : ": " + Value) + (App.Length == 0 ? "" : " @" + App);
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
        public string Polite, SetVolume, SearchYouTube, SearchWeb, Type, OnSteam, Shuffled, PlaySong, NoSong, Next, OpenOrClose, Fillers, OpenBoth, CloseBoth, SearchForSongs;
        public string[] CloseApp, OpenAny, PlayGame, PlayPlaylist, Pause, Continue, ShuffleOn, ShuffleOff, Discord, DiscordChat;

        void Add(string type, string phrases, string value = "")
        {
            foreach (var p in phrases.Split('|')) Fixed[p] = new Command(type, value);
        }

        public static readonly Phrases German = MakeGerman();
        public static readonly Phrases English = MakeEnglish();

        public static Phrases Current
        {
            get { return L.German ? German : English; }
        }

        const string GermanPlay = @"^(?:spiel|spiele|starte|start|öffne|mach|mache|hör|höre)(?: mir)?(?: mal)?(?: bitte)?(?: mein\w*| die| eine| den| das| the)?";
        // "ab" is short and often misheard.
        const string GermanOff = "(?: (?:ab|an|auf|ap|app|up|gab|hab|aber))?$";
        const string GermanPlayEnd = "(?: (?:auf|über|in|bei|mit|von|via) Apple Music)?" + GermanOff;

        // What can be paused. The parser reads from it whether music or a video is meant.
        const string GermanMedia = @"(?:(?:die|das|den|der|dieses|diesen|mein\w*) )?(Musik|Lied|Song|Video|YouTube|YouTube[ -]?Video|Film|Folge|Serie|Clip|Stream|Wiedergabe|Spotify|Apple Music|Netflix|Twitch)(?: (?:auf|bei|in|von) (?:YouTube|Spotify|Apple Music|Netflix|Twitch))?";
        const string GermanSoon = "(?: (?:mal|bitte|jetzt|kurz|eben|sofort))*";
        const string GermanShuffle = @"(?:Sc?h[ua]ff?(?:le|[aeu]ln?)|Zufallswiedergabe|Zufallsmodus)(?:[ -]?Modus)?";
        const string GermanTell = @"^(?:schreib(?:e|t)?|schick(?:e|t)?|send(?:e|et)?|sag(?:e|t)?)(?: mal| bitte)*";
        const string GermanMessage = "(?: (?:eine |die |ne )?(?:Nachricht|Message))?";

        static Phrases MakeGerman()
        {
            var p = new Phrases
            {
                Open = new[] { "öffne", "starte" },
                Close = new[] { "schließe", "beende" },
                OpenArticles = new[] { "den", "die", "das", "den Ordner" },
                CloseArticles = new[] { "den", "die", "das" },
                Volume = new[] { "Lautstärke auf", "stelle die Lautstärke auf" },
                FreeText = new[] { "welche", "wie viele", "wie hoch ist", "wie groß ist", "wie wird das Wetter", "regnet es", "wer hat", "zeig mir", "rufe", "geh auf", "warum", "erstelle", "was ist", "wie viel ist", "was sind", "was heißt", "wie sagt man", "übersetze", "wann ist", "wann wurde", "wann hat", "wie alt ist", "wer ist", "wer war", "suche nach", "suche im Internet nach", "suche auf Google nach", "suche auf YouTube nach", "schreibe", "spiele" },
                Percent = "Prozent",
                GameStarts = "start|starte|starter|starze|statte|startet|starte das Spiel|öffne|öffne das Spiel|spiel|spiele|spiel das Spiel|zocke".Split('|'),
                Polite = @"^bitte\s+|\s+bitte$",
                SetVolume = @"^(?:stell(?:e)? die )?Lautstärke auf (\d{1,3})(?: ?%| Prozent)?$",
                SearchYouTube = @"^such(?:e)?(?: mal)?(?: (?:auf|bei|in))? YouTube nach (.+)$",
                SearchWeb = @"^(?:such(?:e)?(?: mal)?(?: im Internet| im Web| (?:auf|bei|in) Google)? nach|google(?: mal)?(?: nach)?) (.+)$",
                // "schreib mir einen Brief" is for Claude, and so is "schreibe eine E-Mail an ..."
                Type = @"^(?:schreib(?:e)?|tipp(?:e)?)[:,]? (?!(?:mir|uns) |(?:eine?n?|ne|nen) (?:\p{L}+ )?(?:Brief|Text|E-?Mail|Mail|Nachricht|Gedicht|Geschichte|Liste|Aufsatz|Bewerbung|Datei|Skript|Programm)\b)(.+)$",
                CloseApp = new[] { @"^(?:schließ(?:e)?|beende) (.+)$", @"^mach(?:e)? (.+) zu$" },
                OpenAny = new[] { @"^(?:öffne|öffnet|starte|startet|start|zeig(?:e)?(?: mir)?)(?: mal)?(?: den| die| das| meine| meinen| the)? (?:Ordner |Spiel |App )?(.+?)(?:[ -]Ordner)?$", @"^mach(?:e)? (.+) auf$", @"^(.+) (?:öffnen|starten|spielen)$" },
                Shuffled = @"\s+(?:(?:auf|im|in|mit|per|als|und)\s+)?(?:Sc?h[ua]ff?(?:le|[aeu]ln?)|zufällig(?:er)?|Zufall|gemischt|gemixt)(?:[ -]?(?:Modus|Wiedergabe|Reihenfolge))?(?=\s|$)|\s+(?:auf|im|in|mit|per|als)\s+Zufallswiedergabe(?=\s|$)",
                OnSteam = @"\s+(?:über|auf|in|mit|bei|von|via) Steam(?=$|\s+(?:ab|an|auf|öffnen|starten|spielen)$)",
                PlayGame = new[] { @"^(?:spiel|spiele|zock|zocke)(?: mal)?(?: das)?(?: Spiel)? (.+)$" },
                PlaySong = @"^(?:spiel|spiele|spielt|hör|höre|starte|mach|mache)(?: mir)?(?: mal)?(?: bitte)?(?: (?:das |den |ein |einen )?(?:Lied|Song|Titel|Track)(?: namens)?)?(?: (.+?))(?: (?:ab|an|auf|gab))?$",
                NoSong = @"^(?:was|etwas|ein|eine|einen|irgend\w*|mit|ohne|doch|nicht|noch|so|das|die|den|es|sie|ihn|Musik|Spiel)$|^(?:was|etwas|ein|eine|einen|irgend\w*|mit|ohne|doch|nicht|noch|so)(?= )",
                SearchForSongs = @"^(?:(?:etwas|was|Musik|Lieder|Songs|ein Lied|einen Song|die Lieder|die Songs) )?von (?=.)",
                Pause = new[]
                {
                    "^(?:pausier(?:e|en|t|st)?|paus|pause|stopp?|stoppe|unterbrich)" + GermanSoon + " " + GermanMedia + GermanSoon + "(?: an)?$",
                    "^(?:halt|halte|hält)" + GermanSoon + " " + GermanMedia + GermanSoon + " an$",
                    "^(?:mach|mache|schalt|schalte)" + GermanSoon + " (?:(?:die|das|den|mein\\w*) )?(Musik|Lied|Song|Video|Film|Wiedergabe)" + GermanSoon + " (?:aus|ab|auf Pause)$",
                    "^" + GermanMedia + GermanSoon + " (?:pausieren|pause|stoppen|anhalten|aus|auf Pause)$",
                    "^()(?:stopp?|stoppe|pausier|pausiere|pausieren)" + GermanSoon + "$"
                },
                Continue = new[]
                {
                    "^(?:spiel|spiele|mach|mache|lass|setz|setze|führ|führe)" + GermanSoon + " " + GermanMedia + GermanSoon + " (?:weiter|fort|wieder an|weiterlaufen|weiterspielen)(?: ab)?$",
                    "^" + GermanMedia + GermanSoon + " (?:weiter|fortsetzen|weiterspielen|wieder an|weiter abspielen)$",
                    "^(?:mach|mache|schalt|schalte|spiel|spiele)" + GermanSoon + " (?:(?:die|das|den) )?(Musik|Video|Film|Spotify|Apple Music)" + GermanSoon + "(?: (?:an|ab|ein))?$",
                    "^(?:mach|mache|spiel|spiele)?" + GermanSoon + "()(?:^| )(?:weiter|weiterspielen|fortsetzen)$"
                },
                ShuffleOn = new[] { "^(?:(?:mach|mache|schalt|schalte|stell|stelle|aktiviere?) )?(?:(?:den|die|das) )?" + GermanShuffle + "(?: (?:an|ein|aktivieren|anmachen|einschalten))?$" },
                ShuffleOff = new[] { "^(?:(?:mach|mache|schalt|schalte|stell|stelle|deaktiviere?) )?(?:(?:den|die|das) )?" + GermanShuffle + " (?:aus|ab|deaktivieren|ausmachen|ausschalten)$" },
                Discord = new[]
                {
                    GermanTell + GermanMessage + "(?: an)?(?: den| dem| der| die)? (?<to>.+?),?" + GermanMessage + ",? (?:auf|über|in|bei|via|per|mit|an) Discord" + GermanMessage + "(?:[,:]? (?<that>dass|das)(?= ich | wir | es ))?[,:]? (?<text>.+)$",
                },
                DiscordChat = new[]
                {
                    GermanTell + GermanMessage + "(?: an)? (.+?)" + GermanMessage + " (?:auf|über|in|bei|via) Discord" + GermanMessage + "$",
                    "^(?:öffne|zeig|zeige)(?: mir)? (?:den |die )?(?:Discord[ -]?)?(?:Chat|DMs?|Unterhaltung) (?:mit|von) (.+?) (?:auf|über|in|bei|via) Discord$",
                    "^(?:öffne|zeig|zeige)(?: mir)? (?:den )?Discord[ -]?Chat (?:mit|von) (.+)$"
                },
                Next = @",?\s+(?:und|and)\s+(?:(?:dann|danach|anschließend|außerdem)\s+)?|,?\s+(?:dann|danach|anschließend)\s+|,\s+",
                OpenOrClose = "^(?:öffne|öffnet|starte|startet|start|zeig|zeige|schließ|schließe|beende)(?= )",
                Fillers = @"^(?:(?:dann|danach|noch|auch|mir|mal|bitte|den|die|das|dein\w*|mein\w*)\s+)+",
                OpenBoth = @"^(?:mach(?:e)? )?(.+ und .+?) (?:auf|öffnen|starten)$",
                CloseBoth = @"^(?:mach(?:e)? )?(.+ und .+?) (?:zu|schließen|beenden)$",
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
            p.Add("media_pause", "Pause|pausieren|mach Pause|Wiedergabe stoppen");
            p.Add("media_pause", "Musik aus|Musik pausieren|Musik stoppen|pausiere die Musik|stoppe die Musik|halte die Musik an|mach die Musik aus|Pause die Musik", "music");
            p.Add("media_pause", "pausiere das Video|Video pausieren|halte das Video an|stoppe das Video", "video");
            p.Add("media_play", "weiter|spiel weiter|weiterspielen");
            p.Add("media_play", "Musik an|Musik weiter|Musik abspielen|spiel Musik|spiele Musik|mach die Musik an|mach die Musik weiter", "music");
            p.Add("media_play", "Video weiter|spiel das Video weiter|mach das Video weiter", "video");
            p.Add("media_next", "nächstes Lied|nächster Song|nächster Titel|überspringen|Lied überspringen|spiel das nächste Lied");
            p.Add("media_prev", "vorheriges Lied|letztes Lied|vorheriger Song|vorheriger Titel|spiel das letzte Lied");
            p.Add("shuffle_on", "Shuffle an|Zufallswiedergabe an");
            p.Add("shuffle_off", "Shuffle aus|Zufallswiedergabe aus");
            p.Add("screenshot", "Screenshot|mach einen Screenshot|mache einen Screenshot|Bildschirmfoto|mach ein Bildschirmfoto");
            p.Add("show_desktop", "zeig den Desktop|zeige den Desktop|minimiere alles|alles minimieren|alle Fenster minimieren");
            p.Add("lock_pc", "sperre den PC|sperr den PC|PC sperren|sperre den Computer|Computer sperren|Bildschirm sperren");
            p.Add("tell_time", "wie spät ist es|wie viel Uhr ist es|Uhrzeit|sag mir die Uhrzeit");
            p.Add("tell_date", "welcher Tag ist heute|welches Datum ist heute|welches Datum haben wir|den wievielten haben wir heute");
            p.Add("shutdown", "fahr den PC herunter|fahre den PC herunter|PC herunterfahren|Computer herunterfahren|fahre den Computer herunter");
            p.Add("restart", "starte den PC neu|PC neu starten|Computer neu starten|starte den Computer neu");
            p.Add(Command.Send, "absenden|abschicken|schick es ab|sende es ab|schick die Nachricht ab|Nachricht absenden");
            foreach (var f in "Downloads=Downloads|Dokumente=Documents|Bilder=Pictures|Musik=Music|Videos=Videos|Desktop=Desktop".Split('|'))
                p.Folders[f.Split('=')[0]] = f.Split('=')[1];
            return p;
        }

        const string EnglishMedia = @"(?:(?:the|this|my) )?(music|song|track|video|YouTube|YouTube video|movie|film|show|episode|clip|stream|playback|Spotify|Apple Music|Netflix|Twitch)(?: (?:on|in) (?:YouTube|Spotify|Apple Music|Netflix|Twitch))?";
        const string EnglishTell = "^(?:write|send|message|text|tell)";
        const string EnglishMessage = "(?: (?:a |the )?message)?";

        static Phrases MakeEnglish()
        {
            var p = new Phrases
            {
                Open = new[] { "open", "start" },
                Close = new[] { "close", "quit" },
                OpenArticles = new[] { "the", "my" },
                CloseArticles = new[] { "the" },
                Volume = new[] { "volume to", "set the volume to" },
                FreeText = new[] { "which", "how many", "how high is", "how big is", "what is the weather", "is it raining", "who invented", "show me", "go to", "why", "create", "what is", "how much is", "how do you say", "translate", "when was", "when did", "how old is", "who is", "who was", "search for", "search the web for", "search Google for", "search YouTube for", "type", "play" },
                Percent = "percent",
                GameStarts = "start|start the game|open|launch|play".Split('|'),
                Polite = @"^please\s+|,?\s+please$",
                SetVolume = @"^(?:set )?(?:the )?volume to (\d{1,3})(?: ?%| percent)?$",
                SearchYouTube = @"^search(?: on)? YouTube for (.+)$",
                SearchWeb = @"^(?:search(?: the web| online|(?: on)? Google)? for|google|look up) (.+)$",
                Type = @"^(?:type|write)[:,]? (?!me |us |an? (?:\w+ )?(?:letter|text|e-?mail|message|poem|story|list|essay|file|script|program)\b)(.+)$",
                CloseApp = new[] { @"^(?:close|quit|exit) (.+)$" },
                OpenAny = new[] { @"^(?:open|start|launch|show me)(?: the| my)? (?:game |app )?(.+?)(?: folder)?$" },
                Shuffled = @"\s+(?:(?:on|in|with)\s+)?(?:shuffled?|shuffle mode|random(?: order)?)(?=\s|$)",
                OnSteam = @"\s+(?:on|in|with|from|through|via) Steam$",
                PlayGame = new[] { @"^play(?: the)?(?: game)? (.+)$" },
                PlaySong = @"^(?:play|start|put on)(?: me)?(?: (?:the |a )?(?:song|track)(?: called)?)? (.+)$",
                NoSong = "^(?:it|that|this|me|something|anything|a|an|some|with|the|music|game)$|^(?:something|anything|a|an|some|with)(?= )",
                SearchForSongs = "^(?:(?:something|music|songs|a song|some music) )?by (?=.)",
                Pause = new[] { "^(?:pause|stop|halt) " + EnglishMedia + "$", "^turn off (?:the )?(music|video)$|^turn (?:the )?(?:music|video) off$", "^()(?:stop|pause) (?:it|that|this|playing)$" },
                Continue = new[] { "^(?:resume|continue|unpause|keep playing) " + EnglishMedia + "$", "^(?:play|start|turn on) (?:the )?(music|video|movie|Spotify|Apple Music)(?: again)?$", "^()(?:resume|continue|keep playing|play on)$" },
                ShuffleOn = new[] { "^(?:turn on |switch on )?shuffle(?: mode)?(?: on)?$", "^turn shuffle on$" },
                ShuffleOff = new[] { "^(?:turn off |switch off )shuffle(?: mode)?$", "^(?:turn )?shuffle(?: mode)? off$" },
                Discord = new[] { EnglishTell + EnglishMessage + "(?: to)? (?<to>.+?),? (?:on|in|via|over|through) Discord" + EnglishMessage + "(?:[,:]? (?:that|saying))?[,:]? (?<text>.+)$" },
                DiscordChat = new[] { EnglishTell + EnglishMessage + "(?: to)? (.+?)" + EnglishMessage + " (?:on|in|via|over) Discord$", "^(?:open|show)(?: me)? (?:the |my )?(?:Discord )?chat with (.+?) (?:on|in) Discord$", "^(?:open|show)(?: me)? (?:the |my )?Discord chat with (.+)$" },
                Next = @",?\s+(?:and|und)\s+(?:(?:then|after that)\s+)?|,?\s+then\s+|,\s+",
                OpenOrClose = "^(?:open|start|launch|close|quit|exit)(?= )",
                Fillers = @"^(?:(?:then|also|please|the|my|your)\s+)+",
                OpenBoth = @"^open (?:up )?(.+ and .+)$",
                CloseBoth = @"^close (?:down )?(.+ and .+)$",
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
            p.Add("media_pause", "pause|pause it");
            p.Add("media_pause", "pause the music|stop the music|music off", "music");
            p.Add("media_pause", "pause the video|stop the video", "video");
            p.Add("media_play", "resume|continue|keep playing");
            p.Add("media_play", "play music|resume the music|play the music", "music");
            p.Add("media_play", "resume the video|continue the video", "video");
            p.Add("shuffle_on", "shuffle on|turn on shuffle");
            p.Add("shuffle_off", "shuffle off|turn off shuffle");
            p.Add("media_next", "next song|next track|skip this song");
            p.Add("media_prev", "previous song|previous track");
            p.Add("screenshot", "screenshot|take a screenshot");
            p.Add("show_desktop", "show the desktop|show desktop|minimize everything|minimize all windows");
            p.Add("lock_pc", "lock the computer|lock my computer|lock the PC|lock the screen");
            p.Add("tell_time", "what time is it|what's the time|tell me the time");
            p.Add("tell_date", "what day is it|what's the date|what's the date today");
            p.Add("shutdown", "shut down the computer|shut down the PC|turn off the computer");
            p.Add("restart", "restart the computer|restart the PC|reboot the computer");
            p.Add(Command.Send, "send it|send that|submit it|send the message");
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

        static string Clean(string text)
        {
            string t = Regex.Replace(text ?? "", @"\s+", " ").Replace('’', '\'').Trim().TrimEnd('.', '!', '?', ',').Trim();
            t = Regex.Replace(t, Phrases.Current.Polite, "", RegexOptions.IgnoreCase);
            // "Spielwas von ...", "öffnes Spotify": Whisper runs short words together.
            t = Regex.Replace(t, @"^(spiele?)(was|mal|mir|die|das|meine)\b", "$1 $2", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"\böffnes\b", "öffne", RegexOptions.IgnoreCase);
            // "Starter Portal über Steam", "Fasses 2x2"
            if (L.German)
            {
                t = Regex.Replace(t, @"^(?:starter|startest|starten|startete|starrte|stadte|statte|starze|starke)(?= \S)", "starte", RegexOptions.IgnoreCase);
                // The end of "Claude" swallows the beginning of "öffne".
                t = Regex.Replace(t, @"^(?:[öoeä]?f+ne[nrt]?|[öoeä]?f+-?n[ie]s[sh]?|öffnen Sie)(?= \S)", "öffne", RegexOptions.IgnoreCase);
                // "Claude, mach" sounds like "Claude macht".
                t = Regex.Replace(t, @"^macht(?= .+ (?:lauter|leiser|an|aus|auf|zu|stumm|weiter)$)", "mach", RegexOptions.IgnoreCase);
                t = Regex.Replace(t, @"^(?:stadte|statte|starze|starte)(?=\p{L}{4,}(?: |$))", "starte ", RegexOptions.IgnoreCase);
                t = Regex.Replace(t, @"^wie altes(?= \p{Lu})", "wie alt ist");
                // "Claude, wann wurde" can end up as "Claudem wurde".
                t = Regex.Replace(t, @"^e?[mn] (?=wurde |ist )", "");
                t = Regex.Replace(t, @"^(?:ruft|rufe)(?= )", "ruf", RegexOptions.IgnoreCase);
                t = Regex.Replace(t, @"^(zeig|schreib|öffne)t(?= )", "$1", RegexOptions.IgnoreCase);
                t = Regex.Replace(t, @"^(regnet|schneit)['’]?s(?= |$)", "$1 es", RegexOptions.IgnoreCase);
                t = Regex.Replace(t, @"^(?:fass?es|wass?es|was es|wase|was i|was i'?s)(?= [\d√])", "was ist", RegexOptions.IgnoreCase);
            }
            t = Regex.Replace(t, @"\bDis[ck]or[dt]\b", "Discord", RegexOptions.IgnoreCase);
            // "schreibe Alex auf Discord. Bin gleich da"
            return Regex.Replace(t, @"(?<=\bDiscord)\.(?= )", ":", RegexOptions.IgnoreCase);
        }

        /// <summary>One or more commands: "öffne Spotify und Discord". Null when a part of it is no built-in command.</summary>
        public List<Command> ParseAll(string text)
        {
            List<Command> all = ParseParts(text);
            if (all != null) return all;
            // Just "Spotify" opens it.
            string t = Clean(text);
            Command open = apps.SpokenNames.Concat(Sites.Keys).Any(n => Names.Same(n, t)) ? Open(t) : null;
            return open == null ? null : new List<Command> { open };
        }

        List<Command> ParseParts(string text)
        {
            Phrases p = Phrases.Current;
            string t = Clean(text);
            Command whole = Parse(t);
            if (whole != null && !whole.CanContinue) return new List<Command> { whole };

            List<Command> parts = Split(t, p, whole != null);
            if (parts == null && whole == null)
            {
                // "mach Spotify und Discord zu", "Spotify und Discord öffnen"
                string both = Match(t, p.OpenBoth);
                if (both != null) parts = Split(p.Open[0] + " " + both, p, false);
                both = parts == null ? Match(t, p.CloseBoth) : null;
                if (both != null) parts = Split(p.Close[0] + " " + both, p, false);
            }

            return parts ?? (whole == null ? null : new List<Command> { whole });
        }

        /// <param name="strict">It is already one command, so the rest has to be a clear one: "spiel Katz und Maus" is a song.</param>
        List<Command> Split(string t, Phrases p, bool strict)
        {
            foreach (Match m in Regex.Matches(t, p.Next, RegexOptions.IgnoreCase))
            {
                string left = t.Substring(0, m.Index), right = t.Substring(m.Index + m.Length);
                Command head = Parse(left);
                if (head == null || head.IsText || right.Length == 0) continue;
                if (strict && !right.Contains(" ")) continue;
                List<Command> rest = ParseParts(right);
                Match verb = Regex.Match(left, p.OpenOrClose, RegexOptions.IgnoreCase);
                if (rest == null && !strict && verb.Success)
                {
                    // "öffne Spotify und (deiner) Discord"
                    rest = ParseParts(verb.Value + " " + Regex.Replace(right, p.Fillers, "", RegexOptions.IgnoreCase));
                }
                if (rest == null) continue;
                // "öffne Spotify und spiel Jazz" means Spotify.
                if (head.Type == "open_app" && (head.Value == "Spotify" || head.Value == "Apple Music"))
                    foreach (Command c in rest.Where(c => c.PlaysMusic && c.App.Length == 0)) c.App = head.Value;
                rest.Insert(0, head);
                return rest;
            }
            return null;
        }

        /// <summary>Returns null when no built-in command matches.</summary>
        public Command Parse(string text)
        {
            Phrases p = Phrases.Current;
            string t = Clean(text);
            if (t.Length == 0) return null;

            Command c;
            if (p.Fixed.TryGetValue(t, out c)) return new Command(c.Type, c.Value);
            string v = Translator.Read(t);
            if (v != null) return new Command(Command.Translate, v);
            if (Calculator.Read(t) != null) return new Command(Command.Calculate, t);
            v = PcInfo.Read(t);
            if (v != null) return new Command(Command.Pc, v) { Said = t };
            v = Weather.Read(t);
            if (v != null) return new Command(Command.Forecast, v) { Said = t };
            v = Facts.Read(t);
            if (v != null && !v.StartsWith("what |")) return new Command(Command.Fact, v) { Said = t };
            string person = People.Read(t);
            if (person != null) return new Command(Command.Person, person) { Said = t };
            if (v != null) return new Command(Command.Fact, v) { Said = t };
            c = Message(t, p) ?? Music(t, p);
            if (c != null) return c;
            v = Website.Read(t);
            if (v != null) return Open(v) ?? new Command(Command.Site, v);

            v = Match(t, p.SetVolume);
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
                string app = apps.Find(v) ?? apps.Find(Names.Closest(v, apps.SpokenNames));
                return app == null ? null : new Command("close_app", app);
            }

            string without = Regex.Replace(t, p.OnSteam, "", RegexOptions.IgnoreCase);
            bool onSteam = without != t;
            var spokenGames = apps.Games.Concat(apps.ShortGames.Keys);
            v = Match(without, p.PlayGame);
            if (v == null && onSteam) v = Match(without, p.OpenAny);
            if (v != null)
            {
                string game = apps.FindGame(v) ?? apps.ClosestGame(v, 1) ?? apps.FindGame(Names.Glued(without, p.GameStarts, spokenGames, 1));
                if (game != null) return new Command("open_app", game);
                // Claude could not start it either, so just say that it is not there.
                return onSteam ? new Command("open_app", v) : Song(t, p, "");
            }

            v = Match(t, p.OpenAny);
            c = v == null ? null : Open(v) ?? Open(Names.Closest(v, p.Folders.Keys.Concat(Sites.Keys).Concat(apps.SpokenNames)));
            bool onlyGames = onSteam || Regex.IsMatch(without, "^(?:spiel|zock|play)", RegexOptions.IgnoreCase);
            return c ?? Open(Names.Glued(without, p.GameStarts, spokenGames, onlyGames ? 1 : 0));
        }

        static Command Message(string t, Phrases p)
        {
            foreach (string pattern in p.Discord)
            {
                Match m = Regex.Match(t, pattern, RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                string text = m.Groups["text"].Value.Trim();
                if (m.Groups["that"].Success) text = MainClause(text);
                return new Command("discord_message", m.Groups["to"].Value.Trim() + " | " + char.ToUpper(text[0]) + text.Substring(1));
            }
            // "auf Discord an Max: Hallo" and "auf Discord Max Hallo"
            Match other = Regex.Match(t, @"^\w+(?: mal| bitte)?(?: (?:eine |a )?(?:Nachricht|Message))?( (?:auf|über|bei|in|on|via) Discord)(?: (?:eine |a )?(?:Nachricht|Message))?(?: (?:an|to))? ([^\s,:]+)[,:]? (.+)$", RegexOptions.IgnoreCase);
            if (other.Success && Regex.IsMatch(t, L.T("^(?:write|send|message|text|tell) ", "^(?:schreib|schick|send|sag)"), RegexOptions.IgnoreCase))
                return Message(L.T("write ", "schreibe ") + other.Groups[2].Value + other.Groups[1].Value + ": " + other.Groups[3].Value, p);
            string chat = Match(t, p.DiscordChat);
            return chat == null ? null : new Command("discord_message", chat);
        }

        /// <summary>"ich später komme" (after "dass") becomes "ich komme später".</summary>
        static string MainClause(string text)
        {
            string[] w = text.Split(' ');
            return w.Length < 3 || text.Contains(",") ? text : w[0] + " " + w[w.Length - 1] + " " + string.Join(" ", w.Skip(1).Take(w.Length - 2));
        }

        static Command Music(string t, Phrases p)
        {
            // "Spiele, meine Sommer Playlist" and "die Playlist-Jazz"
            t = Regex.Replace(t, @"^(\w+),(?= )", "$1");
            t = Regex.Replace(t, @"\b(Playlists?)-(?=\w)", "$1 ", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"player[ -]?list(?:e|en|s)?\b", "playlist", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"\bPlay[ -]?list(?:e|en|s)?\b", "Playlist", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"(?<=\w{3})playlist(?:e|en|s)?\b", " Playlist", RegexOptions.IgnoreCase); // "Sommerplaylist"
            t = Regex.Replace(t, @"\bApple[ -]?Musi[ck]\b", "Apple Music", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"\bSpot[iy]f(?:y|ie|i|ei)\b", "Spotify", RegexOptions.IgnoreCase);

            string kind = Match(t, p.Pause);
            if (kind != null) return new Command("media_pause", Kind(kind));
            Command c = Continue(t, p, "");
            if (c != null) return c;

            // "auf Spotify" can be anywhere in the sentence.
            Match on = Regex.Match(t, @",? (?:auf|über|in|bei|mit|von|via|on|from|through|with) (Spotify|Apple Music)\b", RegexOptions.IgnoreCase);
            string app = !on.Success ? "" : on.Groups[1].Value.StartsWith("S", StringComparison.OrdinalIgnoreCase) ? "Spotify" : "Apple Music";
            if (on.Success) t = t.Remove(on.Index, on.Length);
            // "spiel meine Apple Music Playlist Sommer auf Apple Music ab"
            Match inside = Regex.Match(t, @"\b(Spotify|Apple Music) (?=Playlist\b)", RegexOptions.IgnoreCase);
            if (inside.Success)
            {
                t = t.Remove(inside.Index, inside.Length);
                if (app.Length == 0) app = inside.Groups[1].Value.StartsWith("S", StringComparison.OrdinalIgnoreCase) ? "Spotify" : "Apple Music";
            }
            if (Match(t, p.ShuffleOff) != null) return new Command("shuffle_off", "", app);
            if (Match(t, p.ShuffleOn) != null) return new Command("shuffle_on", "", app);
            Match youTube = Regex.Match(t, @" (?:auf|bei|in|über|on) YouTube\b", RegexOptions.IgnoreCase);
            if (youTube.Success)
            {
                c = Song(t.Remove(youTube.Index, youTube.Length), p, "");
                return c == null ? null : new Command("youtube_search", c.Value);
            }
            c = Playlist(t, p, app);
            if (c != null) return c;
            if (on.Success) c = Continue(t, p, app) ?? Song(t, p, app);
            return c ?? (Regex.IsMatch(t, p.Next, RegexOptions.IgnoreCase) ? null : AnyPlaylist(t, app));
        }

        static Command Continue(string t, Phrases p, string app)
        {
            Command c;
            if (app.Length > 0 && p.Fixed.TryGetValue(t, out c) && c.Type == "media_play") return new Command("media_play", "", app);
            string kind = Match(t, p.Continue);
            if (kind == null) return null;
            kind = Kind(kind);
            return kind == "Spotify" || kind == "Apple Music" ? new Command("media_play", "", kind) : new Command("media_play", app.Length > 0 ? "" : kind, app);
        }

        /// <summary>What Media.Choose needs: "music", "video", an app or "".</summary>
        static string Kind(string word)
        {
            string w = word.ToLowerInvariant();
            return w == "" || w == "wiedergabe" || w == "playback" ? "" : w == "spotify" ? "Spotify" : w == "apple music" ? "Apple Music"
                : Regex.IsMatch(w, "^(?:musik|music|lied|song|track)$") ? "music" : "video";
        }

        static Command Song(string t, Phrases p, string app)
        {
            string plain = Regex.Replace(t, p.Shuffled, "", RegexOptions.IgnoreCase);
            string name = Match(plain, p.PlaySong);
            if (name == null) return null;
            name = Regex.Replace(name, p.SearchForSongs, "", RegexOptions.IgnoreCase).Trim(' ', '-', '"', '„', '“', '”', '»', '«');
            return name.Length < 2 || Regex.IsMatch(name, p.NoSong + @"|\bPlaylists?\b", RegexOptions.IgnoreCase) ? null : new Command(plain == t ? "play_song" : "shuffle_playlist", name, app);
        }

        /// <summary>
        /// A sentence about a playlist that fits no pattern, such as "ich spier meine Sommer Playlist ab" or "kannst du die
        /// Playlist Sommer von mir abspielen". What is left without all the usual words is the name.
        /// </summary>
        static Command AnyPlaylist(string t, string app)
        {
            if (!Regex.IsMatch(t, @"\bPlaylist\b", RegexOptions.IgnoreCase) || t.Split(' ').Length > 14) return null;
            if (Regex.IsMatch(t, L.T(@"\b(?:what|which|how|why|create|make|delete|remove|add|rename|show|list)\b", @"\b(?:was|welche\w*|wie|warum|erstell\w*|lösch\w*|entfern\w*|füg\w*|hinzu\w*|umbenenn\w*|nenn\w*|zeig\w*|neue?)\b"), RegexOptions.IgnoreCase)) return null;
            string plain = Regex.Replace(t, L.T(@"\b(?:shuffled?|shuffle mode|random)\b", @"\b(?:Sc?h[ua]ff?(?:le|[aeu]ln?)|zufällig|gemischt|Zufallswiedergabe)\b"), "", RegexOptions.IgnoreCase);
            bool shuffle = plain != t;
            string name = Regex.Replace(plain, L.T(@"\b(?:Playlist|Apple Music|Spotify|play|start|put|listen|to|can|could|you|please|I|want|would|like|my|the|a|on|in|from|with|for|me|called|named|now)\b",
                @"\b(?:Playlist|Apple Music|Spotify|spie\w*|abspielen|abzuspielen|starte\w*|kannst|könntest|du|ich|will|möchte|bitte|mal|mein\w*|die|der|das|eine|von|auf|über|in|bei|mit|mir|ab|an|hören|jetzt|namens|und|im|Modus)\b"), " ", RegexOptions.IgnoreCase);
            name = Regex.Replace(name, @"[,.\s]+", " ").Trim(' ', '-', '"', '„', '“');
            bool play = shuffle || app.Length > 0 || Regex.IsMatch(t, L.T(@"\b(?:play|start|listen)\b", @"\b(?:spie\w*|abspielen|starte\w*|hören)\b"), RegexOptions.IgnoreCase);
            return !play || name.Length < 2 || name.Split(' ').Length > 5 ? null : new Command(shuffle ? "shuffle_playlist" : "play_playlist", name, app);
        }

        static Command Playlist(string t, Phrases p, string app)
        {
            // "shuffle meine Sommer Playlist" and "spiel meine Sommer Playlist auf Shuffle"
            string plain = Regex.Replace(Regex.Replace(t, "^(?:shuffle|mische?)(?= )", L.T("play", "spiel"), RegexOptions.IgnoreCase), p.Shuffled, "", RegexOptions.IgnoreCase);
            bool shuffle = plain != t;
            string name = Match(plain, p.PlayPlaylist) ?? (shuffle ? Match(plain, p.PlayGame) : null);
            // "kannst du meine Sommer Playlist auf Shuffle abspielen" is for AnyPlaylist
            if (name == null || Regex.IsMatch(name, L.T("^(?:can|could|I|please|you) ", "^(?:kannst|könntest|ich|du|bitte) "), RegexOptions.IgnoreCase)) return null;
            if (shuffle) name = Regex.Replace(name, "^(?:meine|die|my|the) ", "", RegexOptions.IgnoreCase);
            if (Regex.IsMatch(name, p.Next, RegexOptions.IgnoreCase) && Regex.IsMatch(name, @"\bPlaylist\b", RegexOptions.IgnoreCase)) return null;
            name = name.Trim(' ', '-', '"', '„', '“', '”', '»', '«');
            return name.Length == 0 || Regex.IsMatch(name, "^(?:meine|die|eine|my|the|a|Musik|music)$", RegexOptions.IgnoreCase) ? null : new Command(shuffle ? "shuffle_playlist" : "play_playlist", name, app);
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
