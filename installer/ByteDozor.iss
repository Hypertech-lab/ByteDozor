#ifndef BuildVersion
  #error BuildVersion is required
#endif
#ifndef Payload
  #error Payload is required
#endif

[Setup]
AppId={{DBA5B597-0657-459F-8E17-427B3683F110}
AppName=БайтДозор
AppVersion={#BuildVersion}
AppPublisher=Hypertech-lab
AppSupportURL=https://github.com/Hypertech-lab/ByteDozor
VersionInfoVersion={#BuildVersion}.0
VersionInfoProductName=БайтДозор
VersionInfoDescription=Установка БайтДозора
DefaultDirName={autopf}\ByteDozor
UsePreviousAppDir=no
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
WizardStyle=modern
SetupIconFile=..\src\ByteDozor.Windows\Assets\ByteDozor.ico
WizardSmallImageFile=..\src\ByteDozor.Windows\Assets\Owl.png
DisableWelcomePage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=no
DisableReadyMemo=yes
ShowLanguageDialog=no
OutputDir=..\artifacts
#ifdef RollbackFrom
OutputBaseFilename=ByteDozor-Rollback-{#BuildVersion}
#else
OutputBaseFilename=ByteDozor-Setup-{#BuildVersion}
#endif
UninstallDisplayIcon={app}\ByteDozor.exe
UninstallDisplayName=БайтДозор
Compression=lzma2/fast
SolidCompression=yes
SetupLogging=no
CloseApplications=yes
RestartApplications=no
AppMutex=Local\ByteDozor-Desktop-v1

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Messages]
UninstallAppTitle=Удаление БайтДозора
UninstallAppFullTitle=Удаление — %1
UninstallAppRunningError=БайтДозор открыт. Нажмите правой кнопкой на значок совы рядом с часами и выберите «Выход». Затем нажмите «ОК».
ConfirmUninstall=Удалить БайтДозор с этого компьютера?%n%nПрограмма и её ярлыки будут удалены. Настройки локального фильтра Windows будут сняты. История и настройки сохранятся. Если остались старые правила hosts или брандмауэра, снимите их отдельно в программе перед удалением.
UninstalledAll=БайтДозор удалён. История трафика и настройки сохранены.
WizardUninstalling=Удаление БайтДозора
SetupAppRunningError=БайтДозор уже запущен. Нажмите правой кнопкой на значок совы рядом с часами и выберите «Выход».%n%nЗатем нажмите «ОК», чтобы продолжить.
ReadyLabel1=Установка БайтДозора {#BuildVersion}
ReadyLabel2b=Нажмите «Установить». Ярлыки появятся на рабочем столе и в меню «Пуск».%n%nБаза стран уже встроена. Сбор трафика начнётся при первом запуске.

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\src\ByteDozor.Windows\Assets\ByteDozor.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\NOTICE.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\БайтДозор"; Filename: "{app}\ByteDozor.exe"; WorkingDir: "{app}"; IconFilename: "{app}\ByteDozor.ico"
Name: "{autodesktop}\БайтДозор"; Filename: "{app}\ByteDozor.exe"; WorkingDir: "{app}"; IconFilename: "{app}\ByteDozor.ico"

[Run]
Filename: "{app}\ByteDozor.exe"; Description: "Запустить БайтДозор"; WorkingDir: "{app}"; Flags: postinstall nowait skipifsilent runascurrentuser

[Code]
const
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{DBA5B597-0657-459F-8E17-427B3683F110}_is1';
  TargetVersion = '{#BuildVersion}';

type
  TInstallMode = (imNew, imUpdate, imRepair, imNewer);

var
  Mode: TInstallMode;
  InstalledVersion: String;
  RemoveButton: TNewButton;
  ShieldChoice: TNewCheckBox;
  ShieldHelp: TNewStaticText;
  ShieldFailed: Boolean;
  Removed: Boolean;

function DisplayVersion(const Version: Int64): String;
begin
  Result := VersionToStr(Version);
  if Copy(Result, Length(Result) - 1, 2) = '.0' then
    Delete(Result, Length(Result) - 1, 2);
end;

procedure DetectInstall;
var
  Dir, Exe, Location, Registered: String;
  Current, Target: Int64;
  HasExe, HasRecord, Known: Boolean;
begin
  Dir := AddBackslash(ExpandConstant('{app}'));
  Exe := Dir + 'ByteDozor.exe';
  HasExe := FileExists(Exe);
  HasRecord := RegQueryStringValue(HKLM64, UninstallKey, 'InstallLocation', Location) and
    (CompareText(AddBackslash(Location), Dir) = 0);
  Mode := imNew;
  InstalledVersion := '';
  if not HasExe and not HasRecord then Exit;

  { Prefer the actual application. The registry also survives an incomplete installation. }
  Known := HasExe and GetPackedVersion(Exe, Current);
  if not Known and HasRecord then
    if RegQueryStringValue(HKLM64, UninstallKey, 'DisplayVersion', Registered) then
      Known := StrToVersion(Registered, Current);
  Mode := imRepair;
  if not Known then Exit;

  InstalledVersion := DisplayVersion(Current);
  if not StrToVersion(TargetVersion + '.0', Target) then
    RaiseException('Неверный номер версии установщика.');
  case ComparePackedVersion(Current, Target) of
    -1: Mode := imUpdate;
     1: Mode := imNewer;
  end;
#ifdef RollbackFrom
  if (Mode = imNewer) and (InstalledVersion = '{#RollbackFrom}') and not WizardSilent then
  begin
    Mode := imUpdate;
  end;
#endif
end;

function NewerMessage: String;
begin
  Result := 'На компьютере уже установлена версия ' + InstalledVersion +
    '. Этот установщик содержит более раннюю версию ' + TargetVersion + '.';
end;

function RegisteredUninstaller: String;
var
  Command, Name, Dir, Location: String;
begin
  Result := '';
  Dir := AddBackslash(ExpandConstant('{app}'));
  if not RegQueryStringValue(HKLM64, UninstallKey, 'InstallLocation', Location) then Exit;
  if CompareText(AddBackslash(Location), Dir) <> 0 then Exit;
  if not RegQueryStringValue(HKLM64, UninstallKey, 'UninstallString', Command) then Exit;
  { Only allow an Inno uninstaller in the registered installation directory. }
  Command := RemoveQuotes(Command);
  Name := Lowercase(ExtractFileName(Command));
  if (CompareText(ExtractFilePath(Command), Dir) <> 0) or
     (Length(Name) <> 12) or (Copy(Name, 1, 5) <> 'unins') or
     (StrToIntDef(Copy(Name, 6, 3), -1) < 0) or (Copy(Name, 9, 4) <> '.exe') then Exit;
  if FileExists(Command) and FileExists(ChangeFileExt(Command, '.dat')) then
    Result := Command;
end;

procedure RemoveClick(Sender: TObject);
var
  ProgramPath: String;
  ExitCode: Integer;
begin
  ProgramPath := RegisteredUninstaller;
  if ProgramPath = '' then
  begin
    MsgBox('Не найден мастер удаления. Восстановите БайтДозор и повторите попытку.', mbError, MB_OK);
    Exit;
  end;

  { Let the registered uninstaller ask for confirmation. Never pass silent switches. }
  WizardForm.Enabled := False;
  try
    if not Exec(ProgramPath, '', ExtractFileDir(ProgramPath), SW_SHOW, ewWaitUntilTerminated, ExitCode) then
      MsgBox('Не удалось запустить удаление. ' + SysErrorMessage(ExitCode), mbError, MB_OK)
    else
      Removed := (ExitCode = 0) and not RegKeyExists(HKLM64, UninstallKey);
  finally
    WizardForm.Enabled := True;
  end;
  if Removed then WizardForm.Close;
end;

procedure CancelButtonClick(CurPageID: Integer; var Cancel, Confirm: Boolean);
begin
  if Removed or (CurPageID = wpReady) then
    Confirm := False;
end;

procedure InitializeWizard;
begin
  ShieldChoice := TNewCheckBox.Create(WizardForm);
  ShieldChoice.Parent := WizardForm.ReadyPage;
  ShieldChoice.SetBounds(WizardForm.ReadyLabel.Left, WizardForm.ReadyLabel.Top + ScaleY(94),
    WizardForm.ReadyLabel.Width, ScaleY(24));
  ShieldChoice.Caption := 'Включить встроенный Щит для браузеров';
  ShieldChoice.Checked := True;
  ShieldHelp := TNewStaticText.Create(WizardForm);
  ShieldHelp.Parent := WizardForm.ReadyPage;
  ShieldHelp.AutoSize := False;
  ShieldHelp.WordWrap := True;
  ShieldHelp.SetBounds(ShieldChoice.Left + ScaleX(18), ShieldChoice.Top + ShieldChoice.Height + ScaleY(3),
    ShieldChoice.Width - ScaleX(18), ScaleY(78));
  ShieldHelp.Caption := 'Пока БайтДозор открыт, сценарий прокси Windows направляет рекламные запросы в локальный фильтр. Другие сайты открываются напрямую. Без изменений hosts и DNS. База обновляется с GitHub.';
  RemoveButton := TNewButton.Create(WizardForm);
  RemoveButton.Parent := WizardForm.CancelButton.Parent;
  RemoveButton.Caption := '&Удалить…';
  RemoveButton.Visible := False;
  RemoveButton.OnClick := @RemoveClick;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  RemoveButton.Visible := False;
  if CurPageID = wpReady then
  begin
    DetectInstall;
    ShieldChoice.Visible := (Mode <> imNewer) and ((Mode = imNew) or not FileExists(ExpandConstant('{app}\ShieldData\browser-v1.json')));
    ShieldHelp.Visible := ShieldChoice.Visible;
    if Mode <> imNew then
    begin
      RemoveButton.SetBounds(ScaleX(12), WizardForm.CancelButton.Top,
        ScaleX(100), WizardForm.CancelButton.Height);
      RemoveButton.Visible := RegisteredUninstaller <> '';
      if WizardForm.NextButton.Width < ScaleX(120) then
      begin
        WizardForm.NextButton.Left := WizardForm.NextButton.Left +
          WizardForm.NextButton.Width - ScaleX(120);
        WizardForm.NextButton.Width := ScaleX(120);
      end;
    end;
    case Mode of
      imUpdate:
        begin
          WizardForm.Caption := 'Обновление БайтДозора';
          WizardForm.PageNameLabel.Caption := 'Обновить БайтДозор до версии ' + TargetVersion + '?';
          WizardForm.PageDescriptionLabel.Caption := 'Установлена версия ' + InstalledVersion + '.';
          WizardForm.ReadyLabel.Caption := 'Нажмите «Обновить». Удалять предыдущую версию не нужно.' + #13#10#13#10 + 'История трафика, лимиты и настройки сохранятся.';
          WizardForm.NextButton.Caption := '&Обновить';
#ifdef RollbackFrom
          WizardForm.Caption := 'Возврат на предыдущую версию';
          WizardForm.PageNameLabel.Caption := 'Вернуть БайтДозор {#BuildVersion}?';
          WizardForm.ReadyLabel.Caption := 'Закройте БайтДозор через трей. Мастер заменит файлы программы. История и настройки сохранятся.';
          WizardForm.NextButton.Caption := '&Вернуть';
#endif
        end;
      imRepair:
        begin
          WizardForm.Caption := 'Восстановление БайтДозора';
          WizardForm.PageNameLabel.Caption := 'Восстановить БайтДозор?';
          if InstalledVersion <> '' then
            WizardForm.PageDescriptionLabel.Caption := 'Версия ' + TargetVersion + ' уже установлена.'
          else
            WizardForm.PageDescriptionLabel.Caption := 'Обнаружена предыдущая установка БайтДозора.';
          WizardForm.ReadyLabel.Caption := 'Нажмите «Восстановить», чтобы заново установить файлы программы.' + #13#10#13#10 + 'История трафика, лимиты и настройки сохранятся.';
          WizardForm.NextButton.Caption := '&Восстановить';
        end;
      imNewer:
        begin
          WizardForm.PageNameLabel.Caption := 'Установлена более новая версия';
          WizardForm.PageDescriptionLabel.Caption := 'Обновление не требуется.';
          WizardForm.ReadyLabel.Caption := NewerMessage;
          WizardForm.NextButton.Enabled := False;
        end;
    end;
    Log('ByteDozor: installed=' + InstalledVersion + ', target=' + TargetVersion +
      ', action=' + WizardForm.NextButton.Caption);
  end
  else if CurPageID = wpInstalling then
  begin
    if Mode = imUpdate then
    begin
      WizardForm.PageNameLabel.Caption := 'Обновление БайтДозора';
      WizardForm.PageDescriptionLabel.Caption := 'Устанавливается версия ' + TargetVersion + '.';
    end
    else if Mode = imRepair then
    begin
      WizardForm.PageNameLabel.Caption := 'Восстановление БайтДозора';
      WizardForm.PageDescriptionLabel.Caption := 'Восстанавливаются файлы программы.';
    end;
  end
  else if CurPageID = wpFinished then
  begin
    if Mode = imUpdate then
      WizardForm.FinishedHeadingLabel.Caption := 'БайтДозор обновлён до версии ' + TargetVersion
    else if Mode = imRepair then
      WizardForm.FinishedHeadingLabel.Caption := 'БайтДозор восстановлен';
    if ShieldFailed then
      WizardForm.FinishedLabel.Caption := 'БайтДозор установлен, но применить Щит не удалось. Откройте раздел «Щит» в программе.';
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Args: String;
  ExitCode: Integer;
begin
  if CurStep <> ssPostInstall then Exit;
  if (Mode <> imNew) and FileExists(ExpandConstant('{app}\ShieldData\browser-v1.json')) then Exit;
  if ShieldChoice.Checked then Args := '--setup-shield' else Args := '--skip-shield';
  if Mode = imNew then Args := Args + ' new' else Args := Args + ' update';
  ShieldFailed := not Exec(ExpandConstant('{app}\ByteDozor.exe'), Args, ExpandConstant('{app}'),
    SW_HIDE, ewWaitUntilTerminated, ExitCode) or (ExitCode <> 0);
  if ShieldFailed then Log('ByteDozor: shield setup failed, exit code ' + IntToStr(ExitCode));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  DetectInstall;
#ifdef RollbackFrom
  if (Mode <> imUpdate) or (InstalledVersion <> '{#RollbackFrom}') or WizardSilent then
  begin
    Result := 'Возврат доступен только из версии {#RollbackFrom} в интерактивном режиме.';
    Exit;
  end;
  if MsgBox('Вернуться с версии {#RollbackFrom} на {#BuildVersion}? Новые функции и правила масок будут недоступны. История сохранится.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) <> IDYES then
  begin
    Result := 'Возврат отменён.';
    Exit;
  end;
#endif
  if Mode = imNewer then
    Result := NewerMessage
  else if FileExists(ExpandConstant('{app}\service.enabled')) then
    Result := 'Обнаружена старая установка со службой. Сначала отключите службу через Install.ps1 -RemoveService из предыдущего комплекта. История сохранится.';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ShieldExit: Integer;
  Scheduler, Folder, Tasks, Job, Actions, Action: Variant;
  I: Integer;
  JobName: String;
begin
  if (CurUninstallStep = usUninstall) and FileExists(ExpandConstant('{app}\ByteDozor.exe')) then
  begin
    if not Exec(ExpandConstant('{app}\ByteDozor.exe'), '--remove-shield', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ShieldExit) or (ShieldExit <> 0) then
      RaiseException('Не удалось снять параметры Щита. Отключите Щит в программе и повторите удаление.');
  end;
  if CurUninstallStep <> usPostUninstall then Exit;
  try
    Scheduler := CreateOleObject('Schedule.Service');
    Scheduler.Connect;
    Folder := Scheduler.GetFolder('\');
    Tasks := Folder.GetTasks(1);
    for I := Tasks.Count downto 1 do
    begin
      Job := Tasks.Item(I);
      JobName := Job.Name;
      if Pos('ByteDozor-Login-S-1-', JobName) = 1 then
      begin
        Actions := Job.Definition.Actions;
        if Actions.Count = 1 then
        begin
          Action := Actions.Item(1);
          if
             (CompareText(Action.Path, ExpandConstant('{app}\ByteDozor.exe')) = 0) and
             (Action.Arguments = '--tray') then
            Folder.DeleteTask(JobName, 0);
        end;
      end;
    end;
  except
    Log('ByteDozor: startup task cleanup failed: ' + GetExceptionMessage);
  end;
end;
