#define MyAppName "HardwareMonitorService"
#ifndef MyAppVersion
  #define MyAppVersion "0.0.0"
#endif

#define MyServiceName "HardwareMonitorService"

[Setup]
AppId={{7C2A5B2A-7E7A-4C6A-8A1B-9D7A4C5C2F31}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=gitleej
DefaultDirName={commonpf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\dist\setup
OutputBaseFilename={#MyAppName}-{#MyAppVersion}-setup
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
UsePreviousAppDir=yes
SetupLogging=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppName}.exe

[Languages]
Name: "chs"; MessagesFile: "compiler:Default.isl"

[Dirs]
Name: "{app}\conf"
Name: "{app}\data"

[Files]
Source: "..\HardwareMonitorService\bin\InstallerRelease\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb,*.xml,*.db,*.db-*,*.log,conf\*,data\*,scripts\*"
Source: "..\HardwareMonitorService\bin\InstallerRelease\conf\*.json"; DestDir: "{app}\conf"; Flags: onlyifdoesntexist uninsneveruninstall
Source: "..\HardwareMonitorService\Scripts\*.bat"; DestDir: "{app}\scripts"; Flags: ignoreversion

[Code]
function RunSc(const Args: string): Integer;
var
  ExitCode: Integer;
begin
  if not Exec(ExpandConstant('{sys}\sc.exe'), Args, '', SW_HIDE, ewWaitUntilTerminated, ExitCode) then
    RaiseException(SysErrorMessage(ExitCode));
  Result := ExitCode;
end;

const
  ServiceStopped = 1;
  ServiceStartPending = 2;
  ServiceRunning = 4;
  ServicePaused = 7;
  ServiceNotFound = 1060;
  ServiceNotActive = 1062;

type
  TServiceStatus = record
    ServiceType, CurrentState, ControlsAccepted, Win32ExitCode: Cardinal;
    ServiceSpecificExitCode, CheckPoint, WaitHint, ProcessId, ServiceFlags: Cardinal;
  end;

function OpenSCManager(Machine, Database: Integer; Access: Cardinal): THandle;
  external 'OpenSCManagerW@advapi32.dll stdcall';
function OpenService(Manager: THandle; Name: String; Access: Cardinal): THandle;
  external 'OpenServiceW@advapi32.dll stdcall';
function QueryServiceStatusEx(Service: THandle; Level: Cardinal; var Status: TServiceStatus;
  BufferSize: Cardinal; var Required: Cardinal): Boolean;
  external 'QueryServiceStatusEx@advapi32.dll stdcall';
function CloseServiceHandle(Handle: THandle): Boolean;
  external 'CloseServiceHandle@advapi32.dll stdcall';

function MonitorStatus: TServiceStatus;
var
  Manager, Service: THandle;
  Required: Cardinal;
  ErrorCode: Integer;
begin
  Manager := OpenSCManager(0, 0, $0001);  { SC_MANAGER_CONNECT }
  if Manager = 0 then
    RaiseException(SysErrorMessage(DLLGetLastError));
  try
    Service := OpenService(Manager, '{#MyServiceName}', $0004);  { SERVICE_QUERY_STATUS }
    if Service = 0 then
    begin
      ErrorCode := DLLGetLastError;
      if ErrorCode <> ServiceNotFound then
        RaiseException(SysErrorMessage(ErrorCode));
      Result.CurrentState := ServiceNotFound;
      Exit;
    end;
    try
      if not QueryServiceStatusEx(Service, 0, Result, SizeOf(Result), Required) then
        RaiseException(SysErrorMessage(DLLGetLastError));

    finally
      CloseServiceHandle(Service);
    end;
  finally
    CloseServiceHandle(Manager);
  end;
end;

function OpenProcess(Access: Cardinal; InheritHandle: Boolean; PID: Cardinal): THandle;
  external 'OpenProcess@kernel32.dll stdcall';
function QueryFullProcessImageName(Process: THandle; Flags: Cardinal; Buffer: String; var Size: Cardinal): Boolean;
  external 'QueryFullProcessImageNameW@kernel32.dll stdcall';
function TerminateProcess(Process: THandle; ExitCode: Cardinal): Boolean;
  external 'TerminateProcess@kernel32.dll stdcall';
function WaitForSingleObject(Handle: THandle; Milliseconds: Cardinal): Cardinal;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';

{ Hold the original service process handle across STOP_PENDING. Never kill by image name. }
function PinMonitorProcess(const Status: TServiceStatus): THandle;
var
  Current: TServiceStatus;
  Process: THandle;
  Image, RegisteredPath: String;
  Size: Cardinal;
begin
  Result := 0;
  if ((Status.ServiceType and $30) <> $10) or (Status.ProcessId = 0) then Exit;
  Process := OpenProcess($101001, False, Status.ProcessId);
  if Process = 0 then Exit;
  try
    Current := MonitorStatus;
    if (Current.ProcessId <> Status.ProcessId) or
       ((Current.CurrentState <> ServiceRunning) and (Current.CurrentState <> ServicePaused)) then Exit;
    if not RegQueryStringValue(HKLM, 'SYSTEM\CurrentControlSet\Services\{#MyServiceName}', 'ImagePath', RegisteredPath) then Exit;
    RegisteredPath := ExpandFileName(RemoveQuotes(Trim(RegisteredPath)));
    Size := 32768;
    SetLength(Image, Size);
    if not QueryFullProcessImageName(Process, 0, Image, Size) then Exit;
    SetLength(Image, Size);
    if (CompareText(ExtractFileName(Image), '{#MyAppName}.exe') <> 0) or
       (CompareText(Image, RegisteredPath) <> 0) then Exit;
    Result := Process;
    Log(Format('Pinned {#MyServiceName} PID %d for the stop timeout.', [Status.ProcessId]));
  finally
    if Result = 0 then CloseHandle(Process);
  end;
end;

var
  RestoreStartMode: String;

procedure RestoreServiceMode;
var
  ExitCode: Integer;
begin
  if RestoreStartMode = '' then Exit;
  ExitCode := RunSc('config "{#MyServiceName}" start= ' + RestoreStartMode);
  if (ExitCode <> 0) and (ExitCode <> ServiceNotFound) then
    RaiseException(SysErrorMessage(ExitCode));
  RestoreStartMode := '';
end;

procedure ForceMonitorExit(Process: THandle; PID: Cardinal);
var
  Status: TServiceStatus;
  StartMode, Delayed: Cardinal;
  ServiceKey: String;
  ExitCode: Integer;
begin
  if (Process = 0) or (WaitForSingleObject(Process, 0) <> 258) then
    RaiseException('No verified service process is available for forced shutdown.');
  Status := MonitorStatus;
  if (Status.ProcessId <> PID) or ((Status.ServiceType and $30) <> $10) then
    RaiseException('The service identity changed while waiting for shutdown.');

  { Suppress SCM failure recovery during file replacement. }
  ServiceKey := 'SYSTEM\CurrentControlSet\Services\{#MyServiceName}';
  if not RegQueryDWordValue(HKLM, ServiceKey, 'Start', StartMode) then
    RaiseException('Cannot read the service start mode.');
  case StartMode of
    2: begin
         RestoreStartMode := 'auto';
         if RegQueryDWordValue(HKLM, ServiceKey, 'DelayedAutoStart', Delayed) and (Delayed = 1) then
           RestoreStartMode := 'delayed-auto';
       end;
    3: RestoreStartMode := 'demand';
    4: RestoreStartMode := 'disabled';
  else
    RaiseException('Unsupported service start mode.');
  end;
  ExitCode := RunSc('config "{#MyServiceName}" start= disabled');
  if ExitCode <> 0 then
    RaiseException(SysErrorMessage(ExitCode));

  Log(Format('Graceful stop timed out. Forcing {#MyServiceName} PID %d to exit.', [PID]));
  if not TerminateProcess(Process, 1) then
    if WaitForSingleObject(Process, 0) <> 0 then
      RaiseException(SysErrorMessage(DLLGetLastError));
  if WaitForSingleObject(Process, 15000) <> 0 then
    RaiseException('The service process did not exit after forced shutdown.');
end;

function MonitorFileReleased: Boolean;
var
  FileName: String;
  ServiceFile: TFileStream;
begin
  FileName := ExpandConstant('{app}\{#MyAppName}.exe');
  Result := not FileExists(FileName);
  if Result then Exit;
  try
    ServiceFile := TFileStream.Create(FileName, fmOpenReadWrite or fmShareExclusive);
    ServiceFile.Free;
    Result := True;
  except
    Result := False;
  end;
end;

function MonitorStopped(const Status: TServiceStatus): Boolean;
begin
  Result := (Status.CurrentState = ServiceStopped) or (Status.CurrentState = ServiceNotFound);
end;

procedure StopMonitor(AllowForce: Boolean);
var
  Attempt, ExitCode: Integer;
  Status: TServiceStatus;
  Process: THandle;
  PID: Cardinal;
  StopSent: Boolean;
begin
  Process := 0;
  PID := 0;
  StopSent := False;
  try
    for Attempt := 0 to 120 do
    begin
      Status := MonitorStatus;
      if MonitorStopped(Status) then
      begin
        if MonitorFileReleased then Break;
      end
      else if not StopSent and ((Status.CurrentState = ServiceRunning) or (Status.CurrentState = ServicePaused)) then
      begin
        if AllowForce then
        begin
          PID := Status.ProcessId;
          Process := PinMonitorProcess(Status);
        end;
        Log('HardwareMonitorService: requesting graceful stop before file installation.');
        ExitCode := RunSc('stop "{#MyServiceName}"');
        if (ExitCode <> 0) and (ExitCode <> ServiceNotFound) and (ExitCode <> ServiceNotActive) then
          RaiseException(SysErrorMessage(ExitCode));
        StopSent := True;
      end;
      if Attempt < 120 then Sleep(500);
    end;

    if not MonitorStopped(Status) and AllowForce and StopSent then
    begin
      ForceMonitorExit(Process, PID);
      for Attempt := 1 to 30 do
      begin
        Status := MonitorStatus;
        if MonitorStopped(Status) and MonitorFileReleased then Break;
        Sleep(500);
      end;
    end;
    if not MonitorStopped(Status) or not MonitorFileReleased then
      RaiseException('HardwareMonitorService is still active or the executable is locked.');
    Log('HardwareMonitorService: service stopped or absent, executable released.');
  finally
    if Process <> 0 then CloseHandle(Process);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  try
    StopMonitor(True);
  except
    Result := GetExceptionMessage;
    RestoreServiceMode;
    Log('Installation blocked: ' + Result);
  end;
end;

procedure StartMonitor;
var
  ExitCode, Attempt: Integer;
  Status: TServiceStatus;
begin
  ExitCode := RunSc('start "{#MyServiceName}"');
  if ExitCode <> 0 then
    RaiseException(SysErrorMessage(ExitCode));
  for Attempt := 1 to 60 do
  begin
    Status := MonitorStatus;
    if Status.CurrentState = ServiceRunning then
    begin
      Log('HardwareMonitorService: running.');
      Exit;
    end;
    if Status.CurrentState <> ServiceStartPending then
      RaiseException('HardwareMonitorService failed to start. Check the service log.');
    Sleep(500);
  end;
  RaiseException('HardwareMonitorService startup timed out.');
end;


procedure CurStepChanged(CurStep: TSetupStep);
var
  Args: String;
  ExitCode: Integer;
begin
  if CurStep = ssPostInstall then
  begin
    Args := '"{#MyServiceName}" binPath= "\"' + ExpandConstant('{app}\HardwareMonitorService.exe') + '\"" start= auto';
    ExitCode := RunSc('create ' + Args);
    if ExitCode = 1073 then
      ExitCode := RunSc('config ' + Args);
    if ExitCode <> 0 then
      RaiseException(SysErrorMessage(ExitCode));
    RestoreStartMode := '';
    StartMonitor;
  end;
end;

procedure DeinitializeSetup;
begin
  RestoreServiceMode;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    StopMonitor(False);
    RunSc('delete "{#MyServiceName}"');
  end;
end;
