using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace HeyPC
{
    /// <summary>The installed Steam games, read from the files in which Steam lists them.</summary>
    public static class Steam
    {
        /// <summary>Name -> link that starts the game. Empty without Steam.</summary>
        public static Dictionary<string, string> InstalledGames()
        {
            var games = new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);
            try
            {
                string root;
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) root = key == null ? null : key.GetValue("SteamPath") as string;
                if (string.IsNullOrEmpty(root)) return games;
                string list = Path.Combine(root, "steamapps", "libraryfolders.vdf");
                if (!File.Exists(list)) return games;
                foreach (Match library in Regex.Matches(File.ReadAllText(list, Encoding.UTF8), "\"path\"\\s+\"([^\"]+)\""))
                {
                    string folder = Path.Combine(library.Groups[1].Value.Replace(@"\\", @"\"), "steamapps");
                    if (!Directory.Exists(folder)) continue; // a drive that is not connected
                    foreach (string file in Directory.GetFiles(folder, "appmanifest_*.acf"))
                    {
                        try { Add(games, File.ReadAllText(file, Encoding.UTF8)); }
                        catch (IOException) { /* Steam is writing it right now */ }
                    }
                }
            }
            catch (Exception) { /* the other commands still work without the games */ }
            return games;
        }

        public static void Add(IDictionary<string, string> games, string manifest)
        {
            string id = Value(manifest, "appid"), name = Regex.Replace(Value(manifest, "name"), "[™®©]", "").Trim();
            int state;
            const int installed = 4;
            if (!Regex.IsMatch(id, @"^\d+$") || name.Length < 2 || !int.TryParse(Value(manifest, "StateFlags"), out state) || (state & installed) == 0) return;
            if (Regex.IsMatch(name, "Redistributable|^Proton |Steam Linux Runtime")) return;
            games[name] = "steam://rungameid/" + id;
        }

        static string Value(string manifest, string key)
        {
            return Regex.Match(manifest, "\"" + key + "\"\\s+\"([^\"]*)\"").Groups[1].Value;
        }
    }
}
