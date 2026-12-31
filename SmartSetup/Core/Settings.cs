using System;

namespace SmartSetup.Core
{
    /// <summary>
    /// Manages persistent user settings and theme detection for SmartSetup.
    /// </summary>
    public static class Settings
    {
        private static bool _revitIsDark = false;

        /// <summary>
        /// Sets the detected Revit theme (called at startup).
        /// </summary>
        public static void SetRevitTheme(bool isDark)
        {
            _revitIsDark = isDark;
        }

        /// <summary>
        /// Gets whether Revit is currently in dark mode.
        /// </summary>
        public static bool IsRevitDark => _revitIsDark;

        /// <summary>
        /// Gets the icon suffix for ribbon icons based on Revit's theme.
        /// Returns "_dark" for dark mode, "_light" for light mode.
        /// </summary>
        public static string RibbonIconSuffix => _revitIsDark ? "_dark" : "_light";
    }
}
