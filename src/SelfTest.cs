using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Text;

namespace HeyPC
{
    /// <summary>
    /// HeyPC.exe --selftest [logfile] [logic|whisper|claude|computer|jarvis|english]
    /// Lets the Windows voice speak commands into WAV files and runs those through the real
    /// recognizer. Uses neither microphone nor speakers, and executes nothing on the PC.
    /// </summary>
    static class SelfTest
    {
        static readonly StringBuilder Out = new StringBuilder();
        static int failed;

        public static int Run(string logFile, string part)
        {
            try
            {
                var apps = new AppIndex(new Dictionary<string, string>
                {
                    { "Google Chrome", "a" }, { "Rechner", "b" }, { "Spotify", "c" }, { "Editor", "d" },
                    { "Discord", "e" }, { "Paint", "f" }, { "Paint 3D", "g" }, { "Minecraft Launcher", "h" }
                }, TestGames());
                var parser = new CommandParser(apps);
                bool all = part == "all";
                L.German = true;
                if (all || part == "logic")
                {
                    TestParser(parser);
                    TestWhisperText(parser);
                    TestPlan();
                    TestClaude(apps);
                    TestClaudeApp();
                    TestExtension(apps);
                }
                if (all || part == "whisper") TestWhisper(apps, parser);
                if (all || part == "claude") TestSpeech(German("Claude"), apps, parser, "Claude");
                if (all || part == "computer") TestSpeech(German("Computer"), apps, parser, "Computer");
                if (all || part == "jarvis") TestSpeech(German("Jarvis"), apps, parser, "Jarvis");
                if (all || part == "english") TestEnglish(apps, parser);
            }
            catch (Exception e)
            {
                failed++;
                Out.AppendLine("CRASH " + e);
            }
            Out.AppendLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
            File.WriteAllText(logFile, Out.ToString(), Encoding.UTF8);
            return failed == 0 ? 0 : 1;
        }

        static string All(CommandParser parser, string text)
        {
            List<Command> all = parser.ParseAll(text);
            return all == null ? "-" : string.Join(" + ", all);
        }

        static void Check(string name, string expected, string actual)
        {
            bool ok = expected == actual;
            if (!ok) failed++;
            Out.AppendLine((ok ? "ok    " : "FAIL  ") + name + "  ->  " + actual + (ok ? "" : "   (expected " + expected + ")"));
        }

        static Dictionary<string, string> TestGames()
        {
            var games = new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);
            int id = 10;
            foreach (string name in "Battlefield™ 6|Hollow Knight|Schedule I|Counter-Strike 2|Portal 2|Minecraft Dungeons|Detroit: Become Human|Steamworks Common Redistributables".Split('|'))
                Steam.Add(games, "\"AppState\"\n{\n\t\"appid\"\t\t\"" + id++ + "\"\n\t\"name\"\t\t\"" + name + "\"\n\t\"StateFlags\"\t\t\"4\"\n}");
            Steam.Add(games, "\"appid\" \"99\" \"name\" \"Half downloaded\" \"StateFlags\" \"1026\"");
            return games;
        }

        static Config German(string word)
        {
            return new Config { Culture = "de-DE", WakeWord = word, WakeVariants = Config.SuggestVariants(word, "de-DE") };
        }

        static void TestEnglish(AppIndex apps, CommandParser parser)
        {
            L.German = false;
            try
            {
                Out.AppendLine("== English commands");
                Action<string, string> t = (text, expected) => Check(text, expected, All(parser, text));
                t("Please open Chrome.", "open_app: Google Chrome");
                t("open the calculator", "open_app: Rechner");
                t("open my documents folder", "open_folder: Documents");
                t("open YouTube", "open_url: https://www.youtube.com");
                t("quit Discord", "close_app: Discord");
                t("set the volume to 40%", "volume_set: 40");
                t("search for pizza recipes", "web_search: pizza recipes");
                t("search YouTube for cats", "youtube_search: cats");
                t("type Hello world", "type_text: Hello world");
                t("What’s the time?", "tell_time");
                t("send it", "send");
                t("play Hollow Knight on Steam", "open_app: Hollow Knight");
                t("play my workout playlist", "play_playlist: workout");
                t("play my workout playlist on shuffle", "shuffle_playlist: workout");
                t("shuffle my workout playlist on Apple Music", "shuffle_playlist: workout @Apple Music");
                t("play the playlist Road Trip on Apple Music", "play_playlist: Road Trip @Apple Music");
                t("open Spotify and Discord", "open_app: Spotify + open_app: Discord");
                t("open Spotify, Discord and YouTube", "open_app: Spotify + open_app: Discord + open_url: https://www.youtube.com");
                t("pause the video", "media_pause: video");
                t("stop the music", "media_pause: music");
                t("pause Spotify", "media_pause: Spotify");
                t("continue the video", "media_play: video");
                t("play Yellow Submarine by The Beatles on Spotify", "play_song: Yellow Submarine by The Beatles @Spotify");
                t("play something nice", "-");
                t("shuffle on", "shuffle_on");
                t("write Alex on Discord that I am late", "discord_message: Alex | I am late");
                t("send a message to Alex on Discord: see you soon", "discord_message: Alex | See you soon");
                t("tell me a joke", "-");

                foreach (string word in new[] { "Claude", "Computer" })
                {
                    var config = new Config { Culture = "en-US", WakeWord = word, WakeVariants = Config.SuggestVariants(word, "en-US") };
                    Out.AppendLine("== English speech, wake word \"" + word + "\"");
                    using (var voice = new Voice(config, apps))
                    {
                        voice.Trace = line => Out.AppendLine("        . " + line);
                        Action<string, string> s = (spoken, expected) =>
                        {
                            HeardEventArgs h = Listen(voice, spoken);
                            Command c = h == null || h.WakeOnly ? null : parser.Parse(h.Text);
                            Check("\"" + spoken + "\"", expected, h == null ? "ignored" : h.WakeOnly ? "wake" : c != null ? c.ToString() : "free");
                        };
                        s(word, "wake");
                        s(word + ", open Chrome", "open_app: Google Chrome");
                        s(word + ", turn it up", "volume_up");
                        s(word + ", what time is it", "tell_time");
                        s(word + ", set the volume to 30 percent", "volume_set: 30");
                        s("Tonight we are going to the movies", "ignored");
                        s("The cloud is full again", "ignored");
                        s("I bought a new table yesterday", "ignored");
                    }
                }
            }
            finally { L.German = true; }
        }

