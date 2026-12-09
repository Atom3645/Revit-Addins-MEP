using System.Collections.Generic;
using System.IO;
using Autodesk.Revit.DB;
using BatchExporter.Models;
using RevitImageFileType = Autodesk.Revit.DB.ImageFileType;
using ModelImageFileType = BatchExporter.Models.ImageFileType;

namespace BatchExporter.Exporters
{
    /// <summary>
    /// Image export (PNG, JPG, TIFF, BMP)
    /// </summary>
    public class ImageExporter : BaseExporter
    {
        private readonly ModelImageFileType _imageType;

        public ImageExporter(ModelImageFileType imageType = ModelImageFileType.PNG)
        {
            _imageType = imageType;
        }

        public override ExportFormat Format
        {
            get
            {
                switch (_imageType)
                {
                    case ModelImageFileType.PNG: return ExportFormat.PNG;
                    case ModelImageFileType.JPG: return ExportFormat.JPG;
                    case ModelImageFileType.TIFF: return ExportFormat.TIFF;
                    default: return ExportFormat.PNG;
                }
            }
        }

        public override string FileExtension
        {
            get
            {
                switch (_imageType)
                {
                    case ModelImageFileType.PNG: return "png";
                    case ModelImageFileType.JPG: return "jpg";
                    case ModelImageFileType.TIFF: return "tif";
                    case ModelImageFileType.BMP: return "bmp";
                    default: return "png";
                }
            }
        }

        protected override void DoExport(Document doc, View view, string outputPath, ExportSettings settings)
        {
            var imageSettings = settings.Image;

            var options = new ImageExportOptions
            {
                ExportRange = ExportRange.SetOfViews,
                FilePath = outputPath,
                FitDirection = imageSettings.FitToPage
                    ? FitDirectionType.Horizontal
                    : FitDirectionType.Vertical,
                HLRandWFViewsFileType = MapImageFileType(_imageType),
                ImageResolution = MapResolution(imageSettings.Resolution),
                ShadowViewsFileType = MapImageFileType(_imageType),
                PixelSize = imageSettings.PixelSize,
                ZoomType = imageSettings.FitToPage
                    ? ZoomFitType.FitToPage
                    : ZoomFitType.Zoom,
                Zoom = (int)imageSettings.ZoomPercentage,
                ShouldCreateWebSite = false
            };

            options.SetViewsAndSheets(new List<ElementId> { view.Id });

            doc.ExportImage(options);
        }

        private RevitImageFileType MapImageFileType(ModelImageFileType type)
        {
            switch (type)
            {
                case ModelImageFileType.PNG: return RevitImageFileType.PNG;
                case ModelImageFileType.JPG: return RevitImageFileType.JPEGLossless;
                case ModelImageFileType.TIFF: return RevitImageFileType.TIFF;
                case ModelImageFileType.BMP: return RevitImageFileType.BMP;
                default: return RevitImageFileType.PNG;
            }
        }

        private Autodesk.Revit.DB.ImageResolution MapResolution(Models.ImageResolution resolution)
        {
            switch (resolution)
            {
                case Models.ImageResolution.DPI_72:
                    return Autodesk.Revit.DB.ImageResolution.DPI_72;
                case Models.ImageResolution.DPI_150:
                    return Autodesk.Revit.DB.ImageResolution.DPI_150;
                case Models.ImageResolution.DPI_300:
                    return Autodesk.Revit.DB.ImageResolution.DPI_300;
                case Models.ImageResolution.DPI_600:
                    return Autodesk.Revit.DB.ImageResolution.DPI_600;
                default:
                    return Autodesk.Revit.DB.ImageResolution.DPI_300;
            }
        }
    }
}
