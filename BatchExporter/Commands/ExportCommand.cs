using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BatchExporter.UI;

namespace BatchExporter.Commands
{
    /// <summary>
    /// Main export command - opens the batch export dialog
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class ExportCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                var uiApp = commandData.Application;
                var uiDoc = uiApp.ActiveUIDocument;

                if (uiDoc == null)
                {
                    TaskDialog.Show("Batch Exporter", "Please open a document first.");
                    return Result.Cancelled;
                }

                var doc = uiDoc.Document;

                // Create and show the main export window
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
                TaskDialog.Show("Batch Exporter Error",
                    $"An error occurred:\n\n{ex.Message}\n\n{ex.StackTrace}");
                return Result.Failed;
            }
        }
    }

    /// <summary>
    /// Settings command - opens settings dialog
    /// </summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class SettingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                var settingsWindow = new SettingsWindow();

                var revitHandle = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                var interopHelper = new System.Windows.Interop.WindowInteropHelper(settingsWindow)
                {
                    Owner = revitHandle
                };

                settingsWindow.ShowDialog();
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