        static void TestClaudeApp()
        {
            Out.AppendLine("== Claude app");
            Check("link", "claude://claude.ai/new?q=Gr%C3%B6%C3%9Fe%20%26%20x%3D1%0A%0A(Gesprochen%20%C3%BCber%20HeyPC)", ClaudeApp.Link("Größe & x=1", false));
            Check("link asks to read aloud", "True", ClaudeApp.Link("Hallo", true).Contains("read_aloud").ToString());
            Check("nothing to send", "Es gibt gerade nichts zum Absenden.", Error(() => new ClaudeApp().Send()));
            Check("Claude cannot send by itself", "False", Command.Types.Contains(Command.Send).ToString());
        }

        static void TestExtension(AppIndex apps)
        {
            Out.AppendLine("== Extension for the Claude app");
            var asked = new List<string>();
            string pipe = "HeyPC.SelfTest." + Guid.NewGuid();
            var server = new McpServer(apps, c => { asked.Add(c.ToString()); return c.Value == "\"yes\""; }, text => ReadAloud.Send(pipe, text));
            Func<string, string> call = args => server.Answer("{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"tools/call\",\"params\":" + args + "}");
            Action<string, string, string> has = (name, part, answer) => Check(name, "True", (answer != null && answer.Contains(part)).ToString());

            string init = server.Answer("{\"jsonrpc\":\"2.0\",\"id\":0,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\"}}");
            has("start", "\"protocolVersion\":\"2025-06-18\"", init);
            has("id is kept", "\"id\":0", init);
            has("newer version", "\"protocolVersion\":\"2025-11-25\"", server.Answer("{\"id\":\"a\",\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2099-01-01\"}}"));
            Check("notification gets no answer", "True", (server.Answer("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}") == null).ToString());
            has("tool list", "run_powershell", server.Answer("{\"id\":1,\"method\":\"tools/list\"}"));
            has("unknown method", "-32601", server.Answer("{\"id\":1,\"method\":\"resources/list\"}"));
            has("broken line", "-32700", server.Answer("{oops"));
            has("app list", "Spotify", call("{\"name\":\"list_apps\",\"arguments\":{}}"));
            has("unknown app", "\"isError\":true", call("{\"name\":\"open_app\",\"arguments\":{\"name\":\"Nope\"}}"));
            has("missing argument", "Missing argument", call("{\"name\":\"open_app\"}"));
            has("no files as website", "\"isError\":true", call("{\"name\":\"open_website\",\"arguments\":{\"url\":\"file:///C:/x\"}}"));
            has("script declined", "declined", call("{\"name\":\"run_powershell\",\"arguments\":{\"script\":\"\\\"no\\\"\"}}"));
            has("script approved", "\"text\":\"yes\"", call("{\"name\":\"run_powershell\",\"arguments\":{\"script\":\"\\\"yes\\\"\"}}"));
            has("shutdown asks first", "declined", call("{\"name\":\"power\",\"arguments\":{\"action\":\"shutdown\"}}"));
            Check("asked three times", "3", asked.Count.ToString());

            string say = "{\"name\":\"read_aloud\",\"arguments\":{\"text\":\"**Größte** Datei:\\n- [Film](https://x.y)\\n- Bild\"}}";
            has("reading without HeyPC", "HeyPC is not open", call(say));
            var heard = new List<string>();
            ReadAloud.Listen(pipe, text => { heard.Add(text); return "ok " + heard.Count; });
            has("reading aloud", "\"text\":\"ok 1\"", call(say));
            has("reading again", "\"text\":\"ok 2\"", call(say));
            Check("read text", "Größte Datei: Film. Bild", heard.Count > 0 ? heard[0] : "-");
            has("nothing to read", "Missing argument", call("{\"name\":\"read_aloud\",\"arguments\":{\"text\":\" \"}}"));
            string cut = ReadAloud.Clean(string.Concat(System.Linq.Enumerable.Repeat("Das ist ein Satz. ", 100)));
            Check("long text ends after a sentence", "True", (cut.Length <= 1000 && cut.Length > 900 && cut.EndsWith("Satz.")).ToString());
        }

