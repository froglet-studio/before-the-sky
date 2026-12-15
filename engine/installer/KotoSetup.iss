; KotoSetup.exe: one installer for Koto Engine and the Before the Sky project, for a Windows PC with nothing on it.
; Built by engine/installer/make-installer.ps1 (CI does it on every push; see .github/workflows/koto.yml), never by hand.
;
; What it puts where (per user, no admin rights for Koto itself):
;   {localappdata}\Programs\Koto Engine\     the editor, self-contained: its own .NET runtime and wgpu-native
;   Documents\Koto\before-the-sky\           the project: game\ plus the engine source a Game.exe build compiles
;   Start menu                               "Koto Engine" opens the editor on that project
; And, when ticked and not already there, what the editor needs from outside:
;   .NET 10 SDK            builds Game.exe from the editor (Build menu)          Microsoft's installer, asks for admin
;   C++ build tools        NativeAOT links Game.exe into one exe                  Visual Studio's installer, asks for admin
;   Claude Code            the editor's Claude panel; you sign in with your own   Anthropic's installer, per user
;                          Claude account, so no key is stored anywhere
;
; Defines from make-installer.ps1: Stage (the staged files), AppVersion (0.1.<CI run>), NumericVersion, and Channel:
; empty for main's build, "pr-6" for a pull request's. A PR build installs its project beside main's, in
; Documents\Koto\before-the-sky-pr-6, so trying a branch never touches your own project; the editor itself is one
; install, the one the last KotoSetup put there. HKCU\Software\Froglet\Koto says which channel and project that is
; (the Froglet Hub's Engines tab reads it).

#ifndef Stage
  #error Run engine/installer/make-installer.ps1, which stages the files and passes /DStage=...
#endif
#ifndef AppVersion
  #define AppVersion "0.0.0-dev"
#endif
#ifndef NumericVersion
  #define NumericVersion "0.0.0"
#endif

#ifndef Channel
  #define Channel ""
#endif
#if Channel == ""
  #define Proj "{userdocs}\Koto\before-the-sky"
  #define ChannelName ""
#else
  #define Proj "{userdocs}\Koto\before-the-sky-" + Channel
  #define ChannelName " (" + Channel + ")"
#endif
#define DotnetUrl "https://aka.ms/dotnet/10.0/dotnet-sdk-win-x64.exe"
#define VsToolsUrl "https://aka.ms/vs/17/release/vs_buildtools.exe"
#define ClaudeInstall "irm https://claude.ai/install.ps1 | iex"

[Setup]
AppId={{2B351805-5C9D-41BA-AC50-5D5AE714F2AF}
AppName=Koto Engine
AppVersion={#AppVersion}
AppVerName=Koto Engine {#AppVersion}{#ChannelName}
AppPublisher=Froglet Studio
AppPublisherURL=https://github.com/froglet-studio/before-the-sky
VersionInfoVersion={#NumericVersion}
DefaultDirName={autopf}\Koto Engine
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputBaseFilename=KotoSetup
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\KotoEditor.exe
UninstallDisplayName=Koto Engine
CloseApplications=yes
SetupLogging=yes

[Messages]
WelcomeLabel2=This installs Koto Engine [ver] and the Before the Sky project, then opens the editor.%n%nOn the next pages you can also install what the editor needs from Microsoft and Anthropic; anything already on this PC is skipped.

[Tasks]
Name: dotnet; Description: ".NET 10 SDK, to build Game.exe from the editor (about 250 MB; Windows asks for admin)"; GroupDescription: "Also install what Koto needs (only what this PC is missing is listed):"; Check: DotnetMissing
Name: msvc; Description: "C++ build tools from Visual Studio, to make Game.exe one native exe (2-3 GB, takes a while; Windows asks for admin)"; GroupDescription: "Also install what Koto needs (only what this PC is missing is listed):"; Check: MsvcMissing
Name: claude; Description: "Claude Code, for the editor's Claude panel (you sign in with your own Claude account)"; GroupDescription: "Also install what Koto needs (only what this PC is missing is listed):"; Check: ClaudeMissing
Name: freshproject; Description: "Replace my Before the Sky project with this version's (yours is kept in a dated backup folder beside it)"; GroupDescription: "Your project:"; Check: ProjectExists
Name: desktopicon; Description: "A desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked

[Registry]
; which build the installed editor is and which project goes with it, for the Hub and for scripts
Root: HKCU; Subkey: "Software\Froglet\Koto"; ValueType: string; ValueName: "Channel"; ValueData: "{#Channel}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Froglet\Koto"; ValueType: string; ValueName: "Project"; ValueData: "{#Proj}\game"
Root: HKCU; Subkey: "Software\Froglet\Koto"; ValueType: string; ValueName: "Version"; ValueData: "{#AppVersion}"

[InstallDelete]
; the engine source is not yours to edit: a new version replaces it whole, so a removed file can't linger and break builds
Type: filesandordirs; Name: "{#Proj}\engine"

[Files]
; the editor
Source: "{#Stage}\editor\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; the engine source and build settings a Game.exe build compiles (always this version's)
Source: "{#Stage}\project\engine\*"; DestDir: "{#Proj}\engine"; Flags: ignoreversion recursesubdirs createallsubdirs uninsneveruninstall
Source: "{#Stage}\project\*"; DestDir: "{#Proj}"; Flags: ignoreversion uninsneveruninstall
; the game: yours once installed, so an upgrade never overwrites your edits unless you ask for a fresh copy
Source: "{#Stage}\project\game\*"; DestDir: "{#Proj}\game"; Flags: onlyifdoesntexist recursesubdirs createallsubdirs uninsneveruninstall

[Icons]
Name: "{autoprograms}\Koto Engine"; Filename: "{app}\KotoEditor.exe"; Parameters: "--project ""{#Proj}\game"""; WorkingDir: "{#Proj}\game"; Comment: "Koto Engine with the Before the Sky project"
Name: "{autoprograms}\Koto Engine (project folder)"; Filename: "{#Proj}"
Name: "{autodesktop}\Koto Engine"; Filename: "{app}\KotoEditor.exe"; Parameters: "--project ""{#Proj}\game"""; WorkingDir: "{#Proj}\game"; Tasks: desktopicon

[Run]
Filename: "{code:ClaudeExe}"; Parameters: "auth login"; Description: "Sign in to Claude now (opens your browser; once per PC)"; Flags: postinstall shellexec skipifsilent; Check: ClaudeNeedsSignIn
Filename: "{app}\KotoEditor.exe"; Parameters: "--project ""{#Proj}\game"""; WorkingDir: "{#Proj}\game"; Description: "Open Koto Engine"; Flags: postinstall nowait skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
var
  DownloadPage: TDownloadWizardPage;
  Problems: String;

function DotnetMissing: Boolean;
var
  R: TFindRec;
begin
  Result := True;
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\sdk\10.*'), R) then
  begin
    Result := False;
    FindClose(R);
  end;
end;

function MsvcMissing: Boolean;
var
  VsWhere: String;
  Code: Integer;
  Output: TExecOutput;
begin
  Result := True;
  VsWhere := ExpandConstant('{commonpf32}\Microsoft Visual Studio\Installer\vswhere.exe');
  if not FileExists(VsWhere) then
    Exit;
  if ExecAndCaptureOutput(VsWhere, '-latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath', '', SW_HIDE, ewWaitUntilTerminated, Code, Output) then
    Result := (Code <> 0) or (GetArrayLength(Output.StdOut) = 0) or (Trim(Output.StdOut[0]) = '');
end;

function ClaudeExe(Param: String): String;
begin
  Result := ExpandConstant('{%USERPROFILE}\.local\bin\claude.exe');
  if FileExists(Result) then
    Exit;
  Result := FileSearch('claude.exe', GetEnv('PATH'));
  if Result = '' then
    Result := FileSearch('claude.cmd', GetEnv('PATH'));
end;

function ClaudeMissing: Boolean;
begin
  Result := ClaudeExe('') = '';
end;

function ClaudeNeedsSignIn: Boolean;
var
  Code: Integer;
begin
  Result := False;
  if ClaudeMissing then
    Exit;
  // exits 0 when signed in, 1 when not
  if Exec(ClaudeExe(''), 'auth status', '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Result := Code <> 0;
end;

function ProjectExists: Boolean;
begin
  Result := DirExists(ExpandConstant('{#Proj}\game'));
end;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), 'Downloading what Koto needs from Microsoft...', nil);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID <> wpReady) or not (WizardIsTaskSelected('dotnet') or WizardIsTaskSelected('msvc')) then
    Exit;
  DownloadPage.Clear;
  if WizardIsTaskSelected('dotnet') then
    DownloadPage.Add('{#DotnetUrl}', 'dotnet-sdk-win-x64.exe', '');
  if WizardIsTaskSelected('msvc') then
    DownloadPage.Add('{#VsToolsUrl}', 'vs_buildtools.exe', '');
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
    except
      if DownloadPage.AbortedByUser then
        Log('download cancelled')
      else
        SuppressibleMsgBox(AddPeriod(GetExceptionMessage) + #13#10#13#10 + 'Koto still installs; run KotoSetup again later to add what failed.', mbError, MB_OK, IDOK);
    end;
  finally
    DownloadPage.Hide;
  end;
end;

// silent installs (CI, scripted) skip the wizard pages, so they fetch here instead
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not WizardSilent then
    Exit;
  try
    if WizardIsTaskSelected('dotnet') then
      DownloadTemporaryFile('{#DotnetUrl}', 'dotnet-sdk-win-x64.exe', '', nil);
    if WizardIsTaskSelected('msvc') then
      DownloadTemporaryFile('{#VsToolsUrl}', 'vs_buildtools.exe', '', nil);
  except
    Log('download failed: ' + GetExceptionMessage);
  end;
end;

procedure Note(const What: String);
begin
  Problems := Problems + #13#10 + '- ' + What;
  Log(What);
end;

// ShellExec, not Exec: these installers ask Windows for admin themselves, which needs the shell
procedure RunInstaller(const Title, FileName, Params: String);
var
  Code: Integer;
begin
  if not FileExists(FileName) then
  begin
    Note(Title + ' was not downloaded');
    Exit;
  end;
  WizardForm.StatusLabel.Caption := 'Installing ' + Title + ' (its own window may ask for admin)...';
  if not ShellExec('', FileName, Params, '', SW_SHOWNORMAL, ewWaitUntilTerminated, Code) then
    Note(Title + ' did not start: ' + SysErrorMessage(Code))
  else if (Code <> 0) and (Code <> 3010) then
    Note(Title + ' ended with code ' + IntToStr(Code));
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Proj, Backup: String;
  Code: Integer;
begin
  if CurStep = ssInstall then
  begin
    Proj := ExpandConstant('{#Proj}\game');
    if WizardIsTaskSelected('freshproject') and DirExists(Proj) then
    begin
      Backup := Proj + '-backup-' + GetDateTimeString('yyyymmdd-hhnnss', '-', '-');
      if RenameFile(Proj, Backup) then
        Log('moved the old project to ' + Backup)
      else
        Note('could not move your project aside (is a file in it open?); it was left as it is');
    end;
  end
  else if CurStep = ssPostInstall then
  begin
    if WizardIsTaskSelected('dotnet') then
      RunInstaller('the .NET 10 SDK', ExpandConstant('{tmp}\dotnet-sdk-win-x64.exe'), '/install /passive /norestart');
    if WizardIsTaskSelected('msvc') then
      RunInstaller('the C++ build tools', ExpandConstant('{tmp}\vs_buildtools.exe'),
        '--passive --wait --norestart --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended');
    if WizardIsTaskSelected('claude') then
    begin
      WizardForm.StatusLabel.Caption := 'Installing Claude Code...';
      if not Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
        '-NoProfile -ExecutionPolicy Bypass -Command "{#ClaudeInstall}"', '', SW_SHOWMINIMIZED, ewWaitUntilTerminated, Code) or (Code <> 0) then
        Note('Claude Code did not install (code ' + IntToStr(Code) + ')')
      else if ClaudeMissing then
        Note('Claude Code installed, but claude.exe is not where it should be');
    end;
    if Problems <> '' then
      SuppressibleMsgBox('Koto Engine is installed, but some of what it needs is not:' + #13#10 + Problems + #13#10#13#10 +
        'Run KotoSetup again to retry; it lists only what is still missing.', mbInformation, MB_OK, IDOK);
  end;
end;
