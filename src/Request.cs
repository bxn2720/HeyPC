using System.Text.RegularExpressions;

namespace HeyPC
{
    /// <summary>
    /// Is a free sentence something to do or to answer? Only those go to Claude. Scraps of other talk, such as
    /// "I only have four" or "who has ...", do not, although the wake word seemed to be there.
    /// </summary>
    public static class Request
    {
        const string GermanPolite = @"^(?:(?:bitte|also|und|okay|ok|hey|ja|dann|jetzt|so|mal|äh|ähm)[, ]+)*";
        const string GermanQuestion = @"(?:(?:in|auf|an|mit|von|für|seit|bis|ab|zu|um|aus|bei|über|nach|vor) )?(?:was|wer|wen|wem|wessen|wie|wieviele?|wo|wohin|woher|wann|warum|wieso|weshalb|womit|wofür|wozu|woran|worauf|worüber|wovon|welche[rsnm]?)\b";
        // Also statements, so they need the question mark that Whisper hears in the voice.
        const string GermanMaybe = @"(?:kann|kannst|könntest|könnte|können|darf|dürfen|soll|sollte|sollten|muss|müssen|ist|sind|war|waren|hat|haben|habe|hab|gibt|weißt|kennst|wird|wurde|würdest|hast|bist|lohnt|stimmt|braucht|brauche|geht|gilt|macht|passt)\b";
        const string GermanDo = @"(?:erstell|mach|schreib|such|find|zeig|erzähl|erklär|sag|gib|öffne|schließ|starte|start|beend|stopp|lösch|entfern|verschieb|kopier|benenn|umbenenn|sortier|ordne|räum|änder|stell|setz|leg|füg|speicher|lad|installier|deinstallier|aktualisier|update|prüf|überprüf|check|teste|test|vergleich|berechne|rechne|übersetz|fass|liste|list|nenn|les|lies|schau|guck|sieh|plan|bau|programmier|entwirf|entwickel|generier|zeichne|mal|schick|send|antwort|erinner|merk|notier|trag|empfiehl|empfehl|schlag|hilf|korrigier|verbesser|formulier|kürz|analysier|recherchier|spiel|dreh|schalt|bring|hol|nimm|verbind|trenn|druck|scann|konvertier|wandel|pack|entpack|zähl|buchstabier|definier|beschreib|ruf|geh|frag|bestell|buch|reservier|wähl|pausier|sperr|dimm|minimier|maximier|wechsel|bearbeite|ersetz|ergänz|teil|unterstütz|überleg|denk|gestalte)(?:e|t|st|en|ere|ern|le|ne|re)?\b";
        const string GermanWish = @"(?:ich (?:möchte|will|brauche|brauch|hätte gerne?|würde gerne?|suche) .+|(?:kannst|könntest|würdest) du .+)";
        const string EnglishPolite = @"^(?:(?:please|so|and|okay|ok|hey|yes|well|now|then|um|uh)[, ]+)*";
        const string EnglishQuestion = @"(?:(?:in|on|at|with|from|for|to|since|by) )?(?:what|who|whom|whose|how|where|when|why|which|what's|who's|how's|where's)\b";
        const string EnglishMaybe = @"(?:can|could|may|should|must|is|are|was|were|has|have|do|does|did|will|would|am)\b";
        const string EnglishDo = @"(?:create|make|write|search|find|show|tell|explain|say|give|open|close|start|stop|end|delete|remove|move|copy|rename|sort|clean|change|set|put|add|save|download|install|uninstall|update|check|test|compare|calculate|translate|summarize|list|name|read|look|plan|build|code|design|generate|draw|send|answer|reply|remind|remember|note|recommend|suggest|help|correct|fix|improve|shorten|analyze|research|play|turn|switch|bring|get|take|connect|disconnect|print|scan|convert|pack|unpack|count|spell|define|describe|go|ask|order|book|choose|pause|lock|dim|minimize|maximize|edit|replace|think)\b";
        const string EnglishWish = @"(?:i (?:want|need|would like|am looking for) .+|i'd like .+|(?:can|could|would) you .+)";

