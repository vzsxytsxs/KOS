# VM command channel (KOS test VMs)

A developer tool. It runs PowerShell jobs inside a VMware guest that has **no VMware Tools**: the host serves a queue over HTTP, an
agent in the guest polls it, runs each job and posts the output back. It exists only for test VMs: **the agent, the passwordless
autologon and the `tester`-style accounts must never be in an image that is released** (`image/tests/verify-iso.ps1` fails on them unless it
is run with `-TestVm`, and `image/tests/check-release-iso.ps1` checks a built ISO for them offline; both use `test-artifacts.ps1`, which must be
copied into the guest next to `verify-iso.ps1`).

## What is where

| File | What |
|---|---|
| `server.py` | host side. Listens **only** on the VMnet8 address (a private IPv4 of this PC; it refuses `0.0.0.0`, loopback and public addresses) and answers only requests that carry the token in `X-Token` (constant-time compare). It never builds a command: the guest runs the job file the host put in the queue, nothing else. Job and result ids are plain `[0-9A-Za-z_-]` names. |
| `agent.ps1`, `bootstrap.ps1` | guest side. `server.py` serves them with the token and the server address filled in (`__TOKEN__`, `__BASE__`). |
| `vm.sh` | queue a job and wait for its output. |
| `vmallow/` | opens the KOS Firewall permit for the server (dynamic WFP session, gone when the process exits, 3 hours at most). Needs an elevated shell. |
| `vnc.py` | screenshots, keys, typing and clicks through the VM's VNC (`shot`, `key`, `type`, `click`, `wait`). |
| `new-test-vm.ps1` | creates a new, empty `kos-test-*` VM that boots an ISO (UEFI, 3 vCPU and 6 GB by default (`-Cpus`, `-MemoryMB`), new 64 GB NVMe disk, NAT, VNC on 127.0.0.1 only); refuses a folder that exists or a VNC port another VM uses. Windows and the agent are installed after (below). |
| `cleanup.ps1` | a job: removes the agent task, turns autologon off, shuts the guest down. |
| `test_server.py` | tests of the server's rules (`python -I scripts/vm/test_server.py -v`). |

**State is not in the repository.** The queue, the results, the uploads, the files served to the guest (`files/`) and the token live in
`KOSVM_STATE` (default `~/Documents/KOS-private/vm`). `server.py` refuses to start if that folder is inside the repository. The token is
`token.txt` there, created on the first run; delete it and restart to change it. Never copy the token or the guest's
`C:\kosagent\agent.ps1` (it contains the token) into a repository.

The channel is plain HTTP on the VMnet8 NAT segment: anything else on that segment can read the token. Use it only with isolated test VMs, and treat
everything that comes back (job output, uploads) as **untrusted data**: `vm.sh` strips control characters, job ids are random, but a guest that was told to
misbehave can still print text meant to steer whoever reads it. `server.py` also refuses an address that Windows doesn't attribute to a `VMnet` adapter
(`KOSVM_ALLOW_ANY_ADAPTER=1` overrides). When a VM is retired, delete `token.txt` so the next server run makes a new one.

## The test VM

`D:\kosbuild\vms\KOS-test\KOS-test.vmx` (`%KOS_VM_DIR%`; moved there on 2026-11-30 with `uuid.action = "keep"`, so its MAC and DHCP address stay) (4 vCPU, 4 GB, UEFI, NAT = VMnet8, VNC on 127.0.0.1:5913). Guest user `jkhg`
(machine `KOS-W11`), blank password, autologon. `vmrun`: `C:\Program Files\VMware\VMware Workstation\vmrun.exe` (`KOS_VMRUN`). `vmrun` is only for
power and snapshots here (`start "<vmx>" nogui`, `revertToSnapshot`, `stop`): guest operations need VMware Tools, which the VMs don't have.
Only `KOS-test` and VMs named `kos-test-*` are ever touched; never any other VM.

## Start the server

```powershell
python -I scripts\vm\server.py
```

Environment: `KOSVM_BIND` (default `192.168.235.1`, VMnet8), `KOSVM_PORT` (default `8765`), `KOSVM_STATE`. It prints the address, the state folder and the
guest bootstrap command (the token is in `token.txt`, not on the screen). A request without the right `X-Token` gets 401.

## Open and close the KOS Firewall permit (`vmallow`)

KOS Firewall blocks inbound connections, so the guest can't reach the server until this runs. Build once, then run it **elevated**, in the background:

```powershell
dotnet build scripts\vm\vmallow -c Release
scripts\vm\vmallow\bin\Release\net8.0-windows10.0.19041.0\vmallow.exe     # optional: path to python.exe, or KOSVM_PYTHON
```

