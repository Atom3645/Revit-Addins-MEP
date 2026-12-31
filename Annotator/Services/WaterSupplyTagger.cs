using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using PipeAnnotator.Geometry;
using PipeAnnotator.Models;

namespace PipeAnnotator.Services
{
    /// <summary>
    /// Tags water supply pipes with smart leaders.
    /// Clusters parallel pipes, handles clashes, and aligns tags in columns.
    /// </summary>
    public class WaterSupplyTagger
    {
        private readonly Document _doc;
        private readonly View _view;
        private readonly TaggingSettings _settings;
        private readonly XYZ _right;
        private readonly XYZ _up;
        private readonly double _scale;

        // Spatial grids for clash detection
        private SpatialGrid<Geometry2D.Rect2D> _tagGrid = null!;
        private SpatialGrid<(Geometry2D.Point2D a, Geometry2D.Point2D b)> _leaderGrid = null!;
        private SpatialGrid<(Geometry2D.Point2D a, Geometry2D.Point2D b, int pipeId, double halfOD)> _pipeGrid = null!;
        private Geometry2D.Rect2D? _cropRect;

        private const double PARALLEL_TOLERANCE_DEG = 5.0;
        private const double MIN_OVERLAP_MM = 150.0;
        private const double CHAR_WIDTH_FACTOR = 0.62;
        private const int BIG_PENALTY = 1000;

        public WaterSupplyTagger(Document doc, View view, TaggingSettings settings)
        {
            _doc = doc;
            _view = view;
            _settings = settings;
            _right = view.RightDirection;
            _up = view.UpDirection;
            _scale = view.Scale;

            InitializeSpatialGrids();
        }

        private void InitializeSpatialGrids()
        {
            var cellSize = TaggingSettings.MmToFeet(3000);
            _tagGrid = new SpatialGrid<Geometry2D.Rect2D>(cellSize);
            _leaderGrid = new SpatialGrid<(Geometry2D.Point2D, Geometry2D.Point2D)>(cellSize);
            _pipeGrid = new SpatialGrid<(Geometry2D.Point2D, Geometry2D.Point2D, int, double)>(cellSize);

            // Initialize crop rect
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
                    _cropRect = new Geometry2D.Rect2D(
                        corners.Min(c => c.X), corners.Min(c => c.Y),
                        corners.Max(c => c.X), corners.Max(c => c.Y));
                }
                catch { }
            }

            // Add existing pipes to grid
            var allPipes = new FilteredElementCollector(_doc, _view.Id)
                .OfCategory(BuiltInCategory.OST_PipeCurves)
                .WhereElementIsNotElementType()
                .ToElements();

            foreach (var pipe in allPipes)
            {
                try
                {
                    var loc = pipe.Location as LocationCurve;
                    if (loc?.Curve == null) continue;

                    var curve = loc.Curve;
                    var p0 = To2D(curve.GetEndPoint(0));
                    var p1 = To2D(curve.GetEndPoint(1));
                    var odParam = pipe.get_Parameter(BuiltInParameter.RBS_PIPE_OUTER_DIAMETER);
                    var halfOD = odParam != null ? odParam.AsDouble() / 2.0 : 0.0;

                    var bounds = Geometry2D.SegmentBounds(p0, p1);
                    bounds = bounds.Expand(halfOD);
                    _pipeGrid.Add((p0, p1, (int)pipe.Id.Value, halfOD), bounds);
                }
                catch { }
            }

            // Add existing tags to grid
            var margin = TaggingSettings.MmToFeet(_settings.MarginPaperMm) * _scale;
            var existingTags = new FilteredElementCollector(_doc, _view.Id)
                .OfClass(typeof(IndependentTag))
                .Cast<IndependentTag>();

