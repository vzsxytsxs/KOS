namespace KosToolbox.Core.Text;

/// <summary>Texts for the Drivers page (driver store).</summary>
public static partial class Txt
{
    public static string PageDrivers => "Drivers";
    public static string PageDriversSubtitle => L("Third-party driver packages in the driver store.", "Pacotes de drivers de terceiros no repositório de drivers.");
    public static string DriversNote => L("The packages \"pnputil /enum-drivers\" lists (oemNN.inf), read directly from Windows. Drivers that come with Windows aren't listed. Deleting removes the package from the driver store; a device that uses it needs another driver afterwards.",
        "Os pacotes que o \"pnputil /enum-drivers\" lista (oemNN.inf), lidos direto do Windows. Drivers que vêm com o Windows não aparecem. Excluir remove o pacote do repositório de drivers; um dispositivo que o usa precisa de outro driver depois.");
    public static string ColProvider => L("Provider", "Provedor");
    public static string ColClassName => L("Class", "Classe");
    public static string ColDate => L("Date", "Data");
    public static string ColUsedBy => L("Used by", "Usado por");
    public static string OldVersionPill => L("Older version", "Versão antiga");
    public static string CheckOldVersions => L("Check older versions", "Marcar versões antigas");
    public static string CheckOlderWide => L("Check older by provider and class", "Marcar antigas por provedor e classe");
    public static string DeleteChecked => L("Delete checked", "Excluir marcados");
    public static string DriversChecked(int n) => n == 1 ? L("1 package checked", "1 pacote marcado") : L($"{n} packages checked", $"{n} pacotes marcados");
    public static string ExportSelected => L("Export…", "Exportar…");
    public static string ForceDelete => L("Force: delete even while a device uses it (pnputil /force); that device may lose its driver after a restart", "Forçar: excluir mesmo com um dispositivo usando (pnputil /force); esse dispositivo pode perder o driver depois de reiniciar");
    public static string DriversBarUninstall => L("Also removed from the devices that use them.", "Também removidos dos dispositivos que os usam.");
    public static string DriversBarForce => L("Forced: deleted even while a device uses them.", "Forçado: excluídos mesmo com um dispositivo usando.");
    public static string UninstallFromDevices => L("Also remove it from devices that use it (pnputil /uninstall)", "Remover também dos dispositivos que o usam (pnputil /uninstall)");
    public static string NotInUse => L("Not in use", "Não está em uso");
    public static string NoDrivers => L("No third-party driver packages found.", "Nenhum pacote de driver de terceiros encontrado.");
    public static string UsedBy(int count) => count == 1 ? L("1 device", "1 dispositivo") : L($"{count} devices", $"{count} dispositivos");
    public static string DriversCount(int shown, int total) => shown == total ? L($"{total} packages", $"{total} pacotes") : L($"{shown} of {total} packages", $"{shown} de {total} pacotes");
    public static string DriversNothingChecked => L("Check the packages to delete first.", "Marque primeiro os pacotes a excluir.");
    public static string DriverExportFolderInvalid => L("Choose an existing folder on a local drive.", "Escolha uma pasta existente numa unidade local.");
    public static string ExportDriverTitle => L("Export driver package", "Exportar pacote de driver");
    public static string DriversDeleted(int deleted, int total) => deleted == total ? L($"{deleted} packages deleted and verified.", $"{deleted} pacotes excluídos e verificados.")
        : L($"{deleted} of {total} packages deleted. The others are still in the driver store (in use, or Windows refused); see the log.", $"{deleted} de {total} pacotes excluídos. Os outros continuam no repositório de drivers (em uso, ou o Windows recusou); veja o log.");
    public static string DriverExported(string name, string folder) => L($"{name} exported to {folder}.", $"{name} exportado para {folder}.");
    public static string PnpUtilFailed(int code, string output) => L($"pnputil failed (exit code {code}). {output.Trim()}", $"O pnputil falhou (código de saída {code}). {output.Trim()}");
    public static string DriversReadFailed(string message) => L($"The driver store couldn't be read: {message}", $"Não foi possível ler o repositório de drivers: {message}");

