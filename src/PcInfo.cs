using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace HeyPC
{
    /// <summary>Questions about this PC, such as the largest files in a folder. It only looks, and nothing leaves the PC.</summary>
    public static class PcInfo
    {
        const string GermanFolder = @"(?: (?:in|im|auf|unter|aus|von)(?: mein\w*| dem| den| der)?(?: Ordner)? (?<folder>.+?)(?:[ -]?Ordner)?)";
        const string GermanBiggest = @"(?<which>größten?|größter|neu(?:e)?sten?|letzten?|aktuellsten|ältesten?)";
        static readonly string[] GermanFiles =
        {
            "^(?:welche|was)(?: sind| ist)?(?: die)?(?: (?<count>\\w+))? (?:Datei(?:en)?|Sachen|Downloads)" + GermanFolder + "? (?:sind|ist)(?: denn)? (?:die |am )" + GermanBiggest + "$",
            "^(?:(?:welche|was|wie|zeige?|nenne?|liste?|sag|sage|gib)(?: sind| ist| heißen| heißt| mir| mal| bitte| auf)* )?(?:die |meine |der |das )?(?:(?<count>\\w+) )?" + GermanBiggest + " (?:Datei(?:en)?|Sachen|Downloads?|Dokumente?|Bilder?|Videos?)" + GermanFolder + "?(?: an| auf)?$"
        };
        const string EnglishFolder = @"(?: (?:in|on|from)(?: my| the)? (?<folder>.+?)(?: folder)?)";
        const string EnglishBiggest = "(?<which>biggest|largest|newest|latest|most recent|last|oldest)";
        static readonly string[] EnglishFiles =
        {
            "^(?:what|which)(?: are)?(?: the)?(?: (?<count>\\w+))? files" + EnglishFolder + "? are the " + EnglishBiggest + "$",
            "^(?:(?:what are|what is|what's|show me|show|list|which are|name) )?(?:the |my )?(?:(?<count>\\w+) )?" + EnglishBiggest + "(?: (?<count2>\\w+))? (?:files?|downloads?|documents?|pictures?|videos?)" + EnglishFolder + "?$"
        };
        static readonly string[][] Others =
        {
            new[] { "disk", @"^(?:wie ?viel|was)(?: \w+)? ?(?:Speicher(?:platz)?|Platz|Festplattenspeicher|GB|Gigabyte)\b(?!.*Arbeitsspeicher).*\b(?:frei|übrig|noch|habe ich|ist)\b.*$", @"^how much (?:disk |storage |free |hard drive )*(?:space|storage)\b.*$" },
            new[] { "disk", @"^wie voll ist (?:meine?|die|der) (?:Festplatte|Platte|SSD|Speicher|Laufwerk).*$", @"^how full is (?:my|the) (?:disk|drive|ssd|hard drive).*$" },
            new[] { "battery", @"^wie (?:voll|viel Prozent|geladen) (?:ist|hat)(?: mein| der| mein Laptop)? (?:Akku|Batterie|Akku noch).*$|^wie ?viel (?:Akku|Batterie|Prozent Akku)\b.*$|^Akkustand$", @"^(?:how much battery|what is my battery|battery level|how full is (?:my|the) battery).*$" },
            new[] { "memory", @"^(?:wie ?viel (?:RAM|Arbeitsspeicher)\b.*|wie voll ist (?:mein|der) (?:RAM|Arbeitsspeicher).*)$", @"^how much (?:RAM|memory)\b.*$" },
            new[] { "uptime", @"^(?:wie lange|seit wann) (?:läuft|ist) (?:mein|der|dieser) (?:PC|Computer|Rechner)(?: schon| bereits)*(?: an)?$", @"^how long has (?:my|the) (?:PC|computer) been (?:on|running)$" }
        };
        static readonly string[] Folders = { "Downloads=Downloads", "Documents=Dokumente|Dokumenten|Eigene Dokumente", "Pictures=Bilder|Bildern|Fotos", "Music=Musik", "Videos=Videos", "Desktop=Desktop|Schreibtisch" };
        const string GermanNumbers = "null eins zwei drei vier fünf sechs sieben acht neun zehn", EnglishNumbers = "zero one two three four five six seven eight nine ten";

        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(byte[] status);

        /// <summary>"files | largest | 5 | Downloads" or "disk", or null when it is no such question.</summary>
        public static string Read(string text)
        {
            foreach (string pattern in L.German ? GermanFiles : EnglishFiles)
            {
                Match m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                string which = m.Groups["which"].Value.ToLowerInvariant(), spoken = m.Groups["folder"].Value.Trim();
                // "die letzten Bilder" without a folder means the pictures, "die neuesten Downloads" the downloads.
                Match kind = Regex.Match(text, @"\b(Downloads?|Dokumente?|Documents?|Bilder?|Pictures?|Videos?)\b", RegexOptions.IgnoreCase);
                string folder = Folder(spoken.Length > 0 ? spoken : kind.Success ? kind.Value : "Downloads");
                if (folder == null) return null;
                int count = Number(m.Groups["count"].Value.Length > 0 ? m.Groups["count"].Value : m.Groups["count2"].Value);
                bool one = Regex.IsMatch(text, @"\b(?:größte|neueste|neuste|letzte|älteste) (?:Datei|Download|Bild|Video|Dokument)\b|\b(?:file|download|picture|video|document)\b(?! are)", RegexOptions.IgnoreCase) && !Regex.IsMatch(text, "Dateien|files", RegexOptions.IgnoreCase);
                string order = Regex.IsMatch(which, "^(?:gr|big|lar)") ? "largest" : Regex.IsMatch(which, "^(?:ä|old)") ? "oldest" : "newest";
                return "files | " + order + " | " + (one ? 1 : count == 0 ? 5 : count) + " | " + folder;
            }
            foreach (string[] other in Others) if (Regex.IsMatch(text, other[L.German ? 1 : 2], RegexOptions.IgnoreCase)) return other[0];
            return null;
        }

        static int Number(string word)
        {
            int n;
            if (int.TryParse(word, out n)) return Math.Max(1, Math.Min(10, n));
            n = Array.IndexOf(L.T(EnglishNumbers, GermanNumbers).Split(' '), word.ToLowerInvariant());
            return n > 0 ? n : 0;
        }

        static string Folder(string spoken)
        {
            foreach (string f in Folders)
            {
                string[] p = f.Split('=');
                if (p[1].Split('|').Concat(new[] { p[0], p[0].TrimEnd('s') }).Any(n => n.Equals(spoken, StringComparison.CurrentCultureIgnoreCase) || (n + "s").Equals(spoken, StringComparison.CurrentCultureIgnoreCase))) return p[0];
            }
            return null;
        }

        public static Reply Answer(string request)
        {
            string[] r = request.Split(new[] { " | " }, StringSplitOptions.None);
            switch (r[0])
            {
                case "files": return Files(Executor.PathOf(r[3]), r[3], r[1], int.Parse(r[2]));
                case "disk": return Disks();
                case "battery": return Battery();
                case "memory": return Memory();
                default: return Uptime();
            }
        }

        /// <summary>Also in the folders inside. After 6 seconds it answers with what it has seen.</summary>
        public static Reply Files(string path, string folder, string order, int count)
        {
            var all = new List<FileInfo>();
            var folders = new Stack<string>(new[] { path });
            var watch = Stopwatch.StartNew();
            while (folders.Count > 0 && watch.Elapsed.TotalSeconds < 6)
            {
                try
                {
                    var dir = new DirectoryInfo(folders.Pop());
                    all.AddRange(dir.GetFiles().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0));
                    foreach (var d in dir.GetDirectories())
                        if ((d.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) == 0) folders.Push(d.FullName);
                }
                catch (UnauthorizedAccessException) { }
                catch (IOException) { }
            }
            string where = L.T(folder, Folders.First(f => f.StartsWith(folder + "=")).Split('=')[1].Split('|')[0]);
            if (all.Count == 0) throw new UserError(L.T("There are no files in " + where + ".", "In " + where + " sind keine Dateien."));
            bool largest = order == "largest";
            var found = (largest ? all.OrderByDescending(f => f.Length) : order == "oldest" ? all.OrderBy(f => f.LastWriteTime) : all.OrderByDescending(f => f.LastWriteTime)).Take(count).ToList();
            Func<FileInfo, string> note = f => largest ? Size(f.Length) : f.LastWriteTime.ToString(L.T("MMM d, H:mm", "d. MMM, H:mm"), new CultureInfo(L.T("en-US", "de-DE")));
            string kind = largest ? L.T("Largest", "Größte") : order == "oldest" ? L.T("Oldest", "Älteste") : L.T("Newest", "Neueste");
            var reply = new Reply
            {
                Question = kind + (found.Count == 1 ? L.T(" file in ", " Datei in ") : L.T(" files in ", " Dateien in ")) + where,
                Text = string.Join("\n", found.Select(f => Short(f.Name, 44) + "  ·  " + note(f)))
            };
            // Nobody wants to hear ten file names.
            string first = Spoken(found[0].Name);
            reply.Speech = kind + L.T(" is ", " Datei ist ") + first + (largest ? L.T(" with ", " mit ") + Size(found[0].Length) : "") + (found.Count > 1 ? L.T(". The others are on the screen.", ". Die anderen stehen oben am Bildschirm.") : ".");
            if (!L.German) reply.Speech = "The " + reply.Speech.Substring(0, 1).ToLower() + reply.Speech.Substring(1).Replace("est is ", "est file is ");
            else reply.Speech = "Die " + reply.Speech.Substring(0, 1).ToLower() + reply.Speech.Substring(1);
            return reply;
        }

        static string Short(string name, int most)
        {
            return name.Length <= most ? name : name.Substring(0, most - 13) + "…" + name.Substring(name.Length - 12);
        }

        static string Spoken(string file)
        {
            string name = Regex.Replace(Path.GetFileNameWithoutExtension(file), @"[_\-.]+", " ").Trim();
            return name.Length <= 40 ? name : name.Substring(0, 40);
        }

        public static string Size(double bytes)
        {
            string[] units = { "Byte", "KB", "MB", "GB", "TB" };
            int u = 0;
            while (bytes >= 1000 && u < 4) { bytes /= 1024; u++; }
            return bytes.ToString(bytes < 10 && u > 1 ? "0.0" : "0", new CultureInfo(L.T("en-US", "de-DE"))) + " " + units[u];
        }

        static Reply Disks()
        {
            var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).ToList();
            return new Reply
            {
                Question = L.T("Free space", "Freier Speicherplatz"),
                Text = string.Join("\n", drives.Select(d => d.Name.TrimEnd('\\') + "  " + Size(d.AvailableFreeSpace) + L.T(" of ", " von ") + Size(d.TotalSize) + L.T(" free", " frei"))),
                Speech = string.Join(" ", drives.Select(d => L.T("On drive ", "Auf Laufwerk ") + d.Name[0] + L.T(" there are ", " sind noch ") + Size(d.AvailableFreeSpace) + L.T(" left.", " frei.")))
            };
        }

        static Reply Battery()
        {
            PowerStatus p = SystemInformation.PowerStatus;
            if ((p.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0 || p.BatteryLifePercent > 1)
                return Simple(L.T("Battery", "Akku"), L.T("This PC has no battery.", "Dieser PC hat keinen Akku."));
            bool plugged = p.PowerLineStatus == PowerLineStatus.Online;
            string percent = Math.Round(p.BatteryLifePercent * 100) + " %";
            return new Reply { Question = L.T("Battery", "Akku"), Text = percent, Detail = plugged ? L.T("plugged in", "am Netz") : "", Speech = L.T("The battery is at ", "Der Akku ist bei ") + percent.Replace(" %", L.T(" percent.", " Prozent.")) };
        }

        static Reply Memory()
        {
            var status = new byte[64];
            BitConverter.GetBytes(64).CopyTo(status, 0);
            GlobalMemoryStatusEx(status);
            double total = BitConverter.ToUInt64(status, 8), free = BitConverter.ToUInt64(status, 16);
            return new Reply { Question = L.T("Memory", "Arbeitsspeicher"), Text = Size(free) + L.T(" of ", " von ") + Size(total) + L.T(" free", " frei"), Speech = L.T("There are " + Size(free) + " of memory left.", "Es sind noch " + Size(free) + " Arbeitsspeicher frei.") };
        }

        static Reply Uptime()
        {
            TimeSpan t = TimeSpan.FromMilliseconds(GetTickCount64());
            string text = (t.Days > 0 ? t.Days + (t.Days == 1 ? L.T(" day, ", " Tag, ") : L.T(" days, ", " Tage, ")) : "") + t.Hours + (t.Hours == 1 ? L.T(" hour", " Stunde") : L.T(" hours", " Stunden")) + L.T(" and ", " und ") + t.Minutes + L.T(" minutes", " Minuten");
            return new Reply { Question = L.T("The PC has been on for", "Der PC läuft seit"), Text = text, Speech = L.T("The PC has been on for ", "Der PC läuft seit ") + text.Replace("Tage,", "Tagen,") + "." };
        }

        static Reply Simple(string question, string text)
        {
            return new Reply { Question = question, Text = text, Speech = text };
        }
    }
}
