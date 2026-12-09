using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace BatchExporter.Models
{
    /// <summary>
    /// Saved export profile containing all export settings
    /// </summary>
    public class ExportProfile
    {
        public string Name { get; set; }
        public DateTime CreatedDate { get; set; } = DateTime.Now;
        public DateTime LastUsedDate { get; set; } = DateTime.Now;

        // Format selections
        public ExportFormat SelectedFormats { get; set; } = ExportFormat.PDF;

        // Naming
        public string NamingRule { get; set; } = "{SheetNumber} - {SheetName}";

        // Output organization
        public OutputOrganization Organization { get; set; } = OutputOrganization.ByFormat;
        public string OutputFolder { get; set; }
        public bool OverwriteExisting { get; set; } = true;

        // PDF settings
        public PdfSettings Pdf { get; set; } = new PdfSettings();

        // DWG settings
        public DwgSettings Dwg { get; set; } = new DwgSettings();

        // DGN settings
        public DgnSettings Dgn { get; set; } = new DgnSettings();

        // DWF settings
        public DwfSettings Dwf { get; set; } = new DwfSettings();

        // NWC settings
        public NwcSettings Nwc { get; set; } = new NwcSettings();

        // IFC settings
        public IfcSettings Ifc { get; set; } = new IfcSettings();

        // Image settings
        public ImageSettings Image { get; set; } = new ImageSettings();
    }

    /// <summary>
    /// How to organize output files
    /// </summary>
    public enum OutputOrganization
    {
        Flat,           // All files in root folder
        ByFormat,       // Subfolders per format (PDF/, DWG/, etc.)
        BySheetSet,     // Subfolders per sheet set/discipline
        ByDate,         // Subfolders by date (2026-12-07/)
        ByRevision      // Subfolders by revision
    }

    /// <summary>
    /// Manager for saving/loading export profiles
    /// </summary>
    public class ProfileManager
    {
        private readonly string _profilesFolder;
        private Dictionary<string, ExportProfile> _profiles;

        public ProfileManager()
        {
            _profilesFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "BatchExporter", "Profiles");

            if (!Directory.Exists(_profilesFolder))
            {
                Directory.CreateDirectory(_profilesFolder);
            }

            LoadAllProfiles();
        }

        public IEnumerable<string> ProfileNames => _profiles.Keys;

        public ExportProfile GetProfile(string name)
        {
            if (_profiles.TryGetValue(name, out var profile))
            {
                return profile;
            }
            return null;
        }

        public void SaveProfile(ExportProfile profile)
        {
            profile.LastUsedDate = DateTime.Now;
            _profiles[profile.Name] = profile;

            var filePath = GetProfilePath(profile.Name);
            var json = JsonConvert.SerializeObject(profile, Formatting.Indented);
            File.WriteAllText(filePath, json);
        }

        public void DeleteProfile(string name)
        {
            if (_profiles.ContainsKey(name))
            {
                _profiles.Remove(name);
                var filePath = GetProfilePath(name);
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }
            }
        }

        public ExportProfile CreateFromSettings(string name, ExportSettings settings)
        {
            return new ExportProfile
            {
                Name = name,
                SelectedFormats = settings.SelectedFormats,
                NamingRule = settings.NamingRule,
                Organization = settings.CreateSubfolders ? OutputOrganization.ByFormat : OutputOrganization.Flat,
                OutputFolder = settings.OutputFolder,
                OverwriteExisting = settings.OverwriteExisting,
                Pdf = settings.Pdf,
                Dwg = settings.Dwg,
                Dgn = settings.Dgn,
                Dwf = settings.Dwf,
                Nwc = settings.Nwc,
                Ifc = settings.Ifc,
                Image = settings.Image
            };
        }

        public void ApplyToSettings(ExportProfile profile, ExportSettings settings)
        {
            settings.SelectedFormats = profile.SelectedFormats;
            settings.NamingRule = profile.NamingRule;
            settings.CreateSubfolders = profile.Organization == OutputOrganization.ByFormat;
            settings.OutputFolder = profile.OutputFolder ?? settings.OutputFolder;
            settings.OverwriteExisting = profile.OverwriteExisting;
            settings.Pdf = profile.Pdf ?? new PdfSettings();
            settings.Dwg = profile.Dwg ?? new DwgSettings();
            settings.Dgn = profile.Dgn ?? new DgnSettings();
            settings.Dwf = profile.Dwf ?? new DwfSettings();
            settings.Nwc = profile.Nwc ?? new NwcSettings();
            settings.Ifc = profile.Ifc ?? new IfcSettings();
            settings.Image = profile.Image ?? new ImageSettings();
        }

        private void LoadAllProfiles()
        {
            _profiles = new Dictionary<string, ExportProfile>();

            if (!Directory.Exists(_profilesFolder)) return;

            foreach (var file in Directory.GetFiles(_profilesFolder, "*.json"))
            {
                try
                {
                    var json = File.ReadAllText(file);
                    var profile = JsonConvert.DeserializeObject<ExportProfile>(json);
                    if (profile != null && !string.IsNullOrEmpty(profile.Name))
                    {
                        _profiles[profile.Name] = profile;
                    }
                }
                catch
                {
                    // Skip invalid profile files
                }
            }

            // Add default profiles if none exist
            if (_profiles.Count == 0)
            {
                CreateDefaultProfiles();
            }
        }

        private void CreateDefaultProfiles()
        {
            // PDF Only profile
            var pdfOnly = new ExportProfile
            {
                Name = "PDF Only - For Transmittal",
                SelectedFormats = ExportFormat.PDF,
                NamingRule = "{SheetNumber} - {SheetName}",
                Organization = OutputOrganization.Flat
            };
            pdfOnly.Pdf.CombineIntoSingleFile = false;
            SaveProfile(pdfOnly);

            // PDF + DWG profile
            var pdfDwg = new ExportProfile
            {
                Name = "PDF + DWG - Standard Issue",
                SelectedFormats = ExportFormat.PDF | ExportFormat.DWG,
                NamingRule = "{SheetNumber}_{SheetName}_{Revision}",
                Organization = OutputOrganization.ByFormat
            };
            SaveProfile(pdfDwg);

            // Combined PDF profile
            var combined = new ExportProfile
            {
                Name = "Combined PDF - Single Document",
                SelectedFormats = ExportFormat.PDF,
                NamingRule = "Project_Export_{Date}",
                Organization = OutputOrganization.Flat
            };
            combined.Pdf.CombineIntoSingleFile = true;
            combined.Pdf.CombinedFileName = "Combined_Sheets";
            SaveProfile(combined);

            // All formats profile
            var allFormats = new ExportProfile
            {
                Name = "All Formats - Full Export",
                SelectedFormats = ExportFormat.PDF | ExportFormat.DWG | ExportFormat.DWF | ExportFormat.NWC,
                NamingRule = "{SheetNumber}_{SheetName}",
                Organization = OutputOrganization.ByFormat
            };
            SaveProfile(allFormats);
        }

        private string GetProfilePath(string name)
        {
            // Sanitize filename
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }
            return Path.Combine(_profilesFolder, $"{name}.json");
        }
    }
}
