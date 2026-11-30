:: KOS post-setup module 34-devices (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "34-devices"

echo [K?] Device Manager Devices
:: Device names are translated by Windows (pt-BR: "Temporizador de eventos ..." for "High Precision Event Timer"), so the by-name lines
:: below match nothing there. Devices with a fixed instance id are also disabled by it (the line under the English name; the id patterns need
:: DevManView /use_wildcard, at least 5 characters). The by-name lines stay for the devices whose id depends on the hardware (PCI class codes, AMD PSP,
:: Intel SMBus / Management Engine, the print entries, "Legacy device") and for the English names on this image. COM1 is the first serial port only (ACPI\PNP0501\0).
devmanview /disable "Microsoft Virtual Drive Enumerator"
devmanview /disable "ROOT\VDRVROOT\*" /use_wildcard
devmanview /disable "Microsoft Hyper-V Virtualization Infrastructure Driver"
devmanview /disable "ROOT\VID\*" /use_wildcard
devmanview /disable "AMD PSP"
devmanview /disable "Intel SMBus"
devmanview /disable "Intel Management Engine"
devmanview /disable "Communications Port (COM1)"
devmanview /disable "ACPI\PNP0501\0" /use_wildcard
devmanview /disable "Direct memory access Controller"
devmanview /disable "ACPI\PNP0200\*" /use_wildcard
devmanview /disable "High Precision Event Timer"
devmanview /disable "ACPI\PNP0103\*" /use_wildcard
devmanview /disable "Microsoft GS Wavetable Synth"
devmanview /disable "Remote Desktop Device Redirector Bus"
devmanview /disable "ROOT\RDPBUS\*" /use_wildcard
devmanview /disable "NDIS Virtual Network Adapter Enumerator"
devmanview /disable "ROOT\NDISVIRTUALBUS\*" /use_wildcard
devmanview /disable "UMBus Root Bus Enumerator"
devmanview /disable "ROOT\UMBUS\*" /use_wildcard
devmanview /disable "Programmable interrupt controller"
devmanview /disable "ACPI\PNP0000\*" /use_wildcard
devmanview /disable "Legacy device"
devmanview /disable "Numeric data processor"
devmanview /disable "ACPI\PNP0C04\*" /use_wildcard
devmanview /disable "System Speaker"
devmanview /disable "ACPI\PNP0800\*" /use_wildcard
devmanview /disable "PCI Encryption/Decryption Controller"
devmanview /disable "PCI Memory Controller"
devmanview /disable "PCI standard RAM Controller"
devmanview /disable "System Timer"
devmanview /disable "ACPI\PNP0100\*" /use_wildcard
devmanview /disable "Fax"
devmanview /disable "Microsoft Print to PDF"
devmanview /disable "Microsoft XPS Document Writer"
devmanview /disable "Root Print Queue"

exit /b 0
