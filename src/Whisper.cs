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
        // Whisper always looks at 30 seconds, which are 1500 steps. Less is much faster and enough for short
        // clips: 512 understood 55 recordings as well as 768 and took a fifth less time.
        static int Context(double seconds)
        {
            return seconds < 9 ? 512 : seconds < 14 ? 768 : 0;
        }

        readonly string exe, model, language, prompt;

        Whisper(string exe, string model, Config config, AppIndex apps)
        {
            this.exe = exe;
            this.model = model;
            language = config.Culture.Split('-')[0];
            // Words Whisper should expect. It also makes it spell the wake word the way we do.
            string wake = config.WakeWord.Replace("\"", "").Replace("\\", "");
            prompt = wake + L.T(", open YouTube. ", ", öffne YouTube. ") + wake + L.T(", when was Albert Einstein born? ", ", wann ist Albert Einstein geboren? ") + wake + L.T(", search for Minecraft.", ", suche nach Minecraft.") + " Discord, Spotify, Steam, Chrome, GitHub, PowerShell, Apple Music, Playlist auf Shuffle.";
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
            string model = File.Exists(exe) ? Directory.GetFiles(dir, "ggml-*.bin").OrderBy(f => f).FirstOrDefault() : null;
            return model == null && !WhisperServer.Installed ? null : new Whisper(exe, model, config, apps);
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
                if (!Voice.StripWakeWord(wakeWords, text, out rest) && !StripAlmost(wakeWords, text, heard.Text, parser, out rest)) return null;
                text = rest;
            }
            else if (heard.AudioHasWakeWord) text = CutWakeWord(text, wakeWords, guess);
            // A known command may sound quite different to Windows, but there must have been about as much speech.
            text = Voice.WithoutRepeats(wakeWords, text);
            if (heard.UnclearGuess != null && !Resembles(text, guess) && (parser.ParseAll(text) == null || guess.Length < 8 || guess.Length * 2 < text.Length)) return null;
            // "mach laute" is no command, but Windows heard "mach lauter".
            Command known = parser.ParseAll(text) == null ? parser.Parse(guess) : null;
            if (known == null || known.HasFreeText) return text;
            // "Stattepotter" and "Starzeporte" is what Whisper makes of "starte Portal". Windows knows the names.
            bool open = known.Type == "open_app" && text.Length < guess.Length * 1.5 && !text.Contains("?");
            bool clear = Regex.IsMatch(text, Phrases.Current.OpenOrClose, RegexOptions.IgnoreCase);
            return Resembles(text, guess, !open ? 0.8 : clear ? 0.6 : 0.35) ? guess : text;
        }

        /// <summary>
        /// "Claud, wie spät ist es" is one letter off. "Clut, was ist 2 plus 2" sounds alike, which is enough when
        /// Windows heard the same question: nothing but an answer comes from it. "Klaus" stays a name.
        /// </summary>
        static bool StripAlmost(IList<string> wakeWords, string text, string heardByWindows, CommandParser parser, out string rest)
        {
            rest = "";
            Match m = Regex.Match(text, @"^(\p{L}+)[,.!:]? (.+)$");
            if (!m.Success) return false;
            string first = m.Groups[1].Value.ToLowerInvariant();
            rest = m.Groups[2].Value;
            foreach (string wake in wakeWords.Where(w => w.Length >= 4 && !w.Contains(" ")).Select(w => w.ToLowerInvariant()))
            {
                if (first + "e" == wake || wake + "e" == first) return true;
                string a = Sound(first), b = Sound(wake);
                if (a.Length == 0 || a.Last() != b.Last() || Names.Distance(a, b) > 1) continue;
                string question = Question(rest, parser);
                if (question != null && question == Question(heardByWindows, parser)) return true;
            }
            return false;
        }

        /// <summary>
        /// What was said after the wake word, or null when it is not there. For recordings in which the wake word model
        /// has already heard it, so "Klood", "Clut" and "Plot" count for "Claude", but "Klaus" does not.
        /// </summary>
        public static string AfterWakeWord(IList<string> wakeWords, string text, CommandParser parser)
        {
            string[] words = text.Split(' ');
            string[] wakes = wakeWords.Select(w => Bones(w.Split(' ').Last())).Distinct().ToArray();
            string rest = null;
            int at = Array.FindIndex(words.Select((w, i) => string.Join(" ", words.Skip(i))).ToArray(), s => Voice.StripWakeWord(wakeWords, s, out rest));
            if (at < 0)
            {
                // "Claudestadteportal"
                string glued = wakeWords.FirstOrDefault(w => w.Length > 4 && text.Length > w.Length && text.StartsWith(w, StringComparison.CurrentCultureIgnoreCase));
                if (glued != null && parser.ParseAll(text.Substring(glued.Length)) != null) return text.Substring(glued.Length);
                at = Array.FindIndex(words, w => wakes.Any(wake => Alike(Bones(w), wake)));
                // "die Cloud war laut" is not about us.
                if (at < 0 || at > 0 && Regex.IsMatch(words[at - 1], "^(?:der|die|das|dem|den|eine?|the|an?|my|meine?)$", RegexOptions.IgnoreCase)) return null;
                rest = string.Join(" ", words.Skip(at + 1));
            }
            // "ich habe Claude gefragt" talks about it. In the middle of a sentence only a known command counts.
            bool begins = at == 0 || ".,!?;:".Contains(words[at - 1].Last()) || at == 1 && words[at].EndsWith(",");
            return begins || rest.Length > 0 && parser.ParseAll(rest) != null ? rest : null;
        }

        /// <summary>
        /// Was that sentence meant for us? The large model expects the wake word and sometimes hears it in "Klaus und
        /// Claudia waren ...". So before a free sentence is sent to Claude, it listens again without expecting anything.
        /// </summary>
        public bool MeantForUs(byte[] wav, string rest)
        {
            return !AboutOthers(rest, Clean(WhisperServer.Transcribe(wav, language, "") ?? ""));
        }

        /// <param name="rest">What came after the wake word.</param>
        /// <param name="plain">The whole sentence, heard without expecting the wake word.</param>
        public static bool AboutOthers(string rest, string plain)
        {
            // Without that expectation, "Claude" often becomes "Claudi", "Klar" or "Glaubt", but not "Klaus".
            string goesOn = L.T("(?:and|was|were|said|had)", "(?:und|war|waren|sagte|meinte|hatte|hatten)");
            return Regex.IsMatch(rest, "^" + goesOn + @"\b", RegexOptions.IgnoreCase) || Regex.IsMatch(plain, @"^\W*(?:Klaus\b|\w+ " + goesOn + @"\b)", RegexOptions.IgnoreCase);
        }

        /// <summary>
        /// Listens to the wake word itself once more, in about 0.1 seconds. The small wake word model also takes "die Cloud",
        /// "aufs Klo" and "klaut" for "Claude". Null without the large model.
        /// </summary>
        public bool? HearsWakeWord(byte[] wav, IList<string> wakeWords)
        {
            // Offering the words that sound alike makes it decide between them instead of always writing "Claude".
            string choice = wakeWords.Contains("Claude", StringComparer.OrdinalIgnoreCase) ? L.T("Klaus, Claude, clear, cloud, loud, clothes.", "Klaus, Claude, klar, Cloud, laut, glaube.") : wakeWords[0] + ".";
            string text = WhisperServer.Transcribe(Wav.WithSilence(wav), language, choice);
            if (text == null) return null;
            text = Clean(text);
            // In noise it sometimes only repeats the choice. "Klaus, Claude" is still its way to say that it was one of them.
            string[] offered = choice.Split(',');
            if (offered.Length > 2 && text.StartsWith(string.Join(",", offered.Take(3)))) return false;
            return offered.Length > 2 && text.StartsWith(string.Join(",", offered.Take(2))) || IsWakeWord(wakeWords, text);
        }

        /// <summary>Is the wake word in these few words, and not as "die Cloud" or "das klaut er"?</summary>
        public static bool IsWakeWord(IList<string> wakeWords, string text)
        {
            string[] words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), wakes = wakeWords.Select(w => Bones(w.Split(' ').Last())).Distinct().ToArray();
            string rest;
            for (int i = 0; i < words.Length; i++)
            {
                string word = Bones(words[i]);
                bool exact = wakes.Contains(word) || Voice.StripWakeWord(wakeWords, string.Join(" ", words.Skip(i)), out rest);
                // "Claude, wer hat" is sometimes written as "Cloudware hat": the question word was joined to it.
                Match joined = Regex.Match(words[i], @"^(\p{L}{4,})w\p{L}{2,}\W*$", RegexOptions.IgnoreCase);
                bool merged = i == 0 && joined.Success && wakes.Contains(Bones(joined.Groups[1].Value));
                if (!exact && !merged && !(i == 0 && (wakes.Any(w => Alike(word, w)) || wakes.Any(w => Near(word, w)) && !SomethingElse(words)))) continue;
                if (i > 0 && Regex.IsMatch(words[i - 1], @"^(?:der|die|das|dem|den|des|eine?[rnms]?|mein\w*|dein\w*|unser\w*|diese\w*|dass|zur|zum|im|the|an?|my|your|our|this|that|of)$", RegexOptions.IgnoreCase)) continue;
                return true;
            }
            return false;
        }

        /// <summary>A single word is often misheard: "Clutch", "Klotz" and "Klaus" for "Claude".</summary>
        static bool Near(string word, string wake)
        {
            return word.Length > 2 && wake.Length > 3 && word.Substring(0, 2) == wake.Substring(0, 2) && Names.Distance(word, wake) <= 1;
        }

        /// <summary>
        /// Words that people do begin a sentence with. "Klaus" counts alone or before a question or request, "Klo" only before
        /// one, and "klar" only before a question, because "klar, mach ich" is usual.
        /// </summary>
        static bool SomethingElse(string[] words)
        {
            string first = Regex.Replace(words[0].ToLowerInvariant(), @"[^\p{L}]", ""), next = string.Join(" ", words.Skip(1));
            if (Regex.IsMatch(first, "^(?:klare[nrsm]?|klos|kloß|clown|close|closed|clothes|cloth|clock|clear|club|klub|claudia|claudius|claudine)$")) return true;
            if (first == "klar") return !Request.Asks(next);
            if (first == "klo" || first == "claudi") return !Request.Begins(next);
            return first == "klaus" && next.Length > 0 && !Request.Begins(next);
        }

        static bool Alike(string a, string b)
        {
            return a.Length > 1 && b.Length > 1 && a.Last() == b.Last() && (a == b || a.Length > 2 && a.Length == b.Length && Names.Distance(a, b) <= 1);
        }

        /// <summary>Only how it sounds: "Claude", "Klood" and "Clued" are all "clod".</summary>
        static string Bones(string word)
        {
            string s = Regex.Replace(word.ToLowerInvariant(), @"[^\p{L}]", "");
            s = Regex.Replace(s.Replace("ck", "c").Replace('k', 'c').Replace('t', 'd').Replace("ph", "f").Replace("w", "v"), "(?<=.)h|(?<=[^aeiouäöüy])e$", "");
            return Regex.Replace(Regex.Replace(s, "[aeiouäöüy]+", "o"), @"(.)\1", "$1");
        }

        static string Sound(string word)
        {
            return Regex.Replace(word.Replace('k', 'c').Replace('t', 'd'), "h|e$", "");
        }

        static string Question(string text, CommandParser parser)
        {
            List<Command> all = parser.ParseAll(text);
            if (all == null || all.Count != 1 || !all[0].IsQuestion) return null;
            return all[0].Type == Command.Calculate ? Calculator.Read(all[0].Value).Question : all[0].Value.ToLowerInvariant();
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
            string large = WhisperServer.Transcribe(wav, language, prompt);
            if (large != null) return Clean(large);
            if (model == null) throw new InvalidOperationException(L.T("The speech model is still loading. Try again in a moment.", "Das Sprachmodell lädt noch. Versuch es gleich noch einmal."));
            string file = Path.Combine(Path.GetTempPath(), "heypc-" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                File.WriteAllBytes(file, wav);
                int threads = Math.Max(1, Math.Min(8, Environment.ProcessorCount / 2));
                string args = "-m \"" + model + "\" -f \"" + file + "\" -l " + language + " -t " + threads + " -nt -np -sns" +
                    (Context(seconds) > 0 ? " -ac " + Context(seconds) : "") + " --prompt \"" + prompt + "\"";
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
