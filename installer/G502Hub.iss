; Setup for G502 Hub (Inno Setup 6). Builds dist\G502Hub-Setup.exe from dist\G502Hub.exe:
;   ./installer/build.ps1 -Version 0.5.0
;
; Installs like the app's own "Install" button (Services\Installer.cs), for the current user only
; and without admin rights, into a folder of your choice (default %LOCALAPPDATA%\Programs\G502Hub),
; with a Start menu entry and the entry under Windows Settings › Apps. The app finds its installed
; copy through that entry (InstallLocation). Uninstalling runs "G502Hub.exe --uninstall", the app's
; own uninstaller, so Setup leaves no uninstaller of its own behind. The app's update check replaces
; the EXE in that folder, which is why the folder must be writable without admin rights.
; The bitmaps come from installer\make-images.ps1.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\dist\G502Hub.exe"
#endif
#define UninstallKey "Software\Microsoft\Windows\CurrentVersion\Uninstall\G502Hub"
#define KofiUrl "https://ko-fi.com/devnull53891"

[Setup]
AppId=G502Hub
AppName=G502 Hub
AppVersion={#AppVersion}
AppVerName=G502 Hub {#AppVersion}
AppPublisher=G502 Hub (Open Source)
AppPublisherURL=https://github.com/dashibo/G502Hub
AppSupportURL=https://github.com/dashibo/G502Hub/issues
AppUpdatesURL=https://github.com/dashibo/G502Hub/releases
AppCopyright=GPL-3.0
VersionInfoVersion={#AppVersion}
DefaultDirName={code:DefaultDir}
DirExistsWarning=no
AppendDefaultDirName=yes
DisableProgramGroupPage=yes
; the welcome page tells an update apart from a new installation
DisableWelcomePage=no
PrivilegesRequired=lowest
Uninstallable=no
CloseApplications=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
LicenseFile=..\LICENSE
SetupIconFile=..\src\G502Hub.App\app.ico
WizardStyle=modern
WizardImageFile=wizard.bmp,wizard@2x.bmp
WizardSmallImageFile=small.bmp,small@2x.bmp
Compression=lzma2/max
SolidCompression=yes
OutputDir=..\dist
OutputBaseFilename=G502Hub-Setup
ShowLanguageDialog=auto

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[CustomMessages]
en.DesktopIcon=Create a desktop shortcut
de.DesktopIcon=Verknüpfung auf dem Desktop anlegen
en.Autostart=Start with Windows (in the notification area)
de.Autostart=Mit Windows starten (im Infobereich)
en.LaunchApp=Start G502 Hub
de.LaunchApp=G502 Hub starten
en.ShortcutComment=Mouse software for the Logitech G502 HERO
de.ShortcutComment=Maus-Software für die Logitech G502 HERO
en.NoWriteAccess=G502 Hub cannot write to this folder without admin rights.%n%nPlease choose a folder in your user profile or on another drive. The app updates itself there, so it needs to be able to write to it.
de.NoWriteAccess=In diesen Ordner kann G502 Hub ohne Admin-Rechte nicht schreiben.%n%nBitte einen Ordner im eigenen Benutzerprofil oder auf einem anderen Laufwerk wählen. Die App aktualisiert sich dort selbst und muss deshalb hineinschreiben können.
en.UpdateWelcome=G502 Hub %1 is installed in:%n%2%n%nSetup updates it to version %3. Your settings, rules, macros and backups are kept. If G502 Hub is running, it is closed first and started again afterwards.
de.UpdateWelcome=G502 Hub %1 ist installiert in:%n%2%n%nSetup aktualisiert auf Version %3. Einstellungen, Regeln, Makros und Backups bleiben erhalten. Läuft G502 Hub gerade, wird es vorher beendet und danach wieder gestartet.
en.RepairWelcome=G502 Hub %1 is already installed in:%n%2%n%nSetup installs it again. Your settings, rules, macros and backups are kept. If G502 Hub is running, it is closed first and started again afterwards.
de.RepairWelcome=G502 Hub %1 ist bereits installiert in:%n%2%n%nSetup installiert die Version neu. Einstellungen, Regeln, Makros und Backups bleiben erhalten. Läuft G502 Hub gerade, wird es vorher beendet und danach wieder gestartet.
en.Downgrade=A newer version of G502 Hub (%1) is installed.%n%nReplace it with the older version %2?
de.Downgrade=Es ist bereits eine neuere Version von G502 Hub installiert (%1).%n%nDurch die ältere Version %2 ersetzen?
en.ReadyUpdate=Update G502 Hub from %1 to %2
de.ReadyUpdate=G502 Hub von %1 auf %2 aktualisieren
en.ReadyRepair=Reinstall G502 Hub %1
de.ReadyRepair=G502 Hub %1 neu installieren
en.ReadyClose=G502 Hub is running: it is closed before installing and started again afterwards.
de.ReadyClose=G502 Hub läuft: es wird vor der Installation beendet und danach wieder gestartet.
en.KofiText=G502 Hub is free and will stay that way. If you like it, you can support its development with a coffee.
de.KofiText=G502 Hub ist kostenlos und bleibt es. Wenn dir die App gefällt, kannst du die Entwicklung mit einem Kaffee unterstützen.
en.KofiButton=Support on Ko-fi
de.KofiButton=Auf Ko-fi unterstützen

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; Flags: unchecked
Name: "autostart"; Description: "{cm:Autostart}"; Flags: unchecked

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; DestName: "G502Hub.exe"; Flags: ignoreversion
Source: "kofi.png"; Flags: dontcopy

[Icons]
; same names as the app uses, so its uninstaller removes them
Name: "{userprograms}\G502 Hub"; Filename: "{app}\G502Hub.exe"; WorkingDir: "{app}"; Comment: "{cm:ShortcutComment}"
Name: "{userdesktop}\G502 Hub"; Filename: "{app}\G502Hub.exe"; WorkingDir: "{app}"; Comment: "{cm:ShortcutComment}"; Tasks: desktopicon

[Registry]
; the entry under Settings › Apps, as Installer.Register() writes it (the app refreshes it on start)
Root: HKCU; Subkey: "{#UninstallKey}"; ValueType: string; ValueName: "DisplayName"; ValueData: "G502 Hub"
Root: HKCU; Subkey: "{#UninstallKey}"; ValueType: string; ValueName: "DisplayVersion"; ValueData: "{#AppVersion}"
Root: HKCU; Subkey: "{#UninstallKey}"; ValueType: string; ValueName: "Publisher"; ValueData: "G502 Hub (Open Source)"
Root: HKCU; Subkey: "{#UninstallKey}"; ValueType: string; ValueName: "DisplayIcon"; ValueData: "{app}\G502Hub.exe"
Root: HKCU; Subkey: "{#UninstallKey}"; ValueType: string; ValueName: "InstallLocation"; ValueData: "{app}"
Root: HKCU; Subkey: "{#UninstallKey}"; ValueType: string; ValueName: "UninstallString"; ValueData: """{app}\G502Hub.exe"" --uninstall"
Root: HKCU; Subkey: "{#UninstallKey}"; ValueType: string; ValueName: "URLInfoAbout"; ValueData: "https://github.com/dashibo/G502Hub"
Root: HKCU; Subkey: "{#UninstallKey}"; ValueType: dword; ValueName: "NoModify"; ValueData: 1
Root: HKCU; Subkey: "{#UninstallKey}"; ValueType: dword; ValueName: "NoRepair"; ValueData: 1

[Run]
; "Start with Windows" is a task in the Task Scheduler, set up by the app's own code (Services\Autostart.cs).
; Without the option ticked (always so on an update) "refresh" only moves an existing autostart to
; this copy and turns an old Run-key entry (0.5.1 and older) into the task.
Filename: "{app}\G502Hub.exe"; Parameters: "--autostart on"; Flags: runhidden waituntilterminated; Tasks: autostart
Filename: "{app}\G502Hub.exe"; Parameters: "--autostart refresh"; Flags: runhidden waituntilterminated; Tasks: not autostart
Filename: "{app}\G502Hub.exe"; Description: "{cm:LaunchApp}"; Flags: postinstall nowait skipifsilent
; silent update (/VERYSILENT): a copy that was running comes back, hidden in the notification area
Filename: "{app}\G502Hub.exe"; Parameters: "--tray"; Flags: nowait; Check: RestartAfterSilentUpdate

[Code]
var
  PreviousDir, PreviousVersion: String;
  WasRunning: Boolean;

function IsUpdate(): Boolean;
begin
  Result := PreviousDir <> '';
end;

function AppRunning(): Boolean;
begin
  Result := CheckForMutexes('Local\G502Hub.App'); // held while the app runs (App.xaml.cs)
end;

// "0.10.2" against "0.9.0": -1, 0 or 1, number by number
function CompareVersions(A, B: String): Integer;
var
  NA, NB, PA, PB: Integer;
begin
  Result := 0;
  while (Result = 0) and ((A <> '') or (B <> '')) do
  begin
    PA := Pos('.', A); if PA = 0 then PA := Length(A) + 1;
    PB := Pos('.', B); if PB = 0 then PB := Length(B) + 1;
    NA := StrToIntDef(Copy(A, 1, PA - 1), 0);
    NB := StrToIntDef(Copy(B, 1, PB - 1), 0);
    if NA < NB then Result := -1 else if NA > NB then Result := 1;
    Delete(A, 1, PA); Delete(B, 1, PB);
  end;
end;

function RestartAfterSilentUpdate(): Boolean;
begin
  Result := WizardSilent and WasRunning;
end;

// an earlier installation (by Setup or by the app's Install button) keeps its folder
function DefaultDir(Param: String): String;
begin
  if (PreviousDir <> '') then
    Result := PreviousDir
  else
    Result := ExpandConstant('{localappdata}\Programs\G502Hub');
end;

function InitializeSetup(): Boolean;
begin
  Result := True;
  if not RegQueryStringValue(HKCU, '{#UninstallKey}', 'InstallLocation', PreviousDir) or
     not FileExists(AddBackslash(PreviousDir) + 'G502Hub.exe') then
    PreviousDir := '';
  if not RegQueryStringValue(HKCU, '{#UninstallKey}', 'DisplayVersion', PreviousVersion) then
    PreviousVersion := '';
  WasRunning := AppRunning();
  // replacing a newer version only when asked (silent runs do not downgrade)
  if IsUpdate() and (PreviousVersion <> '') and (CompareVersions(PreviousVersion, '{#AppVersion}') > 0) then
    Result := not WizardSilent and
      (MsgBox(FmtMessage(CustomMessage('Downgrade'), [PreviousVersion, '{#AppVersion}']), mbConfirmation, MB_YESNO) = IDYES);
end;

// an update keeps folder, license and options: welcome page, ready page, done
function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := IsUpdate() and ((PageID = wpLicense) or (PageID = wpSelectDir) or (PageID = wpSelectTasks));
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpWelcome) and IsUpdate() then
  begin
    if CompareVersions(PreviousVersion, '{#AppVersion}') = 0 then
      WizardForm.WelcomeLabel2.Caption := FmtMessage(CustomMessage('RepairWelcome'), [PreviousVersion, PreviousDir])
    else
      WizardForm.WelcomeLabel2.Caption := FmtMessage(CustomMessage('UpdateWelcome'), [PreviousVersion, PreviousDir, '{#AppVersion}']);
  end;
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := '';
  if IsUpdate() then
  begin
    if CompareVersions(PreviousVersion, '{#AppVersion}') = 0 then
      Result := FmtMessage(CustomMessage('ReadyRepair'), ['{#AppVersion}'])
    else
      Result := FmtMessage(CustomMessage('ReadyUpdate'), [PreviousVersion, '{#AppVersion}']);
    Result := Result + NewLine + NewLine;
  end;
  Result := Result + MemoDirInfo;
  if MemoTasksInfo <> '' then Result := Result + NewLine + NewLine + MemoTasksInfo;
  if AppRunning() then Result := Result + NewLine + NewLine + CustomMessage('ReadyClose');
end;

// the chosen folder must be writable without admin rights (Program Files is not)
function NextButtonClick(CurPageID: Integer): Boolean;
var
  Dir, Probe: String;
  Existed: Boolean;
begin
  Result := True;
  if CurPageID = wpSelectDir then
  begin
    Dir := RemoveBackslashUnlessRoot(WizardDirValue);
    Existed := DirExists(Dir);
    Probe := AddBackslash(Dir) + 'G502Hub.write-test';
    if not ForceDirectories(Dir) or not SaveStringToFile(Probe, 'test', False) then
    begin
      MsgBox(CustomMessage('NoWriteAccess'), mbError, MB_OK);
      Result := False;
    end
    else
      DeleteFile(Probe);
    if not Existed then RemoveDir(Dir); // created again when installing
  end;
end;

// A running G502 Hub (installed or portable) is asked to quit first: it finishes saving, hands
// the LEDs back to the mouse and frees the EXE. "--exit" reaches whichever copy is running.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code, I: Integer;
begin
  Result := '';
  if AppRunning() then WasRunning := True;
  ExtractTemporaryFile('G502Hub.exe');
  Exec(ExpandConstant('{tmp}\G502Hub.exe'), '--exit', '', SW_HIDE, ewWaitUntilTerminated, Code);
  // wait until it has quit
  for I := 1 to 40 do
  begin
    if not AppRunning() then Break;
    Sleep(500);
  end;
end;

// moved to another folder: the copy in the old one goes (its folder only if nothing else is in it)
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and (PreviousDir <> '') and
     (CompareText(RemoveBackslashUnlessRoot(PreviousDir), RemoveBackslashUnlessRoot(ExpandConstant('{app}'))) <> 0) then
  begin
    DeleteFile(AddBackslash(PreviousDir) + 'G502Hub.exe');
    DeleteFile(AddBackslash(PreviousDir) + 'G502Hub.exe.old');
    RemoveDir(PreviousDir);
  end;
end;

// ---------------------------------------------------------------- Ko-fi on the last page

procedure KofiClick(Sender: TObject);
var
  Code: Integer;
begin
  ShellExec('open', '{#KofiUrl}', '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

procedure InitializeWizard();
var
  Page: TNewNotebookPage;
  Info: TNewStaticText;
  Holder: TPanel;
  Cup: TBitmapImage;
  Button: TNewButton;
begin
  Page := WizardForm.FinishedPage;

  Info := TNewStaticText.Create(WizardForm);
  Info.Parent := Page;
  Info.AutoSize := False;
  Info.WordWrap := True;
  Info.Left := WizardForm.FinishedLabel.Left;
  Info.Width := WizardForm.FinishedLabel.Width;
  Info.Height := ScaleY(34);
  Info.Top := Page.Height - ScaleY(84);
  Info.Caption := CustomMessage('KofiText');

  // The picture sits on a panel of its own: the "Start G502 Hub" list reaches down to the bottom
  // of the page and a picture placed straight on the page is drawn underneath it.
  Holder := TPanel.Create(WizardForm);
  Holder.Parent := Page;
  Holder.BevelOuter := bvNone;
  Holder.ParentBackground := False;
  Holder.Color := Page.Color;
  Holder.SetBounds(Info.Left, Info.Top + Info.Height + ScaleY(6), ScaleX(32), ScaleY(32));

  // 64 × 64 PNG with transparency, shown at 32 × 32 (sharp up to 200 % display scaling)
  ExtractTemporaryFile('kofi.png');
  Cup := TBitmapImage.Create(WizardForm);
  Cup.Parent := Holder;
  Cup.BackColor := clNone;
  Cup.Stretch := True;
  Cup.PngImage.LoadFromFile(ExpandConstant('{tmp}\kofi.png'));
  Cup.SetBounds(0, 0, Holder.Width, Holder.Height);
  Cup.Cursor := crHand;
  Cup.OnClick := @KofiClick;

  Button := TNewButton.Create(WizardForm);
  Button.Parent := Page;
  Button.Caption := CustomMessage('KofiButton') + '  ↗';
  Button.Left := Holder.Left + Holder.Width + ScaleX(10);
  Button.Width := ScaleX(180);
  Button.Height := WizardForm.NextButton.Height;
  Button.Top := Holder.Top + (Holder.Height - Button.Height) div 2;
  Button.OnClick := @KofiClick;
end;
