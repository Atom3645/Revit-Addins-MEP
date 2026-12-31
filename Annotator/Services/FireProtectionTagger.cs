using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using PipeAnnotator.Models;

namespace PipeAnnotator.Services
{
    /// <summary>
    /// Tags fire protection pipes without leaders.
    /// Places tags at pipe midpoints, offset above/beside the pipe.
    /// </summary>
    public class FireProtectionTagger
    {
        private readonly Document _doc;
        private readonly View _view;
        private readonly TaggingSettings _settings;
        private readonly XYZ _right;
        private readonly XYZ _up;

        public FireProtectionTagger(Document doc, View view, TaggingSettings settings)
        {
            _doc = doc;
            _view = view;
            _settings = settings;
            _right = view.RightDirection;
            _up = view.UpDirection;
        }

        /// <summary>
        /// Tag all collected fire protection pipes
        /// </summary>
        public TaggingResult TagPipes(List<PipeData> pipes, FamilySymbol? tagType)
        {
            var result = new TaggingResult();
            var startTime = DateTime.Now;

            var gapFt = TaggingSettings.MmToFeet(_settings.FireProtectionGapMm);

            foreach (var pipe in pipes)
            {
                try
                {
                    // Determine tag orientation based on pipe direction
                    var orientation = pipe.IsHorizontal
                        ? TagOrientation.Horizontal
                        : TagOrientation.Vertical;

                    // Get midpoint
                    var mid3D = pipe.Midpoint3D;

                    // Calculate offset direction: above for horizontal, left for vertical
                    XYZ offset;
                    if (pipe.IsHorizontal)
                    {
                        // Tag above the pipe
                        offset = _up.Multiply(pipe.HalfOuterDiameter + gapFt);
                    }
                    else
                    {
                        // Tag to the left of the pipe
                        offset = _right.Multiply(-(pipe.HalfOuterDiameter + gapFt));
                    }

                    var tagPosition = mid3D + offset;

                    // Create tag without leader
                    var tag = IndependentTag.Create(
                        _doc,
                        _view.Id,
                        pipe.PipeReference,
                        false, // addLeader
                        TagMode.TM_ADDBY_CATEGORY,
                        orientation,
                        tagPosition);

                    // Change tag type if specified
                    if (tagType != null && tag != null)
                    {
                        tag.ChangeTypeId(tagType.Id);
                    }

                    // Fine-tune position after tag is created
                    if (tag != null)
                    {
                        _doc.Regenerate();
                        AdjustTagPosition(tag, pipe, gapFt);
                    }

                    result.TagsPlaced++;
                }
                catch (Exception ex)
                {
                    result.Failed++;
                    if (result.Errors.Count < 5)
                    {
                        result.Errors.Add($"Pipe {pipe.ElementId}: {ex.Message}");
                    }
                }
            }

            result.Duration = DateTime.Now - startTime;
            return result;
        }

        /// <summary>
        /// Adjust tag position based on actual tag size
        /// </summary>
        private void AdjustTagPosition(IndependentTag tag, PipeData pipe, double gap)
        {
            try
            {
                var bb = tag.get_BoundingBox(_view);
                if (bb == null) return;

                var tagWidth = bb.Max.X - bb.Min.X;
                var tagHeight = bb.Max.Y - bb.Min.Y;

                var mid2D = pipe.Midpoint;
                var mid3D = pipe.Midpoint3D;

                if (pipe.IsHorizontal)
                {
                    // Center tag horizontally, position bottom edge just above pipe
                    var newPos = mid3D + _up.Multiply(pipe.HalfOuterDiameter + gap + tagHeight / 2.0);
                    tag.TagHeadPosition = newPos;
                }
                else
                {
                    // Center tag vertically, position right edge just left of pipe
                    var newPos = mid3D + _right.Multiply(-(pipe.HalfOuterDiameter + gap + tagWidth / 2.0));
                    tag.TagHeadPosition = newPos;
                }
            }
            catch
            {
                // Position adjustment failed, keep original position
            }
        }

        /// <summary>
        /// Get all loaded pipe tag types
        /// </summary>
        public static List<FamilySymbol> GetPipeTagTypes(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_PipeTags)
                .WhereElementIsElementType()
                .Cast<FamilySymbol>()
                .OrderBy(s => s.FamilyName)
                .ThenBy(s => s.Name)
                .ToList();
        }

        /// <summary>
        /// Get display name for a tag type
        /// </summary>
        public static string GetTagTypeName(FamilySymbol symbol)
        {
            return $"{symbol.FamilyName}: {symbol.Name}";
        }
    }
}
