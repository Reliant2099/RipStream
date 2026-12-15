; Per-user Windows installation. The build script supplies the exact tested files.
#define Version GetVersionNumbersString(Payload + "\RipStream.exe")
#define ProductVersion RemoveFileExt(Version)
#ifdef Trial
  #define StartFolder "{app}\QA\Menu"
  #define DesktopFolder "{app}\QA\Desktop"
#else
  #define StartFolder "{userprograms}\RipStream"
  #define DesktopFolder "{userdesktop}"
#endif

[Setup]
AppName=RipStream
AppPublisher=RipStream
AppVersion={#ProductVersion}
VersionInfoVersion={#Version}
VersionInfoProductName=RipStream
VersionInfoDescription=RipStream Setup
AppPublisherURL=https://reliant2099.github.io/RipStream-Site/
#ifdef Trial
AppId=RipStream.LocalInstallerTrial
DefaultDirName={src}\Trial install
CreateUninstallRegKey=no
#else
AppId=RipStream.Desktop
DefaultDirName={localappdata}\Programs\RipStream
#endif
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
DisableWelcomePage=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=no
AlwaysShowDirOnReadyPage=yes
UsePreviousAppDir=no
SetupIconFile={#AppIcon}
WizardStyle=modern dynamic
WizardImageFile={#Artwork}
WizardImageFileDynamicDark={#Artwork}
WizardSmallImageFile={#SmallArt}
WizardSmallImageFileDynamicDark={#SmallArt}
WizardImageStretch=yes
UninstallDisplayIcon={app}\RipStream.exe
UninstallDisplayName=RipStream {#ProductVersion}
Compression=zip/3
SolidCompression=no
OutputBaseFilename=RipStream-Setup-{#ProductVersion}-x64
RestartApplications=no
CloseApplications=no
UninstallLogMode=append
ChangesAssociations=no

[Messages]
WelcomeLabel1=Welcome to RipStream
#ifdef Online
WelcomeLabel2=Set up RipStream {#ProductVersion} for this Windows account. Keep about 1 GB free while installing.%n%nWhen you choose Install, Setup gets the media tools directly from their publishers on GitHub and verifies them. Allow up to 188 MB of downloads.%n%nClose RipStream before continuing. Your saved media, history and portable copies stay in place.
#else
WelcomeLabel2=Set up RipStream {#ProductVersion} for this Windows account. Save supported video links, trim recordings and convert audio on your PC.%n%nClose RipStream before continuing. Setup leaves your portable copies, saved media and history in place.%n%nAn offline guide and a five-second sample are included.
#endif
SelectTasksLabel2=Your Start menu will include RipStream and the offline guide in HTML and PDF. Choose any extra shortcuts below.
FinishedHeadingLabel=RipStream is ready
FinishedLabel=Try your first conversion with the sample clip. To connect the browser extension, press F1 in RipStream and confirm the link settings.

[Tasks]
Name: "desktopicon"; Description: "Add a RipStream shortcut to my &desktop"; Flags: unchecked
Name: "sample"; Description: "Add the sample folder to the Start menu"; Flags: unchecked

[Files]
#include "payload.iss"

[Icons]
Name: "{#StartFolder}\RipStream"; Filename: "{app}\RipStream.exe"; WorkingDir: "{app}"
Name: "{#StartFolder}\RipStream user manual"; Filename: "{app}\RipStream User Manual.html"
Name: "{#StartFolder}\RipStream user manual (PDF)"; Filename: "{app}\RipStream User Manual.pdf"
Name: "{#StartFolder}\RipStream samples"; Filename: "{app}\Samples"; Tasks: sample
Name: "{#DesktopFolder}\RipStream"; Filename: "{app}\RipStream.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\RipStream.exe"; Description: "Open RipStream"; WorkingDir: "{app}"; Flags: postinstall nowait skipifsilent
Filename: "{app}\RipStream User Manual.html"; Description: "Read the offline guide"; Flags: postinstall shellexec skipifsilent unchecked nowait

[Code]
#ifdef Online
#include "public-tools.iss"
#endif
function InitializeSetup(): Boolean;
begin
  Result := IsDotNetInstalled(net48, 0);
  if not Result then
    SuppressibleMsgBox('RipStream needs Microsoft .NET Framework 4.8. Install it from Microsoft and run Setup again.', mbError, MB_OK, IDOK);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Target, Marker: String;
  Info: TFindRec;
  OldVersion, NewVersion: Int64;
  Signature: AnsiString;
begin
  Result := '';
  Target := ExpandConstant('{app}');
  Marker := Target + '\RipStream.install';
  if DirExists(Target) and (not LoadStringFromFile(Marker, Signature) or
    (Signature <> 'RipStream.Desktop'#13#10)) and FindFirst(Target + '\*', Info) then
  begin
    try
      repeat
        if (Info.Name <> '.') and (Info.Name <> '..') then
        begin
          Result := 'The destination already contains files from another installation. Keep that folder safe and move it aside before running Setup again.';
          Exit;
        end;
      until not FindNext(Info);
    finally
      FindClose(Info);
    end;
  end;
  if StrToVersion('{#Version}', NewVersion) and GetPackedVersion(Target + '\RipStream.exe', OldVersion) and
     (ComparePackedVersion(OldVersion, NewVersion) > 0) then
    Result := 'A newer RipStream is already installed. Keep the newer copy or remove it in Windows Settings before installing this version.';
#ifdef Online
  if Result = '' then
    Result := StageMediaTools(Target);
#endif
end;

#ifndef Trial
function MatchesLayout(Key: String; Keys, Values: Integer): Boolean;
var
  Children, Names: TArrayOfString;
begin
  Result := RegGetSubkeyNames(HKCU, Key, Children) and (GetArrayLength(Children) = Keys)
    and RegGetValueNames(HKCU, Key, Names) and (GetArrayLength(Names) = Values);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Key, Owner, Command, Icon, Exe, Description, Protocol: String;
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  Key := 'Software\Classes\cutroom';
  Exe := '"' + ExpandConstant('{app}\RipStream.exe') + '"';
  if MatchesLayout(Key, 2, 3) and MatchesLayout(Key + '\shell', 1, 0)
    and MatchesLayout(Key + '\shell\open', 1, 0)
    and MatchesLayout(Key + '\shell\open\command', 0, 1)
    and MatchesLayout(Key + '\DefaultIcon', 0, 1)
    and RegQueryStringValue(HKCU, Key, '', Description) and (Description = 'URL:Open in RipStream')
    and RegQueryStringValue(HKCU, Key, 'URL Protocol', Protocol) and (Protocol = '')
    and RegQueryStringValue(HKCU, Key, 'Owner', Owner) and (Owner = 'Cutroom.LinkViewer.1')
    and RegQueryStringValue(HKCU, Key + '\shell\open\command', '', Command) and (CompareText(Command, Exe + ' "%1"') = 0)
    and RegQueryStringValue(HKCU, Key + '\DefaultIcon', '', Icon) and (CompareText(Icon, Exe + ',0') = 0) then
  begin
    RegDeleteValue(HKCU, Key + '\shell\open\command', '');
    RegDeleteKeyIfEmpty(HKCU, Key + '\shell\open\command');
    RegDeleteKeyIfEmpty(HKCU, Key + '\shell\open');
    RegDeleteKeyIfEmpty(HKCU, Key + '\shell');
    RegDeleteValue(HKCU, Key + '\DefaultIcon', '');
    RegDeleteKeyIfEmpty(HKCU, Key + '\DefaultIcon');
    RegDeleteValue(HKCU, Key, 'URL Protocol');
    RegDeleteValue(HKCU, Key, 'Owner');
    RegDeleteValue(HKCU, Key, '');
    RegDeleteKeyIfEmpty(HKCU, Key);
  end;
end;
#endif