        static void TestParser(CommandParser parser)
        {
            Out.AppendLine("== Parser");
            Action<string, string> t = (text, expected) => Check(text, expected, All(parser, text));
            t("öffne Chrome", "open_app: Google Chrome");
            t("Bitte öffne den Taschenrechner.", "open_app: Rechner");
            t("mach Spotify auf", "open_app: Spotify");
            t("öffne Paint", "open_app: Paint");
            t("öffne den Ordner Downloads", "open_folder: Downloads");
            t("öffne meine Bilder", "open_folder: Pictures");
            t("absenden", "send");
            t("öffne YouTube", "open_url: https://www.youtube.com");
            t("öffne Quatschprogramm", "-");
            t("öffne den Rechler.", "open_app: Rechner");
            t("öffne Download.", "open_folder: Downloads");
            t("schließe Diskort", "close_app: Discord");
            t("öffne Print", "open_app: Paint");
            t("öffne Pain", "-");
            t("öffne Discord und danach Spotify", "open_app: Discord + open_app: Spotify");
            t("Start the Battlefield 6 über Steam.", "open_app: Battlefield 6");
            t("starte das Spiel Battlefield auf Steam", "open_app: Battlefield 6");
            t("Battlefield sechs über Steam starten", "open_app: Battlefield 6");
            t("spiel Hollow Night", "open_app: Hollow Knight");
            t("starte Schedule 1", "open_app: Schedule I");
            t("öffne Counter Strike 2", "open_app: Counter-Strike 2");
            t("starte Detroit", "open_app: Detroit: Become Human");
            t("starte Portal 3", "-");
            t("startet Hollow Knight über Steam", "open_app: Hollow Knight");
            t("Starteschedule 1 über Steam.", "open_app: Schedule I");
            t("starte das Spielbattlefield 6", "open_app: Battlefield 6");
            t("Spielhalo Knight.", "open_app: Hollow Knight");
            t("startet morgen die Schule", "-");
            t("spiel was Schönes", "-");
            t("öffne Minecraft", "open_app: Minecraft Launcher");
            t("starte Minecraft über Steam", "open_app: Minecraft Dungeons");
            t("starte Tetris über Steam", "open_app: Tetris");
            t("schließe Battlefield", "close_app: Battlefield 6");
            t("öffne Steam", "-");
            t("Spiel meine Sommer-Playlist auf Apple Music ab.", "play_playlist: Sommer @Apple Music");
            t("spiele die Playlist Sommer ab", "play_playlist: Sommer");
            t("Starte die Playliste Top Hits über Apple Musik", "play_playlist: Top Hits @Apple Music");
            t("spiel Jazz auf Apple Music", "play_song: Jazz @Apple Music");
            t("Sommer Playlist abspielen", "play_playlist: Sommer");
            t("spiel meine Playlist", "-");
            t("Spiele, meine Sommer Playlists auf Shuffle auf Apple Music gab.", "shuffle_playlist: Sommer @Apple Music");
            t("Spiel meine Sommer-Playlist auf Apple Music auf Shuffle ab", "shuffle_playlist: Sommer @Apple Music");
            t("spiel die Playlist Top Hits im Shuffle-Modus", "shuffle_playlist: Top Hits");
            t("Spiele Sommer auf Shuffle.", "shuffle_playlist: Sommer");
            t("Spiele meine Sommer-Playlist auf Schaffal auf Apple Music ab.", "shuffle_playlist: Sommer @Apple Music");
            t("starte die Playlist-Jazz auf Apple Music.", "play_playlist: Jazz @Apple Music");
            t("shuffle meine Sommer Playlist", "shuffle_playlist: Sommer");
            t("spiel meine Jazz Playlist zufällig ab", "shuffle_playlist: Jazz");
            t("spiel meine Sommer Playlist auf Schaffel auf Apple Music ab", "shuffle_playlist: Sommer @Apple Music");
            t("spiel die Sommer Playlist auf Spotify", "play_playlist: Sommer @Spotify");
            t("spiel Musik", "media_play: music");
            t("spiel weiter", "media_play");
            Check("playlist, badly heard", "Sommer ", AppleMusic.Choose("Sommar", new[] { "Jazz", "Sommer ", "Top", "Top Hits" }) ?? "-");
            Check("playlist, unknown", "-", AppleMusic.Choose("Party", new[] { "Jazz", "Sommer", "Top", "Top Hits" }) ?? "-");
            Check("half downloaded games are left out", "7", TestGames().Count.ToString());
            Check("spelling", "öffne YouTube", CommandParser.Spell("öffne Juhtjuhb"));
            t("schließe Discord", "close_app: Discord");
            Out.AppendLine("== Several commands");
            t("Öffne Spotify und Discord.", "open_app: Spotify + open_app: Discord");
            t("öffne Discord und deiner Spotify.", "open_app: Discord + open_app: Spotify");
            t("öffne Spotify, Discord und YouTube", "open_app: Spotify + open_app: Discord + open_url: https://www.youtube.com");
            t("mach Spotify und Discord auf", "open_app: Spotify + open_app: Discord");
            t("mach Spotify und Discord zu", "close_app: Spotify + close_app: Discord");
            t("Spotify und Discord öffnen", "open_app: Spotify + open_app: Discord");
            t("schließe Discord und mach lauter", "close_app: Discord + volume_up");
            t("schließe Discord und Spotify", "close_app: Discord + close_app: Spotify");
            t("öffne Spotify und spiel meine Sommer Playlist auf Shuffle", "open_app: Spotify + shuffle_playlist: Sommer @Spotify");
            t("öffne Spotify und dann Quatschprogramm", "-");
            t("öffne Discord und schreibe Alex auf Discord, ich komme und bringe Kuchen mit", "open_app: Discord + discord_message: Alex | Ich komme und bringe Kuchen mit");
            t("schreibe Hallo und öffne Discord", "type_text: Hallo und öffne Discord");
            t("suche nach Brot und Butter", "web_search: Brot und Butter");
            t("suche nach Katzen und öffne Discord", "web_search: Katzen + open_app: Discord");
            t("spiel Katz und Maus", "play_song: Katz und Maus");
            t("spiel die Playlist Sommer und mach lauter", "play_playlist: Sommer + volume_up");
            Out.AppendLine("== Pause and music");
            t("Pause", "media_pause");
            t("Pause die Musik.", "media_pause: music");
            t("halte die Musik an", "media_pause: music");
            t("Halt mal bitte die Musik an", "media_pause: music");
            t("stopp die Musik", "media_pause: music");
            t("mach die Musik aus", "media_pause: music");
            t("pausiere das Video", "media_pause: video");
            t("Pausier mal kurz das YouTube-Video.", "media_pause: video");
            t("halte das Video auf YouTube an", "media_pause: video");
            t("pausiere Spotify", "media_pause: Spotify");
            t("stoppe Apple Music", "media_pause: Apple Music");
            t("stopp", "media_pause");
            t("pausiere meinen Mietvertrag", "-");
            t("mach das Licht an", "-");
            t("mach das Licht aus", "-");
            t("spiel das Video weiter", "media_play: video");
            t("mach die Musik wieder an", "media_play: music");
            t("lass Spotify weiterlaufen", "media_play @Spotify");
            t("spiel Musik auf Spotify", "media_play @Spotify");
            t("nächstes Lied", "media_next");
            t("Shuffle an", "shuffle_on");
            t("mach Schaffel aus", "shuffle_off");
            t("schalte Shuffle auf Spotify ein", "shuffle_on @Spotify");
            t("Spiele Yellow Submarine von den Beatles auf Spotify ab.", "play_song: Yellow Submarine von den Beatles @Spotify");
            t("spiel das Lied Yellow Submarine", "play_song: Yellow Submarine");
            t("spiel auf Spotify Yellow Submarine", "play_song: Yellow Submarine @Spotify");
            t("spiel was von den Beatles", "play_song: den Beatles");
            t("spiel meine Lieblingssongs Playlist auf Spotify", "play_playlist: Lieblingssongs @Spotify");
            t("starte Sommer auf Spotify auf Shuffle", "shuffle_playlist: Sommer @Spotify");
            t("spiel meine Sommerplaylist auf Spotify auf Shuffle", "shuffle_playlist: Sommer @Spotify");
            t("spiel Yellow Submarine auf YouTube", "youtube_search: Yellow Submarine");
            t("Spielwas von den Beatles.", "play_song: den Beatles");
            t("öffnes Spotify und spiel meine Sommer-Playlist", "open_app: Spotify + play_playlist: Sommer @Spotify");
            t("spiel mit mir", "-");
            Check("from Claude", "play_song: Hey Jude by The Beatles @Spotify", Command.FromClaude("play_song", "Hey Jude by The Beatles on Spotify").ToString());
            Check("button of a song", "Hey Jude|Hey Jude|Hey Jude||-", string.Join("|", new[] { "Hey Jude wiedergeben", "Play Hey Jude", "Hey Jude pausieren", "Play", "Mehr Optionen" }.Select(b => Spotify.Label(b) ?? "-")));
            string title, artist;
            Check("song and artist", "Hey Jude Beatles", Spotify.Query("Hey Jude von den Beatles", out title, out artist));
            Check("right song", "2", Spotify.Best(new[] { "", "Hey Jude - Live", "Hey Jude" }, "Hey Jude", i => true).ToString());
            Check("song with an extra", "1", Spotify.Best(new[] { "", "Hey Jude - Remastered" }, "Hey Jude", i => true).ToString());
            Check("not the cover version", "2", Spotify.Best(new[] { "", "Hey Jude", "Hey Jude - Remastered" }, "Hey Jude", i => i == 2).ToString());
            Check("artist not found", "1", Spotify.Best(new[] { "", "Hey Jude" }, "Hey Jude", i => false).ToString());
            Check("only an artist", "0", Spotify.Best(new[] { "", "Hey Jude" }, "Beatles", i => true).ToString());
            Check("favorites", "Lieblingssongs", Spotify.Choose("Lieblingslieder", new[] { "Sommer", "Lieblingssongs" }, true) ?? "-");
            Check("song is no playlist", "-", Spotify.Choose("Sommar", new[] { "Sommer" }, false) ?? "-");
            TestPlayers();
            Out.AppendLine("== Discord");
            t("schreib Alex auf Discord ich komme gleich", "discord_message: Alex | Ich komme gleich");
            t("Schreibe Alex auf Discord, dass ich heute später komme.", "discord_message: Alex | Ich komme heute später");
            t("schick eine Nachricht an Alex auf Discord: bin gleich da", "discord_message: Alex | Bin gleich da");
            t("schreib auf Discord an Alex, bin gleich da", "discord_message: Alex | Bin gleich da");
            t("Schreibe Alex auf Discord. Ich bin gleich da.", "discord_message: Alex | Ich bin gleich da");
            t("sag Alex über Discord Bescheid, wir fangen an", "discord_message: Alex | Bescheid, wir fangen an");
            t("schreibe Alex eine Nachricht auf Diskord", "discord_message: Alex");
            t("öffne den Chat mit Alex auf Discord", "discord_message: Alex");
            t("schreibe Alex, bin gleich da", "type_text: Alex, bin gleich da");
            Check("chat with a person", "Alex", Discord.Chat("(3) @Alex - Discord"));
            Check("channel", "allgemein", Discord.Chat("#allgemein | Testserver - Discord"));
            Check("name with an extra", "True", Discord.Fits("@Alex_2000 - Discord", "Alex").ToString());
            Check("somebody else", "False", Discord.Fits("@Kim - Discord", "Alex").ToString());
            Check("no chat", "False", Discord.Fits("Freunde - Discord", "Alex").ToString());
            Check("nothing written", "Es gibt gerade nichts zum Absenden.", Error(() => new Discord().Send()));
            Out.AppendLine("== More");
            t("mach Discord zu", "close_app: Discord");
            t("Lautstärke auf 50 Prozent", "volume_set: 50");
            t("stelle die Lautstärke auf 900", "volume_set: 100");
            t("LAUTER", "volume_up");
            t("suche nach Pizza Rezept", "web_search: Pizza Rezept");
            t("suche auf YouTube nach Katzen", "youtube_search: Katzen");
            t("google Wetter Berlin", "web_search: Wetter Berlin");
            t("schreibe Hallo Welt", "type_text: Hallo Welt");
            t("fahre den PC herunter", "shutdown");
            t("starte den PC neu", "restart");
            t("wie spät ist es?", "tell_time");
            t("erzähl mir einen Witz", "-");
            t("", "-");
        }

