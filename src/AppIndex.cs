using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HeyPC
{
    /// <summary>All apps from the Start menu (desktop and Store apps, from shell:AppsFolder) and the installed Steam games.</summary>
    public class AppIndex
    {
        readonly Dictionary<string, string> idByName =
            new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);
        readonly IDictionary<string, string> games;

        /// <summary>Spoken name -> possible names in the Start menu.</summary>
        static readonly Dictionary<string, string[]> Aliases =
            new Dictionary<string, string[]>(StringComparer.CurrentCultureIgnoreCase)
            {
                { "Chrome", new[] { "Google Chrome" } },
                { "Edge", new[] { "Microsoft Edge" } },
                { "Browser", new[] { "Google Chrome", "Microsoft Edge", "Firefox" } },
                { "Explorer", new[] { "Explorer", "Datei-Explorer", "File Explorer" } },
                { "Datei Explorer", new[] { "Explorer", "Datei-Explorer", "File Explorer" } },
                { "Editor", new[] { "Editor", "Notepad" } },
                { "Notizblock", new[] { "Editor", "Notepad" } },
                { "Notepad", new[] { "Editor", "Notepad" } },
                { "Taschenrechner", new[] { "Rechner", "Calculator" } },
                { "Rechner", new[] { "Rechner", "Calculator" } },
                { "Settings", new[] { "Settings", "Einstellungen" } },
                { "Calculator", new[] { "Calculator", "Rechner" } },
                { "Camera", new[] { "Camera", "Kamera" } },
                { "Photos", new[] { "Photos", "Fotos", "Microsoft Fotos" } },
                { "File Explorer", new[] { "File Explorer", "Explorer", "Datei-Explorer" } },
                { "Einstellungen", new[] { "Einstellungen", "Settings" } },
                { "Task Manager", new[] { "Task-Manager", "Task Manager" } },
                { "Visual Studio Code", new[] { "Visual Studio Code" } },
                { "Terminal", new[] { "Terminal", "Windows Terminal" } },
                // By ear, for the German recognizer
                { "Diskord", new[] { "Discord" } },
                { "Stiem", new[] { "Steam" } },
                { "Spottifei", new[] { "Spotify" } },
                { "Kamera", new[] { "Kamera", "Camera" } },
                { "Fotos", new[] { "Fotos", "Photos", "Microsoft Fotos" } }
            };

        public AppIndex(IDictionary<string, string> entries, IDictionary<string, string> steamGames = null)
        {
            games = steamGames ?? new Dictionary<string, string>();
            // Many games are in the Start menu as well.
            foreach (var e in entries)
                if (!games.Keys.Any(g => HeyPC.Names.Same(g, e.Key))) idByName[e.Key] = e.Value;
        }

        /// <summary>Must run on an STA thread (the UI thread is one).</summary>
        public static AppIndex FromStartMenu()
        {
            var found = new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
                {
                    string name = ((string)item.Name ?? "").Trim();
                    string id = (string)item.Path;
                    if (name.Length < 2 || found.ContainsKey(name)) continue;
                    if (id.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;
                    if (Regex.IsMatch(name, "uninstall|deinstall|readme|release notes", RegexOptions.IgnoreCase)) continue;
                    found[name] = id;
                }
            }
            catch (Exception) { /* the other commands still work without the list */ }
            return new AppIndex(found, Steam.InstalledGames());
        }

        public IEnumerable<string> Names
        {
            get { return idByName.Keys.Concat(games.Keys).Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(n => n); }
        }

        public IEnumerable<string> Games
        {
            get { return games.Keys.OrderBy(n => n); }
        }

        /// <summary>"Portal" for "Portal 2", as long as only one game can be meant. Spoken name -> game.</summary>
        public IDictionary<string, string> ShortGames
        {
            get
            {
                if (shortGames != null) return shortGames;
                var all = games.Keys.Select(g => new { Game = g, Short = Regex.Replace(g, @"\s*[:–(].*$|\s+-\s.*$|\s+(?:\d{1,4}|[IVX]+)$", "").Trim() }).ToList();
                return shortGames = all.Where(g => g.Short.Length >= 4 && g.Short != g.Game && all.Count(o => o.Short == g.Short) == 1
                        && !Aliases.ContainsKey(g.Short) && HeyPC.Names.Find(g.Short, idByName.Keys) == null)
                    .ToDictionary(g => g.Short, g => g.Game, StringComparer.CurrentCultureIgnoreCase);
            }
        }
        IDictionary<string, string> shortGames;

        /// <summary>Everything one can say after "open".</summary>
        public IEnumerable<string> SpokenNames
        {
            get
            {
                return Names
                    .Concat(Aliases.Keys.Where(a => Find(a) != null))
                    .Concat(ShortGames.Keys)
                    .Distinct(StringComparer.CurrentCultureIgnoreCase);
            }
        }

        public string IdOf(string name)
        {
            string id;
            return games.TryGetValue(name, out id) || idByName.TryGetValue(name, out id) ? id : null;
        }

        /// <summary>Resolves a spoken name to the exact Start menu name, or null.</summary>
        public string Find(string spoken)
        {
            spoken = Regex.Replace((spoken ?? "").Trim(), @"^(den|die|das|the|my)\s+", "", RegexOptions.IgnoreCase);
            if (spoken.Length == 0) return null;

            string exact = idByName.Keys.FirstOrDefault(n => string.Equals(n, spoken, StringComparison.CurrentCultureIgnoreCase));
            if (exact != null) return exact;

            string[] candidates;
            if (Aliases.TryGetValue(spoken, out candidates))
            {
                string hit = candidates.FirstOrDefault(c => idByName.ContainsKey(c));
                if (hit != null) return idByName.Keys.First(n => string.Equals(n, hit, StringComparison.CurrentCultureIgnoreCase));
            }

            // Apps first: "Minecraft" is the app, although there may be a game called "Minecraft Legends".
            return HeyPC.Names.Find(spoken, idByName.Keys) ?? FindGame(spoken);
        }

        public string FindGame(string spoken)
        {
            string game = ShortGames.Keys.FirstOrDefault(s => HeyPC.Names.Same(s, spoken));
            return game != null && !games.Keys.Any(g => HeyPC.Names.Same(g, spoken)) ? ShortGames[game] : HeyPC.Names.Find(spoken, games.Keys);
        }

        /// <summary>A game whose name sounds almost like this, also by its short name.</summary>
        public string ClosestGame(string spoken, int extra)
        {
            string near = HeyPC.Names.Closest(spoken, games.Keys.Concat(ShortGames.Keys), extra);
            return near == null ? null : FindGame(near);
        }
    }
}
