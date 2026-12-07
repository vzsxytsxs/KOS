; KOS online installer (Inno Setup 6.7). Downloads the parts the user picks from the latest KOS release on GitHub (kos-release.ini
; lists each part's file, SHA-256, size and content id), checks every file's SHA-256, installs the apps to Program Files\KOS and the
; KOS scripts and tools to ProgramData\TheKOS. Run again, it updates: only parts whose content id changed are downloaded again, and
; a part that was unchecked is removed. Built by installer\build-release.ps1 (ISCC /DSetupVersion=...).
; kos-release.ini is signed (kos-release.ini.issig, ISSigTool with the key in KOS-private\keys; the public key is
; kos-release.ispublickey): only a release signed with it is installed. /SOURCE=<https://.../> takes the release from another
; https address; a test build (ISCC /DTestBuild) also takes an http address or a local folder, and skips the signature there.

#ifndef SetupVersion
  #define SetupVersion "0.0.0"
#endif
#define Repo "vzsxytsxs/KOS"

[ISSigKeys]
Name: "kos"; KeyFile: "kos-release.ispublickey"

[Setup]
AppId={{6F1D2B6C-4E0B-4C8E-9C2A-5B7E3D1A9F40}
AppName=KOS
AppVersion={#SetupVersion}
AppPublisher=KOS
AppPublisherURL=https://github.com/{#Repo}
AppSupportURL=https://github.com/{#Repo}/issues
AppUpdatesURL=https://github.com/{#Repo}/releases
DefaultDirName={commonpf64}\KOS
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
ArchiveExtraction=full
WizardStyle=modern
SetupIconFile=..\toolbox\src\KosToolbox\Assets\kos.ico
UninstallDisplayIcon={commonpf64}\KOS\toolbox\KosToolbox.exe
UninstallDisplayName=KOS
OutputDir=..\release
OutputBaseFilename=KOS-Setup
CloseApplications=no
RestartIfNeededByRun=no
SetupLogging=yes

[Types]
Name: "default"; Description: "Selected parts"; Flags: iscustom

; The order here is the order of Parts in [Code].
[Components]
Name: "toolbox"; Description: "KOS Toolbox"; Types: default
Name: "scripts"; Description: "KOS scripts (KOS Toolbox runs them)"; Types: default
Name: "tools"; Description: "KOS tools (NVIDIA Profile Inspector, Radeon Software Slimmer)"
Name: "governor"; Description: "KOS Governor (process rules, gamemode; needs KOS Engine)"; Types: default
Name: "engine"; Description: "KOS Engine (tray, gamemode, dark mode for classic apps)"; Types: default
Name: "firewall"; Description: "KOS Firewall (needs KOS Engine)"; Types: default
Name: "equalizer"; Description: "KOS Equalizer"; Types: default
Name: "builder"; Description: "KOS Builder (builds the KOS ISO; needs a KOS checkout)"

[Tasks]
Name: "signin"; Description: "Start KOS Engine when signing in to Windows"; Components: engine

; Created here so the uninstaller removes it once it's empty (the parts' folders are created and removed in [Code]).
[Dirs]
Name: "{app}"

[Run]
Filename: "{commonpf64}\KOS\toolbox\KosToolbox.exe"; Description: "Open KOS Toolbox"; Flags: postinstall nowait skipifsilent runasoriginaluser; Components: toolbox

[Code]
const
  PartCount = 8;
  InstallerKey = 'SOFTWARE\KOS\Installer';
  DefaultSource = 'https://github.com/{#Repo}/releases/latest/download/';

var
  Parts: array[0..PartCount - 1] of String;
  Source, Manifest: String;
  Download: array[0..PartCount - 1] of Boolean;
  NeedRuntime, IsKosWindows: Boolean;
  DownloadPage: TDownloadWizardPage;
  NotKosPage: TOutputMsgWizardPage;

{ ---------- the parts ---------- }

function PartDir(Part: String): String;
begin
  if (Part = 'scripts') or (Part = 'tools') then Result := ExpandConstant('{commonappdata}\TheKOS')
  else Result := ExpandConstant('{commonpf64}\KOS\') + Part;
end;

{ The exe that runs from a part's folder (closed before it's replaced). }
function PartExe(Part: String): String;
begin
  case Part of
    'toolbox': Result := 'KosToolbox.exe';
    'governor': Result := 'KosGovernor.exe';
    'engine': Result := 'KosEngine.exe';
    'firewall': Result := 'KosFirewall.exe';
    'equalizer': Result := 'KosEqualizer.exe';
    'builder': Result := 'KosBuilder.exe';
  else Result := '';
  end;
end;

{ The part's zip in the release, and for the TheKOS parts their folder there: fixed here, never read from the manifest. }
function PartFile(Part: String): String;
begin
  case Part of
    'toolbox': Result := 'KosToolbox.zip';
    'scripts': Result := 'TheKOS-Setup.zip';
    'tools': Result := 'TheKOS-tools.zip';
    'governor': Result := 'KosGovernor.zip';
    'engine': Result := 'KosEngine.zip';
    'firewall': Result := 'KosFirewall.zip';
    'equalizer': Result := 'KosEqualizer.zip';
    'builder': Result := 'KosBuilder.zip';
  end;
end;

function PartFolder(Part: String): String;
begin
  if Part = 'scripts' then Result := 'Setup' else Result := 'tools';
end;

function IsApp(Part: String): Boolean;
begin
  Result := (PartExe(Part) <> '') and (Part <> 'engine');
end;

function Info(Part, Key: String): String;
begin
  Result := GetIniString(Part, Key, '', Manifest);
end;

function InstalledId(Part: String): String;
begin
  if not RegQueryStringValue(HKLM64, InstallerKey, Part, Result) then Result := '';
end;

function IsInstalled(Part: String): Boolean;
begin
  Result := InstalledId(Part) <> '';
end;

function IsUrl(S: String): Boolean;
begin
  Result := (Pos('https://', Lowercase(S)) = 1) or (Pos('http://', Lowercase(S)) = 1);
end;

function IsHttps(S: String): Boolean;
begin
  Result := Pos('https://', Lowercase(S)) = 1;
end;

{ A part's SHA-256 from the manifest: exactly 64 hex digits, or the part isn't installed. }
function PartSha(Part: String): String;
var
  I: Integer;
begin
  Result := Lowercase(Info(Part, 'sha256'));
  if Length(Result) <> 64 then RaiseException(Part + ': the release lists no valid SHA-256.');
  for I := 1 to 64 do
    if Pos(Result[I], '0123456789abcdef') = 0 then RaiseException(Part + ': the release lists no valid SHA-256.');
end;

{ The .NET Desktop Runtime the signed manifest lists: a versioned https link and its SHA-256 (the download is checked against it), and the exact signer.
  A release that lists none installs no runtime: the user is told to install it. (Nothing is downloaded from a link that always serves the latest.) }
{ Letters, digits, space and . , & ( ) - only: a name that goes into a PowerShell command line. }
function PlainText(S: String): Boolean;
var
  I: Integer;
begin
  Result := Length(S) > 0;
  for I := 1 to Length(S) do
    if Pos(S[I], 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 .,&()-') = 0 then Result := False;
end;

function RuntimeListed: Boolean;
begin  Result := (Info('runtime', 'url') <> '') and (Info('runtime', 'signer') <> '') and (Pos('https://', Lowercase(Info('runtime', 'url'))) = 1) and (Pos('aka.ms', Lowercase(Info('runtime', 'url'))) = 0) and PlainText(Info('runtime', 'signer'));
end;

function SizeText(Bytes: String): String;
var
  N: Int64;
begin
  N := StrToInt64Def(Bytes, 0);
  if N >= 1048576 then Result := IntToStr(Integer(N div 1048576)) + ' MB'
  else Result := IntToStr(Integer((N + 1023) div 1024)) + ' KB';
end;

{ ---------- the release ---------- }

// A release file into the temporary folder: downloaded (checked against its SHA-256 by the download) or copied from a local folder and checked here.
procedure FetchNow(Name, Sha: String);
var
  Target: String;
begin
  Target := ExpandConstant('{tmp}\') + Name;
  if IsUrl(Source) then
    DownloadTemporaryFile(Source + Name, Name, Sha, nil)
  else begin
    if Sha = '' then RaiseException(Name + ': no SHA-256.'); // '-': the test manifest, unsigned
    if not CopyFile(AddBackslash(Source) + Name, Target, False) then RaiseException('Not found: ' + AddBackslash(Source) + Name);
    if (Sha <> '-') and (Lowercase(GetSHA256OfFile(Target)) <> Lowercase(Sha)) then RaiseException(Name + ' doesn''t match its SHA-256.');
  end;
end;

function RuntimeInstalled: Boolean;
var
  Find: TFindRec;
begin
  Result := FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\8.*'), Find);
  if Result then FindClose(Find);
end;

{ KOS Firewall on, as its config says (its first value). }
function KosFirewallOn: Boolean;
var
  Text: AnsiString;
begin
  Result := LoadStringFromFile(ExpandConstant('{commonappdata}\TheKOS\Firewall\config.json'), Text) and (Pos('"Enabled": true', Copy(Text, 1, 64)) > 0);
end;

function InitializeSetup: Boolean;
var
  Retry: Boolean;
begin
  Parts[0] := 'toolbox'; Parts[1] := 'scripts'; Parts[2] := 'tools'; Parts[3] := 'governor';
  Parts[4] := 'engine'; Parts[5] := 'firewall'; Parts[6] := 'equalizer'; Parts[7] := 'builder';
  Source := ExpandConstant('{param:SOURCE|' + DefaultSource + '}');
  if IsUrl(Source) and (Copy(Source, Length(Source), 1) <> '/') then Source := Source + '/';
  Manifest := ExpandConstant('{tmp}\kos-release.ini');
  // A KOS Windows install has its profile in the registry, or the folder its setup leaves (older installs).
  IsKosWindows := RegValueExists(HKLM64, 'SOFTWARE\TheKOS', 'Profile') or DirExists(ExpandConstant('{commonappdata}\TheKOS\bin'));
  repeat
    Retry := False;
    try
      #ifndef TestBuild
      if not IsHttps(Source) then RaiseException('Only an https:// source is accepted.');
      #endif
      // The manifest is signed: its SHA-256s are what every part is checked against.
      if IsHttps(Source) then
        DownloadTemporaryFileWithISSigVerify(Source + 'kos-release.ini', '', 'kos-release.ini', nil, nil)
      else if IsUrl(Source) then
        DownloadTemporaryFile(Source + 'kos-release.ini', 'kos-release.ini', '', nil)
      else
        FetchNow('kos-release.ini', '-');
      Result := Info('release', 'version') <> '';
      if not Result then RaiseException('kos-release.ini has no release version.');
    except
      Result := False;
      // KOS Firewall blocks programs without a rule, this setup too (it runs from a new temporary folder each time).
      if KosFirewallOn then
        Retry := SuppressibleMsgBox('The KOS release couldn''t be downloaded: KOS Firewall is on and blocks KOS Setup until it''s allowed.' + #13#10#13#10 +
          'When KOS Engine asks about KOS Setup, choose Allow or Until restart, then click Retry. (Or turn KOS Firewall off in KOS Firewall.)' + #13#10#13#10 +
          GetExceptionMessage, mbError, MB_RETRYCANCEL, IDCANCEL) = IDRETRY
      else
        SuppressibleMsgBox('The KOS release couldn''t be read from ' + Source + ':' + #13#10 + GetExceptionMessage, mbCriticalError, MB_OK, IDOK);
    end;
  until not Retry;
end;

{ ---------- wizard ---------- }

procedure ComponentsClicked(Sender: TObject);
var
  List: TNewCheckListBox;
begin
  List := WizardForm.ComponentsList;
  // KOS Governor and KOS Firewall need KOS Engine (KOS Firewall: to be turned off when it's removed); KOS Toolbox the KOS scripts.
  if (List.Checked[3] or List.Checked[5]) and not List.Checked[4] then List.Checked[4] := True;
  if List.Checked[0] and not List.Checked[1] then List.Checked[1] := True;
end;

procedure InitializeWizard;
begin
  NotKosPage := CreateOutputMsgPage(wpWelcome, 'This isn''t a KOS Windows install',
    'KOS was made for the KOS build of Windows 11.',
    'This PC runs a regular Windows. KOS can be installed, but some parts may not work correctly: the KOS scripts and the ' +
    'Windows page expect the changes the KOS build makes, and the KOS state check will list most of them as missing.' + #13#10#13#10 +
    'Click Next to install anyway.');
  DownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), 'Downloading the selected parts of KOS ' + Info('release', 'version') + '.', nil);
  DownloadPage.ShowBaseNameInsteadOfUrl := True;
  WizardForm.ComponentsList.OnClickCheck := @ComponentsClicked;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = NotKosPage.ID) and IsKosWindows;
end;

procedure CurPageChanged(CurPageID: Integer);
var
  I: Integer;
  State: String;
begin
  if CurPageID <> wpSelectComponents then Exit;
  // Inno only knows its own size, not the downloads': each part's size is in its row instead.
  WizardForm.ComponentsDiskSpaceLabel.Visible := False;
  for I := 0 to PartCount - 1 do begin
    if not IsInstalled(Parts[I]) then State := ''
    else if InstalledId(Parts[I]) = Info(Parts[I], 'id') then State := 'installed, up to date'
    else State := 'update available';
    WizardForm.ComponentsList.ItemSubItem[I] := SizeText(Info(Parts[I], 'size'));
    if State <> '' then WizardForm.ComponentsList.ItemCaption[I] := WizardForm.ComponentsList.ItemCaption[I] + ' (' + State + ')';
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  I, Count: Integer;
  Part: String;
begin
  Result := True;
  if CurPageID <> wpReady then Exit;
  Count := 0;
  NeedRuntime := False;
  DownloadPage.Clear;
  try
  for I := 0 to PartCount - 1 do begin
    Part := Parts[I];
    Download[I] := WizardIsComponentSelected(Part) and
      ((InstalledId(Part) <> Info(Part, 'id')) or ((PartExe(Part) <> '') and not FileExists(AddBackslash(PartDir(Part)) + PartExe(Part))));
    if WizardIsComponentSelected(Part) and IsApp(Part) and not RuntimeInstalled then NeedRuntime := True;
    if Download[I] then begin
      if IsUrl(Source) then DownloadPage.Add(Source + PartFile(Part), PartFile(Part), PartSha(Part));
      Count := Count + 1;
    end;
  end;
  except
    SuppressibleMsgBox(GetExceptionMessage, mbCriticalError, MB_OK, IDOK);
    Result := False;
    Exit;
  end;
  if NeedRuntime and not RuntimeListed then begin
    SuppressibleMsgBox('This KOS release lists no verified .NET 8 Desktop Runtime download, so KOS Setup does not download one. Install the .NET 8 Desktop Runtime from Microsoft (dotnet.microsoft.com) and run KOS Setup again.', mbCriticalError, MB_OK, IDOK);
    Result := False;
    Exit;
  end;
  if NeedRuntime then begin
    DownloadPage.Add(Info('runtime', 'url'), 'windowsdesktop-runtime.exe', PartSha('runtime'));
    Count := Count + 1;
  end;
  if (Count = 0) or not IsUrl(Source) then begin
    // A local source: copied and checked here.
    try
      for I := 0 to PartCount - 1 do
        if Download[I] then FetchNow(PartFile(Parts[I]), PartSha(Parts[I]));
    except
      SuppressibleMsgBox(GetExceptionMessage, mbCriticalError, MB_OK, IDOK);
      Result := False;
      Exit;
    end;
    if not NeedRuntime then Exit;
    DownloadPage.Clear;
    DownloadPage.Add(Info('runtime', 'url'), 'windowsdesktop-runtime.exe', PartSha('runtime'));
  end;
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
    except
      if not DownloadPage.AbortedByUser then
        SuppressibleMsgBox(AddPeriod(Format('%s: %s', [DownloadPage.LastBaseNameOrUrl, GetExceptionMessage])), mbCriticalError, MB_OK, IDOK);
      Result := False;
    end;
  finally
    DownloadPage.Hide;
  end;
end;

{ ---------- install ---------- }

function Run(Exe, Params: String): Integer;
begin
  if not Exec(Exe, Params, '', SW_HIDE, ewWaitUntilTerminated, Result) then Result := -1;
  Log(Format('%s %s -> %d', [Exe, Params, Result]));
end;

{ A string that goes inside a PowerShell single-quoted literal. PowerShell ends such a literal at the ASCII apostrophe AND at U+2018, U+2019, U+201A and U+201B, and two quote
  characters in a row (any of the five) are one literal quote, so all five are doubled: a folder name a user chose, like x<U+2019>;New-Item y;<U+2019>z, stays text and is never run.
  Nothing else is special inside single quotes (no $, backtick or escape sequence is expanded). Every place this script puts a path or a name in a PowerShell command uses it. }
function PsQuote(S: String): String;
begin
  Result := S;
  StringChangeEx(Result, '''', '''''', True);
  StringChangeEx(Result, #$2018, #$2018#$2018, True);
  StringChangeEx(Result, #$2019, #$2019#$2019, True);
  StringChangeEx(Result, #$201A, #$201A#$201A, True);
  StringChangeEx(Result, #$201B, #$201B#$201B, True);
end;

{ Plain ASCII, printable: the names the uninstaller will put in a command at all when it walks a folder a user can add to. }
function PlainName(Name: String): Boolean;
var
  I: Integer;
begin
  Result := Name <> '';
  for I := 1 to Length(Name) do
    if (Ord(Name[I]) < 32) or (Ord(Name[I]) > 126) then Result := False;
end;

procedure Status(Text: String);
begin
  WizardForm.StatusLabel.Caption := Text;
  WizardForm.FilenameLabel.Caption := '';
end;

function OpenEvent(Access: Cardinal; Inherit: Boolean; Name: String): THandle; external 'OpenEventW@kernel32.dll stdcall';
function SetEvent(Handle: THandle): Boolean; external 'SetEvent@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): Boolean; external 'CloseHandle@kernel32.dll stdcall';

{ KOS Engine's stop event (as its tray's Exit). Set here, not through "KosEngine.exe --setup stop": an engine from before the
  installer doesn't know that command and would start as a second engine and never return. }
procedure StopEngine;
var
  Handle: THandle;
begin
  Handle := OpenEvent($0002, False, 'Local\KosGovernor.Stop'); // EVENT_MODIFY_STATE
  if Handle <> 0 then begin
    SetEvent(Handle);
    CloseHandle(Handle);
    Sleep(3000);
  end;
end;

{ Closes the KOS apps and stops KOS Engine (forced only if it doesn't end), so their files can be replaced. }
procedure CloseKos;
var
  I: Integer;
begin
  StopEngine;
  for I := 0 to PartCount - 1 do
    if IsApp(Parts[I]) then Run(ExpandConstant('{sys}\taskkill.exe'), '/IM ' + PartExe(Parts[I]));
  Sleep(1500);
  for I := 0 to PartCount - 1 do
    if PartExe(Parts[I]) <> '' then Run(ExpandConstant('{sys}\taskkill.exe'), '/F /IM ' + PartExe(Parts[I]));
end;

{ An app's folder emptied for the new files. A DLL in use (KOS Equalizer's audio effect inside the audio service, KOS Shell's
  inside other apps) can't be deleted: it's renamed and removed at the next restart. }
procedure ClearAppDir(Dir: String);
var
  Find: TFindRec;
  Old: String;
begin
  if FindFirst(AddBackslash(Dir) + '*', Find) then
  try
    repeat
      if (Find.Name = '.') or (Find.Name = '..') then Continue;
      if Find.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0 then DelTree(AddBackslash(Dir) + Find.Name, True, True, True)
      else if not DeleteFile(AddBackslash(Dir) + Find.Name) then begin
        Old := AddBackslash(Dir) + Find.Name + '.' + GetDateTimeString('yyyymmddhhnnss', #0, #0) + '.old';
        if RenameFile(AddBackslash(Dir) + Find.Name, Old) then RestartReplace(Old, '')
        else RaiseException('In use and can''t be replaced: ' + AddBackslash(Dir) + Find.Name);
      end;
    until not FindNext(Find);
  finally
    FindClose(Find);
  end;
end;

function ExtractProgress(const ArchiveName, FileName: String; const Progress, ProgressMax: Int64): Boolean;
begin
  WizardForm.FilenameLabel.Caption := FileName;
  if ProgressMax > 0 then WizardForm.ProgressGauge.Position := Integer(Progress * 1000 div ProgressMax);
  Result := True;
end;

procedure InstallRuntime;
var
  Exe, Quoted, Signer: String;
  Code: Integer;
begin
  Exe := ExpandConstant('{tmp}\windowsdesktop-runtime.exe');
  Quoted := PsQuote(Exe); // inside a PowerShell single-quoted string
  Status('Checking the .NET Desktop Runtime''s signature...');
  // Its SHA-256 (from the signed manifest) was checked by the download; the signature is checked too, against the exact signer the manifest names.
  Signer := PsQuote(Info('runtime', 'signer'));
  if Run(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
      '-NoProfile -NonInteractive -Command "$s = Get-AuthenticodeSignature -LiteralPath ''' + Quoted + '''; ' +
      'if ($s.Status -eq ''Valid'' -and $s.SignerCertificate.GetNameInfo(''SimpleName'', $false) -ceq ''' + Signer + ''') { exit 0 } else { exit 1 }"') <> 0 then
    RaiseException('The downloaded .NET Desktop Runtime isn''t signed by ' + Info('runtime', 'signer') + '.');
  Status('Installing the .NET 8 Desktop Runtime...');
  Code := Run(Exe, '/install /quiet /norestart');
  if (Code <> 0) and (Code <> 3010) and (Code <> 1641) then RaiseException(Format('The .NET Desktop Runtime setup failed (exit code %d).', [Code]));
end;

procedure RemovePart(Part: String);
begin
  if PartExe(Part) <> '' then DelTree(PartDir(Part), True, True, True)
  else if not IsKosWindows then DelTree(PartDir(Part) + '\' + PartFolder(Part), True, True, True);
  RegDeleteValue(HKLM64, InstallerKey, Part);
end;

function Powershell(Command: String): Integer;
begin
  Result := Run(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), '-NoProfile -NonInteractive -Command "' + Command + '"');
end;

{ ProgramData\TheKOS, when it was there before: refused if it's a link or not owned by SYSTEM or Administrators (on a regular
  Windows any user can create it first, and the toolbox runs the scripts in it as administrator). }
{ A folder, when it is there: refused if it's a link or not owned by SYSTEM or Administrators. }
procedure CheckFolder(Path: String);
var
  Dir: String;
begin
  if not DirExists(Path) then Exit;
  Dir := PsQuote(Path);
  if Powershell('$i = Get-Item -LiteralPath ''' + Dir + ''' -Force; if ($i.Attributes -band [IO.FileAttributes]::ReparsePoint) { exit 2 }; ' +
      '$o = (Get-Acl -LiteralPath ''' + Dir + ''').GetOwner([Security.Principal.SecurityIdentifier]).Value; ' +
      'if ($o -eq ''S-1-5-32-544'' -or $o -eq ''S-1-5-18'') { exit 0 } else { exit 1 }') <> 0 then
    RaiseException(Path + ' is a link or isn''t owned by the Administrators group or SYSTEM, so KOS Setup doesn''t change it. Remove or fix it and run the setup again.');
end;

{ True when the folder is there, is not a link and is owned by the Administrators group or SYSTEM (the same test as CheckFolder, which stops the setup; this one lets a caller decide). }
function OwnedByAdmins(Path: String): Boolean;
var
  Dir: String;
begin
  Dir := PsQuote(Path);
  Result := DirExists(Path) and (Powershell('$i = Get-Item -LiteralPath ''' + Dir + ''' -Force; if ($i.Attributes -band [IO.FileAttributes]::ReparsePoint) { exit 2 }; ' +
      '$o = (Get-Acl -LiteralPath ''' + Dir + ''').GetOwner([Security.Principal.SecurityIdentifier]).Value; ' +
      'if ($o -eq ''S-1-5-32-544'' -or $o -eq ''S-1-5-18'') { exit 0 } else { exit 1 }') = 0);
end;

{ PowerShell that defines [KosLinks]::Count(path): the number of names (hard links) of a file, read through a handle opened with FILE_READ_ATTRIBUTES only and
  every sharing mode, which no other process's open of the file can refuse (an open for attributes doesn't take part in sharing checks), and without following a reparse
  point; -1 when it can't be opened or read. The callers refuse anything but 1 (fail closed) and pass the path with \\?\ in front, so Windows doesn't drop a trailing dot
  or space and open another file (the walks also refuse such names: Get-Acl and icacls would act on the other file too). [char]34 is the double quote, which the
  -Command "..." of Powershell(...) can't carry. Add-Type compiles this C#: where PowerShell runs in Constrained Language Mode (WDAC) it can't, so every walk fails
  and the setup stops (closed). }
function LinkCounter: String;
begin
  Result := '$q = [char]34; Add-Type -TypeDefinition (''using System; using System.Runtime.InteropServices; public static class KosLinks { ' +
    '[StructLayout(LayoutKind.Sequential)] struct Info { public uint Attributes, Created1, Created2, Accessed1, Accessed2, Written1, Written2, Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow; } ' +
    '[DllImport('' + $q + ''kernel32.dll'' + $q + '', CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template); ' +
    '[DllImport('' + $q + ''kernel32.dll'' + $q + '', SetLastError = true)] static extern bool GetFileInformationByHandle(IntPtr handle, out Info info); ' +
    '[DllImport('' + $q + ''kernel32.dll'' + $q + '')] static extern bool CloseHandle(IntPtr handle); ' +
    'public static long Count(string path) { IntPtr h = CreateFileW(path, 0x80, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero); if (h == new IntPtr(-1)) return -1; ' +
    'try { Info i; return GetFileInformationByHandle(h, out i) ? (long)i.Links : -1; } finally { CloseHandle(h); } } }''); ';
end;

{ A hard link (a file with more than one name: not a reparse point, and it reports its target's owner) counts as a link: before the lock a user could add one in the folder, pointing at
  a file of the Administrators that the user can write. Every file's names are counted (LinkCounter): more than one, or a count that can't be read,
  stops the install, and so does a name that ends in a dot or a space (Windows would open another file under it). Everything inside a folder: refused if anything is a link or is not owned by SYSTEM, Administrators or TrustedInstaller. The walk never goes into a link. A user
  can create a file, a folder or a link anywhere in the image's TheKOS tree until the folder is locked (inherited Users:(WD,AD)). A link that survived the lock would send
  icacls, the extraction and the deletes somewhere else, and a file of a user that /setowner then gave to the Administrators would pass the Toolbox's owner checks
  (ToolDiscovery.OwnerProblem) and run as administrator. So ownership is never changed by force: what isn't already theirs stops the install. }
procedure CheckTree(Path: String; Owners: Boolean);
var
  Dir, Tmp, Found, Own, What: String;
  S: AnsiString;
begin
  Dir := PsQuote(Path);
  Tmp := ExpandConstant('{tmp}\kos-offender.txt');
  DeleteFile(Tmp);
  Found := PsQuote(Tmp);
  if Owners then Own := '$true' else Own := '$false';
  // The entry that stopped the walk goes to a file, so the refusal can name it (nothing is deleted or changed for it).
  if Powershell(LinkCounter + '$ErrorActionPreference = ''Stop''; $f = ''' + Found + '''; $own = ' + Own + '; ' +
      '$ok = @(''S-1-5-32-544'', ''S-1-5-18'', ''S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464''); ' +
      '$st = New-Object System.Collections.Stack; $st.Push(''' + Dir + '''); ' +
      'try { while ($st.Count) { $d = $st.Pop(); foreach ($e in Get-ChildItem -LiteralPath $d -Force) { ' +
      'if ($e.Name.EndsWith(''.'') -or $e.Name.EndsWith('' '')) { Set-Content -LiteralPath $f -Value (''a name that ends in a dot or a space: '' + $e.FullName) -Encoding Default; exit 2 }; ' +
      'if ($e.Attributes -band 0x400) { Set-Content -LiteralPath $f -Value (''a link: '' + $e.FullName) -Encoding Default; exit 2 }; ' +
      'if (-not $e.PSIsContainer) { $n = [KosLinks]::Count(''\\?\'' + $e.FullName); if ($n -ne 1) { Set-Content -LiteralPath $f -Value $(if ($n -lt 1) { ''a file whose names could not be counted: '' + $e.FullName } else { ''a hard link ('' + $n + '' names): '' + $e.FullName }) -Encoding Default; exit 2 } }; ' +
      'if ($own -and ($ok -notcontains (Get-Acl -LiteralPath $e.FullName).GetOwner([Security.Principal.SecurityIdentifier]).Value)) { Set-Content -LiteralPath $f -Value (''not owned by SYSTEM or the Administrators group: '' + $e.FullName) -Encoding Default; exit 1 }; ' +
      'if ($e.PSIsContainer) { $st.Push($e.FullName) } } } } catch { Set-Content -LiteralPath $f -Value (''an entry that could not be read: '' + $_.Exception.Message) -Encoding Default; exit 3 }; exit 0') <> 0 then
  begin
    What := 'an entry that could not be checked';
    if LoadStringFromFile(Tmp, S) then What := Trim(String(S));
    RaiseException('KOS Setup stopped in ' + Path + ' at ' + What + '. Links, and files or folders that aren''t owned by SYSTEM or the Administrators group, are never changed or removed by KOS Setup: remove or fix that entry and run the setup again.');
  end;
end;

{ ProgramData\TheKOS, and its bin and Setup folders when they are there (on a regular Windows any user can create them first, or make them links, and the
  toolbox runs the scripts in them as administrator; the permissions of a link's target must never be rewritten). }
procedure CheckTheKos;
var
  Dir: String;
begin
  Dir := ExpandConstant('{commonappdata}\TheKOS');
  CheckFolder(Dir);
  CheckFolder(Dir + '\bin');
  CheckFolder(Dir + '\Setup');
  CheckFolder(Dir + '\tools'); // the scripts part and the tools part are extracted here as administrator
end;
{ KOS Engine's setup commands: only an engine this installer put there (an older one doesn't know them and would start as an
  engine and never return). }
function EngineCommand(Params: String): Integer;
var
  Engine: String;
begin
  Engine := ExpandConstant('{commonpf64}\KOS\engine\KosEngine.exe');
  if IsInstalled('engine') and FileExists(Engine) then Result := Run(Engine, Params) else Result := -2;
end;

{ The legacy updater is gone from the image and from the scripts part, but extracting only adds files: an installed PC may still have it, and it ran a script
  fetched from a moving branch as administrator. Deleted here (bin\update.cmd is not in any part). }
procedure RemoveLegacyUpdater;
var
  Root: String;
begin
  Root := ExpandConstant('{commonappdata}\TheKOS\');
  // Only inside a folder that was there when it was checked: an existing folder of the Administrators can't be replaced by a user, an absent one could be
  // (a link planted in the gap), and a legacy file can't be in a folder that isn't there.
  if DirExists(Root + 'Setup') then begin
    CheckFolder(Root + 'Setup');
    DeleteFile(Root + 'Setup\3-Support\Windows Features\TheKOS Updater.cmd');
    DeleteFile(Root + 'Setup\2-Install-Drivers\Nvidia\nvidia_tool.cmd');
  end;
  if DirExists(Root + 'bin') then begin
    CheckFolder(Root + 'bin');
    DeleteFile(Root + 'bin\update.cmd');
  end;
end;

{ bin and Setup hold scripts that run as administrator (at sign-in, from the Toolbox): only SYSTEM and Administrators may write there; Users read and run.
  By SID, so it works in any language. }
procedure LockOne(Name: String; Create: Boolean);
var
  Dir, Quoted: String;
begin
  Dir := ExpandConstant('{commonappdata}\TheKOS\') + Name;
  if Create then ForceDirectories(Dir);
  if not DirExists(Dir) then Exit;
  // The folder itself first (so what is extracted into it afterwards inherits it), then what is already inside: owned by Administrators (a file a user
  // planted keeps no ownership) and with the inherited permissions; /L: a link inside is changed itself, never its target.
  // /L on every call: if a user made the folder a link in the meantime, the link itself is changed (and then refused below), never its target. Once this folder is
  // locked a user cannot delete or rename it, so it cannot be swapped for a link afterwards.
  // The recursive icacls calls below (/T) DO follow a junction that sits below the folder, even with /L (L3 ut9 P9: files behind a junction in a subfolder were re-owned and
  // got their DACL rewritten); only the call on the named folder and the propagation of the inherited permissions stop at it. They are safe here because CheckTree has just shown
  // that nothing below is a link and that every folder below belongs to the Administrators (a user can't plant anything after the lock), and a second CheckTree follows.
  CheckFolder(Dir); // a link (the reparse test comes first) or a foreign owner: refused before anything is changed
  if (Run(ExpandConstant('{sys}\icacls.exe'), '"' + Dir + '" /setowner *S-1-5-32-544 /L') <> 0) or
     (Run(ExpandConstant('{sys}\icacls.exe'), '"' + Dir + '" /inheritance:r /grant:r *S-1-5-18:(OI)(CI)F *S-1-5-32-544:(OI)(CI)F *S-1-5-32-545:(OI)(CI)RX /L') <> 0) then
    RaiseException('The permissions of ' + Dir + ' couldn''t be tightened, so the KOS scripts aren''t put there.');
  CheckFolder(Dir);
  // The folder is locked now, and what it holds inherited that (a user can no longer add anything to a folder of the Administrators). Nothing inside may be a link or a folder
  // of a user (the owner of a folder can still change its permissions): refused before any recursive call, which would follow a link by mistake.
  CheckTree(Dir, True);
  if Run(ExpandConstant('{sys}\icacls.exe'), '"' + Dir + '" /setowner *S-1-5-32-544 /T /C /L') <> 0 then
    RaiseException('The permissions inside ' + Dir + ' couldn''t be tightened, so the KOS scripts aren''t put there.');
  if Run(ExpandConstant('{sys}\icacls.exe'), '"' + Dir + '\*" /reset /T /C /L') <> 0 then
    RaiseException('The permissions inside ' + Dir + ' couldn''t be tightened, so the KOS scripts aren''t put there.');
  CheckTree(Dir, True); // again: an explicit permission of a folder of the Administrators lasted until the reset, and nothing can be written anywhere in the tree now
  // Read back: only SYSTEM and Administrators may have anything but read and run; Users may not write, delete, change permissions or take ownership.
  Quoted := PsQuote(Dir);
  if Powershell('$w = 0x2 -bor 0x4 -bor 0x10 -bor 0x40 -bor 0x100 -bor 0x10000 -bor 0x40000 -bor 0x80000 -bor 0x10000000 -bor 0x40000000; ' +
      'foreach ($r in (Get-Acl -LiteralPath ''' + Quoted + ''').Access) { if ($r.AccessControlType -ne ''Allow'') { continue }; ' +
      '$s = $r.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value; ' +
      'if ($s -eq ''S-1-5-32-545'') { if (([int]$r.FileSystemRights -band $w) -ne 0) { exit 1 } } elseif ($s -ne ''S-1-5-18'' -and $s -ne ''S-1-5-32-544'') { exit 1 } }; exit 0') <> 0 then
    RaiseException('The permissions of ' + Dir + ' are not what KOS Setup set (a user could still write there), so the KOS scripts aren''t put there.');
end;

{ ProgramData\TheKOS itself: only SYSTEM and Administrators may write there, Users read. Otherwise a user could create bin, Setup or tools (or a link) before KOS Setup
  does, and make every later setup stop, or hand administrator code a folder of their own. Looked at for links first, because the permissions are passed down the whole
  tree. Nothing is deleted. The elevated apps log to ElevatedLogs (made by them, administrators only) and the normal Toolbox to the user's profile. }
{ Older versions gave Users modify on TheKOS\Logs\Toolbox (the normal Toolbox logged there; it logs to the user's profile now). That one entry is removed, and only that folder's
  (icacls /remove:g, no /T: no explicit entry below it is touched, though the inherited entries of its children follow, /L: a link would be changed itself), when Logs and Logs\Toolbox are both there, are not links and belong to the
  Administrators group or SYSTEM: a folder a user owns could be swapped for a link between the check and the change. Otherwise it is left as it is and the setup log
  names the folder. Nothing is deleted and nothing is refused. }
procedure RemoveLegacyLogGrant(Dir: String);
var
  Logs, Toolbox: String;
begin
  Logs := Dir + '\Logs';
  Toolbox := Logs + '\Toolbox';
  if not DirExists(Toolbox) then Exit;
  if not OwnedByAdmins(Logs) then
  begin
    Log(Logs + ' isn''t owned by the Administrators group or SYSTEM, or is a link: the old Users grant on Logs\Toolbox is left as it is. An administrator can delete ' + Logs + '.');
    Exit;
  end;
  if not OwnedByAdmins(Toolbox) then
  begin
    Log(Toolbox + ' isn''t owned by the Administrators group or SYSTEM, or is a link: the old Users grant on it is left as it is. An administrator can delete it.');
    Exit;
  end;
  if Run(ExpandConstant('{sys}\icacls.exe'), '"' + Toolbox + '" /remove:g *S-1-5-32-545 /L') <> 0 then
    Log('The old Users grant on ' + Toolbox + ' couldn''t be removed. An administrator can delete that folder.');
end;

procedure LockRoot;
var
  Dir: String;
begin
  Dir := ExpandConstant('{commonappdata}\TheKOS');
  ForceDirectories(Dir);
  CheckFolder(Dir);
  // The elevated apps' log folders: made by them, administrators only. One that is a link or that a user owns stops the setup, naming it (nothing is changed or deleted).
  CheckFolder(Dir + '\ElevatedLogs');
  CheckFolder(Dir + '\ElevatedLogs\Toolbox');
  CheckFolder(Dir + '\ElevatedLogs\Governor');
  CheckTree(Dir, False);
  if Run(ExpandConstant('{sys}\icacls.exe'), '"' + Dir + '" /inheritance:r /grant:r *S-1-5-18:(OI)(CI)F *S-1-5-32-544:(OI)(CI)F *S-1-5-32-545:(OI)(CI)RX /L') <> 0 then
    RaiseException('The permissions of ' + Dir + ' couldn''t be tightened, so KOS Setup stops.');
  CheckFolder(Dir);
  RemoveLegacyLogGrant(Dir);
end;

{ bin: only when it is there (the image has it; no part contains it). Setup: made here when the scripts are installed, so it is locked before they are extracted. }
procedure LockTheKosFolders;
begin
  LockOne('bin', False);
  LockOne('Setup', Download[1]);
  LockOne('tools', Download[2]); // the tools part is extracted here as administrator: only SYSTEM and Administrators write, Users read and run
end;
{ KOS Start turns Windows' own Start menu off (StartMenuExperienceHost.exe renamed to .old). Taking KOS Engine or its sign-in task away (only
  the engine starts KOS Start) gives it back, unless Open-Shell is the menu (installed and starting): otherwise the PC would have no Start menu
  at all. False = still off. }
function RestoreWindowsStart: Boolean;
var
  Smeh, PowerRun: String;
  AutoStart: Cardinal;
  I, Code: Integer;
begin
  Result := True;
  Smeh := ExpandConstant('{win}\SystemApps\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy\StartMenuExperienceHost');
  if FileExists(Smeh + '.exe') or not FileExists(Smeh + '.old') then Exit;
  if FileExists(ExpandConstant('{commonpf64}\Open-Shell\StartMenu.exe')) and
    not (RegQueryDWordValue(HKCU, 'Software\OpenShell\StartMenu\Settings', 'AutoStart', AutoStart) and (AutoStart = 0)) then Exit;
  // The app belongs to TrustedInstaller: renamed back through PowerRun (the Windows folder's, administrators-only), as the Start menu
  // script does; PowerRun returns before the rename is done.
  PowerRun := ExpandConstant('{win}\PowerRun.exe');
  if FileExists(PowerRun) then
    Exec(PowerRun, '/SW:0 "' + ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe') + '" Rename-Item -Path "' + Smeh + '.old" -NewName "StartMenuExperienceHost.exe"', '', SW_HIDE, ewWaitUntilTerminated, Code);
  for I := 1 to 20 do begin
    if FileExists(Smeh + '.exe') then begin
      Log('Windows'' Start menu turned back on (KOS Engine, which starts KOS Start, is removed or no longer starts at sign-in).');
      Exit;
    end;
    Sleep(500);
  end;
  Result := False;
end;

procedure InstallParts;
var
  I: Integer;
  Part, Engine: String;
  Changing: Boolean;
begin
  // KOS Engine unchecked, or kept without its sign-in task: Windows' Start menu back first, before the KOS apps are closed (KOS Start
  // with them) or anything is turned off or removed: a failure then stops the setup with nothing changed.
  if ((IsInstalled('engine') and not WizardIsComponentSelected('engine')) or (WizardIsComponentSelected('engine') and not WizardIsTaskSelected('signin')))
    and not RestoreWindowsStart then
    RaiseException('Windows'' Start menu couldn''t be turned back on, so KOS Engine and its sign-in task (which start KOS Start) stay. Choose Windows in KOS Toolbox > Windows > Visuals > Start menu and run the setup again.');
  Changing := NeedRuntime;
  for I := 0 to PartCount - 1 do
    if Download[I] or (IsInstalled(Parts[I]) and not WizardIsComponentSelected(Parts[I])) then Changing := True;
  if Changing then begin
    Status('Closing the KOS apps...');
    CloseKos;
  end;
  if NeedRuntime then InstallRuntime;
  // KOS Firewall unchecked: turned off first (Windows Firewall back on), while KOS Engine is still there to do it.
  if IsInstalled('firewall') and not WizardIsComponentSelected('firewall') and (EngineCommand('--setup firewall-off') <> 0) then
    RaiseException('KOS Firewall couldn''t be turned off, so it isn''t removed. Turn it off in KOS Firewall and run the setup again.');
  // A TheKOS that is there is checked (links, owners) and its script folders locked whatever is downloaded; one that is not there is only made for the scripts.
  if DirExists(ExpandConstant('{commonappdata}\TheKOS')) or Download[1] or Download[2] then begin
    CheckTheKos;
    LockRoot;
    LockTheKosFolders;
  end;
  for I := 0 to PartCount - 1 do begin
    Part := Parts[I];
    if IsInstalled(Part) and not WizardIsComponentSelected(Part) then begin
      Status('Removing ' + Part + '...');
      // KOS Equalizer stays if it couldn't be taken off every device: removing its effect DLL would leave those devices silent.
      if (Part = 'equalizer') and (Run(AddBackslash(PartDir(Part)) + PartExe(Part), '--uninstall') <> 0) then
        Log('KOS Equalizer couldn''t be turned off on every device: it stays installed.')
      else begin
        if (Part = 'engine') and (EngineCommand('--setup sign-in off') <> 0) then // Windows' Start menu is back already (above)
          Log('KOS Engine''s sign-in task couldn''t be removed (see the engine log).');
        RemovePart(Part);
      end;
    end;
    if not Download[I] then Continue;
    Status('Installing ' + Info(Part, 'name') + '...');
    ForceDirectories(PartDir(Part));
    if PartExe(Part) <> '' then ClearAppDir(PartDir(Part));
    ExtractArchive(ExpandConstant('{tmp}\') + PartFile(Part), PartDir(Part), '', True, @ExtractProgress);
    if (PartExe(Part) <> '') and not FileExists(AddBackslash(PartDir(Part)) + PartExe(Part)) then
      RaiseException(Info(Part, 'name') + ' wasn''t installed: ' + PartExe(Part) + ' is missing after extracting.');
    RegWriteStringValue(HKLM64, InstallerKey, Part, Info(Part, 'id'));
  end;
  // Checked again before the legacy files are deleted by path: a link a user planted in bin after the first check (L3: bin absent at the start) is refused here, so
  // no path goes through it.
  if DirExists(ExpandConstant('{commonappdata}\TheKOS')) then begin
    CheckTheKos;
    RemoveLegacyUpdater;
  end;
  Engine := ExpandConstant('{commonpf64}\KOS\engine\KosEngine.exe');
  if WizardIsComponentSelected('engine') and FileExists(Engine) then begin
    Status('Starting KOS Engine...');
    if WizardIsTaskSelected('signin') then begin
      if Run(Engine, '--setup sign-in on') <> 0 then Log('The sign-in task couldn''t be created.');
      Run(ExpandConstant('{sys}\schtasks.exe'), '/Run /TN "KOS Engine"');
    end else begin
      if Run(Engine, '--setup sign-in off') <> 0 then Log('KOS Engine''s sign-in task couldn''t be removed (see the engine log).');
      ExecAsOriginalUser(Engine, '', '', SW_SHOWNORMAL, ewNoWait, I);
    end;
  end;
  RegWriteStringValue(HKLM64, InstallerKey, 'Release', Info('release', 'version'));
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
    try
      InstallParts;
    except
      Log('Install failed: ' + GetExceptionMessage);
      RaiseException(GetExceptionMessage);
    end;
end;

{ ---------- uninstall ---------- }

procedure DelIf(Path: String);
begin
  if DirExists(Path) then DelTree(Path, True, True, True);
end;

{ The folders of a tree, looked at before it is deleted by path. Null ('') when: the tree and every FOLDER in it is owned by SYSTEM, the Administrators group or TrustedInstaller
  (files may belong to a user: the old normal-Toolbox logs do); nothing in it is a link or a hard link; and no folder gives anyone but those three an allow entry that writes, adds,
  deletes, or changes permissions or owner (the rights LockOne reads back, plus GENERIC_ALL and GENERIC_WRITE, 0x10000000 and 0x40000000: NTFS stores those as specific rights, as
  tried with icacls (GA) and an SDDL entry, so on NTFS they are belt and braces; entries that only apply to what is created later, inherit-only, don't count). So a Logs\Toolbox
  that still has the old Users modify entry (the grant removal skipped or failed) is refused too. Otherwise the reason, naming the first offender; nothing is changed. }
function FolderTreeProblem(Path: String): String;
var
  Dir, Tmp, Found: String;
  S: AnsiString;
begin
  Result := '';
  Dir := PsQuote(Path);
  Tmp := ExpandConstant('{tmp}\kos-offender.txt');
  DeleteFile(Tmp);
  Found := PsQuote(Tmp);
  if Powershell(LinkCounter + '$ErrorActionPreference = ''Stop''; $f = ''' + Found + '''; ' +
      '$ok = @(''S-1-5-32-544'', ''S-1-5-18'', ''S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464''); ' +
      '$w = 0x2 -bor 0x4 -bor 0x10 -bor 0x40 -bor 0x100 -bor 0x10000 -bor 0x40000 -bor 0x80000 -bor 0x10000000 -bor 0x40000000; ' +
      'function Bad($d) { $o = (Get-Acl -LiteralPath $d).GetOwner([Security.Principal.SecurityIdentifier]).Value; ' +
      'if ($ok -notcontains $o) { return ''a folder not owned by SYSTEM or the Administrators group: '' + $d }; ' +
      'foreach ($r in (Get-Acl -LiteralPath $d).Access) { if ($r.AccessControlType -ne ''Allow'' -or ($r.PropagationFlags -band 2)) { continue }; ' +
      '$s = $r.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value; ' +
      'if (($ok -notcontains $s) -and (([int]$r.FileSystemRights -band $w) -ne 0)) { return ''a folder that '' + $r.IdentityReference.Value + '' can still write in: '' + $d } }; return $null }; ' +
      '$st = New-Object System.Collections.Stack; ' +
      'try { $i = Get-Item -LiteralPath ''' + Dir + ''' -Force; ' +
      'if ($i.Attributes -band 0x400) { Set-Content -LiteralPath $f -Value (''a link: '' + $i.FullName) -Encoding Default; exit 2 }; ' +
      '$why = Bad ''' + Dir + '''; if ($why) { Set-Content -LiteralPath $f -Value $why -Encoding Default; exit 2 }; $st.Push(''' + Dir + '''); ' +
      'while ($st.Count) { $d = $st.Pop(); foreach ($e in Get-ChildItem -LiteralPath $d -Force) { ' +
      'if ($e.Name.EndsWith(''.'') -or $e.Name.EndsWith('' '')) { Set-Content -LiteralPath $f -Value (''a name that ends in a dot or a space: '' + $e.FullName) -Encoding Default; exit 2 }; ' +
      'if ($e.Attributes -band 0x400) { Set-Content -LiteralPath $f -Value (''a link: '' + $e.FullName) -Encoding Default; exit 2 }; ' +
      'if (-not $e.PSIsContainer) { $n = [KosLinks]::Count(''\\?\'' + $e.FullName); if ($n -ne 1) { Set-Content -LiteralPath $f -Value $(if ($n -lt 1) { ''a file whose names could not be counted: '' + $e.FullName } else { ''a hard link ('' + $n + '' names): '' + $e.FullName }) -Encoding Default; exit 2 } }; ' +
      'if ($e.PSIsContainer) { $why = Bad $e.FullName; if ($why) { Set-Content -LiteralPath $f -Value $why -Encoding Default; exit 2 }; $st.Push($e.FullName) } } } } ' +
      'catch { Set-Content -LiteralPath $f -Value (''an entry that could not be read: '' + $_.Exception.Message) -Encoding Default; exit 3 }; exit 0') <> 0 then
  begin
    Result := 'an entry that could not be checked';
    if LoadStringFromFile(Tmp, S) then Result := Trim(String(S));
  end;
end;

{ A tree is deleted by path only when it is a folder of the Administrators (or SYSTEM), is not a link, and FolderTreeProblem finds nothing: a user can own an old TheKOS\Logs
  (made by the normal Toolbox) or write in Logs\Toolbox (older versions' grant), and a link or a folder they can write in could send the delete somewhere else or race it.
  What Inno Setup does with a junction was tried (KOS-private\phase2-research\item6-deltree-probe.txt: a throwaway installer, temp folders only, Windows 11 build 26200):
  DelTree removed a junction or directory symbolic link inside the tree, or the tree itself being one, as a link and left the target's files, for junctions made by an elevated
  and by a non-elevated process. Setup also turns on RedirectionGuard by default there, which was not switched off, so that result may be partly the mitigation's; it says
  nothing about Windows versions without it, so the check stays. Otherwise the tree is left in place and the uninstall log names the offender. }
function SafeToDelete(Path: String): Boolean;
var
  Why: String;
begin
  Result := DirExists(Path) and OwnedByAdmins(Path);
  if Result then
  begin
    Why := FolderTreeProblem(Path);
    Result := Why = '';
    if not Result then Log(Path + ' is not deleted: ' + Why + '. An administrator can delete it.');
  end
  else Log(Path + ' is not deleted: it is a link or isn''t owned by the Administrators group or SYSTEM. An administrator can delete it.');
end;

{ Logs holds Logs\Toolbox: the tree check looks at both. }
function LogsSafeToDelete(Data: String): Boolean;
begin
  Result := (not DirExists(Data + '\Logs')) or SafeToDelete(Data + '\Logs');
end;

procedure DelLogs(Data: String);
begin
  if DirExists(Data + '\Logs') and LogsSafeToDelete(Data) then DelIf(Data + '\Logs');
  if DirExists(Data + '\ElevatedLogs') and SafeToDelete(Data + '\ElevatedLogs') then DelIf(Data + '\ElevatedLogs');
end;

{ The whole TheKOS folder of a Windows that is not a KOS install (only KOS's own data folders are in it): each folder in it goes through SafeToDelete, one by one, and what fails is
  left (it is the user's or an administrator's to remove); files go. }
procedure DelDataGuarded(Data: String);
var
  Find: TFindRec;
  Path: String;
begin
  if FindFirst(Data + '\*', Find) then
  try
    repeat
      if (Find.Name <> '.') and (Find.Name <> '..') then
      begin
        Path := Data + '\' + Find.Name;
        if Find.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0 then
        begin
          // A name a user made is never put in a command here unless it is plain ASCII (PsQuote makes any name safe; this keeps odd ones out altogether).
          if not PlainName(Find.Name) then Log(Path + ' is not deleted: its name has characters other than plain ASCII. An administrator can delete it.')
          else if SafeToDelete(Path) then DelIf(Path);
        end
        else DeleteFile(Path);
      end;
    until not FindNext(Find);
  finally
    FindClose(Find);
  end;
  RemoveDir(Data);
end;

function InstalledReg(Part: String): Boolean;
var
  Id: String;
begin
  Result := RegQueryStringValue(HKLM64, InstallerKey, Part, Id) and (Id <> '');
end;

{ Windows' Start menu back first (KOS Start goes with KOS Engine), then KOS Firewall off before anything is removed (Windows Firewall back
  on); if either fails, nothing is uninstalled and nothing was turned off: without KOS Firewall and its config nothing could remove its
  filters, which hold from boot, and without KOS Start the PC would have no Start menu. }
function InitializeUninstall: Boolean;
var
  Engine, Config: String;
  Text: AnsiString;
  Code: Integer;
begin
  Result := True;
  if not RestoreWindowsStart then begin
    SuppressibleMsgBox('Windows'' Start menu couldn''t be turned back on, so KOS wasn''t uninstalled: without KOS Start the PC would have no Start menu. ' +
      'Choose Windows in KOS Toolbox > Windows > Visuals > Start menu and uninstall again.', mbCriticalError, MB_OK, IDOK);
    Result := False;
    Exit;
  end;
  Engine := ExpandConstant('{commonpf64}\KOS\engine\KosEngine.exe');
  Config := ExpandConstant('{commonappdata}\TheKOS\Firewall\config.json');
  if InstalledReg('engine') and FileExists(Engine) then begin
    if not Exec(Engine, '--setup firewall-off', '', SW_HIDE, ewWaitUntilTerminated, Code) then Code := -1;
  end else if LoadStringFromFile(Config, Text) and (Pos('"Enabled": true', Copy(Text, 1, 64)) > 0) then
    Code := -3 // on, and no KOS Engine to turn it off
  else Code := 0;
  if Code <> 0 then begin
    SuppressibleMsgBox(Format('KOS Firewall couldn''t be turned off (%d), so KOS wasn''t uninstalled: its filters would stay with nothing to remove them. ' +
      'Turn it off in KOS Firewall (or set Windows > Security > Firewall to Enabled in KOS Toolbox) and uninstall again.', [Code]), mbCriticalError, MB_OK, IDOK);
    Result := False;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Kos, Engine, Equalizer, Data: String;
  Code: Integer;
  KeepEqualizer: Boolean;
begin
  if CurUninstallStep <> usUninstall then Exit;
  Kos := ExpandConstant('{commonpf64}\KOS');
  Engine := Kos + '\engine\KosEngine.exe';
  Equalizer := Kos + '\equalizer\KosEqualizer.exe';
  Data := ExpandConstant('{commonappdata}\TheKOS');
  StopEngine; // KOS Firewall is off already (InitializeUninstall)
  if InstalledReg('engine') and FileExists(Engine) and not (Exec(Engine, '--setup sign-in off', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0)) then
    Log('KOS Engine''s sign-in task couldn''t be removed (see the engine log).');
  KeepEqualizer := FileExists(Equalizer) and not (Exec(Equalizer, '--uninstall', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0));
  if KeepEqualizer then Log('KOS Equalizer couldn''t be turned off on every device: its folder stays (removing its effect would leave those devices silent).');
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM KosToolbox.exe /IM KosGovernor.exe /IM KosFirewall.exe /IM KosEqualizer.exe /IM KosBuilder.exe /IM KosEngine.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(1000);
  // The phone API's Windows Firewall rule (KOS Firewall's own rule goes with its config); exit 1 when there is none.
  Exec(ExpandConstant('{sys}\netsh.exe'), 'advfirewall firewall delete rule name="KOS Phone API"', '', SW_HIDE, ewWaitUntilTerminated, Code);
  DelIf(Kos + '\toolbox'); DelIf(Kos + '\governor'); DelIf(Kos + '\engine'); DelIf(Kos + '\firewall'); DelIf(Kos + '\builder');
  if not KeepEqualizer then DelIf(Kos + '\equalizer');
  RemoveDir(Kos);
  // KOS's data goes too. On a KOS Windows install, what its setup put in TheKOS (scripts, tools, bin, the baseline) stays.
  if RegValueExists(HKLM64, 'SOFTWARE\TheKOS', 'Profile') or DirExists(Data + '\bin') then begin
    if not KeepEqualizer then DelIf(Data + '\Audio');
    DelIf(Data + '\Firewall'); DelIf(Data + '\Governor'); DelIf(Data + '\Phone'); DelLogs(Data); DelIf(Data + '\Toolbox');
  end else if KeepEqualizer then begin
    DelIf(Data + '\Setup'); DelIf(Data + '\tools'); DelIf(Data + '\Firewall'); DelIf(Data + '\Governor'); DelIf(Data + '\Phone'); DelLogs(Data); DelIf(Data + '\Toolbox');
  end else
    DelDataGuarded(Data);
  DelIf(ExpandConstant('{localappdata}\KOS'));
  RegDeleteKeyIncludingSubkeys(HKLM64, 'SOFTWARE\KOS');
end;
