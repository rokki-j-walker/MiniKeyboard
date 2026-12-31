; MiniKeyboard — установщик (Inno Setup 7).
; Сборка (из корня репозитория, после dotnet publish в artifacts\release\):
;   ISCC.exe /DMyAppVersion=0.0.2 /DFlavor=framework      installer\MiniKeyboard.iss
;   ISCC.exe /DMyAppVersion=0.0.2 /DFlavor=selfcontained  installer\MiniKeyboard.iss
; Flavor=framework      — маленький exe, требует установленный .NET 8;
; Flavor=selfcontained  — .NET 8 вшит (пакет корневых dll *_cor3.dll + тяжёлый exe).
; Оба флейвора — один AppId: установка одного поверх другого = обновление.
;
; Механизм обновления (2026-12-07):
;   - InitializeSetup ищет в реестре уже установленную версию (UninstallString /
;     DisplayVersion): спрашивает «удалить старую и установить новую?», при
;     согласии тихо запускает удаление старой (unins /SILENT) и ставит новую;
;   - перед удалением спрашивает, стереть ли настройки и пресеты
;     (%APPDATA%\MiniKeyboard.Next) — при «нет» остаются;
;   - если приложение запущено — спрашивает и закрывает его (taskkill);
;   - тот же вопрос про настройки задаёт и РУЧНОЕ удаление (InitializeUninstall).
; Все вопросы — SuppressibleMsgBox: в тихом режиме (/VERYSILENT, /SILENT)
; не показываются, возвращается кнопка по умолчанию (обновление — да,
; удаление настроек — НЕТ, чтобы молча не потерять данные).

#define AppGuid "6E7A1B4C-9D23-4F8A-B51E-0C4D2F9A7E11"
#ifndef MyAppVersion
  #define MyAppVersion "0.0.3a"
#endif
#define MyAppName "MiniKeyboard"
#define MyAppExeName "MiniKeyboard.Next.exe"

#if Flavor == "selfcontained"
  #define PublishDir "..\artifacts\release\selfcontained"
  #define OutName "MiniKeyboard-" + MyAppVersion + "-win-x64-setup-self-contained"
#else
  #define PublishDir "..\artifacts\release\framework"
  #define OutName "MiniKeyboard-" + MyAppVersion + "-win-x64-setup"
#endif

