using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace HeyPC
{
    /// <summary>Writes numbers as words: the natural voices stumble over long ones in digits.</summary>
    static class NumberWords
    {
        static readonly string[] German = "null eins zwei drei vier fünf sechs sieben acht neun zehn elf zwölf dreizehn vierzehn fünfzehn sechzehn siebzehn achtzehn neunzehn".Split(' ');
        static readonly string[] GermanTens = "- - zwanzig dreißig vierzig fünfzig sechzig siebzig achtzig neunzig".Split(' ');
        static readonly string[] English = "zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen".Split(' ');
        static readonly string[] EnglishTens = "- - twenty thirty forty fifty sixty seventy eighty ninety".Split(' ');

        /// <summary>For a text in German or English. Others stay as they are.</summary>
        public static string Spell(string text, string culture)
        {
            bool german = culture.StartsWith("de");
            if (!german && !culture.StartsWith("en")) return text;
            if (german) text = Regex.Replace(text, @"\b(\d{1,2}):(\d\d) Uhr\b", m => int.Parse(m.Groups[1].Value) + " Uhr" + (m.Groups[2].Value == "00" ? "" : " " + int.Parse(m.Groups[2].Value)));
            text = german
                ? Regex.Replace(text, @"(?:\b((?i:am|zum|vom|dem|den|der|ab)) )?(?<![\d.,])(\d{1,2})\. (" + LifeDate.GermanMonths + @")(?: (\d{4})\b)?", m =>
                    (m.Groups[1].Success ? m.Groups[1].Value + " " : "") + Ordinal(int.Parse(m.Groups[2].Value)) + (m.Groups[1].Value.ToLowerInvariant() == "der" ? "" : m.Groups[1].Success ? "n" : "r") + " " + m.Groups[3].Value + YearAfter(m.Groups[4].Value, true))
                : Regex.Replace(text, @"\b(" + LifeDate.EnglishMonths + @")(?: (\d{1,2})\b(,)?)?(?: (\d{4})\b)?", m =>
                    m.Groups[1].Value + (m.Groups[2].Success ? " " + EnglishOrdinal(int.Parse(m.Groups[2].Value)) + m.Groups[3].Value : "") + YearAfter(m.Groups[4].Value, false));
            text = Regex.Replace(text, @"(?<=\d) ?%", german ? " Prozent" : " percent");
            text = Regex.Replace(text, @"(?<=\d) ?€", " Euro");
            string pattern = german ? @"(?<![\w.,:/-])(\d{1,3}(?:\.\d{3})+|\d+)(?:,(\d+))?(?![\w:/]|[.,]\d)" : @"(?<![\w.,:/-])(\d{1,3}(?:,\d{3})+|\d+)(?:\.(\d+))?(?![\w:/]|[.,]\d)";
            return Regex.Replace(text, pattern, m =>
            {
                long number;
                string decimals = m.Groups[2].Value;
                if (!long.TryParse(Regex.Replace(m.Groups[1].Value, "[.,]", ""), NumberStyles.None, CultureInfo.InvariantCulture, out number) || number >= 1000000000000) return m.Value;
                // Small ones are fine in digits, and may be a date: "am 3. Mai".
                if (number < 100 && decimals.Length == 0) return m.Value;
                string words = german ? InGerman(number, true) : InEnglish(number);
                if (decimals.Length > 0) words += (german ? " Komma " : " point ") + string.Join(" ", decimals.Select(d => (german ? German : English)[d - '0']));
                return words;
            });
        }

        /// <summary>"erste", "vierzehnte", "zwanzigste"</summary>
        static string Ordinal(int n)
        {
            return n == 1 ? "erste" : n == 3 ? "dritte" : n == 7 ? "siebte" : n == 8 ? "achte" : InGerman(n, true) + (n < 20 ? "te" : "ste");
        }

        static string EnglishOrdinal(int n)
        {
            string[] odd = "zeroth first second third fourth fifth sixth seventh eighth ninth tenth eleventh twelfth".Split(' ');
            return n <= 12 ? odd[n] : n < 20 ? English[n] + "th" : n % 10 == 0 ? EnglishTens[n / 10].TrimEnd('y') + "ieth" : EnglishTens[n / 10] + "-" + odd[n % 10];
        }

        static string YearAfter(string year, bool german)
        {
            if (year.Length == 0) return "";
            int n = int.Parse(year), rest = n % 100;
            if (n < 1100 || n >= 2000 && n < 2100 || n % 1000 < 100) return " " + (german ? InGerman(n, true) : InEnglish(n));
            if (german) return " " + InGerman(n / 100, false) + "hundert" + (rest == 0 ? "" : InGerman(rest, true));
            return " " + InEnglish(n / 100) + " " + (rest == 0 ? "hundred" : (rest < 10 ? "oh " : "") + InEnglish(rest));
        }

        static string InGerman(long n, bool last)
        {
            if (n >= 1000000000) return Large(n, 1000000000, "Milliarde", "Milliarden");
            if (n >= 1000000) return Large(n, 1000000, "Million", "Millionen");
            if (n > 1500 && n < 2000) return InGerman(n / 100, false) + "hundert" + (n % 100 == 0 ? "" : InGerman(n % 100, last)); // years
            if (n >= 1000) return InGerman(n / 1000, false) + "tausend" + (n % 1000 == 0 ? "" : InGerman(n % 1000, last));
            if (n >= 100) return InGerman(n / 100, false) + "hundert" + (n % 100 == 0 ? "" : InGerman(n % 100, last));
            if (n >= 20) return (n % 10 == 0 ? "" : InGerman(n % 10, false) + "und") + GermanTens[n / 10];
            return n == 1 && !last ? "ein" : German[n];
        }

        static string Large(long n, long unit, string one, string many)
        {
            long count = n / unit;
            return (count == 1 ? "eine " + one : InGerman(count, false) + " " + many) + (n % unit == 0 ? "" : " " + InGerman(n % unit, true));
        }

        static string InEnglish(long n)
        {
            foreach (var u in new[] { new { Size = 1000000000L, Name = "billion" }, new { Size = 1000000L, Name = "million" }, new { Size = 1000L, Name = "thousand" }, new { Size = 100L, Name = "hundred" } })
                if (n >= u.Size) return InEnglish(n / u.Size) + " " + u.Name + (n % u.Size == 0 ? "" : " " + InEnglish(n % u.Size));
            return n >= 20 ? EnglishTens[n / 10] + (n % 10 == 0 ? "" : "-" + English[n % 10]) : English[n];
        }
    }
}
