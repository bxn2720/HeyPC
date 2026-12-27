using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HeyPC
{
    /// <summary>A question with its answer, for the card below the waves.</summary>
    public class Reply
    {
        public string Question = "", Text = "";
        /// <summary>What is said aloud. Foreign follows in the voice of its own language.</summary>
        public string Speech = "", Foreign = "", Language = "";
        /// <summary>For people: a picture, a small line below the answer and the page it comes from.</summary>
        public System.Drawing.Bitmap Picture;
        public string Detail = "", Source = "";

        public override string ToString()
        {
            if (Source.Length > 0) return Question + ": " + Text + (Detail.Length > 0 ? " (" + Detail + ")" : "") + "\n" + Source;
            return Question.Length == 0 ? Text : Question + (Language.Length > 0 || Text.EndsWith(".") ? ": " : " = ") + Text;
        }
    }

    /// <summary>Works out spoken sums: "was ist die Wurzel aus 16", "20 plus 50", "10 percent of 200".</summary>
    public static class Calculator
    {
        // Kinds: n number, + - * / ^, q squared, c cubed, r root, R cube root, k part of (half, a third), % percent, v "of", ! ( )
        class Token
        {
            public char Kind;
            public decimal Value;
            public string Shown = "", Said = "";
            public bool Word;
        }

        class NoSum : Exception { }

        const string GermanStart = @"^(?:(?:und|also|sag mir|sag mal|weißt du|kannst du(?: mir)?(?: mal)?(?: sagen| ausrechnen)?|rechne?(?: mir)?(?: mal)?(?: bitte)?(?: aus)?|berechne(?: mir)?(?: mal)?(?: bitte)?)[,:]? )*(?:(?:was|das|wie ?viel) (?:ist|is|sind|ergibt|ergeben|macht|machen|gibt|wäre|wären)(?: denn| eigentlich| noch ?mal| bitte)? )?";
        const string GermanEnd = @"(?: (?:ist gleich|gleich|ergibt|ausrechnen|ausgerechnet|berechnen))?(?: ?=)?$";
        const string EnglishStart = @"^(?:(?:and|so|tell me|can you tell me|do you know|calculate|compute|work out)[,:]? )*(?:(?:what is|what's|whats|what are|how much is|how much are|what does) )?";
        const string EnglishEnd = @"(?: (?:equals|equal|is|make))?(?: ?=)?$";

        // The longer ones first.
        static readonly string[][] German =
        {
            new[] { "R", "(?:die )?(?:dritte wurzel|kubikwurzel)(?: (?:aus|von|auf))?" },
            new[] { "r", "(?:die )?(?:zweite |quadrat)?wurzel(?: (?:aus|von|auf))?" },
            new[] { "k2", "(?:die )?hälfte (?:von|aus)" }, new[] { "k3", "(?:ein )?drittel (?:von|aus)" }, new[] { "k4", "(?:ein )?viertel (?:von|aus)" },
            new[] { "d", "(?:das )?doppelte (?:von|aus)" },
            new[] { "q", "(?:zum|im|hoch) quadrat|quadrat" }, new[] { "^", "hoch" }, new[] { "!", "fakultät" },
            new[] { "+", "plus|und|addiert mit|zuzüglich" }, new[] { "-", "minus|weniger|abzüglich" },
            new[] { "*", "multipliziert mit|mal|x" }, new[] { "/", "(?:geteilt|dividiert) durch|durch|geteilt" },
            new[] { "%", "prozent" }, new[] { "v", "von|der|aus" }, new[] { "(", "klammer auf" }, new[] { ")", "klammer zu" }, new[] { ",", "komma" }
        };
        static readonly string[][] English =
        {
            new[] { "R", "(?:the )?cube root(?: of)?" }, new[] { "r", "(?:the )?(?:square )?root(?: of)?" },
            new[] { "k2", "(?:a )?half (?:of )?" }, new[] { "k3", "(?:a |one )?third of" }, new[] { "k4", "(?:a |one )?quarter of" }, new[] { "d", "(?:twice|double)" },
            new[] { "q", "squared" }, new[] { "c", "cubed" }, new[] { "^", "to the power of|raised to|to the" }, new[] { "!", "factorial" },
            new[] { "+", "plus|added to" }, new[] { "-", "minus|less" }, new[] { "*", "times|multiplied by|x" }, new[] { "/", "divided by|over|by" },
            new[] { "%", "percent|per cent" }, new[] { "v", "of" }, new[] { "(", "open bracket" }, new[] { ")", "close bracket" }, new[] { ",", "point" }
        };

        static readonly Dictionary<string, decimal> GermanNumbers = Table("null 0|ein 1|eins 1|eine 1|einen 1|zwei 2|zwo 2|drei 3|vier 4|fünf 5|sechs 6|sieben 7|acht 8|neun 9|zehn 10|elf 11|zwölf 12|dreizehn 13|vierzehn 14|fünfzehn 15|sechzehn 16|siebzehn 17|achtzehn 18|neunzehn 19|zwanzig 20|dreißig 30|dreissig 30|vierzig 40|fünfzig 50|sechzig 60|siebzig 70|achtzig 80|neunzig 90|hundert 100|tausend 1000|million 1000000|millionen 1000000|milliarde 1000000000|milliarden 1000000000|anderthalb 1.5|pi 3.14159265358979");
        static readonly Dictionary<string, decimal> EnglishNumbers = Table("zero 0|one 1|two 2|three 3|four 4|five 5|six 6|seven 7|eight 8|nine 9|ten 10|eleven 11|twelve 12|thirteen 13|fourteen 14|fifteen 15|sixteen 16|seventeen 17|eighteen 18|nineteen 19|twenty 20|thirty 30|forty 40|fifty 50|sixty 60|seventy 70|eighty 80|ninety 90|hundred 100|thousand 1000|million 1000000|billion 1000000000|pi 3.14159265358979");

        static Dictionary<string, decimal> Table(string all)
        {
            return all.Split('|').ToDictionary(s => s.Split(' ')[0], s => decimal.Parse(s.Split(' ')[1], CultureInfo.InvariantCulture));
        }

        /// <summary>Null when it is no sum.</summary>
        public static Reply Read(string text)
        {
            string t = Regex.Replace(text ?? "", @"\s+", " ").Trim().TrimEnd('.', '!', '?').ToLowerInvariant();
            if (t.Length > 200) return null;
            t = Regex.Replace(t, L.T(EnglishStart, GermanStart), "");
            t = Regex.Replace(t, L.T(EnglishEnd, GermanEnd), "").Trim();
            try
            {
                List<Token> tokens = Tokens(t);
                // Whisper likes to write "15% von 80%" when only the first percent was said.
                for (int i = 3; i < tokens.Count; i++)
                    if (tokens[i].Kind == '%' && tokens[i - 1].Kind == 'n' && tokens[i - 2].Kind == 'v' && tokens[i - 3].Kind == '%') tokens.RemoveAt(i);
                // At least two things to calculate with: "-5" and "7" are no sums.
                if (!tokens.Any(x => "+*/^qcrRk!v".IndexOf(x.Kind) >= 0) && !tokens.Skip(1).Any(x => x.Kind == '-')) return null;
                return Solve(tokens);
            }
            catch (NoSum) { return null; }
        }

        // ---------- words to tokens ----------

        static List<Token> Tokens(string t)
        {
            var list = new List<Token>();
            if (Regex.IsMatch(t, @"\d:\d\d\b")) throw new NoSum(); // a time
            if (!L.German) t = Regex.Replace(t, "(?<=ty)-(?=[a-z])", " ");
            string number = L.German ? @"\G(?:\d{1,3}(?:\.\d{3})+(?!\d)(?:,\d+)?|\d+(?:[.,]\d+)?)" : @"\G(?:\d{1,3}(?:,\d{3})+(?!\d)(?:\.\d+)?|\d+(?:\.\d+)?)";
            int at = 0;
            while (at < t.Length)
            {
                if (t[at] == ' ') { at++; continue; }
                Match m = new Regex(number).Match(t, at);
                if (m.Success)
                {
                    string digits = m.Value;
                    if (Regex.IsMatch(digits, L.German ? @"\.\d{3}(?!\d)" : @",\d{3}(?!\d)")) digits = digits.Replace(L.T(",", "."), "");
                    decimal value;
                    if (!decimal.TryParse(digits.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)) throw new NoSum();
                    AddNumber(list, value, false);
                    at += m.Length;
                    continue;
                }
                int symbol = "+-−–*×·/÷:^²³√%!()=".IndexOf(t[at]);
                if (symbol >= 0)
                {
                    char kind = "+---***///^qcr%!()="[symbol];
                    if (kind == '=') throw new NoSum();
                    list.Add(new Token { Kind = kind });
                    at++;
                    continue;
                }
                at = Word(list, t, at);
            }
            return list;
        }

        static int Word(List<Token> list, string t, int at)
        {
            foreach (string[] pair in L.German ? German : English)
            {
                Match m = new Regex(@"\G(?:" + pair[1] + @")(?![\p{L}])").Match(t, at);
                if (!m.Success) continue;
                int next = at + m.Length;
                if (pair[0] == ",") return Decimals(list, t, next);
                if (pair[0] == "d") list.Add(new Token { Kind = 'k', Value = 2, Shown = L.T("2 × ", "2 × "), Said = L.T("twice ", "das Doppelte von ") });
                else if (pair[0][0] == 'k')
                {
                    decimal part = pair[0][1] - '0';
                    list.Add(new Token
                    {
                        Kind = 'k', Value = 1 / part, Shown = (part == 2 ? "½" : part == 3 ? "⅓" : "¼") + L.T(" of ", " von "),
                        Said = part == 2 ? L.T("half of ", "die Hälfte von ") : part == 3 ? L.T("a third of ", "ein Drittel von ") : L.T("a quarter of ", "ein Viertel von ")
                    });
                }
                else list.Add(new Token { Kind = pair[0][0] });
                return next;
            }
            Match word = new Regex(@"\G\p{L}+").Match(t, at);
            // "two hundred and fifty"
            if (!L.German && word.Value == "and" && list.Count > 0 && list.Last().Kind == 'n')
            {
                if (!list.Last().Word || list.Last().Value < 100) list.Add(new Token { Kind = '+' });
                return at + 3;
            }
            if (!word.Success) throw new NoSum();
            // "zweimal zwei"
            if (L.German && word.Length > 3 && word.Value.EndsWith("mal"))
            {
                decimal? times = GermanNumber(word.Value.Substring(0, word.Length - 3));
                if (times == null) throw new NoSum();
                AddNumber(list, times.Value, true);
                list.Add(new Token { Kind = '*' });
                return at + word.Length;
            }
            decimal? value = L.German ? GermanNumber(word.Value) : EnglishNumbers.ContainsKey(word.Value) ? EnglishNumbers[word.Value] : (decimal?)null;
            if (value == null) throw new NoSum();
            AddNumber(list, value.Value, true);
            return at + word.Length;
        }

        /// <summary>"fünf hundert zwanzig" are three words for one number. Two numbers side by side are no sum.</summary>
        static void AddNumber(List<Token> list, decimal value, bool word)
        {
            Token before = list.LastOrDefault();
            if (before == null || before.Kind != 'n') { list.Add(new Token { Kind = 'n', Value = value, Word = word }); return; }
            if (!word) throw new NoSum();
            decimal a = before.Value;
            before.Word = true;
            if (value == 100 || value == 1000 || value == 1000000 || value == 1000000000)
            {
                decimal small = value == 100 ? a % 1000 : a % (value * 1000);
                before.Value = small == 0 ? a + value : a - small + small * value;
                return;
            }
            decimal room = value < 10 ? 10 : value < 100 ? 100 : value < 1000 ? 1000 : 1000000;
            if (a == 0 || a % room != 0) throw new NoSum();
            before.Value = a + value;
        }

        static int Decimals(List<Token> list, string t, int at)
        {
            Match m = new Regex(@"\G(?: (?:\d+|\p{L}+))+").Match(t, at);
            string digits = "";
            foreach (Match w in Regex.Matches(m.Value, @" (\d+|\p{L}+)"))
            {
                decimal value;
                string s = w.Groups[1].Value;
                if (char.IsDigit(s[0])) digits += s;
                else if ((L.German ? GermanNumbers : EnglishNumbers).TryGetValue(s, out value) && value < 100 && value == Math.Floor(value)) digits += value.ToString("0");
                else break;
                at += w.Length;
            }
            if (digits.Length == 0 || digits.Length > 12 || list.Count == 0 || list.Last().Kind != 'n') throw new NoSum();
            list.Last().Value += decimal.Parse("0." + digits, CultureInfo.InvariantCulture);
            return at;
        }

        static decimal? GermanNumber(string w)
        {
            decimal value;
            if (GermanNumbers.TryGetValue(w, out value)) return value;
            foreach (var unit in new[] { new { Name = "tausend", Size = 1000m }, new { Name = "hundert", Size = 100m } })
            {
                int i = w.IndexOf(unit.Name);
                if (i < 0) continue;
                string right = w.Substring(i + 7);
                if (right.StartsWith("und")) right = right.Substring(3);
                decimal? a = i == 0 ? 1 : GermanNumber(w.Substring(0, i)), b = right.Length == 0 ? 0 : GermanNumber(right);
                return a == null || b == null || b >= unit.Size ? null : a * unit.Size + b;
            }
            if (w.EndsWith("einhalb")) return GermanNumber(w.Substring(0, w.Length - 7)) + 0.5m;
            int and = w.IndexOf("und");
            if (and <= 0) return null;
            decimal ones, tens;
            return GermanNumbers.TryGetValue(w.Substring(0, and), out ones) && GermanNumbers.TryGetValue(w.Substring(and + 3), out tens) && ones < 10 && tens >= 20 && tens < 100 ? ones + tens : (decimal?)null;
        }

        // ---------- calculating ----------

        class Solver
        {
            readonly List<Token> tokens;
            int at;
            /// <summary>The last part was a bare "10 percent", which means a part of what stands before it.</summary>
            bool percent;

            public Solver(List<Token> tokens) { this.tokens = tokens; }

            char Next { get { return at < tokens.Count ? tokens[at].Kind : '\0'; } }

            public decimal All()
            {
                decimal value = Sum();
                if (at < tokens.Count) throw new NoSum();
                return value;
            }

            decimal Sum()
            {
                decimal value = Product();
                while (Next == '+' || Next == '-')
                {
                    int sign = tokens[at++].Kind == '+' ? 1 : -1;
                    decimal other = Product();
                    value += sign * (percent ? value * other : other);
                }
                percent = false;
                return value;
            }

            decimal Product()
            {
                decimal value = Signed();
                while (Next == '*' || Next == '/')
                {
                    bool times = tokens[at++].Kind == '*';
                    decimal other = Signed();
                    percent = false;
                    value = times ? value * other : value / other;
                }
                return value;
            }

            decimal Signed()
            {
                percent = false;
                if (Next == '-') { at++; return -Signed(); }
                if (Next == 'k') { decimal factor = tokens[at++].Value; return factor * Signed(); }
                if (Next == 'r' || Next == 'R') return Root(tokens[at++].Kind == 'r' ? 2 : 3, Signed());
                return Power();
            }

            decimal Power()
            {
                decimal value = Single();
                while (true)
                {
                    if (Next == '^') { at++; value = Raise(value, Signed()); }
                    else if (Next == 'q') { at++; value *= value; }
                    else if (Next == 'c') { at++; value = value * value * value; }
                    else if (Next == '!') { at++; value = Factorial(value); }
                    else if (Next == '%')
                    {
                        at++;
                        value /= 100;
                        if (Next == 'v') { at++; return value * Signed(); }
                        percent = true;
                        return value;
                    }
                    else return value;
                }
            }

            decimal Single()
            {
                if (Next == 'n') return tokens[at++].Value;
                if (Next != '(') throw new NoSum();
                at++;
                decimal value = Sum();
                if (Next != ')') throw new NoSum();
                at++;
                return value;
            }

            static decimal Root(int which, decimal of)
            {
                if (of < 0 && which == 2) throw new UserError(L.T("There is no real square root of a negative number.", "Aus einer negativen Zahl gibt es keine reelle Wurzel."));
                decimal root = (decimal)(Math.Sign(of) * Math.Pow((double)Math.Abs(of), 1.0 / which));
                decimal whole = Math.Round(root, 6);
                return (which == 2 ? whole * whole : whole * whole * whole) == of ? whole : root;
            }

            static decimal Raise(decimal value, decimal by)
            {
                if (value == 0 && by < 0) throw new DivideByZeroException();
                if (by != Math.Floor(by))
                {
                    if (value < 0) throw new UserError(L.T("That has no real result.", "Dafür gibt es kein reelles Ergebnis."));
                    return (decimal)Math.Pow((double)value, (double)by);
                }
                if (Math.Abs(by) > 1000 && Math.Abs(value) > 1) throw new OverflowException();
                if (Math.Abs(by) > 1000) return (decimal)Math.Pow((double)value, (double)by);
                decimal result = 1;
                for (int i = 0; i < Math.Abs(by); i++) result *= value;
                return by < 0 ? 1 / result : result;
            }

            static decimal Factorial(decimal of)
            {
                if (of < 0 || of != Math.Floor(of)) throw new UserError(L.T("That only works with whole numbers.", "Das geht nur mit ganzen Zahlen."));
                decimal result = 1;
                for (decimal i = 2; i <= of; i++) result *= i;
                return result;
            }
        }

        static Reply Solve(List<Token> tokens)
        {
            var reply = new Reply { Question = Show(tokens) };
            try
            {
                decimal value = new Solver(tokens).All();
                bool about;
                string result = Format(value, true, out about), said = Format(value, false, out about).Replace("−", "minus ");
                reply.Text = (about ? "≈ " : "") + result;
                if (about) said = L.T("about ", "ungefähr ") + said;
                bool simple = tokens.Count <= 9 && tokens.All(t => t.Kind != '(');
                string question = Say(tokens);
                reply.Speech = simple ? char.ToUpper(question[0]) + question.Substring(1) + L.T(" is ", " ist ") + said + "." : L.T("That is ", "Das ergibt ") + said + ".";
            }
            catch (DivideByZeroException) { reply.Text = reply.Speech = L.T("You cannot divide by zero.", "Durch null kann man nicht teilen."); }
            catch (OverflowException) { reply.Text = reply.Speech = L.T("That number is too big for me.", "Diese Zahl ist mir zu groß."); }
            catch (UserError e) { reply.Text = reply.Speech = e.Message; }
            return reply;
        }

        // ---------- tokens to text ----------

        static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(L.T("en-US", "de-DE")); } }

        static string Format(decimal value, bool groups, out bool about)
        {
            value = Math.Round(value, 15);
            decimal size = Math.Abs(value);
            int places = 4;
            while (size > 0 && size < 0.1m && places < 15) { size *= 10; places++; }
            decimal shown = Math.Round(value, places, MidpointRounding.AwayFromZero);
            about = shown != value;
            string s = Math.Abs(shown).ToString((groups ? "#,0" : "0") + ".###############", Culture);
            return (shown < 0 ? "−" : "") + s;
        }

        static string Number(decimal value, bool groups)
        {
            return value.ToString((groups ? "#,0" : "0") + ".############", Culture);
        }

        static string Show(List<Token> tokens)
        {
            var s = new StringBuilder();
            for (int i = 0; i < tokens.Count; i++)
            {
                Token t = tokens[i];
                bool sign = i == 0 || "+-*/^(rRkv".IndexOf(tokens[i - 1].Kind) >= 0;
                switch (t.Kind)
                {
                    case 'n': s.Append(Number(t.Value, true)); break;
                    case '-': s.Append(sign ? "−" : " − "); break;
                    case '+': s.Append(" + "); break;
                    case '*': s.Append(" × "); break;
                    case '/': s.Append(" ÷ "); break;
                    case 'q': s.Append("²"); break;
                    case 'c': s.Append("³"); break;
                    case 'r': s.Append("√"); break;
                    case 'R': s.Append("∛"); break;
                    case 'k': s.Append(t.Shown); break;
                    case '%': s.Append(L.T("%", " %")); break;
                    case 'v': s.Append(L.T(" of ", " von ")); break;
                    case '^':
                        bool small = i + 1 < tokens.Count && tokens[i + 1].Kind == 'n' && tokens[i + 1].Value == Math.Floor(tokens[i + 1].Value);
                        if (!small) { s.Append("^"); break; }
                        foreach (char c in tokens[++i].Value.ToString("0")) s.Append("⁰¹²³⁴⁵⁶⁷⁸⁹"[c - '0']);
                        break;
                    default: s.Append(t.Kind); break;
                }
            }
            return s.ToString();
        }

        static string Say(List<Token> tokens)
        {
            var s = new StringBuilder();
            foreach (Token t in tokens)
                switch (t.Kind)
                {
                    case 'n': s.Append(Number(t.Value, false)); break;
                    case '+': s.Append(" plus "); break;
                    case '-': s.Append(" minus "); break;
                    case '*': s.Append(L.T(" times ", " mal ")); break;
                    case '/': s.Append(L.T(" divided by ", " geteilt durch ")); break;
                    case '^': s.Append(L.T(" to the power of ", " hoch ")); break;
                    case 'q': s.Append(L.T(" squared", " zum Quadrat")); break;
                    case 'c': s.Append(L.T(" cubed", " hoch 3")); break;
                    case 'r': s.Append(L.T("the square root of ", "die Wurzel aus ")); break;
                    case 'R': s.Append(L.T("the cube root of ", "die dritte Wurzel aus ")); break;
                    case 'k': s.Append(t.Said); break;
                    case '%': s.Append(L.T(" percent", " Prozent")); break;
                    case 'v': s.Append(L.T(" of ", " von ")); break;
                    case '!': s.Append(L.T(" factorial", " Fakultät")); break;
                }
            return Regex.Replace(s.ToString(), " +", " ").Trim();
        }
    }
}
