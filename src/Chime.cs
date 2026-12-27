using System;
using System.IO;
using System.Media;

namespace HeyPC
{
    /// <summary>
    /// The sound after the wake word: two soft rising notes, calculated here instead of a sound file.
    /// The same notes falling and quieter mean that HeyPC stopped listening because nothing was said.
    /// </summary>
    static class Chime
    {
        const int Rate = 44100;
        const double Seconds = 0.42;
        static SoundPlayer start, end;

        public static void Play()
        {
            Play(ref start, false);
        }

        public static void PlayEnd()
        {
            Play(ref end, true);
        }

        static void Play(ref SoundPlayer player, bool falling)
        {
            try
            {
                if (player == null)
                {
                    player = new SoundPlayer(new MemoryStream(Wav(falling)));
                    player.Load();
                }
                player.Play();
            }
            catch (Exception) { /* no sound device: the waves still show it */ }
        }

        public static byte[] Wav(bool falling = false)
        {
            double first = falling ? 880 : 587.33, second = falling ? 587.33 : 880; // D5 and A5
            int count = (int)(Rate * Seconds);
            var samples = new byte[count * 2];
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / Rate;
                double sample = (Note(t, first) + Note(t - 0.09, second)) * (falling ? 0.7 : 1);
                double fadeOut = Math.Min(1, (Seconds - t) / 0.05);
                BitConverter.GetBytes((short)(sample * fadeOut * 0.2 * short.MaxValue)).CopyTo(samples, i * 2);
            }
            return HeyPC.Wav.FromSamples(samples, Rate, 1);
        }

        static double Note(double t, double frequency)
        {
            if (t < 0) return 0;
            double attack = Math.Min(1, t / 0.008), decay = Math.Exp(-t * 11), angle = 2 * Math.PI * frequency * t;
            return attack * decay * (Math.Sin(angle) + 0.25 * Math.Sin(2 * angle) * Math.Exp(-t * 20));
        }
    }
}
