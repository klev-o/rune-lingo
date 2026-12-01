[Setup]
AppId=RuneLingo.Companion
AppName=RuneLingo
AppVersion={#CompanionVersion}
AppPublisher=RuneLingo
VersionInfoCopyright=Copyright (c) 2026 Klev-o
DefaultDirName={localappdata}\Programs\RuneLingo
DefaultGroupName=RuneLingo
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
DisableProgramGroupPage=yes
DisableDirPage=yes
UsePreviousTasks=yes
CloseApplications=yes
CloseApplicationsFilter=RuneLingo.Companion.exe
RestartApplications=no
UninstallDisplayIcon={app}\RuneLingo.Companion.exe
SetupIconFile=..\companion\RuneLingo.Companion\Assets\RuneLingo.ico
LicenseFile=..\docs\third-party\Microsoft-DotNet-Library-License.txt
Compression=lzma2/fast
OutputBaseFilename=RuneLingoSetup
WizardStyle=modern
ShowLanguageDialog=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[CustomMessages]
en.AddonTitle=WoW Forever addon
ru.AddonTitle=Аддон WoW Forever
en.AddonChoice=Choose where to install the addon.
ru.AddonChoice=Выберите способ установки аддона.
en.AddonInstall=Install the addon from this setup
ru.AddonInstall=Установить аддон из этого установщика
en.AddonSkip=Install only Companion (for example, when CurseForge manages the addon)
ru.AddonSkip=Установить только Companion (например, если аддон обновляет CurseForge)
en.GamePage=Find WoW Forever
ru.GamePage=Найдите WoW Forever
en.GameBrowse=Select the WoW Forever game folder.
ru.GameBrowse=Выберите папку установленной игры.
en.GameHint=Select the World of Warcraft or _forever_ folder. The addon goes into Interface\AddOns.
ru.GameHint=Выберите папку World of Warcraft или _forever_. Аддон будет установлен в Interface\AddOns.
en.GameInvalid=WoW Forever was not found there. Select the folder containing _forever_ or its game executable.
ru.GameInvalid=WoW Forever не найден. Укажите папку с _forever_ или папку самого клиента.
en.AddonReplace=RuneLingo is already in this game folder. Replace the addon files? If you use CurseForge, go back and choose Companion only.
ru.AddonReplace=RuneLingo уже есть в этой папке игры. Заменить файлы аддона? Если аддон обновляет CurseForge, вернитесь к выбору «Только Companion».
en.AddonNewer=This folder already has a newer RuneLingo addon. Go back and choose Companion only.
ru.AddonNewer=В этой папке уже есть более новая версия аддона. Вернитесь назад и выберите «Только Companion».
en.Startup=Start RuneLingo in the tray when signing in to Windows
ru.Startup=Запускать RuneLingo в трее при входе в Windows
en.Start=Open RuneLingo Companion
ru.Start=Открыть RuneLingo Companion

[Tasks]
Name: "startup"; Description: "{cm:Startup}"; Flags: unchecked; Check: not UpdateOnly

[Files]
Source: "{#Payload}\RuneLingo.Companion.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\companion\RuneLingo.Companion\Assets\RuneLingo.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"
Source: "..\docs\third-party\Microsoft-DotNet-Library-License.txt"; DestDir: "{app}\licenses"
Source: "{#Payload}\licenses\*"; DestDir: "{app}\licenses"
Source: "{#Addon}\*"; DestDir: "{code:AddonFolder}"; Flags: ignoreversion uninsneveruninstall recursesubdirs createallsubdirs; Check: InstallAddon
Source: "..\LICENSE"; DestDir: "{code:AddonFolder}"; Flags: uninsneveruninstall; Check: InstallAddon

[Icons]
Name: "{autoprograms}\RuneLingo"; Filename: "{app}\RuneLingo.Companion.exe"; IconFilename: "{app}\RuneLingo.ico"
Name: "{userstartup}\RuneLingo"; Filename: "{app}\RuneLingo.Companion.exe"; Parameters: "--tray"; IconFilename: "{app}\RuneLingo.ico"; Tasks: startup; Check: not UpdateOnly

[Registry]
Root: HKCU; Subkey: "Software\RuneLingo\Companion"; ValueType: string; ValueName: "InstallPath"; ValueData: "{app}"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\RuneLingo\Companion"; ValueType: string; ValueName: "Language"; ValueData: "{language}"; Flags: createvalueifdoesntexist
Root: HKCU; Subkey: "Software\RuneLingo\Companion"; ValueType: string; ValueName: "GamePath"; ValueData: "{code:GameFolder}"; Check: InstallAddon

[Run]
Filename: "{app}\RuneLingo.Companion.exe"; Description: "{cm:Start}"; Flags: nowait postinstall skipifsilent

[Code]
var
  ComponentPage: TInputOptionWizardPage;
  GamePage: TInputDirWizardPage;
  SelectedGame: String;

function UpdateOnly: Boolean;
begin
  Result := ExpandConstant('{param:COMPANIONUPDATE|0}') = '1';
end;

function ResolveGame(const Path: String): String;
var
  Candidate: String;
begin
  Result := '';
  if Path = '' then Exit;
  Candidate := RemoveBackslashUnlessRoot(Path);
  if CompareText(ExtractFileName(Candidate), '_forever_') <> 0 then
    Candidate := AddBackslash(Candidate) + '_forever_';
  if FileExists(AddBackslash(Candidate) + 'Wow.exe') or
     FileExists(AddBackslash(Candidate) + 'WowForever.exe') then
    Result := Candidate;
end;

function DetectGame: String;
var
  Root, Saved, Drive: String;
  Letter: Integer;
begin
  Result := ResolveGame(ExpandConstant('{param:WOWPATH|}'));
  if Result <> '' then Exit;
  if RegQueryStringValue(HKCU, 'Software\RuneLingo\Companion', 'GamePath', Saved) then
    Result := ResolveGame(Saved);
  if Result <> '' then Exit;
  if RegQueryStringValue(HKLM32, 'SOFTWARE\Blizzard Entertainment\World of Warcraft', 'InstallPath', Root) then
    Result := ResolveGame(Root);
  if Result <> '' then Exit;
  Result := ResolveGame(ExpandConstant('{pf32}\World of Warcraft'));
  if Result <> '' then Exit;
  for Letter := Ord('C') to Ord('Z') do begin
    Drive := Chr(Letter) + ':\';
    Result := ResolveGame(Drive + 'Games\World of Warcraft');
    if Result = '' then Result := ResolveGame(Drive + 'World of Warcraft');
    if Result <> '' then Exit;
  end;
end;

function GameFolder(Param: String): String;
begin
  Result := SelectedGame;
end;

function AddonFolder(Param: String): String;
begin
  Result := AddBackslash(SelectedGame) + 'Interface\AddOns\RuneLingo';
end;

function InstallAddon: Boolean;
begin
  Result := not UpdateOnly and (SelectedGame <> '') and (ComponentPage.SelectedValueIndex = 0);
end;

procedure InitializeWizard;
var
  ExistingAddon: Boolean;
begin
  if not UpdateOnly then SelectedGame := DetectGame;
  ExistingAddon := (SelectedGame <> '') and FileExists(AddonFolder('') + '\RuneLingo.toc');
  ComponentPage := CreateInputOptionPage(wpWelcome, CustomMessage('AddonTitle'), CustomMessage('AddonChoice'), '', True, False);
  ComponentPage.Add(CustomMessage('AddonInstall'));
  ComponentPage.Add(CustomMessage('AddonSkip'));
  if ExistingAddon or UpdateOnly then ComponentPage.SelectedValueIndex := 1
  else ComponentPage.SelectedValueIndex := 0;
  GamePage := CreateInputDirPage(ComponentPage.ID, CustomMessage('GamePage'), CustomMessage('GameBrowse'),
    CustomMessage('GameHint'), False, '');
  GamePage.Add('WoW Forever');
  GamePage.Values[0] := SelectedGame;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := ((PageID = ComponentPage.ID) and UpdateOnly) or
    ((PageID = GamePage.ID) and (UpdateOnly or (ComponentPage.SelectedValueIndex <> 0)));
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Toc, Line: String;
  Lines: TArrayOfString;
  Index: Integer;
  ExistingVersion, BundledVersion: Int64;
begin
  Result := True;
  if CurPageID <> GamePage.ID then Exit;
  SelectedGame := ResolveGame(GamePage.Values[0]);
  if SelectedGame = '' then begin
    SuppressibleMsgBox(CustomMessage('GameInvalid'), mbError, MB_OK, IDOK);
    Result := False;
    Exit;
  end;
  Toc := AddonFolder('') + '\RuneLingo.toc';
  if not FileExists(Toc) then Exit;
  if LoadStringsFromFile(Toc, Lines) and StrToVersion('{#AddonVersion}.0', BundledVersion) then
    for Index := 0 to GetArrayLength(Lines) - 1 do begin
      Line := Trim(Lines[Index]);
      if Pos('## Version:', Line) = 1 then begin
        if StrToVersion(Trim(Copy(Line, 12, Length(Line))) + '.0', ExistingVersion) and (ExistingVersion > BundledVersion) then begin
          SuppressibleMsgBox(CustomMessage('AddonNewer'), mbError, MB_OK, IDOK);
          Result := False;
          Exit;
        end;
        Break;
      end;
    end;
  Result := SuppressibleMsgBox(CustomMessage('AddonReplace'), mbConfirmation, MB_YESNO, IDNO) = IDYES;
end;
