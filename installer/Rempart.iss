; Programme d'installation de Rempart (Inno Setup 6).
; Compiler : publier d'abord (voir build-installer.ps1), puis ISCC.exe Rempart.iss

#define AppName "Rempart"
#define AppVersion "1.2.0"
#define AppExe "Rempart.exe"
#define PublishDir "..\publish"

[Setup]
AppId={{6E2B7C1A-4F3D-4C8E-9A51-2D7F0B9E3C41}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppName}
AppComments=Navigateur web performant et sécurisé
; Installation pour l'utilisateur courant : aucun droit administrateur nécessaire.
; (Option proposée au lancement pour installer pour tous les utilisateurs.)
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputDir=..\dist
OutputBaseFilename=Rempart-Installation-{#AppVersion}
SetupIconFile=..\Assets\rempart.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "Créer une icône sur le Bureau"; GroupDescription: "Raccourcis :"

[Files]
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; DestName: "THIRD-PARTY-NOTICES.txt"
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "Navigateur web sécurisé"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "Lancer {#AppName}"; Flags: nowait postinstall skipifsilent
; Mise à jour depuis Rempart (installation silencieuse) : Rempart est rouvert à la fin.
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: RelancerApres

[UninstallDelete]
; Les réglages et données de navigation sont dans %LOCALAPPDATA%\Rempart : supprimés seulement si l'utilisateur le demande.
Type: filesandordirs; Name: "{app}"

[Code]
// Vrai quand l'installation a été lancée par le bouton « Mise à jour » de Rempart.
function RelancerApres(): Boolean;
var i: Integer;
begin
  Result := False;
  for i := 1 to ParamCount do
    if CompareText(ParamStr(i), '/RELANCER') = 0 then Result := True;
end;

// Rempart a besoin du moteur Microsoft Edge WebView2 (présent d'origine sur Windows 11).
function WebView2Installed(): Boolean;
var v: String;
begin
  Result :=
    RegQueryStringValue(HKLM, 'SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', v) or
    RegQueryStringValue(HKCU, 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', v) or
    RegQueryStringValue(HKLM, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', v);
  if Result then Result := (v <> '') and (v <> '0.0.0.0');
end;

function InitializeSetup(): Boolean;
begin
  Result := True;
  if not WebView2Installed() then
    Result := SuppressibleMsgBox('Le moteur Microsoft Edge WebView2 est introuvable sur cet ordinateur.' + #13#10 +
      'Il est normalement inclus dans Windows 11 ; sinon, il se télécharge gratuitement sur le site de Microsoft' +
      ' (« WebView2 Runtime »).' + #13#10#13#10 + 'Continuer l''installation quand même ?',
      mbConfirmation, MB_YESNO, IDYES) = IDYES;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  // En mode silencieux, aucune question : les réglages sont conservés.
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent()) and DirExists(ExpandConstant('{localappdata}\Rempart')) then
    if MsgBox('Supprimer aussi les réglages de Rempart (pages de démarrage, liste de blocage, données de navigation) ?',
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      DelTree(ExpandConstant('{localappdata}\Rempart'), True, True, True);
end;
