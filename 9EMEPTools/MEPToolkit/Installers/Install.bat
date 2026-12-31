@echo off
REM 9E MEP Modelling Toolkit - Installer Launcher
REM Double-click this file to install

cd /d "%~dp0"
powershell -ExecutionPolicy Bypass -File "Install-9EMepToolkit.ps1"
