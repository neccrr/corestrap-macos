namespace Bloxstrap
{
    /// <summary>
    /// macOS version of upstream Locale.cs without the WPF window styling.
    /// The language list itself lives in the localized Strings resources, which are linked from upstream.
    /// </summary>
    internal static class Locale
    {
        public static CultureInfo CurrentCulture { get; private set; } = CultureInfo.InvariantCulture;

        public static bool RightToLeft { get; private set; } = false;

        private static readonly List<string> _rtlLocales = new() { "ar", "he", "fa" };

        public static void Set(string identifier)
        {
            if (identifier == "nil" || String.IsNullOrEmpty(identifier))
            {
                CurrentCulture = CultureInfo.InstalledUICulture;
            }
            else
            {
                try { CurrentCulture = new CultureInfo(identifier); }
                catch (CultureNotFoundException) { CurrentCulture = CultureInfo.InstalledUICulture; }
            }

            CultureInfo.DefaultThreadCurrentUICulture = CurrentCulture;
            Thread.CurrentThread.CurrentUICulture = CurrentCulture;

            RightToLeft = _rtlLocales.Any(CurrentCulture.Name.StartsWith);
        }
    }
}