    // ---------- video driver ----------
    public static string DisplayDriverTitle => L("Display driver", "Driver de vídeo");
    public static string RemoveDisplayDriver => L("Remove display driver…", "Remover driver de vídeo…");
    public static string InstallFromFolder => L("Install from folder…", "Instalar de uma pasta…");
    public static string AlsoRemoveAudio => L("Also remove this vendor's audio drivers (HDMI/DisplayPort audio)", "Remover também os drivers de áudio deste fabricante (áudio HDMI/DisplayPort)");
    public static string NoDisplayDriver => L("No third-party display driver is installed (Windows uses its basic driver).", "Nenhum driver de vídeo de terceiros está instalado (o Windows usa o driver básico dele).");
    public static string DisplayDownloadNote => L("NVIDIA: use the NVIDIA driver card below. AMD and Intel: download the driver from the vendor's site, extract it (AMD extracts to C:\\AMD when started) and use Install from folder to install only the display driver, without the control panel, telemetry and extra services.",
        "NVIDIA: use o cartão de driver NVIDIA abaixo. AMD e Intel: baixe o driver do site do fabricante, extraia (a AMD extrai para C:\\AMD ao iniciar) e use Instalar de uma pasta para instalar só o driver de vídeo, sem o painel de controle, a telemetria e os serviços extras.");
    public static string DisplayInfInvalid => L("Choose a folder that contains an extracted display driver (.inf of class Display).", "Escolha uma pasta que contenha um driver de vídeo extraído (.inf da classe Display).");
    public static string ChooseDriverFolder => L("Choose the extracted driver folder", "Escolha a pasta do driver extraído");
    public static string DownloadFrom(string vendor) => L($"{vendor} drivers", $"Drivers {vendor}");
    public static string DisplayDriverInfo(string provider, string version, string inf, int devices) => $"{provider} {version} · {inf} · {UsedBy(devices)}";
    public static string DisplayRemoved(int removed, int total) => removed == total
        ? L($"{removed} driver packages removed and verified. Restart Windows, then install a display driver.", $"{removed} pacotes de driver removidos e verificados. Reinicie o Windows e depois instale um driver de vídeo.")
        : L($"{removed} of {total} driver packages removed; the others are still in the driver store. See the log.", $"{removed} de {total} pacotes de driver removidos; os outros continuam no repositório de drivers. Veja o log.");
    public static string DisplayInstalled(string inf) => L($"{Path.GetFileName(inf)} installed and verified. Restart Windows if the screen or Device Manager asks for it.", $"{Path.GetFileName(inf)} instalado e verificado. Reinicie o Windows se a tela ou o Gerenciador de Dispositivos pedir.");
    public static string DisplayInstallNotConfirmed => L("pnputil finished, but no new display driver package appeared in the driver store.", "O pnputil terminou, mas nenhum pacote novo de driver de vídeo apareceu no repositório de drivers.");
    public static string DisplayDriverMoved => L("Installing and removing the display driver (NVIDIA driver download and install, and Display Driver Uninstaller) is on the GPU page, Driver tab.",
        "Instalar e remover o driver de vídeo (download e instalação do driver NVIDIA, e o Display Driver Uninstaller) fica na página GPU, aba Driver.");
    public static string OpenGpuDriver => L("Open GPU › Driver", "Abrir GPU › Driver");

