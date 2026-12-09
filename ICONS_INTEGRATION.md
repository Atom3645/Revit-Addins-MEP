# Icon integration — Batch Exporter

New icons have been added to `BatchExporter/Resources/Icons/`. Please integrate them into the add-in.

## Files

| File | Use |
|---|---|
| `export_32.png` / `export_16.png` | Main "Batch Export" ribbon button (`LargeImage` / `Image`) — names already referenced in `App.cs` |
| `export_tooltip.png` (96 px) | `ToolTipImage` for the Batch Export button — already referenced in `App.cs` |
| `settings_32.png` / `settings_16.png` | Settings ribbon button — `settings_16.png` already referenced in `App.cs`; also set `LargeImage` to `settings_32.png` |
| `format_<fmt>_16.png` / `format_<fmt>_32.png` | One pair per export format: `pdf, dwg, dxf, dgn, dwf, dwfx, ifc, nwc, fbx, sat, gbxml, png, jpg, tiff, csv` |
| `Source/*.svg` | Editable vector sources — **do not** include in the build |

## Tasks

1. **Fix resource loading (current bug — icons load as null).**
   `App.GetEmbeddedImage` uses `Assembly.GetManifestResourceStream`, which only finds `EmbeddedResource` items, but `BatchExporter.csproj` declares the icons as `<Resource Include="Resources\Icons\*.png" />` (WPF resource). Change the csproj item to:
   ```xml
   <EmbeddedResource Include="Resources\Icons\*.png" />
   ```
   Keep it to `*.png` so the `Source/` SVGs are not embedded. Manifest names will then be `BatchExporter.Resources.Icons.<file>.png`, matching what `App.cs` already requests.
   (If `MainWindow.xaml` needs the icons via `pack://` URIs, add a second `<Resource Include="Resources\Icons\*.png" />` item as well — an item can be both.)

2. **Settings button:** add `LargeImage = settings_32.png`.

3. **Format icons in the UI:** wherever `MainWindow.xaml` shows the export-format checkboxes/toggles (PDF, DWG, DGN, DWF, NWC, IFC, PNG, JPG, TIFF — see `Models/ExportFormat.cs`), show the matching `format_<fmt>_16.png` beside each label (use `_32` if the control is large). A small helper/converter mapping `ExportFormat` → icon resource is fine. Formats not yet in the enum (DXF, DWFx, FBX, SAT, gbXML, CSV) are provided for future use — no need to add enum values now.

4. Build (`net8.0-windows`, Revit 2025) and confirm the ribbon buttons and format icons render in Revit (both light and dark UI themes).

## Notes
- Icons are original artwork in a navy/teal palette (no vendor logos). Brand colours can be swapped later by editing the SVGs in `Source/` and re-rendering.
