; Inno Setup script for PhoneDesk.
; Built in CI:  iscc /DAppVersion=<version> /DPublishDir=<publish output> installer\windows\phonedesk.iss
; Per-user install (no admin/UAC), Start-menu shortcut, uninstaller.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\..\publish\win-x64"
#endif

#define AppName "PhoneDesk"
#define AppExeName "phonedesk.exe"
#define AppPublisher "Patrik Lleshaj"
#define AppURL "https://github.com/realgarit/phonedesk"

[Setup]
; Stable AppId so newer installers upgrade in place.
AppId={{8E1D3A5B-6C0F-4D9E-9B7A-2F4C1A7E5D21}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}/issues
AppUpdatesURL={#AppURL}/releases
DefaultDirName={autopf}\PhoneDesk
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
UsePreviousPrivileges=yes
OutputBaseFilename=phonedesk-win-x64-setup
SetupIconFile=..\..\assets\icon.ico
UninstallDisplayIcon={app}\{#AppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LicenseFile=..\..\LICENSE
CloseApplications=force
CloseApplicationsFilter=*.exe,*.dll

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[InstallDelete]
; Pre-rebrand leftovers (app was "Teams Phone Manager" with teams-phonemanager.exe
; until v3.23.x): the renamed exe and shortcuts are not overwritten by the new
; file set, so remove them explicitly on upgrade.
Type: files; Name: "{app}\teams-phonemanager.exe"
Type: files; Name: "{autoprograms}\Teams Phone Manager.lnk"
Type: files; Name: "{autodesktop}\Teams Phone Manager.lnk"

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(AppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent runasoriginaluser
Filename: "{app}\{#AppExeName}"; Flags: nowait skipifnotsilent runasoriginaluser; Check: ShouldRestartApplication

[Code]
const
  PROCESS_TERMINATE = $0001;
  SYNCHRONIZE = $00100000;

function OpenProcess(dwDesiredAccess: DWORD; bInheritHandle: BOOL; dwProcessId: DWORD): DWORD;
  external 'OpenProcess@kernel32.dll stdcall';
function TerminateProcess(hProcess: DWORD; uExitCode: DWORD): BOOL;
  external 'TerminateProcess@kernel32.dll stdcall';
function WaitForSingleObject(hHandle: DWORD; dwMilliseconds: DWORD): DWORD;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function CloseHandle(hObject: DWORD): BOOL;
  external 'CloseHandle@kernel32.dll stdcall';
function GetCurrentProcessId: DWORD;
  external 'GetCurrentProcessId@kernel32.dll stdcall';

function IsPathInInstallDir(const ImagePath, InstallDirLower: string): Boolean;
var
  ImageLower: string;
begin
  ImageLower := Lowercase(ImagePath);
  Result := (Length(ImageLower) > Length(InstallDirLower)) and
            (Copy(ImageLower, 1, Length(InstallDirLower)) = InstallDirLower);
end;

function StopProcessAndWait(ProcessId: DWORD; const ImagePath: string): Boolean;
var
  hProcess: DWORD;
begin
  Result := False;
  Log(Format('Stopping process locking install directory: %s (PID %d)', [ImagePath, ProcessId]));
  hProcess := OpenProcess(PROCESS_TERMINATE or SYNCHRONIZE, False, ProcessId);
  if hProcess = 0 then
    Exit;
  try
    if TerminateProcess(hProcess, 0) then
    begin
      WaitForSingleObject(hProcess, 5000);
      Result := True;
    end;
  finally
    CloseHandle(hProcess);
  end;
end;

function HasRunningGuiProcessInInstallDir(const InstallDirLower: string; CurrentPid: DWORD): Boolean;
var
  WbemLocator, WMI, Processes, Proc, ExecPathVar: Variant;
  I: Integer;
  Pid: DWORD;
  ImagePath, FileName: string;
begin
  Result := False;
  try
    WbemLocator := CreateOleObject('WbemScripting.SWbemLocator');
    WMI := WbemLocator.ConnectServer('.', 'root\CIMV2');
    Processes := WMI.ExecQuery(
      'SELECT ProcessId, ExecutablePath FROM Win32_Process ' +
      'WHERE Name = ''phonedesk.exe'' OR Name = ''teams-phonemanager.exe''');
    for I := 0 to Processes.Count - 1 do
    begin
      Proc := Processes.ItemIndex(I);
      Pid := Proc.ProcessId;
      if Pid = CurrentPid then
        Continue;
      ExecPathVar := Proc.ExecutablePath;
      if VarIsNull(ExecPathVar) or VarIsEmpty(ExecPathVar) then
        Continue;
      ImagePath := ExecPathVar;
      if IsPathInInstallDir(ImagePath, InstallDirLower) then
      begin
        FileName := Lowercase(ExtractFileName(ImagePath));
        if (FileName = 'phonedesk.exe') or (FileName = 'teams-phonemanager.exe') then
        begin
          Result := True;
          Exit;
        end;
      end;
    end;
  except
    // WMI unavailable; TerminateProcessesInInstallDir handles the fallback.
  end;
end;

function TerminateProcessesInInstallDir(const InstallDirLower: string; CurrentPid: DWORD): Boolean;
var
  WbemLocator, WMI, Processes, Proc, ExecPathVar: Variant;
  I, ResultCode: Integer;
  Pid: DWORD;
  ImagePath: string;
  WmiSucceeded: Boolean;
begin
  Result := False;
  WmiSucceeded := False;
  try
    WbemLocator := CreateOleObject('WbemScripting.SWbemLocator');
    WMI := WbemLocator.ConnectServer('.', 'root\CIMV2');
    Processes := WMI.ExecQuery(
      'SELECT ProcessId, ExecutablePath FROM Win32_Process ' +
      'WHERE Name = ''phonedesk.exe'' OR Name = ''phonedesk-mcp.exe'' OR Name = ''teams-phonemanager.exe''');
    WmiSucceeded := True;
    for I := 0 to Processes.Count - 1 do
    begin
      Proc := Processes.ItemIndex(I);
      Pid := Proc.ProcessId;
      if Pid = CurrentPid then
        Continue;
      ExecPathVar := Proc.ExecutablePath;
      if VarIsNull(ExecPathVar) or VarIsEmpty(ExecPathVar) then
        Continue;
      ImagePath := ExecPathVar;
      if IsPathInInstallDir(ImagePath, InstallDirLower) then
      begin
        if StopProcessAndWait(Pid, ImagePath) then
          Result := True;
      end;
    end;
  except
    Log('WMI process enumeration failed: ' + GetExceptionMessage);
  end;

  if not WmiSucceeded then
  begin
    if Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM phonedesk-mcp.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0) then
      Result := True;
    if Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM phonedesk.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0) then
      Result := True;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  AppDir, InstallDirLower: string;
  CurrentPid: DWORD;
  Attempt: Integer;
begin
  Result := '';
  AppDir := ExpandConstant('{app}');
  if not DirExists(AppDir) then
    Exit;

  InstallDirLower := Lowercase(AddBackslash(AppDir));
  CurrentPid := GetCurrentProcessId();

  // Give an in-app update's graceful desktop.Shutdown() up to 3 seconds to exit cleanly
  // before forcefully stopping remaining processes (including headless phonedesk-mcp.exe).
  for Attempt := 1 to 20 do
  begin
    if not HasRunningGuiProcessInInstallDir(InstallDirLower, CurrentPid) then
      Break;
    Sleep(150);
  end;

  if TerminateProcessesInInstallDir(InstallDirLower, CurrentPid) then
    Sleep(200);
end;

function ShouldRestartApplication(): Boolean;
begin
  Result := ExpandConstant('{param:RESTARTAPP|0}') = '1';
end;
