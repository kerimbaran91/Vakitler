; Kurulum dosyası – Namaz Vakitleri
#ifndef MyVersion
  #define MyVersion "1.0"
#endif
#ifndef Src
  #define Src "..\yayin"
#endif

[Setup]
AppId={{6F1C2B7A-4E3D-4B8A-9C51-2D7E8A1F0B93}
AppName=Namaz Vakitleri
AppVersion={#MyVersion}
AppVerName=Namaz Vakitleri {#MyVersion}
AppPublisher=Muslimgemeinde Vilsbiburg e.V.
DefaultDirName={localappdata}\Programs\NamazVakitleri
DefaultGroupName=Namaz Vakitleri
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
OutputDir=..\out
OutputBaseFilename=NamazVakitleri_v{#MyVersion}
SetupIconFile=app_icon.ico
UninstallDisplayIcon={app}\NamazVakitleri.exe
UninstallDisplayName=Namaz Vakitleri
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=force
RestartApplications=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[InstallDelete]
; Dateien des alten Flutter-Programms (v1.x) entfernen
Type: filesandordirs; Name: "{app}\data"
Type: files; Name: "{app}\flutter_windows.dll"
Type: files; Name: "{app}\*_plugin.dll"
Type: files; Name: "{app}\msvcp140*.dll"
Type: files; Name: "{app}\concrt140.dll"
Type: files; Name: "{app}\vcruntime140*.dll"

[Files]
Source: "{#Src}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Namaz Vakitleri"; Filename: "{app}\NamazVakitleri.exe"
Name: "{autodesktop}\Namaz Vakitleri"; Filename: "{app}\NamazVakitleri.exe"; Tasks: desktopicon

[Registry]
; Autostart-Eintrag beim Deinstallieren entfernen
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "NamazVakitleri"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\NamazVakitleri.exe"; Description: "{cm:LaunchProgram,Namaz Vakitleri}"; Flags: nowait postinstall

[UninstallRun]
Filename: "schtasks"; Parameters: "/Delete /TN ""NamazVakitleri Bekci"" /F"; Flags: runhidden; RunOnceId: "DelTask"
Filename: "{cmd}"; Parameters: "/C taskkill /F /IM NamazVakitleri.exe"; Flags: runhidden; RunOnceId: "KillApp"

[Code]
{ Bei automatischen Updates (/SPLASH=1): schwarzer Vollbild-Hinweis statt Desktop }
const
  SM_CXSCREEN = 0;
  SM_CYSCREEN = 1;
function GetSystemMetrics(nIndex: Integer): Integer;
  external 'GetSystemMetrics@user32.dll stdcall';

var
  Splash: TSetupForm;

procedure ShowSplash;
var
  T1, T2: TNewStaticText;
  W, H: Integer;
begin
  W := GetSystemMetrics(SM_CXSCREEN);
  H := GetSystemMetrics(SM_CYSCREEN);
  Splash := CreateCustomForm(W, H, True, True);
  Splash.BorderStyle := bsNone;
  Splash.Position := poDesigned;
  Splash.Left := 0;
  Splash.Top := 0;
  Splash.ClientWidth := W;
  Splash.ClientHeight := H;
  Splash.Color := $0F1406;
  T1 := TNewStaticText.Create(Splash);
  T1.Parent := Splash;
  T1.AutoSize := True;
  T1.Font.Name := 'Segoe UI';
  T1.Font.Size := 40;
  T1.Font.Color := $5FB8D9;
  T1.Caption := 'Namaz Vakitleri güncelleniyor…';
  T1.Left := (W - T1.Width) div 2;
  T1.Top := H div 2 - T1.Height;
  T2 := TNewStaticText.Create(Splash);
  T2.Parent := Splash;
  T2.AutoSize := True;
  T2.Font.Name := 'Segoe UI';
  T2.Font.Size := 20;
  T2.Font.Color := $C8D2CF;
  T2.Caption := 'Birkaç saniye içinde vakitler tekrar görünecek.';
  T2.Left := (W - T2.Width) div 2;
  T2.Top := H div 2 + 20;
  Splash.Show;
  Splash.Refresh;
end;

function InitializeSetup(): Boolean;
begin
  if ExpandConstant('{param:SPLASH|0}') = '1' then
    ShowSplash;
  Result := True;
end;

procedure DeinitializeSetup();
begin
  if Splash <> nil then
    Splash.Free;
end;
