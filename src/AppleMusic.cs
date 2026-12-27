using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;

namespace HeyPC
{
    /// <summary>
    /// Plays a playlist in the Apple Music app. The app has no interface for other programs, so this uses
    /// its buttons through Windows UI Automation, like a screen reader. It needs neither mouse nor focus.
    /// </summary>
    static class AppleMusic
    {
        const string Header = "Sidebar_Header_Playlists";

        /// <summary>Takes a few seconds, so not on the UI thread. <paramref name="start"/> opens the app.</summary>
        public static string Play(string spoken, bool shuffle, Action start)
        {
            return Use(() =>
            {
                AutomationElement window = Window(start);
                AutomationElement header = Wait(20, () => ById(window, Header));
                if (header == null) throw new UserError(L.T("I cannot find the playlists in Apple Music.", "Ich finde die Playlists in Apple Music nicht."));

                var fold = (ExpandCollapsePattern)header.GetCurrentPattern(ExpandCollapsePattern.Pattern);
                bool wasClosed = fold.Current.ExpandCollapseState != ExpandCollapseState.Expanded;
                if (wasClosed) fold.Expand();
                try { return Play(window, fold, spoken, shuffle); }
                finally
                {
                    try { if (wasClosed) fold.Collapse(); } catch (Exception) { /* only looks */ }
                }
            });
        }

        /// <summary>The app does not tell Windows about shuffle, so this is its own button next to "play".</summary>
        public static string Shuffle(bool on)
        {
            return Use(() =>
            {
                IntPtr handle = Handle();
                if (handle == IntPtr.Zero) throw new UserError(L.T("Apple Music is not open.", "Apple Music ist nicht offen."));
                if (!SetShuffle(AutomationElement.FromHandle(handle), on)) throw Failed();
                return on ? L.T("Shuffle is on.", "Shuffle ist an.") : L.T("Shuffle is off.", "Shuffle ist aus.");
            });
        }

        static bool SetShuffle(AutomationElement window, bool on)
        {
            return Wait(5, () =>
            {
                AutomationElement button = ById(window, "ShuffleButton");
                if (button == null || !button.Current.IsEnabled) return null;
                var toggle = (TogglePattern)button.GetCurrentPattern(TogglePattern.Pattern);
                if (toggle.Current.ToggleState == ToggleState.On == on) return button;
                toggle.Toggle();
                Thread.Sleep(300);
                return toggle.Current.ToggleState == ToggleState.On == on ? button : null;
            }) != null;
        }

        static string Use(Func<string> what)
        {
            try { return what(); }
            catch (ElementNotAvailableException) { throw Failed(); }
            catch (InvalidOperationException) { throw Failed(); }
            catch (COMException) { throw Failed(); }
            catch (TimeoutException) { throw Failed(); }
        }

        static UserError Failed()
        {
            return new UserError(L.T("Apple Music did not respond as expected. Please try again.", "Apple Music hat nicht wie erwartet reagiert. Versuch es bitte noch einmal."));
        }

        static string Play(AutomationElement window, ExpandCollapsePattern fold, string spoken, bool shuffle)
        {
            var playlists = new Dictionary<string, AutomationElement>(StringComparer.CurrentCultureIgnoreCase);
            int looks = 0;
            Wait(6, () =>
            {
                int before = playlists.Count;
                // Right after it was closed, it opens without its entries. Then once more.
                looks++;
                if (before == 0 && looks % 8 == 7) fold.Collapse();
                if (before == 0 && looks % 8 == 0) fold.Expand();
                foreach (AutomationElement item in window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)))
                {
                    string id = item.Current.AutomationId, name = item.Current.Name.Trim();
                    if (id.EndsWith("ePlaylist") && name.Length > 0) playlists[name] = item;
                }
                // Complete once the list has stopped growing.
                return playlists.Count > 0 && playlists.Count == before ? window : null;
            });
            string found = Choose(spoken, playlists.Keys);
            if (found == null) throw new UserError(L.T("I cannot find a playlist called ", "Ich finde in Apple Music keine Playlist namens ") + spoken + L.T(" in Apple Music.", "."));

