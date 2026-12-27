using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using Microsoft.Win32;

namespace HeyPC
{
    /// <summary>
    /// Hands spoken requests to the normal Claude desktop app, without an API key. Uses the
    /// documented link claude://claude.ai/new?q=..., which opens a new chat with the text filled in.
    /// The app never sends it by itself: HeyPC presses Enter, or the user does if they prefer that.
    /// </summary>
    public class ClaudeApp
    {
        static readonly TimeSpan SendWindow = TimeSpan.FromSeconds(60);
        const byte Enter = 0x0D;
        /// <summary>When a chat was filled in that is not sent yet.</summary>
        public DateTime OpenedAt = DateTime.MinValue;

        /// <summary>Only the self test changes these.</summary>
        public string Program = "Claude";
        public Action<string> OpenLink = link => Process.Start(link);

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
                ? L.T("(Spoken via HeyPC. Do it right away and read me the result with read_aloud.)", "(Gesprochen über HeyPC. Erledige es direkt und lies mir das Ergebnis mit read_aloud vor.)")
                : L.T("(Spoken via HeyPC)", "(Gesprochen über HeyPC)")));
        }

        public void Open(string text, bool readAloud)
        {
            OpenLink(Link(text, readAloud));
            OpenedAt = DateTime.Now;
        }

        /// <summary>
        /// Opens the chat, sends it and brings the window from before back. Enter is pressed only while the text field of
        /// the Claude app has the focus and holds the text. False when that did not happen: then it waits there, filled in.
        /// Takes a few seconds, so not on the UI thread.
        /// </summary>
        public bool OpenAndSend(string text, bool readAloud)
        {
            IntPtr before = Desktop.Front;
            bool inFront = IsClaude(before);
            Open(text, readAloud);
            DateTime until = DateTime.Now.AddSeconds(15), help = DateTime.Now.AddSeconds(1.5);
            int seen = 0;
            while (seen < 3)
            {
                if (DateTime.Now > until) return false;
                Thread.Sleep(150);
                if (DateTime.Now > help && !IsClaude(Desktop.Front))
                {
                    // Windows does not let a program come to the front by itself while another one is used, such as a game.
                    IntPtr window = Desktop.Find(Program, t => t.Length > 0);
                    if (window != IntPtr.Zero) Desktop.BringToFront(window);
                    help = DateTime.Now.AddSeconds(3);
                }
                // Three times in a row, so that the page has settled.
                seen = IsClaude(Desktop.Front) && Holds(text) ? seen + 1 : 0;
            }
            Executor.Press(Enter);
            for (int i = 0; i < 20 && Holds(text); i++) Thread.Sleep(100);
            if (Holds(text)) return false;
            OpenedAt = DateTime.MinValue;
            if (!inFront && before != IntPtr.Zero)
            {
                Thread.Sleep(400);
                // Unless the user has gone somewhere else meanwhile.
                if (IsClaude(Desktop.Front)) Desktop.BringToFront(before);
            }
            return true;
        }

        bool IsClaude(IntPtr window)
        {
            return window != IntPtr.Zero && string.Equals(Desktop.ProcessOf(window), Program, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Is the focus in a text field with this text?</summary>
        static bool Holds(string text)
        {
            try
            {
                AutomationElement e = AutomationElement.FocusedElement;
                if (e == null || e.Current.ControlType != ControlType.Edit && e.Current.ControlType != ControlType.Document && e.Current.ControlType != ControlType.Group) return false;
                object pattern;
                string there = "";
                if (e.TryGetCurrentPattern(TextPattern.Pattern, out pattern)) there = ((TextPattern)pattern).DocumentRange.GetText(2000);
                if (there.Trim().Length == 0 && e.TryGetCurrentPattern(ValuePattern.Pattern, out pattern)) there = ((ValuePattern)pattern).Current.Value;
                return Plain(there).Contains(Plain(text));
            }
            catch (ElementNotAvailableException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (COMException) { return false; }
        }

        static string Plain(string text)
        {
            return System.Text.RegularExpressions.Regex.Replace(text ?? "", @"\W+", "").ToLowerInvariant();
        }

        /// <summary>
        /// Presses Enter, but only right after we filled in a chat and only while the Claude app is
        /// in front. Otherwise Enter could confirm something else, such as a permission question.
        /// </summary>
        public string Send()
        {
            if (DateTime.Now - OpenedAt > SendWindow)
                throw new UserError(L.T("There is nothing to send.", "Es gibt gerade nichts zum Absenden."));
            if (!IsClaude(Desktop.Front))
                throw new UserError(L.T("Click into the Claude app first.", "Klick zuerst in die Claude-App."));
            OpenedAt = DateTime.MinValue;
            Executor.Press(Enter);
            return L.T("Sent.", "Abgeschickt.");
        }
    }
}
