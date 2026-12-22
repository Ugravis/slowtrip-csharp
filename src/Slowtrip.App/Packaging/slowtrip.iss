; Windows installer (Inno Setup 6), built by scripts/package-windows.ps1.
; Per-user install: no administrator rights needed.
[Setup]
; Never change AppId: it is how an update finds the installed version.
AppId={{6E0B8E0B-5B0C-4C1E-9C39-3F6B7E2C4D51}
AppName=slowtrip
AppVersion={#Version}
AppVerName=slowtrip {#Version}
AppPublisher=Ulysse Pennetier
AppPublisherURL=https://github.com/Ugravis/slowtrip-csharp
VersionInfoVersion={#NumericVersion}
DefaultDirName={autopf}\slowtrip
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 11
MinVersion=10.0.22000
SetupIconFile=..\Assets\Icon\slowtrip.ico
UninstallDisplayIcon={app}\slowtrip.exe
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
OutputDir={#OutputPath}
OutputBaseFilename={#OutputName}

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "{#PublishPath}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\slowtrip"; Filename: "{app}\slowtrip.exe"
Name: "{autodesktop}\slowtrip"; Filename: "{app}\slowtrip.exe"; Tasks: desktopicon

[UninstallDelete]
Type: files; Name: "{app}\language.txt"

[Code]
{ The game starts in the language chosen here (see UiText.InstalledLanguage). }
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    if not SaveStringToFile(ExpandConstant('{app}\language.txt'), ActiveLanguage(), False) then
      Log('Could not save the language.');
end;

[Run]
Filename: "{app}\slowtrip.exe"; Description: "{cm:LaunchProgram,slowtrip}"; Flags: nowait postinstall skipifsilent
