using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Speech.Recognition;
using System.Text.RegularExpressions;

namespace HeyPC
{
    public class HeardEventArgs : EventArgs
    {
        /// <summary>Only the wake word was said, the command comes next.</summary>
        public bool WakeOnly;
        public string Text = "";
        /// <summary>Other things the recognizer thought it might have been.</summary>
        public List<string> Alternatives = new List<string>();
        public double Confidence;
        /// <summary>The phrase as a WAV file, for Whisper. Null when Whisper is not used.</summary>
        public byte[] Audio;
        public double Seconds;
        /// <summary>About when the phrase began.</summary>
        public DateTime Started = DateTime.Now;
        /// <summary>The recording starts with the wake word.</summary>
        public bool AudioHasWakeWord;
        /// <summary>Windows is not sure about the wake word: only counts if Whisper hears it too.</summary>
        public bool CheckWakeWord;
        /// <summary>
        /// Windows could not make it out, this is its best guess and Text is empty. Whisper invents
        /// sentences when nobody speaks, so its text only counts if it resembles this guess.
        /// </summary>
        public string UnclearGuess;
    }

    /// <summary>
    /// Offline wake word and command recognition, using the recognizer built into Windows.
    /// Asleep, only phrases that begin with the wake word count. After the wake word alone,
    /// the next phrase counts without it.
    /// </summary>
    public class Voice : IDisposable
    {
        readonly SpeechRecognitionEngine engine;
        readonly List<string> wakeWords;
        readonly double minConfidence;
        readonly List<Grammar> awakeGrammars = new List<Grammar>();
        // How strongly free speech competes with our own phrases.
        const float AsleepWeight = 0.5f, AwakeWeight = 0.1f;
        readonly Grammar background;
        const double MinSeconds = 0.6;
        bool awake;
        HeardEventArgs rejected; // for RecognizeStream, which gets no result for these

        /// <summary>
        /// Whisper is there: attach the recording, and after the wake word also report
        /// phrases that Windows itself could not make out (with an empty text).
        /// </summary>
        public bool ForWhisper;

        /// <summary>Windows has recognized the first words and waits for the rest.</summary>
        public bool InSentence { get; private set; }

        /// <summary>
        /// The sentence being spoken begins with the wake word, as far as one can tell. Known about half a
        /// second after the word, long before Heard. Until the sentence is over, it can still turn out wrong.
        /// </summary>
        public bool Noticed { get; private set; }
        public event EventHandler NoticedChanged;
        int guesses;

        public event EventHandler<HeardEventArgs> Heard;
        /// <summary>Raw recognizer results, for the self test log.</summary>
        public Action<string> Trace;
        public event EventHandler<int> Level;

        public Voice(Config config, AppIndex apps)
        {
            wakeWords = config.AllWakeWords();
            minConfidence = config.MinConfidence;
            var culture = new CultureInfo(config.Culture);
            engine = new SpeechRecognitionEngine(culture);
            engine.MaxAlternates = 5;
            // Windows drops phrases below 20 percent before we see them. Interpret has finer limits.
            engine.UpdateRecognizerSetting("CFGConfidenceRejectionThreshold", 5);
            // Windows would keep adapting its speech model to everything the microphone picks up, such as
            // videos or other people. We listen all day, and recognition got worse after about 15 minutes.
            engine.UpdateRecognizerSetting("AdaptationOn", 0);
            engine.EndSilenceTimeout = TimeSpan.FromMilliseconds(500);
            engine.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(900);

            // Everything that is not meant for us lands here and is ignored.
            // Without it, the engine would squeeze any talking into one of our phrases.
            background = new DictationGrammar { Weight = AsleepWeight };
            Load("background", background, false);

            var wake = new Choices(wakeWords.ToArray());
            Load("wake", new Grammar(Build(culture, wake)), false);

            GrammarBuilder commands = BuildCommands(apps, culture);
            GrammarBuilder wakeCommands = Build(culture, wake);
            wakeCommands.Append(commands);
            Load("wake+command", new Grammar(wakeCommands), false);
            Load("command", new Grammar(commands), true);

            GrammarBuilder wakeFree = Build(culture, wake);
            wakeFree.AppendDictation();
            Load("wake+free", new Grammar(wakeFree), false);

            engine.SpeechHypothesized += (s, e) =>
            {
                InSentence = true;
                guesses++;
                string rest;
                double first = e.Result.Words.Count > 0 ? e.Result.Words[0].Confidence : 0;
                // The first guess comes after half a syllable and is the wake word for "Klug" and "Kloster" too.
                // After that, those stay below 0.1 and the real wake word is above 0.18 (measured with 24 recordings).
                bool ours = !awake && e.Result.Grammar != null && e.Result.Grammar.Name.StartsWith("wake") && StripWakeWord(e.Result.Text, out rest);
                SetNoticed(ours && (Noticed || guesses > 1 && first >= minConfidence * 0.25));
            };
            engine.SpeechRecognized += OnRecognized;
            engine.SpeechRecognitionRejected += (s, e) =>
            {
                InSentence = false;
                if (Trace != null) Trace(string.Format("rejected      {0:0.00}  {1}", e.Result.Confidence, e.Result.Text));
                var heard = Unclear(e.Result);
                rejected = rejected ?? heard;
                Report(heard, e.Result);
                SentenceOver();
            };
            engine.AudioLevelUpdated += (s, e) => { if (Level != null) Level(this, e.AudioLevel); };
        }

