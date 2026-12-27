using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace HeyPC
{
    /// <summary>The default microphone as 16 kHz samples. Others can use it at the same time.</summary>
    class Microphone : IDisposable
    {
        const int Buffers = 8, BufferBytes = WakeSpotter.Rate / 20 * 2; // 50 ms each

        readonly Action<short[]> next;
        readonly Thread thread;
        readonly AutoResetEvent ready = new AutoResetEvent(false);
        volatile bool closed;

        /// <summary>When the last sound arrived. Stays behind when the device is gone.</summary>
        public DateTime LastSound { get; private set; }

        /// <param name="next">Is called on a thread of its own.</param>
        public Microphone(Action<short[]> next)
        {
            this.next = next;
            LastSound = DateTime.Now;
            thread = new Thread(Work) { IsBackground = true, Name = "Microphone", Priority = ThreadPriority.AboveNormal };
            thread.Start();
        }

        /// <summary>Changes when Windows gets another default microphone, for example a headset.</summary>
        public static string DefaultDevice()
        {
            int id = -1, status = 0;
            if (waveInMessage(new IntPtr(-1), 0x2015, ref id, ref status) != 0 || id < 0) return "";
            var caps = new Caps();
            return waveInGetDevCaps(new IntPtr(id), ref caps, Marshal.SizeOf(typeof(Caps))) == 0 ? id + " " + caps.Name : id.ToString();
        }

        void Work()
        {
            IntPtr device;
            var format = new Format { Tag = 1, Channels = 1, Rate = WakeSpotter.Rate, BytesPerSecond = WakeSpotter.Rate * 2, BlockAlign = 2, Bits = 16 };
            if (waveInOpen(out device, -1, ref format, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000) != 0) return;
            int size = Marshal.SizeOf(typeof(Header));
            var headers = new List<IntPtr>();
            try
            {
                for (int i = 0; i < Buffers; i++)
                {
                    IntPtr h = Marshal.AllocHGlobal(size + BufferBytes);
                    Marshal.StructureToPtr(new Header { Data = h + size, Length = BufferBytes }, h, false);
                    headers.Add(h);
                    waveInPrepareHeader(device, h, size);
                    waveInAddBuffer(device, h, size);
                }
                waveInStart(device);
                for (int i = 0; !closed;)
                {
                    var header = (Header)Marshal.PtrToStructure(headers[i], typeof(Header));
                    if ((header.Flags & 1) == 0) { ready.WaitOne(500); continue; }
                    var samples = new short[header.Recorded / 2];
                    Marshal.Copy(header.Data, samples, 0, samples.Length);
                    if (waveInAddBuffer(device, headers[i], size) != 0) break;
                    i = (i + 1) % Buffers;
                    LastSound = DateTime.Now;
                    if (samples.Length == 0) continue;
                    try { next(samples); }
                    catch (Exception) { break; } // it is started again when no sound arrives any more
                }
            }
            finally
            {
                waveInReset(device);
                foreach (IntPtr h in headers) waveInUnprepareHeader(device, h, size);
                waveInClose(device);
                foreach (IntPtr h in headers) Marshal.FreeHGlobal(h);
            }
        }

        public void Dispose()
        {
            closed = true;
            ready.Set();
            if (Thread.CurrentThread != thread) thread.Join(2000);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Caps { public short Maker, Product; public int Version; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public int Formats; public short Channels, Reserved; }

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct Format { public short Tag, Channels; public int Rate, BytesPerSecond; public short BlockAlign, Bits, Extra; }

        [StructLayout(LayoutKind.Sequential)]
        struct Header { public IntPtr Data; public int Length, Recorded; public IntPtr User; public int Flags, Loops; public IntPtr Next, Reserved; }

        [DllImport("winmm.dll", EntryPoint = "waveInGetDevCapsW", CharSet = CharSet.Unicode)] static extern int waveInGetDevCaps(IntPtr id, ref Caps caps, int size);
        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr device, int id, ref Format format, IntPtr callback, IntPtr instance, int flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr device);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr device);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr device);
        [DllImport("winmm.dll")] static extern int waveInMessage(IntPtr device, int message, ref int one, ref int two);
    }
}
