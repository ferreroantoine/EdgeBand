; Installeur EdgeBand (Inno Setup 6)
; Compilation : ISCC.exe /DAppVersion=1.0.0 installer\EdgeBand.iss
; Attend l'exe publié dans ..\publish\EdgeBand.exe

#ifndef AppVersion
  #define AppVersion "2.0.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\publish\EdgeBand.exe"
#endif

[Setup]
AppId={{6F3C2E71-8B5A-4C2D-9E47-EDB4A9D10B57}
AppName=EdgeBand
AppVersion={#AppVersion}
AppVerName=EdgeBand {#AppVersion}
AppPublisher=EdgeBand
AppPublisherURL=https://github.com/ferreroantoine/EdgeBand
VersionInfoVersion={#AppVersion}
; Installation par utilisateur : aucun droit administrateur
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
DefaultDirName={autopf}\EdgeBand
DefaultGroupName=EdgeBand
DisableProgramGroupPage=yes
DisableDirPage=auto
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\dist
OutputBaseFilename=EdgeBand-Setup-{#AppVersion}
SetupIconFile=..\assets\EdgeBand.ico
UninstallDisplayIcon={app}\EdgeBand.exe
UninstallDisplayName=EdgeBand
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=no

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
french.AutoStart=Démarrer EdgeBand avec Windows
english.AutoStart=Start EdgeBand with Windows
french.LaunchNow=Lancer EdgeBand maintenant
english.LaunchNow=Launch EdgeBand now
french.Settings=Réglages EdgeBand
english.Settings=EdgeBand settings

[Tasks]
Name: "autostart"; Description: "{cm:AutoStart}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\EdgeBand"; Filename: "{app}\EdgeBand.exe"; Comment: "{cm:Settings}"
Name: "{autodesktop}\EdgeBand"; Filename: "{app}\EdgeBand.exe"; Tasks: desktopicon

[Registry]
; Même valeur que l'option « Démarrer avec Windows » de l'app
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "EdgeBand"; \
  ValueData: """{app}\EdgeBand.exe"" --background"; Tasks: autostart; Flags: uninsdeletevalue

[Run]
Filename: "{app}\EdgeBand.exe"; Description: "{cm:LaunchNow}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
{ Ferme proprement une instance en cours (retire la bande et restaure la zone de travail). }
procedure QuitRunningInstance(const Exe: String);
var
  Code: Integer;
begin
  if FileExists(Exe) then
  begin
    Exec(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(1500);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  QuitRunningInstance(ExpandConstant('{app}\EdgeBand.exe'));
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  QuitRunningInstance(ExpandConstant('{app}\EdgeBand.exe'));
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    { L'app a pu activer le démarrage automatique elle-même. }
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'EdgeBand');
end;
