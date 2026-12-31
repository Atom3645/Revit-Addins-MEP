using System;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;

namespace PipeAnnotator
{
    /// <summary>
    /// Main application class - creates ribbon UI for pipe annotation tools
    /// </summary>
    public class App : IExternalApplication
    {
        public static string AssemblyPath => Assembly.GetExecutingAssembly().Location;
        public static string AssemblyDirectory => Path.GetDirectoryName(AssemblyPath) ?? "";

        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                CreateRibbonPanel(application);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("PipeAnnotator Error",
                    $"Failed to initialize PipeAnnotator:\n{ex.Message}");
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }

        private void CreateRibbonPanel(UIControlledApplication application)
        {
            const string tabName = "MEP Tools";
            try
            {
                application.CreateRibbonTab(tabName);
            }
            catch
            {
                // Tab may already exist
            }

            RibbonPanel panel = application.CreateRibbonPanel(tabName, "Pipe Annotation");

            // Fire Protection tagging button
            var fireProtectionButton = new PushButtonData(
                "TagFireProtection",
                "Fire\nProtection",
                AssemblyPath,
                "PipeAnnotator.Commands.TagFireProtectionCommand")
            {
                ToolTip = "Auto-tag fire protection and sprinkler pipes",
                LongDescription = "Automatically places pipe tags on fire protection, sprinkler, " +
                                  "wet, dry, preaction, and deluge piping systems. " +
                                  "Tags are placed at pipe midpoints without leaders."
            };

            // Water Supply tagging button
            var waterSupplyButton = new PushButtonData(
                "TagWaterSupply",
                "Water\nSupply",
                AssemblyPath,
                "PipeAnnotator.Commands.TagWaterSupplyCommand")
            {
                ToolTip = "Auto-tag water supply pipes with smart leaders",
                LongDescription = "Automatically places pipe tags on domestic cold/hot water supply pipes " +
                                  "with intelligent leader routing. Tags are clustered and stacked " +
                                  "to avoid clashes with other elements."
            };

            // Combined tagging button
            var allPipesButton = new PushButtonData(
                "TagAllPipes",
                "Tag All\nPipes",
                AssemblyPath,
                "PipeAnnotator.Commands.TagAllPipesCommand")
            {
                ToolTip = "Open the main pipe annotation dialog",
                LongDescription = "Opens a comprehensive dialog for tagging pipes across multiple systems " +
                                  "and views with configurable settings."
            };

            panel.AddItem(fireProtectionButton);
            panel.AddItem(waterSupplyButton);
            panel.AddSeparator();
            panel.AddItem(allPipesButton);
        }
    }
}
