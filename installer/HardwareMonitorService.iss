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

procedure StopMonitor;
var
  ExitCode, Attempt: Integer;
  FileName: String;
  ServiceFile: TFileStream;
begin
  ExitCode := RunSc('stop "{#MyServiceName}"');
  if (ExitCode <> 0) and (ExitCode <> 1060) and (ExitCode <> 1062) then
    RaiseException(SysErrorMessage(ExitCode));

  FileName := ExpandConstant('{app}\{#MyAppName}.exe');
  if not FileExists(FileName) then
    Exit;
  { The service can report STOPPED before its executable is released. }
  for Attempt := 1 to 120 do
  begin
    try
      ServiceFile := TFileStream.Create(FileName, fmOpenReadWrite or fmShareExclusive);
      ServiceFile.Free;
      Exit;
    except
      if Attempt = 120 then
        RaiseException('Service executable is still in use: ' + FileName);
    end;
    Sleep(500);
  end;
end;
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  StopMonitor;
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
    ExitCode := RunSc('start "{#MyServiceName}"');
    if ExitCode <> 0 then
      RaiseException(SysErrorMessage(ExitCode));
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    StopMonitor;
    RunSc('delete "{#MyServiceName}"');
  end;
end;
