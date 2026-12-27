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
    /// HeyPC.exe --selftest [logfile] [logic|wake|whisper|claude|computer|jarvis|english]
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
                    TestCalculator(parser);
                    TestTranslator(parser);
                    TestPeople(parser);
                    TestWhisperText(parser);
                    TestPlan();
                    TestClaude(apps);
                    TestClaudeApp();
                    TestExtension(apps);
                    TestLookUp(parser);
                    TestReadOnly();
                }
                if (all || part == "wake") TestWakeWord();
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
            foreach (string name in "Civilization™ 6|Shovel Knight|Warhammer I|Half-Life 2|Portal 2|Minecraft Legends|Hitman: Absolution|Steamworks Common Redistributables".Split('|'))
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
                t("play Shovel Knight on Steam", "open_app: Shovel Knight");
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
            Check("careful without HeyPC", Config.Always, ReadAloud.AskBefore(pipe));
            ReadAloud.Listen(pipe, text => { heard.Add(text); return "ok " + heard.Count; }, () => Config.Changes);
            Check("setting for scripts", Config.Changes, ReadAloud.AskBefore(pipe));
            Check("asking is not read aloud", "0", heard.Count.ToString());
            has("reading aloud", "\"text\":\"ok 1\"", call(say));
            has("reading again", "\"text\":\"ok 2\"", call(say));
            Check("read text", "Größte Datei: Film. Bild", heard.Count > 0 ? heard[0] : "-");
            has("nothing to read", "Missing argument", call("{\"name\":\"read_aloud\",\"arguments\":{\"text\":\" \"}}"));
            string cut = ReadAloud.Clean(string.Concat(System.Linq.Enumerable.Repeat("Das ist ein Satz. ", 100)));
            Check("long text ends after a sentence", "True", (cut.Length <= 1000 && cut.Length > 900 && cut.EndsWith("Satz.")).ToString());
        }

        /// <summary>Which questions and websites are understood. Nothing goes to the internet here.</summary>
        static void TestLookUp(CommandParser parser)
        {
            Out.AppendLine("== What goes to Claude");
            foreach (string s in new[] { "Warum ist der Himmel blau?", "erstelle eine Datei mit einer Einkaufsliste auf dem Desktop.", "wie viele Kalorien hat eine Banane?", "schreib mir eine kurze Geburtstagsnachricht für meine Oma.",
                "erzähl mir einen Witz über Katzen", "bitte fass mir den Text zusammen", "kann man Avocados einfrieren?", "ich möchte einen Kuchen backen, was brauche ich", "wie weit ist der Mond von der Erde entfernt", "hilf mir bei den Hausaufgaben",
                "räum meinen Desktop auf", "welcher Film läuft heute im Kino?", "in welchem Land liegt Prag?", "Sortiere meine Downloads nach Datum." }) Check("asks Claude: " + s, "True", Request.Is(s).ToString());
            foreach (string s in new[] { "oder dein eigenes Wort.", "ich hab nur 4.", "Wer hat...", "Wer hat …", "", "ja genau", "Das habe ich auch gehört.", "Klar, kann man machen, aber das wird zu laut.", "Danke fürs Zuschauen.", "und Claudia waren im Kloster",
                "den Klotz holen. Der Kloß war lecker.", "Ist halt so.", "Hat er gesagt.", "was?", "Na gut, dann halt nicht.", "Untertitel der Amara.org-Community", "Ich geh mal kurz aufs Klo.", "Kann sein, dass es klappt." }) Check("stays here: " + s, "False", Request.Is(s).ToString());
            foreach (string s in new[] { "Wer hat...", "Wer hat", "wie hoch ist", "Wann wurde der", "öffne die", "erstelle mir eine", "erzähl mir was über", "bitte schreib", "Warum?", "spiel was von", "ich möchte, dass", "Was ist die?", "erinnere mich …" }) Check("asks again: " + s, "True", Request.Incomplete(s).ToString());
            foreach (string s in new[] { "Warum ist der Himmel blau?", "erstelle eine Liste", "wie alt ist Alex", "oder dein eigenes Wort.", "ich hab nur 4.", "ja genau", "räum meinen Desktop auf", "mach das Licht an", "" }) Check("is whole: " + s, "False", Request.Incomplete(s).ToString());
            foreach (string s in new[] { "öffne Spotify", "öffne Spotify und Discord", "mach die Musik aus", "mach lauter", "spiele meine Playlist Sommer auf Shuffle ab", "wie spät ist es", "wie wird das Wetter?", "halte die Musik an", "fahr den PC herunter", "drück Enter", "öffne die Downloads" }) Check("carried out at once: " + s, "False", Request.StopsShort(s).ToString());
            foreach (string s in new[] { "Cloudware hat", "Kloster hat er." }) Check("garbled: " + s, "True", Request.Garbled(s).ToString());
            foreach (string s in new[] { "Klaus und Claudia", "Klaus geht heim", "Die Cloud ist gerade laut und der Clown lacht", "" }) Check("not garbled: " + s, "False", Request.Garbled(s).ToString());
            Check("asked for by name", "was hältst du davon", Request.ForClaude("frag Claude, was hältst du davon"));
            Check("not asked for by name", "-", Request.ForClaude("frag mich mal was") ?? "-");
            Out.AppendLine("== Is it the wake word?");
            var claude = new Config { Culture = "de-DE" }.AllWakeWords();
            foreach (string s in new[] { "Claude, wie", "Cloud, was ist die", "Klaut wie viele", "Claude.", "Cloud.", "gleich. Claude, öffne", "Klaude öffnet", "Cloudware hat.", "Clutch.", "Klotz.", "Klaus.", "Klaus, wie spät", "Kludge", "Klo, öffne", "Klar, wie wird das" }) Check(s, "True", Whisper.IsWakeWord(claude, s).ToString());
            foreach (string s in new[] { "Die Cloud ist voll.", "kurz aufs Klo.", "Der klaut dir sonst", "Klaus und Claudia", "Claudia zeigt mir", "Claudius.", "Das Kleid ist klein,", "The cloud is loud.", "Ich glaube, dass Cloud,", "Der Kloß war lecker.", "halt nicht blöd gelaufen", "kurz den Klotz holen.", "Klar, mach ich.", "Klo.", "Klar.", "" }) Check("no: " + s, "False", Whisper.IsWakeWord(claude, s).ToString());
            Out.AppendLine("== Talking about others");
            Check("Klaus und Claudia", "True", Whisper.AboutOthers("Schuss, Klaus und Claudia waren im Kloster", "Klaus und Claudia waren im Kloster").ToString());
            Check("Claude und ...", "True", Whisper.AboutOthers("und Claudia waren im Kloster", "").ToString());
            Check("a request", "False", Whisper.AboutOthers("warum ist der Himmel blau?", "Klar, warum ist der Himmel blau?").ToString());
            Check("a request without the word", "False", Whisper.AboutOthers("erstelle eine Datei und eine Liste", "Erstelle eine Datei und eine Liste").ToString());
            Out.AppendLine("== Websites, facts, weather and this PC");
            foreach (string row in new[]
            {
                "ruf die Rockstar Store Webseite auf => open_site Rockstar Store",
                "Ruft die Rockstar-Store-Webseite auf. => open_site Rockstar-Store",
                "öffne die Webseite von Media Markt => open_site Media Markt",
                "geh auf die Seite der Deutschen Bahn => open_site Deutschen Bahn",
                "geh auf Ebay Kleinanzeigen => open_site Ebay Kleinanzeigen",
                "ruf Zalando auf => open_site Zalando",
                "zeig mir die Webseite von Rockstar Games => open_site Rockstar Games",
                "öffne heise.de => open_site heise.de",
                "die Webseite von Nintendo aufrufen => -",
                "Nintendo Webseite aufrufen => open_site Nintendo",
                "geh auf YouTube => open_url https://www.youtube.com",
                "geh schlafen => -",
                "öffne eine neue Seite => -",
                "wie hoch ist der Eiffelturm => fact height | Eiffelturm",
                "was ist die Hauptstadt von Australien => fact capital | Australien",
                "wie viele Einwohner hat Spanien => fact population | Spanien",
                "wieviel Einwohner hat Berlin => fact population | Berlin",
                "wer hat das Telefon erfunden => fact maker | Telefon",
                "wer hat Minecraft entwickelt => fact maker | Minecraft",
                "wann wurde Apple gegründet => fact founded | Apple",
                "wann ist GTA 5 erschienen => fact released | GTA 5",
                "wer ist Bundeskanzler => fact government | Deutschland",
                "was ist ein schwarzes Loch => fact what | schwarzes Loch",
                "was ist das => -",
                "was ist los => -",
                "was ist der Unterschied zwischen Wetter und Klima => -",
                "was ist die Wurzel aus 16 => calculate",
                "wann ist Albert Einstein geboren => person",
                "wann ist Albert Einstein geworden => person",
                "wurde Albert Einstein geboren => person",
                "wann ist Joe Biden Präsident geworden => -",
                "wie ist das Wetter => weather 0 | ",
                "wie wird das Wetter morgen in Hamburg => weather 1 | Hamburg",
                "wie wird morgen das Wetter => weather 1 | ",
                "regnet es heute in Bad Tölz => weather 0 | Bad Tölz",
                "brauche ich morgen einen Regenschirm => weather 1 | ",
                "wie warm ist es draußen => weather 0 | ",
                "wie warm ist die Sonne => -",
                "regnet's heute in Berlin => weather 0 | Berlin",
                "schreib mir eine kurze Geburtstagsnachricht für meine Oma => -",
                "schreibe eine E-Mail an die Schule => -",
                "schreibe eine Banane bitte => type_text eine Banane",
                "welche fünf Dateien in meinen Downloads sind die größten => pc_info files | largest | 5 | Downloads",
                "was sind die drei größten Dateien in meinen Dokumenten => pc_info files | largest | 3 | Documents",
                "zeig mir die neuesten Downloads => pc_info files | newest | 5 | Downloads",
                "was ist die größte Datei auf dem Desktop => pc_info files | largest | 1 | Desktop",
                "wie viel Speicherplatz ist noch frei => pc_info disk",
                "wie viel Akku habe ich noch => pc_info battery",
                "seit wann läuft mein PC => pc_info uptime",
                "wie lange läuft mein PC schon => pc_info uptime"
            })
            {
                string[] r = row.Split(new[] { " => " }, StringSplitOptions.None);
                List<Command> all = parser.ParseAll(r[0]);
                string got = all == null ? "-" : string.Join(" + ", all.Select(c => (c.Type + " " + c.Value).TrimEnd('\r')));
                bool typeOnly = !r[1].Contains(" ") && r[1] != "-";
                Check(r[0], r[1], typeOnly ? got.Split(' ')[0] : got);
            }
            Check("a name that is no app", "Rockstar Store", Website.Guess("öffne Rockstar Store"));
            Check("no website: a file", "-", Website.Guess("öffne die letzte Datei") ?? "-");
            Check("no website: a request", "-", Website.Guess("öffne den Brief an Oma und lies ihn vor") ?? "-");
            Check("address on the page", "https://store.rockstargames.com/de", "" + Website.Target("<meta content=\"0;URL=/l/?uddg=https%3A%2F%2Fstore.rockstargames.com%2Fde&amp;rut=1\">"));
            Check("no other kinds of links", "", "" + Website.Target("uddg=file%3A%2F%2F%2Fc%3A%2Fx.exe"));

            string folder = Path.Combine(Path.GetTempPath(), "HeyPC-" + Guid.NewGuid());
            Directory.CreateDirectory(Path.Combine(folder, "sub"));
            try
            {
                File.WriteAllBytes(Path.Combine(folder, "klein.txt"), new byte[10]);
                File.WriteAllBytes(Path.Combine(folder, "sub", "groß.bin"), new byte[3000000]);
                File.WriteAllBytes(Path.Combine(folder, "mittel.bin"), new byte[20480]);
                Check("largest files", "groß.bin  ·  2,9 MB\nmittel.bin  ·  20 KB", PcInfo.Files(folder, "Downloads", "largest", 2).Text);
                Check("spoken", "Die größte Datei ist groß mit 2,9 MB. Die anderen stehen oben am Bildschirm.", PcInfo.Files(folder, "Downloads", "largest", 2).Speech);
            }
            finally { Directory.Delete(folder, true); }
        }

        static void TestReadOnly()
        {
            Out.AppendLine("== Scripts that change nothing");
            foreach (string s in new[]
            {
                "Get-ChildItem \"$env:USERPROFILE\\Downloads\" -File -Recurse | Sort-Object Length -Descending | Select-Object -First 5 Name, @{n='MB';e={[math]::Round($_.Length/1MB,1)}}",
                "gci ~\\Documents *.pdf | ? { $_.LastWriteTime -gt (Get-Date).AddDays(-7) } | ft Name,LastWriteTime",
                "$d = Get-PSDrive C; \"{0:N1} GB\" -f ($d.Free / 1GB)",
                "Get-Process | sort CPU -desc | select -First 3 2>$null",
                "(Get-CimInstance Win32_OperatingSystem).LastBootUpTime",
                "foreach ($f in Get-ChildItem C:\\Games) { if ($f.PSIsContainer) { $f.Name } }"
            }) Check(s, "True", ReadOnlyScript.Check(s).ToString());
            foreach (string s in new[]
            {
                "Remove-Item a.txt", "Get-ChildItem | Remove-Item", "Get-ChildItem | % { $_.Delete() }", "Get-ChildItem | % Delete", "Get-Date > a.txt", "Get-Date | Out-File a.txt", "Set-Content a.txt b",
                "(Get-Item a).Replace('b','c')", "(Get-Item a).IsReadOnly = $true", "$f = Get-Item a; $f.IsReadOnly++", "${C:\\a.txt} = 'x'", "& 'del' a", ". .\\a.ps1", "iex 'del a'", "cmd /c del a", "notepad", "C:\\a.exe",
                "[IO.File]::Delete('a')", "[Diagnostics.Process]::Start('a')", "New-Object Net.WebClient", "Invoke-WebRequest https://example.com", "Get-Content \\\\server\\a", "Get-Process -ComputerName x", "Get-Process -c x",
                "Get-Content ~\\.ssh\\id_rsa", "Get-ChildItem env:", "$env:GITHUB_TOKEN", "Get-Clipboard", "function gci { del a }; gci", "Set-Alias gci del", "Start-Process calc", "Stop-Process -Name a", "$ErrorActionPreference = 'Stop'; Get-Date",
                "Get-Date $(del a)", "\"$(del a)\" | echo", "Get-ChildItem | select @{n='x';e={del $_}}", "Get-Date; }", "", "'hello'", "param($a = (del b)) Get-Date", "Get-Date | Tee-Object a.txt", "gci @a", "Get-Service | Stop-Service"
            }) Check("asks: " + s, "False", ReadOnlyScript.Check(s).ToString());
            var script = new Command("powershell", "Get-Date");
            var delete = new Command("powershell", "Remove-Item a");
            Check("click by setting", "False True True True False False", string.Join(" ", new[] { Config.Changes, Config.Always, Config.Never }.SelectMany(a => new[] { script, delete }.Select(c => ReadAloud.NeedsClick(c, a)))));
            Check("shutdown always asks", "True", ReadAloud.NeedsClick(new Command("shutdown"), Config.Never).ToString());
            Check("unknown setting asks", "True", ReadAloud.NeedsClick(script, "x").ToString());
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
            t("Start the Civilization 6 über Steam.", "open_app: Civilization 6");
            t("starte das Spiel Civilization auf Steam", "open_app: Civilization 6");
            t("Civilization sechs über Steam starten", "open_app: Civilization 6");
            t("spiel Shovel Night", "open_app: Shovel Knight");
            t("starte Warhammer 1", "open_app: Warhammer I");
            t("öffne Half Life 2", "open_app: Half-Life 2");
            t("starte Hitman", "open_app: Hitman: Absolution");
            t("starte Portal 3", "-");
            t("starte Portal", "open_app: Portal 2");
            t("Starter Portal über Steam.", "open_app: Portal 2");
            t("Starze Portal.", "open_app: Portal 2");
            t("Starteportal.", "open_app: Portal 2");
            t("spiel Portal", "open_app: Portal 2");
            t("schließe Portal", "close_app: Portal 2");
            t("starte Half-Life", "open_app: Half-Life 2");
            t("starte den Timer", "-");
            t("starte einen Podcast", "-");
            t("Fasses 2x2.", "calculate: was ist 2x2");
            t("startet Shovel Knight über Steam", "open_app: Shovel Knight");
            t("Startewarhammer 1 über Steam.", "open_app: Warhammer I");
            t("starte das Spielcivilization 6", "open_app: Civilization 6");
            t("Spielschovel Knight.", "open_app: Shovel Knight");
            t("startet morgen die Schule", "-");
            t("spiel was Schönes", "-");
            t("öffne Minecraft", "open_app: Minecraft Launcher");
            t("starte Minecraft über Steam", "open_app: Minecraft Legends");
            t("starte Tetris über Steam", "open_app: Tetris");
            t("schließe Civilization", "close_app: Civilization 6");
            t("öffne Steam", "-");
            t("Spiel meine Sommer-Playlist auf Apple Music ab.", "play_playlist: Sommer @Apple Music");
            t("spiele die Playlist Sommer ab", "play_playlist: Sommer");
            t("Ich spier meine Sommer Playlists auf Apple Music auf Shuffle ab.", "shuffle_playlist: Sommer @Apple Music");
            t("spiel mein Apple Music Playlist Sommer auf Apple Music ab.", "play_playlist: Sommer @Apple Music");
            t("kannst du meine Sommer Playlist auf Shuffle abspielen", "shuffle_playlist: Sommer");
            t("spiel die Playlist Top Hits in Apple Music im Shuffle Modus ab", "shuffle_playlist: Top Hits @Apple Music");
            t("Meine Sommer Playlist auf Shuffle auf Apple Music.", "shuffle_playlist: Sommer @Apple Music");
            t("Ich möchte die Playlist Sommer hören", "play_playlist: Sommer");
            t("erstelle eine Playlist mit Jazz", "-");
            t("welche Playlist ist die beste", "-");
            t("Playlist", "-");
            t("ffne Spotify.", "open_app: Spotify");
            t("Schmetterling auf Spanisch.", "translate: es | Schmetterling");
            t("erzähl einen Witz auf Englisch", "-");
            t("stell die Sprache auf Englisch", "-");
            t("was i's 1.000 minus 250.", "calculate: was ist 1.000 minus 250");
            t("Spotify.", "open_app: Spotify");
            List<string> claude = new List<string> { "Klohd", "Claude", "Klod" };
            Action<string, string> after = (text, expected) => Check("after the wake word: " + text, expected, Whisper.AfterWakeWord(claude, text, parser) ?? "-");
            after("Claude, öffne Spotify.", "öffne Spotify.");
            after("Klood öffne Spotify", "öffne Spotify");
            after("Clued.", "");
            after("Claudestadteportal.", "stadteportal.");
            t("stadteportal.", "open_app: Portal 2");
            t("macht die Musik lauter.", "volume_up");
            t("macht Oma heute Kuchen", "-");
            t("wie altes Angela Merkel.", "person: age | Angela Merkel");
            t("spiel meine Sommerplayer-List auf Shuffle ab.", "shuffle_playlist: Sommer");
            after("und dann los. Claude, erzähl einen Witz", "erzähl einen Witz");
            after("so Claude öffne Spotify", "öffne Spotify");
            after("ich habe Claude gefragt was er meint", "-");
            after("Die Cloud war laut, aber der Clown lachte.", "-");
            after("Klaus und Claudia waren im Kloster", "-");
            after("das klappt auch ohne Klotz", "-");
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

        static void TestCalculator(CommandParser parser)
        {
            Out.AppendLine("== Calculator");
            // As Whisper and Windows write it, the result and what is spoken.
            Action<string, string, string> t = (text, shown, said) =>
            {
                Reply r = Calculator.Read(text);
                Check(text, shown, r == null ? "-" : r.ToString());
                if (said != null) Check("  aloud", said, r == null ? "-" : r.Speech);
            };
            t("Was ist die Wurzel von 16?", "√16 = 4", "Die Wurzel aus 16 ist 4.");
            t("Was ist 2 mal 2?", "2 × 2 = 4", "2 mal 2 ist 4.");
            t("Was ist 20 plus 50?", "20 + 50 = 70", "20 plus 50 ist 70.");
            t("was ist zweimal zwei?", "2 × 2 = 4", "2 mal 2 ist 4.");
            t("was ist zwanzig plus fünfzig", "20 + 50 = 70", null);
            t("wie viel ist zweihundertfünfunddreißig minus einundzwanzig", "235 − 21 = 214", null);
            t("was ist fünf hundert zwanzig mal zwei", "520 × 2 = 1.040", "520 mal 2 ist 1040.");
            t("zwei tausend fünf hundert durch fünf", "2.500 ÷ 5 = 500", null);
            t("was ergibt 100 geteilt durch 3", "100 ÷ 3 = ≈ 33,3333", "100 geteilt durch 3 ist ungefähr 33,3333.");
            t("2x2", "2 × 2 = 4", null);
            t("Was ist 2*3+4?", "2 × 3 + 4 = 10", null);
            t("was ist 2 plus 3 mal 4", "2 + 3 × 4 = 14", null);
            t("(2+3)*4", "(2 + 3) × 4 = 20", "Das ergibt 20.");
            t("was ist 3 hoch 4", "3⁴ = 81", "3 hoch 4 ist 81.");
            t("was ist 5 zum Quadrat", "5² = 25", null);
            t("was sind 15 Prozent von 80", "15 % von 80 = 12", "15 Prozent von 80 ist 12.");
            t("was sind 15% von 80%?", "15 % von 80 = 12", null);
            t("200 plus 10 Prozent", "200 + 10 % = 220", null);
            t("was ist die Hälfte von 9", "½ von 9 = 4,5", "Die Hälfte von 9 ist 4,5.");
            t("was ist ein Drittel von 9", "⅓ von 9 = 3", null);
            t("was ist die Wurzel aus 2", "√2 = ≈ 1,4142", null);
            t("die dritte Wurzel aus 27", "∛27 = 3", null);
            t("was ist 3,5 mal 2", "3,5 × 2 = 7", null);
            t("was ist drei Komma eins vier mal zwei", "3,14 × 2 = 6,28", null);
            t("was ist 1.000 mal 1.000", "1.000 × 1.000 = 1.000.000", null);
            t("2 Millionen durch 4", "2.000.000 ÷ 4 = 500.000", null);
            t("was ist 5 minus 8", "5 − 8 = −3", "5 minus 8 ist minus 3.");
            t("was ist 1 geteilt durch 3 mal 3", "1 ÷ 3 × 3 = 1", null);
            t("0,1 + 0,2", "0,1 + 0,2 = 0,3", null);
            t("was ist 5 Fakultät", "5! = 120", null);
            t("rechne mal 7 mal 8", "7 × 8 = 56", null);
            t("was ist 5 durch 0", "5 ÷ 0: Durch null kann man nicht teilen.", null);
            t("was ist die Wurzel aus minus 4", "√−4: Aus einer negativen Zahl gibt es keine reelle Wurzel.", null);
            t("was ist 10 hoch 90", "10⁹⁰: Diese Zahl ist mir zu groß.", null);
            foreach (string none in "was ist 5|fünf|was ist die Wurzel|was ist ein Apfel plus eine Birne|wie spät ist es|es ist 10:30|was ist 5 plus|5 5 plus 2|was ist Liebe|minus 5|Portal 2|spiel 2 mal 2|von 5".Split('|')) t(none, "-", null);
            Check("as a command", "calculate: Was ist 2 mal 2", All(parser, "Was ist 2 mal 2?"));
            Check("after another command", "open_app: Spotify + calculate: was ist 2 plus 2", All(parser, "öffne Spotify und was ist 2 plus 2"));
            Check("on Discord it is a message", "discord_message: Alex | Was ist 2 plus 2", All(parser, "schreib Alex auf Discord: was ist 2 plus 2"));
            L.German = false;
            try
            {
                t("What's the square root of 16?", "√16 = 4", "The square root of 16 is 4.");
                t("what is two hundred and fifty times two", "250 × 2 = 500", null);
                t("what is twenty-five plus 5", "25 + 5 = 30", null);
                t("what is 1,000 divided by 8", "1,000 ÷ 8 = 125", null);
                t("15 percent of 80", "15% of 80 = 12", null);
                t("what is 3 to the power of 4", "3⁴ = 81", null);
                t("what is three point five times 2", "3.5 × 2 = 7", null);
                t("what time is it", "-", null);
            }
            finally { L.German = true; }
        }

        static void TestTranslator(CommandParser parser)
        {
            Out.AppendLine("== Translator");
            Action<string, string> t = (text, expected) => Check(text, expected, All(parser, text));
            t("Was heißt Hallo auf Englisch?", "translate: en | Hallo");
            t("Was heißt „Guten Morgen“ auf Spanisch?", "translate: es | Guten Morgen");
            t("wie sagt man ich habe Hunger auf Französisch", "translate: fr | ich habe Hunger");
            t("wie sagt man, guten Morgen auf Französisch.", "translate: fr | guten Morgen");
            t("wie sagt man auf Englisch Schmetterling", "translate: en | Schmetterling");
            t("Was heißt auf Italienisch danke?", "translate: it | danke");
            t("übersetze Guten Morgen ins Englische", "translate: en | Guten Morgen");
            t("Übersetze ins Englische: Wo ist der Bahnhof?", "translate: en | Wo ist der Bahnhof");
            t("übersetz mir bitte Hund auf Japanisch", "translate: ja | Hund");
            t("kannst du mir Apfel auf Türkisch übersetzen", "translate: tr | Apfel");
            t("was heißt butterfly auf Deutsch", "translate: de | butterfly");
            t("was ist Tisch auf Englisch", "translate: en | Tisch");
            t("öffne Spotify und was heißt Hallo auf Englisch", "open_app: Spotify + translate: en | Hallo");
            t("was heißt das auf Englisch", "-");
            t("was heißt Inflation", "-");
            t("was ist der Unterschied zwischen this und that auf Englisch", "-");
            t("wie heißt der Präsident von Frankreich", "-");
            Check("what most say", "I am hungry", Translator.Best("I am Hungry !", new[] { "I am Hungry !", "I am hungry", "I'm hungry. " }));
            Check("a single one", "Hello", Translator.Best("Hello", new string[0]));

            // The three services, played by a small web server on this PC.
            var config = new Config();
            var translator = new Translator(config);
            string seen = "", answer = "";
            int status = 200;
            using (var server = new System.Net.HttpListener())
            {
                string url = "http://localhost:" + FreePort() + "/";
                server.Prefixes.Add(url);
                server.Start();
                var thread = new System.Threading.Thread(() =>
                {
                    try
                    {
                        while (true)
                        {
                            var c = server.GetContext();
                            using (var reader = new StreamReader(c.Request.InputStream, Encoding.UTF8))
                                seen = c.Request.Url.AbsolutePath + c.Request.Url.Query + " " + (c.Request.Headers["Authorization"] ?? c.Request.Headers["X-goog-api-key"] ?? "no key") + " " + reader.ReadToEnd();
                            byte[] bytes = Encoding.UTF8.GetBytes(answer);
                            c.Response.StatusCode = status;
                            c.Response.OutputStream.Write(bytes, 0, bytes.Length);
                            c.Response.Close();
                        }
                    }
                    catch (Exception) { /* stopped */ }
                });
                thread.IsBackground = true;
                thread.Start();
                translator.MyMemoryUrl = url + "memory";
                translator.DeepLUrl = url + "deepl";
                translator.DeepLFreeUrl = url + "deeplfree";
                translator.GoogleUrl = url + "google";

                answer = "{\"responseData\":{\"translatedText\":\"It&#39;s\",\"match\":1,\"detectedLanguage\":\"de\"},\"responseStatus\":200,\"matches\":[]}";
                Reply r = translator.Answer("en | es ist");
                Check("MyMemory", "Es ist → Englisch: It's", r.ToString());
                Check("  aloud", "Es ist heißt auf Englisch: + It's (en)", r.Speech + " + " + r.Foreign + " (" + r.Language + ")");
                Check("  request", "/memory no key q=es%20ist&langpair=Autodetect%7Cen", seen);
                translator.Answer("de | butterfly");
                Check("  into German", "/memory no key q=butterfly&langpair=Autodetect%7Cde", seen);
                answer = answer.Replace("\"de\"", "\"pt\"");
                translator.Answer("en | Gift");
                Check("  wrongly detected", "/memory no key q=Gift&langpair=de%7Cen", seen);
                answer = "{\"responseData\":{\"translatedText\":\"PLEASE SELECT TWO DISTINCT LANGUAGES\"},\"responseStatus\":\"403\"}";
                Check("  refused", "MyMemory konnte das nicht übersetzen.", Error(() => translator.Answer("en | Wand")));
                answer = "{\"responseData\":{\"translatedText\":\"MYMEMORY WARNING: YOU USED ALL AVAILABLE FREE TRANSLATIONS FOR TODAY.\"},\"responseStatus\":\"429\"}";
                Check("  used up", "MyMemory lässt gerade keine weiteren Übersetzungen zu. Versuch es später noch einmal.", Error(() => translator.Answer("en | Hallo")));
                Check("  too long", "Das ist zu lang, um es auf einmal zu übersetzen.", Error(() => translator.Answer("en | " + new string('ü', 300))));

                config.TranslateWith = Translator.DeepL;
                Check("DeepL without a key", Translator.MyMemory, translator.Service);
                config.SetKey(Translator.DeepL, "abc:fx");
                Check("key is not readable", "False", config.DeepLKeyProtected.Contains("abc").ToString());
                answer = "{\"translations\":[{\"detected_source_language\":\"DE\",\"text\":\"Hello\"}]}";
                Check("DeepL", "Hallo → Englisch: Hello", translator.Answer("en | Hallo").ToString());
                Check("  request", "/deeplfree DeepL-Auth-Key abc:fx {\"text\":[\"Hallo\"],\"target_lang\":\"EN-US\",\"source_lang\":\"DE\"}", seen);
                config.SetKey(Translator.DeepL, "abc");
                translator.Answer("de | hello");
                Check("  paid key", "/deepl DeepL-Auth-Key abc {\"text\":[\"hello\"],\"target_lang\":\"DE\"}", seen);
                status = 403;
                Check("  wrong key", "DeepL nimmt den Schlüssel nicht an. Prüf ihn in den Einstellungen.", Error(() => translator.Answer("en | Hallo")));
                status = 456;
                Check("  used up", "DeepL lässt gerade keine weiteren Übersetzungen zu. Versuch es später noch einmal.", Error(() => translator.Answer("en | Hallo")));

                config.TranslateWith = Translator.Google;
                config.SetKey(Translator.Google, "xyz");
                status = 200;
                answer = "{\"data\":{\"translations\":[{\"translatedText\":\"狗\"}]}}";
                Check("Google", "Hund → Chinesisch: 狗", translator.Answer("zh | Hund").ToString());
                Check("  request", "/google xyz {\"q\":[\"Hund\"],\"target\":\"zh-CN\",\"format\":\"text\",\"source\":\"de\"}", seen);
                status = 400;
                answer = "{\"error\":{\"details\":[{\"reason\":\"API_KEY_INVALID\"}]}}";
                Check("  wrong key", "Google nimmt den Schlüssel nicht an. Prüf ihn in den Einstellungen.", Error(() => translator.Answer("en | Hallo")));
                server.Stop();
            }
            Check("no connection", "Ich erreiche Google gerade nicht. Prüf deine Internetverbindung.", Error(() => translator.Answer("en | Hallo")));
            L.German = false;
            try
            {
                t("How do you say good morning in Spanish?", "translate: es | good morning");
                t("translate where is the station into German", "translate: de | where is the station");
                t("what does Schmetterling mean in English", "translate: en | Schmetterling");
                t("What is hello in German?", "translate: de | hello");
                t("what is that in German", "-");
            }
            finally { L.German = true; }
            Check("numbers", "einhundert geteilt durch 3 ist ungefähr dreiunddreißig Komma drei drei drei drei.", NumberWords.Spell("100 geteilt durch 3 ist ungefähr 33,3333.", "de-DE"));
            Check("larger numbers", "fünfhunderteinundzwanzig, eintausendeins, eine Million zweihunderttausend, zwei Milliarden, neunzehnhundertneunundneunzig", NumberWords.Spell("521, 1001, 1.200.000, 2000000000, 1999", "de"));
            Check("dates and times", "Am dritten Mai um 14 Uhr 5, 20 Prozent, fünfhundert Euro, v2.0.4", NumberWords.Spell("Am 3. Mai um 14:05 Uhr, 20 %, 500 €, v2.0.4", "de"));
            Check("English numbers", "one thousand two hundred fifty-one point zero five", NumberWords.Spell("1,251.05", "en-US"));
            Check("sentences", "Guten Tag, ich bin es. | Heute ist der 3. Mai, z. B. ein Montag. | Bis dann!", string.Join(" | ", NaturalVoice.Parts("Guten Tag, ich bin es. Heute ist der 3. Mai, z. B. ein Montag. Bis dann!")));
        }


        static void TestPeople(CommandParser parser)
        {
            Out.AppendLine("== People");
            Action<string, string> t = (text, expected) => Check(text, expected, All(parser, text));
            t("Wann ist Albert Einstein geboren?", "person: born | Albert Einstein");
            t("Wann wurde Albert Einstein geboren?", "person: born | Albert Einstein");
            t("Wann wurde Donald Trump gewonnen?", "person: born | Donald Trump");
            t("Dann wurde gerade Donald Trump geboren.", "person: born | Donald Trump");
            t("wann hat Taylor Swift Geburtstag", "person: born | Taylor Swift");
            t("wann ist der Geburtstag von Taylor Swift", "person: born | Taylor Swift");
            t("wie alt ist Taylor Swift", "person: age | Taylor Swift");
            t("wann ist Goethe gestorben", "person: died | Goethe");
            t("wer war Marie Curie", "person: who | Marie Curie");
            t("wer ist die Bundeskanzlerin", "fact: government | Deutschland");
            t("wer ist da", "-");
            t("wann bin ich geboren", "-");
            t("wann ist meine Mutter geboren", "-");
            t("wie alt bist du", "-");
            t("wann ist das Spiel", "-");
            L.German = false;
            Check("when was Albert Einstein born?", "born | Albert Einstein", People.Read("when was Albert Einstein born"));
            Check("when is Taylor Swift's birthday", "born | Taylor Swift", People.Read("when is Taylor Swift's birthday"));
            Check("how old is Taylor Swift", "age | Taylor Swift", People.Read("how old is Taylor Swift"));
            Check("who is the president", "-", People.Read("who is the president") ?? "-");
            L.German = true;

            // Wikipedia, played by a small web server on this PC.
            string pages = "", seen = "";
            int asked = 0, status = 200;
            using (var server = new System.Net.HttpListener())
            {
                string url = "http://localhost:" + FreePort() + "/";
                server.Prefixes.Add(url);
                server.Start();
                System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        while (true)
                        {
                            var c = server.GetContext();
                            byte[] bytes;
                            if (c.Request.RawUrl.EndsWith(".png"))
                                using (var bmp = new System.Drawing.Bitmap(33, 41))
                                using (var m = new MemoryStream()) { bmp.Save(m, System.Drawing.Imaging.ImageFormat.Png); bytes = m.ToArray(); }
                            else
                            {
                                asked++;
                                seen = c.Request.QueryString["gsrsearch"];
                                bytes = Encoding.UTF8.GetBytes(seen.Contains("~") && !pages.Contains("FUZZY") ? "{}" : "{\"query\":{\"pages\":[" + pages + "]}}");
                            }
                            c.Response.StatusCode = status;
                            c.Response.OutputStream.Write(bytes, 0, bytes.Length);
                            c.Response.Close();
                        }
                    }
                    catch (Exception) { /* stopped */ }
                });
                Func<People> fresh = () => new People { Url = url, PictureHost = "localhost", Today = () => new DateTime(2026, 12, 27) };
                Func<int, string, string, string, string> page = (index, title, about, intro) => "{\"index\":" + index + ",\"title\":\"" + title + "\",\"description\":\"" + about + "\",\"extract\":\"" + intro + "\",\"thumbnail\":{\"source\":\"" + url + "p.png\"}}";
                Func<string, string> ask = request =>
                {
                    Reply r;
                    try { r = fresh().Answer(request); }
                    catch (UserError e) { return e.Message; }
                    return r == null ? "-" : r.Text + " | " + r.Detail + " | " + r.Speech;
                };
                pages = page(2, "Donald Trump Jr.", "Sohn", "Donald Trump Jr. (* 31. Dezember 1977 in New York) ist ein Unternehmer.") + "," + page(1, "Donald Trump", "Präsident", "Donald John Trump [ˈdɑnəld] (* 14. Juni 1946 in Queens, New York City) ist ein US-amerikanischer Politiker und Unternehmer. Er ist St. Nimmerlein.");
                Check("born", "14. Juni 1946 | 80 Jahre alt | Donald Trump wurde am 14. Juni 1946 geboren und ist 80 Jahre alt.", ask("born | Donald Trump"));
                Check("only the name is sent", "Donald Trump", seen);
                Check("age", "80 Jahre alt | * 14. Juni 1946 | Donald Trump ist 80 Jahre alt.", ask("age | Trump"));
                Check("who", "Präsident | * 14. Juni 1946 | Donald John Trump ist ein US-amerikanischer Politiker und Unternehmer.", ask("who | Donald Trump"));
                Check("still alive", "lebt noch | * 14. Juni 1946 | Laut Wikipedia lebt Donald Trump noch.", ask("died | Donald Trump"));
                Check("somebody else", "-", ask("born | Max Mustermann"));
                var people = fresh();
                asked = 0;
                Reply first = people.Answer("born | Donald Trump");
                people.Answer("age | Donald Trump");
                Check("picture", "33x41", first.Picture == null ? "none" : first.Picture.Width + "x" + first.Picture.Height);
                Check("asked once", "1", asked.ToString());
                Check("no picture from elsewhere", "none", new People { Url = url }.Answer("born | Donald Trump").Picture == null ? "none" : "one");
                pages = page(1, "Albert Einstein", "Physiker", "Albert Einstein (* 14. März 1879 in Ulm; † 18. April 1955 in Princeton) war ein Physiker.");
                Check("born and died", "14. März 1879 | † 18. April 1955 | Albert Einstein wurde am 14. März 1879 geboren und ist am 18. April 1955 gestorben.", ask("born | Albert Einstein"));
                Check("died", "18. April 1955 | wurde 76 Jahre alt | Albert Einstein ist am 18. April 1955 gestorben.", ask("died | Einstein"));
                pages = page(1, "Johann Sebastian Bach", "Komponist", "Johann Sebastian Bach (* 21. Märzjul. / 31. März 1685greg. in Eisenach; † 28. Juli 1750 in Leipzig) war ein Komponist.");
                Check("two calendars", "31. März 1685 | † 28. Juli 1750", ask("born | Bach").Split(new[] { " | Joh" }, StringSplitOptions.None)[0]);
                pages = page(1, "Gaius Iulius Caesar", "Feldherr", "Gaius Iulius Caesar (* 13. Juli 100 v. Chr. in Rom; † 15. März 44 v. Chr. ebenda) war ein Feldherr.");
                Check("before Christ", "13. Juli 100 v. Chr. | † 15. März 44 v. Chr.", ask("born | Julius Caesar").Split(new[] { " | Gai" }, StringSplitOptions.None)[0]);
                pages = page(1, "Erde", "Planet", "Die Erde ist der dritte Planet.") + "," + page(2, "Erika Erde", "Autorin", "Erika Erde (* 1950 in Ulm) ist eine Autorin.");
                asked = 0;
                Check("no person", "-", ask("age | Erde"));
                Check("and nobody with a similar name", "1", asked.ToString());
                pages = "";
                Check("nothing found", "-", ask("born | Xyzabc"));
                pages = page(1, "Angela Merkel", "FUZZY", "Angela Dorothea Merkel (geb. Kasner; * 17. Juli 1954 in Hamburg) ist eine Politikerin.");
                Check("spelled by ear", "17. Juli 1954", ask("born | Angela Merkl").Split('|')[0].Trim());
                status = 429;
                Check("too many", "True", ask("born | Donald Trump").Contains("in einer Minute").ToString());
                status = 200;
                L.German = false;
                pages = page(1, "Donald Trump", "President", "Donald John Trump (born June 14, 1946) is an American politician. He is.");
                Check("English", "June 14, 1946 | 80 years old | Donald Trump was born on June 14, 1946 and is 80 years old.", ask("born | Donald Trump"));
                pages = page(1, "Elizabeth II", "Queen", "Elizabeth II (Elizabeth Alexandra Mary; 21 April 1926 – 8 September 2022) was Queen.");
                Check("English, died", "September 8, 2022 | lived to be 96 | Elizabeth II died on September 8, 2022.", ask("died | Elizabeth II"));
                L.German = true;
            }
            Check("date aloud", "am vierzehnten Juni neunzehnhundertsechsundvierzig", NumberWords.Spell("am 14. Juni 1946", "de-DE"));
            Check("today aloud", "der siebenundzwanzigste Dezember zweitausendsechsundzwanzig", NumberWords.Spell("der 27. Dezember 2026", "de-DE"));
            Check("the first", "am ersten Mai", NumberWords.Spell("am 1. Mai", "de-DE"));
            Check("old year", "am ersten Mai vierzehnhundertzweiundfünfzig", NumberWords.Spell("am 1. Mai 1452", "de-DE"));
            Check("English date", "on June fourteenth, nineteen forty-six", NumberWords.Spell("on June 14, 1946", "en-US"));
            Check("English year", "in March two thousand five", NumberWords.Spell("in March 2005", "en-US"));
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
            Func<string, string, string> wakeCheck = (whisperText, windows) => Whisper.Compare(whisperText, new HeardEventArgs { CheckWakeWord = true, Text = windows }, wake, parser) ?? "ignored";
            Check("one letter missing", "wie spät ist es?", wakeCheck("Claud, wie spät ist es?", "wie spät ist es"));
            Check("sounds alike, same question", "was sind 15% von 80?", wakeCheck("Clut, was sind 15% von 80?", "das sind fünfzehn Prozent von achtzig"));
            Check("sounds alike, another question", "ignored", wakeCheck("Clut, was sind 15% von 80?", "das sind fünf"));
            Check("sounds alike, but a command", "ignored", wakeCheck("Clut, öffne Spotify.", "öffne Spotify"));
            Check("someone else", "ignored", wakeCheck("Klaus, was ist 2 plus 2?", "was ist zwei plus zwei"));
            Check("wake word again at the end", "starte Civilization 6 über Steam.", Voice.WithoutRepeats(wake, "starte Civilization 6 über Steam. Claude?"));
            Check("wake word twice", "öffne YouTube", Voice.WithoutRepeats(wake, "Claude, öffne YouTube"));
            Check("the app Claude", "öffne Claude.", Voice.WithoutRepeats(wake, "öffne Claude."));
            Check("one letter off", "mach lauter", compare("Mach laute.", "mach lauter"));
            Check("Whisper knows better", "öffne Discord.", compare("öffne Discord.", "öffne die Scott"));
            Check("known command, guess far off", "öffne YouTube.", compare("öffne YouTube.", "und lässt sie knapp"));
            Check("known command, but only a noise", "ignored", compare("öffne YouTube.", "hm der"));
            Check("game, spelled by ear", "starte Portal", compare("Stattepotter.", "starte Portal"));
            Check("game, spelled by ear again", "starte Portal", compare("Starzeporte.", "starte Portal"));
            Check("not that game", "öffne das Protokoll.", Whisper.Compare("öffne das Protokoll.", new HeardEventArgs { Text = "öffne Portal" }, wake, parser));
            Check("a question, not a game", "Stadt Porto, wo liegt das?", compare("Stadt Porto, wo liegt das?", "starte Portal"));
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
                t("Claude, wie viel Speicherplatz habe ich noch auf der Festplatte", "pc_info: disk");
                t("Claude, öffne Discord und danach Spotify", "open_app: Discord + open_app: Spotify");
                t("Claude, öffne Spotify und Discord", "open_app: Spotify + open_app: Discord");
                t("Claude, halte die Musik an", "media_pause: music");
                t("Claude, pausiere das Video", "media_pause: video");
                t("Claude, Pause", "media_pause");
                t("Claude, spiele Atemlos von Helene Fischer auf Spotify ab", "play_song: Atemlos von Helene Fischer @Spotify");
                t("Claude, spiel meine Sommer Playlist auf Spotify auf Shuffle", "shuffle_playlist: Sommer @Spotify");
                t("Claude, schreibe Alex auf Discord, dass ich heute später komme", "discord_message: Alex | Ich komme heute später");
                t("Claude, öffne Spotify", "open_app: Spotify");
                t("Claude, was ist die Wurzel von 16", "calculate: Was ist die Wurzel von 16");
                t("Claude, was ist 20 plus 50", "calculate: Was ist 20 plus 50");
                t("Claude, was heißt Hallo auf Englisch", "translate: en | Hallo");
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

        /// <summary>The wake word model: recordings through the same steps as the sound from the microphone.</summary>
        static void TestWakeWord()
        {
            Out.AppendLine("== Wake word model" + (WakeSpotter.Installed ? "" : " is not set up, skipped"));
            if (!WakeSpotter.Installed) return;
            foreach (string wake in new[] { "Claude", "Computer" })
                using (var listener = new WakeListener(new[] { wake }, WakeSpotter.Threshold))
                {
                    string got = "";
                    listener.Spotted += clip => got += "heard ";
                    listener.OnlyWakeWord += () => got += "alone ";
                    listener.Said += (wav, seconds, withWord) => got += withWord ? "sentence " : "without ";
                    var random = new Random(1);
                    Action<string, string> t = (text, expected) =>
                    {
                        got = "";
                        // As from a microphone: it is never completely silent.
                        short[] said = text.Length == 0 ? new short[0] : Speak(text), all = new short[WakeSpotter.Rate * 3 + said.Length];
                        for (int i = 0; i < all.Length; i++) all[i] = (short)((i >= WakeSpotter.Rate && i - WakeSpotter.Rate < said.Length ? said[i - WakeSpotter.Rate] * 0.8 : 0) + random.Next(-25, 25));
                        listener.Feed(all);
                        Check(wake + ": " + (text.Length == 0 ? "silence" : text), expected, got.Trim());
                    };
                    t(wake, "heard alone");
                    t(wake + ", wie spät ist es", "heard sentence");
                    t("Ich mache das gleich fertig. " + wake + ", öffne den Rechner", "heard sentence");
                    t("Heute wird es überwiegend wolkig, am Nachmittag auch mal sonnig.", "");
                    t("", "");
                    listener.WaitForSentence();
                    t("Wie spät ist es", "without");
                    listener.WaitForSentence();
                    t("", "");
                    listener.Cancel();
                    t("Wie spät ist es", "");
                }
        }

        static short[] Speak(string text)
        {
            using (var synth = new SpeechSynthesizer())
            using (var sound = new MemoryStream())
            {
                synth.SelectVoiceByHints(VoiceGender.NotSet, VoiceAge.NotSet, 0, new System.Globalization.CultureInfo("de-DE"));
                synth.SetOutputToAudioStream(sound, new SpeechAudioFormatInfo(WakeSpotter.Rate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
                synth.Speak(text);
                synth.SetOutputToNull();
                var samples = new short[sound.Length / 2];
                Buffer.BlockCopy(sound.ToArray(), 0, samples, 0, samples.Length * 2);
                return samples;
            }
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
                t("wie wird morgen das Wetter in Hamburg", "weather: 1 | Hamburg");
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
