using System;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;

namespace BatchExporter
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
                CreateRibbonPanel(application);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("BatchExporter Error",
                    $"Failed to initialize BatchExporter:\n{ex.Message}");
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }

        private void CreateRibbonPanel(UIControlledApplication application)
        {
            // Create ribbon tab
            const string tabName = "Batch Exporter";
            try
            {
                application.CreateRibbonTab(tabName);
            }
            catch
            {
                // Tab may already exist
            }

            // Create ribbon panel
            RibbonPanel panel = application.CreateRibbonPanel(tabName, "Export Tools");

            // Add main export button
            PushButtonData exportButtonData = new PushButtonData(
                "BatchExport",
                "Batch\nExport",
                AssemblyPath,
                "BatchExporter.Commands.ExportCommand")
            {
                ToolTip = "Export multiple views and sheets to PDF, DWG, DGN, DWF, NWC, IFC, or Images",
                LongDescription = "Opens the Batch Export dialog where you can select views and sheets, " +
                                  "configure export settings, and export to multiple formats simultaneously."
            };

            // Set button images from files
            var iconsFolder = Path.Combine(Path.GetDirectoryName(AssemblyPath), "Resources", "Icons");

            var largeImage = LoadImageFromFile(Path.Combine(iconsFolder, "export_32.png"));
            var smallImage = LoadImageFromFile(Path.Combine(iconsFolder, "export_16.png"));
            var tooltipImage = LoadImageFromFile(Path.Combine(iconsFolder, "export_tooltip.png"));

            if (largeImage != null) exportButtonData.LargeImage = largeImage;
            if (smallImage != null) exportButtonData.Image = smallImage;
            if (tooltipImage != null) exportButtonData.ToolTipImage = tooltipImage;

            panel.AddItem(exportButtonData);

            // Add settings button
            PushButtonData settingsButtonData = new PushButtonData(
                "ExportSettings",
                "Settings",
                AssemblyPath,
                "BatchExporter.Commands.SettingsCommand")
            {
                ToolTip = "Configure default export settings and naming rules"
            };

            var settingsSmallImage = LoadImageFromFile(Path.Combine(iconsFolder, "settings_16.png"));
            var settingsLargeImage = LoadImageFromFile(Path.Combine(iconsFolder, "settings_32.png"));
            if (settingsSmallImage != null) settingsButtonData.Image = settingsSmallImage;
            if (settingsLargeImage != null) settingsButtonData.LargeImage = settingsLargeImage;

            panel.AddItem(settingsButtonData);

            // Create ACC Tracker panel
            RibbonPanel trackerPanel = application.CreateRibbonPanel(tabName, "ACC Tracker");

            // Add tracker button
            PushButtonData trackerButtonData = new PushButtonData(
                "AccTracker",
                "ACC-Excel\nTracker",
                AssemblyPath,
                "BatchExporter.AccTracker.Commands.TrackerCommand")
            {
                ToolTip = "Bidirectional sync between Revit, Excel, and ACC",
                LongDescription = "Export Revit element data to Excel for tracking, " +
                                  "import changes back to Revit, and sync issues to Autodesk Construction Cloud."
            };

            var trackerLargeImage = LoadImageFromFile(Path.Combine(iconsFolder, "tracker_32.png"));
            var trackerSmallImage = LoadImageFromFile(Path.Combine(iconsFolder, "tracker_16.png"));
            if (trackerLargeImage != null) trackerButtonData.LargeImage = trackerLargeImage;
            if (trackerSmallImage != null) trackerButtonData.Image = trackerSmallImage;

            trackerPanel.AddItem(trackerButtonData);
        }

        private BitmapImage LoadImageFromFile(string filePath)
        {
            try
            {
                if (!File.Exists(filePath)) return null;

                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(filePath, UriKind.Absolute);
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch
            {
                return null;
            }
        }
    }
}
