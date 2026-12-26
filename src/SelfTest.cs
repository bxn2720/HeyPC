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
    /// HeyPC.exe --selftest [logfile]
    /// Lets the Windows voice speak commands into WAV files and runs those through the real
    /// recognizer. Uses neither microphone nor speakers, and executes nothing on the PC.
    /// </summary>
    static class SelfTest
    {
        static readonly StringBuilder Out = new StringBuilder();
        static int failed;

        public static int Run(string logFile)
        {
            try
            {
                var apps = new AppIndex(new Dictionary<string, string>
                {
                    { "Google Chrome", "a" }, { "Rechner", "b" }, { "Spotify", "c" }, { "Editor", "d" },
                    { "Discord", "e" }, { "Paint", "f" }, { "Paint 3D", "g" }
                });
                var parser = new CommandParser(apps);
                TestParser(parser);
                TestPlan();
                TestClaude(apps);
                TestSpeech(new Config(), apps, parser, "Claude");
                TestSpeech(new Config { WakeWord = "Computer", WakeVariants = "" }, apps, parser, "Computer");
                TestSpeech(new Config { WakeWord = "Jarvis", WakeVariants = Config.SuggestVariants("Jarvis") }, apps, parser, "Jarvis");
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

        static void Check(string name, string expected, string actual)
        {
            bool ok = expected == actual;
            if (!ok) failed++;
            Out.AppendLine((ok ? "ok    " : "FAIL  ") + name + "  ->  " + actual + (ok ? "" : "   (expected " + expected + ")"));
        }

        static void TestParser(CommandParser parser)
        {
            Out.AppendLine("== Parser");
            Action<string, string> t = (text, expected) =>
            {
                Command c = parser.Parse(text);
                Check(text, expected, c == null ? "-" : c.ToString());
            };
            t("öffne Chrome", "open_app: Google Chrome");
            t("Bitte öffne den Taschenrechner.", "open_app: Rechner");
            t("mach Spotify auf", "open_app: Spotify");
            t("öffne Paint", "open_app: Paint");
            t("öffne den Ordner Downloads", "open_folder: Downloads");
            t("öffne YouTube", "open_url: https://www.youtube.com");
            t("öffne Quatschprogramm", "-");
            t("schließe Discord", "close_app: Discord");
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

                var config = new Config();
                config.SetApiKey("test-key");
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
                    var german = synth.GetInstalledVoices().FirstOrDefault(v => v.VoiceInfo.Culture.Name == "de-DE");
                    if (german != null) synth.SelectVoice(german.VoiceInfo.Name);
                    synth.SetOutputToWaveFile(wav, new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
                    var prompt = new PromptBuilder(new System.Globalization.CultureInfo("de-DE"));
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
