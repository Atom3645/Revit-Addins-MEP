using System;
using Autodesk.Revit.UI;
using Autodesk.Revit.DB;
using NineE.ModellingToolkit.UI.Panes;

namespace NineE.ModellingToolkit.App
{
    /// <summary>
    /// Main entry point for the 9E Modelling Toolkit Revit add-in.
    /// Implements IExternalApplication to initialize the ribbon and register commands.
    /// </summary>
    public class Application : IExternalApplication
    {
        /// <summary>
        /// The application instance for static access where needed.
        /// </summary>
        public static Application Instance { get; private set; }

        /// <summary>
        /// The Revit UIControlledApplication for accessing Revit UI features.
        /// </summary>
        public UIControlledApplication UIControlledApp { get; private set; }

        // Dockable pane IDs - must be unique GUIDs
        public static readonly Guid MepToolsPaneId = new Guid("7E9F1A2B-3C4D-5E6F-7A8B-9C0D1E2F3A4B");
        public static readonly Guid ClashAvoidancePaneId = new Guid("8F0A2B3C-4D5E-6F7A-8B9C-0D1E2F3A4B5C");

        // Pane instances for updating UI
        private static MepToolsPane _mepToolsPane;
        private static ClashAvoidancePane _clashAvoidancePane;

        /// <summary>
        /// Called when Revit starts up. Initializes the add-in.
        /// </summary>
        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                Instance = this;
                UIControlledApp = application;

                // Initialize external events for the panes (before registering panes)
                MepToolsPane.Initialize();
                ClashAvoidancePane.Initialize();

                // Register dockable panes
                RegisterDockablePanes(application);

                // Build the ribbon UI
                RibbonBuilder.Build(application);

                // Register application-level events if needed
                RegisterEvents(application);

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("9E Modelling Toolkit - Error",
                    "Failed to initialize add-in:\n\n" + ex.Message + "\n\n" + ex.StackTrace);
                return Result.Failed;
            }
        }

        /// <summary>
        /// Called when Revit shuts down. Cleans up resources.
        /// </summary>
        public Result OnShutdown(UIControlledApplication application)
        {
            try
            {
                // Unregister events
                UnregisterEvents(application);

                return Result.Succeeded;
            }
            catch
            {
                return Result.Succeeded; // Don't fail shutdown
            }
        }

        /// <summary>
        /// Registers the dockable panes with Revit.
        /// </summary>
        private void RegisterDockablePanes(UIControlledApplication app)
        {
            // Create and register MEP Tools pane
            _mepToolsPane = new MepToolsPane();
            DockablePaneId mepPaneId = new DockablePaneId(MepToolsPaneId);

            if (!DockablePane.PaneIsRegistered(mepPaneId))
            {
                app.RegisterDockablePane(mepPaneId, "9E MEP Tools", _mepToolsPane);
            }

            // Create and register Clash Avoidance pane
            _clashAvoidancePane = new ClashAvoidancePane();
            DockablePaneId clashPaneId = new DockablePaneId(ClashAvoidancePaneId);

            if (!DockablePane.PaneIsRegistered(clashPaneId))
            {
                app.RegisterDockablePane(clashPaneId, "Clash Avoidance", _clashAvoidancePane);
            }

            // Set pane instance for event handler to update UI
            ClashAvoidanceEventHandler.SetPaneInstance(_clashAvoidancePane);
        }

        /// <summary>
        /// Shows or hides the MEP Tools dockable pane.
        /// </summary>
        public static void ToggleMepToolsPane(UIApplication uiApp)
        {
            DockablePaneId paneId = new DockablePaneId(MepToolsPaneId);
            DockablePane pane = uiApp.GetDockablePane(paneId);

            if (pane != null)
            {
                if (pane.IsShown())
                    pane.Hide();
                else
                    pane.Show();
            }
        }

        /// <summary>
        /// Shows or hides the Clash Avoidance dockable pane.
        /// </summary>
        public static void ToggleClashAvoidancePane(UIApplication uiApp)
        {
            DockablePaneId paneId = new DockablePaneId(ClashAvoidancePaneId);
            DockablePane pane = uiApp.GetDockablePane(paneId);

            if (pane != null)
            {
                if (pane.IsShown())
                    pane.Hide();
                else
                    pane.Show();
            }
        }

        /// <summary>
        /// Registers application-level events.
        /// </summary>
        private void RegisterEvents(UIControlledApplication app)
        {
            // Events can be registered here as needed
            // e.g., app.ControlledApplication.DocumentOpened += OnDocumentOpened;
        }

        /// <summary>
        /// Unregisters application-level events.
        /// </summary>
        private void UnregisterEvents(UIControlledApplication app)
        {
            // Unregister events registered in RegisterEvents
        }
    }
}
