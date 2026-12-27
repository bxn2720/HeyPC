using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace HeyPC
{
    /// <summary>
    /// Optional, more accurate recognition for free speech with whisper.cpp, also offline.
    /// Used when setup-whisper.cmd has put the program and a model into the folder "whisper".
    /// </summary>
    public class Whisper
    {
        const int TimeoutMs = 30000;
        // Whisper always looks at 30 seconds. Half of that is much faster and enough for short clips.
        const int HalfContext = 768;
        const double HalfContextSeconds = 14;

        readonly string exe, model, language, prompt;

        Whisper(string exe, string model, Config config, AppIndex apps)
        {
            this.exe = exe;
            this.model = model;
            language = config.Culture.Split('-')[0];
            // Words Whisper should expect. It also makes it spell the wake word the way we do.
            string wake = config.WakeWord.Replace("\"", "").Replace("\\", "");
            prompt = wake + L.T(", open YouTube. ", ", öffne YouTube. ") + wake + L.T(", search for Minecraft.", ", suche nach Minecraft.") + " Discord, Spotify, Steam, Chrome, GitHub, PowerShell, Apple Music, Playlist auf Shuffle.";
            // Names of games are hard to spell. Whisper reads only the last 200 tokens or so, hence the limit.
            string games = "";
            foreach (string game in apps.Games)
                if (games.Length + game.Length < 400) games += (games.Length > 0 ? ", " : " ") + Regex.Replace(game, "[\"\\\\]", "");
            if (games.Length > 0) prompt = games.TrimStart() + ". " + prompt;
        }

        /// <summary>Returns null when Whisper is not set up.</summary>
        public static Whisper Find(Config config, AppIndex apps)
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "whisper");
            string exe = Path.Combine(dir, "whisper-cli.exe");
            if (!File.Exists(exe)) return null;
            string model = Directory.GetFiles(dir, "ggml-*.bin").OrderBy(f => f).FirstOrDefault();
            return model == null ? null : new Whisper(exe, model, config, apps);
        }

        /// <summary>Known commands run at once. Whisper is for what Windows is bad at: free speech.</summary>
        public static bool ShouldHear(HeardEventArgs heard, CommandParser parser)
        {
            if (heard.Audio == null) return false;
            List<Command> known = parser.ParseAll(heard.Text);
            return known == null || known.Count > 1 || known[0].HasFreeText;
        }

        /// <summary>
        /// The command without the wake word, "" when there was no speech, or null when
        /// it was not a command after all.
        /// </summary>
        public string Understand(HeardEventArgs heard, IList<string> wakeWords, CommandParser parser)
        {
            return Compare(Transcribe(heard.Audio, heard.Seconds), heard, wakeWords, parser);
        }

        /// <summary>Puts together what Whisper and Windows heard.</summary>
        public static string Compare(string text, HeardEventArgs heard, IList<string> wakeWords, CommandParser parser)
        {
            string guess = heard.UnclearGuess ?? heard.Text, rest;
            if (heard.CheckWakeWord)
            {
                if (!Voice.StripWakeWord(wakeWords, text, out rest)) return null;
                text = rest;
            }
            else if (heard.AudioHasWakeWord) text = CutWakeWord(text, wakeWords, guess);
            // A known command may sound quite different to Windows, but there must have been about as much speech.
            text = Voice.WithoutRepeats(wakeWords, text);
            if (heard.UnclearGuess != null && !Resembles(text, guess) && (parser.ParseAll(text) == null || guess.Length < 8 || guess.Length * 2 < text.Length)) return null;
            // "mach laute" is no command, but Windows heard "mach lauter".
            Command known = parser.ParseAll(text) == null ? parser.Parse(guess) : null;
            return known != null && !known.HasFreeText && Resembles(text, guess, 0.8) ? guess : text;
        }

        /// <summary>Compares pairs of letters, so "öffne Jodjubel" still counts as "öffne YouTube".</summary>
        public static bool Resembles(string a, string b, double needed = 0.35)
        {
            List<string> x = LetterPairs(a), y = LetterPairs(b);
            if (x.Count == 0 || y.Count == 0) return false;
            int total = x.Count + y.Count, same = 0;
            foreach (string pair in x) if (y.Remove(pair)) same++;
            return 2.0 * same / total >= needed;
        }

        static List<string> LetterPairs(string s)
        {
            var pairs = new List<string>();
            foreach (Match m in Regex.Matches((s ?? "").ToLowerInvariant(), @"\w+"))
                for (int i = 0; i + 1 < m.Value.Length; i++) pairs.Add(m.Value.Substring(i, 2));
            return pairs;
        }

        /// <summary>Returns the spoken text, or "" when there was no speech.</summary>
        public string Transcribe(byte[] wav, double seconds)
        {
            string file = Path.Combine(Path.GetTempPath(), "heypc-" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                File.WriteAllBytes(file, wav);
                int threads = Math.Max(1, Math.Min(8, Environment.ProcessorCount / 2));
                string args = "-m \"" + model + "\" -f \"" + file + "\" -l " + language + " -t " + threads + " -nt -np -sns" +
                    (seconds < HalfContextSeconds ? " -ac " + HalfContext : "") + " --prompt \"" + prompt + "\"";
                var info = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8
                };
                using (var p = Process.Start(info))
                {
                    // It only runs for a moment, but next to a game that would take almost twice as long.
                    try { p.PriorityClass = ProcessPriorityClass.High; } catch (Exception) { /* just slower */ }
                    Task<string> output = p.StandardOutput.ReadToEndAsync();
                    p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(TimeoutMs))
                    {
                        try { p.Kill(); } catch (Exception) { }
                        throw new TimeoutException(L.T("Whisper does not respond.", "Whisper antwortet nicht."));
                    }
                    if (p.ExitCode != 0) throw new InvalidOperationException(L.T("Whisper failed (", "Whisper ist fehlgeschlagen (") + p.ExitCode + ").");
                    return Clean(output.Result);
                }
            }
            finally
            {
                // The recording exists only while Whisper reads it.
                try { File.Delete(file); } catch (IOException) { }
            }
        }

        /// <summary>Removes sound notes like [Musik] and what Whisper tends to invent when nobody speaks.</summary>
        public static string Clean(string text)
        {
            text = Regex.Replace(text ?? "", @"\[[^\]]*\]|\([^)]*\)|\*[^*]*\*|♪", " ");
            text = Regex.Replace(text, @"\s+", " ").Trim();
            if (Regex.IsMatch(text, @"^(Untertitel|Vielen Dank(?: fürs Zuschauen)?[.!]*$|Thank you(?: (?:very much|for watching))?[.!]*$|Thanks for watching|Subtitles|Copyright)", RegexOptions.IgnoreCase)) return "";
            return text.Any(char.IsLetterOrDigit) ? text : "";
        }

        /// <summary>
        /// Cuts the wake word off. Whisper may spell it differently ("Cloud", "Klug"), so the text
        /// Windows heard after the wake word helps to decide whether the first word belongs to it.
        /// </summary>
        public static string CutWakeWord(string text, IList<string> wakeWords, string heardByWindows)
        {
            string rest;
            if (Voice.StripWakeWord(wakeWords, text, out rest)) return rest;

            string[] words = text.Split(' ');
            int count = wakeWords[0].Split(' ').Length;
            if (words.Length <= count) return text;
            string firstCommandWord = FirstWord(heardByWindows);
            if (firstCommandWord.Length > 0 && FirstWord(words[0]) == firstCommandWord) return text;
            return string.Join(" ", words.Skip(count));
        }

        static string FirstWord(string s)
        {
            Match m = Regex.Match(s ?? "", @"\w+");
            return m.Success ? m.Value.ToLowerInvariant() : "";
        }
    }
}
