using System;
using System.Collections.Generic;
using System.Linq;

namespace HeyPC
{
    /// <summary>
    /// Follows the microphone: notices the wake word at once, records what is said after it until there is a pause,
    /// and hands that over for Whisper. All events come on the thread that calls Feed.
    /// </summary>
    class WakeListener : IDisposable
    {
        enum State { Idle, Following, Waiting, Recording }

        const int Block = WakeSpotter.Rate / 20; // 50 ms
        const double BlockSeconds = 0.05;
        // The word is recognized about half a second after it is over. This much before that belongs to it.
        const double WordAndDelay = 1.4, Delay = 0.45;
        const double Pause = 0.6, PauseAfterWord = 0.9, OnlyWordAfter = 0.3, MaxSeconds = 9;

        readonly WakeSpotter spotter;
        readonly Queue<short[]> recent = new Queue<short[]>();
        readonly Queue<double> levels = new Queue<double>();
        readonly List<short[]> phrase = new List<short[]>();
        readonly List<short> rest = new List<short>();
        State state;
        double silence, loudAfter, seconds, peak, skip;
        int loudInRow;
        volatile bool cancel, wait, finish;

        /// <summary>The wake word was probably heard just now, with the sound of it as WAV. The sentence may still go on.</summary>
        public event Action<byte[]> Spotted;
        /// <summary>Nothing came after the wake word.</summary>
        public event Action OnlyWakeWord;
        /// <summary>A sentence is over: the recording as WAV, its length, and whether it contains the wake word.</summary>
        public event Action<byte[], double, bool> Said;

        public WakeListener(IEnumerable<string> words, double threshold)
        {
            spotter = new WakeSpotter(words, threshold);
        }

        /// <summary>A sentence is being recorded.</summary>
        public bool InSentence
        {
            get { return !cancel && !wait && Recording; }
        }

        bool Recording
        {
            get { return state == State.Recording || state == State.Following; }
        }

        /// <summary>Forget what is being recorded and wait for the wake word again.</summary>
        public void Cancel()
        {
            wait = false;
            cancel = true;
        }

        /// <summary>The next sentence counts without the wake word.</summary>
        public void WaitForSentence()
        {
            cancel = false;
            wait = true;
        }

        /// <summary>The sentence is over, even if it is not quiet: music may be playing.</summary>
        public void Finish()
        {
            finish = true;
        }

        /// <param name="samples">16 kHz, one channel, any amount.</param>
        public void Feed(short[] samples)
        {
            rest.AddRange(samples);
            int at = 0;
            for (; rest.Count - at >= Block; at += Block) Next(rest.GetRange(at, Block).ToArray());
            rest.RemoveRange(0, at);
        }

        void Next(short[] block)
        {
            if (cancel) { state = State.Idle; cancel = false; }
            bool end = finish && Recording;
            finish = false;
            if (wait)
            {
                wait = false;
                state = State.Waiting;
                skip = 0.45; // our own sound
                loudInRow = 0;
            }

            double level = Math.Sqrt(block.Average(s => (double)s * s));
            levels.Enqueue(level);
            if (levels.Count > 100) levels.Dequeue();
            recent.Enqueue(block);
            while (recent.Count > WordAndDelay / BlockSeconds) recent.Dequeue();
            // Quiet is what is a little above the quietest of the last seconds.
            double floor = levels.OrderBy(l => l).ElementAt(levels.Count / 10);
            bool loud = level > Math.Max(Math.Max(60, floor * 2.5), Recording ? peak * 0.1 : 0);
            loudInRow = loud ? loudInRow + 1 : 0;

            bool heard = spotter.Feed(block.Select(s => s / 32768f).ToArray());
            if (heard && !Recording)
            {
                state = State.Following;
                Begin();
                // Someone who talks on without a pause has already begun the command.
                loudAfter = recent.Skip(Math.Max(0, recent.Count - (int)(Delay / BlockSeconds) + 2)).Count(b => Math.Sqrt(b.Average(s => (double)s * s)) > Math.Max(60, floor * 2.5)) * BlockSeconds;
                if (Spotted != null) Spotted(ToWav(recent));
                return;
            }
            if (state == State.Waiting)
            {
                if (skip > 0) { skip -= BlockSeconds; return; }
                if (loudInRow < 3) return;
                state = State.Recording;
                Begin();
                return;
            }
            if (!Recording) return;

            phrase.Add(block);
            seconds += BlockSeconds;
            peak = Math.Max(peak, level);
            silence = loud ? 0 : silence + BlockSeconds;
            if (loud) loudAfter += BlockSeconds;
            bool withWord = state == State.Following;
            if (!end && silence < (withWord && loudAfter < OnlyWordAfter ? PauseAfterWord : Pause) && seconds < MaxSeconds) return;

            if (!withWord && !end && loudAfter < 0.15) // a click or a cough
            {
                state = State.Waiting;
                loudInRow = 0;
                return;
            }
            state = State.Idle;
            if (withWord && !end && loudAfter < OnlyWordAfter)
            {
                if (OnlyWakeWord != null) OnlyWakeWord();
                return;
            }
            if (Said != null) Said(ToWav(phrase), phrase.Sum(b => b.Length) / (double)WakeSpotter.Rate, withWord);
        }

        static byte[] ToWav(IEnumerable<short[]> blocks)
        {
            var samples = new byte[blocks.Sum(b => b.Length) * 2];
            int at = 0;
            foreach (short[] b in blocks) { Buffer.BlockCopy(b, 0, samples, at, b.Length * 2); at += b.Length * 2; }
            return Wav.FromSamples(samples, WakeSpotter.Rate, 1);
        }

        void Begin()
        {
            phrase.Clear();
            phrase.AddRange(recent);
            peak = recent.Max(b => Math.Sqrt(b.Average(s => (double)s * s)));
            seconds = silence = loudAfter = 0;
        }

        public void Dispose()
        {
            spotter.Dispose();
        }
    }
}
