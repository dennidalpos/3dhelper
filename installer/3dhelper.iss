; Installer per utente, senza diritti di amministratore. Si crea con build\build-installer.ps1.
#ifndef AppVersion
  #error Avvia build\build-installer.ps1
#endif
; Suffisso del nome file per il numero build (es. -build.12); vuoto se non passato.
#ifndef BuildSuffix
  #define BuildSuffix ""
#endif

[Setup]
AppId={{6C0E7B0B-5B0A-4C53-9E36-3D1E1B7A4F21}
AppName=3dhelper
AppVersion={#AppVersion}
AppPublisher=dennidalpos
DefaultDirName={localappdata}\Programs\3dhelper
DefaultGroupName=3dhelper
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\artifacts\installer
OutputBaseFilename=3dhelper-{#AppVersion}{#BuildSuffix}-setup
SetupIconFile=..\src\ThreeDHelper.App\Assets\3dhelper.ico
UninstallDisplayIcon={app}\3dhelper.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"

[InstallDelete]
; Un aggiornamento non deve lasciare librerie della versione precedente.
Type: files; Name: "{app}\*.dll"
; Documentazione XML di WebView2 non più distribuita da 947d909, ma rimasta dopo gli aggiornamenti.
Type: files; Name: "{app}\Microsoft.Web.WebView2.*.xml"

[Files]
Source: "..\artifacts\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\CREDITS.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\3dhelper"; Filename: "{app}\3dhelper.exe"
Name: "{autodesktop}\3dhelper"; Filename: "{app}\3dhelper.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\3dhelper.exe"; Description: "{cm:LaunchProgram,3dhelper}"; Flags: nowait postinstall skipifsilent

; La disinstallazione rimuove solo il programma: la cartella dei progetti e i dati in
; %LOCALAPPDATA%\3dhelper (indice, anteprime, registro dei riordini) restano.
