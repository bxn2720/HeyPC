using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace HeyPC
{
    /// <summary>Settings, stored as config.json next to the exe (never committed, see .gitignore).</summary>
    public class Config
    {
        public string WakeWord { get; set; }
        /// <summary>Extra spellings that sound like the wake word, comma separated.</summary>
        public string WakeVariants { get; set; }
        /// <summary>Language you speak and language of the app: de-DE or en-US.</summary>
        public string Culture { get; set; }
        public string Model { get; set; }
        /// <summary>false: free-form commands go to the Claude app. true: to the Claude API with a key.</summary>
        public bool UseApi { get; set; }
        public bool SpeakReplies { get; set; }
        /// <summary>Name of the voice, or "" for the one that fits the language.</summary>
        public string Voice { get; set; }
        /// <summary>How fast it speaks: 1 is normal.</summary>
        public double VoiceSpeed { get; set; }
        /// <summary>Who translates: Translator.MyMemory, DeepL or Google.</summary>
        public string TranslateWith { get; set; }
        /// <summary>The user's own keys for these two, encrypted like the one for Claude.</summary>
        public string DeepLKeyProtected { get; set; }
        public string GoogleKeyProtected { get; set; }
        /// <summary>0..1 - higher means fewer false activations, but you have to speak more clearly.</summary>
        public double MinConfidence { get; set; }
        /// <summary>Claude API key, encrypted for the current Windows user (DPAPI).</summary>
        public string ApiKeyProtected { get; set; }

        /// <summary>Where the weather is meant when no place was named. The first place asked for is remembered.</summary>
        public string Place { get; set; }
        /// <summary>Send requests in the Claude app without a further word.</summary>
        public bool AutoSend { get; set; }
        /// <summary>When a script from Claude needs a click: Changes, Always or Never.</summary>
        public string AskBefore { get; set; }

        public const string Changes = "changes", Always = "always", Never = "never";

        public Config()
        {
            Place = "";
            AutoSend = true;
            AskBefore = Changes;
            WakeWord = "Claude";
            Culture = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? "de-DE" : "en-US";
            WakeVariants = SuggestVariants(WakeWord, Culture);
            Model = "claude-opus-5-6";
            SpeakReplies = true;
            Voice = "";
            VoiceSpeed = 1;
            TranslateWith = Translator.MyMemory;
            DeepLKeyProtected = GoogleKeyProtected = "";
            MinConfidence = 0.55;
            ApiKeyProtected = "";
        }

        /// <summary>Spellings by ear, because the recognizer reads foreign names literally.</summary>
        public static string SuggestVariants(string wakeWord, string culture)
        {
            if (!culture.StartsWith("de")) return (wakeWord ?? "").Trim().ToLowerInvariant() == "claude" ? "Clod, Clawed" : "";
            switch ((wakeWord ?? "").Trim().ToLowerInvariant())
            {
                case "claude": return "Klod, Klohd";
                case "jarvis": return "Dscharwis, Tscharwis, Jarwis";
                case "hey claude": return "Hey Klod, Hey Klohd";
                case "hey jarvis": return "Hey Dscharwis, Hey Tscharwis";
                case "friday": return "Freidey, Fraidäi";
                default: return "";
            }
        }

        static string FilePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json"); }
        }

        public static Config Load()
        {
            Config c = Read();
            L.German = c.Culture.StartsWith("de");
            return c;
        }

        static Config Read()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var c = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(FilePath, Encoding.UTF8));
                    if (c != null)
                    {
                        if (string.IsNullOrWhiteSpace(c.WakeWord)) c.WakeWord = "Claude";
                        return c;
                    }
                }
            }
            catch (Exception) { /* broken file: start with defaults */ }
            return new Config();
        }

        public void Save()
        {
            File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this), Encoding.UTF8);
        }

        /// <summary>The wake word plus all variants, longest first.</summary>
        public List<string> AllWakeWords()
        {
            return new[] { WakeWord }
                .Concat((WakeVariants ?? "").Split(','))
                .Select(w => w.Trim())
                .Where(w => w.Length > 0)
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderByDescending(w => w.Length)
                .ToList();
        }

        public void SetApiKey(string key)
        {
            ApiKeyProtected = Protect(key);
        }

        static string Protect(string key)
        {
            return string.IsNullOrWhiteSpace(key) ? "" : Convert.ToBase64String(
                ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Trim()), null, DataProtectionScope.CurrentUser));
        }

        static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored), null, DataProtectionScope.CurrentUser)); }
            catch (Exception) { return ""; /* copied from another user or PC */ }
        }

        /// <param name="service">Translator.DeepL or Translator.Google.</param>
        public string GetKey(string service)
        {
            return Unprotect(service == Translator.DeepL ? DeepLKeyProtected : service == Translator.Google ? GoogleKeyProtected : "");
        }

        public void SetKey(string service, string key)
        {
            if (service == Translator.DeepL) DeepLKeyProtected = Protect(key);
            if (service == Translator.Google) GoogleKeyProtected = Protect(key);
        }

        public string GetApiKey()
        {
            string key = Unprotect(ApiKeyProtected);
            return key.Length > 0 ? key : Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY") ?? "";
        }
    }
}
