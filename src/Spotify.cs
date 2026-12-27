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
    /// Plays songs and playlists in the Spotify app. Without an account key there is no interface for that,
    /// so this uses the buttons in its window through Windows UI Automation, like a screen reader.
    /// </summary>
    static class Spotify
    {
        /// <summary>Takes a few seconds, so not on the UI thread. <paramref name="start"/> opens the app.</summary>
        public static string Play(string spoken, bool playlistOnly, bool shuffle, Action start)
        {
            IntPtr front = Desktop.Front, handle = IntPtr.Zero;
            bool wasMinimized = false;
            try
            {
                handle = Window(start);
                wasMinimized = Desktop.ShowQuietly(handle);
                AutomationElement window = AutomationElement.FromHandle(handle);
                AutomationElement button = null;
                string playlist = FindPlaylist(window, spoken, playlistOnly, out button);
                if (playlist != null) OpenPlaylist(window, playlist, button);
                else if (playlistOnly) throw new UserError(L.T("I cannot find a playlist called ", "Ich finde in Spotify keine Playlist namens ") + spoken + L.T(" in Spotify.", "."));
                else PlaySong(window, spoken);

                if (AppleMusic.Wait(8, () => Media.IsPlaying("Spotify") ? window : null) == null) throw Failed();
                if (shuffle) Media.Shuffle("Spotify", true);
                Thread.Sleep(playlist == null ? 700 : 0); // until the new title is known
                string track = playlist == null ? Media.Track("Spotify") : "";
                return L.T("Playing ", "Ich spiele ") + (playlist ?? (track.Length > 0 ? track : spoken)) + (shuffle ? L.T(" on shuffle.", " auf Shuffle.") : ".");
            }
            catch (ElementNotAvailableException) { throw Failed(); }
            catch (InvalidOperationException) { throw Failed(); }
            catch (COMException) { throw Failed(); }
            catch (TimeoutException) { throw Failed(); }
            finally
            {
                if (wasMinimized) Desktop.MinimizeQuietly(handle);
                // Spotify comes to the front with a search. Whoever plays a game does not want that.
                if (front != IntPtr.Zero && Desktop.Front != front && Desktop.Front == handle) Desktop.BringToFront(front);
            }
        }

        static UserError Failed()
        {
            return new UserError(L.T("Spotify did not respond as expected. Please try again.", "Spotify hat nicht wie erwartet reagiert. Versuch es bitte noch einmal."));
        }

        static IntPtr Window(Action start)
        {
            // While something is playing, the title is the song.
            Func<IntPtr> find = () => Desktop.Find("Spotify", t => t.Length > 0);
            IntPtr handle = find();
            if (handle != IntPtr.Zero) return handle;
            start();
            for (int i = 0; i < 100 && handle == IntPtr.Zero; i++) { Thread.Sleep(200); handle = find(); }
            if (handle == IntPtr.Zero) throw new UserError(L.T("Spotify does not start.", "Spotify startet nicht."));
            return handle;
        }

        static List<AutomationElement> All(AutomationElement parent, ControlType type)
        {
            return parent.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, type)).Cast<AutomationElement>().ToList();
        }

        static void Press(AutomationElement button)
        {
            ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        }

        /// <summary>Looks through the library on the left. For anything but a playlist, only the same name counts.</summary>
        static string FindPlaylist(AutomationElement window, string spoken, bool similar, out AutomationElement button)
        {
            var playlists = new Dictionary<string, AutomationElement>(StringComparer.CurrentCultureIgnoreCase);
            button = null;
            // Right after the start, the library is still empty.
            AppleMusic.Wait(20, () => Library(window).Count > 0 ? window : null);
            for (int page = 0; page < 12; page++)
            {
                List<AutomationElement> rows = Library(window);
                int before = playlists.Count;
                foreach (AutomationElement row in rows)
                {
                    // "Name, pinned, Playlist • owner". The name alone is in the group around the button.
                    string name = TreeWalker.ControlViewWalker.GetParent(row).Current.Name.Trim();
                    if (name.Length > 0 && !playlists.ContainsKey(name)) playlists[name] = row;
                }
                string found = Choose(spoken, playlists.Keys, similar);
                // A better match can still come, but the same name cannot be beaten.
                if (found != null && (Names.Same(found, spoken) || playlists.Count == before))
                {
                    button = playlists[found];
                    return found;
                }
                if (playlists.Count == before && page > 0) return null;
                object scroll;
                if (rows.Count == 0 || !rows[rows.Count - 1].TryGetCurrentPattern(ScrollItemPattern.Pattern, out scroll)) return null;
                ((ScrollItemPattern)scroll).ScrollIntoView();
                Thread.Sleep(400);
            }
            return null;
        }

        static List<AutomationElement> Library(AutomationElement window)
        {
            return All(window, ControlType.Button).Where(b => Regex.IsMatch(b.Current.Name, "Playlist •")).ToList();
        }

        public static string Choose(string spoken, IEnumerable<string> playlists, bool similar)
        {
            var all = playlists.ToList();
            if (Regex.IsMatch(spoken, "^(?:Lieblings(?:songs|lieder|titel|musik)|liked songs|favou?rite songs|favou?rites|Favoriten)$", RegexOptions.IgnoreCase))
                return all.FirstOrDefault(n => n == "Lieblingssongs" || n == "Liked Songs");
            return similar ? AppleMusic.Choose(spoken, all) : all.FirstOrDefault(n => Names.Same(n, spoken));
        }

        static void OpenPlaylist(AutomationElement window, string name, AutomationElement row)
        {
            Press(row);
            Func<AutomationElement> find = () => All(window, ControlType.Button).FirstOrDefault(b => Label(b.Current.Name) == name);
            for (int attempt = 0; attempt < 3; attempt++)
            {
                AutomationElement play = AppleMusic.Wait(10, find);
                if (play == null) throw Failed();
                if (IsPause(play)) return;
                Press(play);
                if (AppleMusic.Wait(3, () => { AutomationElement b = find(); return b != null && IsPause(b) ? b : null; }) != null) return;
            }
        }

        /// <summary>What it belongs to is playing.</summary>
        static bool IsPause(AutomationElement button)
        {
            return Regex.IsMatch(button.Current.Name, "^Pause|(?:pausieren|anhalten)$", RegexOptions.IgnoreCase);
        }

        /// <summary>"Song" from the button "Play Song" or "Song wiedergeben", "" from "Play", otherwise null.</summary>
        public static string Label(string button)
        {
            Match m = Regex.Match(button.Trim(), "^(?:Play|Pause|Wiedergeben|Abspielen)$|^(?:Play|Pause) (.+)$|^(.+) (?:wiedergeben|abspielen|pausieren|anhalten)$", RegexOptions.IgnoreCase);
            return m.Success ? (m.Groups[1].Value + m.Groups[2].Value).Trim() : null;
        }

        static void PlaySong(AutomationElement window, string spoken)
        {
            string title, artist, query = Query(spoken, out title, out artist);
            Process.Start("spotify:search:" + Uri.EscapeDataString(query));
            // The search field shows it. The title of the page does not while a song is playing.
            AutomationElement page = AppleMusic.Wait(15, () => All(window, ControlType.ComboBox).FirstOrDefault(d => Names.Same(((ValuePattern)d.GetCurrentPattern(ValuePattern.Pattern)).Current.Value, query)));
            if (page == null) throw Failed();
            string before = Media.Track("Spotify");
            bool wasPlaying = Media.IsPlaying("Spotify");
            // The page is built in several steps, and a button that is replaced meanwhile does nothing.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                List<AutomationElement> buttons = Results(window);
                int best = Best(buttons.Select(b => Label(b.Current.Name)).ToList(), title, i => artist.Length == 0 || Row(buttons[i]).Any(a => Names.Same(WithoutArticle(a), artist)));
                if (best < 0) throw new UserError(L.T("Spotify finds nothing for ", "Spotify findet nichts zu ") + spoken + ".");
                if (IsPause(buttons[best])) return;
                Press(buttons[best]);
                if (AppleMusic.Wait(2.5, () => Media.IsPlaying("Spotify") && (!wasPlaying || Media.Track("Spotify") != before) ? window : null) != null) return;
                string label = Label(buttons[best].Current.Name);
                if (!wasPlaying || label.Length > 0 && !Names.Simple(before).StartsWith(Names.Simple(label))) continue;
                // It was this song already, so the button paused it.
                if (!Media.IsPlaying("Spotify")) Press(buttons[best]);
                return;
            }
        }

        /// <summary>The play buttons among the search results, once the page is complete.</summary>
        static List<AutomationElement> Results(AutomationElement window)
        {
            var buttons = new List<AutomationElement>();
            string last = null;
            AppleMusic.Wait(10, () =>
            {
                // The library is a grid as well, and the button for the current song is in none.
                buttons = All(window, ControlType.DataGrid).SelectMany(g => All(g, ControlType.Button)).Where(b => Label(b.Current.Name) != null).ToList();
                string names = string.Join("|", buttons.Select(b => b.Current.Name));
                bool same = names == last;
                last = names;
                return same && buttons.Count > 1 ? window : null;
            });
            return buttons;
        }

        static string WithoutArticle(string artist)
        {
            return Regex.Replace(artist, "^(?:den|die|der|dem|the) ", "", RegexOptions.IgnoreCase);
        }

        /// <summary>Everything written in the row of a button, which includes the artists.</summary>
        static List<string> Row(AutomationElement button)
        {
            AutomationElement row = button;
            for (int i = 0; i < 8; i++)
            {
                AutomationElement parent = TreeWalker.ControlViewWalker.GetParent(row);
                if (parent == null || parent.Current.ControlType == ControlType.DataGrid) break;
                row = parent;
            }
            return All(row, ControlType.Hyperlink).Concat(All(row, ControlType.Text)).Select(e => e.Current.Name).ToList();
        }

        /// <summary>"Song von Artist" is searched as "Song Artist". The article is left out, because of "von den Beatles".</summary>
        public static string Query(string spoken, out string title, out string artist)
        {
            Match m = Regex.Match(spoken, "^(.+?) (?:von|by|from) (.+)$", RegexOptions.IgnoreCase);
            title = m.Success ? m.Groups[1].Value : spoken;
            artist = m.Success ? WithoutArticle(m.Groups[2].Value) : "";
            return m.Success ? title + " " + artist : spoken;
        }

        /// <summary>The song with that title and artist, otherwise what Spotify puts first, or -1.</summary>
        public static int Best(IList<string> labels, string title, Func<int, bool> rightArtist)
        {
            string wanted = Names.Simple(title);
            var same = Enumerable.Range(0, labels.Count).Where(i => Names.Same(labels[i], title)).ToList();
            var begins = Enumerable.Range(0, labels.Count).Where(i => labels[i].Length > 0 && (Names.Simple(labels[i]) + " ").StartsWith(wanted + " ")).ToList();
            foreach (int i in same.Concat(begins)) if (rightArtist(i)) return i;
            return same.Concat(begins).Concat(Enumerable.Range(0, labels.Count)).DefaultIfEmpty(-1).First();
        }
    }
}
