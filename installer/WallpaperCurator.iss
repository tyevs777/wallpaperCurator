#define AppName "Wallpaper Curator"
#define AppVersion "1.0.0"
[Setup]
AppId={{B0EAE9F3-15A8-4E60-8E76-6A7F9F1E8C34}
AppName={#AppName}
AppVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\WallpaperCurator
DefaultGroupName={#AppName}
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=WallpaperCurator-CSharp-Setup-{#AppVersion}-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
ArchitecturesAllowed=x64compatible
[Tasks]
Name: "desktop"; Description: "Create desktop shortcut"; Flags: unchecked
Name: "startup"; Description: "Start when I sign in"; Flags: unchecked
[Files]
Source: "..\publish\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{group}\Wallpaper Curator"; Filename: "{app}\WallpaperCurator.exe"
Name: "{autodesktop}\Wallpaper Curator"; Filename: "{app}\WallpaperCurator.exe"; Tasks: desktop
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "WallpaperCurator"; ValueData: """{app}\WallpaperCurator.exe"""; Flags: uninsdeletevalue; Tasks: startup
[Run]
Filename: "{app}\WallpaperCurator.exe"; Description: "Launch Wallpaper Curator"; Flags: nowait postinstall skipifsilent
