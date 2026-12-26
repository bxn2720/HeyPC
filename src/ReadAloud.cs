using System;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace HeyPC
{
    /// <summary>
    /// Brings Claude's answer from the chat to the HeyPC window, which reads it aloud. The extension
    /// runs as its own process, so the text goes through a named pipe on this PC. The window has to
    /// do the speaking, because it must not listen to its own voice.
    /// </summary>
    public static class ReadAloud
    {
        const int MaxLength = 1000;

        public static string PipeName
        {
            get { using (var me = WindowsIdentity.GetCurrent()) return "HeyPC.ReadAloud." + me.User.Value; }
        }

        /// <summary>Waits for texts in the background. The handler returns the answer for Claude.</summary>
        public static void Listen(string pipeName, Func<string, string> handler)
        {
            var thread = new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        using (var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1))
                        {
                            pipe.WaitForConnection();
                            string text = new BinaryReader(pipe, Encoding.UTF8).ReadString();
                            new BinaryWriter(pipe, Encoding.UTF8).Write(handler(text));
                            pipe.WaitForPipeDrain();
                        }
                    }
                    catch (Exception) { Thread.Sleep(500); /* the other side is gone, wait for the next one */ }
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }

        public static string Send(string pipeName, string text)
        {
            text = Clean(text);
            if (text.Length == 0) throw new UserError("Nothing to read aloud.");
            using (var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut))
            {
                try { pipe.Connect(1500); }
                catch (TimeoutException) { throw new UserError("HeyPC is not open, so nothing was read aloud. Just answer in the chat."); }
                new BinaryWriter(pipe, Encoding.UTF8).Write(text);
                return new BinaryReader(pipe, Encoding.UTF8).ReadString();
            }
        }

        /// <summary>Removes formatting that sounds wrong when spoken, and shortens long texts after a sentence.</summary>
        public static string Clean(string text)
        {
            text = Regex.Replace(text, @"\[([^\]]+)\]\([^)]+\)", "$1");
            text = Regex.Replace(text, @"(?m)^\s*(#+|[-*•])\s+", "");
            text = Regex.Replace(text, @"\*\*|__|`", "");
            // A line break is a pause, so end the line like a sentence.
            text = Regex.Replace(text.Trim(), @"([^\s.!?:;,])[ \t]*\r?\n\s*", "$1. ");
            text = Regex.Replace(text, @"\s+", " ");
            if (text.Length <= MaxLength) return text;
            text = text.Substring(0, MaxLength);
            int end = text.LastIndexOfAny(new[] { '.', '!', '?' });
            if (end < MaxLength / 2) end = text.LastIndexOf(' ');
            return end > 0 ? text.Substring(0, end + 1).Trim() : text;
        }
    }
}
