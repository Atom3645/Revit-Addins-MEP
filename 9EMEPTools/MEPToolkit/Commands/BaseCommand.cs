using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace NineE.ModellingToolkit.Commands
{
    /// <summary>
    /// Base class for all 9E Modelling Toolkit commands.
    /// Provides common functionality and error handling.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public abstract class BaseCommand : IExternalCommand
    {
        /// <summary>
        /// The active Revit document.
        /// </summary>
        protected Document Doc { get; private set; }

        /// <summary>
        /// The active UI document for selection and UI operations.
        /// </summary>
        protected UIDocument UIDoc { get; private set; }

        /// <summary>
        /// The active Revit application.
        /// </summary>
        protected UIApplication UIApp { get; private set; }

        /// <summary>
        /// The command name for display in messages.
        /// </summary>
        protected abstract string CommandName { get; }

        /// <summary>
        /// IExternalCommand.Execute implementation with error handling.
        /// </summary>
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                // Store references for use in derived classes
                UIApp = commandData.Application;
                UIDoc = UIApp.ActiveUIDocument;
                Doc = UIDoc?.Document;

                // Validate document is open
                if (Doc == null)
                {
                    ShowError("No document is open. Please open a Revit project first.");
                    return Result.Failed;
                }

                // Execute the command implementation
                return ExecuteCommand(commandData);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                // User cancelled the operation
                return Result.Cancelled;
            }
            catch (Exception ex)
            {
                // Log and show error
                message = ex.Message;
                ShowError($"An error occurred in {CommandName}:\n\n{ex.Message}");
                return Result.Failed;
            }
        }

        /// <summary>
        /// Override this method to implement command logic.
        /// </summary>
        protected abstract Result ExecuteCommand(ExternalCommandData commandData);

        /// <summary>
        /// Shows an error message dialog.
        /// </summary>
        protected void ShowError(string message)
        {
            TaskDialog.Show($"9E MEP Tools - {CommandName}", message);
        }

        /// <summary>
        /// Shows an info message dialog.
        /// </summary>
        protected void ShowInfo(string message)
        {
            TaskDialog.Show($"9E MEP Tools - {CommandName}", message);
        }

        /// <summary>
        /// Shows a warning message dialog.
        /// </summary>
        protected void ShowWarning(string message)
        {
            TaskDialog dialog = new TaskDialog($"9E MEP Tools - {CommandName}")
            {
                MainInstruction = "Warning",
                MainContent = message,
                MainIcon = TaskDialogIcon.TaskDialogIconWarning
            };
            dialog.Show();
        }

        /// <summary>
        /// Shows a confirmation dialog with Yes/No options.
        /// </summary>
        /// <returns>True if user clicked Yes, false otherwise.</returns>
        protected bool ShowConfirmation(string message, string instruction = "Confirm Action")
        {
            TaskDialog dialog = new TaskDialog($"9E MEP Tools - {CommandName}")
            {
                MainInstruction = instruction,
                MainContent = message,
                CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
                DefaultButton = TaskDialogResult.No
            };

            return dialog.Show() == TaskDialogResult.Yes;
        }

        /// <summary>
        /// Executes an action within a transaction.
        /// </summary>
        /// <param name="transactionName">Name of the transaction.</param>
        /// <param name="action">The action to execute.</param>
        /// <returns>True if successful, false if failed or rolled back.</returns>
        protected bool ExecuteInTransaction(string transactionName, Action action)
        {
            using (Transaction trans = new Transaction(Doc, transactionName))
            {
                trans.Start();

                try
                {
                    action();
                    trans.Commit();
                    return true;
                }
                catch (Exception ex)
                {
                    trans.RollBack();
                    ShowError($"Transaction failed: {ex.Message}");
                    return false;
                }
            }
        }

        /// <summary>
        /// Executes a function within a transaction and returns the result.
        /// </summary>
        protected T ExecuteInTransaction<T>(string transactionName, Func<T> func)
        {
            using (Transaction trans = new Transaction(Doc, transactionName))
            {
                trans.Start();

                try
                {
                    T result = func();
                    trans.Commit();
                    return result;
                }
                catch (Exception ex)
                {
                    trans.RollBack();
                    ShowError($"Transaction failed: {ex.Message}");
                    return default;
                }
            }
        }
    }
}
