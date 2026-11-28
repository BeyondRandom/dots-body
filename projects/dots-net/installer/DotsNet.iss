[Setup]
AppId={{A925AD8A-E536-4BC6-8A88-6E4238913990}
AppName=Dots Net
AppVersion=0.17.0
AppPublisher=Dots Helpers
DefaultDirName={code:GetDefaultDir}
DefaultGroupName=Dots Net
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\release
OutputBaseFilename=DotsNet-Setup
SetupIconFile=..\assets\dots-net.ico
UninstallDisplayIcon={app}\resources\app\assets\dots-net.ico
WizardStyle=modern dark polar
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=yes
RestartApplications=no

[Files]
Source: "..\dist\DotsNet\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[InstallDelete]
Type: files; Name: "{autoprograms}\Dots Net.lnk"
Type: files; Name: "{autodesktop}\Dots Net.lnk"

[Registry]
; Body is the single startup entry; it launches its browser component on demand.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "DotsNet"; Flags: deletevalue

[Run]
Filename: "{%USERPROFILE}\Applications\DotsScreen\DotsScreen.exe"; Parameters: "--tray --start"; Flags: nowait postinstall skipifsilent skipifdoesntexist; Check: ShouldRestartBody

[Code]
var RestartBody: Boolean;
function ShouldRestartBody(): Boolean;
begin Result := RestartBody; end;
function StopBodyHost(): Boolean;
var Helper: String; VersionMS, VersionLS: Cardinal; ResultCode: Integer;
begin
 Result := True; Helper := ExpandConstant('{%USERPROFILE}\Applications\DotsScreen\DotsScreen.SetupTools.exe');
 if FileExists(Helper) and GetVersionNumbers(Helper, VersionMS, VersionLS) then
  if VersionMS >= 18 then begin
   Result := Exec(Helper, 'stop-app', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
   Result := Result and (ResultCode = 0);
   if Result then RestartBody := True;
  end;
end;
function GetDefaultDir(Param: String): String;
begin
 Result := ExpandConstant('{%USERPROFILE}\Applications\DotsNet');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var ResultCode: Integer;
begin
 Result := '';
 if not StopBodyHost() then begin Result := 'Dots Body could not exit. Exit it from the tray, then retry.'; Exit; end;
 if FileExists(ExpandConstant('{app}\resources\app\src\lifecycle.js')) then
  if (not Exec(ExpandConstant('{app}\DotsNet.exe'), '--quit-for-update', '', SW_HIDE, ewWaitUntilTerminated, ResultCode)) or (ResultCode <> 0) then
   Result := 'Dots Net could not exit cleanly. Close its viewer and retry after exiting Dots Body.';
end;

function InitializeUninstall(): Boolean;
var ResultCode: Integer;
begin
 Result := StopBodyHost();
 if not Result then Exit;
 Result := Exec(ExpandConstant('{app}\DotsNet.exe'), '--quit-for-update', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
 Result := Result and (ResultCode = 0);
 if not Result then Log('Dots Net could not exit; uninstall cancelled before file removal.');
end;

procedure DeinitializeUninstall();
var ResultCode: Integer;
begin
 if RestartBody and FileExists(ExpandConstant('{%USERPROFILE}\Applications\DotsScreen\DotsScreen.exe')) then
  Exec(ExpandConstant('{%USERPROFILE}\Applications\DotsScreen\DotsScreen.exe'), '--tray --start', '', SW_HIDE, ewNoWait, ResultCode);
end;
