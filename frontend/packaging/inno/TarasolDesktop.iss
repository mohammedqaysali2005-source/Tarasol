; ============================================================================
; Tarasol Desktop (WPF .NET 8 Self-Contained win-x64) — Inno Setup 6 Script
; No manual .NET installation required on employee workstations.
; Supports interactive server URL prompt AND silent GPO deployment:
;   TarasolDesktop-Setup.exe /VERYSILENT /SERVERURL="https://tarasol.authority.local"
; ============================================================================

#ifndef MyAppVersion
  #define MyAppVersion "2.0.0"
#endif

#ifndef PublishDir
  #define PublishDir "out\win-x64-selfcontained"
#endif

#ifndef OutputDir
  #define OutputDir "out"
#endif

#define MyAppName "نظام تراسل"
#define MyAppPublisher "نظام تراسل للمراسلات الإدارية"
#define MyAppExeName "Tarasol.Desktop.Wpf.exe"

[Setup]
AppId={{D3F5B9E1-7C42-4F8B-91D2-884A3E6B0C21}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\TarasolDesktop
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir={#OutputDir}
OutputBaseFilename=TarasolDesktop-Setup-{#MyAppVersion}
SetupIconFile=..\..\src\Tarasol.Desktop.Wpf\Assets\Brand\TarasulDesktop.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
CloseApplications=force

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a Desktop shortcut (اختصار على سطح المكتب)"; GroupDescription: "Shortcuts:"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "appsettings.json"

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "تشغيل نظام تراسل الآن"; Flags: nowait postinstall skipifsilent

[Code]
var
  ServerUrlPage: TInputQueryWizardPage;
  ResolvedServerUrl: String;

function NormalizeUrl(Raw: String): String;
var
  U: String;
begin
  U := Trim(Raw);
  while (Length(U) > 0) and (U[Length(U)] = '/') do
    Delete(U, Length(U), 1);
  Result := U;
end;

function IsValidServerUrl(U: String): Boolean;
var
  Lower: String;
begin
  Lower := LowerCase(U);
  Result := ((Copy(Lower, 1, 8) = 'https://') and (Length(U) > 10)) or
            ((Copy(Lower, 1, 7) = 'http://') and (Length(U) > 9));
end;

function GetCliServerUrl(): String;
var
  I: Integer;
  P, LowerP: String;
begin
  Result := '';
  for I := 1 to ParamCount do
  begin
    P := ParamStr(I);
    LowerP := LowerCase(P);
    if Copy(LowerP, 1, 11) = '/serverurl=' then
    begin
      Result := NormalizeUrl(Copy(P, 12, Length(P)));
      Exit;
    end;
  end;
end;

function EscapeJsonString(S: String): String;
begin
  Result := S;
  StringChangeEx(Result, '\', '\\', True);
  StringChangeEx(Result, '"', '\"', True);
end;

procedure InitializeWizard();
var
  CliUrl: String;
begin
  CliUrl := GetCliServerUrl();
  ServerUrlPage := CreateInputQueryPage(
    wpSelectDir,
    'إعداد عنوان خادم نظام تراسل',
    'أدخل رابط الخادم المركزي داخل الشبكة الداخلية (مثال: https://tarasol.local أو http://192.168.1.50)',
    'يُحفظ هذا العنوان داخل ملف appsettings.json ويمكن تعديله لاحقاً عبر GPO أو بتكرار المثبّت.');
  ServerUrlPage.Add('رابط الخادم المركزي (Server URL):', False);
  if CliUrl <> '' then
    ServerUrlPage.Values[0] := CliUrl
  else
    ServerUrlPage.Values[0] := '';
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if (PageID = ServerUrlPage.ID) and (GetCliServerUrl() <> '') then
    Result := True;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Candidate: String;
begin
  Result := True;
  if CurPageID = ServerUrlPage.ID then
  begin
    Candidate := NormalizeUrl(ServerUrlPage.Values[0]);
    if not IsValidServerUrl(Candidate) then
    begin
      MsgBox('يرجى إدخال رابط صحيح يبدأ بـ https:// أو http:// (مثال: https://tarasol.local).', mbError, MB_OK);
      Result := False;
      Exit;
    end;
    ResolvedServerUrl := Candidate;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  CliUrl: String;
begin
  Result := '';
  if ResolvedServerUrl = '' then
  begin
    CliUrl := GetCliServerUrl();
    if IsValidServerUrl(CliUrl) then
      ResolvedServerUrl := CliUrl
    else if WizardSilent then
      Result := 'Silent install requires /SERVERURL="https://your-server" parameter.';
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ConfigPath, JsonBody: String;
begin
  if (CurStep = ssPostInstall) and (ResolvedServerUrl <> '') then
  begin
    ConfigPath := ExpandConstant('{app}\appsettings.json');
    JsonBody := '{' + #13#10 + '  "ApiBaseUrl": "' + EscapeJsonString(ResolvedServerUrl) + '"' + #13#10 + '}' + #13#10;
    SaveStringToFile(ConfigPath, JsonBody, False);
  end;
end;
