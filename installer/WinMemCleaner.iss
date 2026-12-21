; Inno Setup 6 script. Built by scripts\publish.ps1 (passes /DMyVersion, /DSourceDir, /DOutputDir); never started by Claude.
#ifndef MyVersion
  #error Pass /DMyVersion=x.y.z (use scripts\publish.ps1).
#endif
#ifndef SourceDir
  #error Pass /DSourceDir=<published folder>.
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif

[Setup]
AppId={{6E0B2B6C-2B0A-4C57-9C1B-5A8E3F7D4A21}
AppName=WinMemCleaner
AppVersion={#MyVersion}
AppPublisher=hsieh_hulk
DefaultDirName={autopf}\WinMemCleaner
DefaultGroupName=WinMemCleaner
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=WinMemCleaner-Setup-{#MyVersion}
SetupIconFile=..\src\WinMemCleaner.App\Assets\app.ico
UninstallDisplayIcon={app}\WinMemCleaner.exe
LicenseFile=..\LICENSE
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
UsePreviousAppDir=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
FolderNote=WinMemCleaner runs as administrator and starts at logon with the highest privileges.%nInstall it ONLY in a folder that standard users and other programs cannot write to (default: C:\Program Files). If someone can replace the exe, they gain administrator rights.%n%n本程式以系統管理員身分執行並於登入時自動啟動。請安裝在只有系統管理員能寫入的資料夾(預設 C:\Program Files);若他人能替換 exe,即可取得系統管理員權限。
ConfirmOtherFolder=You chose a folder outside Program Files:%n%n%1%n%nIs this folder writable ONLY by administrators?%n%n你選的資料夾不在 Program Files 底下,請確認此資料夾只有系統管理員能寫入。確定要安裝在這裡嗎?
ConfirmUserFolder=This folder is inside your user profile:%n%n%1%n%nAny program running as you can replace the exe here and then gain administrator rights at next logon. Strongly recommended: choose C:\Program Files.%n%n此資料夾位於你的使用者目錄,以你身分執行的任何程式都能替換 exe,下次登入即取得系統管理員權限。強烈建議改用 C:\Program Files。%n%nInstall here anyway?
DesktopIcon=Create a &desktop shortcut
LaunchApp=Launch WinMemCleaner
NoRuntime=The .NET 10 Desktop Runtime (x64) was not found. WinMemCleaner will not start without it.%n%nInstall it from https://dotnet.microsoft.com/download/dotnet/10.0 (".NET Desktop Runtime", x64) and run this setup again, or continue now and install it afterwards.%n%n找不到 .NET 10 Desktop Runtime (x64),沒有它 WinMemCleaner 無法啟動。建議先安裝後再執行本安裝程式,或先繼續安裝、之後再補裝。%n%nContinue anyway?
RemoveSettings=Also delete your settings and logs (%%AppData%%\WinMemCleaner)?

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\WinMemCleaner.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\WinMemCleaner"; Filename: "{app}\WinMemCleaner.exe"
Name: "{group}\Uninstall WinMemCleaner"; Filename: "{uninstallexe}"
Name: "{autodesktop}\WinMemCleaner"; Filename: "{app}\WinMemCleaner.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\WinMemCleaner.exe"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent shellexec

[UninstallRun]
; Stop the running tray app first so its exe is not locked, then remove the elevated logon task.
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM WinMemCleaner.exe"; Flags: runhidden; RunOnceId: "StopApp"
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN WinMemCleaner /F"; Flags: runhidden; RunOnceId: "DelStartupTask"

[Code]
function HasDesktopRuntime10: Boolean;
var
  Found: TFindRec;
begin
  // Runtimes (installer or SDK) live under <Program Files>\dotnet\shared; the registry is not populated by every install type.
  Result := FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), Found);
  if Result then
    FindClose(Found);
end;

function InitializeSetup: Boolean;
begin
  Result := True;
  if (not HasDesktopRuntime10) and (not WizardSilent) then
    Result := MsgBox(CustomMessage('NoRuntime'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
end;

function IsUnder(const Path, Root: string): Boolean;
var
  P, R: string;
begin
  P := AddBackslash(Lowercase(RemoveBackslash(Path)));
  R := AddBackslash(Lowercase(RemoveBackslash(Root)));
  Result := (R <> '\') and (Pos(R, P) = 1);
end;

procedure InitializeWizard;
var
  Note: TNewStaticText;
begin
  Note := TNewStaticText.Create(WizardForm);
  Note.Parent := WizardForm.SelectDirPage;
  Note.AutoSize := False;
  Note.WordWrap := True;
  Note.Left := WizardForm.DirEdit.Left;
  Note.Width := WizardForm.SelectDirPage.ClientWidth - Note.Left;
  Note.Top := WizardForm.DiskSpaceLabel.Top - ScaleY(96);
  Note.Height := ScaleY(88);
  Note.Font.Style := [fsBold];
  Note.Caption := CustomMessage('FolderNote');
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Dir: string;
begin
  Result := True;
  if CurPageID <> wpSelectDir then Exit;

  Dir := WizardDirValue;
  if IsUnder(Dir, ExpandConstant('{autopf64}')) or IsUnder(Dir, ExpandConstant('{autopf32}')) then Exit;

  if IsUnder(Dir, GetEnv('USERPROFILE')) then
    Result := MsgBox(FmtMessage(CustomMessage('ConfirmUserFolder'), [Dir]), mbError, MB_YESNO or MB_DEFBUTTON2) = IDYES
  else
    Result := MsgBox(FmtMessage(CustomMessage('ConfirmOtherFolder'), [Dir]), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent) then
    if MsgBox(CustomMessage('RemoveSettings'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      DelTree(ExpandConstant('{userappdata}\WinMemCleaner'), True, True, True);
end;
