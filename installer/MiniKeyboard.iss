; MiniKeyboard — установщик (Inno Setup 7).
; Сборка (из корня репозитория, после dotnet publish в artifacts\release\):
;   ISCC.exe /DMyAppVersion=0.0.1 /DFlavor=framework      installer\MiniKeyboard.iss
;   ISCC.exe /DMyAppVersion=0.0.1 /DFlavor=selfcontained  installer\MiniKeyboard.iss
; Flavor=framework      — маленький exe, требует установленный .NET 8;
; Flavor=selfcontained  — .NET 8 вшит (пакет корневых dll *_cor3.dll + тяжёлый exe).
; Оба флейвора — один AppId: установка одного поверх другого = обновление.

#ifndef MyAppVersion
  #define MyAppVersion "0.0.1"
#endif
#ifndef Flavor
  #define Flavor "framework"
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
AppId={{6E7A1B4C-9D23-4F8A-B51E-0C4D2F9A7E11}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppName}
DefaultDirName={localappdata}\Programs\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\artifacts\installer
OutputBaseFilename={#OutName}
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