        /// <summary>Which of several players is meant.</summary>
        static void TestPlayers()
        {
            Func<string, bool, bool, Player> p = (id, playing, front) => new Player { Id = id, Playing = playing, Front = front };
            Action<string, string, Player> is_ = (name, expected, found) => Check(name, expected, found == null ? "-" : found.Id);
            is_("video in front", "Brave", Media.Choose(new[] { p("Spotify.exe", true, false), p("Brave", true, true) }, "", true));
            is_("game in front, video paused", "Spotify.exe", Media.Choose(new[] { p("Brave", false, false), p("Spotify.exe", true, false) }, "", true));
            is_("game in front, both playing", "Spotify.exe", Media.Choose(new[] { p("Brave", true, false), p("Spotify.exe", true, false) }, "", true));
            is_("browser in front, only music playing", "Spotify.exe", Media.Choose(new[] { p("Brave", false, true), p("Spotify.exe", true, false) }, "", true));
            is_("the video, music in front", "Brave", Media.Choose(new[] { p("Spotify.exe", true, true), p("Brave", true, false) }, "video", true));
            is_("the music, video in front", "Spotify.exe", Media.Choose(new[] { p("Brave", true, true), p("Spotify.exe", true, false) }, "music", true));
            is_("music in the browser", "Brave", Media.Choose(new[] { p("Brave", true, false) }, "music", true));
            is_("no video", "-", Media.Choose(new[] { p("Spotify.exe", true, false) }, "video", true));
            is_("nothing plays", "-", Media.Choose(new[] { p("Spotify.exe", false, false) }, "", true));
            is_("a certain app", "AppleInc.AppleMusicWin!App", Media.Choose(new[] { p("Spotify.exe", true, true), p("AppleInc.AppleMusicWin!App", true, false) }, "Apple Music", true));
            is_("continue what was paused by voice", "Brave", Media.Choose(new[] { p("Spotify.exe", false, false), p("Brave", false, false) }, "", false, "Brave"));

            foreach (string voice in Speaker.Voices("de-DE").DefaultIfEmpty(""))
            {
                double normal = Speaker.Seconds(Speaker.Make("Spotify ist pausiert.", voice, 1, "de-DE")), fast = Speaker.Seconds(Speaker.Make("Spotify ist pausiert.", voice, 1.5, "de-DE"));
                Check("voice " + voice, "True", (normal > 0.8 && normal < 5 && fast < normal).ToString());
            }
        }

