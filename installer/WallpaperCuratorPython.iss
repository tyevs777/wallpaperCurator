#define AppName "Wallpaper Curator Python"
#define AppVersion "1.0.0"
[Setup]
AppId={{57180A18-A745-4CA0-90B3-86B32E8E3152}
AppName={#AppName}
AppVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\WallpaperCuratorPython
DefaultGroupName={#AppName}
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=WallpaperCurator-Python-Setup-{#AppVersion}-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
ArchitecturesAllowed=x64compatible
[Tasks]
Name: "desktop"; Description: "Create desktop shortcut"; Flags: unchecked
Name: "startup"; Description: "Start when I sign in"; Flags: unchecked
[Files]
Source: "..\dist\python\WallpaperCuratorPython.exe"; DestDir: "{app}"; Flags: ignoreversion
[Icons]
Name: "{group}\Wallpaper Curator Python"; Filename: "{app}\WallpaperCuratorPython.exe"
Name: "{autodesktop}\Wallpaper Curator Python"; Filename: "{app}\WallpaperCuratorPython.exe"; Tasks: desktop
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "WallpaperCuratorPython"; ValueData: """{app}\WallpaperCuratorPython.exe"""; Flags: uninsdeletevalue; Tasks: startup
[Run]
Filename: "{app}\WallpaperCuratorPython.exe"; Description: "Launch Wallpaper Curator Python"; Flags: nowait postinstall skipifsilent
