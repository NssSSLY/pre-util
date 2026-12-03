#ifndef MyAppVersion
  #define MyAppVersion "0.1.0"
#endif
#ifndef StageDir
  #define StageDir "..\artifacts\stage"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif

[Setup]
AppId={{8E9B4C2A-3D71-4F2E-9A15-6B8C4E2F1A09}
AppName=Toolbox
AppVersion={#MyAppVersion}
AppVerName=Toolbox {#MyAppVersion}
AppPublisher=Toolbox
DefaultDirName={autopf}\Toolbox
DefaultGroupName=Toolbox
AllowNoIcons=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=Toolbox-Setup-{#MyAppVersion}
SetupIconFile=..\src\Toolbox.App\Assets\app.ico
UninstallDisplayIcon={app}\Toolbox.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
DisableWelcomePage=no
ChangesEnvironment=yes
CloseApplications=yes
RestartApplications=no

[Languages]
#ifdef UseChineseIsl
Name: "chinesesimplified"; MessagesFile: "{#UseChineseIsl}"
#endif
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式 / Create desktop shortcut"; GroupDescription: "附加选项 / Additional tasks:"
Name: "addtopath"; Description: "添加到用户 PATH（可在终端直接运行 Toolbox）/ Add to user PATH"; GroupDescription: "附加选项 / Additional tasks:"

[Files]
Source: "{#StageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Toolbox"; Filename: "{app}\Toolbox.exe"
Name: "{group}\卸载 Toolbox"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Toolbox"; Filename: "{app}\Toolbox.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Toolbox.exe"; Description: "立即启动 Toolbox / Launch Toolbox"; Flags: nowait postinstall skipifsilent

[Code]
const
  EnvKey = 'Environment';

procedure AddToUserPath(const Dir: string);
var
  Paths: string;
begin
  if not RegQueryStringValue(HKEY_CURRENT_USER, EnvKey, 'Path', Paths) then
    Paths := '';
  if Pos(';' + Uppercase(Dir) + ';', ';' + Uppercase(Paths) + ';') > 0 then
    Exit;
  if (Length(Paths) > 0) and (Paths[Length(Paths)] <> ';') then
    Paths := Paths + ';';
  Paths := Paths + Dir;
  RegWriteExpandStringValue(HKEY_CURRENT_USER, EnvKey, 'Path', Paths);
end;

procedure RemoveFromUserPath(const Dir: string);
var
  Paths, UpperDir, P, Part, ResultPaths: string;
  SepPos: Integer;
begin
  if not RegQueryStringValue(HKEY_CURRENT_USER, EnvKey, 'Path', Paths) then
    Exit;
  UpperDir := Uppercase(Dir);
  P := Paths;
  ResultPaths := '';
  while Length(P) > 0 do
  begin
    SepPos := Pos(';', P);
    if SepPos > 0 then
    begin
      Part := Copy(P, 1, SepPos - 1);
      Delete(P, 1, SepPos);
    end
    else
    begin
      Part := P;
      P := '';
    end;
    if (Length(Part) > 0) and (Uppercase(Part) <> UpperDir) then
    begin
      if Length(ResultPaths) > 0 then
        ResultPaths := ResultPaths + ';';
      ResultPaths := ResultPaths + Part;
    end;
  end;
  RegWriteExpandStringValue(HKEY_CURRENT_USER, EnvKey, 'Path', ResultPaths);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and WizardIsTaskSelected('addtopath') then
    AddToUserPath(ExpandConstant('{app}'));
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    RemoveFromUserPath(ExpandConstant('{app}'));
end;