        static void TestWhisperText(CommandParser parser)
        {
            Out.AppendLine("== Whisper text");
            var wake = German("Claude").AllWakeWords();
            Check("known spelling", "öffne Discord.", Whisper.CutWakeWord("Claude, öffne Discord.", wake, "öffne die Scott"));
            Check("unknown spelling", "öffne Discord.", Whisper.CutWakeWord("Klug öffne Discord.", wake, "öffne die Scott"));
            Check("wake word missing", "Öffne Discord.", Whisper.CutWakeWord("Öffne Discord.", wake, "öffne die Scott"));
            Check("two words", "wie spät ist es?", Whisper.CutWakeWord("Hey Cloud, wie spät ist es?", new[] { "Hey Claude" }, "wie spät ist"));
            Check("sound note", "", Whisper.Clean(" [Musik] "));
            Check("invented subtitle", "", Whisper.Clean(" Untertitel der Amara.org-Community"));
            Func<string, string, string> compare = (whisperText, guess) => Whisper.Compare(whisperText, new HeardEventArgs { UnclearGuess = guess }, wake, parser) ?? "ignored";
            Check("wake word again at the end", "starte Battlefield 6 über Steam.", Voice.WithoutRepeats(wake, "starte Battlefield 6 über Steam. Claude?"));
            Check("wake word twice", "öffne YouTube", Voice.WithoutRepeats(wake, "Claude, öffne YouTube"));
            Check("the app Claude", "öffne Claude.", Voice.WithoutRepeats(wake, "öffne Claude."));
            Check("one letter off", "mach lauter", compare("Mach laute.", "mach lauter"));
            Check("Whisper knows better", "öffne Discord.", compare("öffne Discord.", "öffne die Scott"));
            Check("known command, guess far off", "öffne YouTube.", compare("öffne YouTube.", "und lässt sie knapp"));
            Check("known command, but only a noise", "ignored", compare("öffne YouTube.", "hm der"));
            Check("another sentence", "Mach die Lampe an.", compare("Mach die Lampe an.", "mach die Musik lauter"));
            Check("two recognizers agree", "True", Whisper.Resembles("Öffne YouTube.", "öffne Jodjubel").ToString());
            Check("agree, badly heard", "True", Whisper.Resembles("öffne Discord und danach Spotify", "Öffne die Scott und danach Swardt die frei").ToString());
            Check("invented by Whisper", "False", Whisper.Resembles("Und jetzt kommt das Video.", "hm der").ToString());
            Check("invented, nothing heard", "False", Whisper.Resembles("Und jetzt geht's los.", "").ToString());
            Check("real sentence", "Vielen Dank für die Blumen", Whisper.Clean(" Vielen Dank für die Blumen"));
        }

