using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HeyPC
{
    /// <summary>All apps from the Start menu (desktop and Store apps), read from shell:AppsFolder.</summary>
    public class AppIndex
    {
        readonly Dictionary<string, string> idByName =
            new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);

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

        public AppIndex(IDictionary<string, string> entries)
        {
            foreach (var e in entries) idByName[e.Key] = e.Value;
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
            return new AppIndex(found);
        }

        public IEnumerable<string> Names
        {
            get { return idByName.Keys.OrderBy(n => n); }
        }

        /// <summary>Everything one can say after "open".</summary>
        public IEnumerable<string> SpokenNames
        {
            get
            {
                return idByName.Keys
                    .Concat(Aliases.Keys.Where(a => Find(a) != null))
                    .Distinct(StringComparer.CurrentCultureIgnoreCase);
            }
        }

        public string IdOf(string name)
        {
            string id;
            return idByName.TryGetValue(name, out id) ? id : null;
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

            if (spoken.Length < 4) return null;
            // Whole words only, and only when it is unambiguous.
            var partial = idByName.Keys
                .Where(n => Regex.IsMatch(n, @"\b" + Regex.Escape(spoken) + @"\b", RegexOptions.IgnoreCase))
                .ToList();
            return partial.Count == 1 ? partial[0] : null;
        }
    }
}