            ((SelectionItemPattern)playlists[found].GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            // The button on the page before looks the same, so wait for the page with the right title.
            if (Wait(10, () => PageShows(window, found) ? window : null) == null) throw Failed();
            AutomationElement button = Wait(3, () => ById(window, shuffle ? "ShuffleButtonElement" : "PlayButtonElement"));
            if (button == null) throw new UserError(L.T("There is nothing to play in this playlist: ", "In dieser Playlist gibt es nichts zum Abspielen: ") + found);
            Wait(5, () => button.Current.IsEnabled ? button : null);
            if (!button.Current.IsEnabled) throw new UserError(L.T("This playlist cannot be played right now: ", "Diese Playlist lässt sich gerade nicht abspielen: ") + found);
            if (!Regex.IsMatch(button.Current.Name, "Pause|Anhalten", RegexOptions.IgnoreCase)) // is already playing
                ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();

            // Only say so when it is true: a click on a page that is still loading does nothing.
            Func<bool> playing = () => Wait(6, () => Media.IsPlaying("Apple Music") ? window : null) != null;
            if (!playing())
            {
                ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                if (!playing()) throw new UserError(L.T("Apple Music does not start the playlist ", "Apple Music startet die Playlist nicht: ") + found);
            }
            if (shuffle && !SetShuffle(window, true)) return L.T("Playing ", "Ich spiele ") + found + L.T(", but shuffle could not be turned on.", " ab, aber Shuffle ließ sich nicht einschalten.");
            return L.T("Playing ", "Ich spiele ") + found + (shuffle ? L.T(" on shuffle.", " auf Shuffle ab.") : L.T(".", " ab."));
        }

        public static string Choose(string spoken, IEnumerable<string> playlists)
        {
            var all = playlists.ToList();
            return Names.Find(spoken, all) ?? Names.Closest(spoken, all);
        }

        static bool PageShows(AutomationElement window, string title)
        {
            return window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, title)).Cast<AutomationElement>()
                .Concat(window.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group)).Cast<AutomationElement>())
                .Any(e => e.Current.AutomationId.StartsWith("ContainerDetailHeader") && (e.Current.Name.Trim() == title
                    // With a description, the name is both together. "Top" must not take the page of "Top Hits" for its own.
                    || e.Current.Name.Trim().StartsWith(title + " ") && e.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
                        .Cast<AutomationElement>().Any(t => t.Current.Name.Trim() == title)));
        }

        static AutomationElement Window(Action start)
        {
            IntPtr handle = Handle();
            if (handle == IntPtr.Zero)
            {
                start();
                for (int i = 0; i < 100 && (handle = Handle()) == IntPtr.Zero; i++) Thread.Sleep(200);
                if (handle == IntPtr.Zero) throw new UserError(L.T("Apple Music does not start.", "Apple Music startet nicht."));
            }
            return AutomationElement.FromHandle(handle);
        }

        static IntPtr Handle()
        {
            IntPtr handle = IntPtr.Zero;
            foreach (Process p in Process.GetProcessesByName("AppleMusic"))
                using (p) if (p.MainWindowHandle != IntPtr.Zero) handle = p.MainWindowHandle;
            return handle;
        }

        static AutomationElement ById(AutomationElement window, string id)
        {
            return window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
        }

        internal static AutomationElement Wait(double seconds, Func<AutomationElement> look)
        {
            DateTime until = DateTime.Now.AddSeconds(seconds);
            while (true)
            {
                AutomationElement e = null;
                try { e = look(); }
                catch (ElementNotAvailableException) { /* the page is changing */ }
                catch (COMException) { /* that too */ }
                if (e != null || DateTime.Now > until) return e;
                Thread.Sleep(200);
            }
        }
    }
}