        /// <summary>The way of a free sentence: Windows finds the wake word, Whisper understands the rest.</summary>
        static void TestWhisper(AppIndex apps, CommandParser parser)
        {
            var config = German("Claude");
            Whisper whisper = Whisper.Find(config, apps);
            Out.AppendLine("== Whisper" + (whisper == null ? " is not set up, skipped" : ""));
            if (whisper == null) return;
            using (var voice = new Voice(config, apps) { ForWhisper = true })
            {
                voice.Trace = line => Out.AppendLine("        . " + line);
                Action<string, string> t = (spoken, expected) =>
                {
                    HeardEventArgs h = Listen(voice, spoken);
                    if (h == null || h.Audio == null) { Check("\"" + spoken + "\"", expected, h == null ? "ignored" : "no audio"); return; }
                    if (!h.CheckWakeWord && h.UnclearGuess == null && !Whisper.ShouldHear(h, parser)) { Check("\"" + spoken + "\" (at once)", expected, All(parser, h.Text)); return; }
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    string text = whisper.Understand(h, config.AllWakeWords(), parser);
                    Out.AppendLine("      Windows \"" + h.Text + "\", Whisper \"" + text + "\", " + watch.ElapsedMilliseconds + " ms" + (h.CheckWakeWord ? ", wake word checked" : ""));
                    if (text == null) { Check("\"" + spoken + "\"", expected, "ignored"); return; }
                    string all = All(parser, text), got = all != "-" ? all : text.TrimEnd('.', '?', '!');
                    // Upper and lower case after "schreibe" is a matter of taste.
                    Check("\"" + spoken + "\"", expected, got.Equals(expected, StringComparison.CurrentCultureIgnoreCase) ? expected : got);
                };
                t("Claude, suche auf YouTube nach Minecraft Tutorial", "youtube_search: Minecraft Tutorial");
                t("Claude, schreibe Hallo Mama, ich komme heute später nach Hause", "type_text: Hallo Mama, ich komme heute später nach Hause");
                t("Claude, wie viel Speicherplatz habe ich noch auf der Festplatte", "wie viel Speicherplatz habe ich noch auf der Festplatte");
                t("Claude, öffne Discord und danach Spotify", "open_app: Discord + open_app: Spotify");
                t("Claude, öffne Spotify und Discord", "open_app: Spotify + open_app: Discord");
                t("Claude, halte die Musik an", "media_pause: music");
                t("Claude, pausiere das Video", "media_pause: video");
                t("Claude, Pause", "media_pause");
                t("Claude, spiele Atemlos von Helene Fischer auf Spotify ab", "play_song: Atemlos von Helene Fischer @Spotify");
                t("Claude, spiel meine Sommer Playlist auf Spotify auf Shuffle", "shuffle_playlist: Sommer @Spotify");
                t("Claude, schreibe Alex auf Discord, dass ich heute später komme", "discord_message: Alex | Ich komme heute später");
                t("Claude, öffne Spotify", "open_app: Spotify");
                t("Klaus öffnet den Laden heute später", "ignored");
                t("Klaus, schließe bitte die Tür", "ignored");
                t("Klar, öffne ruhig das Fenster", "ignored");
                t("Klar, das machen wir morgen zusammen", "ignored");
                t("Die Cloud ist schon wieder voll mit Fotos", "ignored");
                t("Klaus kommt heute später nach Hause", "ignored");
                t("Klug ist das aber nicht, was du da machst", "ignored");
                t("Klo putzen muss ich heute auch noch", "ignored");
                voice.Awake = true;
                t("erstelle auf dem Desktop einen Ordner mit dem Namen Urlaubsfotos", "Erstelle auf dem Desktop einen Ordner mit dem Namen Urlaubsfotos");
                t("suche nach Pizza in Hamburg", "web_search: Pizza in Hamburg");
                t("öffne YouTube", "open_url: https://www.youtube.com");
                foreach (int loudness in new[] { 0, 300, 3000 })
                {
                    HeardEventArgs h = voice.RecognizeStream(Noise(loudness));
                    Check("noise " + loudness, "ignored", h == null ? "ignored" : whisper.Understand(h, config.AllWakeWords(), parser) ?? "ignored");
                }
                HeardEventArgs chime = voice.RecognizeStream(new MemoryStream(Chime.Wav()));
                Check("our own sound", "ignored", chime == null ? "ignored" : whisper.Understand(chime, config.AllWakeWords(), parser) ?? "ignored");
            }
        }

