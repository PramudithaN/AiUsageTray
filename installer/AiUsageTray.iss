#ifndef MyAppVersion
  #define MyAppVersion "1.0.1"
#endif
#ifndef MyRid
  #define MyRid "win-x64"
#endif
#ifndef MySourceExe
  #define MySourceExe "..\dist\AiUsageTray-win-x64.exe"
#endif
#ifndef MyOutputDir
  #define MyOutputDir "..\dist"
#endif

[Setup]
AppId={{8E9D1C7B-4F3A-4C1B-9A2D-5B6E7F8A9C0D}
AppName=AiUsageTray
AppVersion={#MyAppVersion}
AppVerName=AiUsageTray {#MyAppVersion}
AppPublisher=Pramuditha Nadun
AppPublisherURL=https://github.com/PramudithaN/AiUsageTray
AppSupportURL=https://github.com/PramudithaN/AiUsageTray/issues
AppUpdatesURL=https://github.com/PramudithaN/AiUsageTray/releases
DefaultDirName={localappdata}\Programs\AiUsageTray
DefaultGroupName=AiUsageTray
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir={#MyOutputDir}
OutputBaseFilename=AiUsageTray-Setup-{#MyRid}
SetupIconFile=..\Assets\app-icon.ico
UninstallDisplayIcon={app}\AiUsageTray.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
AppMutex=AiUsageTray_SingleInstance_Mutex
CloseApplications=force
RestartApplications=yes
#if MyRid == "win-arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "startmenuicon"; Description: "Create a &Start Menu shortcut"; GroupDescription: "Shortcuts:"
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked
Name: "startup"; Description: "Launch AiUsageTray automatically at Windows &startup"; GroupDescription: "Startup:"; Flags: unchecked

[Files]
Source: "{#MySourceExe}"; DestDir: "{app}"; DestName: "AiUsageTray.exe"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\AiUsageTray"; Filename: "{app}\AiUsageTray.exe"; Tasks: startmenuicon
Name: "{userdesktop}\AiUsageTray"; Filename: "{app}\AiUsageTray.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "AiUsageTray"; ValueData: """{app}\AiUsageTray.exe"""; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\AiUsageTray.exe"; Description: "{cm:LaunchProgram,AiUsageTray}"; Flags: nowait postinstall skipifsilent
