using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Speech.Recognition;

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
        bool awake;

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

            engine.SpeechRecognized += OnRecognized;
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
            string[] openable = apps.SpokenNames
                .Concat(CommandParser.Sites.Keys)
                .Concat(CommandParser.Folders)
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .ToArray();

            var all = new Choices();
            all.Add(CommandParser.FixedPhrases.ToArray());

            var open = Build(culture, new Choices("öffne", "starte"));
            open.Append(new GrammarBuilder(new Choices("den", "die", "das", "den Ordner")), 0, 1);
            open.Append(new Choices(openable));
            all.Add(open);

            string[] closable = apps.SpokenNames.ToArray();
            if (closable.Length > 0)
            {
                var close = Build(culture, new Choices("schließe", "beende"));
                close.Append(new GrammarBuilder(new Choices("den", "die", "das")), 0, 1);
                close.Append(new Choices(closable));
                all.Add(close);
            }

            var volume = Build(culture, new Choices("Lautstärke auf", "stelle die Lautstärke auf"));
            volume.Append(new Choices(Enumerable.Range(0, 21).Select(i => (i * 5).ToString()).ToArray()));
            volume.Append("Prozent");
            all.Add(volume);

            var search = Build(culture, new Choices("suche nach", "suche im Internet nach", "suche auf Google nach", "suche auf YouTube nach", "schreibe"));
            search.AppendDictation();
            all.Add(search);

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
            engine.SetInputToWaveFile(wavPath);
            RecognitionResult result;
            HeardEventArgs heard = null;
            // One file can hold more than one phrase, so read it to the end.
            while (heard == null && (result = SafeRecognize()) != null) heard = Interpret(result);
            engine.SetInputToNull();
            return heard;
        }

        RecognitionResult SafeRecognize()
        {
            // Recognize() raises SpeechRecognized too; there is no listener in the self test.
            try { return engine.Recognize(); }
            catch (InvalidOperationException) { return null; } // end of file
        }

        void OnRecognized(object sender, SpeechRecognizedEventArgs e)
        {
            var heard = Interpret(e.Result);
            if (heard != null && Heard != null) Heard(this, heard);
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

            if (name == "background")
            {
                if (!awake || r.Text.Length < 3 || r.Confidence < minConfidence * 0.45) return null;
                if (!hasWake) rest = r.Text;
            }
            else if (name == "command")
            {
                if (r.Confidence < minConfidence * 0.45) return null;
                rest = r.Text;
            }
            else
            {
                // The less there is to compare, the clearer it has to be: a whole known command
                // is hard to hit by accident, the bare wake word is easy to hit.
                double first = r.Words.Count > 0 ? r.Words[0].Confidence : 0;
                double score = name == "wake+free" ? first : r.Confidence;
                double needed = name == "wake" ? minConfidence * 0.65
                    : name == "wake+free" ? minConfidence * 0.6
                    : minConfidence * 0.45;
                if (!hasWake || score < needed) return null;
            }

            var heard = new HeardEventArgs
            {
                Text = rest,
                WakeOnly = rest.Length == 0,
                Confidence = r.Confidence
            };
            foreach (var a in r.Alternates)
            {
                string alt;
                if (!StripWakeWord(a.Text, out alt)) alt = a.Text;
                if (alt.Length > 0 && alt != rest && !heard.Alternatives.Contains(alt)) heard.Alternatives.Add(alt);
            }
            return heard;
        }

        bool StripWakeWord(string text, out string rest)
        {
            return StripWakeWord(wakeWords, text, out rest);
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
