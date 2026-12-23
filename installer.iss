; Makes WorkLapse-Setup.exe with Inno Setup 6. release.ps1 runs it:
;   ISCC /DVersion=1.2.0 /DFiles=<built files> /O<output folder> installer.iss
#ifndef Version
  #error Give the version with /DVersion=
#endif

[Setup]
AppId=WorkLapse
AppName=WorkLapse
AppVersion={#Version}
AppVerName=WorkLapse
AppPublisher=itmesato
AppPublisherURL=https://github.com/itmesato/WorkLapse
AppSupportURL=https://github.com/itmesato/WorkLapse/issues
VersionInfoVersion={#Version}
; Only for the person installing, so no administrator password is needed
PrivilegesRequired=lowest
DefaultDirName={code:InstallFolder}
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 10 version 2004
MinVersion=10.0.19041
CloseApplications=yes
RestartApplications=no
WizardStyle=modern
SetupIconFile=src\app.ico
UninstallDisplayIcon={app}\WorkLapse.exe
Compression=lzma2/max
SolidCompression=yes
OutputBaseFilename=WorkLapse-Setup

[Tasks]
Name: desktopicon; Description: "Add a shortcut to the desktop"

[Files]
Source: "{#Files}\WorkLapse.exe"; Flags: dontcopy
Source: "{#Files}\*"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\WorkLapse"; Filename: "{app}\WorkLapse.exe"
Name: "{userdesktop}\WorkLapse"; Filename: "{app}\WorkLapse.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\WorkLapse.exe"; Description: "Open WorkLapse"; Flags: postinstall nowait skipifsilent

[UninstallRun]
Filename: "{app}\WorkLapse.exe"; Parameters: "--quit ""{app}"""; Flags: runhidden waituntilterminated; RunOnceId: "Quit"

[UninstallDelete]
; Files that updates added later. The folder holds only the program: captures and settings are elsewhere and stay.
Type: filesandordirs; Name: "{app}"

[Code]
const RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

{ A copy from before there was an installer is updated in place, so there are never two. }
function InstallFolder(Param: String): String;
begin
  Result := ExpandConstant('{%USERPROFILE}\WorkLapse\App');
  if not FileExists(Result + '\WorkLapse.exe') then Result := ExpandConstant('{localappdata}\Programs\WorkLapse');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer;
begin
  Result := '';
  if not FileExists(ExpandConstant('{app}\WorkLapse.exe')) then exit;
  ExtractTemporaryFile('WorkLapse.exe');
  if not Exec(ExpandConstant('{tmp}\WorkLapse.exe'), '--quit "' + ExpandConstant('{app}') + '"', '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
    Result := 'WorkLapse is still running. Right-click its icon by the clock, choose Quit, then try again.';
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var Command: String;
begin
  { "Start with Windows" is set by the app, so remove it only if it points to this copy. }
  if (Step = usPostUninstall) and RegQueryStringValue(HKCU, RunKey, 'WorkLapse', Command) and (Pos(Lowercase(ExpandConstant('{app}\')), Lowercase(Command)) > 0) then
    RegDeleteValue(HKCU, RunKey, 'WorkLapse');
end;
