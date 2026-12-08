#ifndef AppVersion
  #define AppVersion "1.0.7"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\publish\win-x64"
#endif
[Setup]
AppId={{876092DA-E79E-4DE8-A8F2-44237C0A73BC}
AppName=Bunny
AppVersion={#AppVersion}
AppPublisher=Builder-69g6f
AppPublisherURL=https://github.com/Builder-69g6f/Bunny
AppSupportURL=https://github.com/Builder-69g6f/Bunny/issues
AppUpdatesURL=https://github.com/Builder-69g6f/Bunny/releases
DefaultDirName={autopf}\Bunny
DefaultGroupName=Bunny
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..\artifacts\installer
OutputBaseFilename=Bunny-Setup-{#AppVersion}-win-x64
SetupIconFile=..\src\Bunny.App\Assets\bunny.ico
UninstallDisplayIcon={app}\Bunny.exe
LicenseFile=..\LICENSE
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
CloseApplicationsFilter=Bunny.exe
RestartApplications=no
SetupLogging=yes
UninstallLogging=yes
[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[UninstallDelete]
Type: files; Name: "{app}\install-scope.txt"
Type: dirifempty; Name: "{app}"
[Icons]
Name: "{group}\Bunny"; Filename: "{app}\Bunny.exe"; WorkingDir: "{app}"; IconFilename: "{app}\Bunny.exe"
[Registry]
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\Bunny.Production.exe"; ValueType: string; ValueName: ""; ValueData: "{app}\Bunny.exe"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Bunny.Production"; ValueData: """{app}\Bunny.exe"" --background"; Flags: uninsdeletevalue
[Run]
Filename: "{app}\Bunny.exe"; Description: "Open Bunny settings"; Flags: nowait postinstall skipifsilent runasoriginaluser; Check: not IsUpdate
Filename: "{app}\Bunny.exe"; Flags: nowait runasoriginaluser; Check: IsUpdate
[Code]
function IsUpdate: Boolean;
begin
  Result := ExpandConstant('{param:UPDATE|0}') <> '0';
end;
procedure CurStepChanged(CurStep: TSetupStep);
var Scope: String;
begin
  if CurStep = ssPostInstall then begin
    if IsAdminInstallMode then Scope := 'machine' else Scope := 'user';
    SaveStringToFile(ExpandConstant('{app}\install-scope.txt'), Scope, False);
  end;
end;
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var ResultCode: Integer;
begin
  if CurUninstallStep = usUninstall then begin
    if not Exec(ExpandConstant('{app}\Bunny.exe'), '--request-exit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) or (ResultCode <> 0) then begin
      if not UninstallSilent then MsgBox('Bunny could not finish closing. Close Bunny from its tray menu before uninstalling.', mbError, MB_OK);
      Abort;
    end;
    if not UninstallSilent then
      if MsgBox('Also delete Bunny keys, preferences and recordings for the Windows account running this uninstaller?' + #13#10 +
        'Data location: ' + ExpandConstant('{localappdata}\Bunny.Production') + #13#10 +
        'Other users and personal Bunny data will be kept.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        if not Exec(ExpandConstant('{app}\Bunny.exe'), '--purge-user-data', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) or (ResultCode <> 0) then
          MsgBox('Some user data could not be removed. Close Bunny and remove only your Bunny.Production data folder manually.', mbError, MB_OK);
      end;
  end;
end;
