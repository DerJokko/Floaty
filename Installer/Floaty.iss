#define AppName "Floaty"
#define AppVersion "1.0.0"
#define AppExeName "Floaty.exe"

[Setup]
AppId={{B1A1376D-58D2-4F70-9A2F-A8001A3B5D60}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Floaty
DefaultDirName={localappdata}\Programs\Floaty
DefaultGroupName=Floaty
UninstallDisplayIcon={app}\{#AppExeName}
OutputDir=Output
OutputBaseFilename=Floaty-Setup
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
VersionInfoVersion=1.0.0.0
VersionInfoProductName=Floaty

[Languages]
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[Tasks]
Name: "desktopicon"; Description: "Desktopverknüpfung erstellen"; GroupDescription: "Zusätzliche Verknüpfungen:"

[Files]
Source: "..\publish\Floaty.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Floaty"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\Floaty"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExeName}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExeName}\shell\open\command"; ValueType: string; ValueData: """{app}\{#AppExeName}"" ""%1"""; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExeName}\SupportedTypes"; ValueType: string; ValueName: ".jpg"; ValueData: ""; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExeName}\SupportedTypes"; ValueType: string; ValueName: ".jpeg"; ValueData: ""; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExeName}\SupportedTypes"; ValueType: string; ValueName: ".png"; ValueData: ""; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExeName}\SupportedTypes"; ValueType: string; ValueName: ".bmp"; ValueData: ""; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExeName}\SupportedTypes"; ValueType: string; ValueName: ".gif"; ValueData: ""; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExeName}\SupportedTypes"; ValueType: string; ValueName: ".tif"; ValueData: ""; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExeName}\SupportedTypes"; ValueType: string; ValueName: ".tiff"; ValueData: ""; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExeName}\SupportedTypes"; ValueType: string; ValueName: ".webp"; ValueData: ""; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExeName}\SupportedTypes"; ValueType: string; ValueName: ".pdf"; ValueData: ""; Flags: uninsdeletekey

Root: HKCU; Subkey: "Software\Classes\Floaty.Image"; ValueType: string; ValueData: "Floaty Image"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Floaty.Image\DefaultIcon"; ValueType: string; ValueData: """{app}\{#AppExeName}"",0"
Root: HKCU; Subkey: "Software\Classes\Floaty.Image\shell\open\command"; ValueType: string; ValueData: """{app}\{#AppExeName}"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\Floaty.Pdf"; ValueType: string; ValueData: "Floaty PDF"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Floaty.Pdf\DefaultIcon"; ValueType: string; ValueData: """{app}\{#AppExeName}"",0"
Root: HKCU; Subkey: "Software\Classes\Floaty.Pdf\shell\open\command"; ValueType: string; ValueData: """{app}\{#AppExeName}"" ""%1"""

Root: HKCU; Subkey: "Software\Classes\.jpg\OpenWithProgids"; ValueType: string; ValueName: "Floaty.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\.jpeg\OpenWithProgids"; ValueType: string; ValueName: "Floaty.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\.png\OpenWithProgids"; ValueType: string; ValueName: "Floaty.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\.bmp\OpenWithProgids"; ValueType: string; ValueName: "Floaty.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\.gif\OpenWithProgids"; ValueType: string; ValueName: "Floaty.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\.tif\OpenWithProgids"; ValueType: string; ValueName: "Floaty.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\.tiff\OpenWithProgids"; ValueType: string; ValueName: "Floaty.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\.webp\OpenWithProgids"; ValueType: string; ValueName: "Floaty.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\.pdf\OpenWithProgids"; ValueType: string; ValueName: "Floaty.Pdf"; ValueData: ""; Flags: uninsdeletevalue

Root: HKCU; Subkey: "Software\Floaty\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "Floaty"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Floaty\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Bild- und PDF-Viewer"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Floaty\Capabilities\FileAssociations"; ValueType: string; ValueName: ".jpg"; ValueData: "Floaty.Image"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Floaty\Capabilities\FileAssociations"; ValueType: string; ValueName: ".jpeg"; ValueData: "Floaty.Image"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Floaty\Capabilities\FileAssociations"; ValueType: string; ValueName: ".png"; ValueData: "Floaty.Image"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Floaty\Capabilities\FileAssociations"; ValueType: string; ValueName: ".bmp"; ValueData: "Floaty.Image"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Floaty\Capabilities\FileAssociations"; ValueType: string; ValueName: ".gif"; ValueData: "Floaty.Image"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Floaty\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tif"; ValueData: "Floaty.Image"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Floaty\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tiff"; ValueData: "Floaty.Image"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Floaty\Capabilities\FileAssociations"; ValueType: string; ValueName: ".webp"; ValueData: "Floaty.Image"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Floaty\Capabilities\FileAssociations"; ValueType: string; ValueName: ".pdf"; ValueData: "Floaty.Pdf"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "Floaty"; ValueData: "Software\Floaty\Capabilities"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExeName}"; Description: "Floaty starten"; Flags: postinstall nowait skipifsilent
