; 9E MEP Modelling Toolkit - Inno Setup Script
; Creates a wizard-style Windows installer
; No admin privileges required - installs per-user

#define MyAppName "9E MEP Modelling Toolkit"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "9E Global Engineering"
#define MyAppURL "https://9e-global.com"

[Setup]
; Basic app info
AppId={{8E9F3A2B-1C4D-5E6F-7A8B-9C0D1E2F3A4B}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
DefaultDirName={localappdata}\9E MEP Toolkit
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes

; No admin required - per-user install
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline

; Output settings
OutputDir=..\Release
OutputBaseFilename=9E-MEP-Toolkit-Setup-v{#MyAppVersion}
; SetupIconFile=..\9EModellingToolkit\Resources\Icons\9EGlobal32.ico
Compression=lzma2
SolidCompression=yes

; Wizard settings
WizardStyle=modern
WizardSizePercent=100
DisableWelcomePage=no

; Uninstaller
UninstallDisplayName={#MyAppName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Types]
Name: "full"; Description: "Full installation (all Revit versions)"
Name: "custom"; Description: "Custom installation"; Flags: iscustom

[Components]
Name: "revit2025"; Description: "Revit 2025"; Types: full custom
Name: "revit2026"; Description: "Revit 2026"; Types: full custom

[Files]
; Revit 2025 files
Source: "R2025\9EModellingToolkit.dll"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2025\9EModellingToolkit"; Components: revit2025; Flags: ignoreversion
Source: "R2025\9EModellingToolkit.addin"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2025"; Components: revit2025; Flags: ignoreversion
Source: "R2025\9EModellingToolkit.deps.json"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2025\9EModellingToolkit"; Components: revit2025; Flags: ignoreversion
Source: "R2025\9EModellingToolkit.runtimeconfig.json"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2025\9EModellingToolkit"; Components: revit2025; Flags: ignoreversion
Source: "R2025\CommunityToolkit.Mvvm.dll"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2025\9EModellingToolkit"; Components: revit2025; Flags: ignoreversion

; Revit 2026 files
Source: "R2026\9EModellingToolkit.dll"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2026\9EModellingToolkit"; Components: revit2026; Flags: ignoreversion
Source: "R2026\9EModellingToolkit.addin"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2026"; Components: revit2026; Flags: ignoreversion
Source: "R2026\9EModellingToolkit.deps.json"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2026\9EModellingToolkit"; Components: revit2026; Flags: ignoreversion
Source: "R2026\9EModellingToolkit.runtimeconfig.json"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2026\9EModellingToolkit"; Components: revit2026; Flags: ignoreversion
Source: "R2026\CommunityToolkit.Mvvm.dll"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2026\9EModellingToolkit"; Components: revit2026; Flags: ignoreversion

; App folder (for uninstall reference)
Source: "README.txt"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
; Clean up old installations before installing
Type: filesandordirs; Name: "{userappdata}\Autodesk\Revit\Addins\2025\9EModellingToolkit"; Components: revit2025
Type: files; Name: "{userappdata}\Autodesk\Revit\Addins\2025\9EModellingToolkit.addin"; Components: revit2025
Type: filesandordirs; Name: "{userappdata}\Autodesk\Revit\Addins\2026\9EModellingToolkit"; Components: revit2026
Type: files; Name: "{userappdata}\Autodesk\Revit\Addins\2026\9EModellingToolkit.addin"; Components: revit2026

[UninstallDelete]
; Clean up on uninstall
Type: filesandordirs; Name: "{userappdata}\Autodesk\Revit\Addins\2025\9EModellingToolkit"
Type: files; Name: "{userappdata}\Autodesk\Revit\Addins\2025\9EModellingToolkit.addin"
Type: filesandordirs; Name: "{userappdata}\Autodesk\Revit\Addins\2026\9EModellingToolkit"
Type: files; Name: "{userappdata}\Autodesk\Revit\Addins\2026\9EModellingToolkit.addin"

[Messages]
WelcomeLabel1=Welcome to [name] Setup
WelcomeLabel2=This will install [name/ver] on your computer.%n%nThe add-in will be available in Autodesk Revit 2025 and 2026.%n%nNo administrator privileges are required.%n%nPlease close Revit before continuing.

[Code]
// Pascal Script for custom behavior

function InitializeSetup(): Boolean;
begin
  Result := True;
end;

// Check which Revit versions are installed and pre-select components
procedure InitializeWizard();
var
  Revit2025Exists: Boolean;
  Revit2026Exists: Boolean;
begin
  // Check for Revit installations
  Revit2025Exists := DirExists(ExpandConstant('{userappdata}\Autodesk\Revit\Addins\2025')) or
                     DirExists('C:\Program Files\Autodesk\Revit 2025');
  Revit2026Exists := DirExists(ExpandConstant('{userappdata}\Autodesk\Revit\Addins\2026')) or
                     DirExists('C:\Program Files\Autodesk\Revit 2026');

  // Pre-select detected versions (components are selected by default via Types)
  // User can still manually change selection
end;

// Show completion message
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    // Installation complete
  end;
end;

function GetUninstallString(): String;
var
  sUnInstPath: String;
  sUnInstallString: String;
begin
  sUnInstPath := ExpandConstant('Software\Microsoft\Windows\CurrentVersion\Uninstall\{#SetupSetting("AppId")}_is1');
  sUnInstallString := '';
  if not RegQueryStringValue(HKLM, sUnInstPath, 'UninstallString', sUnInstallString) then
    RegQueryStringValue(HKCU, sUnInstPath, 'UninstallString', sUnInstallString);
  Result := sUnInstallString;
end;

function IsUpgrade(): Boolean;
begin
  Result := (GetUninstallString() <> '');
end;

function UnInstallOldVersion(): Integer;
var
  sUnInstallString: String;
  iResultCode: Integer;
begin
  Result := 0;
  sUnInstallString := GetUninstallString();
  if sUnInstallString <> '' then begin
    sUnInstallString := RemoveQuotes(sUnInstallString);
    if Exec(sUnInstallString, '/SILENT /NORESTART /SUPPRESSMSGBOXES','', SW_HIDE, ewWaitUntilTerminated, iResultCode) then
      Result := 3
    else
      Result := 2;
  end else
    Result := 1;
end;

procedure CurStepChanged2(CurStep: TSetupStep);
begin
  if (CurStep=ssInstall) then
  begin
    if (IsUpgrade()) then
    begin
      UnInstallOldVersion();
    end;
  end;
end;