[Setup]
AppId={{{#AppGuid}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppName}
DefaultDirName={localappdata}\Programs\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\artifacts\installer
OutputBaseFilename={#OutName}
SetupIconFile=..\src\MiniKeyboard.Next\MiniKeyboard.Next.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[CustomMessages]
; %n = перенос строки, %1/%2 — подстановки FmtMessage
en.AppRunning=The MiniKeyboard application is running and will be closed. Unsaved assignments will be lost. Continue?
en.UpgradeFound=Another version of MiniKeyboard is already installed.%nRemove it and install version %1?
en.DeleteSettings=Remove the old version. Also delete its settings and presets?%n(%1)%nClick No to keep them.
en.UninstallFailed=Failed to remove the old version (code %1). The installation has been cancelled.
en.DeleteSettingsUninstall=Delete MiniKeyboard settings and presets?%n(%1)
ru.AppRunning=Приложение MiniKeyboard запущено и будет закрыто. Несохранённые назначения потеряются. Продолжить?
ru.UpgradeFound=На компьютере уже установлена другая версия MiniKeyboard.%nУдалить её и установить версию %1?
ru.DeleteSettings=Удалить старую версию. Стереть вместе с ней настройки и пресеты?%n(%1)%nНажмите «Нет», чтобы оставить их.
ru.UninstallFailed=Не удалось удалить старую версию (код %1). Установка отменена.
ru.DeleteSettingsUninstall=Стереть настройки и пресеты MiniKeyboard?%n(%1)

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

; при откате self-contained → framework в {app} остаются лишние рантайм- dll
#if Flavor != "selfcontained"
[InstallDelete]
Type: files; Name: "{app}\*_cor3.dll"
#endif

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
/// Папка данных приложения (настройки, пресеты) — вне {app}, установщик
/// сам её не трогает: удаляется только по явному вопросу.
/// Важно: в Inno константа называется {userappdata} (нет {appdata} — роняло
/// установщик с "Unknown constant", ловили 2026-12-08).
function SettingsDir(): String;
begin
  Result := ExpandConstant('{userappdata}\MiniKeyboard.Next');
end;

/// Запущено ли приложение (процесс, а не окно — ловит и трей-состояние).
function IsAppRunning(): Boolean;
var
  ResultCode: Integer;
begin
  Result := False;
  if Exec('cmd.exe',
      '/C tasklist /FI "IMAGENAME eq MiniKeyboard.Next.exe" | find /I "MiniKeyboard.Next.exe" >nul',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    Result := (ResultCode = 0);
end;

/// Закрыть запущенное приложение (в трее окно скрыто — ищем по заголовку).
procedure KillApp();
var
  ResultCode: Integer;
begin
  Exec('taskkill.exe', '/IM MiniKeyboard.Next.exe /F', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

/// Диагностика в лог (постоянный путь: {tmp} Inno удаляет при выходе).
procedure CodeLog(S: String);
begin
  SaveStringToFile(ExpandConstant('{localappdata}\Temp\mk-code.log'), S + #13#10, True);
end;

function InitializeSetup(): Boolean;
var
  OldUninst: String;
  DeleteData: Boolean;
begin
  Result := True;
  CodeLog('setup start, version {#MyAppVersion}');

  // 1. приложение запущено — закрыть перед обновлением
  if IsAppRunning() then
  begin
    CodeLog('app running -> asking to close');
    if SuppressibleMsgBox(CustomMessage('AppRunning'), mbConfirmation, MB_YESNO, IDYES) = IDNO then
    begin
      Result := False;
      Exit;
    end;
    KillApp();
  end;

  // 2. уже установлена другая версия? — по файлу uninstaller'а в папке
  //    установки. {app} в InitializeSetup ещё НЕ инициализирован (runtime error
  //    «attempt to expand the app constant before it was initialized», ловили
  //    2026-12-08) — путь строим из DefaultDirName; реестр в [Code] показал
  //    себя ненадёжно — из него берём только номер версии.
  OldUninst := ExpandConstant('{localappdata}\Programs\{#MyAppName}\unins000.exe');
  if FileExists(OldUninst) then
  begin
    CodeLog('old install found: ' + OldUninst);

    if SuppressibleMsgBox(FmtMessage(CustomMessage('UpgradeFound'), ['{#MyAppVersion}']),
        mbConfirmation, MB_YESNO, IDYES) = IDNO then
    begin
      Result := False;
      Exit;
    end;

    // 3. стереть ли настройки старой версии (по умолчанию — НЕТ, данные целы)
    DeleteData := SuppressibleMsgBox(FmtMessage(CustomMessage('DeleteSettings'), [SettingsDir()]),
        mbConfirmation, MB_YESNO, IDNO) = IDYES;
    if DeleteData then
      CodeLog('deleteSettings=yes')
    else
      CodeLog('deleteSettings=no');

    // 4. зачистка старой установки. Старый unins000 НЕ запускаем: у ранних
    //    сборок он падал с «Unknown constant appdata» и показывал пользователю
    //    окно ошибки (его нельзя подавить даже в тихом режиме) — ловили
    //    2026-12-08. Удаляем сами: файлы установки (вместе с unins*), ярлыки
    //    меню и рабочего стола; ключ реестра новый установщик перезапишет.
    CodeLog('manual cleanup of old install');
    DelTree(ExpandConstant('{localappdata}\Programs\{#MyAppName}'), True, True, True);
    DelTree(ExpandConstant('{userprograms}\{#MyAppName}'), True, True, True);
    DeleteFile(ExpandConstant('{userdesktop}\{#MyAppName}.lnk'));

    if DeleteData then
      DelTree(SettingsDir(), True, True, True);
  end
  else
    CodeLog('no old install');

  CodeLog('setup proceed');
end;

/// Ручное удаление (из «Установленные программы»): вопрос про настройки.
/// В тихом режиме не показывается — по умолчанию настройки сохраняются.
function InitializeUninstall(): Boolean;
begin
  Result := True;
  if SuppressibleMsgBox(FmtMessage(CustomMessage('DeleteSettingsUninstall'), [SettingsDir()]),
      mbConfirmation, MB_YESNO, IDNO) = IDYES then
    DelTree(SettingsDir(), True, True, True);
end;