            foreach (var tag in existingTags)
            {
                var ext = GetTagExtents(tag);
                if (ext.HasValue)
                {
                    var rect = ext.Value.Expand(margin);
                    _tagGrid.Add(rect, rect);
                }
            }
        }

        /// <summary>
        /// Tag all collected water supply pipes
        /// </summary>
        public TaggingResult TagPipes(List<PipeData> pipes, FamilySymbol? tagType)
        {
            var result = new TaggingResult();
            var startTime = DateTime.Now;

            if (pipes.Count == 0)
            {
                result.Duration = DateTime.Now - startTime;
                return result;
            }

            // Group pipes into clusters
            var clusters = ClusterPipes(pipes);
            result.TotalGroups = clusters.Count;

            foreach (var cluster in clusters)
            {
                try
                {
                    var clusterResult = TagCluster(cluster, tagType);
                    result.TagsPlaced += clusterResult.tagsPlaced;
                    result.Skipped += clusterResult.skipped;
                    if (clusterResult.hasClash) result.ClashingGroups++;
                    result.Log.AddRange(clusterResult.log);
                }
                catch (Exception ex)
                {
                    result.Failed += cluster.Count;
                    result.Errors.Add($"Cluster of {cluster.Count} pipes failed: {ex.Message}");
                }
            }

            result.Duration = DateTime.Now - startTime;
            return result;
        }

        /// <summary>
        /// Cluster pipes based on proximity and parallelism
        /// </summary>
        private List<List<PipeData>> ClusterPipes(List<PipeData> pipes)
        {
            var clusterRadius = TaggingSettings.MmToFeet(_settings.ClusterRadiusMm);
            var groupRadius = TaggingSettings.MmToFeet(_settings.GroupRadiusMm);
            var minOverlap = TaggingSettings.MmToFeet(MIN_OVERLAP_MM);
            var sinTol = Math.Sin(PARALLEL_TOLERANCE_DEG * Math.PI / 180.0);

            // First, group parallel pipes that run side by side
            var bundles = GroupParallelPipes(pipes, groupRadius, sinTol, minOverlap);

            // Then cluster bundles by proximity
            var clusters = new List<List<PipeData>>();
            var maxSize = _settings.MaxTagsPerStack;

            // Simple greedy clustering by centroid distance
            var bundleUsed = new bool[bundles.Count];
            var bundleCentroids = bundles.Select(b => GetBundleCentroid(b)).ToArray();

            for (int i = 0; i < bundles.Count; i++)
            {
                if (bundleUsed[i]) continue;

                var cluster = new List<PipeData>(bundles[i]);
                bundleUsed[i] = true;

                // Find nearby bundles
                for (int j = i + 1; j < bundles.Count; j++)
                {
                    if (bundleUsed[j]) continue;

                    var dist = bundleCentroids[i].DistanceTo(bundleCentroids[j]);
                    if (dist <= clusterRadius && cluster.Count + bundles[j].Count <= maxSize)
                    {
                        cluster.AddRange(bundles[j]);
                        bundleUsed[j] = true;
                    }
                }

                clusters.Add(cluster);
            }

            // Sort clusters by size (largest first) for better placement
            clusters = clusters.OrderByDescending(c => c.Count).ThenByDescending(c => c.Max(p => p.Length)).ToList();

            return clusters;
        }

        /// <summary>
        /// Group parallel pipes that run side by side
        /// </summary>
        private List<List<PipeData>> GroupParallelPipes(List<PipeData> pipes, double tolerance, double sinTol, double minOverlap)
        {
            var parent = Enumerable.Range(0, pipes.Count).ToArray();

            int Find(int x)
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }
                return x;
            }

            void Union(int a, int b)
            {
                var ra = Find(a);
                var rb = Find(b);
                if (ra != rb) parent[ra] = rb;
            }

            // Check all pairs for horizontal and vertical separately
            foreach (var isHoriz in new[] { true, false })
            {
                var indices = pipes.Select((p, i) => (p, i))
                    .Where(x => x.p.IsHorizontal == isHoriz)
                    .OrderBy(x => x.p.LateralPosition)
                    .ToList();

                var window = tolerance + 0.1 * (indices.Count > 0 ? indices.Max(x => x.p.Length) : 1);

                for (int ai = 0; ai < indices.Count; ai++)
                {
                    var (a, aIdx) = indices[ai];
                    var da = GetUnitVector(a);

                    for (int bi = ai + 1; bi < indices.Count; bi++)
                    {
                        var (b, bIdx) = indices[bi];
                        if (b.LateralPosition - a.LateralPosition > window) break;

                        var db = GetUnitVector(b);

                        // Check if parallel
                        if (Math.Abs(da.X * db.Y - da.Y * db.X) > sinTol) continue;

                        // Check lateral distance
                        var aMid = a.Midpoint;
                        var bMid = b.Midpoint;
                        var dist = Math.Abs(da.X * (bMid.U - aMid.U) - da.Y * (bMid.R - aMid.R));
                        if (dist > tolerance) continue;

                        // Check overlap
                        var a0 = a.R0 * da.X + a.U0 * da.Y;
                        var a1 = a.R1 * da.X + a.U1 * da.Y;
                        var b0 = b.R0 * da.X + b.U0 * da.Y;
                        var b1 = b.R1 * da.X + b.U1 * da.Y;
                        var overlap = Math.Min(Math.Max(a0, a1), Math.Max(b0, b1)) -
                                      Math.Max(Math.Min(a0, a1), Math.Min(b0, b1));
                        if (overlap < minOverlap) continue;

                        Union(aIdx, bIdx);
                    }
                }
            }

            // Build groups
            var groups = new Dictionary<int, List<PipeData>>();
            for (int i = 0; i < pipes.Count; i++)
            {
                var root = Find(i);
                if (!groups.ContainsKey(root))
                    groups[root] = new List<PipeData>();
                groups[root].Add(pipes[i]);
            }

            return groups.Values.ToList();
        }

        private (double X, double Y) GetUnitVector(PipeData pipe)
        {
            var len = pipe.Length;
            if (len < 1e-9) return (1.0, 0.0);
            return ((pipe.R1 - pipe.R0) / len, (pipe.U1 - pipe.U0) / len);
        }

        private Geometry2D.Point2D GetBundleCentroid(List<PipeData> bundle)
        {
            var sumR = bundle.Sum(p => (p.R0 + p.R1) / 2);
            var sumU = bundle.Sum(p => (p.U0 + p.U1) / 2);
            return new Geometry2D.Point2D(sumR / bundle.Count, sumU / bundle.Count);
        }

        /// <summary>
        /// Tag a cluster of pipes
        /// </summary>
        private (int tagsPlaced, int skipped, bool hasClash, List<string> log) TagCluster(
            List<PipeData> cluster, FamilySymbol? tagType)
        {
            var log = new List<string>();
            var tagsPlaced = 0;
            var skipped = 0;
            var hasClash = false;

            var reach = TaggingSettings.MmToFeet(_settings.LeaderLengthMm);
            var maxReach = TaggingSettings.MmToFeet(_settings.MaxLeaderLengthMm);
            var landing = TaggingSettings.MmToFeet(_settings.LandingLengthPaperMm) * _scale;
            var margin = TaggingSettings.MmToFeet(_settings.MarginPaperMm) * _scale;
            var stackGap = TaggingSettings.MmToFeet(_settings.StackGapMm);
            var delta = TaggingSettings.MmToFeet(_settings.StaggerMm);

            // Create probe tags to measure sizes
            var createdTags = new List<ElementId>();
            try
            {
                foreach (var pipe in cluster)
                {
                    var orientation = pipe.IsHorizontal
                        ? TagOrientation.Horizontal
                        : TagOrientation.Horizontal; // Always horizontal for water supply

                    var mid3D = pipe.Midpoint3D;

                    // Create tag with specific type
                    IndependentTag tag;
                    if (tagType != null)
                    {
                        tag = IndependentTag.Create(_doc, tagType.Id, _view.Id, pipe.PipeReference, false, orientation, mid3D);
                    }
                    else
                    {
                        tag = IndependentTag.Create(_doc, _view.Id, pipe.PipeReference, false,
                            TagMode.TM_ADDBY_CATEGORY, orientation, mid3D);
                    }

                    pipe.Tag = tag;
                    createdTags.Add(tag.Id);

                    // Set up leader
                    tag.HasLeader = true;
                    tag.LeaderEndCondition = LeaderEndCondition.Free;
                    var head = tag.TagHeadPosition;
                    var refs = tag.GetTaggedReferences().ToList();
                    pipe.TagReference = refs.Count > 0 ? refs[0] : pipe.PipeReference;
                    tag.SetLeaderEnd(pipe.TagReference, head);
                    tag.SetLeaderElbow(pipe.TagReference, head);
                }

                _doc.Regenerate();

                // Measure tag sizes
                foreach (var pipe in cluster)
                {
                    if (pipe.Tag == null) continue;

                    var ext = GetTagExtents(pipe.Tag);
                    if (ext.HasValue)
                    {
                        var w = ext.Value.XMax - ext.Value.XMin;
                        var h = ext.Value.YMax - ext.Value.YMin;

                        // Swap if rotated
                        if (h > w)
                        {
                            (w, h) = (h, w);
                        }

                        pipe.TagHalfWidth = w / 2.0;
                        pipe.TagHalfHeight = h / 2.0;

                        // Estimate extra width for long text
                        try
                        {
                            var textLen = (pipe.Tag.TagText?.Length ?? 0) * CHAR_WIDTH_FACTOR * h;
                            pipe.TagExtraWidth = Math.Max(0, textLen - w);
                        }
                        catch { }

                        var headPos = pipe.Tag.TagHeadPosition;
                        pipe.TagOffsetR = ext.Value.Center.X - headPos.DotProduct(_right);
                        pipe.TagOffsetU = ext.Value.Center.Y - headPos.DotProduct(_up);
                    }
                    else
                    {
                        // Default sizes
                        pipe.TagHalfWidth = TaggingSettings.MmToFeet(16) * _scale;
                        pipe.TagHalfHeight = TaggingSettings.MmToFeet(4) * _scale;
                    }
                }

                // Find best layout
                var layout = FindBestLayout(cluster, reach, maxReach, landing, margin, stackGap, delta);

                if (!layout.HasValue || layout.Value.cost >= BIG_PENALTY)
                {
                    // No valid layout found - tag individually with minimal leader
                    foreach (var pipe in cluster)
                    {
                        if (pipe.Tag == null) continue;

                        try
                        {
                            var success = ApplySimpleLayout(pipe, reach);
                            if (success)
                            {
                                tagsPlaced++;
                            }
                            else
                            {
                                _doc.Delete(pipe.Tag.Id);
                                createdTags.Remove(pipe.Tag.Id);
                                skipped++;
                            }
                        }
                        catch
                        {
                            skipped++;
                        }
                    }
                }
                else
                {
                    // Apply the layout
                    foreach (var item in layout.Value.items)
                    {
                        try
                        {
                            ApplyLayoutItem(item);
                            tagsPlaced++;
                        }
                        catch
                        {
                            skipped++;
                        }
                    }

                    hasClash = layout.Value.cost > 0;

                    // Register placed tags in collision grids
                    foreach (var item in layout.Value.items)
                    {
                        RegisterPlacement(item);
                    }
                }

                log.Add($"Cluster of {cluster.Count}: {tagsPlaced} tagged, {skipped} skipped" +
                        (hasClash ? " (some clashes)" : ""));
            }
            catch
            {
                // Clean up on failure
                foreach (var id in createdTags)
                {
                    try
                    {
                        _doc.Delete(id);
                    }
                    catch { }
                }
                throw;
            }

            return (tagsPlaced, skipped, hasClash, log);
        }

        /// <summary>
        /// Find the best layout for a cluster of pipes
        /// </summary>
        private (int cost, List<LayoutItem> items)? FindBestLayout(
            List<PipeData> cluster, double reach, double maxReach,
            double landing, double margin, double stackGap, double delta)
        {
            var isHorizontal = cluster[0].IsHorizontal;
            var allSameDir = cluster.All(p => p.IsHorizontal == isHorizontal);

            // Sort by lateral position
            var sorted = cluster.OrderBy(p => p.LateralPosition).ToList();

            // Try different configurations
            var reaches = new[] { reach };
            if (maxReach > reach)
            {
                reaches = new[] { reach, (reach + maxReach) / 2, maxReach };
            }

            (int cost, List<LayoutItem> items)? best = null;

            foreach (var r in reaches)
            {
                // Try above/right, then below/left
                foreach (var side in new[] { 1, -1 })
                {
                    // Try different horizontal positions
                    foreach (var dx in new[] { 1, -1 })
                    {
                        var items = LayoutStack(sorted, side, dx, r, landing, margin, stackGap, delta);
                        if (items == null) continue;

                        var cost = CalculateCost(items, cluster);
                        if (best == null || cost < best.Value.cost)
                        {
                            best = (cost, items);
                        }

                        if (cost == 0) return best;
                    }
                }
            }

            return best;
        }

        /// <summary>
        /// Create a stack layout
        /// </summary>
        private List<LayoutItem>? LayoutStack(
            List<PipeData> pipes, int side, int dx,
            double reach, double landing, double margin, double stackGap, double delta)
        {
            var items = new List<LayoutItem>();
            var n = pipes.Count;
            var hhMax = pipes.Max(p => p.TagHalfHeight);
            var step = 2 * hhMax + stackGap;

            // Calculate attachment points
            var attachments = new List<(double t, double r, double u)>();
            for (int i = 0; i < n; i++)
            {
                var pipe = pipes[i];
                var mid = pipe.Midpoint;
                double t = 0.5;

                if (pipe.IsHorizontal)
                {
                    // Stagger horizontally for 90-degree leaders
                    var rA = mid.R + dx * (i - (n - 1) / 2.0) * delta;
                    rA = Math.Max(pipe.RMin, Math.Min(pipe.RMax, rA));
                    t = pipe.GetParameterAtR(rA);
                }

                var pt = pipe.GetPointAt(t);
                attachments.Add((t, pt.R, pt.U));
            }

            // Calculate edge position
            double edge;
            if (side > 0) // above/right
            {
                edge = attachments.Max(a => a.u) + pipes.Max(p => p.HalfOuterDiameter);
            }
            else // below/left
            {
                edge = attachments.Min(a => a.u) - pipes.Max(p => p.HalfOuterDiameter);
            }

            // Calculate row positions
            var rowNear = edge + side * Math.Max(reach, hhMax + margin);
            var rows = new double[n];
            for (int i = 0; i < n; i++)
            {
                rows[i] = rowNear + side * (n - 1 - i) * step;
            }

            // Calculate elbow and tag positions
            for (int i = 0; i < n; i++)
            {
                var pipe = pipes[i];
                var (t, aR, aU) = attachments[i];
                var row = rows[i];

                // Elbow at attachment R, row height
                var elbowR = aR;
                var elbowU = row;

                // Tag left edge position
                double tagLeftR;
                if (dx > 0)
                {
                    tagLeftR = elbowR + landing;
                }
                else
                {
                    tagLeftR = elbowR - landing - 2 * pipe.TagHalfWidth;
                }

                var tagCenterR = tagLeftR + pipe.TagHalfWidth;
                var tagCenterU = row;

                items.Add(new LayoutItem
                {
                    Pipe = pipe,
                    T = t,
                    AttachR = aR,
                    AttachU = aU,
                    ElbowR = elbowR,
                    ElbowU = elbowU,
                    CenterR = tagCenterR,
                    CenterU = tagCenterU,
                    Box = new Geometry2D.Rect2D(
                        tagCenterR - pipe.TagHalfWidth,
                        tagCenterU - pipe.TagHalfHeight,
                        tagCenterR + pipe.TagHalfWidth + pipe.TagExtraWidth,
                        tagCenterU + pipe.TagHalfHeight)
                });
            }

            return items;
        }

        /// <summary>
        /// Calculate collision cost for a layout
        /// </summary>
        private int CalculateCost(List<LayoutItem> items, List<PipeData> cluster)
        {
            var cost = 0;
            var margin = TaggingSettings.MmToFeet(_settings.MarginPaperMm) * _scale;
            var clusterIds = new HashSet<int>(cluster.Select(p => p.ElementId));

            foreach (var item in items)
            {
                var rect = item.Box.Expand(margin);

                // Check against existing tags
                foreach (var (existingRect, _) in _tagGrid.Query(rect))
                {
                    if (rect.Overlaps(existingRect))
                    {
                        cost++;
                    }
                }

                // Check against pipes (excluding cluster pipes)
                foreach (var (entry, _) in _pipeGrid.Query(rect))
                {
                    if (clusterIds.Contains(entry.pipeId)) continue;

                    var expanded = new Geometry2D.Rect2D(
                        rect.XMin - entry.halfOD, rect.YMin - entry.halfOD,
                        rect.XMax + entry.halfOD, rect.YMax + entry.halfOD);

                    if (Geometry2D.SegmentIntersectsRect(entry.a, entry.b, expanded))
                    {
                        cost++;
                    }
                }

                // Check against crop box
                if (_cropRect.HasValue)
                {
                    var crop = _cropRect.Value;
                    if (rect.XMin < crop.XMin || rect.YMin < crop.YMin ||
                        rect.XMax > crop.XMax || rect.YMax > crop.YMax)
                    {
                        cost += 3;
                    }
                }

                // Check leaders against existing leaders
                var leaderSegs = GetLeaderSegments(item);
                foreach (var seg in leaderSegs)
                {
                    var segBounds = Geometry2D.SegmentBounds(seg.a, seg.b);
                    foreach (var (existingSeg, _) in _leaderGrid.Query(segBounds))
                    {
                        if (Geometry2D.SegmentsCross(seg.a, seg.b, existingSeg.a, existingSeg.b))
                        {
                            cost++;
                        }
                    }
                }
            }

            // Check items against each other
            for (int i = 0; i < items.Count; i++)
            {
                for (int j = i + 1; j < items.Count; j++)
                {
                    if (items[i].Box.Overlaps(items[j].Box))
                    {
                        cost++;
                    }
                }
            }

            return cost;
        }

        private List<(Geometry2D.Point2D a, Geometry2D.Point2D b)> GetLeaderSegments(LayoutItem item)
        {
            var segs = new List<(Geometry2D.Point2D, Geometry2D.Point2D)>();
            var a = new Geometry2D.Point2D(item.AttachR, item.AttachU);
            var e = new Geometry2D.Point2D(item.ElbowR, item.ElbowU);
            var t = new Geometry2D.Point2D(item.CenterR, item.CenterU);

            segs.Add((a, e));
            segs.Add((e, t));

            return segs;
        }

        /// <summary>
        /// Apply a layout item to a tag
        /// </summary>
        private void ApplyLayoutItem(LayoutItem item)
        {
            var tag = item.Pipe.Tag;
            if (tag == null) return;

            // Get 3D positions
            var attach3D = item.Pipe.GetPoint3DAt(item.T);
            var aR = item.AttachR;
            var aU = item.AttachU;

            XYZ To3D(double r, double u)
            {
                return attach3D + _right * (r - aR) + _up * (u - aU);
            }

            var tagRef = item.Pipe.TagReference!;

            tag.HasLeader = true;
            tag.LeaderEndCondition = LeaderEndCondition.Free;
            tag.SetLeaderEnd(tagRef, attach3D);
            tag.TagHeadPosition = To3D(item.CenterR - item.Pipe.TagOffsetR, item.CenterU - item.Pipe.TagOffsetU);
            tag.SetLeaderElbow(tagRef, To3D(item.ElbowR, item.ElbowU));
        }

        /// <summary>
        /// Apply a simple single-tag layout
        /// </summary>
        private bool ApplySimpleLayout(PipeData pipe, double reach)
        {
            var tag = pipe.Tag;
            if (tag == null) return false;

            var mid3D = pipe.Midpoint3D;
            var tagRef = pipe.TagReference!;

            // Simple: tag above/beside with straight leader
            var offset = pipe.IsHorizontal
                ? _up * (pipe.HalfOuterDiameter + reach)
                : _right * (pipe.HalfOuterDiameter + reach);

            var tagPos = mid3D + offset;

            tag.HasLeader = true;
            tag.LeaderEndCondition = LeaderEndCondition.Free;
            tag.SetLeaderEnd(tagRef, mid3D);
            tag.TagHeadPosition = tagPos;
            tag.SetLeaderElbow(tagRef, tagPos);

            return true;
        }

        /// <summary>
        /// Register a placement in the collision grids
        /// </summary>
        private void RegisterPlacement(LayoutItem item)
        {
            var margin = TaggingSettings.MmToFeet(_settings.MarginPaperMm) * _scale;
            var rect = item.Box.Expand(margin);
            _tagGrid.Add(rect, rect);

            foreach (var seg in GetLeaderSegments(item))
            {
                var bounds = Geometry2D.SegmentBounds(seg.a, seg.b);
                _leaderGrid.Add(seg, bounds);
            }
        }

        private Geometry2D.Rect2D? GetTagExtents(IndependentTag tag)
        {
            try
            {
                var bb = tag.get_BoundingBox(_view);
                if (bb == null) return null;

                var tr = bb.Transform;
                var pts = new List<(double r, double u)>();

                foreach (var x in new[] { bb.Min.X, bb.Max.X })
                foreach (var y in new[] { bb.Min.Y, bb.Max.Y })
                foreach (var z in new[] { bb.Min.Z, bb.Max.Z })
                {
                    var p = tr.OfPoint(new XYZ(x, y, z));
                    pts.Add((p.DotProduct(_right), p.DotProduct(_up)));
                }

                return new Geometry2D.Rect2D(
                    pts.Min(p => p.r), pts.Min(p => p.u),
                    pts.Max(p => p.r), pts.Max(p => p.u));
            }
            catch
            {
                return null;
            }
        }

        private Geometry2D.Point2D To2D(XYZ point)
        {
            return new Geometry2D.Point2D(point.DotProduct(_right), point.DotProduct(_up));
        }

        private class LayoutItem
        {
            public PipeData Pipe { get; set; } = null!;
            public double T { get; set; }
            public double AttachR { get; set; }
            public double AttachU { get; set; }
            public double ElbowR { get; set; }
            public double ElbowU { get; set; }
            public double CenterR { get; set; }
            public double CenterU { get; set; }
            public Geometry2D.Rect2D Box { get; set; }
        }
    }
}
