using System;
using System.IO;
using Newtonsoft.Json;

namespace BatchExporter.Models
{
    /// <summary>
    /// Export configuration settings - persisted to JSON
    /// </summary>
    public class ExportSettings
    {
        // General settings
        public string OutputFolder { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        public string NamingRule { get; set; } = "{SheetNumber} - {SheetName}";
        public ExportFormat SelectedFormats { get; set; } = ExportFormat.PDF;
        public bool CreateSubfolders { get; set; } = true;
        public bool OverwriteExisting { get; set; } = true;

        // PDF Settings
        public PdfSettings Pdf { get; set; } = new PdfSettings();

        // DWG Settings
        public DwgSettings Dwg { get; set; } = new DwgSettings();

        // DGN Settings
        public DgnSettings Dgn { get; set; } = new DgnSettings();

        // DWF Settings
        public DwfSettings Dwf { get; set; } = new DwfSettings();

        // NWC Settings
        public NwcSettings Nwc { get; set; } = new NwcSettings();

        // IFC Settings
        public IfcSettings Ifc { get; set; } = new IfcSettings();

        // Image Settings
        public ImageSettings Image { get; set; } = new ImageSettings();

        private static string SettingsFilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "BatchExporter",
            "settings.json");

        public void Save()
        {
            var directory = Path.GetDirectoryName(SettingsFilePath);
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonConvert.SerializeObject(this, Formatting.Indented);
            File.WriteAllText(SettingsFilePath, json);
        }

        public static ExportSettings Load()
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    var json = File.ReadAllText(SettingsFilePath);
                    return JsonConvert.DeserializeObject<ExportSettings>(json) ?? new ExportSettings();
                }
            }
            catch
            {
                // Return default settings on error
            }
            return new ExportSettings();
        }
    }

    public class PdfSettings
    {
        public bool CombineIntoSingleFile { get; set; } = false;
        public string CombinedFileName { get; set; } = "Combined_Export";
        public bool RasterQuality { get; set; } = true;
        public int RasterDpi { get; set; } = 300;
        public bool ColorMode { get; set; } = true; // true = color, false = grayscale
        public bool HideScopeBoxes { get; set; } = true;
        public bool HideReferencePlanes { get; set; } = true;
        public bool HideCropBoundaries { get; set; } = true;
        public bool HideUnreferencedViewTags { get; set; } = false;
        public PdfPaperSize PaperSize { get; set; } = PdfPaperSize.Auto;
    }

    public enum PdfPaperSize
    {
        Auto,
        A0, A1, A2, A3, A4,
        ANSI_A, ANSI_B, ANSI_C, ANSI_D, ANSI_E,
        ARCH_A, ARCH_B, ARCH_C, ARCH_D, ARCH_E
    }

    public class DwgSettings
    {
        public string ExportSetupName { get; set; } = ""; // Use Revit's saved setup
        public bool ExportRoomsAndAreas { get; set; } = false;
        public bool MergeViews { get; set; } = false;
        public bool ExportViewsOnSheetsAsXrefs { get; set; } = false; // Export views as external references
        public bool BindImagesAsOLE { get; set; } = false; // Embed raster images as OLE objects (SheetEX feature)
        public bool CleanPcpFiles { get; set; } = true; // Clean .pcp files after export
        public DwgVersion DwgVersion { get; set; } = DwgVersion.AutoCAD2018;
        public DwgUnit Unit { get; set; } = DwgUnit.Millimeter;
        public bool SharedCoordinates { get; set; } = false;
    }

    public enum DwgVersion
    {
        AutoCAD2007,
        AutoCAD2010,
        AutoCAD2013,
        AutoCAD2018
    }

    public enum DwgUnit
    {
        Foot,
        Inch,
        Meter,
        Centimeter,
        Millimeter
    }

    public class DgnSettings
    {
        public string ExportSetupName { get; set; } = "";
        public DgnVersion Version { get; set; } = DgnVersion.V8;
        public bool HideScopeBox { get; set; } = true;
    }

    public enum DgnVersion
    {
        V7,
        V8
    }

    public class DwfSettings
    {
        public bool ExportObjectData { get; set; } = true;
        public bool ExportRoomsAndAreas { get; set; } = true;
        public bool ExportAsDwfx { get; set; } = false; // Export as DWFx instead of DWF
        public bool MergeViews { get; set; } = false; // Merge multiple views into single file
        public DwfImageFormat ImageFormat { get; set; } = DwfImageFormat.Lossless;
        public DwfImageQuality ImageQuality { get; set; } = DwfImageQuality.High;
    }

    public enum DwfImageFormat
    {
        Lossless,
        Lossy
    }

    public enum DwfImageQuality
    {
        Low,
        Medium,
        High
    }

    public class NwcSettings
    {
        public bool ExportParts { get; set; } = false;
        public bool ExportRoomGeometry { get; set; } = false;
        public bool ExportRoomAsAttribute { get; set; } = true;
        public bool ExportLinks { get; set; } = false;
        public bool ExportElementIds { get; set; } = true;
        public bool ExportUrls { get; set; } = false;
        public bool DivideFileIntoLevels { get; set; } = false;
        public double FacetingFactor { get; set; } = 1.0;
        public NwcCoordinates Coordinates { get; set; } = NwcCoordinates.Shared;
    }

    public enum NwcCoordinates
    {
        Shared,
        Project
    }

    public class IfcSettings
    {
        public string IfcVersion { get; set; } = "IFC4"; // IFC2x3, IFC4, IFC4RV
        public bool ExportBaseQuantities { get; set; } = true;
        public bool ExportBoundingBox { get; set; } = false;
        public bool Export2DElements { get; set; } = false;
        public bool ExportLinkedFiles { get; set; } = false;
        public bool UseActiveViewGeometry { get; set; } = false;
        public bool ExportRoomsInView { get; set; } = false;
        public string SitePlacement { get; set; } = "SharedCoordinates"; // SharedCoordinates, SiteTransform
        public bool IncludeSpaces { get; set; } = true;
    }

    public class ImageSettings
    {
        public int PixelSize { get; set; } = 4096;
        public ImageFileType FileType { get; set; } = ImageFileType.PNG;
        public int JpegQuality { get; set; } = 90;
        public ImageResolution Resolution { get; set; } = ImageResolution.DPI_300;
        public bool FitToPage { get; set; } = false;
        public double ZoomPercentage { get; set; } = 100;
        public bool ExportShadows { get; set; } = true;
    }

    public enum ImageFileType
    {
        PNG,
        JPG,
        TIFF,
        BMP
    }

    public enum ImageResolution
    {
        DPI_72 = 72,
        DPI_150 = 150,
        DPI_300 = 300,
        DPI_600 = 600
    }
}
