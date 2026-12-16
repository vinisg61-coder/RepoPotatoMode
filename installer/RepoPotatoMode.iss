; Instalador Windows do Repo Potato Mode (R.E.P.O. + BepInEx 5)
; Compile com Inno Setup 6.7+ (ISCC.exe) usando scripts\package-release.ps1.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SiteUrl
  #define SiteUrl "https://vinisg61-coder.github.io/RepoPotatoMode/"
#endif
#ifndef PayloadDir
  #define PayloadDir "..\build\payload"
#endif
#ifndef OutputDir
  #define OutputDir "..\docs\downloads"
#endif

[Setup]
AppId={{7B5D3F0A-2B0D-4B7E-9C5B-6E2F1D4A8C31}
AppName=Repo Potato Mode
AppVersion={#AppVersion}
AppVerName=Repo Potato Mode {#AppVersion}
AppPublisher=Repo Potato Mode
AppPublisherURL={#SiteUrl}
AppSupportURL={#SiteUrl}/issues
AppUpdatesURL={#SiteUrl}/releases
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName=Repo Potato Mode
VersionInfoProductVersion={#AppVersion}
VersionInfoDescription=Instalador do Repo Potato Mode para R.E.P.O. (BepInEx 5)
VersionInfoCompany=Repo Potato Mode
DefaultDirName={code:GetDefaultGameDir}
DefaultGroupName=Repo Potato Mode
DisableProgramGroupPage=yes
DisableDirPage=no
DirExistsWarning=no
OutputDir={#OutputDir}
OutputBaseFilename=RepoPotatoMode-Setup-{#AppVersion}
SetupIconFile=assets\RepoPotatoMode.ico
UninstallDisplayName=Repo Potato Mode {#AppVersion}
UninstallDisplayIcon={uninstallexe}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=6.1sp1
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
ShowLanguageDialog=no
SetupLogging=yes
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Files]
; Plugin: sempre atualiza.
Source: "{#PayloadDir}\RepoPotatoMode.dll"; DestDir: "{app}\BepInEx\plugins"; Flags: ignoreversion overwritereadonly

; BepInEx 5.4.23.6 (Windows x64): instala somente o que ainda nao existe,
; preservando BepInEx/config/plugins de quem ja usa outros mods.
Source: "{#PayloadDir}\winhttp.dll"; DestDir: "{app}"; Flags: onlyifdoesntexist
Source: "{#PayloadDir}\doorstop_config.ini"; DestDir: "{app}"; Flags: onlyifdoesntexist
Source: "{#PayloadDir}\.doorstop_version"; DestDir: "{app}"; Flags: onlyifdoesntexist
Source: "{#PayloadDir}\changelog.txt"; DestDir: "{app}"; Flags: onlyifdoesntexist
Source: "{#PayloadDir}\BepInEx\core\*"; DestDir: "{app}\BepInEx\core"; Flags: onlyifdoesntexist

[UninstallDelete]
Type: files; Name: "{app}\BepInEx\plugins\RepoPotatoMode.dll"
Type: files; Name: "{app}\BepInEx\config\RepoPotatoMode.cfg"

[Run]
Filename: "{#SiteUrl}"; Description: "Abrir o site do Repo Potato Mode"; Flags: postinstall shellexec nowait skipifsilent unchecked

[Code]
function NormalizePath(const P: string): string;
begin
  Result := P;
  StringChangeEx(Result, '/', '\', True);
end;

function IsGameDir(const Dir: string): Boolean;
var
  Base: string;
begin
  Result := False;
  if Dir = '' then
    Exit;
  Base := AddBackslash(Dir);
  Result := FileExists(Base + 'REPO.exe') and DirExists(Base + 'REPO_Data\Managed');
end;

procedure FindGameInLibraryFolders(const VdfPath: string; var GameDir: string);
var
  Lines: TArrayOfString;
  I, P1, P2: Integer;
  Line, LibPath, Candidate: string;
begin
  if GameDir <> '' then
    Exit;
  if not LoadStringsFromFile(VdfPath, Lines) then
    Exit;

  for I := 0 to GetArrayLength(Lines) - 1 do
  begin
    if GameDir <> '' then
      Exit;
    Line := Trim(Lines[I]);
    if Copy(Line, 1, 6) <> '"path"' then
      Continue;

    P1 := 7;
    while (P1 <= Length(Line)) and (Line[P1] <> '"') do
      P1 := P1 + 1;
    if P1 > Length(Line) then
      Continue;

    P2 := P1 + 1;
    while (P2 <= Length(Line)) and (Line[P2] <> '"') do
      P2 := P2 + 1;
    if P2 > Length(Line) then
      Continue;

    LibPath := Copy(Line, P1 + 1, P2 - P1 - 1);
    StringChangeEx(LibPath, '\\', '\', True);
    LibPath := NormalizePath(LibPath);
    Candidate := AddBackslash(LibPath) + 'steamapps\common\REPO';
    if IsGameDir(Candidate) then
      GameDir := Candidate;
  end;
end;

function FindGameFromSteamRoot(const Root: string): string;
var
  SteamRoot, Candidate: string;
begin
  Result := '';
  if Root = '' then
    Exit;
  SteamRoot := NormalizePath(Root);

  Candidate := AddBackslash(SteamRoot) + 'steamapps\common\REPO';
  if IsGameDir(Candidate) then
  begin
    Result := Candidate;
    Exit;
  end;

  FindGameInLibraryFolders(AddBackslash(SteamRoot) + 'steamapps\libraryfolders.vdf', Result);
end;

function GetDefaultGameDir(Param: string): string;
var
  SteamPath, Found: string;
begin
  Found := '';

  if RegQueryStringValue(HKCU, 'Software\Valve\Steam', 'SteamPath', SteamPath) then
    Found := FindGameFromSteamRoot(SteamPath);

  if Found = '' then
  begin
    if RegQueryStringValue(HKLM, 'SOFTWARE\WOW6432Node\Valve\Steam', 'InstallPath', SteamPath) then
      Found := FindGameFromSteamRoot(SteamPath);
  end;

  if Found = '' then
  begin
    if RegQueryStringValue(HKLM, 'SOFTWARE\Valve\Steam', 'InstallPath', SteamPath) then
      Found := FindGameFromSteamRoot(SteamPath);
  end;

  if Found <> '' then
    Result := Found
  else
    Result := 'C:\Program Files (x86)\Steam\steamapps\common\REPO';
end;

function IsRepoRunning(): Boolean;
var
  ResultCode: Integer;
  TempFile: string;
  Lines: TArrayOfString;
begin
  Result := False;
  TempFile := ExpandConstant('{tmp}\repo-tasklist.txt');
  if Exec(ExpandConstant('{cmd}'), '/C tasklist /FI "IMAGENAME eq REPO.exe" /NH > "' + TempFile + '" 2>NUL', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
  begin
    if LoadStringsFromFile(TempFile, Lines) then
    begin
      if (GetArrayLength(Lines) > 0) and (Pos('REPO.exe', Lines[0]) > 0) then
        Result := True;
    end;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID = wpSelectDir then
  begin
    if not IsGameDir(WizardDirValue) then
    begin
      MsgBox('Selecione a pasta onde o R.E.P.O. está instalado.' + #13#10 + #13#10 +
        'Ela deve conter REPO.exe e a pasta REPO_Data.' + #13#10 + #13#10 +
        'No Steam: clique com o botão direito em R.E.P.O. > Gerenciar > Explorar arquivos locais.',
        mbError, MB_OK);
      Result := False;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if IsRepoRunning() then
    Result := 'O R.E.P.O. está aberto. Feche o jogo completamente e clique em Instalar novamente.';
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and (not WizardSilent) then
  begin
    MsgBox('Repo Potato Mode instalado com sucesso!' + #13#10 + #13#10 +
      'Entre no R.E.P.O.: o modo Potato já inicia ativo.' + #13#10 +
      'F8 liga/desliga | F9/F10 mudam o preset | F11 alterna tela cheia esticada/janela.' + #13#10 + #13#10 +
      'Configuração: BepInEx\config\RepoPotatoMode.cfg' + #13#10 +
      'Para desinstalar: Configurações do Windows > Aplicativos > Repo Potato Mode.',
      mbInformation, MB_OK);
  end;
end;
