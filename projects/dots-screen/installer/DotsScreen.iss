#define FullBodyVersion GetVersionNumbersString(AddBackslash(SourcePath) + "..\dist\DotsScreen.exe")
#define BodyVersion Copy(FullBodyVersion, 1, Len(FullBodyVersion) - 2)

[Setup]
AppId={{7B9628E4-E854-4EA0-9AF7-AB678163C6D1}
AppName=Dots Body
AppVersion={#BodyVersion}
AppPublisher=Dots Helpers
DefaultDirName={code:GetDefaultDir}
; Keep the standard per-user path so the MCP and skill can find the desktop app.
DefaultGroupName=Dots Body
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\release
OutputBaseFilename=DotsBody-Setup
SetupIconFile=..\assets\dots-screen.ico
UninstallDisplayIcon={app}\DotsScreen.exe
WizardStyle=modern dark polar
WizardImageFile=..\assets\setup-banner.bmp
DisableWelcomePage=no
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
CloseApplicationsFilterExcludes=DotsScreen.Mcp.exe
RestartApplications=no
ChangesAssociations=no

[Messages]
WelcomeLabel2=Install Dots Body, a Windows companion for desktop vision, keyboard and mouse automation, and reusable recipes.%n%nSetup can also register its local Codex connection.
FinishedLabel=Open Dots Body from Start. If you connected Codex, refresh its MCP servers or restart it, then start a new local chat.%n%nOpen README.md in the installation folder for setup and troubleshooting.

[Tasks]
Name: "startup"; Description: "Start screen capture in the tray at Windows sign-in"; Flags: unchecked
Name: "connector"; Description: "Register the local MCP server with Codex"
Name: "plugin"; Description: "Add the Dots Body skill and local helper to Codex"
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\dist\DotsScreen.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\DotsScreen.Mcp.exe"; DestDir: "{app}"; Flags: ignoreversion; BeforeInstall: PreserveConnector
Source: "..\dist\DotsScreen.SetupTools.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\dots-net-tools.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\assets\dots-screen.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\CHANGELOG.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\PERSISTENT-SETTINGS.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\dots-body-plugin\dist\marketplace\*"; DestDir: "{app}\plugin"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Dots Body"; Filename: "{app}\DotsScreen.exe"; IconFilename: "{app}\dots-screen.ico"
Name: "{autodesktop}\Dots Body"; Filename: "{app}\DotsScreen.exe"; IconFilename: "{app}\dots-screen.ico"; Tasks: desktopicon

[InstallDelete]
Type: files; Name: "{autoprograms}\Dots Screen.lnk"
Type: files; Name: "{autodesktop}\Dots Screen.lnk"
Type: files; Name: "{autoprograms}\dots-body.lnk"
Type: files; Name: "{autodesktop}\dots-body.lnk"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "DotsScreen"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\DotsScreen.SetupTools.exe"; Parameters: "startup-sync {code:StartupChoice}"; Flags: runhidden waituntilterminated
Filename: "{app}\DotsScreen.SetupTools.exe"; Parameters: "register"; Tasks: connector; Flags: runhidden waituntilterminated
Filename: "{app}\DotsScreen.SetupTools.exe"; Parameters: "plugin-register"; Tasks: plugin; Flags: runhidden waituntilterminated; AfterInstall: VerifyPluginRegistration
Filename: "{app}\DotsScreen.exe"; Parameters: "--tray --start"; Description: "Open Dots Body"; Flags: nowait postinstall skipifsilent unchecked

[UninstallRun]
Filename: "{app}\DotsScreen.SetupTools.exe"; Parameters: "plugin-unregister"; Flags: runhidden waituntilterminated skipifdoesntexist; RunOnceId: "RemoveOwnedLocalPlugin"
Filename: "{app}\DotsScreen.SetupTools.exe"; Parameters: "unregister"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveOwnedMcpEntry"

[UninstallDelete]
Type: files; Name: "{app}\connector-status.json"
Type: files; Name: "{app}\DotsScreen.Mcp.retired-*.exe"
Type: files; Name: "{app}\plugin\plugin-status.json"

[Code]
var RetiredConnector: String;

procedure PreserveConnector();
var CurrentPath, BackupPath: String; Number: Integer;
begin
  CurrentPath := ExpandConstant('{app}\DotsScreen.Mcp.exe');
  if (RetiredConnector <> '') or (not FileExists(CurrentPath)) then Exit;

  { Keep an open stdio connection alive while replacing its executable. }
  Number := 0;
  repeat
    Number := Number + 1;
    BackupPath := ExpandConstant('{app}\DotsScreen.Mcp.retired-') + IntToStr(Number) + '.exe';
  until not FileExists(BackupPath);
  if not RenameFile(CurrentPath, BackupPath) then
    RaiseException('Could not move the existing Dots Body connector to install its update.');
  RetiredConnector := BackupPath;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var FindRec: TFindRec;
begin
  if CurStep <> ssDone then Exit;
  if FindFirst(ExpandConstant('{app}\DotsScreen.Mcp.retired-*.exe'), FindRec) then
    try
      repeat
        { Windows keeps each retired executable on disk while its session is open. }
        if FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY = 0 then
          DeleteFile(ExpandConstant('{app}\') + FindRec.Name);
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
end;

procedure DeinitializeSetup();
var CurrentPath: String;
begin
  if RetiredConnector = '' then Exit;
  CurrentPath := ExpandConstant('{app}\DotsScreen.Mcp.exe');
  if not FileExists(CurrentPath) then
    if not RenameFile(RetiredConnector, CurrentPath) then
      Log('Could not restore connector from ' + RetiredConnector);
end;

function StartupChoice(Param: String): String;
begin
 if WizardIsTaskSelected('startup') then Result := '1' else Result := '0';
end;

procedure VerifyPluginRegistration();
var Status: AnsiString;
begin
 if LoadStringFromFile(ExpandConstant('{app}\plugin\plugin-status.json'), Status) then
  if Pos('"installed":true', String(Status)) > 0 then Exit;
 Log('Dots Body installed. Codex skill registration needs attention. See plugin\plugin-status.json.');
 WizardForm.FinishedLabel.Caption := 'Dots Body installed. Codex skill registration needs attention.' + #13#10 + #13#10 +
  'Install or update Codex, then follow the registration steps in README.md.';
end;

function GetDefaultDir(Param: String): String;
begin
  Result := ExpandConstant('{%USERPROFILE}\Applications\DotsScreen');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var VersionMS, VersionLS: Cardinal; ResultCode: Integer; Helper: String;
begin
 Result := ''; Helper := ExpandConstant('{app}\DotsScreen.SetupTools.exe');
 if FileExists(Helper) and GetVersionNumbers(Helper, VersionMS, VersionLS) then
  if VersionMS >= 18 then
   if (not Exec(Helper, 'stop-app', '', SW_HIDE, ewWaitUntilTerminated, ResultCode)) or (ResultCode <> 0) then
    Result := 'Dots Body could not exit cleanly. Exit it from the tray, then retry.';
end;

function InitializeUninstall(): Boolean;
var ResultCode: Integer;
begin
 Result := Exec(ExpandConstant('{app}\DotsScreen.SetupTools.exe'), 'stop-app', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
 Result := Result and (ResultCode = 0);
 if not Result then Log('Dots Body could not exit; uninstall cancelled before file removal.');
end;
