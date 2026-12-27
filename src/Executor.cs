using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HeyPC
{
    /// <summary>Runs commands on the PC. Confirmation happens before, in MainForm.</summary>
    public class Executor
    {
        /// <summary>What a script without any output returns.</summary>
        public static string Done { get { return L.T("Done.", "Fertig."); } }

        const int PowerShellTimeoutMs = 60000;

        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] static extern bool LockWorkStation();
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, Input[] inputs, int size);

        // The Windows INPUT struct, keyboard part only. MOUSEINPUT is the largest member and
        // sets the size, which the two padding fields make up for.
        [StructLayout(LayoutKind.Sequential)]
        struct Input
        {
            public uint Type;
            public KeyboardInput Key;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct KeyboardInput
        {
            public ushort VirtualKey;
            public ushort Scan;
            public uint Flags;
            public uint Time;
            public IntPtr Extra;
            public uint Padding1, Padding2;
        }

        const byte VolumeMute = 0xAD, VolumeDown = 0xAE, VolumeUp = 0xAF, MediaNext = 0xB0, MediaPrev = 0xB1, MediaPlay = 0xB3;

        /// <summary>Remembers what was filled in, for "send it".</summary>
        public readonly Discord Discord = new Discord();

        readonly AppIndex apps;

        public Executor(AppIndex apps)
        {
            this.apps = apps;
        }

        /// <summary>Returns a short sentence to show and speak. Throws UserError when it cannot be done.</summary>
        public async Task<string> Run(Command c)
        {
            switch (c.Type)
            {
                case "open_app":
                    string name = apps.Find(c.Value);
                    if (name == null) throw new UserError(L.T("I cannot find an app called ", "Ich finde keine App namens ") + c.Value + ".");
                    Open(name);
                    return apps.IdOf(name).StartsWith("steam:") ? name + L.T(" is starting in Steam.", " wird über Steam gestartet.") : name + L.T(" is opening.", " wird geöffnet.");

                case "close_app": return CloseApp(c.Value);
                case "open_folder": return OpenFolder(c.Value);

                case "open_url":
                    Uri uri;
                    string address = c.Value.Contains("://") ? c.Value : "https://" + c.Value;
                    if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                        throw new UserError(L.T("That is not a valid web address.", "Das ist keine gültige Internetadresse."));
                    Process.Start(uri.AbsoluteUri);
                    return uri.Host + L.T(" is opening.", " wird geöffnet.");

                case Command.Site: return await Task.Run(() => OpenSite(c.Value));

                case "web_search":
                    Process.Start("https://www.google.com/search?q=" + Uri.EscapeDataString(c.Value));
                    return L.T("Searching for ", "Ich suche nach ") + c.Value + ".";
                case "youtube_search":
                    Process.Start("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(c.Value));
                    return L.T("Searching YouTube for ", "Ich suche auf YouTube nach ") + c.Value + ".";

                // One key press changes the volume by 2 percent.
                case "volume_up": Press(VolumeUp, 5); return L.T("Louder.", "Lauter.");
                case "volume_down": Press(VolumeDown, 5); return L.T("Quieter.", "Leiser.");
                case "volume_set":
                    int percent;
                    if (!int.TryParse(c.Value, out percent)) throw new UserError(L.T("What volume?", "Welche Lautstärke?"));
                    percent = Math.Max(0, Math.Min(100, percent));
                    Press(VolumeDown, 50);
                    Press(VolumeUp, percent / 2);
                    return L.T("Volume ", "Lautstärke ") + percent + L.T(" percent.", " Prozent.");
                case "mute_toggle": Press(VolumeMute, 1); return L.T("Mute switched.", "Ton umgeschaltet.");
                case "media_pause": return await OrKey(() => Media.Pause(c.Value), MediaPlay);
                case "media_play":
                    string player = c.App.Length > 0 ? apps.Find(c.App) : null;
                    return await OrKey(() => Media.Continue(c.App.Length > 0 ? c.App : c.Value, player == null ? (Action)null : () => Open(player)), MediaPlay);
                case "media_playpause": return await OrKey(Media.Toggle, MediaPlay);
                case "media_next": return await OrKey(() => Media.Skip(true), MediaNext);
                case "media_prev": return await OrKey(() => Media.Skip(false), MediaPrev);
                case "shuffle_on":
                case "shuffle_off": return await Task.Run(() => Media.Shuffle(c.App, c.Type == "shuffle_on"));

                case "play_song":
                case "play_playlist":
                case "shuffle_playlist": return await Task.Run(() => PlayMusic(c));

                case "discord_message":
                    string discord = apps.Find("Discord");
                    if (discord == null) throw new UserError(L.T("I cannot find the Discord app.", "Ich finde die App Discord nicht."));
                    string[] parts = c.Value.Split(new[] { '|' }, 2);
                    if (parts[0].Trim().Length == 0) throw new UserError(L.T("Who should get the message?", "Wer soll die Nachricht bekommen?"));
                    return await Task.Run(() => Discord.Write(parts[0].Trim(), parts.Length > 1 ? parts[1].Trim() : "", () => Open(discord)));

                case "type_text": return TypeText(c.Value);
                case "screenshot": return TakeScreenshot();
                case "show_desktop":
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                    shell.MinimizeAll();
                    return L.T("All windows are minimized.", "Alle Fenster sind minimiert.");
                case "lock_pc": LockWorkStation(); return L.T("PC locked.", "PC gesperrt.");
                case "tell_time": return L.T("It is ", "Es ist ") + DateTime.Now.ToString("H:mm") + L.T(".", " Uhr.");
                case "tell_date":
                    return L.German
                        ? "Heute ist " + DateTime.Now.ToString("dddd, 'der' d. MMMM yyyy", new System.Globalization.CultureInfo("de-DE")) + "."
                        : "Today is " + DateTime.Now.ToString("dddd, MMMM d, yyyy", new System.Globalization.CultureInfo("en-US")) + ".";

                case "shutdown": Process.Start("shutdown.exe", "/s /t 20"); return L.T("The PC shuts down in 20 seconds.", "Der PC fährt in 20 Sekunden herunter.");
                case "restart": Process.Start("shutdown.exe", "/r /t 20"); return L.T("The PC restarts in 20 seconds.", "Der PC startet in 20 Sekunden neu.");
                case "powershell": return await Task.Run(() => RunPowerShell(c.Value));
            }
            throw new UserError(L.T("Unknown command: ", "Unbekannter Befehl: ") + c.Type);
        }

        /// <summary>By name: "Rockstar Store". Without a fitting page it shows the search results.</summary>
        static string OpenSite(string name)
        {
            Uri site = Website.Find(name);
            Process.Start(site != null ? site.AbsoluteUri : "https://www.google.com/search?q=" + Uri.EscapeDataString(name));
            return site != null ? Regex.Replace(site.Host, "^www\\.", "") + L.T(" is opening.", " wird geöffnet.")
                : L.T("I am not sure which site you mean, so here are the results for ", "Ich bin nicht sicher, welche Seite du meinst. Hier sind die Treffer zu ") + name + ".";
        }

        /// <summary>Where Windows does not have the list of players (before 2018), the key on the keyboard has to do.</summary>
        static async Task<string> OrKey(Func<string> action, byte key)
        {
            try { return await Task.Run(action); }
            catch (UserError) { throw; }
            catch (Exception)
            {
                Press(key, 1);
                return "Okay.";
            }
        }

        string PlayMusic(Command c)
        {
            string spotify = apps.Find("Spotify"), apple = apps.Find("Apple Music");
            bool shuffle = c.Type == "shuffle_playlist", song = c.Type == "play_song";
            string app = c.App;
            if (app.Length == 0 && song && spotify != null) app = "Spotify";
            if (app.Length == 0)
            {
                // The one in use, otherwise the one that is open.
                Func<string, Func<string, bool>, bool> only = (name, test) => test(name) && !test(name == "Spotify" ? "Apple Music" : "Spotify");
                Func<string, bool> playing = name => Media.IsPlaying(name), open = name => Process.GetProcessesByName(name.Replace(" ", "")).Length > 0;
                app = only("Spotify", playing) ? "Spotify" : only("Apple Music", playing) ? "Apple Music"
                    : only("Spotify", open) ? "Spotify" : only("Apple Music", open) ? "Apple Music"
                    : apple == null ? "Spotify" : "Apple Music";
            }
            string found = app == "Spotify" ? spotify : apple;
            if (found == null) throw new UserError(L.T("I cannot find the app ", "Ich finde die App ") + app + L.T(".", " nicht."));
            if (app == "Spotify") return Spotify.Play(c.Value, !song, shuffle, () => Open(found));
            try { return AppleMusic.Play(c.Value, shuffle, () => Open(found)); }
            catch (UserError)
            {
                if (!song) throw;
                throw new UserError(L.T("In Apple Music I can only play your playlists. Single songs work with Spotify.", "In Apple Music kann ich nur deine Playlists abspielen. Einzelne Lieder gehen über Spotify."));
            }
        }

        void Open(string name)
        {
            string id = apps.IdOf(name);
            if (id.StartsWith("steam:")) Process.Start(id);
            else Process.Start("explorer.exe", "\"shell:AppsFolder\\" + id + "\"");
        }

        /// <summary>One key, or two together such as Ctrl+K.</summary>
        public static void Press(byte key, byte with = 0)
        {
            if (with != 0) keybd_event(with, 0, 0, UIntPtr.Zero);
            Press(key, 1);
            if (with != 0) keybd_event(with, 0, 2, UIntPtr.Zero);
        }

        static void Press(byte key, int times)
        {
            for (int i = 0; i < times; i++)
            {
                keybd_event(key, 0, 0, UIntPtr.Zero);
                keybd_event(key, 0, 2, UIntPtr.Zero);
            }
        }

        static string CloseApp(string name)
        {
            int closed = 0;
            foreach (var p in Process.GetProcesses())
            {
                using (p)
                {
                    try
                    {
                        string title = p.MainWindowTitle;
                        // "Program Manager" is the desktop itself.
                        if (title.Length == 0 || title == "Program Manager" || p.Id == Process.GetCurrentProcess().Id) continue;
                        bool match = Names.Same(title, name)
                            || title.EndsWith("- " + name, StringComparison.CurrentCultureIgnoreCase)
                            || title.EndsWith("– " + name, StringComparison.CurrentCultureIgnoreCase)
                            || p.ProcessName.Equals(name.Replace(" ", ""), StringComparison.CurrentCultureIgnoreCase);
                        if (!match)
                        {
                            var info = p.MainModule.FileVersionInfo;
                            match = name.Equals(info.FileDescription, StringComparison.CurrentCultureIgnoreCase)
                                || name.Equals(info.ProductName, StringComparison.CurrentCultureIgnoreCase);
                        }
                        // Asks the app to close, so it can still offer to save.
                        if (match && p.CloseMainWindow()) closed++;
                    }
                    catch (Exception) { /* a system process we may not look into */ }
                }
            }
            if (closed == 0) throw new UserError(name + L.T(" is not open.", " ist nicht geöffnet."));
            return name + L.T(" is closing.", " wird geschlossen.");
        }

        static string OpenFolder(string name)
        {
            Process.Start("explorer.exe", "\"" + PathOf(name) + "\"");
            return name + L.T(" is opening.", " wird geöffnet.");
        }

        public static string PathOf(string folder)
        {
            switch (folder.ToLowerInvariant())
            {
                case "downloads": return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                case "documents": return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                case "pictures": return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                case "music": return Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
                case "videos": return Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                case "desktop": return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            }
            throw new UserError(L.T("I do not know this folder.", "Diesen Ordner kenne ich nicht."));
        }

        public static string TypeText(string text)
        {
            uint pid;
            GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            if (pid == Process.GetCurrentProcess().Id)
                throw new UserError(L.T("Click into the window I should type in first.", "Klick zuerst in das Fenster, in das ich schreiben soll."));

            // Sent as Unicode, so it does not depend on the keyboard layout.
            var inputs = new Input[text.Length * 2];
            for (int i = 0; i < text.Length; i++)
            {
                // No line breaks: in a chat or a terminal, Enter would send the text.
                ushort ch = char.IsControl(text[i]) ? (ushort)' ' : text[i];
                for (int up = 0; up < 2; up++)
                {
                    inputs[i * 2 + up].Type = 1;
                    inputs[i * 2 + up].Key.Scan = ch;
                    inputs[i * 2 + up].Key.Flags = up == 0 ? 4u : 6u;
                }
            }
            if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input))) != inputs.Length)
                throw new UserError(L.T("I am not allowed to type in this window.", "In dieses Fenster darf ich nicht schreiben."));
            return L.T("Typed.", "Geschrieben.");
        }

        static string TakeScreenshot()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "HeyPC");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "Screenshot " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".png");
            Rectangle area = SystemInformation.VirtualScreen;
            using (var bmp = new Bitmap(area.Width, area.Height))
            {
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
                bmp.Save(file, ImageFormat.Png);
            }
            return L.T("Screenshot saved in Pictures, HeyPC.", "Screenshot gespeichert, im Ordner Bilder, HeyPC.");
        }

        static string RunPowerShell(string script)
        {
            string full = "$ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; $ErrorActionPreference='Stop';\n" +
                "try { & {\n" + script + "\n} } catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }";
            var info = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -OutputFormat Text -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(full)))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            };
            using (var p = Process.Start(info))
            {
                Task<string> output = p.StandardOutput.ReadToEndAsync();
                Task<string> error = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(PowerShellTimeoutMs))
                {
                    try { p.Kill(); } catch (Exception) { }
                    throw new UserError(L.T("Stopped, it took longer than a minute.", "Abgebrochen, das hat länger als eine Minute gedauert."));
                }
                // Programs started by the script can keep the pipe open.
                Task.WaitAll(new Task[] { output, error }, 2000);
                string text = output.IsCompleted ? output.Result.Trim() : "";
                if (p.ExitCode != 0)
                    throw new UserError(L.T("The command failed. ", "Der Befehl ist fehlgeschlagen. ") + (error.IsCompleted ? Shorten(error.Result.Trim(), 600) : ""));
                return text.Length == 0 ? Done : Shorten(text, 1500);
            }
        }

        static string Shorten(string s, int max)
        {
            return s.Length <= max ? s : s.Substring(0, max) + " …";
        }
    }

    /// <summary>A problem whose message is meant for the user.</summary>
    public class UserError : Exception
    {
        public UserError(string message) : base(message) { }
    }
}
