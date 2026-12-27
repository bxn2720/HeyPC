using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace HeyPC
{
    /// <summary>
    /// The large Whisper model on an NVIDIA graphics card. It stays loaded and answers in about 0.1 seconds. Only this
    /// PC can reach it (127.0.0.1). Used when "setup-whisper.cmd gpu" has filled the folder "whisper\gpu".
    /// </summary>
    class WhisperServer
    {
        static WhisperServer current;

        readonly string address;
        readonly Process process;
        volatile bool ready;

        public static string Folder
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "whisper", "gpu"); }
        }

        static string Model
        {
            get { return Directory.Exists(Folder) ? Directory.GetFiles(Folder, "ggml-*.bin").OrderBy(f => f).FirstOrDefault() : null; }
        }

        public static bool Installed
        {
            get { return Model != null && File.Exists(Path.Combine(Folder, "whisper-server.exe")); }
        }

        /// <summary>Can take orders. The very first start on a PC takes up to a minute, the later ones about a second.</summary>
        public static bool Ready
        {
            get { var c = current; return c != null && c.ready && !c.process.HasExited; }
        }

        /// <summary>Returns at once. Until it is ready, the small model does the work.</summary>
        public static void Start()
        {
            if (!Installed || current != null && !current.process.HasExited) return;
            try { current = new WhisperServer(); }
            catch (Exception) { current = null; /* then the small model does it */ }
        }

        public static void Stop()
        {
            var c = current;
            current = null;
            if (c == null) return;
            try { c.process.Kill(); } catch (Exception) { /* already gone */ }
        }

        WhisperServer()
        {
            var free = new TcpListener(IPAddress.Loopback, 0);
            free.Start();
            int port = ((IPEndPoint)free.LocalEndpoint).Port;
            free.Stop();
            address = "http://127.0.0.1:" + port + "/inference";
            var info = new ProcessStartInfo(Path.Combine(Folder, "whisper-server.exe"), "-m \"" + Model + "\" --host 127.0.0.1 --port " + port + " -nt -sns")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Folder,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            process = Process.Start(info);
            process.OutputDataReceived += (s, e) => { };
            process.ErrorDataReceived += (s, e) => { };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            EndWithUs(process);
            var warm = new Thread(WarmUp) { IsBackground = true };
            warm.Start();
        }

        /// <summary>The first sentence is slow, so it is a second of silence.</summary>
        void WarmUp()
        {
            byte[] silence = Wav.FromSamples(new byte[32000], 16000, 1);
            DateTime until = DateTime.Now.AddMinutes(3);
            while (DateTime.Now < until && !process.HasExited)
            {
                try
                {
                    Ask(silence, "en", "", 150000);
                    ready = true;
                    return;
                }
                catch (Exception) { Thread.Sleep(300); }
            }
        }

        /// <summary>Null when it is not there or does not answer.</summary>
        public static string Transcribe(byte[] wav, string language, string prompt)
        {
            var c = current;
            if (!Ready) return null;
            try { return c.Ask(wav, language, prompt, 6000); }
            catch (Exception) { return null; }
        }

        string Ask(byte[] wav, string language, string prompt, int timeout)
        {
            string border = "----" + Guid.NewGuid().ToString("N");
            var request = (HttpWebRequest)WebRequest.Create(address);
            request.Method = "POST";
            request.Proxy = null;
            request.ContentType = "multipart/form-data; boundary=" + border;
            request.Timeout = request.ReadWriteTimeout = timeout;
            using (Stream s = request.GetRequestStream())
            {
                Action<string> write = t => { byte[] b = Encoding.UTF8.GetBytes(t); s.Write(b, 0, b.Length); };
                foreach (var field in new Dictionary<string, string> { { "language", language }, { "prompt", prompt }, { "response_format", "json" }, { "temperature", "0" } })
                    write("--" + border + "\r\nContent-Disposition: form-data; name=\"" + field.Key + "\"\r\n\r\n" + field.Value + "\r\n");
                write("--" + border + "\r\nContent-Disposition: form-data; name=\"file\"; filename=\"a.wav\"\r\nContent-Type: audio/wav\r\n\r\n");
                s.Write(wav, 0, wav.Length);
                write("\r\n--" + border + "--\r\n");
            }
            using (WebResponse response = request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            {
                var answer = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                object text;
                if (!answer.TryGetValue("text", out text)) throw new InvalidDataException("No text.");
                return text as string ?? "";
            }
        }

        // ---------- It must not go on running, and keep a gigabyte of the card, when HeyPC crashes ----------

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr security, string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int kind, byte[] info, int size);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        static IntPtr job;

        static void EndWithUs(Process p)
        {
            if (job == IntPtr.Zero)
            {
                job = CreateJobObject(IntPtr.Zero, null);
                // JOBOBJECT_EXTENDED_LIMIT_INFORMATION with KILL_ON_JOB_CLOSE. LimitFlags comes after two 8-byte times.
                var info = new byte[IntPtr.Size == 8 ? 144 : 112];
                BitConverter.GetBytes(0x2000).CopyTo(info, 16);
                SetInformationJobObject(job, 9, info, info.Length);
            }
            AssignProcessToJobObject(job, p.Handle);
        }
    }
}
