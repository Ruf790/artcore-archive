; ArtCore Archive installer — Inno Setup 6.3+
; Build: run build.bat (dotnet build first, then this script). Expects the program in dist\ArtCoreArchive\.

#define AppName      "ArtCore Archive"
#define AppVersion   "1.0.2"
#define AppPublisher "ArtCore"
#define AppURL       "https://github.com/Ruf790/artcore-archive"
#define AppExe       "ArtCoreArchive.exe"

[Setup]
; Never change AppId: Windows uses it to find the installed copy for updates/uninstall
AppId={{C0A7E3D2-6B1F-4E58-9D34-7F2A81B5C690}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=installer
OutputBaseFilename=ArtCoreArchive-Setup-{#AppVersion}
SetupIconFile=assets\icon.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
AppCopyright=Copyright (C) 2026 Ruf790 — GNU GPL v3
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
AppMutex=ArtCoreArchiveMutex
CloseApplications=yes
RestartApplications=no
ShowLanguageDialog=auto
UsedUserAreasWarning=no
ChangesAssociations=yes

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
ru.GroupIntegration=Интеграция с Windows:
en.GroupIntegration=Windows integration:
ru.ContextMenu=Пункты «Извлечь сюда», «Добавить в архив» и другие в меню Проводника
en.ContextMenu="Extract here", "Add to an archive" and others in Explorer's menu
ru.FileAssoc=Предлагать программу для архивов (RAR, 7z, ZIP и других)
en.FileAssoc=Offer the program for archives (RAR, 7z, ZIP and others)

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "contextmenu"; Description: "{cm:ContextMenu}"; GroupDescription: "{cm:GroupIntegration}"
Name: "fileassoc"; Description: "{cm:FileAssoc}"; GroupDescription: "{cm:GroupIntegration}"

[Files]
Source: "dist\ArtCoreArchive\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "THIRD-PARTY.md"; DestDir: "{app}"; DestName: "THIRD-PARTY.txt"; Flags: ignoreversion
Source: "third_party\7zip\License.txt"; DestDir: "{app}"; DestName: "LICENSE-7-Zip.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
; the menu and the file types belong to the user: the program writes them itself (ShellMenu.cs)
Filename: "{app}\{#AppExe}"; Parameters: "--shell menu {language}"; Flags: runasoriginaluser; Tasks: contextmenu
Filename: "{app}\{#AppExe}"; Parameters: "--shell types {language}"; Flags: runasoriginaluser; Tasks: fileassoc
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
; silent update from the program itself: start it again afterwards
Filename: "{app}\{#AppExe}"; Flags: nowait runasoriginaluser; Check: WizardSilent

[UninstallRun]
Filename: "{app}\{#AppExe}"; Parameters: "--shell off"; RunOnceId: "shell"

[UninstallDelete]
; Settings (%APPDATA%\ArtCoreArchive) are kept on purpose.
Type: dirifempty; Name: "{app}"