    // ---------- GPU › Driver: NVIDIA driver ----------
    public static string GpuTabDriver => "Driver";
    public static string NvidiaDriverTitle => L("NVIDIA driver", "Driver NVIDIA");
    public static string GameReady => "Game Ready";
    public static string Studio => "Studio";
    public static string FindDrivers => L("Find drivers", "Procurar drivers");
    public static string FindAllDrivers => L("All versions", "Todas as versões");
    public static string FindAllDriversTip => L("Every driver NVIDIA lists for this card, old versions included (Find drivers shows the newest 25). NVIDIA's server answers slowly: it takes a minute or two.",
        "Todos os drivers que a NVIDIA lista para esta placa, inclusive versões antigas (Procurar drivers mostra os 25 mais novos). O servidor da NVIDIA responde devagar: leva um ou dois minutos.");
    public static string DownloadDriver => L("Download", "Baixar");
    public static string UseDownloadedFile => L("Use a downloaded file…", "Usar um arquivo baixado…");
    public static string ChooseNvidiaPackage => L("Choose the NVIDIA driver package (.exe)", "Escolha o pacote do driver NVIDIA (.exe)");
    public static string NvidiaComponentsTitle => L("Components", "Componentes");
    public static string NvidiaComponentsNote => L("Display driver and NVI2 are always installed. Everything else is optional.", "O driver de vídeo e o NVI2 sempre são instalados. Todo o resto é opcional.");
    public static string NvidiaAfterInstallTitle => L("After installing", "Depois de instalar");
    public static string CleanInstall => L("Clean install (removes the previous driver's settings and profiles)", "Instalação limpa (remove as configurações e os perfis do driver anterior)");
    public static string InstallDriver => L("Install", "Instalar");
    public static string NvidiaNoGpu => L("No NVIDIA GPU was found.", "Nenhuma GPU NVIDIA foi encontrada.");
    public static string NvidiaNoReleases => L("NVIDIA returned no driver for this GPU.", "A NVIDIA não retornou nenhum driver para esta GPU.");
    public static string NvidiaByDeviceNote => L("The GPU's name didn't match NVIDIA's product list (no driver installed?): found by its PCI id, so only the newest driver is offered (the PCI id database couldn't name the card either).",
        "O nome da GPU não correspondeu à lista de produtos da NVIDIA (nenhum driver instalado?): encontrada pelo id PCI, então só o driver mais novo é oferecido (o banco de ids PCI também não conseguiu identificar a placa).");
    public static string NvidiaNotPackage => L("That file isn't an NVIDIA driver package (it has no Display.Driver and NVI2 folders).", "Esse arquivo não é um pacote de driver NVIDIA (não tem as pastas Display.Driver e NVI2).");
    public static string SevenZipMissing => L("7-Zip wasn't found (C:\\Program Files\\7-Zip, or the copy in the KOS tools folder): it's needed to read the driver package.", "O 7-Zip não foi encontrado (C:\\Program Files\\7-Zip, ou a cópia na pasta de ferramentas do KOS): ele é necessário para ler o pacote do driver.");
    public static string NvidiaInstallNote => L("The install takes a few minutes; the screen goes black and comes back while the driver changes. Restart Windows when it finishes.", "A instalação leva alguns minutos; a tela fica preta e volta enquanto o driver muda. Reinicie o Windows quando terminar.");
    public static string NvidiaReadingAll => L("Reading every driver NVIDIA lists for this card… this takes a minute or two.", "Lendo todos os drivers que a NVIDIA lista para esta placa… isso leva um ou dois minutos.");
    public static string NvidiaReleasesFound(int count, string gpu) => count == 1 ? L($"1 driver for {gpu}.", $"1 driver para {gpu}.") : L($"{count} drivers for {gpu}.", $"{count} drivers para {gpu}.");
    public static string NvidiaReleaseLabel(string version, DateTime? date, string? size) =>
        version + (date is { } d ? $" · {d:d}" : "") + (string.IsNullOrEmpty(size) ? "" : $" · {size}");
    // ---------- Bluetooth adapter driver (Tweaks › Connectivity › Wireless) ----------
    public static string BluetoothDriverName => L("Bluetooth adapter driver", "Driver do adaptador Bluetooth");
    public static string BluetoothDriverButton => L("Find and install", "Procurar e instalar");
    public static string BluetoothDriverDescription => L("For a USB Bluetooth dongle that Windows runs with its generic driver (\"Generic Bluetooth Adapter\"): looks up the dongle's own driver in the Microsoft Update Catalog by its hardware id, downloads it (checked against the catalog's SHA-256 and Microsoft's signature) and installs it for that dongle only. Chips like the Realtek RTL8761 need it to load their firmware: without it the radio is on and finds no devices. KOS leaves Windows Update's driver updates off, so this driver never arrives by itself.",
        "Para um adaptador Bluetooth USB que o Windows roda com o driver genérico (\"Generic Bluetooth Adapter\"): procura o driver próprio do adaptador no Catálogo do Microsoft Update pelo id de hardware, baixa (conferido com o SHA-256 do catálogo e a assinatura da Microsoft) e instala só para esse adaptador. Chips como o Realtek RTL8761 precisam dele para carregar o firmware: sem ele o rádio fica ligado e não encontra dispositivos. O KOS deixa as atualizações de driver do Windows Update desligadas, então este driver nunca chega sozinho.");
    public static string BluetoothDriverNone => L("No USB Bluetooth adapter is using the generic Windows driver, so there is nothing to install.", "Nenhum adaptador Bluetooth USB está usando o driver genérico do Windows, então não há nada a instalar.");
    public static string BluetoothDriverBadFile => L("The downloaded driver package didn't match the catalog's checksum or Microsoft's signature; it was deleted.", "O pacote de driver baixado não correspondeu ao checksum do catálogo ou à assinatura da Microsoft; ele foi excluído.");
    public static string BluetoothDriverNotConfirmed => L("The driver was installed, but the adapter still shows the generic driver. Unplug the adapter and plug it back in, or restart Windows.", "O driver foi instalado, mas o adaptador ainda mostra o driver genérico. Desconecte o adaptador e conecte de novo, ou reinicie o Windows.");
    public static string BluetoothDriverBadUrl(string url) => L($"Not a Microsoft download link: {url}", $"Não é um link de download da Microsoft: {url}");
    public static string BluetoothDriverNotInCatalog(string id) => L($"The Microsoft Update Catalog has no driver for {id}.", $"O Catálogo do Microsoft Update não tem driver para {id}.");
    public static string BluetoothDriverNoInf(string id) => L($"The package has no Bluetooth driver for {id}.", $"O pacote não tem driver Bluetooth para {id}.");
    public static string BluetoothDriverInstalled(string model, string version) => L($"{(model.Length > 0 ? model : "Bluetooth driver")} {version} installed. The adapter now has its own driver.", $"{(model.Length > 0 ? model : "Driver Bluetooth")} {version} instalado. O adaptador agora tem o próprio driver.");
    public static string NvidiaBadUrl(string url) => L($"Not an NVIDIA download link: {url}", $"Não é um link de download da NVIDIA: {url}");
    public static string NvidiaNotSigned(string file) => L($"{file} isn't signed by NVIDIA Corporation; it wasn't used.", $"{file} não é assinado pela NVIDIA Corporation; não foi usado.");
    public static string SevenZipFailed(int code, string output) => L($"7-Zip failed (exit code {code}). {output.Trim()}", $"O 7-Zip falhou (código de saída {code}). {output.Trim()}");
    public static string NvidiaPackageReady(string file, int components) => L($"{file}: {components} components.", $"{file}: {components} componentes.");
    public static string NvidiaDownloading(long received, long? total) => total is > 0 ? L($"Downloading… {Size(received)} of {Size(total.Value)}", $"Baixando… {Size(received)} de {Size(total.Value)}") : L($"Downloading… {Size(received)}", $"Baixando… {Size(received)}");
    /// <summary>The install's current step for the progress bar, with the time since Install was clicked.</summary>
    public static string NvidiaInstallStep(string? step, double? percent, TimeSpan elapsed) => (step switch
    {
        Drivers.NvidiaDriver.StepExtract => percent is { } p ? L($"Extracting the chosen components… {p:F0}%", $"Extraindo os componentes escolhidos… {p:F0}%") : L("Extracting the chosen components…", "Extraindo os componentes escolhidos…"),
        Drivers.NvidiaDriver.StepSetup => L("NVIDIA setup is installing the driver; the screen may go black for a moment…", "O instalador da NVIDIA está instalando o driver; a tela pode ficar preta por um momento…"),
        Drivers.NvidiaDriver.StepTweaks => L("Applying the chosen tweaks…", "Aplicando os ajustes escolhidos…"),
        _ => L("Copying and checking the package…", "Copiando e verificando o pacote…"),
    }) + $" · {(int)elapsed.TotalMinutes}:{elapsed.Seconds:00}";
    public static string NvidiaInstalled(string version) => L($"NVIDIA driver {version} installed and verified. Restart Windows to finish.", $"Driver NVIDIA {version} instalado e verificado. Reinicie o Windows para terminar.");
    public static string NvidiaInstallNotConfirmed(string expected, string? found) => L($"The installer finished, but the installed driver is {found ?? "not an NVIDIA driver"} instead of {expected}. See the log (setup.exe's exit code).",
        $"O instalador terminou, mas o driver instalado é {found ?? "um driver que não é da NVIDIA"} em vez de {expected}. Veja o log (o código de saída do setup.exe).");

