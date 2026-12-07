; Jega's installer (Inno Setup 6). Built by tools\Pack.ps1, which passes the version and the staged bundle:
;
;   ISCC.exe /DVersion=1.0.0 /DNumVersion=1.0.0.0 /DStage=<folder holding Jega.bundle> /O<output folder> Jega.iss
;
; "Only this user" (the default, no administrator) puts one bundle for Revit 2025, 2026 and 2027 (when Pack built 2027's
; part) into %APPDATA%\Autodesk\ApplicationPlugins\Jega.bundle. "All users of this computer" (/ALLUSERS) puts two: Revit
; 2025 and 2026's in %ProgramData%\…\Jega.bundle, Revit 2027's in Program Files\…\Jega 2027.bundle, because Revit 2027
; reads all users' bundles only from Program Files. Each names only its own versions (Pack staged them so), so no Revit
; finds both. Never a copy for this user and one for all: Revit would load the same AddInId twice, so Setup looks in the
; other places first. A new version installs over the old one; Contents\ and 2027's bundle are emptied first, so nothing
; stale is loaded beside the new DLLs. Uninstall removes the bundles and leaves
; %APPDATA%\Jega (the user's key, the log, the cross family) alone, as the README says. Revit must be closed: it holds
; Jega.dll open, so Setup asks to close it rather than closing it itself (unsaved models).

#ifndef Version
  #error Pass /DVersion=<Jega's version, e.g. 1.0.0> (tools\Pack.ps1 does)
#endif
#ifndef NumVersion
  #error Pass /DNumVersion=<four numbers, e.g. 1.0.0.0>
#endif
#ifndef Stage
  #error Pass /DStage=<folder holding the staged Jega.bundle>
#endif

#define AllUsers Stage + "\All users"
#define Bundle2027 "{commonpf64}\Autodesk\ApplicationPlugins\Jega 2027.bundle"
#if FileExists(AllUsers + "\Jega 2027.bundle\PackageContents.xml")
  #define With2027
#endif

[Setup]
AppId={{422BB908-9740-45D1-BCA3-1625201275F1}
AppName=Jega
AppVersion={#Version}
AppVerName=Jega {#Version}
AppPublisher=Shamer Askandar
AppCopyright=Copyright (C) 2026 Shamer Askandar
VersionInfoVersion={#NumVersion}
VersionInfoDescription=Jega: from a Danish address to the site plan and terrain in Revit
DefaultDirName={autoappdata}\Autodesk\ApplicationPlugins\Jega.bundle
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=no
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
; Asks every time, also over an earlier install, so the choice can always be seen and changed (NoOtherCopy below).
UsePreviousPrivileges=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
LicenseFile=..\LICENSE
; One name for every version, so the release's link (…/releases/latest/download/Jega-setup.exe) always works; the
; version is in the file's properties and the release.
OutputBaseFilename=Jega-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName=Jega {#Version} (Revit)
CloseApplications=no
RestartApplications=no

[Languages]
Name: "da"; MessagesFile: "compiler:Languages\Danish.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Messages]
da.PrivilegesRequiredOverrideAllUsers=&Alle brugere på computeren
da.PrivilegesRequiredOverrideAllUsersRecommended=&Alle brugere på computeren (anbefales)
da.PrivilegesRequiredOverrideCurrentUser=&Kun denne bruger
da.PrivilegesRequiredOverrideCurrentUserRecommended=&Kun denne bruger (anbefales)
en.PrivilegesRequiredOverrideAllUsers=&All users of this computer
en.PrivilegesRequiredOverrideAllUsersRecommended=&All users of this computer (recommended)
en.PrivilegesRequiredOverrideCurrentUser=Only this &user
en.PrivilegesRequiredOverrideCurrentUserRecommended=Only this &user (recommended)

[CustomMessages]
da.CloseRevit=Revit er åben. Luk Revit, og tryk så på Forsøg igen.
en.CloseRevit=Revit is open. Close Revit, then press Retry.
da.OtherCopyForMe=Jega er også installeret kun for denne bruger:%n%1%n%nRevit ville finde Jega to gange, så den kopi fjernes, når Jega installeres for alle brugere på computeren.
en.OtherCopyForMe=Jega is also installed for this user only:%n%1%n%nRevit would find Jega twice, so that copy is removed when Jega is installed for all users of this computer.
da.OtherCopyForAll=Jega er allerede installeret for alle brugere på computeren:%n%1%n%nKør installationen igen, og vælg "Alle brugere på computeren", eller afinstallér den først.
en.OtherCopyForAll=Jega is already installed for all users of this computer:%n%1%n%nRun Setup again and choose "All users of this computer", or uninstall that one first.
da.KeyStays=Din Datafordeler-nøgle bliver i %APPDATA%\Jega, så en ny installation ikke spørger om den igen.
en.KeyStays=Your Datafordeler key stays in %APPDATA%\Jega, so a reinstall doesn't ask for it again.

[InstallDelete]
; Everything in Contents\ goes before the new build is copied: DLLs renamed while Revit held them, files of an older
; layout. The bundle's own files are all written again below.
Type: filesandordirs; Name: "{app}\Contents"
Type: filesandordirs; Name: "{#Bundle2027}"; Check: IsAdminInstallMode
; Jega as an earlier hand install or deploy put it into the add-in folder, or Revit would load it twice. Only the
; installing user's, also for all users: Setup can't reach other profiles; their copy shows as a duplicate in Revit.
Type: files; Name: "{userappdata}\Autodesk\Revit\Addins\2025\Jega.addin"
Type: filesandordirs; Name: "{userappdata}\Autodesk\Revit\Addins\2025\Jega"

[Files]
Source: "{#Stage}\Jega.bundle\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: not IsAdminInstallMode
Source: "{#AllUsers}\Jega.bundle\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: IsAdminInstallMode
#ifdef With2027
Source: "{#AllUsers}\Jega 2027.bundle\*"; DestDir: "{#Bundle2027}"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: IsAdminInstallMode
#endif

[UninstallDelete]
Type: filesandordirs; Name: "{app}"
Type: filesandordirs; Name: "{#Bundle2027}"; Check: IsAdminInstallMode

[Code]
const
  BundleTail = '\Autodesk\ApplicationPlugins\Jega.bundle';
  UserUninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{422BB908-9740-45D1-BCA3-1625201275F1}_is1';

var
  UserCopy: String;

function RevitRunning(): Boolean;
var
  Locator, Service, Processes: Variant;
begin
  Result := False;
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Service := Locator.ConnectServer('', 'root\CIMV2');
    Processes := Service.ExecQuery('SELECT Name FROM Win32_Process WHERE Name = ''Revit.exe''');
    Result := Processes.Count > 0;
  except
    { WMI not answering: don't block the install over it; the file copy fails loudly if Revit holds the DLL. }
    Result := False;
  end;
end;

{ Asks until Revit is closed, or gives up when the user cancels; a silent install (/SUPPRESSMSGBOXES) gives up at once
  instead of hanging on the question. }
function RevitClosedOrCancelled(): Boolean;
begin
  Result := True;
  while RevitRunning() do
  begin
    if SuppressibleMsgBox(CustomMessage('CloseRevit'), mbError, MB_RETRYCANCEL, IDCANCEL) = IDCANCEL then
    begin
      Result := False;
      Exit;
    end;
  end;
end;

{ For all users: the installing user's own copy is removed only once the new files are in place, so a cancelled or
  failed install leaves it. Another user's copy can't be seen from here. Only this user: a copy for all users stops Setup. }
function NoOtherCopy(): Boolean;
var
  Other: String;
begin
  Result := True;
  if IsAdminInstallMode() then
  begin
    Other := ExpandConstant('{userappdata}') + BundleTail;
    if DirExists(Other) then
    begin
      if SuppressibleMsgBox(FmtMessage(CustomMessage('OtherCopyForMe'), [Other]), mbConfirmation, MB_OKCANCEL, IDOK) = IDOK then
        UserCopy := Other
      else
        Result := False;
    end;
  end
  else
  begin
    Other := ExpandConstant('{commonappdata}') + BundleTail;
    if not DirExists(Other) then
      Other := ExpandConstant('{#Bundle2027}');
    if DirExists(Other) then
    begin
      SuppressibleMsgBox(FmtMessage(CustomMessage('OtherCopyForAll'), [Other]), mbError, MB_OK, IDOK);
      Result := False;
    end;
  end;
end;

function InitializeSetup(): Boolean;
begin
  Result := RevitClosedOrCancelled() and NoOtherCopy();
end;

{ ssPostInstall, not ssInstall: Setup doesn't roll back what [Code] deletes. The user's copy holds its own uninstaller
  (unins000.exe in the bundle), so the folder and its entry in Apps go together. }
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and (UserCopy <> '') then
  begin
    DelTree(UserCopy, True, True, True);
    RegDeleteKeyIncludingSubkeys(HKCU, UserUninstallKey);
  end;
end;

function InitializeUninstall(): Boolean;
begin
  Result := RevitClosedOrCancelled();
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and not UninstallSilent() then
    MsgBox(CustomMessage('KeyStays'), mbInformation, MB_OK);
end;
