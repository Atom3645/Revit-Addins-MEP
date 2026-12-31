using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.UI;
using NineE.ModellingToolkit.Core;
using AppSettings = NineE.ModellingToolkit.Core.Settings;
using WpfColor = System.Windows.Media.Color;

namespace NineE.ModellingToolkit.UI.Panes
{
    /// <summary>
    /// Clash Avoidance dockable pane - detect and resolve MEP clashes while modeling.
    /// Implements IDockablePaneProvider to register with Revit's docking system.
    /// </summary>
    public partial class ClashAvoidancePane : UserControl, IDockablePaneProvider
    {
        // Store the external event and handler for executing commands from the pane
        private static ExternalEvent _externalEvent;
        private static ClashAvoidanceEventHandler _eventHandler;

        // Selected elements stored for the reroute operation
        public static List<ElementId> SelectedObstacles { get; set; } = new List<ElementId>();
        public static List<ElementId> SelectedMepElements { get; set; } = new List<ElementId>();

        // Reroute settings
        public static int RerouteDirection { get; set; } = 0; // 0=Top, 1=Bottom, 2=Side
        public static int BendAngle { get; set; } = 90; // 90, 60, 45, or 30 degrees
        public static bool IncludeLinkedModels { get; set; } = true;
        public static HashSet<BuiltInCategory> MepCategories { get; set; } = new HashSet<BuiltInCategory>();

        // The command to execute
        public static string PendingCommand { get; set; }

        public ClashAvoidancePane()
        {
            InitializeComponent();

            // Apply current theme
            ApplyTheme(AppSettings.IsDarkMode);

            // Subscribe to theme changes (for syncing between panes)
            AppSettings.DarkModeChanged += OnDarkModeChanged;
        }

