using System.IO;

namespace HeyPC
{
    static class Wav
    {
        /// <summary>Puts the header of a WAV file in front of 16 bit samples.</summary>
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