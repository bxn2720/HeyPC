using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;

namespace HeyPC
{
    /// <summary>
    /// Fills in a message in the Discord app with its own shortcut for finding chats (Ctrl+K), like the user
    /// would. It never sends by itself: the user presses Enter or says "send it".
    /// </summary>
    public class Discord
    {
        static readonly TimeSpan SendWindow = TimeSpan.FromSeconds(60);
        const byte Control = 0x11, K = 0x4B, Enter = 0x0D, Escape = 0x1B;

        IntPtr window;
        string title;
        /// <summary>When a message was filled in that is not sent yet.</summary>
        public DateTime FilledAt = DateTime.MinValue;

        /// <summary>Takes a few seconds, so not on the UI thread. Without a text, it only opens the chat.</summary>
        public string Write(string to, string text, Action start)
        {
            FilledAt = DateTime.MinValue;
            window = Find();
            if (window == IntPtr.Zero)
            {
                start();
                for (int i = 0; i < 100 && (window = Find()) == IntPtr.Zero; i++) Thread.Sleep(300);
                if (window == IntPtr.Zero) throw new UserError(L.T("Discord does not start.", "Discord startet nicht."));
                Thread.Sleep(2000);
            }
            if (!Desktop.BringToFront(window)) throw new UserError(L.T("I cannot bring Discord to the front.", "Ich bekomme Discord nicht nach vorn."));

            string before = Focus();
            Executor.Press(K, Control);
            if (!Until(3, () => { string now = Focus(); return now != null && now != before; }))
                throw new UserError(L.T("Discord did not open its search.", "Discord hat seine Suche nicht geöffnet."));
            string search = Focus();
            // @ finds people, # finds channels.
            Match channel = Regex.Match(to, "^(?:den |the )?(?:Kanal|Channel) (.+)$", RegexOptions.IgnoreCase);
            string name = channel.Success ? channel.Groups[1].Value : to;
            Type((channel.Success ? "#" : "@") + name);
            Thread.Sleep(1000);
            CheckFront();
            Executor.Press(Enter);

            // The search has to be closed as well, or the message would end up in there.
            if (!Until(4, () => Fits(Desktop.Title(window), name) && Focus() != search))
            {
                if (Desktop.Front == window) Executor.Press(Escape);
                throw new UserError(L.T("I cannot find ", "Ich finde ") + name + L.T(" on Discord.", " auf Discord nicht."));
            }
            title = Desktop.Title(window);
            string chat = Chat(title);
            if (text.Length == 0) return L.T("The chat with ", "Der Chat mit ") + chat + L.T(" is open.", " ist offen.");
            if (!Until(3, () => Focus() != null && Focus() != search)) throw new UserError(L.T("I cannot write in this chat.", "In diesen Chat kann ich nicht schreiben."));
            Thread.Sleep(300);
            // "/" at the beginning would be a command for Discord.
            Type(text.TrimStart('/', ' '));
            FilledAt = DateTime.Now;
            return L.T("It is in the chat with ", "Steht im Chat mit ") + chat + L.T(". Say “send it”, and I send it.", ". Sag „absenden“, dann schicke ich es ab.");
        }

        /// <summary>Only right after filling in, and only while the same chat is still in front.</summary>
        public string Send()
        {
            if (DateTime.Now - FilledAt > SendWindow)
                throw new UserError(L.T("There is nothing to send.", "Es gibt gerade nichts zum Absenden."));
            if (Desktop.Front != window) throw new UserError(L.T("Click into Discord first.", "Klick zuerst in Discord."));
            if (Chat(Desktop.Title(window)) != Chat(title)) throw new UserError(L.T("Another chat is open now, so I am not sending it.", "Jetzt ist ein anderer Chat offen, darum schicke ich es nicht ab."));
            FilledAt = DateTime.MinValue;
            Executor.Press(Enter);
            return L.T("Sent to ", "Abgeschickt an ") + Chat(title) + ".";
        }

        void Type(string text)
        {
            CheckFront();
            Executor.TypeText(text);
        }

        void CheckFront()
        {
            if (Desktop.Front != window) throw new UserError(L.T("Discord is no longer in front, so I stopped.", "Discord ist nicht mehr vorn, darum habe ich aufgehört."));
        }

        /// <summary>The main window. Calls and streams can have small windows of their own.</summary>
        static IntPtr Find()
        {
            return Desktop.Find("Discord", t => t.EndsWith(" - Discord"));
        }

        /// <summary>"Max" from "(2) @Max - Discord", "general" from "#general | Server - Discord".</summary>
        public static string Chat(string title)
        {
            string s = Regex.Replace(title ?? "", " - Discord$", "");
            s = Regex.Replace(s, @"^(?:\(\d+\+?\)|•)\s*", "").Split(new[] { " | " }, StringSplitOptions.None)[0];
            return s.TrimStart('@', '#', ' ').Trim();
        }

        /// <summary>Is this the chat that was asked for? Names on Discord often have extras, such as "max_2000".</summary>
        public static bool Fits(string title, string name)
        {
            string chat = Names.Simple(Chat(title)).Replace(" ", ""), wanted = Names.Simple(name).Replace(" ", "");
            if (wanted.Length == 0 || chat.Length == 0) return false;
            return chat == wanted || wanted.Length >= 3 && chat.Contains(wanted) || chat.Length >= 3 && wanted.Contains(chat) || Whisper.Resembles(chat, wanted, 0.6);
        }

        /// <summary>Tells one text field of Discord from another. Null while the focus is not in one.</summary>
        static string Focus()
        {
            try
            {
                AutomationElement e = AutomationElement.FocusedElement;
                if (e == null || e.Current.ControlType != ControlType.Edit && e.Current.ControlType != ControlType.ComboBox) return null;
                return string.Join(".", e.GetRuntimeId());
            }
            catch (ElementNotAvailableException) { return null; }
            catch (COMException) { return null; }
        }

        static bool Until(double seconds, Func<bool> done)
        {
            DateTime until = DateTime.Now.AddSeconds(seconds);
            while (!done())
            {
                if (DateTime.Now > until) return false;
                Thread.Sleep(100);
            }
            return true;
        }
    }
}
