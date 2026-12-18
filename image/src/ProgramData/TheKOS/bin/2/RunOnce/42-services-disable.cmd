:: KOS post-setup module 42-services-disable (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "42-services-disable"

echo [K?] Applying TheKOS Services
%SystemRoot%\superUser64.exe /ws Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Class\{4d36e96c-e325-11ce-bfc1-08002be10318}" /v "UpperFilters" /t REG_MULTI_SZ /d "" /f
%SystemRoot%\superUser64.exe /ws Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Class\{6bdd1fc6-810f-11d0-bec7-08002be2092f}" /v "UpperFilters" /t REG_MULTI_SZ /d "" /f
%SystemRoot%\superUser64.exe /ws Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Class\{ca3e7ab9-b4c3-4ae6-8251-579ef933890f}" /v "UpperFilters" /t REG_MULTI_SZ /d "" /f
%SystemRoot%\superUser64.exe /ws Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Class\{4d36e967-e325-11ce-bfc1-08002be10318}" /v "LowerFilters" /t REG_MULTI_SZ /d "" /f
%SystemRoot%\superUser64.exe /ws Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Class\{71a27cdd-812a-11d0-bec7-08002be2092f}" /v "LowerFilters" /t REG_MULTI_SZ /d "" /f
%SystemRoot%\superUser64.exe /ws Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Class\{71a27cdd-812a-11d0-bec7-08002be2092f}" /v "UpperFilters" /t REG_MULTI_SZ /d "" /f
%SystemRoot%\superUser64.exe /ws reg.exe delete  "HKLM\SYSTEM\ControlSet001\Control\Class\{36FC9E60-C465-11CF-8056-444553540000}"               /v "LowerFilters" /f
%SystemRoot%\superUser64.exe /ws reg.exe delete  "HKLM\SYSTEM\ControlSet001\Control\Class\{36FC9E60-C465-11CF-8056-444553540000}"               /v "UpperFilters" /f 
%SystemRoot%\superUser64.exe /ws Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\Dhcp"                                        /v "DependOnService" /t REG_MULTI_SZ /d "NSI\0Afd" /f
%SystemRoot%\superUser64.exe /ws Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\Dnscache"                                    /v "DependOnService" /t REG_MULTI_SZ /d "nsi" /f
Reg add "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SoftwareProtectionPlatform"                                            /v "InactivityShutdownDelay" /t REG_DWORD /d "4294967295" /f
:: No comments inside the list below: in the for, each word of a :: line becomes a disabled service.
:: Notes: dispbrokerdesktopsvc is left out (with 4 the display configuration is not saved); CLFS too (the Common Log File
:: System under registry and file transactions: without it every DISM/CBS change fails with 0x80071A91, ERROR_RM_NOT_ACTIVE,
:: so optional features, Hyper-V, updates and repairs stop working); wuauserv, bits, dosvc, UsoSvc and
:: WaaSMedicSvc = Windows Update (dosvc breaks the Store); whesvc = Windows
:: Health and Optimized Experiences; WSAIFabricSvc = Windows AI Fabric, the AI runtime (the AIFabric package goes in prepareiso).
:: Left at the Windows default on purpose (turning them off gains nothing and breaks something): FontCache (fonts load slower),
:: EventSystem (COM+ and MSI installers), VaultSvc (saved sign-ins), cdrom and vdrvroot (mounting ISOs), PEAUTH (DRM video),
:: DsmSvc (setup of new devices), defragsvc (SSD retrim), acpiex (ACPI devices on laptops), Tcpip6 (IPv6 is turned off with
:: DisabledComponents instead), CDPSvc and wlidsvc (Microsoft account sign-in: GDID tracking is on). The toolbox has options for them.
for %%z in (
      autotimesvc
      W32Time
      DsSvc
      icssvc
      IKEEXT
      PcaSvc
      ShellHWDetection
      tzautoupdate
      OneSyncSvc
      Beep
      acpipagr
      acpipmi
      acpitime
      cnghwassist
      GpuEnergyDrv
      Telemetry
      VerifierExt
      MsLldp
      lltdio
      NdisVirtualBus
      NDU
      BcastDVRUserService
      rdyboost
      rdpbus
      umbus
      CompositeBus
      rspndr
      NdisCap
      NetBIOS
      NetBT
      spaceport
      bowser
      WarpJITSvc
      Wecsvc
      dmwappushservice
      GraphicsPerfSvc
      WMPNetworkSvc
      TermService
      UmRdpService
      PimIndexMaintenanceSvc
      UserDataSvc
      3ware
      arcsas
      buttonconverter
      circlass
      Dfsc
      ErrDev
      mrxsmb
      mrxsmb20
      QWAVEdrv
      srv
      SiSRaid2
      SiSRaid4
      tcpipreg
      vsmraid
      VSTXRAID
      wcnfs
      WindowsTrustedRTProxy
      SstpSvc
      SSDPSRV
      SmsRouter
      CldFlt
      iphlpsvc
      IpxlatCfgSvc
      NetTcpPortSharing
      KtmRm
      LanmanWorkstation
      LanmanServer
      lmhosts
      MSDTC
      QWAVE
      RmSvc
      storflt
      RDPDR
      hvservice
      HvHost     
      dam
      lfsvc
      printworkflowusersvc
      PhoneSvc
      SharedAccess
      SysMain
      spooler
      Themes
      TapiSrv
      UnistoreSvc
      WSearch
      WPDBusEnum
      lltdsvc
      gencounter
      scardsvr
      scdeviceenum
      scpolicysvc
      DPS
      DusmSvc
      wisvc
      Trkwks
      wuauserv
      bits
      dosvc
      UsoSvc
      WaaSMedicSvc
      whesvc
      WSAIFabricSvc
) do (
    %SystemRoot%\superUser64.exe /ws Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\%%z" /v "Start" /t REG_DWORD /d "4" /f
)
:: Same, for services that not every build has (only where they exist, so no empty service key is created). They match
:: the toolbox defaults: DiagTrack = FiveM services; SessionEnv = Remote Desktop; cbdhsvc = Clipboard history (history off,
:: notifications kept); diagsvc, WdiServiceHost, WdiSystemHost = System usage and diagnostics; RasMan, RasAuto, PolicyAgent,
:: RASSSTP = VPN services; StiSvc and the Print* services, usbprint = Printing.
for %%z in (DiagTrack SessionEnv cbdhsvc diagsvc WdiServiceHost WdiSystemHost RasMan RasAuto PolicyAgent RASSSTP StiSvc PrintNotify usbprint PrintScanBrokerService PrintDeviceConfigurationService) do (
    reg query "HKLM\SYSTEM\CurrentControlSet\Services\%%z" >nul 2>&1 && %SystemRoot%\superUser64.exe /ws Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\%%z" /v "Start" /t REG_DWORD /d "4" /f
)
:: DiagTrack still runs in this first session (the start type above applies from the next boot), and it writes its logger's Start back
:: to 1 when it stops (seen in a test VM): stop it now, then turn the logger off, as TheKOS_reg.reg does.
powershell -NoProfile -Command "Stop-Service DiagTrack -Force -ErrorAction SilentlyContinue" >nul 2>&1
reg add "HKLM\SYSTEM\CurrentControlSet\Control\WMI\Autologger\Diagtrack-Listener" /v "Start" /t REG_DWORD /d "0" /f >nul 2>&1
:: Services nothing in KOS uses (only where they exist): UCPD = User Choice Protection Driver, which blocks programs from
:: setting the default browser and PDF reader (its "UCPD velocity" task turns it back on); MapsBroker = offline maps; kdnic =
:: kernel debugging network adapter; storqosflt = storage QoS filter (Hyper-V/server); fhsvc = File History;
:: CloudBackupRestoreSvc, CloudIdSvc = cloud backup and work-account identity; McpManagementService = cloud printing;
:: WPCMonSvc = parental controls; semgrsvc = payments and NFC; diagnosticshub = Visual Studio diagnostics collector;
:: MicrosoftEdgeElevationService = Edge; TsUsbFlt, tsusbhub = Remote Desktop USB redirection (its package is removed from the image).
for %%z in (TsUsbFlt tsusbhub UCPD MapsBroker kdnic storqosflt fhsvc CloudBackupRestoreSvc CloudIdSvc McpManagementService WPCMonSvc semgrsvc diagnosticshub.standardcollector.service MicrosoftEdgeElevationService) do (
    reg query "HKLM\SYSTEM\CurrentControlSet\Services\%%z" >nul 2>&1 && %SystemRoot%\superUser64.exe /ws Reg.exe add "HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\%%z" /v "Start" /t REG_DWORD /d "4" /f
)
%SystemRoot%\superUser64.exe /ws "schtasks.exe" /change /disable /TN "\Microsoft\Windows\AppxDeploymentClient\UCPD velocity" >nul 2>&1
cls

exit /b 0
