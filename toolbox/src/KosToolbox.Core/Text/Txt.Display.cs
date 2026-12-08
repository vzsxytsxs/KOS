namespace KosToolbox.Core.Text;

/// <summary>Texts for the Display page (EDID and custom resolutions).</summary>
public static partial class Txt
{
    public static string PageDisplay => L("Display", "Tela");
    public static string PageDisplaySubtitle => L("Monitor EDID: custom resolutions, refresh range (VRR) and HDMI audio.", "EDID do monitor: resoluções personalizadas, faixa de atualização (VRR) e áudio HDMI.");

    // ---------- monitor controls (DDC/CI) ----------
    public static string DdcTitle => L("Monitor controls (DDC/CI)", "Controles do monitor (DDC/CI)");
    public static string DdcBrightness => L("Brightness", "Brilho");
    public static string DdcContrast => L("Contrast", "Contraste");
    public static string DdcInput => L("Input source", "Fonte de entrada");
    public static string DdcRestore => L("Restore factory settings", "Restaurar configurações de fábrica");
    public static string DdcRestoreRow => L("Monitor's own menu", "Menu do próprio monitor");
    public static string DdcRestoreTip => L("Puts every setting of the monitor's own menu back to the factory defaults (brightness, contrast, color, overdrive…).", "Volta todas as configurações do menu do próprio monitor aos padrões de fábrica (brilho, contraste, cor, overdrive…).");
    public static string DdcInputTip => L("Switches the monitor to another input: if nothing is connected there, this screen goes dark until you switch back with the monitor's buttons.", "Muda o monitor para outra entrada: se nada estiver conectado nela, esta tela fica escura até você voltar com os botões do monitor.");
    public static string DdcReading => L("Reading the monitor over DDC/CI…", "Lendo o monitor por DDC/CI…");
    public static string DdcNotAvailable => L("This monitor doesn't answer DDC/CI. Turn DDC/CI on in the monitor's own menu; laptop panels and some adapters and docks don't pass it through.", "Este monitor não responde por DDC/CI. Ligue o DDC/CI no menu do próprio monitor; telas de notebook e alguns adaptadores e docks não o repassam.");
    public static string DdcNothingListed => L("The monitor answers DDC/CI but lists none of brightness, contrast, input source or factory reset.", "O monitor responde por DDC/CI, mas não lista brilho, contraste, fonte de entrada nem restauração de fábrica.");
    public static string DdcRestored => L("The monitor's settings were put back to the factory defaults.", "As configurações do monitor voltaram aos padrões de fábrica.");
    public static string DdcNotConfirmed => L("The monitor took the change but didn't report the new value back; check it on screen.", "O monitor aceitou a mudança, mas não informou o novo valor de volta; confira na tela.");
    public static string DdcInputNotConfirmed => L("The monitor reports another input than the one chosen.", "O monitor informa uma entrada diferente da escolhida.");
    public static string DdcWriteFailed(string message) => L($"The monitor didn't take the change: {message}", $"O monitor não aceitou a mudança: {message}");
    public static string DisplayNote => L("Like CRU: the changes are saved as an EDID override in the registry and only take effect after the display driver restarts or Windows restarts. A timing the monitor can't show leaves the screen black: wait 15 seconds without touching anything, or start Windows in Safe Mode and use Restore monitor EDID.", "Como no CRU: as mudanças são salvas como uma substituição do EDID no registro e só valem depois que o driver de vídeo ou o Windows reinicia. Um timing que o monitor não consegue mostrar deixa a tela preta: espere 15 segundos sem mexer em nada, ou inicie o Windows no Modo de Segurança e use Restaurar EDID do monitor.");

