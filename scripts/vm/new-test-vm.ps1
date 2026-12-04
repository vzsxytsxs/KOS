# Creates a new, empty KOS test VM (kos-test-*) that boots the given ISO: UEFI, 3 vCPU, 6 GB, a new 64 GB NVMe disk, NAT (VMnet8), VNC on
# 127.0.0.1 only. Installing Windows, the agent (README: "Install the agent in a new VM") and verify-iso.ps1 -TestVm come after.
# Never touches an existing VM: the name must be kos-test-<something> and its folder must not exist.
# Usage: powershell -NoProfile -File scripts\vm\new-test-vm.ps1 -Name kos-test-p4a -Iso D:\kosbuild\p4\isoA\KOS-p4-A.iso -VncPort 5921 [-Start]
param(
    [Parameter(Mandatory)][ValidatePattern('^kos-test-[a-z0-9-]+$')][string]$Name,
    [Parameter(Mandatory)][string]$Iso,
    [Parameter(Mandatory)][ValidateRange(5900, 5999)][int]$VncPort,
    [string]$VmDir = $(if ($env:KOS_VM_DIR) { $env:KOS_VM_DIR } else { 'D:\kosbuild\vms' }),
    [ValidateRange(1, 16)][int]$Cpus = 3,
    [ValidateRange(2048, 32768)][int]$MemoryMB = 6144,
    [switch]$Start
)
$ErrorActionPreference = 'Stop'
$ws = 'C:\Program Files\VMware\VMware Workstation'
$Iso = (Resolve-Path -LiteralPath $Iso).Path
$dir = Join-Path $VmDir $Name
if (Test-Path -LiteralPath $dir) { throw "$dir already exists: pick another name (this script never reuses or changes a VM)" }
# another VM already serving VNC on that port would hand its screen to whoever drives this one
$busy = Get-ChildItem -LiteralPath $VmDir -Filter *.vmx -Recurse -ErrorAction SilentlyContinue | Select-String -Pattern "^RemoteDisplay\.vnc\.port = `"$VncPort`"" -List
if ($busy) { throw "VNC port $VncPort is already used by $($busy.Path -join ', ')" }
# ... or by anything listening there now (a VM kept elsewhere)
if (Get-NetTCPConnection -State Listen -LocalPort $VncPort -ErrorAction SilentlyContinue) { throw "something already listens on port $VncPort" }

New-Item -ItemType Directory -Path $dir | Out-Null
& "$ws\vmware-vdiskmanager.exe" -c -s 64GB -a nvme -t 0 (Join-Path $dir "$Name.vmdk") | Out-Null
if ($LASTEXITCODE -ne 0) { throw "vmware-vdiskmanager failed ($LASTEXITCODE)" }
$vmx = Join-Path $dir "$Name.vmx"
@"
.encoding = "UTF-8"
displayName = "$Name"
config.version = "8"
virtualHW.version = "22"
firmware = "efi"
guestOS = "windows9-64"
numvcpus = "$Cpus"
cpuid.coresPerSocket = "$Cpus"
memsize = "$MemoryMB"
pciBridge0.present = "TRUE"
pciBridge4.present = "TRUE"
pciBridge4.virtualDev = "pcieRootPort"
pciBridge4.functions = "8"
pciBridge5.present = "TRUE"
pciBridge5.virtualDev = "pcieRootPort"
pciBridge5.functions = "8"
vmci0.present = "TRUE"
hpet0.present = "TRUE"
nvme0.present = "TRUE"
nvme0:0.present = "TRUE"
nvme0:0.fileName = "$Name.vmdk"
sata0.present = "TRUE"
sata0:1.present = "TRUE"
sata0:1.deviceType = "cdrom-image"
sata0:1.fileName = "$Iso"
sata0:1.startConnected = "TRUE"
ethernet0.present = "TRUE"
ethernet0.connectionType = "nat"
ethernet0.virtualDev = "e1000e"
ethernet0.addressType = "generated"
usb.present = "TRUE"
usb_xhci.present = "TRUE"
sound.present = "TRUE"
sound.virtualDev = "hdaudio"
sound.autoDetect = "TRUE"
floppy0.present = "FALSE"
svga.vramSize = "268435456"
RemoteDisplay.vnc.enabled = "TRUE"
RemoteDisplay.vnc.ip = "127.0.0.1"
RemoteDisplay.vnc.port = "$VncPort"
"@ | ForEach-Object { [IO.File]::WriteAllText($vmx, $_, (New-Object Text.UTF8Encoding $false)) }   # no BOM: VMware reads line 1 as a key
"created $vmx (ISO $Iso, VNC 127.0.0.1:$VncPort)"
if ($Start) {
    & "$ws\vmrun.exe" -T ws start $vmx nogui
    if ($LASTEXITCODE -ne 0) { throw "vmrun start failed ($LASTEXITCODE)" }
    # UEFI shows "Press any key to boot from CD" for a few seconds: answer it through VNC (vnc.py) right away
    "started; press a key through VNC now: python -I scripts\vm\vnc.py $VncPort key enter"
}
