using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Windows.Foundation;
using Windows.Media.SpeechSynthesis;
using Windows.Storage.Streams;

namespace HeyPC
{
    /// <summary>
    /// Speaks texts one after the other, with the voices from the Windows settings. Those are more than the
    /// ones System.Speech knows, which stays as a replacement in case they do not work.
    /// </summary>
    class Speaker : IDisposable
    {
        [DllImport("winmm.dll")] static extern bool PlaySound(IntPtr sound, IntPtr module, uint flags);

        class Item
        {
            public string Text, Voice;
            public double Rate;
            public readonly ManualResetEvent Stop = new ManualResetEvent(false);
        }

        readonly string culture;
        readonly Queue<Item> waiting = new Queue<Item>();
        readonly SynchronizationContext ui = SynchronizationContext.Current;
        readonly AutoResetEvent work = new AutoResetEvent(false);
        Item current;
        volatile bool closed;

        /// <summary>Name of the voice, or "" for the one that fits the language.</summary>
        public string Voice = "";
        /// <summary>1 is normal speed.</summary>
        public double Rate = 1;
        /// <summary>A text is over or was stopped. Raised on the UI thread with what Say returned.</summary>
        public event Action<object> Finished;

        public Speaker(string culture)
        {
            this.culture = culture;
            new Thread(Work) { IsBackground = true, Name = "Speaker" }.Start();
        }

        public bool Speaking
        {
            get { lock (waiting) return current != null || waiting.Count > 0; }
        }

        public object Say(string text)
        {
            var item = new Item { Text = text, Voice = Voice, Rate = Rate };
            lock (waiting) waiting.Enqueue(item);
            work.Set();
            return item;
        }

        public void Stop(object said)
        {
            ((Item)said).Stop.Set();
        }

        public void StopAll()
        {
            lock (waiting)
            {
                foreach (Item i in waiting) i.Stop.Set();
                if (current != null) current.Stop.Set();
            }
        }

        public void Dispose()
        {
            closed = true;
            StopAll();
            work.Set();
        }

        void Work()
        {
            while (!closed)
            {
                Item item;
                lock (waiting) item = current = waiting.Count > 0 ? waiting.Dequeue() : null;
                if (item == null) { work.WaitOne(); continue; }
                try { if (!item.Stop.WaitOne(0)) Play(Make(item.Text, item.Voice, item.Rate, culture), item.Stop); }
                catch (Exception) { /* no voice or no sound device: it is in the transcript too */ }
                lock (waiting) current = null;
                if (Finished != null && !closed)
                {
                    if (ui != null) ui.Post(x => Finished(x), item);
                    else Finished(item);
                }
            }
        }

        static void Play(byte[] wav, ManualResetEvent stop)
        {
            var pin = GCHandle.Alloc(wav, GCHandleType.Pinned);
            try
            {
                PlaySound(pin.AddrOfPinnedObject(), IntPtr.Zero, 1 | 2 | 4); // async, no default sound, from memory
                stop.WaitOne(TimeSpan.FromSeconds(Seconds(wav) + 0.15));
                PlaySound(IntPtr.Zero, IntPtr.Zero, 0);
            }
            finally { pin.Free(); }
        }

        public static double Seconds(byte[] wav)
        {
            for (int i = 12; i + 8 <= wav.Length; i += 8 + BitConverter.ToInt32(wav, i + 4))
                if (Encoding.ASCII.GetString(wav, i, 4) == "data")
                    return (double)Math.Min(BitConverter.ToInt32(wav, i + 4), wav.Length - i - 8) / BitConverter.ToInt32(wav, 28);
            return 0;
        }

        public static byte[] Make(string text, string voice, double rate, string culture)
        {
            try { return Modern.Make(text, voice, rate, culture); }
            catch (Exception)
            {
                using (var old = new System.Speech.Synthesis.SpeechSynthesizer())
                using (var wav = new MemoryStream())
                {
                    try { old.SelectVoiceByHints(System.Speech.Synthesis.VoiceGender.NotSet, System.Speech.Synthesis.VoiceAge.NotSet, 0, new System.Globalization.CultureInfo(culture)); }
                    catch (Exception) { /* default voice */ }
                    old.Rate = Math.Max(-10, Math.Min(10, (int)Math.Round((rate - 1) * 8)));
                    old.SetOutputToWaveStream(wav);
                    old.Speak(text);
                    old.SetOutputToNull();
                    return wav.ToArray();
                }
            }
        }

        /// <summary>Names of the installed voices for a language.</summary>
        public static List<string> Voices(string culture)
        {
            try { return Modern.Voices(culture); }
            catch (Exception) { return new List<string>(); }
        }

        /// <summary>In a class of its own, because it cannot even be loaded where Windows lacks these voices.</summary>
        static class Modern
        {
            static IEnumerable<VoiceInformation> For(string culture)
            {
                return SpeechSynthesizer.AllVoices.Where(v => v.Language.StartsWith(culture.Split('-')[0], StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(v => v.Language == culture);
            }

            public static List<string> Voices(string culture)
            {
                return For(culture).Select(v => v.DisplayName).ToList();
            }

            public static byte[] Make(string text, string voice, double rate, string culture)
            {
                using (var synth = new SpeechSynthesizer())
                {
                    var fitting = For(culture).ToList();
                    var chosen = fitting.FirstOrDefault(v => v.DisplayName == voice)
                        ?? fitting.FirstOrDefault(v => v.Id == SpeechSynthesizer.DefaultVoice.Id) ?? fitting.FirstOrDefault();
                    if (chosen != null) synth.Voice = chosen;
                    synth.Options.SpeakingRate = Math.Max(0.5, Math.Min(3, rate));
                    using (var stream = Media.Wait(synth.SynthesizeTextToStreamAsync(text)))
                    using (var reader = new DataReader(stream.GetInputStreamAt(0)))
                    {
                        var load = reader.LoadAsync((uint)stream.Size);
                        while (load.Status == AsyncStatus.Started) Thread.Sleep(2);
                        var wav = new byte[load.GetResults()];
                        reader.ReadBytes(wav);
                        return wav;
                    }
                }
            }
        }
    }
}