    // ---------- core ----------
    public static string EdidInvalid => L("This isn't a valid EDID.", "Este não é um EDID válido.");
    public static string EdidNoCta => L("This EDID has no CTA-861 extension block, where extra resolutions and HDMI audio are stored.", "Este EDID não tem bloco de extensão CTA-861, onde ficam as resoluções extras e o áudio HDMI.");
    public static string EdidNoSpace => L("There's no free space left in the extension block. Remove a resolution first.", "Não há mais espaço livre no bloco de extensão. Remova uma resolução primeiro.");
    public static string EdidBaseTimingFixed => L("The native resolution in the base block can't be removed.", "A resolução nativa do bloco base não pode ser removida.");
    public static string EdidRangeInvalid => L("Enter a minimum and maximum refresh from 1 to 510 Hz, minimum not above maximum.", "Digite uma atualização mínima e máxima de 1 a 510 Hz, com a mínima não acima da máxima.");
    public static string EdidNoRange => L("This EDID has no range limits descriptor to edit.", "Este EDID não tem descritor de limites de faixa para editar.");
    public static string EdidNoBaseSlot => L("The base block has no free descriptor. Delete one (or add the resolution to an extension block).", "O bloco base não tem descritor livre. Exclua um (ou adicione a resolução a um bloco de extensão).");
    public static string EdidCtaFull => L("There's no room left in this extension block. Remove a resolution or a data block first.", "Não há mais espaço neste bloco de extensão. Remova uma resolução ou um bloco de dados primeiro.");
    public static string EdidMaxBlocks(int max) => L($"An EDID override holds at most {max} extension blocks.", $"Uma substituição do EDID comporta no máximo {max} blocos de extensão.");
    /// <summary>"1 resolution", "3 resolutions".</summary>
    public static string Count(int n, string noun) => L($"{n} {noun}{(n == 1 ? "" : "s")}", $"{n} {NounPt(noun, n == 1)}");

    // The callers pass these English nouns (Edid, CtaBlock, Pages, DisplayPage); any other one keeps the English with an "s".
    static string NounPt(string noun, bool one) => noun switch
    {
        "resolution" => one ? "resolução" : "resoluções",
        "detailed resolution" => one ? "resolução detalhada" : "resoluções detalhadas",
        "data block" => one ? "bloco de dados" : "blocos de dados",
        "setting" => one ? "ajuste" : "ajustes",
        "slot" => one ? "vaga" : "vagas",
        _ => one ? noun : noun + "s",
    };

