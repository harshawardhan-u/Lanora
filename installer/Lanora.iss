; Makes LanoraSetup.exe. Installs for one person, so it needs no administrator. The first start of Lanora asks Windows once to let phones in.
#ifndef Version
  #define Version "0.0"
#endif
#define Site "https://github.com/harshawardhan-u/remote-laptop-control-lan"
[Setup]
AppId={{6B0B4B53-6C5B-4B4B-9B4E-3B8E7A5D1C70}
AppName=Lanora
AppVersion={#Version}
AppVerName=Lanora {#Version}
AppPublisher=Lanora
AppPublisherURL={#Site}
AppSupportURL={#Site}/issues
VersionInfoVersion={#Version}.0.0
VersionInfoDescription=Lanora setup
DefaultDirName={localappdata}\Programs\Lanora
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
DisableProgramGroupPage=yes
DisableDirPage=yes
DisableReadyPage=yes
WizardStyle=modern dynamic
SetupIconFile=..\laptop\assets\lanora.ico
UninstallDisplayIcon={app}\Lanora.exe
UninstallDisplayName=Lanora
Compression=lzma2/max
SolidCompression=yes
CloseApplications=no
OutputDir=..\build\release
OutputBaseFilename=LanoraSetup
[Files]
Source: "..\Lanora\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
[Icons]
Name: "{userprograms}\Lanora"; Filename: "{app}\Lanora.exe"
[Run]
Filename: "{app}\Lanora.exe"; Description: "Open Lanora"; Flags: nowait postinstall skipifsilent
[UninstallRun]
Filename: "{app}\Lanora.exe"; Parameters: "--quit"; RunOnceId: "quit"
Filename: "{app}\Lanora.exe"; Parameters: "--forget"; RunOnceId: "forget"
[Code]
// An open Lanora is asked to close first, so its files can be replaced.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer;
begin
  Result := '';
  if FileExists(ExpandConstant('{app}\Lanora.exe')) then Exec(ExpandConstant('{app}\Lanora.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;
procedure CurUninstallStepChanged(Step: TUninstallStep);
var Kept: String;
begin
  Kept := ExpandConstant('{localappdata}\Lanora');
  if (Step = usPostUninstall) and FileExists(Kept + '\lanora.json') then
    if SuppressibleMsgBox('Also delete your commands and the list of your phones?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then DelTree(Kept, True, True, True);
end;