        /// <summary>"frag Claude, ...": then it goes there in any case. Returns the rest, or null.</summary>
        public static string ForClaude(string text)
        {
            Match m = Regex.Match(text, L.T(@"^(?:please )?(?:ask|tell) (?:claude|the chat)[,:]?(?: to| if| whether)? (.{3,})$", @"^(?:bitte )?(?:frage?|sage?|schreibe?)(?: mal)? (?:claude|(?:in |im )?(?:den |dem )?chat)[,:]? (.{3,})$"), RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }

        // "öffne die", "erzähl mir was über": the most important word is missing.
        const string GermanOpenEnd = @"\b(?:der|die|den|dem|des|eine?|einen|einem|einer|eines|mein|meine[mnrs]?|dein|deine[mnrs]?|und|von|vom|für|über|zum|zur|im|ins|am|beim|bei|in|dass|weil|wenn|ob|als)$";
        const string EnglishOpenEnd = @"\b(?:the|an?|my|your|and|because|if|than)$";
        // Complete as a question: "where are you from?"
        const string EnglishMaybeOpenEnd = @"\b(?:of|for|from|with|at|about|into)$";
        // "wer hat", "wie hoch ist"
        const string GermanOpenVerb = @"\b(?:ist|sind|war|waren|hat|haben|hatte|wird|werden|wurde|wurden|kann|kannst|muss|soll|gibt)$";
        const string EnglishOpenVerb = @"\b(?:is|are|was|were|has|have|had|does|do|did|will|can|could|should|would)$";

        /// <summary>Does it stop before the important word? That is certain enough not to carry it out as a command either.</summary>
        public static bool StopsShort(string text)
        {
            text = (text ?? "").Trim();
            string bare = text.TrimEnd('.', '…', '?', '!', ',', '-', ' ');
            return Regex.IsMatch(bare, L.T(EnglishOpenEnd, GermanOpenEnd), RegexOptions.IgnoreCase)
                || !L.German && !text.EndsWith("?") && Regex.IsMatch(bare, EnglishMaybeOpenEnd, RegexOptions.IgnoreCase);
        }

        /// <summary>Starts like a question, however short.</summary>
        public static bool Asks(string text)
        {
            return Starts(text, L.T(EnglishQuestion, GermanQuestion));
        }

        /// <summary>Starts like a question or request, however short.</summary>
        public static bool Begins(string text)
        {
            return Asks(text) || Starts(text, L.T(EnglishDo, GermanDo));
        }

        static int Words(string text)
        {
            return Regex.Matches(text, @"[\p{L}\p{N}]+").Count;
        }

        /// <summary>The wake word was certain, but the few words around it make no sense, such as "Cloudware hat" for "Claude, wer hat".</summary>
        public static bool Garbled(string sentence)
        {
            return Words(sentence) > 0 && Words(sentence) <= 4 && !Whisper.AboutOthers("", sentence);
        }

        /// <summary>The beginning of a question that is so short that nobody else can be meant.</summary>
        public static bool OnlyBegun(string text)
        {
            return Words(text) <= 3 && Incomplete(text);
        }

        /// <summary>The beginning of a question or request, such as "wer hat ...". HeyPC then asks what was said.</summary>
        public static bool Incomplete(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return false;
            if (Regex.IsMatch(text, @"(?:\.\.\.?|…|-|,)$") || StopsShort(text)) return true;
            string rest = Regex.Replace(text, L.T(EnglishPolite, GermanPolite), "", RegexOptions.IgnoreCase);
            int words = Words(rest);
            bool question = Starts(rest, L.T(EnglishQuestion, GermanQuestion));
            if (words < 3) return question || Starts(rest, L.T(EnglishDo, GermanDo));
            return question && words == 3 && Regex.IsMatch(rest.TrimEnd('.', '?', '!'), L.T(EnglishOpenVerb, GermanOpenVerb), RegexOptions.IgnoreCase);
        }

        public static bool Is(string text)
        {
            text = (text ?? "").Trim();
            if (Incomplete(text)) return false;
            string rest = Regex.Replace(text, L.T(EnglishPolite, GermanPolite), "", RegexOptions.IgnoreCase);
            int words = Words(rest);
            if (words < 3) return false;
            if (Starts(rest, L.T(EnglishWish, GermanWish)) || Starts(rest, L.T(EnglishDo, GermanDo))) return true;
            bool asks = text.EndsWith("?");
            if (Starts(rest, L.T(EnglishQuestion, GermanQuestion))) return asks || words > 3;
            return asks && words > 3 && Starts(rest, L.T(EnglishMaybe, GermanMaybe));
        }

        static bool Starts(string text, string pattern)
        {
            return Regex.IsMatch(text, "^" + pattern, RegexOptions.IgnoreCase);
        }
    }
}
