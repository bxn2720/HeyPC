using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace HeyPC
{
    /// <summary>
    /// Listens for nothing but the wake word, also in the middle of a sentence, over music and while others talk,
    /// where the recognizer of Windows does not notice it. A small model run on this PC by sherpa-onnx.
    /// Used when setup-voices.cmd has put it into the folder "voices".
    /// </summary>
    class WakeSpotter : IDisposable
    {
        public const int Rate = 16000;
        public const double Threshold = 0.05;
        // The model looks at 0.32 seconds at a time and misses a word that is cut in the wrong place. So four look at
        // the same sound, each a bit later. With these settings they missed "Claude" at most once in 95 recordings of
        // synthetic voices. In an earlier test, the recognizer of Windows found it in 9 of 30.
        const int Lookers = 4, Shift = 1280;
        const double Again = 1; // seconds until it can be a second time
        const string Encoder = "wake-encoder.onnx", Decoder = "wake-decoder.onnx", Joiner = "wake-joiner.onnx", Tokens = "wake-tokens.txt";

        IntPtr spotter;
        readonly IntPtr[] streams = new IntPtr[Lookers];
        long fed;
        double heardAt = -Again;

        public static bool Installed
        {
            get { return Environment.Is64BitProcess && new[] { "sherpa-onnx-c-api.dll", Encoder, Decoder, Joiner, Tokens }.All(f => File.Exists(NaturalVoice.PathOf(f))); }
        }

        /// <param name="threshold">0 to 1. Higher means fewer mistakes, but the word has to be clearer.</param>
        public WakeSpotter(IEnumerable<string> words, double threshold)
        {
            words = words.SelectMany(Spellings);
            NaturalVoice.LoadLibraries();
            string[] lines = File.ReadAllLines(NaturalVoice.PathOf(Tokens), Encoding.UTF8);
            string keywords = Keywords(words, lines, threshold);
            if (keywords.Length == 0) throw new ArgumentException("The wake word cannot be spelled with the letters of the model.");
            var texts = new NaturalVoice.Texts();
            try
            {
                var config = new SpotterConfig { Rate = Rate, Features = 80, Paths = 5, TrailingBlanks = 1, Score = 3, Threshold = (float)threshold };
                config.Model.Encoder = texts.Add(NaturalVoice.PathOf(Encoder));
                config.Model.Decoder = texts.Add(NaturalVoice.PathOf(Decoder));
                config.Model.Joiner = texts.Add(NaturalVoice.PathOf(Joiner));
                config.Model.Tokens = texts.Add(NaturalVoice.PathOf(Tokens));
                config.Model.Provider = texts.Add("cpu");
                config.Model.Threads = 1;
                config.Keywords = texts.Add(keywords);
                config.KeywordsSize = Encoding.UTF8.GetByteCount(keywords);
                spotter = SherpaOnnxCreateKeywordSpotter(ref config);
                if (spotter == IntPtr.Zero) throw new InvalidOperationException("The wake word model could not be loaded.");
                for (int i = 0; i < Lookers; i++)
                {
                    streams[i] = SherpaOnnxCreateKeywordStream(spotter);
                    if (i > 0) SherpaOnnxOnlineStreamAcceptWaveform(streams[i], Rate, new float[i * Shift], i * Shift);
                }
            }
            finally { texts.Free(); }
        }

        /// <summary>
        /// The model has learned English. "Claude" the way Germans say it, with a long o and a t, is closest to these two.
        /// Without them it misses voices that speak like that every time.
        /// </summary>
        static IEnumerable<string> Spellings(string word)
        {
            return new[] { word }.Concat(new[] { "Clothe", "Gloat" }.Select(s => System.Text.RegularExpressions.Regex.Replace(word, @"\bClaude\b", s, System.Text.RegularExpressions.RegexOptions.IgnoreCase))).Distinct();
        }

        /// <summary>One line for each word, cut into the pieces the model knows: "▁C LA U DE".</summary>
        public static string Keywords(IEnumerable<string> words, string[] tokens, double threshold)
        {
            var ids = new Dictionary<string, int>();
            foreach (string[] t in tokens.Select(l => l.Split(' ')).Where(t => t.Length == 2)) ids[t[0]] = int.Parse(t[1]);
            var all = new StringBuilder();
            foreach (string word in words.Select(Letters).Where(w => w.Length > 2).Distinct())
            {
                string[] pieces = word.Split(' ').SelectMany(w => Pieces("▁" + w, ids)).ToArray();
                if (pieces.All(ids.ContainsKey)) all.Append(string.Join(" ", pieces)).Append(" #").Append(threshold.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).Append(" @").Append(word.Replace(' ', '_')).Append('\n');
            }
            return all.ToString();
        }

        static string Letters(string word)
        {
            string s = word.ToUpperInvariant().Replace("Ä", "AE").Replace("Ö", "OE").Replace("Ü", "UE").Replace("ß", "SS").Replace("-", " ");
            return string.Concat(s.Normalize(NormalizationForm.FormD).Where(c => c >= 'A' && c <= 'Z' || c == ' ' || c == '\'')).Trim();
        }

        /// <summary>Joins neighbours in the order in which the model has learned them, which is the order of their numbers.</summary>
        static List<string> Pieces(string word, Dictionary<string, int> ids)
        {
            var parts = word.Select(c => c.ToString()).ToList();
            while (true)
            {
                int best = -1, bestId = int.MaxValue, id;
                for (int i = 0; i + 1 < parts.Count; i++)
                    if (ids.TryGetValue(parts[i] + parts[i + 1], out id) && id < bestId) { best = i; bestId = id; }
                if (best < 0) return parts;
                parts[best] += parts[best + 1];
                parts.RemoveAt(best + 1);
            }
        }

        /// <summary>Takes the next piece of sound (16 kHz). True when the word was just heard.</summary>
        public bool Feed(float[] samples)
        {
            fed += samples.Length;
            bool heard = false;
            foreach (IntPtr stream in streams)
            {
                SherpaOnnxOnlineStreamAcceptWaveform(stream, Rate, samples, samples.Length);
                while (SherpaOnnxIsKeywordStreamReady(spotter, stream) != 0)
                {
                    SherpaOnnxDecodeKeywordStream(spotter, stream);
                    IntPtr result = SherpaOnnxGetKeywordResult(spotter, stream);
                    if (result == IntPtr.Zero) continue;
                    IntPtr text = Marshal.ReadIntPtr(result);
                    bool found = text != IntPtr.Zero && Marshal.ReadByte(text) != 0;
                    SherpaOnnxDestroyKeywordResult(result);
                    if (!found) continue;
                    SherpaOnnxResetKeywordStream(spotter, stream);
                    heard = true;
                }
            }
            double now = (double)fed / Rate;
            if (!heard || now < heardAt + Again) return false;
            heardAt = now;
            return true;
        }

        public void Dispose()
        {
            for (int i = 0; i < Lookers; i++)
            {
                if (streams[i] != IntPtr.Zero) SherpaOnnxDestroyOnlineStream(streams[i]);
                streams[i] = IntPtr.Zero;
            }
            if (spotter != IntPtr.Zero) SherpaOnnxDestroyKeywordSpotter(spotter);
            spotter = IntPtr.Zero;
        }

        // ---------- sherpa-onnx 2.0.4, c-api.h ----------

        [StructLayout(LayoutKind.Sequential)]
        struct OnlineModel
        {
            public IntPtr Encoder, Decoder, Joiner, ParaformerEncoder, ParaformerDecoder, Zipformer2Ctc, Tokens;
            public int Threads;
            public IntPtr Provider;
            public int Debug;
            public IntPtr ModelType, ModelingUnit, BpeVocab, TokensBuffer;
            public int TokensBufferSize;
            public IntPtr NemoCtc, ToneCtc, Kaldi;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SpotterConfig
        {
            public int Rate, Features;
            public OnlineModel Model;
            public int Paths, TrailingBlanks;
            public float Score, Threshold;
            public IntPtr KeywordsFile, Keywords;
            public int KeywordsSize;
        }

        const string Dll = "sherpa-onnx-c-api.dll";
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SherpaOnnxCreateKeywordSpotter(ref SpotterConfig config);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern void SherpaOnnxDestroyKeywordSpotter(IntPtr spotter);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SherpaOnnxCreateKeywordStream(IntPtr spotter);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern void SherpaOnnxDestroyOnlineStream(IntPtr stream);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern void SherpaOnnxOnlineStreamAcceptWaveform(IntPtr stream, int rate, float[] samples, int count);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int SherpaOnnxIsKeywordStreamReady(IntPtr spotter, IntPtr stream);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern void SherpaOnnxDecodeKeywordStream(IntPtr spotter, IntPtr stream);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern void SherpaOnnxResetKeywordStream(IntPtr spotter, IntPtr stream);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SherpaOnnxGetKeywordResult(IntPtr spotter, IntPtr stream);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern void SherpaOnnxDestroyKeywordResult(IntPtr result);
    }
}
