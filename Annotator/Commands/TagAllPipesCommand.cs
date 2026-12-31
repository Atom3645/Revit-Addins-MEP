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
    /// Command to open the main pipe annotation dialog
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class TagAllPipesCommand : IExternalCommand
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
                // Get available tag types
                var tagTypes = FireProtectionTagger.GetPipeTagTypes(doc);
                if (tagTypes.Count == 0)
                {
                    TaskDialog.Show("No Tag Types",
                        "No pipe tag families are loaded.\nPlease load a pipe tag family first (Insert > Load Family).");
                    return Result.Cancelled;
                }

                // Get taggable views
                var views = new FilteredElementCollector(doc)
                    .OfClass(typeof(View))
                    .Cast<View>()
                    .Where(v => !v.IsTemplate && TaggableViewTypes.Contains(v.ViewType))
                    .OrderBy(v => v.ViewType.ToString())
                    .ThenBy(v => v.Name)
                    .ToList();

                if (views.Count == 0)
                {
                    TaskDialog.Show("No Views",
                        "No taggable views found in this model.");
                    return Result.Cancelled;
                }

                // Show main dialog
                var dialog = new MainTagDialog(doc, views, tagTypes, doc.ActiveView);
                if (dialog.ShowDialog() != true)
                {
                    return Result.Cancelled;
                }

                var settings = dialog.GetSettings();
                var fireTagType = dialog.FireProtectionTagType;
                var waterTagType = dialog.WaterSupplyTagType;
                var selectedViews = dialog.SelectedViews;
                var tagFireProtection = dialog.TagFireProtection;
                var tagWaterSupply = dialog.TagWaterSupply;

                // Execute in transaction
                using (var trans = new Transaction(doc, "Tag Pipes"))
                {
                    trans.Start();

                    // Activate tag types
                    if (fireTagType != null && !fireTagType.IsActive)
                    {
                        fireTagType.Activate();
                    }
                    if (waterTagType != null && !waterTagType.IsActive)
                    {
                        waterTagType.Activate();
                    }
                    doc.Regenerate();

                    var fireResult = new TaggingResult();
                    var waterResult = new TaggingResult();
                    var viewCount = 0;

                    foreach (var view in selectedViews)
                    {
                        viewCount++;

                        // Tag fire protection
                        if (tagFireProtection)
                        {
                            var collector = new PipeCollector(doc, view, settings);
                            var (pipes, stats) = collector.CollectPipes(PipeSystemCategory.FireProtection);

                            fireResult.AlreadyTagged += stats.AlreadyTagged;
                            fireResult.TooShort += stats.TooShort;
                            fireResult.Risers += stats.Risers;
                            fireResult.OtherSystem += stats.OtherSystem;

                            if (pipes.Count > 0)
                            {
                                var tagger = new FireProtectionTagger(doc, view, settings);
                                var result = tagger.TagPipes(pipes, fireTagType);
                                fireResult.TagsPlaced += result.TagsPlaced;
                                fireResult.Failed += result.Failed;
                            }
                        }

                        // Tag water supply
                        if (tagWaterSupply)
                        {
                            var collector = new PipeCollector(doc, view, settings);
                            var (pipes, stats) = collector.CollectPipes(PipeSystemCategory.WaterSupply);

                            waterResult.AlreadyTagged += stats.AlreadyTagged;
                            waterResult.TooShort += stats.TooShort;
                            waterResult.Risers += stats.Risers;
                            waterResult.OtherSystem += stats.OtherSystem;

                            if (pipes.Count > 0)
                            {
                                var tagger = new WaterSupplyTagger(doc, view, settings);
                                var result = tagger.TagPipes(pipes, waterTagType);
                                waterResult.TagsPlaced += result.TagsPlaced;
                                waterResult.Skipped += result.Skipped;
                                waterResult.ClashingGroups += result.ClashingGroups;
                                waterResult.Failed += result.Failed;
                            }
                        }
                    }

                    trans.Commit();

                    // Show results
                    var resultMessage = $"Tagged pipes in {viewCount} view(s).\n\n";

                    if (tagFireProtection)
                    {
                        resultMessage += $"FIRE PROTECTION:\n" +
                                         $"  Tags placed: {fireResult.TagsPlaced}\n" +
                                         $"  Already tagged: {fireResult.AlreadyTagged}\n" +
                                         $"  Too short: {fireResult.TooShort}\n" +
                                         $"  Risers: {fireResult.Risers}\n\n";
                    }

                    if (tagWaterSupply)
                    {
                        resultMessage += $"WATER SUPPLY:\n" +
                                         $"  Tags placed: {waterResult.TagsPlaced}\n" +
                                         $"  Already tagged: {waterResult.AlreadyTagged}\n" +
                                         $"  Too short: {waterResult.TooShort}\n" +
                                         $"  Risers: {waterResult.Risers}\n" +
                                         $"  No position: {waterResult.Skipped}\n";

                        if (waterResult.ClashingGroups > 0)
                        {
                            resultMessage += $"  Clashing groups: {waterResult.ClashingGroups} (check visually)\n";
                        }
                    }

                    TaskDialog.Show("Pipe Tagging Complete", resultMessage);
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
