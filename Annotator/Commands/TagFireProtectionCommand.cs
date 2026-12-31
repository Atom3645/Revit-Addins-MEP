using System;
using System.Collections.Generic;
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
    /// Command to tag fire protection pipes in selected views
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class TagFireProtectionCommand : IExternalCommand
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
                var dialog = new FireProtectionTagDialog(doc, activeView, tagTypes);
                if (dialog.ShowDialog() != true)
                {
                    return Result.Cancelled;
                }

                var settings = dialog.GetSettings();
                var selectedTagType = dialog.SelectedTagType;
                var selectedViews = dialog.SelectedViews;

                // Activate tag type if needed
                using (var trans = new Transaction(doc, "Tag Fire Protection Pipes"))
                {
                    trans.Start();

                    if (selectedTagType != null && !selectedTagType.IsActive)
                    {
                        selectedTagType.Activate();
                        doc.Regenerate();
                    }

                    var totalResult = new TaggingResult();
                    var viewCount = 0;

                    foreach (var view in selectedViews)
                    {
                        var collector = new PipeCollector(doc, view, settings);
                        var (pipes, collectStats) = collector.CollectPipes(PipeSystemCategory.FireProtection);

                        // Merge collection stats
                        totalResult.AlreadyTagged += collectStats.AlreadyTagged;
                        totalResult.TooShort += collectStats.TooShort;
                        totalResult.Risers += collectStats.Risers;
                        totalResult.OtherSystem += collectStats.OtherSystem;

                        if (pipes.Count == 0) continue;

                        var tagger = new FireProtectionTagger(doc, view, settings);
                        var tagResult = tagger.TagPipes(pipes, selectedTagType);

                        // Merge tagging stats
                        totalResult.TagsPlaced += tagResult.TagsPlaced;
                        totalResult.Failed += tagResult.Failed;
                        totalResult.Errors.AddRange(tagResult.Errors);
                        totalResult.Duration += tagResult.Duration;

                        viewCount++;
                    }

                    trans.Commit();

                    // Show results
                    var resultMessage = $"Tagged {totalResult.TagsPlaced} fire protection pipes in {viewCount} view(s).\n\n" +
                                        $"Already tagged: {totalResult.AlreadyTagged}\n" +
                                        $"Too short: {totalResult.TooShort}\n" +
                                        $"Risers skipped: {totalResult.Risers}\n" +
                                        $"Other systems: {totalResult.OtherSystem}\n" +
                                        $"Failed: {totalResult.Failed}";

                    if (totalResult.Errors.Count > 0)
                    {
                        resultMessage += $"\n\nFirst error: {totalResult.Errors[0]}";
                    }

                    TaskDialog.Show("Fire Protection Tagging Complete", resultMessage);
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
