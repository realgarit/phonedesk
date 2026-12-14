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
  TH32CS_SNAPPROCESS = $00000002;
  PROCESS_TERMINATE = $0001;
  PROCESS_QUERY_LIMITED_INFORMATION = $1000;
  SYNCHRONIZE = $00100000;
  INVALID_HANDLE_VALUE = $FFFFFFFF;

type
  TProcessEntry32 = record
    dwSize: DWORD;
    cntUsage: DWORD;
    th32ProcessID: DWORD;
    th32DefaultHeapID: DWORD;
    th32ModuleID: DWORD;
    cntThreads: DWORD;
    th32ParentProcessID: DWORD;
    pcPriClassBase: LongInt;
    dwFlags: DWORD;
    szExeFile: array[0..259] of Char;
  end;

function CreateToolhelp32Snapshot(dwFlags: DWORD; th32ProcessID: DWORD): DWORD;
  external 'CreateToolhelp32Snapshot@kernel32.dll stdcall';
function Process32FirstW(hSnapshot: DWORD; var lppe: TProcessEntry32): BOOL;
  external 'Process32FirstW@kernel32.dll stdcall';
function Process32NextW(hSnapshot: DWORD; var lppe: TProcessEntry32): BOOL;
  external 'Process32NextW@kernel32.dll stdcall';
function OpenProcess(dwDesiredAccess: DWORD; bInheritHandle: BOOL; dwProcessId: DWORD): DWORD;
  external 'OpenProcess@kernel32.dll stdcall';
function QueryFullProcessImageNameW(hProcess: DWORD; dwFlags: DWORD; lpExeName: string; var lpdwSize: DWORD): BOOL;
  external 'QueryFullProcessImageNameW@kernel32.dll stdcall';
function TerminateProcess(hProcess: DWORD; uExitCode: DWORD): BOOL;
  external 'TerminateProcess@kernel32.dll stdcall';
function WaitForSingleObject(hHandle: DWORD; dwMilliseconds: DWORD): DWORD;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function CloseHandle(hObject: DWORD): BOOL;
  external 'CloseHandle@kernel32.dll stdcall';
function GetCurrentProcessId: DWORD;
  external 'GetCurrentProcessId@kernel32.dll stdcall';

function GetProcessImagePath(ProcessId: DWORD; var ImagePath: string): Boolean;
var
  hProcess: DWORD;
  Buffer: string;
  BufferLen: DWORD;
begin
  Result := False;
  ImagePath := '';
  hProcess := OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, False, ProcessId);
  if hProcess = 0 then
    Exit;
  try
    BufferLen := 1024;
    SetLength(Buffer, BufferLen);
    if QueryFullProcessImageNameW(hProcess, 0, Buffer, BufferLen) then
    begin
      SetLength(Buffer, BufferLen);
      ImagePath := Buffer;
      Result := True;
    end;
  finally
    CloseHandle(hProcess);
  end;
end;

function IsPathInInstallDir(const ImagePath, InstallDirLower: string): Boolean;
var
  ImageLower: string;
begin
  ImageLower := Lowercase(ImagePath);
  Result := (Length(ImageLower) > Length(InstallDirLower)) and
            (Copy(ImageLower, 1, Length(InstallDirLower)) = InstallDirLower);
end;

function HasRunningGuiProcessInInstallDir(const InstallDirLower: string; CurrentPid: DWORD): Boolean;
var
  hSnapshot: DWORD;
  Pe: TProcessEntry32;
  ImagePath, FileName: string;
begin
  Result := False;
  hSnapshot := CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
  if (hSnapshot = 0) or (hSnapshot = INVALID_HANDLE_VALUE) then
    Exit;
  try
    Pe.dwSize := SizeOf(Pe);
    if Process32FirstW(hSnapshot, Pe) then
    begin
      repeat
        if Pe.th32ProcessID <> CurrentPid then
        begin
          if GetProcessImagePath(Pe.th32ProcessID, ImagePath) and
             IsPathInInstallDir(ImagePath, InstallDirLower) then
          begin
            FileName := Lowercase(ExtractFileName(ImagePath));
            if (FileName = 'phonedesk.exe') or (FileName = 'teams-phonemanager.exe') then
            begin
              Result := True;
              Break;
            end;
          end;
        end;
      until not Process32NextW(hSnapshot, Pe);
    end;
  finally
    CloseHandle(hSnapshot);
  end;
end;

function TerminateProcessesInInstallDir(const InstallDirLower: string; CurrentPid: DWORD): Boolean;
var
  hSnapshot, hProcess: DWORD;
  Pe: TProcessEntry32;
  ImagePath: string;
begin
  Result := False;
  hSnapshot := CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
  if (hSnapshot = 0) or (hSnapshot = INVALID_HANDLE_VALUE) then
    Exit;
  try
    Pe.dwSize := SizeOf(Pe);
    if Process32FirstW(hSnapshot, Pe) then
    begin
      repeat
        if Pe.th32ProcessID <> CurrentPid then
        begin
          if GetProcessImagePath(Pe.th32ProcessID, ImagePath) and
             IsPathInInstallDir(ImagePath, InstallDirLower) then
          begin
            Log(Format('Stopping process locking install directory: %s (PID %d)', [ImagePath, Pe.th32ProcessID]));
            hProcess := OpenProcess(PROCESS_TERMINATE or SYNCHRONIZE, False, Pe.th32ProcessID);
            if hProcess <> 0 then
            begin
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
          end;
        end;
      until not Process32NextW(hSnapshot, Pe);
    end;
  finally
    CloseHandle(hSnapshot);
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
