using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace PipeAnnotator.Models
{
    /// <summary>
    /// Enumeration for pipe system categories that can be tagged
    /// </summary>
    public enum PipeSystemCategory
    {
        FireProtection,
        WaterSupply,
        All
    }

    /// <summary>
    /// Leader style for pipe tags
    /// </summary>
    public enum LeaderStyle
    {
        None,           // No leader, tag at midpoint
        Straight,       // Horizontal leader only
        Elbow90,        // 90-degree elbow leader
        Elbow45         // 45-degree elbow leader (not commonly used)
    }

    /// <summary>
    /// Settings for pipe tagging operations
    /// </summary>
    public class TaggingSettings
    {
        // System identification keywords
        public List<string> FireProtectionKeywords { get; set; } = new List<string>
        {
            "fire protection", "sprinkler", "wet", "dry", "preaction", "deluge"
        };

        public List<string> WaterSupplyKeywords { get; set; } = new List<string>
        {
            "domestic", "dcw", "dhw", "cold water", "hot water", "potable", "water supply"
        };

        public List<string> ExcludeKeywords { get; set; } = new List<string>
        {
            "fire", "sprinkler", "sanitary", "drain", "vent", "chilled", "hydronic",
            "heating", "condens", "storm", "waste"
        };

        // General settings
        public double MinPipeLengthMm { get; set; } = 300.0;
        public bool SkipAlreadyTagged { get; set; } = true;
        public bool SkipRisers { get; set; } = true;
        public double RiserAngleThreshold { get; set; } = 0.95; // cos(~18°)

        // Fire Protection specific (no leaders)
        public double FireProtectionGapMm { get; set; } = 50.0; // Gap between pipe and tag

        // Water Supply specific (with leaders)
        public LeaderStyle WaterSupplyLeaderStyle { get; set; } = LeaderStyle.Elbow90;
        public double LeaderLengthMm { get; set; } = 750.0;
        public double MaxLeaderLengthMm { get; set; } = 1000.0;
        public double ClusterRadiusMm { get; set; } = 3500.0;
        public double GroupRadiusMm { get; set; } = 1500.0;
        public int MaxTagsPerStack { get; set; } = 6;
        public double StackGapMm { get; set; } = 100.0;
        public double LandingLengthPaperMm { get; set; } = 6.0;
        public double MarginPaperMm { get; set; } = 1.0;
        public double StaggerMm { get; set; } = 150.0;

        // Tag type to use (ElementId as long for serialization)
        public long? FireProtectionTagTypeId { get; set; }
        public long? WaterSupplyTagTypeId { get; set; }

        /// <summary>
        /// Convert mm to internal Revit units (feet)
        /// </summary>
        public static double MmToFeet(double mm) => mm / 304.8;

        /// <summary>
        /// Convert feet to mm
        /// </summary>
        public static double FeetToMm(double feet) => feet * 304.8;
    }

    /// <summary>
    /// Results from a tagging operation
    /// </summary>
    public class TaggingResult
    {
        public int TagsPlaced { get; set; }
        public int AlreadyTagged { get; set; }
        public int TooShort { get; set; }
        public int Risers { get; set; }
        public int OtherSystem { get; set; }
        public int Skipped { get; set; }
        public int Failed { get; set; }
        public int ClashingGroups { get; set; }
        public int TotalGroups { get; set; }
        public List<string> Log { get; set; } = new List<string>();
        public List<string> Errors { get; set; } = new List<string>();
        public TimeSpan Duration { get; set; }

        public string GetSummary()
        {
            var lines = new List<string>
            {
                $"Tags placed: {TagsPlaced}",
                $"Already tagged: {AlreadyTagged}",
                $"Too short (<{300}mm): {TooShort}",
                $"Risers skipped: {Risers}",
                $"Other systems: {OtherSystem}",
                $"No valid position: {Skipped}",
                $"Failed: {Failed}",
                "",
                $"Duration: {Duration.TotalSeconds:F1}s"
            };

            if (ClashingGroups > 0)
            {
                lines.Insert(6, $"Groups with clashes: {ClashingGroups}");
            }

            return string.Join(Environment.NewLine, lines);
        }
    }
}
