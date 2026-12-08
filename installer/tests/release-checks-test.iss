; Runs installer\release-checks.iss (the checks KOS Setup makes on kos-release.ini) on fixed cases, without installing anything:
; installer\tests\Test-ReleaseChecks.ps1 compiles this with ISCC and runs it; InitializeSetup writes one line per case to /OUT= and returns False,
; so the setup ends before any page. The expected answers are in the ps1.
[Setup]
AppName=KOS release checks test
AppVersion=0
CreateAppDir=no
Uninstallable=no
PrivilegesRequired=lowest
OutputBaseFilename=release-checks-test

[Code]
#include "..\release-checks.iss"

var
  Lines: TArrayOfString;

procedure Check(Name, Offered, Expires, Installed, Today: String);
var
  N: Integer;
begin
  N := GetArrayLength(Lines);
  SetArrayLength(Lines, N + 1);
  Lines[N] := Name + '=' + ReleaseProblem(Offered, Expires, Installed, Today);
end;

function InitializeSetup: Boolean;
var
  N: Integer;
begin
  Check('fresh', '2026.12.7', '2027-12-07', '', '2026-12-07');
  Check('same', '2026.12.7', '2027-12-07', '2026.12.7', '2026-12-07');
  Check('newer', '2026.12.8', '2027-12-07', '2026.12.7', '2026-12-07');
  Check('newer-fourth', '2026.12.7.1', '2027-12-07', '2026.12.7', '2026-12-07');
  Check('older', '2026.12.6', '2027-12-07', '2026.12.7', '2026-12-07');
  Check('older-numeric', '2026.9.30', '2027-12-07', '2026.10.1', '2026-12-07');
  Check('older-than-fourth', '2026.12.7', '2027-12-07', '2026.12.7.1', '2026-12-07');
  Check('installed-garbage', '2026.12.7', '2027-12-07', 'x', '2026-12-07');
  Check('last-day', '2026.12.7', '2026-12-07', '', '2026-12-07');
  Check('expired', '2026.12.7', '2026-12-06', '', '2026-12-07');
  Check('expired-year', '2026.12.7', '2026-12-31', '', '2027-01-01');
  Check('no-expiry', '2026.12.7', '', '', '2026-12-07');
  Check('bad-month', '2026.12.7', '2027-13-01', '', '2026-12-07');
  Check('bad-format', '2026.12.7', '07/12/2027', '', '2026-12-07');
  Check('long-date', '2026.12.7', '2027-12-077', '', '2026-12-07');
  Check('feb-29-common', '2026.12.7', '2027-02-29', '', '2026-12-07');
  Check('feb-29-leap', '2026.12.7', '2028-02-29', '', '2026-12-07');
  Check('apr-31', '2026.12.7', '2027-04-31', '', '2026-12-07');
  Check('day-00', '2026.12.7', '2027-04-00', '', '2026-12-07');
  Check('no-version', '', '2027-12-07', '', '2026-12-07');
  Check('bad-version', 'latest', '2027-12-07', '', '2026-12-07');
  Check('one-part', '2026', '2027-12-07', '', '2026-12-07');
  Check('five-parts', '1.2.3.4.5', '2027-12-07', '', '2026-12-07');
  Check('long-part', '20261.1', '2027-12-07', '', '2026-12-07');
  Check('trailing-dot', '2026.12.', '2027-12-07', '', '2026-12-07');
  N := GetArrayLength(Lines);
  SetArrayLength(Lines, N + 1);
  Lines[N] := 'today=' + TodayText;
  SaveStringsToUTF8File(ExpandConstant('{param:OUT}'), Lines, False);
  Result := False;
end;
