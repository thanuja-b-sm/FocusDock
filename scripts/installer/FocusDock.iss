#define AppName "FocusDock"
#define AppVersion "0.7.0"
#define AppPublisher "Junox Labs"
#define AppExeName "FocusDock.exe"
#define AppURL "https://github.com/thanuja-b-sm/FocusDock"

#define DotNetDesktopUrl "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe"
#define WinAppRuntimeUrl "https://aka.ms/windowsappsdk/2.7/latest/windowsappruntimeinstall-x64.exe"

[Setup]
AppId={{7A6D420D-EE20-4C53-B649-CAD30F4A9F34}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}
VersionInfoVersion={#AppVersion}.0
VersionInfoCompany={#AppPublisher}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableWelcomePage=no
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..\..\artifacts\installer
OutputBaseFilename=FocusDock-Setup-x64
SetupIconFile=..\..\src\FocusDock\Resources\FocusDock.ico
UninstallDisplayIcon={app}\{#AppExeName}
UninstallDisplayName={#AppName}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
CloseApplications=yes
CloseApplicationsFilter=FocusDock.exe,*.dll
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "startmenu"; Description: "Create a Start Menu shortcut"; GroupDescription: "Shortcuts:"
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked
Name: "startup"; Description: "Start FocusDock automatically when signing in to Windows"; GroupDescription: "Startup:"; Flags: unchecked

[Files]
Source: "..\..\artifacts\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"; IconFilename: "{app}\{#AppExeName}"; Tasks: startmenu
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; IconFilename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; ValueData: """{app}\{#AppExeName}"""; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(AppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
const
  AttrDirectory = $10;
  DotNetInstallerName = 'windowsdesktop-runtime-10-win-x64.exe';
  WinAppRuntimeInstallerName = 'WindowsAppRuntimeInstall-2.7-x64.exe';

var
  DownloadPage: TDownloadWizardPage;
  NeedDotNet10: Boolean;
  NeedWinAppSdk27: Boolean;

function HasDotNet10InRegistryKey(const RootKey: Integer; const SubKey: String): Boolean;
var
  Names: TArrayOfString;
  I: Integer;
  InstalledFlag: Cardinal;
begin
  Result := False;
  if not RegGetValueNames(RootKey, SubKey, Names) then
    Exit;

  for I := 0 to GetArrayLength(Names) - 1 do
  begin
    if (Pos('10.', Names[I]) = 1) and
       RegQueryDWordValue(RootKey, SubKey, Names[I], InstalledFlag) and
       (InstalledFlag = 1) then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

function IsDotNet10DesktopRuntimeInstalled(): Boolean;
var
  FindRec: TFindRec;
  SharedPath: String;
begin
  // Standard x64 .NET Desktop Runtime sharedfx registration keys
  if HasDotNet10InRegistryKey(
       HKLM64,
       'SOFTWARE\WOW6432Node\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App') or
     HasDotNet10InRegistryKey(
       HKLM64,
       'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App') then
  begin
    Result := True;
    Exit;
  end;

  // Filesystem verification fallback for C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App\10.*
  Result := False;
  SharedPath := ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*');
  if FindFirst(SharedPath, FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and AttrDirectory) <> 0 then
        begin
          Result := True;
          Exit;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

function HasAppModelPackagePrefix(const RootKey: Integer; const SubKey, Prefix, ArchToken: String): Boolean;
var
  SubKeys: TArrayOfString;
  I: Integer;
begin
  Result := False;
  if not RegGetSubkeyNames(RootKey, SubKey, SubKeys) then
    Exit;

  for I := 0 to GetArrayLength(SubKeys) - 1 do
  begin
    if (Pos(LowerCase(Prefix), LowerCase(SubKeys[I])) = 1) and
       (Pos(LowerCase(ArchToken), LowerCase(SubKeys[I])) > 0) then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

function IsWindowsAppRuntime27Installed(): Boolean;
var
  PackagesKey: String;
  ResultCode: Integer;
  PsArgs: String;
begin
  PackagesKey := 'Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages';

  if HasAppModelPackagePrefix(HKCU, PackagesKey, 'Microsoft.WindowsAppRuntime.2_2.7.', '_x64__') and
     HasAppModelPackagePrefix(HKCU, PackagesKey, 'MicrosoftCorporationII.WinAppRuntime.Main.2_2.7.', '_x64__') then
  begin
    Result := True;
    Exit;
  end;

  // Fallback check via Appx package query (handles all-user / provisioned installations)
  PsArgs :=
    '-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -Command "' +
    'if ((Get-AppxPackage -Name ''Microsoft.WindowsAppRuntime.2'' | Where-Object { $_.Architecture -eq ''X64'' -and $_.Version -like ''2.7.*'' }) -and ' +
    '(Get-AppxPackage -Name ''MicrosoftCorporationII.WinAppRuntime.Main.2'' | Where-Object { $_.Architecture -eq ''X64'' -and $_.Version -like ''2.7.*'' })) { exit 0 } else { exit 1 }"';

  Result :=
    Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), PsArgs, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and
    (ResultCode = 0);
end;

procedure InitializeWizard();
begin
  DownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), SetupMessage(msgPreparingDesc), nil);
  DownloadPage.ShowBaseNameInsteadOfUrl := True;
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
var
  PrereqInfo: String;
begin
  Result := '';
  if MemoDirInfo <> '' then
    Result := Result + MemoDirInfo + NewLine + NewLine;
  if MemoTasksInfo <> '' then
    Result := Result + MemoTasksInfo + NewLine + NewLine;

  PrereqInfo := '';
  if not IsDotNet10DesktopRuntimeInstalled() then
    PrereqInfo := PrereqInfo + Space + '.NET 10 Desktop Runtime (Windows x64) — will be downloaded and installed' + NewLine;
  if not IsWindowsAppRuntime27Installed() then
    PrereqInfo := PrereqInfo + Space + 'Windows App Runtime 2.7 (Windows x64) — will be downloaded and installed' + NewLine;

  if PrereqInfo <> '' then
    Result := Result + 'Required Runtimes to Install:' + NewLine + PrereqInfo + NewLine;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  ErrorMsg: String;
begin
  Result := True;

  if CurPageID <> wpReady then
    Exit;

  NeedDotNet10 := not IsDotNet10DesktopRuntimeInstalled();
  NeedWinAppSdk27 := not IsWindowsAppRuntime27Installed();

  if (not NeedDotNet10) and (not NeedWinAppSdk27) then
  begin
    Log('All required runtimes (.NET 10 Desktop Runtime x64 and Windows App Runtime 2.7 x64) are already installed.');
    Exit;
  end;

  DownloadPage.Clear;
  if NeedDotNet10 then
    DownloadPage.Add('{#DotNetDesktopUrl}', DotNetInstallerName, '');
  if NeedWinAppSdk27 then
    DownloadPage.Add('{#WinAppRuntimeUrl}', WinAppRuntimeInstallerName, '');

  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
      Result := True;
    except
      if DownloadPage.AbortedByUser then
        Log('Prerequisite download aborted by user.')
      else
      begin
        ErrorMsg := Format('Unable to download required Microsoft runtime (%s): %s%s%sPlease check your internet connection and try again.', [DownloadPage.LastBaseNameOrUrl, GetExceptionMessage, #13#10, #13#10]);
        SuppressibleMsgBox(ErrorMsg, mbCriticalError, MB_OK, IDOK);
      end;
      Result := False;
    end;
  finally
    DownloadPage.Hide;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  InstallerPath: String;
  ResultCode: Integer;
begin
  Result := '';

  if NeedDotNet10 then
  begin
    InstallerPath := ExpandConstant('{tmp}\') + DotNetInstallerName;
    if not FileExists(InstallerPath) then
    begin
      Result := 'The downloaded .NET 10 Desktop Runtime (x64) installer could not be found.';
      Exit;
    end;

    if not Exec(InstallerPath, '/install /quiet /norestart', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    begin
      Result := Format('Failed to launch .NET 10 Desktop Runtime (x64) installer (error %d).', [ResultCode]);
      Exit;
    end;

    if ResultCode = 3010 then
      NeedsRestart := True
    else if (ResultCode <> 0) and (ResultCode <> 1638) then
    begin
      Result := Format('.NET 10 Desktop Runtime (x64) installation failed with exit code %d. Please install it from {#DotNetDesktopUrl} and re-run FocusDock setup.', [ResultCode]);
      Exit;
    end;

    if not IsDotNet10DesktopRuntimeInstalled() then
    begin
      Result := '.NET 10 Desktop Runtime (x64) installation completed, but the runtime could not be verified on this machine.';
      Exit;
    end;
  end;

  if NeedWinAppSdk27 then
  begin
    InstallerPath := ExpandConstant('{tmp}\') + WinAppRuntimeInstallerName;
    if not FileExists(InstallerPath) then
    begin
      Result := 'The downloaded Windows App Runtime 2.7 (x64) installer could not be found.';
      Exit;
    end;

    if not Exec(InstallerPath, '--quiet', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    begin
      Result := Format('Failed to launch Windows App Runtime 2.7 (x64) installer (error %d).', [ResultCode]);
      Exit;
    end;

    if (ResultCode <> 0) and (not IsWindowsAppRuntime27Installed()) then
    begin
      Result := Format('Windows App Runtime 2.7 (x64) installation failed with exit code 0x%x (%d). Please install it from {#WinAppRuntimeUrl} and re-run FocusDock setup.', [ResultCode, ResultCode]);
      Exit;
    end;

    if not IsWindowsAppRuntime27Installed() then
    begin
      Result := 'Windows App Runtime 2.7 (x64) installation completed, but required 2.7 x64 packages could not be verified.';
      Exit;
    end;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ExistingRunValue: String;
  NewRunValue: String;
begin
  if CurStep = ssPostInstall then
  begin
    // Preserve any existing Windows startup preference when upgrading or relocating from an older path
    if RegQueryStringValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#AppName}', ExistingRunValue) then
    begin
      if Pos('--start-hidden', LowerCase(ExistingRunValue)) > 0 then
        NewRunValue := '"' + ExpandConstant('{app}\{#AppExeName}') + '" --start-hidden'
      else
        NewRunValue := '"' + ExpandConstant('{app}\{#AppExeName}') + '"';

      if CompareText(Trim(ExistingRunValue), NewRunValue) <> 0 then
        RegWriteStringValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#AppName}', NewRunValue);
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#AppName}');
  end;
end;
// User SQLite data (%LOCALAPPDATA%\FocusDock\data\focusdock.db) and settings (%LOCALAPPDATA%\FocusDock\settings.json)
// reside outside {app} and are intentionally preserved across upgrades and uninstalls.
