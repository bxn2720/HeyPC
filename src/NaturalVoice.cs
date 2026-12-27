using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace HeyPC
{
    /// <summary>
    /// Optional voices that sound like a person: Supertonic 3, run on this PC by sherpa-onnx.
    /// Used when setup-voices.cmd has put both into the folder "voices".
    /// </summary>
    static class NaturalVoice
    {
        const string Prefix = "Natural ";
        const int Steps = 8; // more sound better and take longer
        const double Loudness = 0.11, Peak = 0.95; // about as loud as the Windows voices

        // In the order of the voices in the file.
        public static readonly string[] Names = "F1 F2 F3 F4 F5 M1 M2 M3 M4 M5".Split(' ').Select(n => Prefix + n).ToArray();
        const string Languages = " en ko ja ar bg cs da de el es et fi fr hi hr hu id it lt lv nl pl pt ro ru sk sl sv tr uk vi ";

        static readonly object Gate = new object();
        static IntPtr engine;
        static bool failed;

        static string Folder
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "voices"); }
        }

        internal static string PathOf(string file)
        {
            return Path.Combine(Folder, file);
        }

        /// <summary>By full path, because Windows has an older onnxruntime.dll of its own.</summary>
        internal static void LoadLibraries()
        {
            foreach (string dll in new[] { "onnxruntime.dll", "sherpa-onnx-c-api.dll" })
                if (LoadLibraryEx(PathOf(dll), IntPtr.Zero, 8) == IntPtr.Zero) throw new Win32Exception();
        }

        public static bool Installed
        {
            get { return !failed && Environment.Is64BitProcess && File.Exists(Path.Combine(Folder, "sherpa-onnx-c-api.dll")) && File.Exists(Path.Combine(Folder, "voice.bin")); }
        }

        public static bool Is(string voice)
        {
            return voice != null && voice.StartsWith(Prefix);
        }

        public static string Label(string voice)
        {
            string n = voice.Substring(Prefix.Length);
            return (n[0] == 'F' ? L.T("Woman ", "Frau ") : L.T("Man ", "Mann ")) + n[1] + L.T(" (natural)", " (natürlich)");
        }

        public static bool Speaks(string culture)
        {
            return Languages.Contains(" " + culture.Split('-')[0].ToLowerInvariant() + " ");
        }

        /// <summary>Loads the voices, which takes about a second. Later calls return at once.</summary>
        public static void Load()
        {
            lock (Gate)
            {
                if (engine != IntPtr.Zero) return;
                try { engine = Create(); }
                catch (Exception) { failed = true; throw; }
            }
        }

        static IntPtr Create()
        {
            LoadLibraries();
            var texts = new Texts();
            try
            {
                Func<string, IntPtr> file = name =>
                {
                    string path = Path.Combine(Folder, name);
                    if (!File.Exists(path)) throw new FileNotFoundException(path);
                    return texts.Add(path);
                };
                var config = new TtsConfig { MaxSentences = 1, SilenceScale = 0.2f };
                config.Model.Threads = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2));
                config.Model.Provider = texts.Add("cpu");
                config.Model.Supertonic = new Supertonic
                {
                    DurationPredictor = file("duration_predictor.int8.onnx"), TextEncoder = file("text_encoder.int8.onnx"), VectorEstimator = file("vector_estimator.int8.onnx"),
                    Vocoder = file("vocoder.int8.onnx"), TtsJson = file("tts.json"), UnicodeIndexer = file("unicode_indexer.bin"), VoiceStyle = file("voice.bin")
                };
                IntPtr made = SherpaOnnxCreateOfflineTts(ref config);
                if (made == IntPtr.Zero) throw new InvalidOperationException("The natural voices could not be loaded.");
                return made;
            }
            finally { texts.Free(); }
        }

        public static byte[] Make(string text, string voice, double rate, string culture)
        {
            Load();
            text = NumberWords.Spell(text, culture);
            // Signs it does not know would be read as something odd.
            text = Regex.Replace(text, @"[^\p{L}\p{M}\p{N}\s.,;:!?'’%€$&+\-/()]", " ").Trim();
            if (!text.Any(char.IsLetterOrDigit)) return Wav.FromSamples(new byte[0], 44100, 1);
            lock (Gate)
            {
                var texts = new Texts();
                IntPtr audio = IntPtr.Zero;
                try
                {
                    var how = new Generation
                    {
                        SilenceScale = 0.2f, Speed = (float)Math.Max(0.5, Math.Min(2, rate)), Speaker = Math.Max(0, Array.IndexOf(Names, voice)),
                        Steps = Steps, Extra = texts.Add("{\"lang\": \"" + culture.Split('-')[0].ToLowerInvariant() + "\"}")
                    };
                    audio = SherpaOnnxOfflineTtsGenerateWithConfig(engine, texts.Add(text), ref how, IntPtr.Zero, IntPtr.Zero);
                    if (audio == IntPtr.Zero) throw new InvalidOperationException("The natural voice said nothing.");
                    var made = (Audio)Marshal.PtrToStructure(audio, typeof(Audio));
                    var samples = new float[made.Count];
                    if (made.Count > 0) Marshal.Copy(made.Samples, samples, 0, made.Count);
                    samples = WithoutSilence(samples, made.Rate);
                    var bytes = new byte[samples.Length * 2];
                    double louder = Gain(samples);
                    for (int i = 0; i < samples.Length; i++)
                    {
                        short s = (short)(32767 * samples[i] * louder);
                        bytes[2 * i] = (byte)s;
                        bytes[2 * i + 1] = (byte)(s >> 8);
                    }
                    return Wav.FromSamples(bytes, made.Rate, 1);
                }
                finally
                {
                    if (audio != IntPtr.Zero) SherpaOnnxDestroyOfflineTtsGeneratedAudio(audio);
                    texts.Free();
                }
            }
        }

        /// <summary>The same loudness for all, but never so much that the loudest parts are cut off.</summary>
        static double Gain(float[] samples)
        {
            if (samples.Length == 0) return 1;
            double peak = samples.Max(s => Math.Abs(s)), average = Math.Sqrt(samples.Average(s => (double)s * s));
            return peak == 0 ? 1 : Math.Min(Loudness / average, Peak / peak);
        }

        /// <summary>It starts with up to half a second of silence, which only makes one wait.</summary>
        static float[] WithoutSilence(float[] samples, int rate)
        {
            int first = Array.FindIndex(samples, s => Math.Abs(s) > 0.006f), last = Array.FindLastIndex(samples, s => Math.Abs(s) > 0.006f);
            if (first < 0) return new float[0];
            first = Math.Max(0, first - rate / 20);
            last = Math.Min(samples.Length - 1, last + rate / 5);
            return samples.Skip(first).Take(last - first + 1).ToArray();
        }

        /// <summary>Sentences, so that the first one can be heard while the others are still being made.</summary>
        public static List<string> Parts(string text)
        {
            var parts = new List<string>();
            foreach (string s in Regex.Split(text.Trim(), @"(?<=[.!?:][""“”»]?)\s+(?=\S)"))
            {
                // Not after "z. B." or "am 3. Mai", and nothing shorter than a few words on its own.
                bool more = parts.Count > 0 && (parts.Last().Length < 15 || Regex.IsMatch(parts.Last(), @"(?:^|[\s.])(?:\p{L}|\d+)\.$"));
                if (more) parts[parts.Count - 1] += " " + s;
                else parts.Add(s);
            }
            return parts;
        }

        /// <summary>UTF-8 texts for the library, freed together.</summary>
        internal class Texts
        {
            readonly List<IntPtr> all = new List<IntPtr>();

            public IntPtr Add(string text)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text + "\0");
                IntPtr p = Marshal.AllocHGlobal(bytes.Length);
                Marshal.Copy(bytes, 0, p, bytes.Length);
                all.Add(p);
                return p;
            }

            public void Free()
            {
                foreach (IntPtr p in all) Marshal.FreeHGlobal(p);
                all.Clear();
            }
        }

        // ---------- sherpa-onnx 2.0.4, c-api.h ----------
        // Only Supertonic is filled in. The others have to be there, so that everything is in its place.

        [StructLayout(LayoutKind.Sequential)]
        struct Vits { public IntPtr Model, Lexicon, Tokens, DataDir; public float NoiseScale, NoiseScaleW, LengthScale; public IntPtr DictDir; }
        [StructLayout(LayoutKind.Sequential)]
        struct Matcha { public IntPtr AcousticModel, Vocoder, Lexicon, Tokens, DataDir; public float NoiseScale, LengthScale; public IntPtr DictDir; }
        [StructLayout(LayoutKind.Sequential)]
        struct Kokoro { public IntPtr Model, Voices, Tokens, DataDir; public float LengthScale; public IntPtr DictDir, Lexicon, Lang; }
        [StructLayout(LayoutKind.Sequential)]
        struct Kitten { public IntPtr Model, Voices, Tokens, DataDir; public float LengthScale; public IntPtr Lexicon; }
        [StructLayout(LayoutKind.Sequential)]
        struct Zipvoice { public IntPtr Tokens, Encoder, Decoder, Vocoder, DataDir, Lexicon; public float FeatScale, TShift, TargetRms, GuidanceScale; }
        [StructLayout(LayoutKind.Sequential)]
        struct Pocket { public IntPtr LmFlow, LmMain, Encoder, Decoder, TextConditioner, VocabJson, TokenScoresJson; public int CacheCapacity; }
        [StructLayout(LayoutKind.Sequential)]
        struct Supertonic { public IntPtr DurationPredictor, TextEncoder, VectorEstimator, Vocoder, TtsJson, UnicodeIndexer, VoiceStyle; }

        [StructLayout(LayoutKind.Sequential)]
        struct ModelConfig
        {
            public Vits Vits;
            public int Threads, Debug;
            public IntPtr Provider;
            public Matcha Matcha;
            public Kokoro Kokoro;
            public Kitten Kitten;
            public Zipvoice Zipvoice;
            public Pocket Pocket;
            public Supertonic Supertonic;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TtsConfig
        {
            public ModelConfig Model;
            public IntPtr RuleFsts;
            public int MaxSentences;
            public IntPtr RuleFars;
            public float SilenceScale;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Generation
        {
            public float SilenceScale, Speed;
            public int Speaker;
            public IntPtr ReferenceAudio;
            public int ReferenceLength, ReferenceRate;
            public IntPtr ReferenceText;
            public int Steps;
            public IntPtr Extra, Codepoints, CodepointLengths;
            public int CodepointSentences;
            public IntPtr Tokens, TokenLengths;
            public int TokenSentences;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Audio { public IntPtr Samples; public int Count, Rate; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);
        [DllImport("sherpa-onnx-c-api.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SherpaOnnxCreateOfflineTts(ref TtsConfig config);
        [DllImport("sherpa-onnx-c-api.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SherpaOnnxOfflineTtsGenerateWithConfig(IntPtr tts, IntPtr text, ref Generation config, IntPtr callback, IntPtr argument);
        [DllImport("sherpa-onnx-c-api.dll", CallingConvention = CallingConvention.Cdecl)] static extern void SherpaOnnxDestroyOfflineTtsGeneratedAudio(IntPtr audio);
    }
}
