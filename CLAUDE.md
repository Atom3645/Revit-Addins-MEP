# BatchExporter — project context for Claude Code

C# Revit add-in for 9E Global Engineering. Developed in VS Code with C# Dev Kit.

## What it does
Batch export Revit views and sheets to multiple formats (PDF, DWG, DGN, DWF, NWC, IFC, Images) with configurable naming rules, profiles, and format-specific settings.

## Compatibility target
Must support **Revit 2025 onwards** from a single codebase.

| Revit | Runtime | TargetFramework |
|---|---|---|
| 2025 | .NET 8  | net8.0-windows  |
| 2026 | .NET 8  | net8.0-windows  |
| 2027 | .NET 10 | net10.0-windows |

Note: Autodesk is moving Revit 2025/2026 updates onto .NET 10 mid-lifecycle, so the .NET 8 builds must also be tested on a .NET 10 host.

## How versioning works
- The version is driven by the `RevitVersion` MSBuild property (default 2025), **not** by custom solution configurations (C# Dev Kit handles those poorly).
- `TargetFramework` is chosen automatically from `RevitVersion` in the .csproj.
- A compile constant `REVIT<version>` is defined (e.g. `REVIT2027`). Use `#if REVIT2027` etc. only for genuine API differences; keep version branches minimal.
- Revit API comes from `Nice3point.Revit.Api.*` NuGet packages, version `$(RevitVersion).*`, with `ExcludeAssets="runtime" PrivateAssets="all"`. Never copy RevitAPI.dll / RevitAPIUI.dll to output.
- Output goes to `bin/<Configuration>/R<version>/`.

## Build commands
```
dotnet build BatchExporter/BatchExporter.csproj -c Debug   -p:RevitVersion=2025
dotnet build BatchExporter/BatchExporter.csproj -c Release -p:RevitVersion=2027
```
Only the .NET 10 SDK is needed (global.json pins 10.0.100, rollForward latestFeature); it builds both net8 and net10 targets.

Debug builds auto-deploy (DeployToRevit target) to `%AppData%\Autodesk\Revit\Addins\<version>\` — the .addin manifest goes in the root, the DLLs + dependencies in a `BatchExporter\` subfolder.

## Debugging
`.vscode/launch.json` has a launch config per Revit version (coreclr launching Revit.exe) plus an "Attach to Revit" fallback if breakpoints don't bind.

## Project structure
```
BatchExporter/
├── App.cs                    # IExternalApplication — creates ribbon tab
├── Commands/
│   └── ExportCommand.cs      # Main export command
├── Exporters/                # Format-specific exporters
│   ├── IExporter.cs          # Interface
│   ├── BaseExporter.cs       # Shared logic
│   ├── PdfExporter.cs
│   ├── DwgExporter.cs
│   ├── IfcExporter.cs
│   └── ...
├── Models/                   # Data models
│   ├── ExportSettings.cs
│   ├── ExportProfile.cs
│   └── ...
├── Services/                 # Business logic
│   ├── ExportService.cs
│   └── ViewService.cs
├── UI/                       # WPF windows
│   ├── MainWindow.xaml(.cs)
│   ├── SettingsWindow.xaml(.cs)
│   └── CustomFileNameDialog.xaml(.cs)
└── Resources/                # Icons and images
```

## Conventions
- `EnableDynamicLoading=true` so NuGet dependencies are copied next to the add-in DLL.
- WPF for UI (`UseWPF=true`); WinForms also enabled for common dialogs.
- Nullable and implicit usings disabled (legacy code); latest C# language version.
- Entry point: `BatchExporter.App` (IExternalApplication) builds a "Batch Exporter" ribbon tab.
- Commands live in `Commands/`, one `IExternalCommand` per file, `[Transaction(TransactionMode.Manual)]`.
- Exporters implement `IExporter` and are registered via the `ExportService`.
- Revit 2027 adds add-in isolation/dependency management — test the 2027 build separately, especially when adding third-party NuGet packages.

## Dependencies
- Newtonsoft.Json (for profile serialization)
- Nice3point.Revit.Api.* (reference-only NuGet packages for Revit API)

## Before renaming the project
If the project is renamed, update together: folder, .csproj name, .addin file name, `<Assembly>` path and `<FullClassName>` in the .addin, namespaces, and solution file.
