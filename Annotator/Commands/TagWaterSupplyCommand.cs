using System;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using PipeAnnotator.Models;
using PipeAnnotator.Services;
using PipeAnnotator.UI;

namespace PipeAnnotator.Commands
{
    /// <summary>
    /// Command to tag water supply pipes with smart leaders
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class TagWaterSupplyCommand : IExternalCommand
    {
        private static readonly ViewType[] TaggableViewTypes =
        {
            ViewType.FloorPlan, ViewType.CeilingPlan, ViewType.EngineeringPlan,
            ViewType.AreaPlan, ViewType.Section, ViewType.Elevation
        };

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var uiDoc = commandData.Application.ActiveUIDocument;
            var doc = uiDoc.Document;

            try
            {
                var activeView = doc.ActiveView;

                // Validate view
                if (activeView.IsTemplate || !TaggableViewTypes.Contains(activeView.ViewType))
                {
                    TaskDialog.Show("Invalid View",
                        $"Please open a plan, section, or elevation view first.\nCurrent view: {activeView.Name}");
                    return Result.Cancelled;
                }

                // Get available tag types
                var tagTypes = FireProtectionTagger.GetPipeTagTypes(doc);
                if (tagTypes.Count == 0)
                {
                    TaskDialog.Show("No Tag Types",
                        "No pipe tag families are loaded.\nPlease load a pipe tag family first (Insert > Load Family).");
                    return Result.Cancelled;
                }

                // Show dialog
                var dialog = new WaterSupplyTagDialog(doc, activeView, tagTypes);
                if (dialog.ShowDialog() != true)
                {
                    return Result.Cancelled;
                }

                var settings = dialog.GetSettings();
                var selectedTagType = dialog.SelectedTagType;

                // Execute in transaction
                using (var trans = new Transaction(doc, "Tag Water Supply Pipes"))
                {
                    trans.Start();

                    if (selectedTagType != null && !selectedTagType.IsActive)
                    {
                        selectedTagType.Activate();
                        doc.Regenerate();
                    }

                    var collector = new PipeCollector(doc, activeView, settings);
                    var (pipes, collectStats) = collector.CollectPipes(PipeSystemCategory.WaterSupply);

                    var totalResult = new TaggingResult
                    {
                        AlreadyTagged = collectStats.AlreadyTagged,
                        TooShort = collectStats.TooShort,
                        Risers = collectStats.Risers,
                        OtherSystem = collectStats.OtherSystem
                    };

                    if (pipes.Count > 0)
                    {
                        var tagger = new WaterSupplyTagger(doc, activeView, settings);
                        var tagResult = tagger.TagPipes(pipes, selectedTagType);

                        totalResult.TagsPlaced = tagResult.TagsPlaced;
                        totalResult.Skipped = tagResult.Skipped;
                        totalResult.Failed = tagResult.Failed;
                        totalResult.ClashingGroups = tagResult.ClashingGroups;
                        totalResult.TotalGroups = tagResult.TotalGroups;
                        totalResult.Duration = tagResult.Duration;
                        totalResult.Log.AddRange(tagResult.Log);
                        totalResult.Errors.AddRange(tagResult.Errors);
                    }

                    trans.Commit();

                    // Show results
                    var resultMessage = $"View: {activeView.Name}\n\n" +
                                        $"Tags placed: {totalResult.TagsPlaced}\n" +
                                        $"Clusters: {totalResult.TotalGroups}\n" +
                                        $"Clashing groups: {totalResult.ClashingGroups}\n\n" +
                                        $"Already tagged: {totalResult.AlreadyTagged}\n" +
                                        $"Too short: {totalResult.TooShort}\n" +
                                        $"Risers skipped: {totalResult.Risers}\n" +
                                        $"Other systems: {totalResult.OtherSystem}\n" +
                                        $"No valid position: {totalResult.Skipped}\n" +
                                        $"Failed: {totalResult.Failed}\n\n" +
                                        $"Duration: {totalResult.Duration.TotalSeconds:F1}s";

                    if (totalResult.ClashingGroups > 0)
                    {
                        resultMessage += "\n\nSome groups could not find a fully clash-free position. Check visually.";
                    }

                    if (totalResult.Errors.Count > 0)
                    {
                        resultMessage += $"\n\nFirst error: {totalResult.Errors[0]}";
                    }

                    TaskDialog.Show("Water Supply Tagging Complete", resultMessage);
                }

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                TaskDialog.Show("Error", $"An error occurred:\n{ex.Message}");
                return Result.Failed;
            }
        }
    }
}
