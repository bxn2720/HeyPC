using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Windows.Foundation;
using Windows.Media.Control;

namespace HeyPC
{
    /// <summary>One program that plays something, as Windows shows it next to the volume.</summary>
    public class Player
    {
        public string Id;
        public bool Playing;
        /// <summary>Its window is the one in front.</summary>
        public bool Front;

        public bool IsMusic
        {
            get { return Regex.IsMatch(Id, "Spotify|AppleMusic|iTunes|Deezer|Tidal|Amazon.?Music|MusicBee|foobar|Winamp|AIMP", RegexOptions.IgnoreCase); }
        }

        public bool Is(string app)
        {
            return Id.Replace(" ", "").IndexOf(app.Replace(" ", ""), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>For the start of a sentence.</summary>
        public string Name
        {
            get { return Is("Spotify") ? "Spotify" : Is("AppleMusic") ? "Apple Music" : IsMusic ? L.T("The music", "Die Musik") : L.T("The video", "Das Video"); }
        }
    }

    /// <summary>
    /// Pauses and continues music and videos. Several programs can have something open, so this looks at
    /// what is playing and which window is in front.
    /// </summary>
    static class Media
    {
        const string AnyMusic = "music", AnyVideo = "video";
        static string lastPaused = "";

        /// <summary>
        /// Which one is meant, or null. wanted is "", "music", "video" or the name of an app.
        /// </summary>
        public static Player Choose(IEnumerable<Player> all, string wanted, bool playing, string last = "")
        {
            var fits = all.Where(p => p.Playing == playing).ToList();
            if (wanted == AnyVideo) fits = fits.Where(p => !p.IsMusic).ToList();
            else if (wanted != AnyMusic && wanted.Length > 0) fits = fits.Where(p => p.Is(wanted)).ToList();
            // To continue, first the one that was paused by voice. "The music" can also run in the browser.
            // Without any hint, the window in front counts, and next to a game or a document it is the music.
            return fits.OrderByDescending(p => wanted == AnyMusic && p.IsMusic)
                .ThenByDescending(p => !playing && last.Length > 0 && p.Id == last)
                .ThenByDescending(p => p.Front)
                .ThenByDescending(p => p.IsMusic).FirstOrDefault();
        }

        public static string Pause(string wanted)
        {
            var found = Sessions();
            Player p = Choose(found.Keys, wanted, true);
            if (p == null) throw new UserError(
                wanted == AnyVideo ? L.T("I do not see a video playing.", "Ich sehe kein laufendes Video.")
                : wanted == AnyMusic || wanted.Length == 0 ? L.T("Nothing is playing.", "Es läuft gerade nichts.")
                : wanted + L.T(" is not playing.", " spielt gerade nichts."));
            if (!Becomes(p.Id, false, s => s.TryPauseAsync())) throw Refused(p);
            lastPaused = p.Id;
            return p.Name + L.T(" is paused.", " ist pausiert.");
        }

        /// <summary><paramref name="start"/> opens an app that is not running yet, or is null.</summary>
        public static string Continue(string wanted, Action start)
        {
            var found = Sessions();
            Player p = Choose(found.Keys, wanted, false, lastPaused);
            if (p == null)
            {
                Player on = Choose(found.Keys, wanted, true);
                if (on != null) return on.Name + L.T(" is already playing.", " läuft schon.");
                if (start != null)
                {
                    start();
                    for (int i = 0; i < 50 && p == null; i++)
                    {
                        Thread.Sleep(300);
                        found = Sessions();
                        p = Choose(found.Keys, wanted, false);
                    }
                }
            }
            if (p == null) throw new UserError(L.T("Nothing is paused. Say what I should play.", "Es ist nichts pausiert. Sag mir, was ich spielen soll."));
            if (!Becomes(p.Id, true, s => s.TryPlayAsync())) throw Refused(p);
            return p.Name + L.T(" continues.", " läuft weiter.");
        }

        public static string Toggle()
        {
            return Sessions().Keys.Any(p => p.Playing) ? Pause("") : Continue("", null);
        }

        public static string Skip(bool forward)
        {
            var found = Sessions();
            Player p = Choose(found.Keys, AnyMusic, true) ?? Choose(found.Keys, AnyMusic, false, lastPaused);
            if (p == null) throw new UserError(L.T("Nothing is playing.", "Es läuft gerade nichts."));
            if (!Wait(forward ? found[p].TrySkipNextAsync() : found[p].TrySkipPreviousAsync())) throw Refused(p);
            return forward ? L.T("Next track.", "Nächster Titel.") : L.T("Previous track.", "Vorheriger Titel.");
        }

        public static string Shuffle(string app, bool on)
        {
            var found = Sessions();
            Player p = Choose(found.Keys, app.Length > 0 ? app : AnyMusic, true) ?? Choose(found.Keys, app.Length > 0 ? app : AnyMusic, false, lastPaused);
            if (p == null) throw new UserError(L.T("Nothing is playing.", "Es läuft gerade nichts."));
            if (p.Is("Apple Music")) return AppleMusic.Shuffle(on);
            if (!found[p].GetPlaybackInfo().Controls.IsShuffleEnabled)
                throw new UserError(p.Name + L.T(" does not let me switch shuffle.", " lässt mich Shuffle nicht umschalten."));
            if (!Wait(found[p].TryChangeShuffleActiveAsync(on))) throw Refused(p);
            return on ? L.T("Shuffle is on.", "Shuffle ist an.") : L.T("Shuffle is off.", "Shuffle ist aus.");
        }

        public static bool IsPlaying(string app)
        {
            return Sessions().Keys.Any(p => p.Playing && p.Is(app));
        }

        /// <summary>"Song by artist" in an app, or "".</summary>
        public static string Track(string app)
        {
            var s = Sessions().Where(p => p.Key.Is(app)).Select(p => p.Value).FirstOrDefault();
            if (s == null) return "";
            var info = Wait(s.TryGetMediaPropertiesAsync());
            if (info == null || string.IsNullOrEmpty(info.Title)) return "";
            return info.Title + (string.IsNullOrEmpty(info.Artist) ? "" : L.T(" by ", " von ") + info.Artist);
        }

        static UserError Refused(Player p)
        {
            return new UserError(p.Name + L.T(" did not respond.", " hat nicht reagiert."));
        }

        /// <summary>Does it and looks whether it worked. Between two songs, players ignore it, so it tries again.</summary>
        static bool Becomes(string id, bool playing, Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>> action)
        {
            for (int i = 0; i < 24; i++)
            {
                var now = Sessions().FirstOrDefault(s => s.Key.Id == id);
                if (now.Key == null) return false;
                // Once more after a moment, because a song that is just loading can still start.
                if (now.Key.Playing == playing && i > 2) return true;
                if (now.Key.Playing != playing && i % 8 == 0) Wait(action(now.Value));
                Thread.Sleep(100);
            }
            return false;
        }

        static Dictionary<Player, GlobalSystemMediaTransportControlsSession> Sessions()
        {
            var all = new Dictionary<Player, GlobalSystemMediaTransportControlsSession>();
            string front = Desktop.ProcessOf(Desktop.Front);
            // Firefox has a number instead of a name.
            string id = front.Equals("firefox", StringComparison.OrdinalIgnoreCase) ? "308046B0AF4A39CB" : front;
            foreach (var s in Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync()).GetSessions())
            {
                var p = new Player { Id = s.SourceAppUserModelId ?? "" };
                p.Playing = s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                p.Front = id.Length > 0 && p.Is(id);
                all[p] = s;
            }
            return all;
        }

        internal static T Wait<T>(IAsyncOperation<T> work)
        {
            DateTime until = DateTime.Now.AddSeconds(8);
            while (work.Status == AsyncStatus.Started)
            {
                if (DateTime.Now > until) throw new UserError(L.T("Windows did not respond.", "Windows hat nicht reagiert."));
                Thread.Sleep(5);
            }
            return work.GetResults();
        }
    }
}
