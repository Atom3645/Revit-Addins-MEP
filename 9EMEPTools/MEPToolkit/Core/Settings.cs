using System;
using System.IO;
using System.Xml.Linq;

namespace NineE.ModellingToolkit.Core
{
    /// <summary>
    /// Manages persistent user settings for the 9E MEP Modelling Suite.
    /// Settings are stored in the user's AppData folder.
    /// </summary>
    public static class Settings
    {
        private static readonly string SettingsFolder;
        private static readonly string SettingsFile;

        // Current settings values
        private static bool _isDarkMode = false;  // For dockable pane theme
        private static bool _ribbonFollowsRevit = true;  // Ribbon icons follow Revit theme
        private static bool _ribbonDarkMode = false;  // Manual override for ribbon theme
        private static bool _revitIsDark = false;  // Detected Revit theme
        private static bool _settingsLoaded = false;

        /// <summary>
        /// Event raised when dark mode is toggled (for dockable pane).
        /// </summary>
        public static event EventHandler DarkModeChanged;

        /// <summary>
        /// Event raised when ribbon theme changes.
        /// </summary>
        public static event EventHandler RibbonThemeChanged;

        static Settings()
        {
            // Store settings in AppData\Roaming\9E Global\MEP Modelling Suite
            SettingsFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "9E Global",
                "MEP Modelling Suite"
            );
            SettingsFile = Path.Combine(SettingsFolder, "settings.xml");
        }

        /// <summary>
        /// Gets or sets whether dark mode is enabled.
        /// </summary>
        public static bool IsDarkMode
        {
            get
            {
                EnsureLoaded();
                return _isDarkMode;
            }
            set
            {
                if (_isDarkMode != value)
                {
                    _isDarkMode = value;
                    Save();
                    DarkModeChanged?.Invoke(null, EventArgs.Empty);
                }
            }
        }

        /// <summary>
        /// Toggles dark mode on/off.
        /// </summary>
        public static void ToggleDarkMode()
        {
            IsDarkMode = !IsDarkMode;
        }

        /// <summary>
        /// Gets the icon suffix for dockable pane based on its theme.
        /// </summary>
        public static string IconSuffix
        {
            get { return IsDarkMode ? "_dark" : "_light"; }
        }

        /// <summary>
        /// Gets or sets whether ribbon icons follow Revit's theme.
        /// </summary>
        public static bool RibbonFollowsRevit
        {
            get
            {
                EnsureLoaded();
                return _ribbonFollowsRevit;
            }
            set
            {
                if (_ribbonFollowsRevit != value)
                {
                    _ribbonFollowsRevit = value;
                    Save();
                    RibbonThemeChanged?.Invoke(null, EventArgs.Empty);
                }
            }
        }

        /// <summary>
        /// Gets or sets the manual ribbon theme (when not following Revit).
        /// </summary>
        public static bool RibbonDarkMode
        {
            get
            {
                EnsureLoaded();
                return _ribbonDarkMode;
            }
            set
            {
                if (_ribbonDarkMode != value)
                {
                    _ribbonDarkMode = value;
                    Save();
                    RibbonThemeChanged?.Invoke(null, EventArgs.Empty);
                }
            }
        }

        /// <summary>
        /// Sets the detected Revit theme (called at startup).
        /// </summary>
        public static void SetRevitTheme(bool isDark)
        {
            _revitIsDark = isDark;
        }

        /// <summary>
        /// Gets the icon suffix for ribbon icons.
        /// Follows Revit's UI theme (detected at startup) for proper visibility.
        /// </summary>
        public static string RibbonIconSuffix
        {
            get
            {
                EnsureLoaded();
                // Ribbon icons follow Revit's detected theme for proper contrast
                return _revitIsDark ? "_dark" : "_light";
            }
        }

        /// <summary>
        /// Gets whether the ribbon is currently in dark mode (based on Revit UI).
        /// </summary>
        public static bool IsRibbonDark
        {
            get
            {
                EnsureLoaded();
                return _revitIsDark;
            }
        }

        /// <summary>
        /// Ensures settings are loaded from disk.
        /// </summary>
        private static void EnsureLoaded()
        {
            if (!_settingsLoaded)
            {
                Load();
                _settingsLoaded = true;
            }
        }

        /// <summary>
        /// Loads settings from the settings file.
        /// </summary>
        public static void Load()
        {
            try
            {
                if (File.Exists(SettingsFile))
                {
                    var doc = XDocument.Load(SettingsFile);
                    var root = doc.Root;

                    if (root != null)
                    {
                        var darkModeAttr = root.Attribute("DarkMode");
                        if (darkModeAttr != null)
                        {
                            bool.TryParse(darkModeAttr.Value, out _isDarkMode);
                        }

                        var ribbonFollowsAttr = root.Attribute("RibbonFollowsRevit");
                        if (ribbonFollowsAttr != null)
                        {
                            bool.TryParse(ribbonFollowsAttr.Value, out _ribbonFollowsRevit);
                        }

                        var ribbonDarkAttr = root.Attribute("RibbonDarkMode");
                        if (ribbonDarkAttr != null)
                        {
                            bool.TryParse(ribbonDarkAttr.Value, out _ribbonDarkMode);
                        }
                    }
                }
            }
            catch
            {
                // Use defaults if settings can't be loaded
                _isDarkMode = false;
            }
        }

        /// <summary>
        /// Saves settings to the settings file.
        /// </summary>
        public static void Save()
        {
            try
            {
                // Ensure directory exists
                if (!Directory.Exists(SettingsFolder))
                {
                    Directory.CreateDirectory(SettingsFolder);
                }

                var doc = new XDocument(
                    new XDeclaration("1.0", "utf-8", null),
                    new XElement("Settings",
                        new XAttribute("DarkMode", _isDarkMode.ToString()),
                        new XAttribute("RibbonFollowsRevit", _ribbonFollowsRevit.ToString()),
                        new XAttribute("RibbonDarkMode", _ribbonDarkMode.ToString()),
                        new XAttribute("Version", "1.0")
                    )
                );

                doc.Save(SettingsFile);
            }
            catch
            {
                // Silently fail if settings can't be saved
            }
        }

        /// <summary>
        /// Resets all settings to defaults.
        /// </summary>
        public static void ResetToDefaults()
        {
            _isDarkMode = false;
            Save();
            DarkModeChanged?.Invoke(null, EventArgs.Empty);
        }

        /// <summary>
        /// Exports keyboard shortcuts to a file.
        /// </summary>
        public static void ExportKeyboardShortcuts(string filePath)
        {
            KeyboardShortcuts.ExportDefaultShortcuts(filePath);
        }
    }
}
