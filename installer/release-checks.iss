// The checks KOS Setup makes on the signed kos-release.ini before using it (included in KOS-Setup.iss's [Code]). Plain string logic with no
// Inno call but the date, so a test harness can include this file alone and run it (installer\tests\Test-ReleaseChecks.ps1).

{ Two to four numbers of one to four digits separated by dots, as build-release.ps1 writes (the Toolbox's ReleaseManifest.IsVersion). }
function IsReleaseVersion(V: String): Boolean;
var
  I, Digits, Dots: Integer;
begin
  Result := False;
  Digits := 0;
  Dots := 0;
  for I := 1 to Length(V) do
    if (V[I] >= '0') and (V[I] <= '9') then begin
      Digits := Digits + 1;
      if Digits > 4 then Exit;
    end else if (V[I] = '.') and (Digits > 0) then begin
      Dots := Dots + 1;
      Digits := 0;
    end else
      Exit;
  Result := (Digits > 0) and (Dots >= 1) and (Dots <= 3);
end;

{ The number at position Index (from 0) of a release version; 0 when it has fewer parts. }
function ReleasePart(V: String; Index: Integer): Integer;
var
  P: Integer;
begin
  while Index > 0 do begin
    P := Pos('.', V);
    if P = 0 then begin
      Result := 0;
      Exit;
    end;
    V := Copy(V, P + 1, Length(V));
    Index := Index - 1;
  end;
  P := Pos('.', V);
  if P > 0 then V := Copy(V, 1, P - 1);
  Result := StrToIntDef(V, 0);
end;

{ Below 0, 0 or above 0 as release A is older than, the same as or newer than B (2026.12.1.1 is newer than 2026.12.1). }
function CompareReleases(A, B: String): Integer;
var
  I: Integer;
begin
  Result := 0;
  for I := 0 to 3 do begin
    Result := ReleasePart(A, I) - ReleasePart(B, I);
    if Result <> 0 then Exit;
  end;
end;

{ yyyy-mm-dd of a real day (2027-02-29 isn't one), as the Toolbox's ReleaseManifest accepts; compared as text, which orders such dates. }
function IsManifestDate(D: String): Boolean;
var
  I, Year, Month, Days: Integer;
begin
  Result := Length(D) = 10;
  if Result then
    for I := 1 to 10 do
      if (I = 5) or (I = 8) then
        Result := Result and (D[I] = '-')
      else
        Result := Result and (D[I] >= '0') and (D[I] <= '9');
  if not Result then Exit;
  Year := StrToInt(Copy(D, 1, 4));
  Month := StrToInt(Copy(D, 6, 2));
  case Month of
    1, 3, 5, 7, 8, 10, 12: Days := 31;
    4, 6, 9, 11: Days := 30;
    2: if ((Year mod 4 = 0) and (Year mod 100 <> 0)) or (Year mod 400 = 0) then Days := 29 else Days := 28;
  else
    Days := 0;
  end;
  Result := (Year >= 1) and (StrToInt(Copy(D, 9, 2)) >= 1) and (StrToInt(Copy(D, 9, 2)) <= Days);
end;

{ Today's local date as yyyy-mm-dd, what ReleaseProblem compares the expiry with ('/' is the date separator Inno replaces). }
function TodayText: String;
begin
  Result := GetDateTimeString('yyyy/mm/dd', '-', #0);
end;

{ Why the manifest must not be used, or '' when it may. Offered and Expires come from its [release] section, Installed is the release this PC
  has (SOFTWARE\KOS\Installer Release, '' when none) and Today is the local date as yyyy-mm-dd. A replayed old manifest is refused after its
  expiry date (it could otherwise hide newer releases forever), and an older release than the installed one is never installed (no rollback to
  a release with known problems); the same release again is allowed (a repair). }
function ReleaseProblem(Offered, Expires, Installed, Today: String): String;
begin
  Result := '';
  if not IsReleaseVersion(Offered) then
    Result := 'kos-release.ini has no valid release version.'
  else if not IsManifestDate(Expires) then
    Result := 'kos-release.ini has no valid expiry date.'
  else if CompareStr(Expires, Today) < 0 then
    Result := 'The KOS release list expired on ' + Expires + ' and is no longer trusted: a newer one should be published, or this PC''s date is wrong.'
  else if IsReleaseVersion(Installed) and (CompareReleases(Offered, Installed) < 0) then
    Result := 'This PC has KOS ' + Installed + ' and the release offered is the older ' + Offered + ': KOS Setup never installs an older release.';
end;
