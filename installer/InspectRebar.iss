; Inspect Rebar installer (Inno Setup 6) - per user, no admin.
;
; Build (repo root, after `dotnet publish src/InspectRebar -c Release -o publish`):
;   iscc /DAppVersion=0.1.0 installer\InspectRebar.iss
;
; Installs the add-in for every Revit 2025-2027 found on this computer (ticked on the Tasks page):
;   %APPDATA%\Autodesk\Revit\Addins\<year>\InspectRebar.addin
;   %APPDATA%\Autodesk\Revit\Addins\<year>\InspectRebar\InspectRebar.dll
; Uninstall removes both for every year.

#ifndef AppVersion
  #error Pass /DAppVersion=X.Y.Z
#endif
#ifndef PublishDir
  #define PublishDir SourcePath + "..\publish"
#endif

[Setup]
AppId={{7D3B6A2E-4C1F-4E9A-B0D5-3F2A9C8E1B47}
AppName=Inspect Rebar
AppVersion={#AppVersion}
AppVerName=Inspect Rebar {#AppVersion}
AppPublisher=Inspect Rebar
AppPublisherURL=https://github.com/hafsidiq/InspectRebar
LicenseFile=..\LICENSE
DefaultDirName={userappdata}\InspectRebar
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\out
OutputBaseFilename=InspectRebar-Setup-v{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
CloseApplicationsFilter=Revit.exe
RestartApplications=no
UninstallDisplayName=Inspect Rebar (Revit add-in)

[Tasks]
Name: "r2025"; Description: "Revit 2025"; Check: HasRevit('2025')
Name: "r2026"; Description: "Revit 2026"; Check: HasRevit('2026')
Name: "r2027"; Description: "Revit 2027"; Check: HasRevit('2027')

[Files]
#define Year "2025"
#include "year.iss"
#define Year "2026"
#include "year.iss"
#define Year "2027"
#include "year.iss"

[UninstallDelete]
Type: filesandordirs; Name: "{userappdata}\Autodesk\Revit\Addins\2025\InspectRebar"
Type: filesandordirs; Name: "{userappdata}\Autodesk\Revit\Addins\2026\InspectRebar"
Type: filesandordirs; Name: "{userappdata}\Autodesk\Revit\Addins\2027\InspectRebar"
Type: files; Name: "{userappdata}\Autodesk\Revit\Addins\2025\InspectRebar.addin"
Type: files; Name: "{userappdata}\Autodesk\Revit\Addins\2026\InspectRebar.addin"
Type: files; Name: "{userappdata}\Autodesk\Revit\Addins\2027\InspectRebar.addin"
Type: filesandordirs; Name: "{userappdata}\InspectRebar"

[Code]
{ Revit <year>: product key in the registry (as the pyRebar portal's RevitDetector), else the default folder. }
function HasRevit(Year: String): Boolean;
var
  Keys: TArrayOfString;
begin
  Result := RegGetSubkeyNames(HKLM64, 'SOFTWARE\Autodesk\Revit\Autodesk Revit ' + Year, Keys) and (GetArrayLength(Keys) > 0);
  if not Result then
    Result := FileExists(ExpandConstant('{commonpf64}\Autodesk\Revit ' + Year + '\Revit.exe'));
end;

function InitializeSetup(): Boolean;
begin
  Result := HasRevit('2025') or HasRevit('2026') or HasRevit('2027');
  if not Result then
    MsgBox('No Revit 2025, 2026 or 2027 was found on this computer. Inspect Rebar needs one of them.', mbError, MB_OK);
end;
