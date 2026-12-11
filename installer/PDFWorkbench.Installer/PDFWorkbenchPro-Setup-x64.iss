; PDF Workbench Pro — Windows x64 Inno Setup 6 Installer Script
; Produces: PDFWorkbenchPro-Setup-x64.exe

#ifndef PublishDir
  #define PublishDir "..\..\artifacts\publish\win-x64"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\dist"
#endif

[Setup]
AppId={{8D6D44A2-7F3E-4C19-A923-9A0E8B6A1101}
AppName=PDF Workbench Pro
AppVersion=1.0.0
AppPublisher=PDF Workbench Pro
DefaultDirName={autopf}\PDF Workbench Pro
DefaultGroupName=PDF Workbench Pro
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=PDFWorkbenchPro-Setup-x64
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ChangesAssociations=yes
UninstallDisplayIcon={app}\PDFWorkbenchPro.exe

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &Desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked
Name: "associatepdf"; Description: "Register PDF Workbench Pro as an option for &PDF (.pdf) files"; GroupDescription: "File associations:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\PDF Workbench Pro"; Filename: "{app}\PDFWorkbenchPro.exe"
Name: "{group}\Uninstall PDF Workbench Pro"; Filename: "{uninstallexe}"
Name: "{autodesktop}\PDF Workbench Pro"; Filename: "{app}\PDFWorkbenchPro.exe"; Tasks: desktopicon

[Registry]
; Optional per-user PDF file association (only when user explicitly opts in)
Root: HKCU; Subkey: "Software\Classes\.pdf\OpenWithProgids"; ValueType: string; ValueName: "PDFWorkbenchPro.Document"; ValueData: ""; Flags: uninsdeletevalue; Tasks: associatepdf
Root: HKCU; Subkey: "Software\Classes\PDFWorkbenchPro.Document"; ValueType: string; ValueName: ""; ValueData: "PDF Document"; Flags: uninsdeletekey; Tasks: associatepdf
Root: HKCU; Subkey: "Software\Classes\PDFWorkbenchPro.Document\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\PDFWorkbenchPro.exe"" ""%1"""; Flags: uninsdeletekey; Tasks: associatepdf

[Run]
Filename: "{app}\PDFWorkbenchPro.exe"; Description: "Launch PDF Workbench Pro"; Flags: nowait postinstall skipifsilent

; Note: User settings in %AppData%\PDFWorkbenchPro and user documents are intentionally
; preserved during upgrades and never deleted on uninstall.