        static GrammarBuilder Build(CultureInfo culture, Choices first)
        {
            var b = new GrammarBuilder { Culture = culture };
            b.Append(first);
            return b;
        }

        void Load(string name, Grammar g, bool onlyAwake)
        {
            g.Name = name;
            g.Enabled = !onlyAwake;
            engine.LoadGrammar(g);
            if (onlyAwake) awakeGrammars.Add(g);
        }

        static GrammarBuilder BuildCommands(AppIndex apps, CultureInfo culture)
        {
            Phrases p = Phrases.Current;
            string[] openable = apps.SpokenNames
                .Concat(CommandParser.Sites.Keys)
                .Concat(p.Folders.Keys)
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .ToArray();

            var all = new Choices();
            all.Add(p.Fixed.Keys.ToArray());

            var open = Build(culture, new Choices(p.Open));
            open.Append(new GrammarBuilder(new Choices(p.OpenArticles)), 0, 1);
            open.Append(new Choices(openable));
            all.Add(open);

            string[] closable = apps.SpokenNames.ToArray();
            if (closable.Length > 0)
            {
                var close = Build(culture, new Choices(p.Close));
                close.Append(new GrammarBuilder(new Choices(p.CloseArticles)), 0, 1);
                close.Append(new Choices(closable));
                all.Add(close);
            }

            var volume = Build(culture, new Choices(p.Volume));
            volume.Append(new Choices(Enumerable.Range(0, 21).Select(i => (i * 5).ToString()).ToArray()));
            volume.Append(p.Percent);
            all.Add(volume);

            var free = Build(culture, new Choices(p.FreeText));
            free.AppendDictation();
            all.Add(free);

            return Build(culture, all);
        }

        public bool Awake
        {
            get { return awake; }
            set
            {
                awake = value;
                foreach (var g in awakeGrammars) g.Enabled = value;
                background.Weight = value ? AwakeWeight : AsleepWeight;
            }
        }

        public void ListenToMicrophone()
        {
            engine.SetInputToDefaultAudioDevice();
            engine.RecognizeAsync(RecognizeMode.Multiple);
        }

        /// <summary>For the self test: runs one WAV file through the same logic.</summary>
        public HeardEventArgs RecognizeFile(string wavPath)
        {
            using (var file = File.OpenRead(wavPath)) return RecognizeStream(file);
        }

        public HeardEventArgs RecognizeStream(Stream wav)
        {
            engine.SetInputToWaveStream(wav);
            RecognitionResult result;
            HeardEventArgs heard = null;
            rejected = null;
            // One file can hold more than one phrase, so read it to the end.
            while (heard == null && (result = SafeRecognize()) != null) heard = Interpret(result);
            engine.SetInputToNull();
            return heard ?? rejected;
        }

        RecognitionResult SafeRecognize()
        {
            // Recognize() raises SpeechRecognized too; there is no listener in the self test.
            try { return engine.Recognize(); }
            catch (InvalidOperationException) { return null; } // end of file
        }

        void OnRecognized(object sender, SpeechRecognizedEventArgs e)
        {
            InSentence = false;
            var heard = Interpret(e.Result);
            Report(heard, e.Result);
            SentenceOver();
        }

        void Report(HeardEventArgs heard, RecognitionResult r)
        {
            if (heard == null || Heard == null) return;
            // Windows reports it at least half a second after the last word.
            if (r.Audio != null) heard.Started = DateTime.Now - r.Audio.Duration - TimeSpan.FromSeconds(0.5);
            Heard(this, heard);
        }

        /// <summary>After Heard, so that whoever listens already knows how it goes on.</summary>
        void SentenceOver()
        {
            guesses = 0;
            SetNoticed(false);
        }

        void SetNoticed(bool value)
        {
            if (Noticed == value) return;
            Noticed = value;
            if (NoticedChanged != null) NoticedChanged(this, EventArgs.Empty);
        }

