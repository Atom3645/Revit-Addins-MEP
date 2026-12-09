using System.Windows;
using System.Windows.Controls;
using BatchExporter.Models;
using ModelPaperSize = BatchExporter.Models.PdfPaperSize;
using ModelDwgUnit = BatchExporter.Models.DwgUnit;
using ModelDwgVersion = BatchExporter.Models.DwgVersion;
using ModelImageResolution = BatchExporter.Models.ImageResolution;
using ModelNwcCoordinates = BatchExporter.Models.NwcCoordinates;

namespace BatchExporter.UI
{
    public partial class SettingsWindow : Window
    {
        private readonly ExportSettings _settings;

        public SettingsWindow() : this(ExportSettings.Load())
        {
        }

        public SettingsWindow(ExportSettings settings)
        {
            InitializeComponent();
            _settings = settings;
            LoadSettings();
        }

        private void LoadSettings()
        {
            // PDF Settings
            PdfRasterQuality.IsChecked = _settings.Pdf.RasterQuality;
            PdfColorMode.IsChecked = _settings.Pdf.ColorMode;
            PdfHideScopeBoxes.IsChecked = _settings.Pdf.HideScopeBoxes;
            PdfHideReferencePlanes.IsChecked = _settings.Pdf.HideReferencePlanes;
            PdfHideCropBoundaries.IsChecked = _settings.Pdf.HideCropBoundaries;
            SetComboByDpi(PdfDpi, _settings.Pdf.RasterDpi);
            SetComboByPaperSize(PdfPaperSize, _settings.Pdf.PaperSize);

            // DWG Settings
            SetComboByDwgVersion(DwgVersion, _settings.Dwg.DwgVersion);
            SetComboByDwgUnit(DwgUnit, _settings.Dwg.Unit);
            DwgSharedCoords.IsChecked = _settings.Dwg.SharedCoordinates;
            DwgMergeViews.IsChecked = _settings.Dwg.MergeViews;
            DwgSetupName.Text = _settings.Dwg.ExportSetupName ?? "";

            // IFC Settings
            SetComboByIfcVersion(IfcVersion, _settings.Ifc.IfcVersion);
            IfcBaseQuantities.IsChecked = _settings.Ifc.ExportBaseQuantities;
            IfcIncludeSpaces.IsChecked = _settings.Ifc.IncludeSpaces;
            IfcLinkedFiles.IsChecked = _settings.Ifc.ExportLinkedFiles;
            Ifc2DElements.IsChecked = _settings.Ifc.Export2DElements;
            IfcSitePlacement.SelectedIndex = _settings.Ifc.SitePlacement == "SharedCoordinates" ? 0 : 1;

            // NWC Settings
            NwcExportParts.IsChecked = _settings.Nwc.ExportParts;
            NwcExportRoomGeometry.IsChecked = _settings.Nwc.ExportRoomGeometry;
            NwcExportRoomAsAttribute.IsChecked = _settings.Nwc.ExportRoomAsAttribute;
            NwcExportLinks.IsChecked = _settings.Nwc.ExportLinks;
            NwcExportElementIds.IsChecked = _settings.Nwc.ExportElementIds;
            NwcDivideByLevels.IsChecked = _settings.Nwc.DivideFileIntoLevels;
            NwcCoordinates.SelectedIndex = _settings.Nwc.Coordinates == ModelNwcCoordinates.Shared ? 0 : 1;
            NwcFaceting.Value = _settings.Nwc.FacetingFactor;

            // Image Settings
            SetComboByPixelSize(ImagePixelSize, _settings.Image.PixelSize);
            SetComboByImageResolution(ImageResolution, _settings.Image.Resolution);
            JpegQuality.Value = _settings.Image.JpegQuality;
            ImageFitToPage.IsChecked = _settings.Image.FitToPage;
            ImageExportShadows.IsChecked = _settings.Image.ExportShadows;
        }

