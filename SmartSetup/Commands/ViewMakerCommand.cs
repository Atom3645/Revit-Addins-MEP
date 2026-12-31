using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using SmartSetup.UI;

namespace SmartSetup.Commands
{
    /// <summary>
    /// Command to open the View Maker dialog for batch creating views
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class ViewMakerCommand : IExternalCommand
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

                // Create and show the View Maker window
                var window = new ViewMakerWindow(doc);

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
}
