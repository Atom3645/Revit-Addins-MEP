using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using NineE.ModellingToolkit.Core.Selection;

namespace NineE.ModellingToolkit.Commands.General
{
    /// <summary>
    /// Flip Multiple Command: Flips the work plane of multiple selected elements at once.
    /// Great for outlets, lights, air terminals, and other hosted families.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class FlipMultipleCommand : BaseCommand
    {
        protected override string CommandName => "Flip Multiple";

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            // Get current selection or prompt for selection
            var selectedElements = SelectionUtils.GetSelectedElements<FamilyInstance>(UIDoc);

            if (selectedElements.Count == 0)
            {
                // Prompt user to select elements
                var elements = SelectionUtils.PickElements(
                    UIDoc,
                    "Select elements to flip (lights, outlets, air terminals, etc.)",
                    new FlippableElementFilter());

                selectedElements = elements.OfType<FamilyInstance>().ToList();
            }

            if (selectedElements.Count == 0)
            {
                ShowInfo("No elements selected. Select hosted elements (lights, outlets, air terminals) to flip.");
                return Result.Cancelled;
            }

            // Filter to only flippable elements
            var flippableElements = selectedElements
                .Where(CanFlip)
                .ToList();

            if (flippableElements.Count == 0)
            {
                ShowError("None of the selected elements can be flipped.\n\n" +
                          "Select face-hosted elements like lights, outlets, or air terminals.");
                return Result.Failed;
            }

            // Flip the elements
            int flippedCount = 0;
            int failedCount = 0;

            using (Transaction trans = new Transaction(Doc, "Flip Multiple Elements"))
            {
                trans.Start();

                foreach (var fi in flippableElements)
                {
                    try
                    {
                        if (TryFlipElement(fi))
                        {
                            flippedCount++;
                        }
                        else
                        {
                            failedCount++;
                        }
                    }
                    catch
                    {
                        failedCount++;
                    }
                }

                trans.Commit();
            }

            // Report results
            string message = $"Flipped {flippedCount} element(s).";
            if (failedCount > 0)
            {
                message += $"\n{failedCount} element(s) could not be flipped.";
            }

            ShowInfo(message);
            return Result.Succeeded;
        }

        /// <summary>
        /// Checks if an element can be flipped.
        /// </summary>
        private bool CanFlip(FamilyInstance fi)
        {
            if (fi == null) return false;

            // Check if it's face-hosted
            if (fi.Host != null) return true;

            // Check if it has flip facing/hand
            return fi.CanFlipFacing || fi.CanFlipHand;
        }

        /// <summary>
        /// Attempts to flip an element.
        /// </summary>
        private bool TryFlipElement(FamilyInstance fi)
        {
            // Try flip facing first (most common for face-hosted)
            if (fi.CanFlipFacing)
            {
                fi.flipFacing();
                return true;
            }

            // Try flip hand
            if (fi.CanFlipHand)
            {
                fi.flipHand();
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Selection filter for elements that can be flipped.
    /// </summary>
    public class FlippableElementFilter : Autodesk.Revit.UI.Selection.ISelectionFilter
    {
        private static readonly HashSet<long> FlippableCategories = new HashSet<long>
        {
            (long)BuiltInCategory.OST_LightingFixtures,
            (long)BuiltInCategory.OST_ElectricalFixtures,
            (long)BuiltInCategory.OST_ElectricalEquipment,
            (long)BuiltInCategory.OST_DuctTerminal,
            (long)BuiltInCategory.OST_Sprinklers,
            (long)BuiltInCategory.OST_FireAlarmDevices,
            (long)BuiltInCategory.OST_CommunicationDevices,
            (long)BuiltInCategory.OST_DataDevices,
            (long)BuiltInCategory.OST_SecurityDevices,
            (long)BuiltInCategory.OST_PlumbingFixtures,
            (long)BuiltInCategory.OST_GenericModel
        };

        public bool AllowElement(Element elem)
        {
            if (elem?.Category == null) return false;

            // Check category
            if (FlippableCategories.Contains(elem.Category.Id.Value))
            {
                return true;
            }

            // Also allow any face-hosted family instance
            if (elem is FamilyInstance fi && fi.Host != null)
            {
                return true;
            }

            return false;
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return true;
        }
    }

    /// <summary>
    /// About Command: Shows information about the 9E Modelling Toolkit.
    /// </summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class AboutCommand : BaseCommand
    {
        protected override string CommandName => "About";

        protected override Result ExecuteCommand(ExternalCommandData commandData)
        {
            // Get version info
            var assembly = Assembly.GetExecutingAssembly();
            var version = assembly.GetName().Version;
            var versionString = $"{version.Major}.{version.Minor}.{version.Build}";

            // Get Revit version
            string revitVersion = UIApp.Application.VersionNumber;

            // Build the about message
            string message = $@"9E Modelling Toolkit

Version: {versionString}
Revit Version: {revitVersion}

MEP Modelling Productivity Tools for Revit

FEATURES:
• Bloom - Extend duct/pipe from all connectors
• Elbow Commands - Quick directional elbows (Up/Down/Left/Right)
• Move Connect - Move and connect elements
• Move Connect Align - Move, connect, and align orientation
• Align 3D - Align elements in 3D space
• Branch Align - Align branch connections
• Disconnect - Disconnect element connections
• Delete System - Delete entire duct/pipe systems
• Split - Split ducts and pipes at a point
• Rotate Fitting - Rotate fittings 90° or 180°
• Flip Multiple - Flip multiple hosted elements

DEVELOPED BY:
9E Global Engineering Consultants LLC

For support, contact your BIM Manager.";

            TaskDialog dialog = new TaskDialog("About 9E Modelling Toolkit")
            {
                MainInstruction = "9E Modelling Toolkit",
                MainContent = message,
                MainIcon = TaskDialogIcon.TaskDialogIconInformation,
                FooterText = "© 2024-2026 9E Global Engineering Consultants LLC. All rights reserved."
            };

            dialog.Show();

            return Result.Succeeded;
        }
    }
}
