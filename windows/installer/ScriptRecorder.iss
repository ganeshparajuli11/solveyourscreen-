; Inno Setup script for Script Recorder for Windows.
; Installs for the current user only (no admin prompt).

#define AppName "Script Recorder"
#ifndef AppVersion
  #define AppVersion "1.2.0"
#endif

[Setup]
AppId={{6F4C8C1E-2B7A-4E0D-9A55-5C1D3E7B9A21}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Script Recorder contributors
AppPublisherURL=https://ganeshparajuli11.github.io/solveyourscreen-/
AppSupportURL=https://github.com/ganeshparajuli11/solveyourscreen-/issues
DefaultDirName={localappdata}\Programs\Script Recorder
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputBaseFilename=ScriptRecorder-Windows-Setup
OutputDir=..\..\build\windows
SetupIconFile=..\ScriptRecorder.Windows\Assets\AppIcon.ico
UninstallDisplayIcon={app}\ScriptRecorder.exe
LicenseFile=..\..\LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
CloseApplications=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"

[Files]
Source: "..\ScriptRecorder.Windows\bin\x64\Release\*"; DestDir: "{app}"; Excludes: "*.pdb,*.xml"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\ScriptRecorder.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\ScriptRecorder.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\ScriptRecorder.exe"; Description: "Open Script Recorder"; Flags: nowait postinstall skipifsilent