        /// <summary>Returns null for everything that was not meant for us.</summary>
        HeardEventArgs Interpret(RecognitionResult r)
        {
            string name = r.Grammar == null ? "" : r.Grammar.Name;
            if (Trace != null)
                foreach (var a in r.Alternates)
                    Trace(string.Format("{0,-13} {1:0.00} (first word {2:0.00})  {3}", a.Grammar == null ? "" : a.Grammar.Name, a.Confidence, a.Words.Count > 0 ? a.Words[0].Confidence : 0, a.Text));
            string rest;
            bool hasWake = StripWakeWord(r.Text, out rest);
            bool check = false;

            if (name == "background")
            {
                if (!awake) return null;
                if (r.Text.Length < 3 || r.Confidence < minConfidence * 0.45) return Unclear(r);
                if (!hasWake) rest = r.Text;
            }
            else if (name == "command")
            {
                if (r.Confidence < minConfidence * 0.45) return Unclear(r);
                rest = r.Text;
            }
            else
            {
                // The bare wake word reaches 0.26 to 0.43, single words like it at most 0.12 (measured with 90
                // recordings). A slip only costs a sound and 5 seconds, but being ignored is annoying.
                double first = r.Words.Count > 0 ? r.Words[0].Confidence : 0;
                double score = name == "wake+free" ? first : r.Confidence;
                double needed = name == "wake" ? minConfidence * 0.35
                    : name == "wake+free" ? minConfidence * 0.6
                    : minConfidence * 0.45;
                if (!hasWake) return null;
                if (score < needed)
                {
                    // Whisper decides. A known command may be weaker than the wake word before free speech.
                    if (!ForWhisper || name == "wake" || score < minConfidence * (name == "wake+free" ? 0.25 : 0.1)) return null;
                    check = true;
                }
            }

            var heard = new HeardEventArgs
            {
                Text = rest,
                WakeOnly = rest.Length == 0,
                Confidence = r.Confidence,
                AudioHasWakeWord = hasWake,
                CheckWakeWord = check
            };
            if (!heard.WakeOnly) Attach(heard, r);
            foreach (var a in r.Alternates)
            {
                string alt;
                if (!StripWakeWord(a.Text, out alt)) alt = a.Text;
                if (alt.Length > 0 && alt != rest && !heard.Alternatives.Contains(alt)) heard.Alternatives.Add(alt);
            }
            return heard;
        }

        HeardEventArgs Unclear(RecognitionResult r)
        {
            if (!ForWhisper || r == null) return null;
            string guess;
            bool hasWake = StripWakeWord(r.Text, out guess);
            if ((awake ? r.Text ?? "" : guess).Length < 3) return null; // noise
            if (!awake && !hasWake) return null;
            var heard = new HeardEventArgs { AudioHasWakeWord = hasWake, CheckWakeWord = !awake, UnclearGuess = guess };
            Attach(heard, r);
            return heard.Audio == null || heard.Seconds < MinSeconds ? null : heard;
        }

        void Attach(HeardEventArgs heard, RecognitionResult r)
        {
            if (!ForWhisper || r.Audio == null) return;
            heard.Seconds = r.Audio.Duration.TotalSeconds;
            var format = r.Audio.Format;
            using (var audio = new MemoryStream())
            {
                if (format.BitsPerSample != 16)
                {
                    r.Audio.WriteToWaveStream(audio);
                    heard.Audio = audio.ToArray();
                    return;
                }
                // Windows cuts the phrase out tightly, and Whisper hears nothing in less than a second.
                var silence = new byte[format.SamplesPerSecond / 2 * format.BlockAlign];
                audio.Write(silence, 0, silence.Length);
                r.Audio.WriteToAudioStream(audio);
                audio.Seek(0, SeekOrigin.End);
                audio.Write(silence, 0, silence.Length);
                heard.Audio = Wav.FromSamples(audio.ToArray(), format.SamplesPerSecond, format.ChannelCount);
            }
        }

        bool StripWakeWord(string text, out string rest)
        {
            return StripWakeWord(wakeWords, text, out rest);
        }

        /// <summary>Removes the wake word when it was said again, before or after the command.</summary>
        public static string WithoutRepeats(IEnumerable<string> wakeWords, string text)
        {
            string rest;
            while (StripWakeWord(wakeWords, text, out rest) && rest.Length > 0) text = rest;
            foreach (string w in wakeWords)
                text = Regex.Replace(text, @"(?<=\w[.,!?]\s*)" + Regex.Escape(w) + @"[.,!?]*$", "", RegexOptions.IgnoreCase).TrimEnd(' ', ',');
            return text;
        }

        public static bool StripWakeWord(IEnumerable<string> wakeWords, string text, out string rest)
        {
            text = (text ?? "").Trim();
            foreach (var w in wakeWords)
            {
                if (!text.StartsWith(w, StringComparison.CurrentCultureIgnoreCase)) continue;
                string tail = text.Substring(w.Length);
                if (tail.Length > 0 && char.IsLetterOrDigit(tail[0])) continue;
                rest = tail.TrimStart(' ', ',', '.', '!', '?', ':');
                return true;
            }
            rest = text;
            return false;
        }

        public void Dispose()
        {
            try { engine.RecognizeAsyncCancel(); } catch (Exception) { }
            engine.Dispose();
        }
    }
}
