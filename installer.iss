; Inno Setup Script for SyncSecure 22 (Stable Installer Edition)
; Matches RDP Shadow style and installation architecture (x64 / AMD64 Windows)

#define MyAppName "SyncSecure 22"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "SyncSecure"
#define MyAppExeName "SyncSecure22.exe"

[Setup]
AppId={{8F4E2C1A-9B3D-4E7F-A1C5-22D9B8E40122}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName}
UninstallDisplayName={#MyAppName}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\SyncSecure 22
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
LicenseFile=TERMS_AND_CONDITIONS.txt
OutputDir=Stable
OutputBaseFilename=SyncSecure22_v1.0.0_Setup_x64_AMD
SetupIconFile=src\app.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
CloseApplications=yes
CloseApplicationsFilter=SyncSecure22.exe
#ifdef MySignTool
SignedUninstaller=yes
SignTool=signtool
#endif
UninstallDisplayIcon={app}\{#MyAppExeName}
VersionInfoVersion=1.0.0.0
VersionInfoCompany=SyncSecure
VersionInfoDescription=SyncSecure 22 Setup Wizard (x64 / AMD64)
VersionInfoProductName=SyncSecure 22
VersionInfoProductVersion=1.0.0.0

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "bin\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "src\app.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "TERMS_AND_CONDITIONS.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "README.txt"; DestDir: "{app}"; Flags: ignoreversion

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Icons]
Name: "{code:GetProgramsFolder}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app.ico"
Name: "{code:GetDesktopFolder}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
var
  InstallScopePage: TInputOptionWizardPage;
  LastScopeIndex: Integer;

procedure InitializeWizard;
begin
  // Create an integrated wizard page right after the Terms and Conditions (wpLicense) page
  InstallScopePage := CreateInputOptionPage(
    wpLicense,
    'Installation Scope',
    'Choose who this application should be installed for',
    'Please select whether you want to install SyncSecure 22 only for yourself or for all users on this computer:',
    True, False);

  // Option 0: Current User (Default)
  InstallScopePage.Add('Install for me only (Current user: ' + ExpandConstant('{username}') + ')');
  // Option 1: All Users
  InstallScopePage.Add('Install for all users of this computer');

  // Set default selection to Current User (Index 0)
  InstallScopePage.SelectedValueIndex := 0;
  LastScopeIndex := 0;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (InstallScopePage <> nil) and (CurPageID = InstallScopePage.ID) then
  begin
    if (InstallScopePage.SelectedValueIndex = 1) and (not IsAdmin) then
    begin
      MsgBox('Installing for all users requires administrator privileges.' + #13#10 +
             'Please right-click the Setup installer and select "Run as administrator", or choose "Install for me only".',
             mbInformation, MB_OK);
      Result := False;
      Exit;
    end;

    // Only update DirEdit when the user switches scope interactively so /DIR= in silent or CLI mode is preserved
    if (not WizardSilent) and (InstallScopePage.SelectedValueIndex <> LastScopeIndex) then
    begin
      if InstallScopePage.SelectedValueIndex = 1 then
        WizardForm.DirEdit.Text := ExpandConstant('{commonpf}\SyncSecure 22')
      else
        WizardForm.DirEdit.Text := ExpandConstant('{localappdata}\Programs\SyncSecure 22');
      LastScopeIndex := InstallScopePage.SelectedValueIndex;
    end;
  end;
end;

function GetProgramsFolder(Param: String): String;
begin
  if (InstallScopePage <> nil) and (InstallScopePage.SelectedValueIndex = 1) then
    Result := ExpandConstant('{commonprograms}')
  else
    Result := ExpandConstant('{userprograms}');
end;

function GetDesktopFolder(Param: String): String;
begin
  if (InstallScopePage <> nil) and (InstallScopePage.SelectedValueIndex = 1) then
    Result := ExpandConstant('{commondesktop}')
  else
    Result := ExpandConstant('{userdesktop}');
end;

function InitializeUninstall(): Boolean;
var
  ErrorCode: Integer;
begin
  Result := True;
  // Cleanly terminate any running SyncSecure 22 process so no binaries are locked in RAM (System32 absolute path)
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM SyncSecure22.exe /T', '', SW_HIDE, ewWaitUntilTerminated, ErrorCode);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  AppDataDir: String;
  FindRec: TFindRec;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    // Clean up any temporary files/caches in %APPDATA%\SyncSecure22 EXCEPT saved devices and known hosts
    AppDataDir := ExpandConstant('{userappdata}\SyncSecure22');
    if DirExists(AppDataDir) then
    begin
      if FindFirst(AppDataDir + '\*', FindRec) then
      begin
        try
          repeat
            if (FindRec.Name <> '.') and (FindRec.Name <> '..') and
               (CompareText(FindRec.Name, 'devices.json') <> 0) and
               (CompareText(FindRec.Name, 'devices.json.bak') <> 0) and
               (CompareText(FindRec.Name, 'known_hosts.json') <> 0) and
               (CompareText(FindRec.Name, 'known_hosts.json.bak') <> 0) then
            begin
              if (FindRec.Attributes and FILE_ATTRIBUTE_REPARSE_POINT) <> 0 then
                // Never recurse into symlinks/junctions; unlink reparse directory safely if needed without DelTree recursion
                Continue;
              if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
                DelTree(AppDataDir + '\' + FindRec.Name, True, True, True)
              else
                DeleteFile(AppDataDir + '\' + FindRec.Name);
            end;
          until not FindNext(FindRec);
        finally
          FindClose(FindRec);
        end;
      end;
    end;
  end;
end;
