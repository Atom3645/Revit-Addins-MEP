using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Autodesk.Revit.UI;
using NineE.ModellingToolkit.Core;

namespace NineE.ModellingToolkit.UI.Panes
{
    /// <summary>
    /// MEP Tools dockable pane - allows modeling while tools remain accessible.
    /// </summary>
    public partial class MepToolsPane : UserControl, IDockablePaneProvider
    {
        private static ExternalEvent _externalEvent;
        private static MepToolsEventHandler _eventHandler;
        public static string PendingCommand { get; set; }

        public MepToolsPane()
        {
            InitializeComponent();
            ApplyTheme(Settings.IsDarkMode);
            Settings.DarkModeChanged += (s, e) => Dispatcher.Invoke(() => ApplyTheme(Settings.IsDarkMode));
        }

        /// <summary>
        /// Applies dark or light theme.
        /// </summary>
        private void ApplyTheme(bool isDarkMode)
        {
            if (isDarkMode)
            {
                Resources["PanelBackground"] = new SolidColorBrush(Color.FromRgb(0x2D, 0x2D, 0x2D));
                Resources["ButtonBackground"] = new SolidColorBrush(Color.FromRgb(0x3C, 0x3C, 0x3C));
                Resources["ButtonBorder"] = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50));
                Resources["ButtonHover"] = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50));  // Grey hover
                Resources["ButtonPressed"] = new SolidColorBrush(Color.FromRgb(0x60, 0x60, 0x60)); // Lighter grey pressed
                Resources["AccentColor"] = new SolidColorBrush(Color.FromRgb(0xE0, 0x50, 0x50));
                Resources["TextPrimary"] = new SolidColorBrush(Color.FromRgb(0xE0, 0xE0, 0xE0));
                Resources["TextSecondary"] = new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0));
                Resources["SectionBorder"] = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50));
                Resources["TipBackground"] = new SolidColorBrush(Color.FromRgb(0x3A, 0x35, 0x28));
                Resources["TipBorder"] = new SolidColorBrush(Color.FromRgb(0x5A, 0x50, 0x38));
                Resources["HoverText"] = new SolidColorBrush(Colors.White); // White text on grey hover
                txtDarkModeIcon.Text = "🌙"; // Show crescent in dark mode (click to go light)
            }
            else
            {
                Resources["PanelBackground"] = new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF5));
                Resources["ButtonBackground"] = new SolidColorBrush(Color.FromRgb(0xFA, 0xFA, 0xFA));
                Resources["ButtonBorder"] = new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD));
                Resources["ButtonHover"] = new SolidColorBrush(Color.FromRgb(0xD8, 0xD8, 0xD8));  // Silver grey hover
                Resources["ButtonPressed"] = new SolidColorBrush(Color.FromRgb(0xC0, 0xC0, 0xC0)); // Darker grey pressed
                Resources["AccentColor"] = new SolidColorBrush(Color.FromRgb(0xA7, 0x1B, 0x2D));
                Resources["TextPrimary"] = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33));
                Resources["TextSecondary"] = new SolidColorBrush(Color.FromRgb(0x66, 0x66, 0x66));
                Resources["SectionBorder"] = new SolidColorBrush(Color.FromRgb(0xE0, 0xE0, 0xE0));
                Resources["TipBackground"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xF8, 0xE1));
                Resources["TipBorder"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xE0, 0x82));
                Resources["HoverText"] = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33)); // Dark text on light grey hover
                txtDarkModeIcon.Text = "☀️"; // Show sun in light mode (click to go dark)
            }
        }

        /// <summary>
        /// Dark mode icon button click.
        /// </summary>
        private void DarkMode_Click(object sender, RoutedEventArgs e)
        {
            Settings.ToggleDarkMode();
        }

        public static void Initialize()
        {
            _eventHandler = new MepToolsEventHandler();
            _externalEvent = ExternalEvent.Create(_eventHandler);
        }

        private void ExecuteCommand(string commandName)
        {
            if (_externalEvent == null)
            {
                MessageBox.Show("External event not initialized. Please restart Revit.",
                    "9E MEP Tools", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            PendingCommand = commandName;
            _externalEvent.Raise();
        }

        #region IDockablePaneProvider

        public void SetupDockablePane(DockablePaneProviderData data)
        {
            data.FrameworkElement = this;
            data.InitialState = new DockablePaneState { DockPosition = DockPosition.Right };
            this.MinWidth = 250;
            this.MinHeight = 400;
        }

        #endregion

        #region Button Click Handlers

        // Modelling
        private void Bloom_Click(object sender, RoutedEventArgs e) => ExecuteCommand("Bloom");

        // Elbows
        private void ElbowUp_Click(object sender, RoutedEventArgs e) => ExecuteCommand("ElbowUp");
        private void ElbowDown_Click(object sender, RoutedEventArgs e) => ExecuteCommand("ElbowDown");
        private void ElbowUp45_Click(object sender, RoutedEventArgs e) => ExecuteCommand("ElbowUp45");
        private void ElbowDown45_Click(object sender, RoutedEventArgs e) => ExecuteCommand("ElbowDown45");
        private void ElbowLeft_Click(object sender, RoutedEventArgs e) => ExecuteCommand("ElbowLeft");
        private void ElbowRight_Click(object sender, RoutedEventArgs e) => ExecuteCommand("ElbowRight");
        private void RotateFitting_Click(object sender, RoutedEventArgs e) => ExecuteCommand("RotateFitting");

        // Align
        private void Align3D_Click(object sender, RoutedEventArgs e) => ExecuteCommand("Align3D");
        private void BranchAlign_Click(object sender, RoutedEventArgs e) => ExecuteCommand("BranchAlign");

        // System
        private void Disconnect_Click(object sender, RoutedEventArgs e) => ExecuteCommand("Disconnect");
        private void RemoveSystem_Click(object sender, RoutedEventArgs e) => ExecuteCommand("RemoveSystem");

        // Ceiling
        private void CeilingAlign_Click(object sender, RoutedEventArgs e) => ExecuteCommand("CeilingAlign");

        #endregion
    }

    /// <summary>
    /// External event handler for MEP commands.
    /// </summary>
    public class MepToolsEventHandler : IExternalEventHandler
    {
        public void Execute(UIApplication app)
        {
            try
            {
                string command = MepToolsPane.PendingCommand;
                if (string.IsNullOrEmpty(command)) return;

                string commandIdName = GetCommandIdName(command);
                RevitCommandId commandId = RevitCommandId.LookupCommandId(commandIdName);

                if (commandId != null && app.CanPostCommand(commandId))
                {
                    app.PostCommand(commandId);
                }
                else
                {
                    TaskDialog.Show("9E MEP Tools", $"Command '{command}' not found. Please use ribbon buttons.");
                }
            }
            catch (Exception ex)
            {
                TaskDialog.Show("9E MEP Tools", "Error: " + ex.Message);
            }
        }

        private string GetCommandIdName(string commandName)
        {
            string tab = "9E MEP Tools";
            string panel = GetPanelName(commandName);
            return "CustomCtrl_%CustomCtrl_%" + tab + "%" + panel + "%" + commandName;
        }

        private string GetPanelName(string commandName)
        {
            switch (commandName)
            {
                case "Bloom": return "Modelling";
                case "ElbowUp":
                case "ElbowDown":
                case "ElbowUp45":
                case "ElbowDown45":
                case "ElbowLeft":
                case "ElbowRight":
                case "RotateFitting": return "Elbows";
                case "Align3D":
                case "BranchAlign": return "Align";
                case "Disconnect":
                case "RemoveSystem": return "System";
                case "CeilingAlign": return "Ceiling";
                default: return "Modelling";
            }
        }

        public string GetName() => "9E MEP Tools Event Handler";
    }
}
