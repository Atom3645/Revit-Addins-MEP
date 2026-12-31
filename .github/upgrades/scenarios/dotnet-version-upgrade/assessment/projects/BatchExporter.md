# BatchExporter\BatchExporter.csproj

[← Back to the assessment index](../../assessment.md)

## Project Info

- **Current Target Framework:** net8.0-windows
- **Proposed Target Framework:** net11.0-windows
- **SDK-style**: True
- **Project Kind:** Wpf
- **Dependencies**: 0
- **Dependants**: 0
- **Number of Files**: 22
- **Number of Files with Incidents**: 9
- **Lines of Code**: 4742
- **Estimated LOC to modify**: 2040+ (at least 43.0% of the project)

## Dependency Graph

Legend:
📦 SDK-style project
⚙️ Classic project

```mermaid
flowchart TB
    subgraph current["BatchExporter.csproj"]
        MAIN["<b>📦&nbsp;BatchExporter.csproj</b><br/><small>net8.0-windows</small>"]
        click MAIN "../projects/BatchExporter.md"
    end

```

## API Compatibility

| Category | Count | Impact |
| :--- | :---: | :--- |
| 🔴 Binary Incompatible | 2028 | High - Require code changes |
| 🟡 Source Incompatible | 0 | Medium - Needs re-compilation and potential conflicting API error fixing |
| 🔵 Behavioral change | 12 | Low - Behavioral changes that may require testing at runtime |
| ✅ Compatible | 4640 |  |
| ***Total APIs Analyzed*** | ***6680*** |  |

## NuGet Package Issues

| Package | Current Version | Suggested Version | Severity | Issue |
| :--- | :---: | :---: | :---: | :--- |
| Newtonsoft.Json | 13.0.3 | 13.0.4 | 🟡 Potential | NuGet package upgrade is recommended |
| Nice3point.Revit.Api.AdWindows | 2025.4.60 | 2022.1.80 | 🔴 Mandatory | NuGet package is incompatible |
| Nice3point.Revit.Api.RevitAPI | 2025.4.60 | 2022.1.80 | 🔴 Mandatory | NuGet package is incompatible |
| Nice3point.Revit.Api.RevitAPIIFC | 2025.4.60 | 2022.1.80 | 🔴 Mandatory | NuGet package is incompatible |
| Nice3point.Revit.Api.RevitAPIUI | 2025.4.60 | 2022.1.80 | 🔴 Mandatory | NuGet package is incompatible |
| Nice3point.Revit.Api.UIFramework | 2025.4.60 | 2022.1.80 | 🔴 Mandatory | NuGet package is incompatible |

Every project affected by these packages, and the versions the repository settles on: [aggregate NuGet packages](../nuget/aggregate-packages.md).

## Project Technologies and Features

| Technology | Issues | Percentage | Migration Path |
| :--- | :---: | :---: | :--- |
| Windows Forms | 10 | 0.5% | Windows Forms APIs for building Windows desktop applications with traditional Forms-based UI that are available in .NET on Windows. Enable Windows Desktop support: Option 1 (Recommended): Target net9.0-windows; Option 2: Add <UseWindowsDesktop>true</UseWindowsDesktop>; Option 3 (Legacy): Use Microsoft.NET.Sdk.WindowsDesktop SDK. |
| WPF (Windows Presentation Foundation) | 1487 | 72.9% | WPF APIs for building Windows desktop applications with XAML-based UI that are available in .NET on Windows. WPF provides rich desktop UI capabilities with data binding and styling. Enable Windows Desktop support: Option 1 (Recommended): Target net9.0-windows; Option 2: Add <UseWindowsDesktop>true</UseWindowsDesktop>. |

