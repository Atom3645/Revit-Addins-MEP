# 9E MEP Modelling Toolkit - Installer
# No admin privileges required - installs to user's AppData folder
# Copyright (c) 2026 9E Global Engineering

param(
    [switch]$Uninstall,
    [switch]$Silent
)

$ErrorActionPreference = "Stop"

# Configuration
$AddinName = "9EModellingToolkit"
$DisplayName = "9E MEP Modelling Toolkit"
$SupportedVersions = @("2025", "2026")

# Get script directory (where the installer files are)
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path

function Write-Status {
    param([string]$Message, [string]$Type = "Info")

    if ($Silent) { return }

    switch ($Type) {
        "Success" { Write-Host "[OK] $Message" -ForegroundColor Green }
        "Error"   { Write-Host "[ERROR] $Message" -ForegroundColor Red }
        "Warning" { Write-Host "[WARNING] $Message" -ForegroundColor Yellow }
        default   { Write-Host "[INFO] $Message" -ForegroundColor Cyan }
    }
}

function Get-InstalledRevitVersions {
    $installed = @()
    foreach ($ver in $SupportedVersions) {
        $addinPath = "$env:APPDATA\Autodesk\Revit\Addins\$ver"
        $revitPath = "C:\Program Files\Autodesk\Revit $ver\Revit.exe"

        if ((Test-Path $addinPath) -or (Test-Path $revitPath)) {
            $installed += $ver
        }
    }
    return $installed
}

function Install-Addin {
    param([string]$Version)

    $targetBase = "$env:APPDATA\Autodesk\Revit\Addins\$Version"
    $targetFolder = "$targetBase\$AddinName"

    # Create directories if needed
    if (-not (Test-Path $targetBase)) {
        New-Item -ItemType Directory -Path $targetBase -Force | Out-Null
    }
    if (-not (Test-Path $targetFolder)) {
        New-Item -ItemType Directory -Path $targetFolder -Force | Out-Null
    }

    # Determine source folder (R2025 or R2026 subfolder)
    $sourceFolder = Join-Path $ScriptDir "R$Version"
    if (-not (Test-Path $sourceFolder)) {
        Write-Status "Source files for Revit $Version not found in installer package" "Warning"
        return $false
    }

    # Copy .addin manifest to base folder
    $addinFile = Join-Path $sourceFolder "$AddinName.addin"
    if (Test-Path $addinFile) {
        Copy-Item $addinFile -Destination $targetBase -Force
        Write-Status "Copied manifest to $targetBase"
    }

    # Copy DLLs and other files to subfolder
    $filesToCopy = @("*.dll", "*.pdb", "*.json")
    foreach ($pattern in $filesToCopy) {
        $files = Get-ChildItem -Path $sourceFolder -Filter $pattern -ErrorAction SilentlyContinue
        foreach ($file in $files) {
            Copy-Item $file.FullName -Destination $targetFolder -Force
        }
    }

    Write-Status "Installed to $targetFolder" "Success"
    return $true
}

function Uninstall-Addin {
    param([string]$Version)

    $targetBase = "$env:APPDATA\Autodesk\Revit\Addins\$Version"
    $targetFolder = "$targetBase\$AddinName"
    $addinFile = "$targetBase\$AddinName.addin"

    $removed = $false

    if (Test-Path $targetFolder) {
        Remove-Item $targetFolder -Recurse -Force
        Write-Status "Removed folder: $targetFolder"
        $removed = $true
    }

    if (Test-Path $addinFile) {
        Remove-Item $addinFile -Force
        Write-Status "Removed manifest: $addinFile"
        $removed = $true
    }

    if ($removed) {
        Write-Status "Uninstalled from Revit $Version" "Success"
    } else {
        Write-Status "Nothing to uninstall for Revit $Version" "Warning"
    }

    return $removed
}

# Main execution
Clear-Host
Write-Host ""
Write-Host "============================================" -ForegroundColor White
Write-Host "  $DisplayName" -ForegroundColor Cyan
Write-Host "  Version 1.0.0 - 9E Global Engineering" -ForegroundColor Gray
Write-Host "============================================" -ForegroundColor White
Write-Host ""

# Detect installed Revit versions
$installedVersions = Get-InstalledRevitVersions

if ($installedVersions.Count -eq 0) {
    Write-Status "No supported Revit versions found (2025, 2026)" "Error"
    Write-Host ""
    Write-Host "Press any key to exit..."
    $null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
    exit 1
}

Write-Status "Detected Revit versions: $($installedVersions -join ', ')"
Write-Host ""

if ($Uninstall) {
    Write-Host "UNINSTALLING..." -ForegroundColor Yellow
    Write-Host ""

    foreach ($ver in $installedVersions) {
        Uninstall-Addin -Version $ver | Out-Null
    }

    Write-Host ""
    Write-Status "Uninstallation complete!" "Success"
} else {
    Write-Host "INSTALLING..." -ForegroundColor Green
    Write-Host ""

    $successCount = 0
    foreach ($ver in $installedVersions) {
        if (Install-Addin -Version $ver) {
            $successCount++
        }
    }

    Write-Host ""
    if ($successCount -gt 0) {
        Write-Status "Installation complete!" "Success"
        Write-Host ""
        Write-Host "  Next steps:" -ForegroundColor White
        Write-Host "  1. Close Revit if it's open" -ForegroundColor Gray
        Write-Host "  2. Open Revit" -ForegroundColor Gray
        Write-Host "  3. Find '9E Global' tab in the ribbon" -ForegroundColor Gray
    } else {
        Write-Status "Installation failed - no files were copied" "Error"
    }
}

Write-Host ""
Write-Host "Press any key to exit..."
$null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")
