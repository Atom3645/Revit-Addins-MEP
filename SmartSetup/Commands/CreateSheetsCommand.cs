using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using SmartSetup.UI;

namespace SmartSetup.Commands
{
    /// <summary>
    /// Main command - opens the batch sheet creation dialog
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class CreateSheetsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                var uiApp = commandData.Application;
                var uiDoc = uiApp.ActiveUIDocument;

                if (uiDoc == null)
                {
                    TaskDialog.Show("9E SmartSetup", "Please open a document first.");
                    return Result.Cancelled;
                }

                var doc = uiDoc.Document;

                // Create and show the main window
                var window = new MainWindow(doc);

                // Set the owner to Revit's main window for proper modal behavior
                var revitHandle = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                var interopHelper = new System.Windows.Interop.WindowInteropHelper(window)
                {
                    Owner = revitHandle
                };

                // Show as modal dialog
                bool? result = window.ShowDialog();

                if (result == true)
                {
                    return Result.Succeeded;
                }

                return Result.Cancelled;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                TaskDialog.Show("9E SmartSetup Error",
                    $"An error occurred:\n\n{ex.Message}\n\n{ex.StackTrace}");
                return Result.Failed;
            }
        }
    }

    /// <summary>
    /// Command to set/select a reference sheet for view alignment
    /// </summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class SetReferenceSheetCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                var uiApp = commandData.Application;
                var uiDoc = uiApp.ActiveUIDocument;

                if (uiDoc == null)
                {
                    TaskDialog.Show("9E SmartSetup", "Please open a document first.");
                    return Result.Cancelled;
                }

                var doc = uiDoc.Document;

                // Show reference sheet selection dialog
                var window = new ReferenceSheetDialog(doc);

                var revitHandle = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                var interopHelper = new System.Windows.Interop.WindowInteropHelper(window)
                {
                    Owner = revitHandle
                };

                window.ShowDialog();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }
}
