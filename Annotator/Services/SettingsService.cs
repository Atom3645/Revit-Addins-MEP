using System;
using System.IO;
using Newtonsoft.Json;
using PipeAnnotator.Models;

namespace PipeAnnotator.Services
{
    /// <summary>
    /// Service for saving and loading user settings
    /// </summary>
    public static class SettingsService
    {
        private static readonly string SettingsFolder;
        private static readonly string SettingsFilePath;

        static SettingsService()
        {
            SettingsFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "9E Global", "PipeAnnotator");

            SettingsFilePath = Path.Combine(SettingsFolder, "settings.json");
        }

        /// <summary>
        /// Load settings from file, or return defaults if not found
        /// </summary>
        public static TaggingSettings LoadSettings()
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    var json = File.ReadAllText(SettingsFilePath);
                    var settings = JsonConvert.DeserializeObject<TaggingSettings>(json);
                    return settings ?? new TaggingSettings();
                }
            }
            catch
            {
                // Return defaults on error
            }

            return new TaggingSettings();
        }

        /// <summary>
        /// Save settings to file
        /// </summary>
        public static void SaveSettings(TaggingSettings settings)
        {
            try
            {
                if (!Directory.Exists(SettingsFolder))
                {
                    Directory.CreateDirectory(SettingsFolder);
                }

                var json = JsonConvert.SerializeObject(settings, Formatting.Indented);
                File.WriteAllText(SettingsFilePath, json);
            }
            catch
            {
                // Ignore save errors
            }
        }

        /// <summary>
        /// Get the log file path for tagging reports
        /// </summary>
        public static string GetLogFilePath()
        {
            var docsFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            return Path.Combine(docsFolder, "PipeAnnotator_log.txt");
        }

        /// <summary>
        /// Write a tagging report to the log file
        /// </summary>
        public static void WriteLog(string modelTitle, string viewName, TaggingResult result)
        {
            try
            {
                var logPath = GetLogFilePath();
                using (var writer = new StreamWriter(logPath, false))
                {
                    writer.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm}  Model: {modelTitle}");
                    writer.WriteLine($"View: {viewName}");
                    writer.WriteLine();
                    writer.WriteLine(result.GetSummary());
                    writer.WriteLine();
                    writer.WriteLine("=== LOG ===");
                    foreach (var line in result.Log)
                    {
                        writer.WriteLine(line);
                    }
                    if (result.Errors.Count > 0)
                    {
                        writer.WriteLine();
                        writer.WriteLine("=== ERRORS ===");
                        foreach (var error in result.Errors)
                        {
                            writer.WriteLine(error);
                        }
                    }
                }
            }
            catch
            {
                // Ignore write errors
            }
        }
    }
}
