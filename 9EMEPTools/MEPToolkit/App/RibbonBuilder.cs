using System;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
using Microsoft.Win32;
using NineE.ModellingToolkit.Core;

namespace NineE.ModellingToolkit.App
{
    /// <summary>
    /// Builds the Revit ribbon UI for the 9E Modelling Toolkit.
    /// Creates the tab, panels, and buttons for all commands.
    /// </summary>
    public static class RibbonBuilder
    {
        private const string TabName = "9E MEP Tools";
        private const string AssemblyPath = "9EModellingToolkit.dll";

        /// <summary>
        /// Gets the icon theme suffix based on current ribbon theme setting.
        /// </summary>
        private static string ThemeSuffix => Settings.RibbonIconSuffix;

        /// <summary>
        /// Builds the complete ribbon UI.
        /// </summary>
        public static void Build(UIControlledApplication app)
        {
            // Detect Revit's theme at startup
            DetectRevitTheme(app);

            // Create the tab
            app.CreateRibbonTab(TabName);

            // Get the path to this assembly for command references
            string assemblyLocation = Assembly.GetExecutingAssembly().Location;
            string assemblyDir = Path.GetDirectoryName(assemblyLocation);

            // Build panels - Dockable Panes panel first for easy access
            BuildDockablePanesPanel(app, assemblyLocation);
            BuildModellingPanel(app, assemblyLocation);
            BuildElbowsPanel(app, assemblyLocation);
            BuildConnectPanel(app, assemblyLocation);
            BuildSystemPanel(app, assemblyLocation);
            BuildCeilingAlignPanel(app, assemblyLocation);
            BuildClashAvoidancePanel(app, assemblyLocation);
            BuildCoordinationPanel(app, assemblyLocation);
            BuildAboutPanel(app, assemblyLocation);
        }

