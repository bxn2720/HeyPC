using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace HeyPC
{
    /// <summary>
    /// Hands spoken requests to the normal Claude desktop app, without an API key. Uses the
    /// documented link claude://claude.ai/new?q=..., which opens a new chat with the text filled in.
    /// The app never sends it by itself: the user presses Enter or says "send it".
    /// </summary>
    public class ClaudeApp
    {
        static readonly TimeSpan SendWindow = TimeSpan.FromSeconds(60);
        /// <summary>When a chat was filled in that is not sent yet.</summary>
        public DateTime OpenedAt = DateTime.MinValue;

        public static bool Installed
        {
            get
            {
                using (var k = Registry.ClassesRoot.OpenSubKey(@"claude\shell\open\command")) return k != null;
            }
        }

        public static string Link(string text, bool readAloud)
        {
            return "claude://claude.ai/new?q=" + Uri.EscapeDataString(text + "\n\n" + (readAloud
                ? L.T("(Spoken via HeyPC. Read me the result with read_aloud.)", "(Gesprochen über HeyPC. Lies mir das Ergebnis mit read_aloud vor.)")
                : L.T("(Spoken via HeyPC)", "(Gesprochen über HeyPC)")));
        }

        public void Open(string text, bool readAloud)
        {
            Process.Start(Link(text, readAloud));
            OpenedAt = DateTime.Now;
        }

        /// <summary>
        /// Presses Enter, but only right after we filled in a chat and only while the Claude app is
        /// in front. Otherwise Enter could confirm something else, such as a permission question.
        /// </summary>
        public string Send()
        {
            if (DateTime.Now - OpenedAt > SendWindow)
                throw new UserError(L.T("There is nothing to send.", "Es gibt gerade nichts zum Absenden."));
            if (!string.Equals(Desktop.ProcessOf(Desktop.Front), "Claude", StringComparison.OrdinalIgnoreCase))
                throw new UserError(L.T("Click into the Claude app first.", "Klick zuerst in die Claude-App."));
            OpenedAt = DateTime.MinValue;
            Executor.Press(0x0D);
            return L.T("Sent.", "Abgeschickt.");
        }
    }
}
