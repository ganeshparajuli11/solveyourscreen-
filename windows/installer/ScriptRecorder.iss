; Inno Setup script for Script Recorder (Windows)
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish"
#endif

[Setup]
AppId={{6F0C7D5E-4B0B-4C55-9E7E-5C2B1F1D7A11}
AppName=Script Recorder
AppVersion={#AppVersion}
AppPublisher=Ganesh Parajuli
AppPublisherURL=https://ganeshparajuli11.github.io/solveyourscreen-/
AppSupportURL=https://github.com/ganeshparajuli11/solveyourscreen-/issues
DefaultDirName={localappdata}\Programs\Script Recorder
DefaultGroupName=Script Recorder
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..\dist
OutputBaseFilename=ScriptRecorder-Windows-Setup
SetupIconFile=..\src\ScriptRecorder\Assets\app.ico
UninstallDisplayIcon={app}\ScriptRecorder.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
LicenseFile=..\..\LICENSE
CloseApplications=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Script Recorder"; Filename: "{app}\ScriptRecorder.exe"
Name: "{autodesktop}\Script Recorder"; Filename: "{app}\ScriptRecorder.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\ScriptRecorder.exe"; Description: "Open Script Recorder now"; Flags: nowait postinstall skipifsilent