        /// <summary>
        /// Detects Revit's current color scheme (light/dark mode).
        /// Checks Revit registry and Windows theme as fallback.
        /// </summary>
        private static void DetectRevitTheme(UIControlledApplication app)
        {
            bool isDark = false;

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

                // Fallback: Check Windows app theme if Revit setting not found
                if (!isDark)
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

        /// <summary>
        /// Builds the Dockable Panes panel with toggle buttons for the tool panels.
        /// Buttons are stacked side-by-side for easy access.
        /// </summary>
        private static void BuildDockablePanesPanel(UIControlledApplication app, string assemblyPath)
        {
            RibbonPanel panel = app.CreateRibbonPanel(TabName, "Panels");

            // MEP Tools Pane toggle button
            PushButtonData mepToolsPaneBtn = new PushButtonData(
                "ShowMepToolsPane",
                "MEP Tools",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.UI.ShowMepToolsPaneCommand")
            {
                ToolTip = "Show/Hide MEP Tools Panel",
                LongDescription = "Opens a dockable panel with all MEP modelling tools.",
                LargeImage = GetThemedIcon("9eSuite32"),
                Image = GetThemedIcon("9eSuite32")
            };

            // Clash Avoidance Pane toggle button
            PushButtonData clashPaneBtn = new PushButtonData(
                "ShowClashAvoidancePane",
                "Clash Avoid",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.UI.ShowClashAvoidancePaneCommand")
            {
                ToolTip = "Show/Hide Clash Avoidance Panel",
                LongDescription = "Opens a dockable panel for clash detection and avoidance.",
                LargeImage = GetThemedIcon("AvoidClashes32"),
                Image = GetThemedIcon("AvoidClashes32")
            };

            // Stack the two pane buttons side by side
            panel.AddStackedItems(mepToolsPaneBtn, clashPaneBtn);
        }

        /// <summary>
        /// Builds the Modelling panel with Bloom tool.
        /// </summary>
        private static void BuildModellingPanel(UIControlledApplication app, string assemblyPath)
        {
            RibbonPanel panel = app.CreateRibbonPanel(TabName, "Modelling");

            // Bloom command - the flagship feature
            PushButtonData bloomBtn = new PushButtonData(
                "Bloom",
                "Bloom",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.MEP.BloomCommand")
            {
                ToolTip = "Extend duct/pipe from all connectors of the selected element.",
                LongDescription = "Select an MEP element with connectors (VAV, equipment, fitting, etc.) " +
                                  "and this command will automatically extend duct or pipe from every available connector. " +
                                  "Great for starting 3D routing from equipment.",
                LargeImage = GetThemedIcon("Bloom32"),
                Image = GetThemedIcon("Bloom32")
            };
            panel.AddItem(bloomBtn);
        }

        /// <summary>
        /// Builds the Elbows panel for directional elbow insertion.
        /// All buttons displayed as large buttons in a single row.
        /// </summary>
        private static void BuildElbowsPanel(UIControlledApplication app, string assemblyPath)
        {
            RibbonPanel panel = app.CreateRibbonPanel(TabName, "Elbows");

            // All elbow buttons as large buttons (32x32 icons) in single row
            PushButtonData elbowUpBtn = new PushButtonData(
                "ElbowUp",
                "Up",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.MEP.ElbowUpCommand")
            {
                ToolTip = "Insert an elbow turning upward at the selected connector.",
                LargeImage = GetThemedIcon("Up9032"),
                Image = GetThemedIcon("Up9032")
            };
            panel.AddItem(elbowUpBtn);

            PushButtonData elbowDownBtn = new PushButtonData(
                "ElbowDown",
                "Down",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.MEP.ElbowDownCommand")
            {
                ToolTip = "Insert an elbow turning downward at the selected connector.",
                LargeImage = GetThemedIcon("Down9032"),
                Image = GetThemedIcon("Down9032")
            };
            panel.AddItem(elbowDownBtn);

            PushButtonData elbowUp45Btn = new PushButtonData(
                "ElbowUp45",
                "Up 45°",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.MEP.ElbowUp45Command")
            {
                ToolTip = "Insert a 45° elbow turning upward at the selected connector.",
                LargeImage = GetThemedIcon("Up4532"),
                Image = GetThemedIcon("Up4532")
            };
            panel.AddItem(elbowUp45Btn);

            PushButtonData elbowDown45Btn = new PushButtonData(
                "ElbowDown45",
                "Down 45°",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.MEP.ElbowDown45Command")
            {
                ToolTip = "Insert a 45° elbow turning downward at the selected connector.",
                LargeImage = GetThemedIcon("Down4532"),
                Image = GetThemedIcon("Down4532")
            };
            panel.AddItem(elbowDown45Btn);

            PushButtonData elbowLeftBtn = new PushButtonData(
                "ElbowLeft",
                "Left",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.MEP.ElbowLeftCommand")
            {
                ToolTip = "Insert an elbow turning left at the selected connector.",
                LargeImage = GetThemedIcon("Left9032"),
                Image = GetThemedIcon("Left9032")
            };
            panel.AddItem(elbowLeftBtn);

            PushButtonData elbowRightBtn = new PushButtonData(
                "ElbowRight",
                "Right",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.MEP.ElbowRightCommand")
            {
                ToolTip = "Insert an elbow turning right at the selected connector.",
                LargeImage = GetThemedIcon("Right9032"),
                Image = GetThemedIcon("Right9032")
            };
            panel.AddItem(elbowRightBtn);

            PushButtonData rotateBtn = new PushButtonData(
                "RotateFitting",
                "Rotate",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.MEP.RotateFittingCommand")
            {
                ToolTip = "Rotate the selected fitting 90° or 180°.",
                LargeImage = GetThemedIcon("Rotate3D32"),
                Image = GetThemedIcon("Rotate3D32")
            };
            panel.AddItem(rotateBtn);
        }

        /// <summary>
        /// Builds the Align panel with alignment tools.
        /// </summary>
        private static void BuildConnectPanel(UIControlledApplication app, string assemblyPath)
        {
            RibbonPanel panel = app.CreateRibbonPanel(TabName, "Align");

            // Align 3D command
            PushButtonData align3DBtn = new PushButtonData(
                "Align3D",
                "Align\n3D",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.MEP.Align3DCommand")
            {
                ToolTip = "Align second-picked element to first-picked element's slope, elevation, and axis.",
                LongDescription = "Pick SOURCE element first (stays in place), then pick TARGET element " +
                                  "(will align to match source's slope, elevation, and axis).",
                LargeImage = GetThemedIcon("3DAlign32"),
                Image = GetThemedIcon("3DAlign32")
            };
            panel.AddItem(align3DBtn);

            // Branch Align command
            PushButtonData branchAlignBtn = new PushButtonData(
                "BranchAlign",
                "Branch\nAlign",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.MEP.BranchAlignCommand")
            {
                ToolTip = "Align second-picked element to first-picked element's elevation.",
                LongDescription = "Pick SOURCE element first (stays in place), then pick TARGET element " +
                                  "(will move to match source elevation).",
                LargeImage = GetThemedIcon("Rotate3D32"),
                Image = GetThemedIcon("Rotate3D32")
            };
            panel.AddItem(branchAlignBtn);
        }

        /// <summary>
        /// Builds the System panel with disconnect and remove system tools.
        /// </summary>
        private static void BuildSystemPanel(UIControlledApplication app, string assemblyPath)
        {
            RibbonPanel panel = app.CreateRibbonPanel(TabName, "System");

            // Disconnect command
            PushButtonData disconnectBtn = new PushButtonData(
                "Disconnect",
                "Disconnect",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.MEP.DisconnectCommand")
            {
                ToolTip = "Disconnect the selected element from its connected elements.",
                LargeImage = GetThemedIcon("MoveConnect32"),
                Image = GetThemedIcon("MoveConnect32")
            };
            panel.AddItem(disconnectBtn);

            // Remove System command - removes system assignment without deleting elements
            PushButtonData removeSystemBtn = new PushButtonData(
                "RemoveSystem",
                "Remove\nSystem",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.MEP.RemoveSystemCommand")
            {
                ToolTip = "Remove system assignment from selected elements without deleting them.",
                LongDescription = "Select ducts, pipes, or fittings. This command removes their " +
                                  "system assignment (e.g., 'Supply Air', 'Domestic Hot Water') " +
                                  "but keeps the elements in place. The elements remain in the model " +
                                  "but are no longer part of any MEP system.",
                LargeImage = GetThemedIcon("Piping32"),
                Image = GetThemedIcon("Piping32")
            };
            panel.AddItem(removeSystemBtn);
        }

        /// <summary>
        /// Builds the Ceiling Align panel for aligning ceiling-mounted elements.
        /// </summary>
        private static void BuildCeilingAlignPanel(UIControlledApplication app, string assemblyPath)
        {
            RibbonPanel panel = app.CreateRibbonPanel(TabName, "Ceiling");

            // Ceiling Align command
            PushButtonData ceilingAlignBtn = new PushButtonData(
                "CeilingAlign",
                "Ceiling\nAlign",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.MEP.CeilingAlignCommand")
            {
                ToolTip = "Align ceiling-mounted elements to ceiling height.",
                LongDescription = "Select sprinklers, air terminals, lights, smoke detectors, or other " +
                                  "ceiling-mounted elements. Choose to auto-align to the nearest ceiling " +
                                  "(from host or linked models) or manually specify an elevation.\n\n" +
                                  "Great for fixing elements that are floating or clashing after ceiling height changes.",
                LargeImage = GetThemedIcon("ElbowUp32"),
                Image = GetThemedIcon("Up9032")
            };
            panel.AddItem(ceilingAlignBtn);
        }

        /// <summary>
        /// Builds the Clash Avoidance panel for MEP clash resolution.
        /// </summary>
        private static void BuildClashAvoidancePanel(UIControlledApplication app, string assemblyPath)
        {
            RibbonPanel panel = app.CreateRibbonPanel(TabName, "Clashes");

            // Avoid Clashes command
            PushButtonData avoidClashesBtn = new PushButtonData(
                "AvoidClashes",
                "Avoid\nClashes",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.Clashes.AvoidClashesCommand")
            {
                ToolTip = "Reroute MEP elements to avoid clashes with structural or other elements.",
                LongDescription = "Step 1: Select the main elements (obstacles) - beams, columns, ducts from other disciplines.\n" +
                                  "Step 2: Select the MEP elements that need to be rerouted.\n" +
                                  "Step 3: Configure rerouting direction and offset.\n\n" +
                                  "The tool will reroute the MEP elements to pass around the obstacles.",
                LargeImage = GetThemedIcon("AvoidClashes32"),
                Image = GetThemedIcon("AvoidClashes32")
            };
            panel.AddItem(avoidClashesBtn);

            // Clash Check command
            PushButtonData clashCheckBtn = new PushButtonData(
                "ClashCheck",
                "Clash\nCheck",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.Clashes.ClashCheckCommand")
            {
                ToolTip = "Find MEP elements that clash with selected obstacles.",
                LongDescription = "Select one or more structural or architectural elements, then run this command " +
                                  "to find all MEP elements that clash with them. The clashing elements will be selected.",
                LargeImage = GetThemedIcon("3DAlign32"),
                Image = GetThemedIcon("3DAlign32")
            };
            panel.AddItem(clashCheckBtn);

            // Clash Report command
            PushButtonData clashReportBtn = new PushButtonData(
                "ClashReport",
                "Clash\nReport",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.Clashes.ClashReportCommand")
            {
                ToolTip = "Generate a report of MEP clashes with structural elements.",
                LongDescription = "Scans the model for MEP elements that clash with structural framing and columns. " +
                                  "Displays a summary report of clashes by MEP category.",
                LargeImage = GetThemedIcon("9eSuite32"),
                Image = GetThemedIcon("9eSuite32")
            };
            panel.AddItem(clashReportBtn);
        }

        /// <summary>
        /// Builds the Coordination panel for linked model change tracking.
        /// </summary>
        private static void BuildCoordinationPanel(UIControlledApplication app, string assemblyPath)
        {
            RibbonPanel panel = app.CreateRibbonPanel(TabName, "Coordination");

            // Change Tracker command
            PushButtonData changeTrackerBtn = new PushButtonData(
                "ChangeTracker",
                "Change\nTracker",
                assemblyPath,
                "_9EModellingToolkit.Commands.MEP.ChangeTrackerCommand")
            {
                ToolTip = "Track changes in linked models between reloads.",
                LongDescription = "First run: Creates a baseline snapshot of all elements in linked models.\n\n" +
                                  "Subsequent runs: Compares current state with baseline and highlights changes:\n" +
                                  "- GREEN: New elements added\n" +
                                  "- ORANGE: Modified elements (moved, resized, type changed)\n" +
                                  "- RED: Deleted elements\n\n" +
                                  "Opens a dedicated 'Change Tracker' 3D view with color-coded highlights.",
                LargeImage = GetThemedIcon("ChangeTracker32"),
                Image = GetThemedIcon("ChangeTracker32")
            };
            panel.AddItem(changeTrackerBtn);
        }

        /// <summary>
        /// Builds the About panel with help, settings, and dark mode toggle.
        /// </summary>
        private static void BuildAboutPanel(UIControlledApplication app, string assemblyPath)
        {
            RibbonPanel panel = app.CreateRibbonPanel(TabName, "Settings");

            // Dark Mode Toggle
            PushButtonData darkModeBtn = new PushButtonData(
                "ToggleDarkMode",
                "Dark\nMode",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.General.ToggleDarkModeCommand")
            {
                ToolTip = "Toggle Dark/Light Mode",
                LongDescription = "Switch between dark and light theme for the add-in panels.\n\n" +
                                  "The panel colors will update to match your preference.",
                LargeImage = GetThemedIcon("9eSuite32"),
                Image = GetThemedIcon("9eSuite32")
            };
            panel.AddItem(darkModeBtn);

            // Settings command (includes shortcuts export)
            PushButtonData settingsBtn = new PushButtonData(
                "Settings",
                "Settings",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.General.SettingsCommand")
            {
                ToolTip = "Settings & Keyboard Shortcuts",
                LongDescription = "View and configure add-in settings:\n\n" +
                                  "• Toggle dark/light mode\n" +
                                  "• Export keyboard shortcuts\n" +
                                  "• View all available shortcuts\n" +
                                  "• Auto-load configuration help",
                LargeImage = GetThemedIcon("3DAlign32"),
                Image = GetThemedIcon("3DAlign32")
            };
            panel.AddItem(settingsBtn);

            // About command
            PushButtonData aboutBtn = new PushButtonData(
                "About",
                "About",
                assemblyPath,
                "NineE.ModellingToolkit.Commands.General.AboutCommand")
            {
                ToolTip = "About 9E MEP Modelling Suite",
                LargeImage = GetThemedIcon("9eglobalMEP32"),
                Image = GetThemedIcon("9eglobalMEP32")
            };
            panel.AddItem(aboutBtn);
        }

        /// <summary>
        /// Gets an icon from the embedded resources by exact filename.
        /// </summary>
        private static BitmapImage GetIcon(string iconName)
        {
            try
            {
                // Get the executing assembly to find embedded resources
                var assembly = Assembly.GetExecutingAssembly();

                // Resource names in .NET use dots as separators and the namespace prefix
                // Format: {DefaultNamespace}.{Folder}.{Subfolder}.{FileName}
                string resourceName = "NineE.ModellingToolkit.Resources.Icons." + iconName;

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
                string resourcePath = "pack://application:,,,/9EModellingToolkit;component/Resources/Icons/" + iconName;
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

        /// <summary>
        /// Gets an icon using the current ribbon theme (light/dark based on Revit or user setting).
        /// </summary>
        /// <param name="baseName">Base name without theme suffix, e.g., "Bloom32"</param>
        private static BitmapImage GetThemedIcon(string baseName)
        {
            string themeSuffix = Settings.RibbonIconSuffix;
            return GetIcon(baseName + themeSuffix + ".png");
        }

        /// <summary>
        /// Gets both large and small themed icons for a button.
        /// </summary>
        private static void SetThemedButtonIcons(PushButtonData button, string baseName)
        {
            string themeSuffix = Settings.RibbonIconSuffix;
            button.LargeImage = GetIcon(baseName + "32" + themeSuffix + ".png");
            button.Image = GetIcon(baseName + "32" + themeSuffix + ".png");
        }
    }
}
