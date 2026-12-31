using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Autodesk.Revit.UI;

namespace NineE.ModellingToolkit.Core
{
    /// <summary>
    /// Manages keyboard shortcuts for the 9E MEP Modelling Suite.
    /// Shortcuts are stored in the user's Revit KeyboardShortcuts.xml file.
    /// </summary>
    public static class KeyboardShortcuts
    {
        // Default shortcut mappings (Ctrl+Shift+Key format)
        // Users can customize these in Revit's Keyboard Shortcuts dialog
        public static readonly Dictionary<string, string> DefaultShortcuts = new Dictionary<string, string>
        {
            // Modelling
            { "Bloom", "Ctrl+Shift+B" },
            { "Split", "Ctrl+Shift+X" },

            // Elbows
            { "ElbowUp", "Ctrl+Shift+U" },
            { "ElbowDown", "Ctrl+Shift+D" },
            { "ElbowDown45", "Ctrl+Shift+4" },
            { "ElbowLeft", "Ctrl+Shift+L" },
            { "ElbowRight", "Ctrl+Shift+R" },
            { "RotateFitting", "Ctrl+Shift+T" },

            // Connect
            { "MoveConnect", "Ctrl+Shift+M" },
            { "MoveConnectAlign", "Ctrl+Shift+A" },
            { "Align3D", "Ctrl+Shift+3" },
            { "BranchAlign", "Ctrl+Shift+G" },

            // System
            { "Disconnect", "Ctrl+Shift+I" },
            { "DeleteSystem", "Ctrl+Shift+Delete" },

            // Ceiling
            { "CeilingAlign", "Ctrl+Shift+C" },

            // Utilities
            { "FlipMultiple", "Ctrl+Shift+F" },

            // Panel toggles
            { "ShowMepToolsPane", "Ctrl+Shift+P" },
            { "ShowClashAvoidancePane", "Ctrl+Shift+K" },

            // Clash Avoidance
            { "AvoidClashes", "Ctrl+Shift+V" },
            { "ClashCheck", "Ctrl+Shift+H" },
            { "ClashReport", "Ctrl+Shift+J" }
        };

        /// <summary>
        /// Exports the default keyboard shortcuts to a file that users can import into Revit.
        /// </summary>
        public static void ExportDefaultShortcuts(string filePath)
        {
            var doc = new XDocument(
                new XDeclaration("1.0", "utf-8", null),
                new XElement("Shortcuts",
                    new XAttribute("SchemaVersion", "1")
                )
            );

            var root = doc.Root;

            foreach (var shortcut in DefaultShortcuts)
            {
                string commandId = GetCommandId(shortcut.Key);
                root.Add(new XElement("ShortcutItem",
                    new XAttribute("CommandId", commandId),
                    new XAttribute("Shortcuts", shortcut.Value)
                ));
            }

            doc.Save(filePath);
        }

        /// <summary>
        /// Gets the full Revit command ID for a command name.
        /// </summary>
        private static string GetCommandId(string commandName)
        {
            string panel = GetPanelName(commandName);
            return "CustomCtrl_%CustomCtrl_%9E MEP Tools%" + panel + "%" + commandName;
        }

        /// <summary>
        /// Maps command names to their panel names.
        /// </summary>
        private static string GetPanelName(string commandName)
        {
            switch (commandName)
            {
                case "Bloom":
                case "Split":
                    return "Modelling";
                case "ElbowUp":
                case "ElbowDown":
                case "ElbowDown45":
                case "ElbowLeft":
                case "ElbowRight":
                case "RotateFitting":
                    return "Elbows";
                case "MoveConnect":
                case "MoveConnectAlign":
                case "Align3D":
                case "BranchAlign":
                    return "Connect";
                case "Disconnect":
                case "DeleteSystem":
                    return "System";
                case "CeilingAlign":
                    return "Ceiling";
                case "FlipMultiple":
                    return "Utilities";
                case "ShowMepToolsPane":
                case "ShowClashAvoidancePane":
                    return "Panels";
                case "AvoidClashes":
                case "ClashCheck":
                case "ClashReport":
                    return "Clashes";
                default:
                    return "Modelling";
            }
        }

        /// <summary>
        /// Gets the shortcut string for a command, or empty if not defined.
        /// </summary>
        public static string GetShortcut(string commandName)
        {
            if (DefaultShortcuts.TryGetValue(commandName, out string shortcut))
            {
                return shortcut;
            }
            return string.Empty;
        }

        /// <summary>
        /// Gets a formatted tooltip that includes the keyboard shortcut.
        /// </summary>
        public static string GetTooltipWithShortcut(string baseTooltip, string commandName)
        {
            string shortcut = GetShortcut(commandName);
            if (!string.IsNullOrEmpty(shortcut))
            {
                return baseTooltip + "\n\nShortcut: " + shortcut;
            }
            return baseTooltip;
        }
    }
}
