using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HeyPC
{
    /// <summary>Finds the app, game or playlist that was meant, although speech is never spelled like the name.</summary>
    public static class Names
    {
        static readonly Dictionary<string, string> Numbers = MakeNumbers();

        static Dictionary<string, string> MakeNumbers()
        {
            var d = new Dictionary<string, string>();
            foreach (string row in new[]
            {
                "null eins zwei drei vier fünf sechs sieben acht neun zehn",
                "zero one two three four five six seven eight nine ten",
                "- i ii iii iv v vi vii viii ix x"
            })
            {
                string[] words = row.Split(' ');
                for (int i = 0; i < words.Length; i++) d[Fold(words[i])] = i.ToString();
            }
            return d;
        }

        static string Fold(string s)
        {
            return string.Concat(s.ToLowerInvariant().Normalize(NormalizationForm.FormD)
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
        }

        /// <summary>"Warhammer I" and "warhammer eins" both become "warhammer 1", "Half-Life 2" becomes "half life 2".</summary>
        public static string Simple(string name)
        {
            string s = Regex.Replace(name ?? "", "[™®©'’]", "");
            string number;
            return string.Join(" ", Regex.Matches(Fold(s), @"[\p{L}\p{N}]+").Cast<Match>()
                .Select(m => Numbers.TryGetValue(m.Value, out number) ? number : m.Value));
        }

        static string Joined(string name)
        {
            return Simple(name).Replace(" ", "");
        }

        public static bool Same(string a, string b)
        {
            string x = Joined(a);
            return x.Length > 0 && x == Joined(b);
        }

        /// <summary>The same words, or the only name that contains them. Otherwise null.</summary>
        public static string Find(string spoken, IEnumerable<string> names)
        {
            string wanted = Simple(spoken);
            if (wanted.Length == 0) return null;
            var all = names.ToList();
            string same = all.FirstOrDefault(n => Same(n, spoken));
            if (same != null || wanted.Length < 4) return same;
            // Whole words only, and only when it is unambiguous.
            var partial = all.Where(n => (" " + Simple(n) + " ").Contains(" " + wanted + " ")).Take(2).ToList();
            return partial.Count == 1 ? partial[0] : null;
        }

        /// <summary>
        /// The name that differs by a letter or two, such as "Rechler" for "Rechner", or null.
        /// Short names have to be right, because there one letter makes another word.
        /// </summary>
        public static string Closest(string spoken, IEnumerable<string> names, int extra = 0)
        {
            string wanted = Joined(spoken);
            int allowed = wanted.Length < 5 ? 0 : wanted.Length < 10 ? 1 : wanted.Length < 16 ? 2 : 3;
            if (allowed == 0) return null;
            allowed += extra; // for when only a few names are possible anyway
            // Numbers have to be right: "Portal 2" is not "Portal 3".
            string digits = Digits(wanted);
            var near = names.Select(n => new { Name = n, Text = Joined(n) })
                .Where(n => Math.Abs(n.Text.Length - wanted.Length) <= allowed && Digits(n.Text) == digits)
                .Select(n => new { n.Name, Distance = Distance(wanted, n.Text) })
                .Where(n => n.Distance <= allowed).OrderBy(n => n.Distance).ToList();
            return near.Count == 0 || near.Count > 1 && near[0].Distance == near[1].Distance ? null : near[0].Name;
        }

        /// <summary>
        /// A name after one of these words, even when everything was written as one: "Startewarhammer 1".
        /// </summary>
        public static string Glued(string text, string[] starts, IEnumerable<string> names, int extra)
        {
            string all = Joined(text);
            var list = names.ToList();
            foreach (string start in starts.Select(Joined).Where(s => all.StartsWith(s)).OrderByDescending(s => s.Length))
            {
                string rest = all.Substring(start.Length);
                string found = rest.Length < 5 ? null : list.FirstOrDefault(n => Joined(n) == rest) ?? Closest(rest, list, extra);
                if (found != null) return found;
            }
            return null;
        }

        static string Digits(string s)
        {
            return string.Concat(s.Where(char.IsDigit));
        }

        /// <summary>How many letters have to be changed, added or removed (Levenshtein).</summary>
        internal static int Distance(string a, string b)
        {
            var row = Enumerable.Range(0, b.Length + 1).ToArray();
            for (int i = 1; i <= a.Length; i++)
            {
                int diagonal = row[0];
                row[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int next = Math.Min(Math.Min(row[j], row[j - 1]) + 1, diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                    diagonal = row[j];
                    row[j] = next;
                }
            }
            return row[b.Length];
        }
    }
}
