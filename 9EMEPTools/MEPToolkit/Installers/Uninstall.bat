@echo off
REM 9E MEP Modelling Toolkit - Uninstaller
REM Double-click this file to uninstall

cd /d "%~dp0"
powershell -ExecutionPolicy Bypass -File "Install-9EMepToolkit.ps1" -Uninstall
