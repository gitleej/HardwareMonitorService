#define MyAppName "HardwareMonitorService"
#ifndef MyAppVersion
  #define MyAppVersion "0.0.0"
#endif

#define MyServiceName "HardwareMonitorService"

[Setup]
AppId={{7C2A5B2A-7E7A-4C6A-8A1B-9D7A4C5C2F31}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=YourCompany
DefaultDirName={commonpf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\dist\setup
OutputBaseFilename={#MyAppName}-{#MyAppVersion}-setup
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
UsePreviousAppDir=no
SetupLogging=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppName}.exe

[Languages]
Name: "chs"; MessagesFile: "compiler:Default.isl"

[Dirs]
Name: "{app}\conf"
Name: "{app}\data"

[Files]
Source: "..\HardwareMonitorService\bin\Release\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb,*.xml"
Source: "..\HardwareMonitorService\conf\*"; DestDir: "{app}\conf"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\HardwareMonitorService\Scripts\*"; DestDir: "{app}\scripts"; Flags: ignoreversion recursesubdirs createallsubdirs

[Code]
procedure RunCmd(const CmdLine: string);
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{cmd}'), '/C ' + CmdLine, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    Sleep(1000);
    RunCmd('sc stop "' + '{#MyServiceName}' + '"');
    Sleep(1000);
    RunCmd('sc delete "' + '{#MyServiceName}' + '"');
    Sleep(1000);
    RunCmd('sc create "' + '{#MyServiceName}' + '" binPath= "' + ExpandConstant('{app}\HardwareMonitorService.exe') + '" start= auto DisplayName= "' + '{#MyServiceName}' + '"');
    Sleep(1000);
    RunCmd('sc start "' + '{#MyServiceName}' + '"');
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    RunCmd('sc stop "' + '{#MyServiceName}' + '"');
    Sleep(1000);
    RunCmd('sc delete "' + '{#MyServiceName}' + '"');
  end;
end;