        /// <summary>
        /// Handler for settings dark mode change event (syncs theme between panes).
        /// </summary>
        private void OnDarkModeChanged(object sender, EventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                ApplyTheme(AppSettings.IsDarkMode);
            });
        }

        /// <summary>
        /// Applies dark or light theme to the panel.
        /// </summary>
        private void ApplyTheme(bool isDarkMode)
        {
            if (isDarkMode)
            {
                // Dark mode colors - grey hover with white text
                Resources["PanelBackground"] = new SolidColorBrush(WpfColor.FromRgb(0x2D, 0x2D, 0x2D));
                Resources["CardBackground"] = new SolidColorBrush(WpfColor.FromRgb(0x3A, 0x3A, 0x3A));
                Resources["ButtonBackground"] = new SolidColorBrush(WpfColor.FromRgb(0x3C, 0x3C, 0x3C));
                Resources["ButtonBorder"] = new SolidColorBrush(WpfColor.FromRgb(0x50, 0x50, 0x50));
                Resources["ButtonHover"] = new SolidColorBrush(WpfColor.FromRgb(0x50, 0x50, 0x50));  // Grey hover
                Resources["ButtonPressed"] = new SolidColorBrush(WpfColor.FromRgb(0x60, 0x60, 0x60)); // Lighter grey pressed
                Resources["AccentColor"] = new SolidColorBrush(WpfColor.FromRgb(0xE0, 0x50, 0x50));
                Resources["AccentDark"] = new SolidColorBrush(WpfColor.FromRgb(0xB0, 0x30, 0x30));
                Resources["AccentLight"] = new SolidColorBrush(WpfColor.FromRgb(0xF0, 0x60, 0x60));
                Resources["TextPrimary"] = new SolidColorBrush(WpfColor.FromRgb(0xE0, 0xE0, 0xE0));
                Resources["TextSecondary"] = new SolidColorBrush(WpfColor.FromRgb(0xA0, 0xA0, 0xA0));
                Resources["SectionBorder"] = new SolidColorBrush(WpfColor.FromRgb(0x50, 0x50, 0x50));
                Resources["TipBackground"] = new SolidColorBrush(WpfColor.FromRgb(0x3A, 0x35, 0x28));
                Resources["TipBorder"] = new SolidColorBrush(WpfColor.FromRgb(0x5A, 0x50, 0x38));
                Resources["InputBackground"] = new SolidColorBrush(WpfColor.FromRgb(0x2A, 0x2A, 0x2A));
                Resources["HoverText"] = new SolidColorBrush(Colors.White); // White text on grey hover
                txtDarkModeIcon.Text = "\U0001F319"; // crescent in dark mode (click to go light)
            }
            else
            {
                // Light mode colors - silver grey hover with dark text
                Resources["PanelBackground"] = new SolidColorBrush(WpfColor.FromRgb(0xF5, 0xF5, 0xF5));
                Resources["CardBackground"] = new SolidColorBrush(Colors.White);
                Resources["ButtonBackground"] = new SolidColorBrush(WpfColor.FromRgb(0xFA, 0xFA, 0xFA));
                Resources["ButtonBorder"] = new SolidColorBrush(WpfColor.FromRgb(0xDD, 0xDD, 0xDD));
                Resources["ButtonHover"] = new SolidColorBrush(WpfColor.FromRgb(0xD8, 0xD8, 0xD8));  // Silver grey hover
                Resources["ButtonPressed"] = new SolidColorBrush(WpfColor.FromRgb(0xC0, 0xC0, 0xC0)); // Darker grey pressed
                Resources["AccentColor"] = new SolidColorBrush(WpfColor.FromRgb(0xA7, 0x1B, 0x2D));
                Resources["AccentDark"] = new SolidColorBrush(WpfColor.FromRgb(0x8B, 0x16, 0x24));
                Resources["AccentLight"] = new SolidColorBrush(WpfColor.FromRgb(0xC4, 0x20, 0x35));
                Resources["TextPrimary"] = new SolidColorBrush(WpfColor.FromRgb(0x33, 0x33, 0x33));
                Resources["TextSecondary"] = new SolidColorBrush(WpfColor.FromRgb(0x66, 0x66, 0x66));
                Resources["SectionBorder"] = new SolidColorBrush(WpfColor.FromRgb(0xE0, 0xE0, 0xE0));
                Resources["TipBackground"] = new SolidColorBrush(WpfColor.FromRgb(0xFF, 0xF8, 0xE1));
                Resources["TipBorder"] = new SolidColorBrush(WpfColor.FromRgb(0xFF, 0xE0, 0x82));
                Resources["InputBackground"] = new SolidColorBrush(Colors.White);
                Resources["HoverText"] = new SolidColorBrush(WpfColor.FromRgb(0x33, 0x33, 0x33)); // Dark text on light grey hover
                txtDarkModeIcon.Text = "\u2600\uFE0F"; // sun in light mode (click to go dark)
            }
        }

        /// <summary>
        /// Dark mode icon button click (sun/moon, same as the MEP Tools pane).
        /// </summary>
        private void DarkMode_Click(object sender, RoutedEventArgs e)
        {
            AppSettings.ToggleDarkMode();
        }

        /// <summary>
        /// Initialize the external event system for executing Revit commands from WPF.
        /// Must be called during application startup.
        /// </summary>
        public static void Initialize()
        {
            _eventHandler = new ClashAvoidanceEventHandler();
            _externalEvent = ExternalEvent.Create(_eventHandler);
        }

        /// <summary>
        /// Execute a command by name using the external event system.
        /// </summary>
        private void ExecuteCommand(string commandName)
        {
            if (_externalEvent == null)
            {
                MessageBox.Show("External event not initialized. Please restart Revit.",
                    "Clash Avoidance", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Update settings from UI
            UpdateSettings();

            PendingCommand = commandName;
            _externalEvent.Raise();
        }

        /// <summary>
        /// Update settings from the UI controls.
        /// </summary>
        private void UpdateSettings()
        {
            RerouteDirection = cmbDirection.SelectedIndex;

            // Determine selected bend angle (90° or 45° only - standard elbow fittings)
            if (rb45Degree.IsChecked == true)
                BendAngle = 45;
            else
                BendAngle = 90; // Default

            IncludeLinkedModels = chkIncludeLinked.IsChecked == true;

            // Build category filter
            MepCategories.Clear();
            if (chkDucts.IsChecked == true) MepCategories.Add(BuiltInCategory.OST_DuctCurves);
            if (chkPipes.IsChecked == true) MepCategories.Add(BuiltInCategory.OST_PipeCurves);
            if (chkCableTrays.IsChecked == true) MepCategories.Add(BuiltInCategory.OST_CableTray);
            if (chkConduits.IsChecked == true) MepCategories.Add(BuiltInCategory.OST_Conduit);
        }

        /// <summary>
        /// Update the UI with selection counts.
        /// </summary>
        public void UpdateSelectionCounts(int obstacleCount, int mepCount)
        {
            txtObstacleCount.Text = $"{obstacleCount} selected";
            txtMepCount.Text = $"{mepCount} selected";
        }

        /// <summary>
        /// Show results in the results panel.
        /// </summary>
        public void ShowResults(string results)
        {
            txtResults.Text = results;
            pnlResults.Visibility = System.Windows.Visibility.Visible;
        }

        #region IDockablePaneProvider Implementation

        public void SetupDockablePane(DockablePaneProviderData data)
        {
            data.FrameworkElement = this;
            data.InitialState = new DockablePaneState
            {
                DockPosition = DockPosition.Right
            };
            // Set min size on the UserControl itself
            this.MinWidth = 280;
            this.MinHeight = 500;
        }

        #endregion

        #region Button Click Handlers

        private void SelectObstacles_Click(object sender, RoutedEventArgs e)
        {
            ExecuteCommand("SelectObstacles");
        }

        private void SelectMep_Click(object sender, RoutedEventArgs e)
        {
            ExecuteCommand("SelectMep");
        }

        private void ClashCheck_Click(object sender, RoutedEventArgs e)
        {
            ExecuteCommand("ClashCheck");
        }

        private void ClashReport_Click(object sender, RoutedEventArgs e)
        {
            ExecuteCommand("ClashReport");
        }

        private void AvoidClashes_Click(object sender, RoutedEventArgs e)
        {
            ExecuteCommand("AvoidClashes");
        }

        #endregion
    }

    /// <summary>
    /// External event handler that executes Clash Avoidance commands in Revit's context.
    /// </summary>
    public class ClashAvoidanceEventHandler : IExternalEventHandler
    {
        // Reference to the pane for updating UI
        private static ClashAvoidancePane _paneInstance;

        public static void SetPaneInstance(ClashAvoidancePane pane)
        {
            _paneInstance = pane;
        }

        public void Execute(UIApplication app)
        {
            try
            {
                string command = ClashAvoidancePane.PendingCommand;
                if (string.IsNullOrEmpty(command))
                    return;

                UIDocument uidoc = app.ActiveUIDocument;
                Document doc = uidoc?.Document;

                if (doc == null)
                {
                    TaskDialog.Show("Clash Avoidance", "No document open.");
                    return;
                }

                switch (command)
                {
                    case "SelectObstacles":
                        SelectObstacles(uidoc);
                        break;
                    case "SelectMep":
                        SelectMepElements(uidoc);
                        break;
                    case "ClashCheck":
                        RunClashCheck(doc);
                        break;
                    case "ClashReport":
                        RunClashReport(doc);
                        break;
                    case "AvoidClashes":
                        RunAvoidClashes(doc);
                        break;
                }
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                // User cancelled selection - ignore
            }
            catch (Exception ex)
            {
                TaskDialog.Show("Clash Avoidance", $"Error: {ex.Message}");
            }
        }

        private void SelectObstacles(UIDocument uidoc)
        {
            try
            {
                // Let user select obstacles (structural beams, columns, walls, floors)
                IList<Reference> refs = uidoc.Selection.PickObjects(
                    Autodesk.Revit.UI.Selection.ObjectType.Element,
                    "Select structural/architectural elements as obstacles. Press Finish when done.");

                ClashAvoidancePane.SelectedObstacles.Clear();
                foreach (Reference r in refs)
                {
                    ClashAvoidancePane.SelectedObstacles.Add(r.ElementId);
                }

                // Update UI on main thread (count shown in pane - no popup needed)
                _paneInstance?.Dispatcher.Invoke(() =>
                {
                    _paneInstance.UpdateSelectionCounts(
                        ClashAvoidancePane.SelectedObstacles.Count,
                        ClashAvoidancePane.SelectedMepElements.Count);
                });
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                // User cancelled - keep existing selection
            }
        }

        private void SelectMepElements(UIDocument uidoc)
        {
            try
            {
                // Let user select MEP elements
                IList<Reference> refs = uidoc.Selection.PickObjects(
                    Autodesk.Revit.UI.Selection.ObjectType.Element,
                    "Select MEP elements to reroute. Press Finish when done.");

                ClashAvoidancePane.SelectedMepElements.Clear();
                foreach (Reference r in refs)
                {
                    ClashAvoidancePane.SelectedMepElements.Add(r.ElementId);
                }

                // Update UI on main thread (count shown in pane - no popup needed)
                _paneInstance?.Dispatcher.Invoke(() =>
                {
                    _paneInstance.UpdateSelectionCounts(
                        ClashAvoidancePane.SelectedObstacles.Count,
                        ClashAvoidancePane.SelectedMepElements.Count);
                });
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                // User cancelled - keep existing selection
            }
        }

        private void RunClashCheck(Document doc)
        {
            // Get all MEP elements based on category filter
            var categories = ClashAvoidancePane.MepCategories;
            if (categories.Count == 0)
            {
                categories.Add(BuiltInCategory.OST_DuctCurves);
                categories.Add(BuiltInCategory.OST_PipeCurves);
            }

            int clashCount = 0;
            List<string> clashDetails = new List<string>();

            // Check each MEP element against obstacles
            foreach (ElementId obstacleId in ClashAvoidancePane.SelectedObstacles)
            {
                Element obstacle = doc.GetElement(obstacleId);
                if (obstacle == null) continue;

                BoundingBoxXYZ obstacleBB = obstacle.get_BoundingBox(null);
                if (obstacleBB == null) continue;

                // Check MEP elements
                foreach (BuiltInCategory cat in categories)
                {
                    FilteredElementCollector collector = new FilteredElementCollector(doc)
                        .OfCategory(cat)
                        .WhereElementIsNotElementType();

                    foreach (Element mep in collector)
                    {
                        BoundingBoxXYZ mepBB = mep.get_BoundingBox(null);
                        if (mepBB == null) continue;

                        if (BoundingBoxesIntersect(obstacleBB, mepBB))
                        {
                            clashCount++;
                            clashDetails.Add($"• {mep.Name} (ID: {mep.Id.Value}) clashes with {obstacle.Name}");
                        }
                    }
                }
            }

            // Show results
            string results = clashCount == 0
                ? "No clashes found!"
                : $"Found {clashCount} clash(es):\n\n" + string.Join("\n", clashDetails.GetRange(0, Math.Min(10, clashDetails.Count)));

            if (clashCount > 10)
                results += $"\n\n...and {clashCount - 10} more. Run Clash Report for full list.";

            _paneInstance?.Dispatcher.Invoke(() => _paneInstance.ShowResults(results));

            TaskDialog.Show("Clash Check", results);
        }

        private void RunClashReport(Document doc)
        {
            TaskDialog.Show("Clash Report",
                "Full clash report generation will export to CSV.\n\n" +
                "This feature is coming soon - for now use Clash Check for quick analysis.");
        }

        /// <summary>
        /// Creates a bypass around obstacles: 3 new segments + 4 elbows.
        /// Simple operation: bend the pipe up/over the obstacle, then back down.
        /// </summary>
        private void RunAvoidClashes(Document doc)
        {
            if (ClashAvoidancePane.SelectedObstacles.Count == 0)
            {
                TaskDialog.Show("Avoid Clashes", "Select obstacles first (Step 1).");
                return;
            }
            if (ClashAvoidancePane.SelectedMepElements.Count == 0)
            {
                TaskDialog.Show("Avoid Clashes", "Select MEP elements to reroute (Step 2).");
                return;
            }

            double clearanceMm = 150.0; // Gap between pipe and obstacle
            double insulationAllowanceMm = 25.0; // Extra clearance for insulation all around
            int bendAngle = ClashAvoidancePane.BendAngle; // 90 or 45
            int direction = ClashAvoidancePane.RerouteDirection; // 0=Top, 1=Bottom, 2=Side

            int successCount = 0;
            var log = new List<string>();

            using (var trans = new Transaction(doc, "Avoid Clashes"))
            {
                trans.Start();

                var mepIds = ClashAvoidancePane.SelectedMepElements.ToList();
                var obstacleIds = ClashAvoidancePane.SelectedObstacles.ToList();

                // Get obstacle bounding box for sorting
                BoundingBoxXYZ obstacleBBForSort = GetCombinedBoundingBox(doc, obstacleIds);

                // Sort pipes by their position relative to offset direction to maintain spatial order
                // This prevents bypasses from crossing each other
                var sortedMepIds = SortPipesByPosition(doc, mepIds, obstacleBBForSort, direction);

                int pipeIndex = 0; // Track index for staggering parallel pipes
                foreach (ElementId mepId in sortedMepIds)
                {
                    Element mep = doc.GetElement(mepId);
                    if (!(mep is MEPCurve mepCurve)) continue;

                    LocationCurve locCurve = mepCurve.Location as LocationCurve;
                    if (!(locCurve?.Curve is Line line)) continue;

                    // Get name BEFORE we delete the element
                    string mepName = mep.Name ?? $"ID:{mepId.Value}";

                    // Get pipe geometry
                    XYZ pipeStart = line.GetEndPoint(0);
                    XYZ pipeEnd = line.GetEndPoint(1);
                    XYZ pipeDir = line.Direction.Normalize();
                    double pipeLen = line.Length;
                    double radius = GetMepRadius(mepCurve);

                    // Check if element has insulation and get its thickness
                    double existingInsulationThickness = GetInsulationThickness(mepCurve);
                    bool hasInsulation = existingInsulationThickness > 0;

                    // Add insulation allowance (25mm) to clearance for both elements
                    double insulationClearance = (insulationAllowanceMm * 2) / 304.8; // 25mm on each side = 50mm total
                    double clearance = (clearanceMm / 304.8) + insulationClearance;

                    // Get combined obstacle bounding box
                    BoundingBoxXYZ obstacleBB = GetCombinedBoundingBox(doc, obstacleIds);
                    if (obstacleBB == null) continue;

                    // Calculate offset direction (perpendicular to both pipe and obstacle)
                    XYZ offsetDir = GetOffsetDirection(pipeDir, direction, obstacleBB);

                    // Calculate offset amount (how high/far to go over obstacle)
                    // Add stagger to offset so parallel pipes don't share the same horizontal plane
                    double baseOffset = CalculateOffset(mepCurve, obstacleBB, offsetDir, clearance, radius);
                    double offsetAmount = baseOffset + pipeIndex * (2 * radius + 50.0 / 304.8); // Stagger height by diameter + 50mm

                    // Calculate split points (where to place the elbows)
                    double split1Dist, split2Dist;
                    CalculateSplitPoints(pipeStart, pipeDir, pipeLen, obstacleBB, clearance, radius, bendAngle, offsetAmount, out split1Dist, out split2Dist);

                    // Minimum segment length for fitting
                    double minSeg = (2 * radius) + (50.0 / 304.8);

                    // Stagger offset for parallel pipes (each pipe gets different elbow positions)
                    // This prevents bypasses from overlapping when multiple parallel pipes are rerouted
                    double staggerAmount = pipeIndex * (4 * radius + 100.0 / 304.8); // ~diameter + 100mm per pipe
                    split1Dist -= staggerAmount;
                    split2Dist += staggerAmount;

                    // Clamp split points
                    split1Dist = Math.Max(minSeg, split1Dist);
                    split2Dist = Math.Min(pipeLen - minSeg, split2Dist);

                    if (split2Dist <= split1Dist + minSeg)
                    {
                        log.Add($"{mepName}: Not enough room for bypass");
                        continue;
                    }

                    // Calculate the 4 corner points of the bypass
                    XYZ p1, p2, p3, p4;
                    CalculateBypassPoints(pipeStart, pipeDir, offsetDir, split1Dist, split2Dist, offsetAmount, bendAngle, out p1, out p2, out p3, out p4);

                    // Create the bypass: 5 segments + 4 elbows (deletes original)
                    // If original has insulation, it will be copied to new segments
                    bool ok = CreateBypass(doc, mepCurve, pipeStart, pipeEnd, p1, p2, p3, p4, hasInsulation, log);

                    if (ok)
                    {
                        successCount++;
                        pipeIndex++; // Increment for next pipe's stagger
                        log.Add($"{mepName}: OK");
                    }
                    else
                    {
                        log.Add($"{mepName}: FAILED");
                    }
                }

                if (successCount > 0)
                    trans.Commit();
                else
                    trans.RollBack();
            }

            string msg = successCount == 0
                ? "No elements rerouted."
                : $"Rerouted {successCount} element(s) with {bendAngle}° bends.";

            if (log.Count > 0)
                msg += "\n\n" + string.Join("\n", log);

            _paneInstance?.Dispatcher.Invoke(() => _paneInstance.ShowResults(msg));
            TaskDialog.Show("Avoid Clashes", msg);
        }

        // ========== HELPER METHODS ==========

        /// <summary>
        /// Sorts pipes by their position relative to the offset direction.
        /// Pipes closer to the offset origin are processed first (less stagger).
        /// This maintains spatial order and prevents bypasses from crossing.
        /// </summary>
        private List<ElementId> SortPipesByPosition(Document doc, List<ElementId> mepIds, BoundingBoxXYZ obstacleBB, int direction)
        {
            if (obstacleBB == null || mepIds.Count <= 1)
                return mepIds;

            // Determine sort axis based on direction
            // Top/Bottom (0,1): sort by position perpendicular to Z in XY plane
            // Side (2): sort by Z position
            var pipePositions = new List<(ElementId id, double pos)>();

            foreach (var id in mepIds)
            {
                var el = doc.GetElement(id);
                if (!(el is MEPCurve mep)) continue;

                var loc = mep.Location as LocationCurve;
                if (loc?.Curve == null) continue;

                XYZ midPoint = (loc.Curve.GetEndPoint(0) + loc.Curve.GetEndPoint(1)) / 2;
                XYZ pipeDir = (loc.Curve.GetEndPoint(1) - loc.Curve.GetEndPoint(0)).Normalize();

                double sortValue;
                bool isVertical = Math.Abs(pipeDir.Z) > 0.9;

                if (isVertical)
                {
                    // Vertical pipes: sort by X or Y depending on obstacle orientation
                    double dx = obstacleBB.Max.X - obstacleBB.Min.X;
                    double dy = obstacleBB.Max.Y - obstacleBB.Min.Y;
                    sortValue = (dx >= dy) ? midPoint.Y : midPoint.X;
                }
                else
                {
                    // Horizontal pipes: sort by Z for top/bottom, or perpendicular for side
                    if (direction == 0 || direction == 1)
                        sortValue = midPoint.Z;
                    else
                    {
                        // Side: sort perpendicular to pipe direction in XY
                        XYZ perp = pipeDir.CrossProduct(XYZ.BasisZ);
                        sortValue = midPoint.DotProduct(perp);
                    }
                }

                pipePositions.Add((id, sortValue));
            }

            // Sort by position (ascending = closest to origin first)
            pipePositions.Sort((a, b) => a.pos.CompareTo(b.pos));

            return pipePositions.Select(p => p.id).ToList();
        }

        private double GetMepRadius(MEPCurve mep)
        {
            if (mep is Pipe p)
            {
                var d = p.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
                if (d != null) return d.AsDouble() / 2;
            }
            else if (mep is Duct d)
            {
                var h = d.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM);
                var w = d.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM);
                if (h != null && w != null) return Math.Max(h.AsDouble(), w.AsDouble()) / 2;
                var dia = d.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM);
                if (dia != null) return dia.AsDouble() / 2;
            }
            var bb = mep.get_BoundingBox(null);
            if (bb != null) return Math.Max(bb.Max.Z - bb.Min.Z, Math.Max(bb.Max.X - bb.Min.X, bb.Max.Y - bb.Min.Y)) / 2;
            return 50.0 / 304.8;
        }

        /// <summary>
        /// Gets the insulation thickness of an MEP element (in feet).
        /// Returns 0 if element has no insulation.
        /// </summary>
        private double GetInsulationThickness(MEPCurve mep)
        {
            try
            {
                var insulParam = mep.get_Parameter(BuiltInParameter.RBS_REFERENCE_INSULATION_THICKNESS);
                if (insulParam != null && insulParam.HasValue)
                    return insulParam.AsDouble();
            }
            catch { }
            return 0;
        }

        private BoundingBoxXYZ GetCombinedBoundingBox(Document doc, List<ElementId> ids)
        {
            BoundingBoxXYZ combined = null;
            foreach (var id in ids)
            {
                var el = doc.GetElement(id);
                var bb = el?.get_BoundingBox(null);
                if (bb == null) continue;
                if (combined == null)
                {
                    combined = new BoundingBoxXYZ { Min = bb.Min, Max = bb.Max };
                }
                else
                {
                    combined.Min = new XYZ(Math.Min(combined.Min.X, bb.Min.X), Math.Min(combined.Min.Y, bb.Min.Y), Math.Min(combined.Min.Z, bb.Min.Z));
                    combined.Max = new XYZ(Math.Max(combined.Max.X, bb.Max.X), Math.Max(combined.Max.Y, bb.Max.Y), Math.Max(combined.Max.Z, bb.Max.Z));
                }
            }
            return combined;
        }

        private XYZ GetOffsetDirection(XYZ pipeDir, int direction, BoundingBoxXYZ obstacleBB)
        {
            // Get obstacle's dominant axis (longest dimension)
            double dx = obstacleBB.Max.X - obstacleBB.Min.X;
            double dy = obstacleBB.Max.Y - obstacleBB.Min.Y;
            double dz = obstacleBB.Max.Z - obstacleBB.Min.Z;

            XYZ obstacleAxis;
            if (dx >= dy && dx >= dz)
                obstacleAxis = XYZ.BasisX;
            else if (dy >= dx && dy >= dz)
                obstacleAxis = XYZ.BasisY;
            else
                obstacleAxis = XYZ.BasisZ;

            // Check if pipe is vertical (parallel to Z axis)
            bool isVertical = Math.Abs(pipeDir.Z) > 0.9;

            if (isVertical)
            {
                // For vertical pipes, offset perpendicular to obstacle axis (in XY plane)
                if (Math.Abs(obstacleAxis.X) > 0.5)
                    return XYZ.BasisY; // Obstacle runs X, offset in Y
                else if (Math.Abs(obstacleAxis.Y) > 0.5)
                    return XYZ.BasisX; // Obstacle runs Y, offset in X
                else
                    return XYZ.BasisX; // Obstacle is vertical too, default to X
            }

            // For horizontal/sloped pipes
            if (direction == 0) // Top
            {
                XYZ horiz = pipeDir.CrossProduct(XYZ.BasisZ);
                if (horiz.IsZeroLength()) return XYZ.BasisX;
                XYZ up = pipeDir.CrossProduct(horiz);
                return up.Z < 0 ? up.Negate().Normalize() : up.Normalize();
            }
            if (direction == 1) // Bottom
            {
                XYZ horiz = pipeDir.CrossProduct(XYZ.BasisZ);
                if (horiz.IsZeroLength()) return XYZ.BasisX.Negate();
                XYZ down = pipeDir.CrossProduct(horiz);
                return down.Z > 0 ? down.Negate().Normalize() : down.Normalize();
            }
            // Side - offset perpendicular to both pipe and obstacle
            XYZ side = pipeDir.CrossProduct(obstacleAxis);
            if (side.IsZeroLength())
                side = pipeDir.CrossProduct(XYZ.BasisZ);
            if (side.IsZeroLength())
                return XYZ.BasisY;
            return side.Normalize();
        }

        private double CalculateOffset(MEPCurve mep, BoundingBoxXYZ obstacle, XYZ offsetDir, double clearance, double radius)
        {
            var mepBB = mep.get_BoundingBox(null);
            double offset;

            if (Math.Abs(offsetDir.Z) > 0.5)
            {
                // Vertical offset (for horizontal pipes going up/down)
                if (offsetDir.Z > 0)
                    offset = obstacle.Max.Z - mepBB.Min.Z + clearance + radius;
                else
                    offset = mepBB.Max.Z - obstacle.Min.Z + clearance + radius;
            }
            else if (Math.Abs(offsetDir.X) > 0.5)
            {
                // X-direction offset (for vertical pipes)
                if (offsetDir.X > 0)
                    offset = obstacle.Max.X - mepBB.Min.X + clearance + radius;
                else
                    offset = mepBB.Max.X - obstacle.Min.X + clearance + radius;
            }
            else if (Math.Abs(offsetDir.Y) > 0.5)
            {
                // Y-direction offset (for vertical pipes or side offset)
                if (offsetDir.Y > 0)
                    offset = obstacle.Max.Y - mepBB.Min.Y + clearance + radius;
                else
                    offset = mepBB.Max.Y - obstacle.Min.Y + clearance + radius;
            }
            else
            {
                // Fallback - use largest obstacle extent
                double extent = Math.Max(obstacle.Max.X - obstacle.Min.X,
                               Math.Max(obstacle.Max.Y - obstacle.Min.Y, obstacle.Max.Z - obstacle.Min.Z));
                offset = extent / 2 + clearance + radius;
            }

            // Minimum for fittings
            double minOffset = (4 * radius) + (100.0 / 304.8);
            return Math.Max(offset, minOffset);
        }

        private void CalculateSplitPoints(XYZ start, XYZ dir, double pipeLen, BoundingBoxXYZ obstacle, double clearance, double radius, int angle, double offset, out double split1, out double split2)
        {
            // Find where pipe enters/exits the obstacle zone
            double entry, exit;
            if (Math.Abs(dir.X) > 0.5)
            {
                entry = (obstacle.Min.X - start.X) / dir.X;
                exit = (obstacle.Max.X - start.X) / dir.X;
            }
            else if (Math.Abs(dir.Y) > 0.5)
            {
                entry = (obstacle.Min.Y - start.Y) / dir.Y;
                exit = (obstacle.Max.Y - start.Y) / dir.Y;
            }
            else if (Math.Abs(dir.Z) > 0.5)
            {
                // Vertical pipe - use Z coordinates
                entry = (obstacle.Min.Z - start.Z) / dir.Z;
                exit = (obstacle.Max.Z - start.Z) / dir.Z;
            }
            else
            {
                entry = pipeLen * 0.3;
                exit = pipeLen * 0.7;
            }
            if (entry > exit) { var t = entry; entry = exit; exit = t; }

            // Add margin for fitting and clearance
            double margin = clearance + radius;

            // For 45° bends, need extra horizontal distance
            double angleAdj = (angle == 45) ? offset : 0;

            split1 = entry - margin - angleAdj;
            split2 = exit + margin + angleAdj;
        }

        private void CalculateBypassPoints(XYZ start, XYZ pipeDir, XYZ offsetDir, double split1, double split2, double offset, int angle, out XYZ p1, out XYZ p2, out XYZ p3, out XYZ p4)
        {
            if (angle == 45)
            {
                // 45° diagonal: horizontal travel = vertical travel
                p1 = start + pipeDir * split1;
                p2 = p1 + pipeDir * offset + offsetDir * offset;
                p4 = start + pipeDir * split2;
                p3 = p4 - pipeDir * offset + offsetDir * offset;
            }
            else
            {
                // 90° straight up/down
                p1 = start + pipeDir * split1;
                p4 = start + pipeDir * split2;
                p2 = p1 + offsetDir * offset;
                p3 = p4 + offsetDir * offset;
            }
        }

        /// <summary>
        /// Creates the bypass: deletes original, creates 5 segments with 4 elbows.
        /// </summary>
        private bool CreateBypass(Document doc, MEPCurve original, XYZ pipeStart, XYZ pipeEnd, XYZ p1, XYZ p2, XYZ p3, XYZ p4, bool copyInsulation, List<string> log)
        {
            ElementId levelId = GetLevelId(doc, original);
            ElementId typeId = original.GetTypeId();

            if (original is Pipe pipe)
                return CreatePipeBypass(doc, pipe, pipeStart, pipeEnd, p1, p2, p3, p4, levelId, typeId, copyInsulation, log);
            if (original is Duct duct)
                return CreateDuctBypass(doc, duct, pipeStart, pipeEnd, p1, p2, p3, p4, levelId, typeId, copyInsulation, log);
            if (original is CableTray tray)
                return CreateCableTrayBypass(doc, tray, pipeStart, pipeEnd, p1, p2, p3, p4, levelId, typeId, log);

            return false;
        }

        private bool CreatePipeBypass(Document doc, Pipe original, XYZ start, XYZ end, XYZ p1, XYZ p2, XYZ p3, XYZ p4, ElementId levelId, ElementId typeId, bool copyInsulation, List<string> log)
        {
            var sysParam = original.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM);
            ElementId sysId = sysParam?.AsElementId() ?? ElementId.InvalidElementId;
            if (sysId == ElementId.InvalidElementId)
                sysId = new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).FirstElementId();

            // Create 5 segments
            Pipe seg1 = Pipe.Create(doc, sysId, typeId, levelId, start, p1);
            Pipe seg2 = Pipe.Create(doc, sysId, typeId, levelId, p1, p2);
            Pipe seg3 = Pipe.Create(doc, sysId, typeId, levelId, p2, p3);
            Pipe seg4 = Pipe.Create(doc, sysId, typeId, levelId, p3, p4);
            Pipe seg5 = Pipe.Create(doc, sysId, typeId, levelId, p4, end);

            CopyPipeSize(original, seg1);
            CopyPipeSize(original, seg2);
            CopyPipeSize(original, seg3);
            CopyPipeSize(original, seg4);
            CopyPipeSize(original, seg5);

            doc.Regenerate();

            // Create 4 elbows
            int elbows = 0;
            try { doc.Create.NewElbowFitting(GetConnectorAt(seg1, p1), GetConnectorAt(seg2, p1)); elbows++; } catch { }
            try { doc.Create.NewElbowFitting(GetConnectorAt(seg2, p2), GetConnectorAt(seg3, p2)); elbows++; } catch { }
            try { doc.Create.NewElbowFitting(GetConnectorAt(seg3, p3), GetConnectorAt(seg4, p3)); elbows++; } catch { }
            try { doc.Create.NewElbowFitting(GetConnectorAt(seg4, p4), GetConnectorAt(seg5, p4)); elbows++; } catch { }

            log.Add($"Elbows: {elbows}/4");

            // Copy insulation if original had it
            if (copyInsulation)
            {
                try { CopyPipeInsulation(doc, original, new List<ElementId> { seg1.Id, seg2.Id, seg3.Id, seg4.Id, seg5.Id }); }
                catch { }
            }

            doc.Delete(original.Id);
            return elbows >= 2;
        }

        private bool CreateDuctBypass(Document doc, Duct original, XYZ start, XYZ end, XYZ p1, XYZ p2, XYZ p3, XYZ p4, ElementId levelId, ElementId typeId, bool copyInsulation, List<string> log)
        {
            var sysParam = original.get_Parameter(BuiltInParameter.RBS_DUCT_SYSTEM_TYPE_PARAM);
            ElementId sysId = sysParam?.AsElementId() ?? ElementId.InvalidElementId;
            if (sysId == ElementId.InvalidElementId)
                sysId = new FilteredElementCollector(doc).OfClass(typeof(MechanicalSystemType)).FirstElementId();

            Duct seg1 = Duct.Create(doc, sysId, typeId, levelId, start, p1);
            Duct seg2 = Duct.Create(doc, sysId, typeId, levelId, p1, p2);
            Duct seg3 = Duct.Create(doc, sysId, typeId, levelId, p2, p3);
            Duct seg4 = Duct.Create(doc, sysId, typeId, levelId, p3, p4);
            Duct seg5 = Duct.Create(doc, sysId, typeId, levelId, p4, end);

            CopyDuctSize(original, seg1);
            CopyDuctSize(original, seg2);
            CopyDuctSize(original, seg3);
            CopyDuctSize(original, seg4);
            CopyDuctSize(original, seg5);

            doc.Regenerate();

            int elbows = 0;
            try { doc.Create.NewElbowFitting(GetConnectorAt(seg1, p1), GetConnectorAt(seg2, p1)); elbows++; } catch { }
            try { doc.Create.NewElbowFitting(GetConnectorAt(seg2, p2), GetConnectorAt(seg3, p2)); elbows++; } catch { }
            try { doc.Create.NewElbowFitting(GetConnectorAt(seg3, p3), GetConnectorAt(seg4, p3)); elbows++; } catch { }
            try { doc.Create.NewElbowFitting(GetConnectorAt(seg4, p4), GetConnectorAt(seg5, p4)); elbows++; } catch { }

            log.Add($"Elbows: {elbows}/4");

            // Copy insulation if original had it
            if (copyInsulation)
            {
                try { CopyDuctInsulation(doc, original, new List<ElementId> { seg1.Id, seg2.Id, seg3.Id, seg4.Id, seg5.Id }); }
                catch { }
            }

            doc.Delete(original.Id);
            return elbows >= 2;
        }

        private bool CreateCableTrayBypass(Document doc, CableTray original, XYZ start, XYZ end, XYZ p1, XYZ p2, XYZ p3, XYZ p4, ElementId levelId, ElementId typeId, List<string> log)
        {
            CableTray seg1 = CableTray.Create(doc, typeId, start, p1, levelId);
            CableTray seg2 = CableTray.Create(doc, typeId, p1, p2, levelId);
            CableTray seg3 = CableTray.Create(doc, typeId, p2, p3, levelId);
            CableTray seg4 = CableTray.Create(doc, typeId, p3, p4, levelId);
            CableTray seg5 = CableTray.Create(doc, typeId, p4, end, levelId);

            CopyCableTraySize(original, seg1);
            CopyCableTraySize(original, seg2);
            CopyCableTraySize(original, seg3);
            CopyCableTraySize(original, seg4);
            CopyCableTraySize(original, seg5);

            doc.Regenerate();

            int elbows = 0;
            try { doc.Create.NewElbowFitting(GetConnectorAt(seg1, p1), GetConnectorAt(seg2, p1)); elbows++; } catch { }
            try { doc.Create.NewElbowFitting(GetConnectorAt(seg2, p2), GetConnectorAt(seg3, p2)); elbows++; } catch { }
            try { doc.Create.NewElbowFitting(GetConnectorAt(seg3, p3), GetConnectorAt(seg4, p3)); elbows++; } catch { }
            try { doc.Create.NewElbowFitting(GetConnectorAt(seg4, p4), GetConnectorAt(seg5, p4)); elbows++; } catch { }

            log.Add($"Elbows: {elbows}/4");

            doc.Delete(original.Id);
            return elbows >= 2;
        }

        private Connector GetConnectorAt(MEPCurve curve, XYZ point)
        {
            Connector closest = null;
            double minDist = double.MaxValue;
            foreach (Connector c in curve.ConnectorManager.Connectors)
            {
                if (c.ConnectorType != ConnectorType.End) continue;
                double dist = c.Origin.DistanceTo(point);
                if (dist < minDist) { minDist = dist; closest = c; }
            }
            return closest;
        }

        private ElementId GetLevelId(Document doc, Element element)
        {
            if (element.LevelId != ElementId.InvalidElementId)
                return element.LevelId;

            Parameter refLevel = element.get_Parameter(BuiltInParameter.RBS_START_LEVEL_PARAM);
            if (refLevel != null && refLevel.AsElementId() != ElementId.InvalidElementId)
                return refLevel.AsElementId();

            var level = new FilteredElementCollector(doc).OfClass(typeof(Level)).FirstOrDefault() as Level;
            return level?.Id ?? ElementId.InvalidElementId;
        }

        private void CopyDuctSize(Duct source, Duct target)
        {
            try
            {
                var diamParam = source.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM);
                if (diamParam != null && diamParam.HasValue)
                    target.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM)?.Set(diamParam.AsDouble());

                var widthParam = source.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM);
                var heightParam = source.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM);
                if (widthParam != null && widthParam.HasValue)
                    target.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM)?.Set(widthParam.AsDouble());
                if (heightParam != null && heightParam.HasValue)
                    target.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM)?.Set(heightParam.AsDouble());
            }
            catch { }
        }

        private void CopyPipeSize(Pipe source, Pipe target)
        {
            try
            {
                var diamParam = source.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
                if (diamParam != null && diamParam.HasValue)
                    target.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM)?.Set(diamParam.AsDouble());
            }
            catch { }
        }

        private void CopyCableTraySize(CableTray source, CableTray target)
        {
            try
            {
                var widthParam = source.get_Parameter(BuiltInParameter.RBS_CABLETRAY_WIDTH_PARAM);
                var heightParam = source.get_Parameter(BuiltInParameter.RBS_CABLETRAY_HEIGHT_PARAM);
                if (widthParam != null && widthParam.HasValue)
                    target.get_Parameter(BuiltInParameter.RBS_CABLETRAY_WIDTH_PARAM)?.Set(widthParam.AsDouble());
                if (heightParam != null && heightParam.HasValue)
                    target.get_Parameter(BuiltInParameter.RBS_CABLETRAY_HEIGHT_PARAM)?.Set(heightParam.AsDouble());
            }
            catch { }
        }

        /// <summary>
        /// Copies pipe insulation from source pipe to target elements (NikolaiB's approach).
        /// </summary>
        private void CopyPipeInsulation(Document doc, Pipe source, List<ElementId> targetIds)
        {
            var insulParam = source.get_Parameter(BuiltInParameter.RBS_REFERENCE_INSULATION_TYPE);
            if (insulParam == null || !insulParam.HasValue) return;

            // Find insulation on source pipe
            var insulationCollector = new FilteredElementCollector(doc)
                .OfClass(typeof(PipeInsulation));

            PipeInsulation sourceInsulation = null;
            foreach (PipeInsulation pi in insulationCollector)
            {
                if (pi.HostElementId == source.Id)
                {
                    sourceInsulation = pi;
                    break;
                }
            }

            if (sourceInsulation == null) return;

            ElementId insulTypeId = sourceInsulation.GetTypeId();
            double thickness = source.get_Parameter(BuiltInParameter.RBS_REFERENCE_INSULATION_THICKNESS).AsDouble();

            foreach (ElementId targetId in targetIds)
            {
                try { PipeInsulation.Create(doc, targetId, insulTypeId, thickness); } catch { }
            }
        }

        /// <summary>
        /// Copies duct insulation and lining from source duct to target elements (NikolaiB's approach).
        /// </summary>
        private void CopyDuctInsulation(Document doc, Duct source, List<ElementId> targetIds)
        {
            // Copy insulation
            var insulParam = source.get_Parameter(BuiltInParameter.RBS_REFERENCE_INSULATION_TYPE);
            if (insulParam != null && insulParam.HasValue)
            {
                var insulationCollector = new FilteredElementCollector(doc).OfClass(typeof(DuctInsulation));
                DuctInsulation sourceInsulation = null;
                foreach (DuctInsulation di in insulationCollector)
                {
                    if (di.HostElementId == source.Id)
                    {
                        sourceInsulation = di;
                        break;
                    }
                }

                if (sourceInsulation != null)
                {
                    ElementId insulTypeId = sourceInsulation.GetTypeId();
                    double thickness = source.get_Parameter(BuiltInParameter.RBS_REFERENCE_INSULATION_THICKNESS).AsDouble();

                    foreach (ElementId targetId in targetIds)
                    {
                        try { DuctInsulation.Create(doc, targetId, insulTypeId, thickness); } catch { }
                    }
                }
            }

            // Copy lining
            var liningParam = source.get_Parameter(BuiltInParameter.RBS_REFERENCE_LINING_TYPE);
            if (liningParam != null && liningParam.HasValue)
            {
                var liningCollector = new FilteredElementCollector(doc).OfClass(typeof(DuctLining));
                DuctLining sourceLining = null;
                foreach (DuctLining dl in liningCollector)
                {
                    if (dl.HostElementId == source.Id)
                    {
                        sourceLining = dl;
                        break;
                    }
                }

                if (sourceLining != null)
                {
                    ElementId liningTypeId = sourceLining.GetTypeId();
                    double thickness = source.get_Parameter(BuiltInParameter.RBS_REFERENCE_LINING_THICKNESS).AsDouble();

                    foreach (ElementId targetId in targetIds)
                    {
                        try { DuctLining.Create(doc, targetId, liningTypeId, thickness); } catch { }
                    }
                }
            }
        }

        /// <summary>
        /// Check if two bounding boxes intersect.
        /// </summary>
        private bool BoundingBoxesIntersect(BoundingBoxXYZ bb1, BoundingBoxXYZ bb2)
        {
            return bb1.Min.X <= bb2.Max.X && bb1.Max.X >= bb2.Min.X &&
                   bb1.Min.Y <= bb2.Max.Y && bb1.Max.Y >= bb2.Min.Y &&
                   bb1.Min.Z <= bb2.Max.Z && bb1.Max.Z >= bb2.Min.Z;
        }

        public string GetName()
        {
            return "Clash Avoidance Event Handler";
        }
    }
}
