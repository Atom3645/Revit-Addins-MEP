using System;
using System.IO;
using System.Windows.Forms;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using AppSettings = NineE.ModellingToolkit.Core.Settings;
using RevitTaskDialog = Autodesk.Revit.UI.TaskDialog;

namespace NineE.ModellingToolkit.Commands.General
{
    /// <summary>
    /// Command to toggle dark mode for the add-in UI.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class ToggleDarkModeCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                AppSettings.ToggleDarkMode();

                string mode = AppSettings.IsDarkMode ? "Dark" : "Light";
                RevitTaskDialog.Show("9E MEP Modelling Suite",
                    "Theme changed to " + mode + " Mode.\n\n" +
                    "The panel will update automatically.");

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }

    /// <summary>
    /// Command to export keyboard shortcuts to a file for import into Revit.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class ExportShortcutsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                using (SaveFileDialog dialog = new SaveFileDialog())
                {
                    dialog.Title = "Export Keyboard Shortcuts";
                    dialog.Filter = "XML Files (*.xml)|*.xml";
                    dialog.FileName = "9E_MEP_Suite_Shortcuts.xml";
                    dialog.DefaultExt = "xml";

                    if (dialog.ShowDialog() == DialogResult.OK)
                    {
                        AppSettings.ExportKeyboardShortcuts(dialog.FileName);

                        RevitTaskDialog td = new RevitTaskDialog("Keyboard Shortcuts Exported");
                        td.MainInstruction = "Shortcuts exported successfully!";
                        td.MainContent =
                            "To use these shortcuts in Revit:\n\n" +
                            "1. Go to View tab > User Interface > Keyboard Shortcuts\n" +
                            "2. Click 'Import...' button\n" +
                            "3. Select the exported file: " + Path.GetFileName(dialog.FileName) + "\n" +
                            "4. Click OK to apply\n\n" +
                            "Default shortcuts:\n" +
                            "• Ctrl+Shift+B = Bloom\n" +
                            "• Ctrl+Shift+P = Show/Hide Panel\n" +
                            "• Ctrl+Shift+U/D/L/R = Elbow directions\n" +
                            "• Ctrl+Shift+M = Move Connect\n" +
                            "• Ctrl+Shift+C = Ceiling Align\n" +
                            "• Ctrl+Shift+V = Avoid Clashes";
                        td.Show();
                    }
                }

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }

    /// <summary>
    /// Command to show settings and help information.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class SettingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                RevitTaskDialog td = new RevitTaskDialog("9E MEP Modelling Suite - Settings");
                td.TitleAutoPrefix = false;
                td.MainInstruction = "Settings & Help";

                string currentMode = AppSettings.IsDarkMode ? "Dark" : "Light";

                td.MainContent =
                    "Current Theme: " + currentMode + " Mode\n\n" +
                    "KEYBOARD SHORTCUTS\n" +
                    "─────────────────────────────\n" +
                    "Ctrl+Shift+P    Show/Hide Panel\n" +
                    "Ctrl+Shift+B    Bloom\n" +
                    "Ctrl+Shift+X    Split\n" +
                    "Ctrl+Shift+U    Elbow Up\n" +
                    "Ctrl+Shift+D    Elbow Down\n" +
                    "Ctrl+Shift+L    Elbow Left\n" +
                    "Ctrl+Shift+R    Elbow Right\n" +
                    "Ctrl+Shift+M    Move Connect\n" +
                    "Ctrl+Shift+C    Ceiling Align\n" +
                    "Ctrl+Shift+V    Avoid Clashes\n\n" +
                    "AUTO-LOAD TIP\n" +
                    "─────────────────────────────\n" +
                    "To stop Revit asking to load this add-in:\n" +
                    "Click 'Always Load' when prompted at startup.";

                td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Toggle Dark/Light Mode");
                td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Export Keyboard Shortcuts");
                td.CommonButtons = TaskDialogCommonButtons.Close;

                TaskDialogResult result = td.Show();

                if (result == TaskDialogResult.CommandLink1)
                {
                    AppSettings.ToggleDarkMode();
                    RevitTaskDialog.Show("Theme Changed",
                        "Switched to " + (AppSettings.IsDarkMode ? "Dark" : "Light") + " Mode.");
                }
                else if (result == TaskDialogResult.CommandLink2)
                {
                    // Trigger export shortcuts command
                    var exportCmd = new ExportShortcutsCommand();
                    exportCmd.Execute(commandData, ref message, elements);
                }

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
