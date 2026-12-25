#ifndef AppVersion
  #error AppVersion is required
#endif
#ifndef PayloadDir
  #error PayloadDir is required
#endif

[Setup]
AppId={{F80B3DF4-173D-4C04-BDD1-ECCC5ADE8CF3}
AppName=ModernRemote
AppVersion={#AppVersion}
AppPublisher=ModernRemote
AppPublisherURL=https://github.com/dameng324/ModernRemote
AppUpdatesURL=https://github.com/dameng324/ModernRemote/releases
DefaultDirName={localappdata}\Programs\ModernRemote
DefaultGroupName=ModernRemote
PrivilegesRequired=lowest
MinVersion=10.0.22000
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
DisableProgramGroupPage=yes
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
UninstallDisplayIcon={app}\ModernRemote.exe
SetupIconFile=..\src\ModernRemote.Windows\Assets\ModernRemote.ico
OutputBaseFilename=ModernRemote-{#AppVersion}-win-x64-setup
CloseApplications=no
RestartApplications=no

[Files]
Source: "{#PayloadDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[INI]
Filename: "{app}\ModernRemote.install.ini"; Section: "Installer"; Key: "Managed"; String: "1"

[UninstallDelete]
Type: files; Name: "{app}\ModernRemote.install.ini"

[Icons]
Name: "{group}\ModernRemote"; Filename: "{app}\ModernRemote.exe"

[Run]
Filename: "{app}\ModernRemote.exe"; Description: "Launch ModernRemote"; Flags: postinstall nowait skipifsilent
Filename: "{app}\ModernRemote.exe"; Flags: nowait skipifnotsilent; Check: StartedForUpdate

[Code]
function OpenProcess(Access: Cardinal; InheritHandle: Integer; ProcessId: Cardinal): THandle;
  external 'OpenProcess@kernel32.dll stdcall';
function WaitForSingleObject(Handle: THandle; Milliseconds: Cardinal): Cardinal;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): Integer;
  external 'CloseHandle@kernel32.dll stdcall';

function UpdateProcessId(): Integer;
begin
  Result := StrToIntDef(ExpandConstant('{param:WAITPID|0}'), 0);
end;

function StartedForUpdate(): Boolean;
begin
  Result := UpdateProcessId() > 0;
end;

function InitializeSetup(): Boolean;
var
  Previous: THandle;
begin
  Result := True;
  if StartedForUpdate() then
  begin
    Previous := OpenProcess($00100000, 0, UpdateProcessId());
    if Previous <> 0 then
    begin
      Result := WaitForSingleObject(Previous, 30000) = 0;
      CloseHandle(Previous);
      if not Result then
        MsgBox('Close ModernRemote and run the installer again.', mbError, MB_OK);
    end;
  end;
end;
