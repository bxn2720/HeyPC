namespace HeyPC
{
    /// <summary>The two languages of the app. It follows the language you speak to it.</summary>
    public static class L
    {
        public static bool German;

        public static string T(string english, string german)
        {
            return German ? german : english;
        }
    }
}
