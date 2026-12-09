using System;

namespace BatchExporter.Models
{
    /// <summary>
    /// Supported export formats
    /// </summary>
    [Flags]
    public enum ExportFormat
    {
        None = 0,
        PDF = 1,
        DWG = 2,
        DGN = 4,
        DWF = 8,
        NWC = 16,
        IFC = 32,
        PNG = 64,
        JPG = 128,
        TIFF = 256,

        // Convenience combinations
        AllImages = PNG | JPG | TIFF,
        AllCAD = DWG | DGN | DWF,
        All = PDF | DWG | DGN | DWF | NWC | IFC | PNG | JPG | TIFF
    }
}
