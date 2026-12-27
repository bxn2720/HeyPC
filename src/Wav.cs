using System.IO;

namespace HeyPC
{
    static class Wav
    {
        /// <summary>Puts the header of a WAV file in front of 16 bit samples.</summary>
        /// <summary>Half a second of silence before and after it. Whisper needs that for a single word.</summary>
        public static byte[] WithSilence(byte[] wav)
        {
            // Only for the plain kind that FromSamples makes.
            if (wav.Length < 44 || wav[36] != 'd' || wav[34] != 16) return wav;
            int rate = System.BitConverter.ToInt32(wav, 24), channels = wav[22], silence = rate / 2 * channels * 2;
            var samples = new byte[wav.Length - 44 + 2 * silence];
            System.Buffer.BlockCopy(wav, 44, samples, silence, wav.Length - 44);
            return FromSamples(samples, rate, channels);
        }

        public static byte[] FromSamples(byte[] samples, int rate, int channels)
        {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream))
            {
                w.Write("RIFF".ToCharArray());
                w.Write(36 + samples.Length);
                w.Write("WAVEfmt ".ToCharArray());
                w.Write(16);
                w.Write((short)1); // PCM
                w.Write((short)channels);
                w.Write(rate);
                w.Write(rate * channels * 2);
                w.Write((short)(channels * 2));
                w.Write((short)16);
                w.Write("data".ToCharArray());
                w.Write(samples.Length);
                w.Write(samples);
                w.Flush();
                return stream.ToArray();
            }
        }
    }
}