    // ---------- page ----------
    public static string Monitor => "Monitor";
    public static string ActiveMonitor => L("active", "ativo");
    public static string OverridePill => L("Override saved", "Substituição salva");
    public static string NoMonitors => L("No monitor EDID found in the registry.", "Nenhum EDID de monitor encontrado no registro.");
    public static string EdidSourceMonitor => L("Showing the monitor's own EDID.", "Mostrando o EDID do próprio monitor.");
    public static string EdidSourceOverride => L("Showing the saved EDID override (not the monitor's own EDID).", "Mostrando a substituição do EDID salva (não o EDID do próprio monitor).");
    public static string Resolutions => L("Resolutions", "Resoluções");
    public static string NativePill => L("Native", "Nativa");
    public static string AddResolution => L("Add resolution", "Adicionar resolução");
    public static string ColWidth => L("Width", "Largura");
    public static string ColHeight => L("Height", "Altura");
    public static string ColRefresh => L("Refresh (Hz)", "Atualização (Hz)");
    public static string TimingMode => "Timing";
    public static string TimingSameAsNative => L("Native timing, new refresh rate", "Timing nativo, nova taxa de atualização");
    public static string TimingCvtRb => L("CVT reduced blanking", "CVT com blanking reduzido");
    public static string RefreshRange => L("Refresh range (VRR)", "Faixa de atualização (VRR)");
    public static string SetRange => L("Set range", "Definir faixa");
    public static string MinHz => L("Minimum Hz", "Hz mínimo");
    public static string MaxHz => L("Maximum Hz", "Hz máximo");
    public static string NoRangeDescriptor => L("No range limits descriptor.", "Sem descritor de limites de faixa.");
    public static string HdmiAudio => L("HDMI audio", "Áudio HDMI");
    public static string EnableHdmiAudio => L("Enable HDMI audio", "Ativar áudio HDMI");
    public static string AudioOn => L("Basic audio is on.", "O áudio básico está ligado.");
    public static string AudioOff => L("Basic audio is off.", "O áudio básico está desligado.");
    public static string SaveOverride => L("Save override", "Salvar substituição");
    public static string RestoreMonitorEdid => L("Restore monitor EDID", "Restaurar EDID do monitor");
    public static string RestartDisplayDriver => L("Restart display driver", "Reiniciar driver de vídeo");
    public static string EdidInfo(string manufacturer, int product, string version, int year, int widthCm, int heightCm, int extensions) => L($"{manufacturer} {product:X4} · EDID {version} · {year} · {widthCm} × {heightCm} cm · {extensions} extension block{(extensions == 1 ? "" : "s")}", $"{manufacturer} {product:X4} · EDID {version} · {year} · {widthCm} × {heightCm} cm · {extensions} {(extensions == 1 ? "bloco" : "blocos")} de extensão");
    public static string TimingText(DetailedTimingInfo t) => $"{t.Width} × {t.Height} @ {t.Refresh:0.###} Hz · {t.PixelClockMhz:0.00} MHz · total {t.HTotal} × {t.VTotal}";
    public static string RangeText(int minV, int maxV, int maxPclk) => L($"{minV}–{maxV} Hz vertical · up to {maxPclk} MHz", $"{minV}–{maxV} Hz vertical · até {maxPclk} MHz");
    public static string EdidPending(int changes) => changes == 1 ? L("1 change not saved.", "1 mudança não salva.") : L($"{changes} changes not saved.", $"{changes} mudanças não salvas.");
    public static string EnterWholeNumber => L("Enter whole numbers.", "Digite números inteiros.");
    public static string EnterRefresh => L("Enter a refresh rate, for example 75 or 143.856.", "Digite uma taxa de atualização, por exemplo 75 ou 143.856.");
    public static string EdidNoNative => L("This EDID has no native timing to copy; use CVT reduced blanking.", "Este EDID não tem timing nativo para copiar; use CVT com blanking reduzido.");
    public static string EdidChangeAdded(string timing) => L($"Add {timing}", $"Adicionar {timing}");
    public static string EdidChangeRemoved(string timing) => L($"Remove {timing}", $"Remover {timing}");
    public static string EdidChangeRange(int min, int max) => L($"Refresh range {min}–{max} Hz", $"Faixa de atualização {min}–{max} Hz");
    public static string TimingTooFast(double mhz) => L($"That needs a {mhz:0.##} MHz pixel clock; an EDID timing can hold at most 655.35 MHz.", $"Isso exige um pixel clock de {mhz:0.##} MHz; um timing de EDID comporta no máximo 655.35 MHz.");

    public static string OverrideSaved => L("Override saved and verified. Restart the display driver (or Windows) to use it.", "Substituição salva e verificada. Reinicie o driver de vídeo (ou o Windows) para usá-la.");
    public static string OverrideRemoved => L("Override removed and verified. Restart the display driver (or Windows) to use the monitor's EDID.", "Substituição removida e verificada. Reinicie o driver de vídeo (ou o Windows) para usar o EDID do monitor.");
    public static string DisplayRestarted(bool reboot) => reboot ? L("Windows needs a restart to finish restarting the display driver.", "O Windows precisa reiniciar para terminar de reiniciar o driver de vídeo.") : L("Display driver restarted.", "Driver de vídeo reiniciado.");
    public static string DisplayReadFailed(string message) => L($"The monitors couldn't be read: {message}", $"Não foi possível ler os monitores: {message}");
}

/// <summary>Values of a timing for the texts (Txt doesn't reference the Display core).</summary>
public sealed record DetailedTimingInfo(int Width, int Height, double Refresh, double PixelClockMhz, int HTotal, int VTotal);
