; Dynamic Island for Windows: installer (Inno Setup 6.5+)
; Build with: pwsh installer\build-installer.ps1   (publishes the app, then compiles this script)

#ifndef AppVersion
  #define AppVersion "3.0.0"
#endif
#define AppName "Dynamic Island"
#define AppExe "DynamicIsland.exe"
#define AppPublisher "Febin"
#define AppUrl "https://github.com/febin-ani/DynamicIsland-Windows"
; Microsoft's permanent link to the latest .NET 8 Desktop Runtime (x64).
#define RuntimeUrl "https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe"

[Setup]
; Keep AppId fixed forever: it is how upgrades and the uninstaller find this app.
AppId={{6F4B2C1E-9A7D-4E3B-8C51-2D0F7A9E4B13}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
VersionInfoVersion={#AppVersion}
VersionInfoDescription={#AppName} Setup

; Per-user install: no admin prompt, lands in %LOCALAPPDATA%\Programs\Dynamic Island.
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
UsePreviousAppDir=yes
UsePreviousTasks=yes

ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041

OutputDir=..\dist
OutputBaseFilename=DynamicIsland-Setup-{#AppVersion}
SetupIconFile=..\Assets\island.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=yes
; We close the running app ourselves (see PrepareToInstall), more gently than Restart Manager.
CloseApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "startup"; Description: "Start {#AppName} when I sign in to Windows"; GroupDescription: "Options:"
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Options:"; Flags: unchecked

[Files]
Source: "..\publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Same value the app's own "Start with Windows" toggle uses, so the two stay in sync.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "DynamicIsland"; ValueData: """{app}\{#AppExe}"""; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExe}"; Description: "Launch {#AppName} now"; Flags: nowait postinstall skipifsilent

[Code]
var
  RuntimePage: TDownloadWizardPage;

{ ---- .NET 8 Desktop Runtime ---- }

function HasDesktopRuntime8: Boolean;
var
  Names: TArrayOfString;
  I: Integer;
  FindRec: TFindRec;
begin
  Result := False;
  { Registry written by the official runtime installers }
  if RegGetValueNames(HKLM64, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App', Names) then
    for I := 0 to GetArrayLength(Names) - 1 do
      if Copy(Names[I], 1, 2) = '8.' then
      begin
        Result := True;
        Exit;
      end;
  { Fallback: look at the shared framework folder }
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\8.*'), FindRec) then
  begin
    Result := True;
    FindClose(FindRec);
  end;
end;

procedure InitializeWizard;
begin
  RuntimePage := CreateDownloadPage('Installing .NET 8 Desktop Runtime',
    '{#AppName} needs the .NET 8 Desktop Runtime from Microsoft. Setup is downloading it now.', nil);
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := MemoDirInfo + NewLine + NewLine + MemoTasksInfo;
  if not HasDesktopRuntime8 then
    Result := Result + NewLine + NewLine + 'Also required:' + NewLine + Space +
      '.NET 8 Desktop Runtime (about 55 MB, downloaded from Microsoft)';
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  RuntimeExe: String;
  ResultCode: Integer;
begin
  Result := True;
  if (CurPageID <> wpReady) or HasDesktopRuntime8 then Exit;

  RuntimePage.Clear;
  RuntimePage.Add('{#RuntimeUrl}', 'windowsdesktop-runtime-8-win-x64.exe', '');
  RuntimePage.Show;
  try
    try
      RuntimePage.Download;
    except
      if RuntimePage.AbortedByUser then
        Log('Runtime download cancelled by user.')
      else
        SuppressibleMsgBox('Could not download the .NET 8 Desktop Runtime:' + #13#10 + GetExceptionMessage + #13#10#13#10 +
          'Setup will continue. Install the runtime later from https://dotnet.microsoft.com/download/dotnet/8.0',
          mbError, MB_OK, IDOK);
      Exit;
    end;

    RuntimeExe := ExpandConstant('{tmp}\windowsdesktop-runtime-8-win-x64.exe');
    { The runtime installs machine-wide, so Windows asks for admin approval here (ShellExec elevates). }
    if not ShellExec('', RuntimeExe, '/install /passive /norestart', '', SW_SHOW, ewWaitUntilTerminated, ResultCode) then
      Log('Runtime installer could not start: ' + SysErrorMessage(ResultCode))
    else
      Log('Runtime installer exit code: ' + IntToStr(ResultCode));

    if not HasDesktopRuntime8 then
      SuppressibleMsgBox('The .NET 8 Desktop Runtime is still missing, so ' + '{#AppName}' + ' will not start until it is installed.' + #13#10#13#10 +
        'Get it from https://dotnet.microsoft.com/download/dotnet/8.0', mbInformation, MB_OK, IDOK);
  finally
    RuntimePage.Hide;
  end;
end;

{ ---- Closing a running copy ---- }

procedure CloseRunningApp(const Exe: String);
var
  ResultCode: Integer;
begin
  { Ask the running copy to quit cleanly (this removes its tray icon) and give it a moment... }
  if FileExists(Exe) and Exec(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    Sleep(1500);
  { ...then make sure nothing still holds the exe open. Harmless when it is not running. }
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  CloseRunningApp(ExpandConstant('{app}\{#AppExe}'));
end;

{ ---- Uninstall ---- }

function InitializeUninstall: Boolean;
begin
  Result := True;
  CloseRunningApp(ExpandConstant('{app}\{#AppExe}'));
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep <> usPostUninstall then Exit;

  { The app's own "Start with Windows" toggle may have added this even if the task was not chosen. }
  RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'DynamicIsland');

  if UninstallSilent then Exit;
  if MsgBox('Also remove your Dynamic Island settings?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
  begin
    DelTree(ExpandConstant('{userappdata}\DynamicIsland'), True, True, True);
    DelTree(ExpandConstant('{localappdata}\DynamicIsland'), True, True, True);
  end;
end;
