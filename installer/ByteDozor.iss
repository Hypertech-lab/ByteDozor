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
OutputBaseFilename=ByteDozor-Setup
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
ReadyLabel1=Всё готово к установке БайтДозора
ReadyLabel2b=Нажмите «Установить». Программа и база стран будут установлены на этот компьютер. Ярлыки появятся на рабочем столе и в меню «Пуск».%n%nСбор начнётся при первом запуске. Пока программа открыта, она учитывает трафик приложений на этом компьютере.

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
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if FileExists(ExpandConstant('{app}\service.enabled')) then
    Result := 'Обнаружена старая установка со службой. Сначала отключите службу через Install.ps1 -RemoveService из предыдущего комплекта. История сохранится.';
end;
