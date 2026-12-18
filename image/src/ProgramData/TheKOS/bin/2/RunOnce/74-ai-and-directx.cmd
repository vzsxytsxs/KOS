:: KOS post-setup module 74-ai-and-directx (called by Windows\RunOnce.cmd, same process: every KOS_* variable is shared).
:: The helpers :KOSLog and :KOSResult are RunOnce.cmd itself, called with: call "%KOS_LIB%" --lib :KOSLog "event" "status" "native code" "detail" "kos code"
call "%KOS_LIB%" --lib :KOSLog "module" "START" "0" "74-ai-and-directx"

:: new/catto
echo [K?] Background App Diagnostic Log
powershell -NoProfile Disable-AppBackgroundTaskDiagnosticLog >NUL 2>&1

echo [K?] Copilot 
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsAI"                                                 /v "DisableAIDataAnalysis" /t "REG_DWORD" /d 1 /f >NUL 2>&1
reg add "HKCU\Software\Microsoft\Windows\Shell\ClickToDo"                                                    /v "DisableClickToDo" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\systemAIModels" /v "Value" /t REG_SZ /d "Deny" /f >NUL 2>&1

echo [K?] AI Features 
reg add "HKLM\System\ControlSet001\Control\FeatureManagement\Overrides\8\1546588812" /v "EnabledState" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\System\ControlSet001\Control\FeatureManagement\Overrides\8\1646260367" /v "EnabledState" /t REG_DWORD /d "2" /f >NUL 2>&1
reg add "HKLM\System\ControlSet001\Control\FeatureManagement\Overrides\8\1853569164" /v "EnabledState" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\System\ControlSet001\Control\FeatureManagement\Overrides\8\203105932"  /v "EnabledState" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\System\ControlSet001\Control\FeatureManagement\Overrides\8\2381287564" /v "EnabledState" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\System\ControlSet001\Control\FeatureManagement\Overrides\8\3189581453" /v "EnabledState" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\System\ControlSet001\Control\FeatureManagement\Overrides\8\3389499533" /v "EnabledState" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\System\ControlSet001\Control\FeatureManagement\Overrides\8\3552646797" /v "EnabledState" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\System\ControlSet001\Control\FeatureManagement\Overrides\8\4027803789" /v "EnabledState" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\System\ControlSet001\Control\FeatureManagement\Overrides\8\4098520719" /v "EnabledState" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\System\ControlSet001\Control\FeatureManagement\Overrides\8\450471565" /v "EnabledState" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\System\ControlSet001\Control\FeatureManagement\Overrides\8\929719951" /v "EnabledState" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\Software\Policies\Microsoft\Windows\WindowsAI" /v "DisableAgentConnectors" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\Software\Policies\Microsoft\Windows\WindowsAI" /v "DisableAgentWorkspaces" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\Software\Policies\Microsoft\Windows\WindowsAI" /v "TurnOffSavingSnapshots" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\Software\Policies\Microsoft\Windows\WindowsAI" /v "DisableRemoteAgentConnectors" /t REG_DWORD /d "1" /f >NUL 2>&1
:: 26H2: Settings agent, Recall (2 = not even installed), Click to Do and the new name of the connectors policy
reg add "HKLM\Software\Policies\Microsoft\Windows\WindowsAI" /v "DisableSettingsAgent" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\Software\Policies\Microsoft\Windows\WindowsAI" /v "AllowRecallEnablement" /t REG_DWORD /d "0" /f >NUL 2>&1
reg add "HKLM\Software\Policies\Microsoft\Windows\WindowsAI" /v "DisableClickToDo" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\Software\Policies\Microsoft\Windows\WindowsAI" /v "ConfigureAgentConnectors" /t REG_DWORD /d "2" /f >NUL 2>&1
reg add "HKLM\Software\Microsoft\Windows\Shell\Copilot" /v "CopilotDisabledReason" /t REG_SZ /d "FeatureIsDisabled" /f >NUL 2>&1
reg add "HKLM\Software\Microsoft\Windows\Shell\Copilot" /v "IsCopilotAvailable" /t REG_DWORD /d "0" /f >NUL 2>&1
reg add "HKLM\Software\Microsoft\Windows\Shell\Copilot\BingChat" /v "IsUserEligible" /t REG_DWORD /d "0" /f >NUL 2>&1
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\SettingSync\WindowsSettingHandlers" /v "A9HomeContentEnabled" /t REG_DWORD /d "0" /f >NUL 2>&1
reg add "HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Paint" /v "DisableImageCreator" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Paint" /v "DisableCocreator" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Paint" /v "DisableRemoveBackground" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Paint" /v "DisableGenerativeFill" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Paint" /v "DisableGenerativeErase" /t REG_DWORD /d "1" /f >NUL 2>&1
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\CPSS\Store\InkingAndTypingPersonalization" /v "Value" /t REG_DWORD /d "0" /f >NUL 2>&1
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" /v "TaskbarCompanion" /t REG_DWORD /d "0" /f >NUL 2>&1
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" /v "ShowCopilotButton" /t REG_DWORD /d "0" /f >NUL 2>&1
reg add "HKLM\Software\Microsoft\Windows\CurrentVersion\Notifications\Settings" /v "AutoOpenCopilotLargeScreens" /t REG_DWORD /d "0" /f >NUL 2>&1
reg add "HKLM\Software\Microsoft\WindowsRuntime\ActivatableClassId\Microsoft.Xbox.GamingAI.Companion.Host.GamingCompanionHostOptions" /v "Server" /t REG_SZ /d " " /f >NUL 2>&1
reg add "HKLM\Software\Microsoft\WindowsRuntime\ActivatableClassId\Microsoft.Xbox.GamingAI.Companion.Host.GamingCompanionHostOptions" /v "ActivationType" /t REG_DWORD /d "0" /f >NUL 2>&1
reg add "HKLM\Software\Policies\Microsoft\Windows\AppPrivacy" /v "LetAppsAccessGenerativeAI" /t REG_DWORD /d "2" /f >NUL 2>&1
reg add "HKLM\Software\Policies\Microsoft\Windows\AppPrivacy" /v "LetAppsAccessSystemAIModels" /t REG_DWORD /d "2" /f >NUL 2>&1
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone\Microsoft.Copilot_8wekyb3d8bbwe" /v "Value" /t REG_SZ /d "Deny" /f >NUL 2>&1

echo [K?] DirectX Global Settings
reg add "HKCU\Software\Microsoft\DirectX\UserGpuPreferences" /v "DirectXUserGlobalSettings" /t REG_SZ /d "VRROptimizeEnable=0;SwapEffectUpgradeEnable=1;" /f >NUL 2>&1

exit /b 0
