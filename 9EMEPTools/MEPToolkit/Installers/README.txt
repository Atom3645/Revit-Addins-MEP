9E MEP Modelling Toolkit
========================
Version 1.0.0
9E Global Engineering

INSTALLATION
------------
1. Close Revit if it's running
2. Double-click "Install.bat"
3. The installer will detect your Revit version(s) and install automatically
4. Open Revit and look for the "9E Global" tab in the ribbon

No administrator privileges required!

UNINSTALLATION
--------------
1. Close Revit if it's running
2. Double-click "Uninstall.bat"

SUPPORTED REVIT VERSIONS
------------------------
- Revit 2025
- Revit 2026

FEATURES
--------
MEP Modelling Tools:
  - Drop Pipe: Create vertical pipe drops with auto-fitting connections
  - Extend Pipe: Extend pipes to intersect with other elements
  - Create Offset: Generate standard offsets in pipe runs

Clash Avoidance:
  - Automatic bypass generation around obstacles
  - Supports pipes, ducts, and cable trays
  - Configurable offset directions (up/down/around)
  - Maintains parallel pipe spacing
  - Preserves insulation on rerouted elements

Change Tracker:
  - Track changes in linked models
  - Highlights: Green=Added, Orange=Modified, Red=Deleted
  - Creates dedicated 3D view with color-coded filters

TROUBLESHOOTING
---------------
If the add-in doesn't appear:
1. Check that files exist in:
   %AppData%\Autodesk\Revit\Addins\<version>\9EModellingToolkit\

2. Look for error messages in Revit's journal file

3. Ensure .NET 8 runtime is installed (usually bundled with Revit 2025+)

SUPPORT
-------
Contact: BIM Team @ 9E Global Engineering
