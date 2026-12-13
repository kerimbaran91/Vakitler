; Kurulum dosyası – Namaz Vakitleri
#ifndef MyVersion
  #define MyVersion "1.0"
#endif
#ifndef Src
  #define Src "..\build\windows\x64\runner\Release"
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
