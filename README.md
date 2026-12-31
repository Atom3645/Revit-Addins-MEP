# Revit Add-ins MEP

A collection of productivity add-ins for Autodesk Revit, focused on MEP (Mechanical, Electrical, Plumbing) workflows. Developed by **9E Global Engineering**.

## Add-ins Included

| Add-in | Description |
|--------|-------------|
| [BatchExporter](#batchexporter) | Batch export views/sheets to PDF, DWG, DGN, DWF, NWC, IFC, Images |
| [SmartSetup](#smartsetup) | Sheet creation from Excel + View Maker for batch creating views |
| [9E MEP Tools](#9e-mep-tools) | MEP modeling toolkit with clash avoidance |
| [Annotator](#annotator) | Automatic pipe annotation for fire protection & water supply |

---

## BatchExporter

Batch export multiple views and sheets to various formats with configurable naming rules and profiles.

### Features
- Export to **PDF, DWG, DGN, DWF, NWC, IFC, Images**
- Custom naming patterns with tokens
- Save/load export profiles
- Format-specific settings (paper size, scale, layers, etc.)
- ACC (Autodesk Construction Cloud) Excel Tracker integration

### Location
```
BatchExporter/
├── Commands/
├── Exporters/          # Format-specific exporters
├── Models/
├── Services/
├── UI/
├── AccTracker/         # ACC-Excel sync module
└── Installers/
```

---

## SmartSetup

Streamline sheet and view creation workflows with Excel integration.

### Features

#### Sheet Tools
- Import sheet lists from Excel
- Auto-match views to sheets by keywords
- Place views with alignment from reference sheet
- Batch create sheets

#### View Maker
- Create **floor plans, ceiling plans, structural plans, area plans** from levels
- Create **3D views** from scope boxes
- **Duplicate views** with options:
  - Duplicate
  - Duplicate with Detailing
  - Duplicate as Dependent
- **Excel export/import** for batch editing view lists
- Apply view templates and scope boxes

### Location
```
SmartSetup/
├── Commands/
├── Services/
├── UI/
│   ├── MainWindow.xaml         # Sheet creation
│   └── ViewMakerWindow.xaml    # View Maker
└── Installers/
```

---

## 9E MEP Tools

Comprehensive MEP modeling toolkit for efficient Revit workflows.

### ClashAvoidance
Automatic clash detection and avoidance for MEP elements.

### MEP Toolkit
- **Elbow Commands** - Quick elbow insertion (up/down/left/right, 45°/90°)
- **Move & Connect** - Move elements and auto-connect
- **3D Alignment** - Align MEP elements in 3D space
- **Ceiling Align** - Align elements to ceiling grid
- **Bloom** - Expand/contract element endpoints
- **System Tools** - MEP system management
- **Change Tracker** - Track model changes

### Location
```
9EMEPTools/
├── ClashAvoidance/
│   ├── AvoidClashesCommand.cs
│   └── Installers/
└── MEPToolkit/
    ├── Commands/
    │   ├── Clashes/
    │   ├── MEP/
    │   └── General/
    ├── UI/
    └── Installers/
        ├── 9E-MEP-Toolkit-Setup-v2026.12.14.exe
        └── 9E-MEP-Toolkit-v2026.12.14.zip
```

---

## Annotator

Automatic pipe annotation tool for fire protection and water supply systems.

### Features
- Tag **fire protection pipes** with system information
- Tag **water supply pipes** with sizing data
- Configurable tag placement and formatting
- Batch tagging across views

### Location
```
Annotator/
├── Commands/
│   ├── TagFireProtectionCommand.cs
│   └── TagWaterSupplyCommand.cs
├── Services/
├── UI/
└── Installers/
```

---

## Compatibility

| Revit Version | .NET Framework | Status |
|---------------|----------------|--------|
| 2025 | .NET 8 | ✅ Supported |
| 2026 | .NET 8 | ✅ Supported |
| 2027+ | .NET 10 | ✅ Supported |

All add-ins are built from a single codebase with multi-targeting.

---

## Installation

### Option 1: Use Installer (9E MEP Tools)
1. Download `9E-MEP-Toolkit-Setup-v2026.12.14.exe` from `9EMEPTools/MEPToolkit/Installers/`
2. Run the installer
3. Select your Revit version(s)
4. Restart Revit

### Option 2: Manual Installation
1. Build the add-in:
   ```bash
   dotnet build <AddIn>.csproj -c Release -p:RevitVersion=2025
   ```
2. Copy the output to:
   ```
   %AppData%\Autodesk\Revit\Addins\<version>\
   ```
3. Copy the `.addin` manifest file to the same location
4. Restart Revit

---

## Building from Source

### Prerequisites
- .NET 10 SDK (builds both .NET 8 and .NET 10 targets)
- Visual Studio 2022 or VS Code with C# Dev Kit

### Build Commands
```bash
# Build for Revit 2025
dotnet build BatchExporter/BatchExporter.csproj -c Release -p:RevitVersion=2025

# Build for Revit 2027
dotnet build BatchExporter/BatchExporter.csproj -c Release -p:RevitVersion=2027
```

Debug builds auto-deploy to `%AppData%\Autodesk\Revit\Addins\<version>\`.

---

## Project Structure

```
Revit-Addins-MEP/
├── BatchExporter/          # Batch export add-in
├── SmartSetup/             # Sheet & view creation
├── 9EMEPTools/
│   ├── ClashAvoidance/     # Clash detection
│   └── MEPToolkit/         # MEP modeling tools
├── Annotator/              # Pipe annotation
├── .vscode/                # VS Code debug configs
├── .github/                # GitHub workflows
├── CLAUDE.md               # AI assistant context
└── README.md               # This file
```

---

## License

Proprietary - 9E Global Engineering

---

## Support

For issues or feature requests, please contact **9E Global Engineering** or open an issue in this repository.