It adds one permit (python.exe, TCP 8765, from 192.168.235.0/24: change both if VMware gave VMnet8 another subnet) in a dynamic WFP session. End the
process to remove it. The permit lives in KOS Firewall's own provider and sublayer, so a rebuild of KOS Firewall's filters deletes it: `vmallow` checks every 2 s and adds it back while KOS Firewall's provider exists (it prints a line each time). A KOS Firewall change made while `vmallow` runs can fail once if the poll lands between its commit and its read-back: retry. Check with `netsh wfp show filters` (look for "KOS test: VM agent server inbound": present while open, gone after).

## Host-side dumps stay out of the repository (`wfp-dump.ps1`)

To look at the WFP filters or state on the host (for example to see whether the `vmallow` permit is in place), run `scripts\vm\wfp-dump.ps1` from an
elevated shell. It writes `wfp-filters-<time>.xml` and `wfp-state-<time>.xml` to `<KOSVM_STATE>\dumps` (default `~\Documents\KOS-private\vm\dumps`) and refuses a
state folder inside the repository. Never run `netsh wfp show ...` by hand with a bare file name: it writes `filters.xml` / `wfpstate.xml` into the current folder,
which is how they once appeared in the repository root. `test_server.py` checks the folder rule and that nothing else under `scripts\vm` calls `netsh wfp`. Every dump,
screenshot or result from a VM run goes under `%TEMP%\kos-vm-results\<run-id>\` or `KOSVM_STATE`, and `git status` must show nothing new after a run.

## Start the VM, send a job, read the result

```bash
"C:\Program Files\VMware\VMware Workstation\vmrun.exe" -T ws revertToSnapshot "<vmx>" <snapshot>
"C:\Program Files\VMware\VMware Workstation\vmrun.exe" -T ws start "<vmx>" nogui
bash scripts/vm/vm.sh job.ps1 60          # queue a script file, wait up to 60 s, print the output
echo 'whoami' | bash scripts/vm/vm.sh - 30
```

`vm.sh` copies the script into `queue/<id>.ps1`; the agent takes it (`.ps1` becomes `.sent`), runs it in a new PowerShell as the guest user with the
token as a default header for its own `Invoke-WebRequest` calls, and the output plus `EXIT=<code>` lands in `results/<id>.txt`. Job output is formatted to text inside the job (`Out-String`): two `select` calls that return the same object type print the second as a blank row (a PowerShell habit, not lost output), so give each its own `| Out-String` or build one string. Guest scripts fetch host
files from `/f/<name>` (files in `STATE/files`) and send files to `/up?name=<name>` (saved in `STATE/uploads`).
`python -I scripts/vm/vnc.py 5913 shot out.png key win+r type "text" click 100 200 wait 2` drives the screen (typing is slow, single keys are safer).

## Install the agent in a new VM

1. Create the VM (`scripts\vm\new-test-vm.ps1 -Name kos-test-<x> -Iso <iso> -VncPort <59xx> -Start` does it; then press a key through VNC so UEFI boots the CD) or by hand (NAT, so it is on VMnet8, 192.168.235.0/24). If you want the screen, add `RemoteDisplay.vnc.enabled = "TRUE"`, `RemoteDisplay.vnc.port = "5913"`
   **and** `RemoteDisplay.vnc.ip = "127.0.0.1"` to the `.vmx` (without the `ip` line VMware's VNC has no password and listens on every interface). Install Windows and sign in to the account the agent should run as (a blank password is what the
   autologon uses). Take a snapshot named `kos-clean` right after the first boot, before installing anything.
2. On the host: start the server and `vmallow` (above).
3. In the guest, in an **administrator** PowerShell (type it through VNC), run the command the server printed, with the token from `token.txt`:

   ```powershell
   iex (iwr http://192.168.235.1:8765/a -Headers @{'X-Token'='<token>'} -useb).content
   ```

   It writes `C:\kosagent\agent.ps1` (readable by that user and the administrators only), registers the scheduled task `KosAgent` (logon of that user, highest
   privileges), turns on autologon without a password and starts the agent (`agent started`). After a restart the task comes back by itself.
4. Check: `echo 'whoami' | bash scripts/vm/vm.sh - 30`.

When done: `bash scripts/vm/vm.sh scripts/vm/cleanup.ps1 30` (removes the task, autologon off, deletes `C:\kosagent`, shuts the guest down in 25 s), end `server.py` and `vmallow`,
and close the VMware window.