        static Stream Noise(int loudness)
        {
            var random = new Random(1);
            var s = new MemoryStream();
            var w = new BinaryWriter(s);
            const int samples = 16000 * 3;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + samples * 2);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(16000); w.Write(32000); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(samples * 2);
            for (int i = 0; i < samples; i++)
                w.Write((short)(i > 8000 && i < 36000 ? random.Next(-loudness, loudness + 1) : 0));
            s.Position = 0;
            return s;
        }

        static void TestPlan()
        {
            Out.AppendLine("== Claude answer");
            Plan p = Brain.ReadPlan("{\"reply\":\"Ok\",\"actions\":[{\"type\":\"open_app\",\"value\":\"Rechner\"},{\"type\":\"format_disk\",\"value\":\"C\"},{\"type\":\"powershell\",\"value\":\"Get-Date\"}]}");
            Check("unknown actions are dropped", "open_app: Rechner|powershell: Get-Date", string.Join("|", p.Commands));
            Check("powershell needs a click", "True", p.Commands[1].NeedsConfirmation.ToString());
            string error = "none";
            try { Brain.ReadPlan("kein json"); } catch (UserError) { error = "UserError"; }
            Check("broken answer", "UserError", error);
        }

        /// <summary>Checks requests and answers against a small local server instead of the real API.</summary>
        static void TestClaude(AppIndex apps)
        {
            Out.AppendLine("== Claude, local test server");
            var requests = new List<string>();
            var answers = new Queue<string>(new[]
            {
                Reply("end_turn", "{\"reply\":\"Ich schaue nach.\",\"actions\":[{\"type\":\"powershell\",\"value\":\"Get-Date\"}]}"),
                Reply("end_turn", "{\"reply\":\"Die größte Datei ist film.mp4.\",\"actions\":[{\"type\":\"open_url\",\"value\":\"https://example.com\"}]}"),
                Reply("end_turn", "{\"reply\":\"Gern.\",\"actions\":[]}"),
                Reply("refusal", ""),
                Reply("max_tokens", "{\"reply\":\"abgeschn")
            });
            using (var server = new System.Net.HttpListener())
            {
                string url = "http://localhost:" + FreePort() + "/";
                server.Prefixes.Add(url);
                server.Start();
                var worker = new System.Threading.Thread(() =>
                {
                    try
                    {
                        while (true)
                        {
                            var ctx = server.GetContext();
                            using (var r = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                                requests.Add(ctx.Request.Headers["x-api-key"] + "|" + ctx.Request.Headers["anthropic-version"] + "|" + r.ReadToEnd());
                            byte[] body = Encoding.UTF8.GetBytes(answers.Dequeue());
                            ctx.Response.OutputStream.Write(body, 0, body.Length);
                            ctx.Response.Close();
                        }
                    }
                    catch (Exception) { /* server closed */ }
                }) { IsBackground = true };
                worker.Start();

                var config = German("Claude");
                config.SetApiKey("test-key");
                config.UseApi = true;
                var brain = new Brain(config, apps) { Url = url };

                Plan p = brain.Ask("größte Datei in Downloads", new List<string> { "größte Partei" });
                Check("question becomes a script", "Ich schaue nach.|powershell: Get-Date", p.Reply + "|" + string.Join("|", p.Commands));
                Check("output becomes an answer", "Die größte Datei ist film.mp4.", brain.Explain("film.mp4 GEHEIM"));
                brain.Ask("danke", null);
                Check("key and version are sent", "True", requests[0].StartsWith("test-key|2026-10-21|").ToString());
                Check("alternatives are sent", "True", requests[0].Contains("Partei").ToString());
                Check("output is sent for the answer", "True", requests[1].Contains("GEHEIM").ToString());
                Check("output is not sent again", "False", requests[2].Contains("GEHEIM").ToString());
                Check("earlier turns are kept", "True", requests[2].Contains("Ich schaue nach").ToString());
                Check("refusal", "Dabei kann ich nicht helfen.", Error(() => brain.Ask("x", null)));
                Check("cut off answer", "True", Error(() => brain.Ask("x", null)).StartsWith("Ich habe keine vollständige").ToString());
                server.Stop();
                Check("no connection", "True", Error(() => brain.Ask("x", null)).StartsWith("Ich erreiche Claude").ToString());
            }
        }

        static string Reply(string stop, string text)
        {
            var json = new System.Web.Script.Serialization.JavaScriptSerializer();
            return "{\"content\":[{\"type\":\"thinking\",\"thinking\":\"\"},{\"type\":\"text\",\"text\":" + json.Serialize(text) + "}],\"stop_reason\":\"" + stop + "\"}";
        }

        static string Error(Action a)
        {
            try { a(); return "none"; }
            catch (UserError e) { return e.Message; }
        }

        static int FreePort()
        {
            var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            l.Start();
            try { return ((System.Net.IPEndPoint)l.LocalEndpoint).Port; }
            finally { l.Stop(); }
        }

        static void TestSpeech(Config config, AppIndex apps, CommandParser parser, string say)
        {
            Out.AppendLine("== Speech, wake word \"" + config.WakeWord + "\"");
            using (var voice = new Voice(config, apps))
            {
                voice.Trace = line => Out.AppendLine("        . " + line);
                Action<string, string> t = (spoken, expected) =>
                {
                    HeardEventArgs h = Listen(voice, spoken);
                    string got = "ignored";
                    if (h != null)
                    {
                        Command c = h.WakeOnly ? null : parser.Parse(h.Text);
                        got = h.WakeOnly ? "wake" : c != null ? c.ToString() : "free";
                        Out.AppendLine("      heard \"" + h.Text + "\"  " + h.Confidence.ToString("0.00"));
                    }
                    Check("\"" + spoken + "\"", expected, got);
                };
                t(say, "wake");
                t(say + ", öffne Chrome", "open_app: Google Chrome");
                t(say + ", öffne den Taschenrechner", "open_app: Rechner");
                t(say + ", mach lauter", "volume_up");
                t(say + ", Lautstärke auf 30 Prozent", "volume_set: 30");
                t(say + ", wie spät ist es", "tell_time");
                t(say + ", schließe Spotify", "close_app: Spotify");
                t(say + ", erzähl mir einen Witz über Katzen", "free");
                t("Heute Abend gehen wir ins Kino", "ignored");
                t("Öffne Chrome", "ignored");
                t("Ich habe gestern einen neuen Tisch gekauft", "ignored");
                t("Kannst du bitte mal die Tür zumachen", "ignored");

                t("Klar, das machen wir morgen", "ignored");
                t("Die Cloud ist schon wieder voll", "ignored");
                t("Klaus kommt heute später nach Hause", "ignored");
                t("Mein Kompass zeigt nach Norden", "ignored");
                t("Der Computer ist mir gestern abgestürzt", "ignored");
                t("Mach mal bitte die Musik lauter", "ignored");
                t("Das Kleid ist rot und die Schuhe sind blau", "ignored");

                voice.Awake = true;
                t("öffne Discord", "open_app: Discord");
                t("mach einen Screenshot", "screenshot");
                t("öffne YouTube", "open_url: https://www.youtube.com");
                t("wie wird morgen das Wetter in Hamburg", "free");
                voice.Awake = false;
                t("mach einen Screenshot", "ignored");
            }
        }

        static HeardEventArgs Listen(Voice voice, string text)
        {
            string wav = Path.Combine(Path.GetTempPath(), "heypc-" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                using (var synth = new SpeechSynthesizer())
                {
                    var german = synth.GetInstalledVoices().FirstOrDefault(v => v.VoiceInfo.Culture.Name == (L.German ? "de-DE" : "en-US"));
                    if (german != null) synth.SelectVoice(german.VoiceInfo.Name);
                    synth.SetOutputToWaveFile(wav, new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
                    var prompt = new PromptBuilder(new System.Globalization.CultureInfo(L.German ? "de-DE" : "en-US"));
                    prompt.AppendBreak(TimeSpan.FromMilliseconds(400));
                    prompt.AppendText(text);
                    prompt.AppendBreak(TimeSpan.FromMilliseconds(1200));
                    synth.Speak(prompt);
                }
                return voice.RecognizeFile(wav);
            }
            finally
            {
                try { File.Delete(wav); } catch (IOException) { }
            }
        }
    }
}
