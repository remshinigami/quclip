; Inno Setup script for quclip
; Build with: ISCC.exe installer\quclip.iss   (or tools\build-installer.ps1)

#define MyAppName "quclip"
#define MyAppVersion "1.6.0"
#define MyAppPublisher "remshinigami"
#define MyAppURL "https://github.com/remshinigami/quclip"
#define MyAppExeName "quclip.exe"

[Setup]
AppId={{B4A3F0D2-7C5E-4E0B-9D4A-2F6D8C1E7A93}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
VersionInfoVersion=1.6.0.0
VersionInfoTextVersion={#MyAppVersion}
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion=1.6.0.0
VersionInfoDescription=quclip setup
VersionInfoCompany={#MyAppPublisher}
VersionInfoCopyright=Copyright (c) 2026 {#MyAppPublisher}

; Per-user install: no admin prompt, installs into %LOCALAPPDATA%\Programs\quclip
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
AllowNoIcons=yes
DisableWelcomePage=no
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}

; Windows 10 1903+ (needed by the screen capture) on x64 / Windows 11 on Arm
MinVersion=10.0.18362
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

; Look & feel: red-only dark wizard with the bare spinning eye artwork
WizardStyle=modern dark hidebevels
WizardBackImageFile=wizard-back.png
WizardBackColor=#0B0507
WizardImageFile=wizard-side.png
WizardImageBackColor=#0B0507
WizardSmallImageFile=wizard-small.png
WizardSmallImageBackColor=none
WizardImageStretch=yes
SetupIconFile=..\quclip.ico

; Output + compression
OutputDir=..\dist
OutputBaseFilename=quclip-setup
Compression=lzma2/max
SolidCompression=yes
InternalCompressLevel=max
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
WelcomeLabel1=Install quclip
WelcomeLabel2=quclip is a bold, blood-red screen recorder for Windows 10 and 11.%n%nIt captures your full screen together with your microphone and system audio, lets you name the clip, and saves it to Desktop\quclip.clips\clips. The 2 min / 5 min buttons save the last minutes to Desktop\quclip.clips\reverse.%n%nThis wizard will install quclip on your PC and add a shortcut to your desktop.
FinishedHeadingLabel=quclip is ready to clip
FinishedLabel=quclip has been installed on your computer.%n%nClick Finish to launch it and record your first clip.

[CustomMessages]
CreateDesktopIcon=Create a &desktop shortcut
StartupIcon=Start quclip automatically when I sign in
AdditionalIcons=Shortcuts:

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "startupicon"; Description: "{cm:StartupIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\dist\quclip\quclip.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\quclip\quclip.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\quclip\NAudio.Core.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\quclip\NAudio.Wasapi.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\quclip\ffmpeg.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{userstartup}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: startupicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent
