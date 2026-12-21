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
VersionInfoProductName=Inspect Rebar
VersionInfoProductVersion={#AppVersion}
VersionInfoVersion={#AppVersion}
VersionInfoDescription=Inspect Rebar installer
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
Name: "updates"; Description: "Check GitHub for new versions (once a day, sends no personal data)"; GroupDescription: "Updates:"

[Files]
#define Year "2025"
#include "year.iss"
#define Year "2026"
#include "year.iss"
#define Year "2027"
#include "year.iss"

[INI]
Filename: "{userappdata}\InspectRebar\settings.ini"; Section: "updates"; Key: "check"; String: "1"; Tasks: updates
Filename: "{userappdata}\InspectRebar\settings.ini"; Section: "updates"; Key: "check"; String: "0"; Tasks: not updates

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

{ ---- update check: before installing, is there a newer release on GitHub? ---- }
const
  ReleasesApi = 'https://api.github.com/repos/hafsidiq/InspectRebar/releases/latest';

function HasParam(Name: String): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), Name) = 0 then Result := True;
end;

{ next number of a dotted version, from position P }
function NextPart(V: String; var P: Integer): Integer;
var
  S: String;
begin
  S := '';
  while (P <= Length(V)) and (V[P] >= '0') and (V[P] <= '9') do
  begin
    S := S + V[P];
    P := P + 1;
  end;
  if (P <= Length(V)) and (V[P] = '.') then P := P + 1;
  Result := StrToIntDef(S, 0);
end;

{ True when version A (e.g. 0.1.2) is newer than B }
function Newer(A, B: String): Boolean;
var
  PA, PB, I, X, Y: Integer;
begin
  Result := False;
  PA := 1;
  PB := 1;
  for I := 1 to 3 do
  begin
    X := NextPart(A, PA);
    Y := NextPart(B, PB);
    if X <> Y then
    begin
      Result := X > Y;
      Exit;
    end;
  end;
end;

{ tag_name of the latest release ("v0.1.2"), or '' when offline / blocked }
function LatestTag(): String;
var
  Http: Variant;
  Body: String;
  P: Integer;
begin
  Result := '';
  try
    Http := CreateOleObject('WinHttp.WinHttpRequest.5.1');
    Http.SetTimeouts(3000, 3000, 3000, 5000);
    Http.Open('GET', ReleasesApi, False);
    Http.SetRequestHeader('User-Agent', 'InspectRebar-Setup/{#AppVersion}');
    Http.Send('');
    if Http.Status <> 200 then Exit;
    Body := Http.ResponseText;
    P := Pos('"tag_name":', Body);
    if P = 0 then Exit;
    Body := Copy(Body, P + 11, 40);
    P := Pos('"', Body);
    Body := Copy(Body, P + 1, 40);
    Result := Copy(Body, 1, Pos('"', Body) - 1);
  except
    Result := '';
  end;
end;

{ A newer release exists: offer to download and run its installer instead. True = this setup stops. }
function RanNewer(): Boolean;
var
  Tag, Ver, Name, Url, Target: String;
  Code: Integer;
begin
  Result := False;
  if HasParam('/SILENT') or HasParam('/VERYSILENT') or HasParam('/NOUPDATECHECK') then Exit;
  // the user turned update checks off at an earlier install
  if GetIniString('updates', 'check', '1', ExpandConstant('{userappdata}\InspectRebar\settings.ini')) = '0' then Exit;
  Tag := LatestTag();
  if Tag = '' then Exit;
  Ver := Tag;
  if (Length(Ver) > 0) and ((Ver[1] = 'v') or (Ver[1] = 'V')) then Ver := Copy(Ver, 2, Length(Ver));
  if not Newer(Ver, '{#AppVersion}') then Exit;
  if MsgBox('Inspect Rebar ' + Tag + ' is available (this installer is v{#AppVersion}).' + #13#10#13#10 +
            'Download and install ' + Tag + ' instead?', mbConfirmation, MB_YESNO) <> IDYES then Exit;
  Name := 'InspectRebar-Setup-' + Tag + '.exe';
  Url := 'https://github.com/hafsidiq/InspectRebar/releases/download/' + Tag + '/' + Name;
  try
    DownloadTemporaryFile(Url, Name, '', nil);
  except
    MsgBox('The download failed (' + GetExceptionMessage + '). Installing v{#AppVersion} instead.', mbError, MB_OK);
    Exit;
  end;
  // the setup temp folder is removed when this setup ends: run the new one from the user's temp folder
  Target := ExpandConstant('{%TEMP}\') + Name;
  if not FileCopy(ExpandConstant('{tmp}\') + Name, Target, False) then Target := ExpandConstant('{tmp}\') + Name;
  if Exec(Target, '/NOUPDATECHECK', '', SW_SHOW, ewNoWait, Code) then
    Result := True
  else
    MsgBox('Could not start the new installer. Installing v{#AppVersion} instead.', mbError, MB_OK);
end;

function InitializeSetup(): Boolean;
begin
  Result := HasRevit('2025') or HasRevit('2026') or HasRevit('2027');
  if not Result then
  begin
    MsgBox('No Revit 2025, 2026 or 2027 was found on this computer. Inspect Rebar needs one of them.', mbError, MB_OK);
    Exit;
  end;
  if RanNewer() then Result := False;
end;