        private void SaveSettings()
        {
            // PDF Settings
            _settings.Pdf.RasterQuality = PdfRasterQuality.IsChecked == true;
            _settings.Pdf.ColorMode = PdfColorMode.IsChecked == true;
            _settings.Pdf.HideScopeBoxes = PdfHideScopeBoxes.IsChecked == true;
            _settings.Pdf.HideReferencePlanes = PdfHideReferencePlanes.IsChecked == true;
            _settings.Pdf.HideCropBoundaries = PdfHideCropBoundaries.IsChecked == true;
            _settings.Pdf.RasterDpi = GetDpiFromCombo(PdfDpi);
            _settings.Pdf.PaperSize = GetPaperSizeFromCombo(PdfPaperSize);

            // DWG Settings
            _settings.Dwg.DwgVersion = GetDwgVersionFromCombo(DwgVersion);
            _settings.Dwg.Unit = GetDwgUnitFromCombo(DwgUnit);
            _settings.Dwg.SharedCoordinates = DwgSharedCoords.IsChecked == true;
            _settings.Dwg.MergeViews = DwgMergeViews.IsChecked == true;
            _settings.Dwg.ExportSetupName = DwgSetupName.Text;

            // IFC Settings
            _settings.Ifc.IfcVersion = GetIfcVersionFromCombo(IfcVersion);
            _settings.Ifc.ExportBaseQuantities = IfcBaseQuantities.IsChecked == true;
            _settings.Ifc.IncludeSpaces = IfcIncludeSpaces.IsChecked == true;
            _settings.Ifc.ExportLinkedFiles = IfcLinkedFiles.IsChecked == true;
            _settings.Ifc.Export2DElements = Ifc2DElements.IsChecked == true;
            _settings.Ifc.SitePlacement = IfcSitePlacement.SelectedIndex == 0 ? "SharedCoordinates" : "SiteTransform";

            // NWC Settings
            _settings.Nwc.ExportParts = NwcExportParts.IsChecked == true;
            _settings.Nwc.ExportRoomGeometry = NwcExportRoomGeometry.IsChecked == true;
            _settings.Nwc.ExportRoomAsAttribute = NwcExportRoomAsAttribute.IsChecked == true;
            _settings.Nwc.ExportLinks = NwcExportLinks.IsChecked == true;
            _settings.Nwc.ExportElementIds = NwcExportElementIds.IsChecked == true;
            _settings.Nwc.DivideFileIntoLevels = NwcDivideByLevels.IsChecked == true;
            _settings.Nwc.Coordinates = NwcCoordinates.SelectedIndex == 0
                ? ModelNwcCoordinates.Shared
                : ModelNwcCoordinates.Project;
            _settings.Nwc.FacetingFactor = NwcFaceting.Value;

            // Image Settings
            _settings.Image.PixelSize = GetPixelSizeFromCombo(ImagePixelSize);
            _settings.Image.Resolution = GetImageResolutionFromCombo(ImageResolution);
            _settings.Image.JpegQuality = (int)JpegQuality.Value;
            _settings.Image.FitToPage = ImageFitToPage.IsChecked == true;
            _settings.Image.ExportShadows = ImageExportShadows.IsChecked == true;

            _settings.Save();
        }

        #region Helper methods for combo box mapping

        private void SetComboByDpi(ComboBox combo, int dpi)
        {
            if (dpi == 150) combo.SelectedIndex = 0;
            else if (dpi == 600) combo.SelectedIndex = 2;
            else combo.SelectedIndex = 1; // 300
        }

        private int GetDpiFromCombo(ComboBox combo)
        {
            if (combo.SelectedIndex == 0) return 150;
            if (combo.SelectedIndex == 2) return 600;
            return 300;
        }

        private void SetComboByPaperSize(ComboBox combo, ModelPaperSize size)
        {
            if (size == ModelPaperSize.A0) combo.SelectedIndex = 1;
            else if (size == ModelPaperSize.A1) combo.SelectedIndex = 2;
            else if (size == ModelPaperSize.A2) combo.SelectedIndex = 3;
            else if (size == ModelPaperSize.A3) combo.SelectedIndex = 4;
            else if (size == ModelPaperSize.A4) combo.SelectedIndex = 5;
            else combo.SelectedIndex = 0; // Auto
        }

        private ModelPaperSize GetPaperSizeFromCombo(ComboBox combo)
        {
            if (combo.SelectedIndex == 1) return ModelPaperSize.A0;
            if (combo.SelectedIndex == 2) return ModelPaperSize.A1;
            if (combo.SelectedIndex == 3) return ModelPaperSize.A2;
            if (combo.SelectedIndex == 4) return ModelPaperSize.A3;
            if (combo.SelectedIndex == 5) return ModelPaperSize.A4;
            return ModelPaperSize.Auto;
        }

