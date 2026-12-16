# phone-web-l4: the iPhone checks of the web page

The checks in [docs/phone-api.md](../../docs/phone-api.md#checks-on-a-real-iphone) need a test authority whose key is kept while the checks run, which the real one never has. This tool makes one with exactly the real authority's restrictions (`PhoneWeb.AuthorityRequest`), keeps its key only in memory, and serves one HTTPS page per case. Only for a test PC and a test iPhone; never part of KOS or a release.

```powershell
dotnet run --project scripts\phone-web-l4 -- 192.168.1.20 $env:TEMP\kos-l4
```

1. Open TCP 47919-47927 to the iPhone for this program only (a temporary firewall rule; remove it afterwards).
2. On the iPhone, open `http://<ip>:47919/l4.mobileconfig`, check the SHA-256 shown before *Install* against the one the tool prints (check 6), install it and turn on its full trust.
3. Open each `https://<ip>:<port>/` the tool lists in Safari and note what happens against *expected*. Every certificate names the address Safari asks for, so only the authority's restrictions can refuse checks 1-5; the tool also prints whether each TLS handshake succeeded.
4. Remove the profile from the iPhone (Settings › General › VPN & Device Management) and the firewall rule. Windows' TLS needs the test pages' keys in your key store while the tool runs, and Ctrl+C leaves them there (`%APPDATA%\Microsoft\Crypto\Keys`): test keys of certificates only that authority signed, which is gone; delete the files written at the tool's start if you want them gone.

Checks 1-6 block publishing: record the results (iOS version, what Safari showed) in the phase's notes before `KosWebClient` is ever set for a release. Check 8 (Home Screen) and 10 (revoke) need the KOS page itself, not this tool.
