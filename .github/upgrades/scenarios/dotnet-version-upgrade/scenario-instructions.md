# .NET Version Upgrade

## Preferences
- **Flow Mode**: Automatic
- **BatchExporter Target Framework**: Preserve the existing Revit-specific mapping; defer .NET 11 until a compatible Revit host is established
- **Execution Constraint**: Do not edit BatchExporter project code or target frameworks for .NET 11 unless host compatibility is established

## Decisions
- **Upgrade Scope**: User requested both repositories; preserve each repository's current Revit-specific mapping and defer any target changes until a compatible host version is confirmed
- **9EModellingToolkit**: Its project already targets net10.0-windows for Revit 2027
- **Revit 2026**: Keep on .NET 8; the .NET 11 assessment is advisory and does not establish Revit host compatibility
