using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using PipeAnnotator.Geometry;
using PipeAnnotator.Models;

namespace PipeAnnotator.Services
{
    /// <summary>
    /// Collects and filters pipes for tagging
    /// </summary>
    public class PipeCollector
    {
        private readonly Document _doc;
        private readonly View _view;
        private readonly XYZ _right;
        private readonly XYZ _up;
        private readonly XYZ _viewDir;
        private readonly TaggingSettings _settings;

        public PipeCollector(Document doc, View view, TaggingSettings settings)
        {
            _doc = doc;
            _view = view;
            _settings = settings;
            _right = view.RightDirection;
            _up = view.UpDirection;
            _viewDir = view.ViewDirection;
        }

        /// <summary>
        /// Get the set of element IDs that already have tags in this view
        /// </summary>
        public HashSet<int> GetTaggedElementIds()
        {
            var tagged = new HashSet<int>();
            var tags = new FilteredElementCollector(_doc, _view.Id)
                .OfClass(typeof(IndependentTag))
                .Cast<IndependentTag>();

            foreach (var tag in tags)
            {
                try
                {
                    foreach (var id in tag.GetTaggedLocalElementIds())
                    {
                        tagged.Add((int)id.Value);
                    }
                }
                catch
                {
                    // Some tags may not support this method
                }
            }

            return tagged;
        }

        /// <summary>
        /// Collect all pipes visible in the view that match the system type
        /// </summary>
        public (List<PipeData> pipes, TaggingResult stats) CollectPipes(
            PipeSystemCategory systemType,
            HashSet<int>? alreadyTagged = null)
        {
            var pipes = new List<PipeData>();
            var stats = new TaggingResult();

            alreadyTagged ??= GetTaggedElementIds();

            var minLength = TaggingSettings.MmToFeet(_settings.MinPipeLengthMm);

            // Get crop box for clipping
            Geometry2D.Rect2D? cropRect = null;
            if (_view.CropBoxActive)
            {
                try
                {
                    var cb = _view.CropBox;
                    var corners = new[]
                    {
                        To2D(cb.Transform.OfPoint(new XYZ(cb.Min.X, cb.Min.Y, cb.Min.Z))),
                        To2D(cb.Transform.OfPoint(new XYZ(cb.Max.X, cb.Min.Y, cb.Min.Z))),
                        To2D(cb.Transform.OfPoint(new XYZ(cb.Min.X, cb.Max.Y, cb.Min.Z))),
                        To2D(cb.Transform.OfPoint(new XYZ(cb.Max.X, cb.Max.Y, cb.Min.Z)))
                    };
                    cropRect = new Geometry2D.Rect2D(
                        corners.Min(c => c.X), corners.Min(c => c.Y),
                        corners.Max(c => c.X), corners.Max(c => c.Y));
                }
                catch
                {
                    // Ignore crop box errors
                }
            }

            // Collect all pipes in the view
            var allPipes = new FilteredElementCollector(_doc, _view.Id)
                .OfCategory(BuiltInCategory.OST_PipeCurves)
                .WhereElementIsNotElementType()
                .ToElements();

            foreach (var element in allPipes)
            {
                // Check if pipe matches the target system
                if (!MatchesSystemType(element, systemType))
                {
                    stats.OtherSystem++;
                    continue;
                }

                // Skip already tagged
                if (_settings.SkipAlreadyTagged && alreadyTagged.Contains((int)element.Id.Value))
                {
                    stats.AlreadyTagged++;
                    continue;
                }

                // Get pipe geometry
                var locCurve = element.Location as LocationCurve;
                if (locCurve?.Curve == null) continue;

                var curve = locCurve.Curve;
                var p0 = curve.GetEndPoint(0);
                var p1 = curve.GetEndPoint(1);

                // Check length
                if (curve.Length < minLength)
                {
                    stats.TooShort++;
                    continue;
                }

                // Check if riser (running along view direction)
                var direction = (p1 - p0).Normalize();
                if (_settings.SkipRisers && Math.Abs(direction.DotProduct(_viewDir)) > _settings.RiserAngleThreshold)
                {
                    stats.Risers++;
                    continue;
                }

                // Get outer diameter
                var odParam = element.get_Parameter(BuiltInParameter.RBS_PIPE_OUTER_DIAMETER);
                var halfOD = odParam != null ? odParam.AsDouble() / 2.0 : 0.0;

                // Clip to crop box if active
                if (cropRect.HasValue)
                {
                    var r0 = To2D(p0);
                    var r1 = To2D(p1);
                    var clip = Geometry2D.ClipSegmentToRect(
                        new Geometry2D.Point2D(r0.X, r0.Y),
                        new Geometry2D.Point2D(r1.X, r1.Y),
                        cropRect.Value);

                    if (!clip.HasValue)
                    {
                        stats.TooShort++; // Not visible
                        continue;
                    }

                    // Recalculate endpoints based on clipped parameters
                    var t0 = clip.Value.t0;
                    var t1 = clip.Value.t1;
                    var newP0 = p0 + (p1 - p0) * t0;
                    var newP1 = p0 + (p1 - p0) * t1;

                    // Check clipped length
                    var clippedLength = Math.Sqrt(
                        Math.Pow((newP1 - newP0).DotProduct(_right), 2) +
                        Math.Pow((newP1 - newP0).DotProduct(_up), 2));

                    if (clippedLength < minLength)
                    {
                        stats.TooShort++;
                        continue;
                    }

                    p0 = newP0;
                    p1 = newP1;
                }

                pipes.Add(new PipeData(element, p0, p1, _right, _up, halfOD));
            }

            return (pipes, stats);
        }

        /// <summary>
        /// Check if a pipe matches the specified system type based on keywords
        /// </summary>
        private bool MatchesSystemType(Element pipe, PipeSystemCategory systemType)
        {
            var texts = new List<string>();

            // Collect system classification and type name
            var bipParams = new[]
            {
                BuiltInParameter.RBS_SYSTEM_CLASSIFICATION_PARAM,
                BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM,
                BuiltInParameter.RBS_SYSTEM_NAME_PARAM
            };

            foreach (var bip in bipParams)
            {
                var param = pipe.get_Parameter(bip);
                if (param != null)
                {
                    var value = param.AsValueString() ?? param.AsString();
                    if (!string.IsNullOrEmpty(value))
                    {
                        texts.Add(value.ToLowerInvariant());
                    }
                }
            }

            var joined = string.Join(" ", texts);

            switch (systemType)
            {
                case PipeSystemCategory.FireProtection:
                    return _settings.FireProtectionKeywords.Any(kw => joined.Contains(kw.ToLowerInvariant()));

                case PipeSystemCategory.WaterSupply:
                    // Must match water supply keywords AND not match exclude keywords
                    if (_settings.ExcludeKeywords.Any(kw => joined.Contains(kw.ToLowerInvariant())))
                        return false;
                    return _settings.WaterSupplyKeywords.Any(kw => joined.Contains(kw.ToLowerInvariant()));

                case PipeSystemCategory.All:
                    return _settings.FireProtectionKeywords.Any(kw => joined.Contains(kw.ToLowerInvariant())) ||
                           (_settings.WaterSupplyKeywords.Any(kw => joined.Contains(kw.ToLowerInvariant())) &&
                            !_settings.ExcludeKeywords.Any(kw => joined.Contains(kw.ToLowerInvariant())));

                default:
                    return false;
            }
        }

        private (double X, double Y) To2D(XYZ point)
        {
            return (point.DotProduct(_right), point.DotProduct(_up));
        }
    }
}
