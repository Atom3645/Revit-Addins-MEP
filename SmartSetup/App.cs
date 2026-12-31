using System;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
using Microsoft.Win32;
using SmartSetup.Core;

namespace SmartSetup
{
    /// <summary>
    /// Main application class - creates the ribbon UI on Revit startup
    /// </summary>
    public class App : IExternalApplication
    {
        public static string AssemblyPath => Assembly.GetExecutingAssembly().Location;
        public static string AssemblyDirectory => Path.GetDirectoryName(AssemblyPath);

        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                // Detect Revit's theme at startup
                DetectRevitTheme(application);

                CreateRibbonPanel(application);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("9E SmartSetup Error",
                    $"Failed to initialize SmartSetup:\n{ex.Message}");
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }

        /// <summary>
        /// Detects Revit's current color scheme (light/dark mode).
        /// Checks Revit registry and Windows theme as fallback.
        /// </summary>
        private void DetectRevitTheme(UIControlledApplication app)
        {
            bool isDark = false;
            bool revitThemeFound = false;

            try
            {
                string revitVersion = app.ControlledApplication.VersionNumber;

                // Primary: Check Revit's own color scheme setting
                string revitRegPath = $@"Software\Autodesk\Revit\Autodesk Revit {revitVersion}";
                using (var key = Registry.CurrentUser.OpenSubKey(revitRegPath))
                {
                    if (key != null)
                    {
                        // Try known value names for Revit theme
                        var colorScheme = key.GetValue("ColorScheme");
                        if (colorScheme != null)
                        {
                            revitThemeFound = true;
                            // Revit 2024+: 0=Light, 1=Light (gray), 2=Dark
                            int schemeValue;
                            if (int.TryParse(colorScheme.ToString(), out schemeValue))
                            {
                                isDark = schemeValue >= 2;
                            }
                            else
                            {
                                isDark = colorScheme.ToString().ToLower().Contains("dark");
                            }
                        }
                    }
                }

                // Fallback: Check Windows app theme ONLY if Revit setting not found
                if (!revitThemeFound)
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    {
                        if (key != null)
                        {
                            var appsUseLightTheme = key.GetValue("AppsUseLightTheme");
                            if (appsUseLightTheme != null)
                            {
                                // 0 = Dark, 1 = Light
                                isDark = appsUseLightTheme.ToString() == "0";
                            }
                        }
                    }
                }
            }
            catch
            {
                // Default to light mode if detection fails
                isDark = false;
            }

            Settings.SetRevitTheme(isDark);
        }

        private void CreateRibbonPanel(UIControlledApplication application)
        {
            // Create ribbon tab
            const string tabName = "9E SmartSetup";
            try
            {
                application.CreateRibbonTab(tabName);
            }
            catch
            {
                // Tab may already exist
            }

            // Create Sheet Tools panel
            RibbonPanel sheetPanel = application.CreateRibbonPanel(tabName, "Sheet Tools");

            // Add main sheet creation button
            PushButtonData createSheetsButtonData = new PushButtonData(
                "CreateSheets",
                "Create\nSheets",
                AssemblyPath,
                "SmartSetup.Commands.CreateSheetsCommand")
            {
                ToolTip = "Batch create sheets from Excel with automatic view placement",
                LongDescription = "Read a sheet list from Excel, find matching views by keywords, " +
                                  "create sheets, and place views with alignment based on a reference sheet."
            };

            // Set button images using themed icons
            var sheetsLargeImage = GetThemedIcon("sheets_32");
            var sheetsSmallImage = GetThemedIcon("sheets_32");

            if (sheetsLargeImage != null) createSheetsButtonData.LargeImage = sheetsLargeImage;
            if (sheetsSmallImage != null) createSheetsButtonData.Image = sheetsSmallImage;

            sheetPanel.AddItem(createSheetsButtonData);

            // Create View Maker panel
            RibbonPanel viewPanel = application.CreateRibbonPanel(tabName, "View Maker");

            // Add View Maker button
            PushButtonData viewMakerButtonData = new PushButtonData(
                "ViewMaker",
                "View\nMaker",
                AssemblyPath,
                "SmartSetup.Commands.ViewMakerCommand")
            {
                ToolTip = "Batch create and duplicate views",
                LongDescription = "Create plan views from levels, 3D views from scope boxes, " +
                                  "duplicate views with options, and export/import view lists to Excel."
            };

            // Set button images (try to use themed icon, fallback to sheets icon)
            var viewMakerLargeImage = GetThemedIcon("viewmaker_32") ?? GetThemedIcon("sheets_32");
            var viewMakerSmallImage = GetThemedIcon("viewmaker_32") ?? GetThemedIcon("sheets_32");

            if (viewMakerLargeImage != null) viewMakerButtonData.LargeImage = viewMakerLargeImage;
            if (viewMakerSmallImage != null) viewMakerButtonData.Image = viewMakerSmallImage;

            viewPanel.AddItem(viewMakerButtonData);
        }

        /// <summary>
        /// Gets an icon using the current ribbon theme (light/dark based on Revit or user setting).
        /// </summary>
        /// <param name="baseName">Base name without theme suffix, e.g., "sheets_32"</param>
        private BitmapImage GetThemedIcon(string baseName)
        {
            string themeSuffix = Settings.RibbonIconSuffix;
            return GetIcon(baseName + themeSuffix + ".png");
        }

        /// <summary>
        /// Gets an icon from the embedded resources by exact filename.
        /// </summary>
        private BitmapImage GetIcon(string iconName)
        {
            try
            {
                // Get the executing assembly to find embedded resources
                var assembly = Assembly.GetExecutingAssembly();

                // Resource names in .NET use dots as separators and the namespace prefix
                // Format: {DefaultNamespace}.{Folder}.{Subfolder}.{FileName}
                string resourceName = "SmartSetup.Resources.Icons." + iconName;

                using (var stream = assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream != null)
                    {
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit();
                        bitmap.StreamSource = stream;
                        bitmap.CacheOption = BitmapCacheOption.OnLoad;
                        bitmap.EndInit();
                        bitmap.Freeze(); // Make it cross-thread accessible
                        return bitmap;
                    }
                }

                // Fallback: Try pack URI (works for WPF Resource build action)
                string resourcePath = "pack://application:,,,/SmartSetup;component/Resources/Icons/" + iconName;
                var uri = new Uri(resourcePath, UriKind.Absolute);
                var packBitmap = new BitmapImage();
                packBitmap.BeginInit();
                packBitmap.UriSource = uri;
                packBitmap.CacheOption = BitmapCacheOption.OnLoad;
                packBitmap.EndInit();
                packBitmap.Freeze();
                return packBitmap;
            }
            catch
            {
                // Return null if icon not found - Revit will use default icon
                return null;
            }
        }
    }
}