    // ---------- GPU › Driver: Display Driver Uninstaller ----------
    public static string DduTitle => L("Advanced uninstall (Display Driver Uninstaller)", "Desinstalação avançada (Display Driver Uninstaller)");
    public static string DduNote => L("Removes the driver with its services, folders, registry leftovers and devices, then restarts Windows. Save your work first.", "Remove o driver com os serviços, pastas, restos no registro e dispositivos dele, e depois reinicia o Windows. Salve seu trabalho antes.");
    public static string DduSafeModeNote => L("Safe Mode is the most thorough. In Safe Mode, sign in as an administrator with the account password (the Windows Hello PIN may not work there); if you can't, restart: Windows starts normally again.",
        "O Modo de Segurança é o mais completo. No Modo de Segurança, entre como administrador com a senha da conta (o PIN do Windows Hello pode não funcionar lá); se não conseguir, reinicie: o Windows inicia normalmente de novo.");
    public static string DduVendor => L("Vendor", "Fabricante");
    public static string RemoveDriverGroup => L("Remove the driver", "Remover o driver");
    public static string DduOptionsTitle => L("Also remove", "Remover também");
    public static string DduRunNow => L("Clean and restart", "Limpar e reiniciar");
    public static string DduRunSafeMode => L("Restart in Safe Mode and clean", "Reiniciar no Modo de Segurança e limpar");
    public static string DduStarted => L("Display Driver Uninstaller is removing the driver; Windows restarts when it finishes.", "O Display Driver Uninstaller está removendo o driver; o Windows reinicia quando terminar.");
    public static string DduScheduled => L("Restarting into Safe Mode: Display Driver Uninstaller runs there and Windows restarts back to normal mode.", "Reiniciando no Modo de Segurança: o Display Driver Uninstaller roda lá e o Windows reinicia de volta no modo normal.");
    public static string DduMissing(string path) => L($"Display Driver Uninstaller wasn't found ({path}). It comes in the KOS tools folder.", $"O Display Driver Uninstaller não foi encontrado ({path}). Ele vem na pasta de ferramentas do KOS.");
    public static string BcdeditFailed(int code, string output) => L($"bcdedit couldn't set up the Safe Mode boot (exit code {code}); nothing was changed. {output.Trim()}", $"O bcdedit não conseguiu configurar o boot no Modo de Segurança (código de saída {code}); nada foi mudado. {output.Trim()}");
    public static string RestartFailed(int code, string output) => L($"The restart failed (exit code {code}); the Safe Mode boot was undone and nothing was removed. {output.Trim()}", $"O reinício falhou (código de saída {code}); o boot no Modo de Segurança foi desfeito e nada foi removido. {output.Trim()}");
}
