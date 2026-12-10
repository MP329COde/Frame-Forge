; Installateur Windows de FrameForge (Inno Setup 6).
; Variables d'environnement requises : FRAMEFORGE_VERSION (X.Y.Z), FRAMEFORGE_ARCH (x64compatible ou arm64),
; FRAMEFORGE_DESKTOP_DIR et FRAMEFORGE_CLI_DIR (publications autonomes), FRAMEFORGE_OUTPUT_DIR.
; Installation par utilisateur, sans droits administrateur. L'installateur n'est pas signé.
#define AppVersion GetEnv("FRAMEFORGE_VERSION")
#define Arch GetEnv("FRAMEFORGE_ARCH")
#define DesktopDir GetEnv("FRAMEFORGE_DESKTOP_DIR")
#define CliDir GetEnv("FRAMEFORGE_CLI_DIR")
#define OutputDir GetEnv("FRAMEFORGE_OUTPUT_DIR")

[Setup]
AppId={{6F1D5E4A-3B7C-4C0B-9A62-2E5B7D0F4A11}
AppName=FrameForge
AppVersion={#AppVersion}
AppPublisher=FrameForge
DefaultDirName={autopf}\FrameForge
DefaultGroupName=FrameForge
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed={#Arch}
ArchitecturesInstallIn64BitMode={#Arch}
Compression=lzma2
SolidCompression=yes
OutputDir={#OutputDir}
OutputBaseFilename=FrameForge-Setup-{#AppVersion}-{#Arch}
SetupIconFile=FrameForge.ico
UninstallDisplayIcon={app}\desktop\FrameForge.Desktop.exe
WizardStyle=modern

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "addtopath"; Description: "Ajouter la commande « frameforge » au PATH de l'utilisateur"; Flags: unchecked
Name: "desktopicon"; Description: "Créer un raccourci sur le bureau"; Flags: unchecked

[Files]
Source: "{#DesktopDir}\*"; DestDir: "{app}\desktop"; Flags: recursesubdirs ignoreversion
Source: "{#CliDir}\*"; DestDir: "{app}\cli"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\FrameForge"; Filename: "{app}\desktop\FrameForge.Desktop.exe"
Name: "{autodesktop}\FrameForge"; Filename: "{app}\desktop\FrameForge.Desktop.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Environment"; ValueType: expandsz; ValueName: "Path"; ValueData: "{olddata};{app}\cli"; Tasks: addtopath; Check: NeedsAddPath(ExpandConstant('{app}\cli'))

[Run]
Filename: "{app}\desktop\FrameForge.Desktop.exe"; Description: "Lancer FrameForge"; Flags: nowait postinstall skipifsilent

[Code]
function NeedsAddPath(Param: string): Boolean;
var
  OrigPath: string;
begin
  if not RegQueryStringValue(HKCU, 'Environment', 'Path', OrigPath) then
  begin
    Result := True;
    Exit;
  end;
  Result := Pos(';' + Lowercase(Param) + ';', ';' + Lowercase(OrigPath) + ';') = 0;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  CurrentPath, Entry: string;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    Entry := ExpandConstant('{app}\cli');
    if RegQueryStringValue(HKCU, 'Environment', 'Path', CurrentPath) then
    begin
      StringChangeEx(CurrentPath, ';' + Entry, '', True);
      StringChangeEx(CurrentPath, Entry + ';', '', True);
      StringChangeEx(CurrentPath, Entry, '', True);
      RegWriteExpandStringValue(HKCU, 'Environment', 'Path', CurrentPath);
    end;
  end;
end;