        private void SetComboByDwgVersion(ComboBox combo, ModelDwgVersion version)
        {
            combo.SelectedIndex = (int)version;
        }

        private ModelDwgVersion GetDwgVersionFromCombo(ComboBox combo)
        {
            return (ModelDwgVersion)combo.SelectedIndex;
        }

        private void SetComboByDwgUnit(ComboBox combo, ModelDwgUnit unit)
        {
            if (unit == ModelDwgUnit.Millimeter) combo.SelectedIndex = 0;
            else if (unit == ModelDwgUnit.Centimeter) combo.SelectedIndex = 1;
            else if (unit == ModelDwgUnit.Meter) combo.SelectedIndex = 2;
            else if (unit == ModelDwgUnit.Inch) combo.SelectedIndex = 3;
            else if (unit == ModelDwgUnit.Foot) combo.SelectedIndex = 4;
            else combo.SelectedIndex = 0;
        }

        private ModelDwgUnit GetDwgUnitFromCombo(ComboBox combo)
        {
            if (combo.SelectedIndex == 0) return ModelDwgUnit.Millimeter;
            if (combo.SelectedIndex == 1) return ModelDwgUnit.Centimeter;
            if (combo.SelectedIndex == 2) return ModelDwgUnit.Meter;
            if (combo.SelectedIndex == 3) return ModelDwgUnit.Inch;
            if (combo.SelectedIndex == 4) return ModelDwgUnit.Foot;
            return ModelDwgUnit.Millimeter;
        }

        private void SetComboByIfcVersion(ComboBox combo, string version)
        {
            var v = version?.ToUpperInvariant() ?? "";
            if (v == "IFC2X3") combo.SelectedIndex = 0;
            else if (v == "IFC4RV") combo.SelectedIndex = 2;
            else combo.SelectedIndex = 1; // IFC4
        }

        private string GetIfcVersionFromCombo(ComboBox combo)
        {
            if (combo.SelectedIndex == 0) return "IFC2x3";
            if (combo.SelectedIndex == 2) return "IFC4RV";
            return "IFC4";
        }

        private void SetComboByPixelSize(ComboBox combo, int size)
        {
            if (size == 1024) combo.SelectedIndex = 0;
            else if (size == 2048) combo.SelectedIndex = 1;
            else if (size == 8192) combo.SelectedIndex = 3;
            else combo.SelectedIndex = 2; // 4096
        }

        private int GetPixelSizeFromCombo(ComboBox combo)
        {
            if (combo.SelectedIndex == 0) return 1024;
            if (combo.SelectedIndex == 1) return 2048;
            if (combo.SelectedIndex == 3) return 8192;
            return 4096;
        }

        private void SetComboByImageResolution(ComboBox combo, ModelImageResolution res)
        {
            if (res == ModelImageResolution.DPI_72) combo.SelectedIndex = 0;
            else if (res == ModelImageResolution.DPI_150) combo.SelectedIndex = 1;
            else if (res == ModelImageResolution.DPI_600) combo.SelectedIndex = 3;
            else combo.SelectedIndex = 2; // 300
        }

        private ModelImageResolution GetImageResolutionFromCombo(ComboBox combo)
        {
            if (combo.SelectedIndex == 0) return ModelImageResolution.DPI_72;
            if (combo.SelectedIndex == 1) return ModelImageResolution.DPI_150;
            if (combo.SelectedIndex == 3) return ModelImageResolution.DPI_600;
            return ModelImageResolution.DPI_300;
        }

        #endregion

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            SaveSettings();
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void ResetDefaults_Click(object sender, RoutedEventArgs e)
        {
            var result = MessageBox.Show(
                "Reset all settings to defaults?",
                "Reset Settings",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                var defaults = new ExportSettings();
                _settings.Pdf = defaults.Pdf;
                _settings.Dwg = defaults.Dwg;
                _settings.Dgn = defaults.Dgn;
                _settings.Dwf = defaults.Dwf;
                _settings.Nwc = defaults.Nwc;
                _settings.Ifc = defaults.Ifc;
                _settings.Image = defaults.Image;
                LoadSettings();
            }
        }
    }
}
