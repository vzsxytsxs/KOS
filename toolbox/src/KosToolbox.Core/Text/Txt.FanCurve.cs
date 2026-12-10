namespace KosToolbox.Core.Text;

/// <summary>Texts for the GPU page's fan curve.</summary>
public static partial class Txt
{
    public static string FanCurveTitle => L("Fan curve", "Curva da ventoinha");
    public static string FanCurveNote => L("The fan follows the GPU temperature using the points below, instead of a fixed speed or the card's own automatic curve. You set it up here; KOS Engine (in the tray) runs it, so the toolbox can be closed. It checks the temperature every second; turning it off, exiting KOS Engine or any read error puts the fan back to automatic. If the engine is ended abnormally (for example from Task Manager), the fan keeps its last speed until the driver restarts. Close MSI Afterburner's fan control first, or the two fight over the fan.", "A ventoinha segue a temperatura da GPU pelos pontos abaixo, em vez de uma velocidade fixa ou da curva automática da própria placa. Você configura aqui; o KOS Engine (na bandeja) a executa, então o Toolbox pode ser fechado. Ele confere a temperatura a cada segundo; desligar a curva, sair do KOS Engine ou qualquer erro de leitura devolve a ventoinha ao automático. Se o KOS Engine for encerrado de forma anormal (por exemplo pelo Gerenciador de Tarefas), a ventoinha mantém a última velocidade até o driver reiniciar. Feche antes o controle de ventoinha do MSI Afterburner, senão os dois brigam pela ventoinha.");
    public static string FanCurveTemp => L("Temperature (°C)", "Temperatura (°C)");
    public static string FanCurvePercent => L("Fan (%)", "Ventoinha (%)");
    public static string FanCurveHysteresis => L("Hysteresis (°C)", "Histerese (°C)");
    public static string FanCurveHysteresisHint => L("The speed only drops after the temperature falls this much below where it rose.", "A velocidade só cai depois que a temperatura desce isso abaixo de onde subiu.");
    public static string AddPoint => L("Add point", "Adicionar ponto");
    public static string RemovePoint => L("Remove point", "Remover ponto");
    public static string FanCurveStopped => L("The curve isn't running.", "A curva não está rodando.");
    public static string FanCurveStarting => L("Sent to KOS Engine; starting…", "Enviada ao KOS Engine; iniciando…");
    public static string FanCurveWaitingGovernor => L("KOS Engine isn't running: open it (it stays in the tray) and the curve starts by itself.", "O KOS Engine não está rodando: abra-o (ele fica na bandeja) e a curva começa sozinha.");
    public static string FanCurveGovernorNotice => L("The fan curve is applied by KOS Engine, which runs in the tray. You can close the toolbox, but KOS Engine has to stay open: exiting it from the tray puts the fan back to automatic.\n\nTo keep the curve after restarting Windows, turn on Start with Windows in KOS Governor › Settings.", "A curva da ventoinha é aplicada pelo KOS Engine, que roda na bandeja. Dá para fechar o Toolbox, mas o KOS Engine precisa ficar aberto: sair dele pela bandeja devolve a ventoinha ao automático.\n\nPara manter a curva depois de reiniciar o Windows, ligue Iniciar com o Windows em KOS Governor › Configurações.");
    public static string FanCurveRunning(int? temp, int? percent) => L($"Running in KOS Engine · {temp?.ToString() ?? "…"} °C → {percent?.ToString() ?? "…"} %", $"Rodando no KOS Engine · {temp?.ToString() ?? "…"} °C → {percent?.ToString() ?? "…"} %");
    public static string FanCurveStoppedWithError(string error) => L($"The curve stopped and the fan went back to automatic: {error}", $"A curva parou e a ventoinha voltou ao automático: {error}");
    public static string FanCurveNeedsAdmin => L("The fan curve needs the toolbox running as administrator (Settings › Restart as administrator).", "A curva da ventoinha precisa do Toolbox rodando como administrador (Configurações › Reiniciar como administrador).");
    public static string FanCurveNoTemperature => L("The GPU temperature couldn't be read.", "Não foi possível ler a temperatura da GPU.");
    public static string FanCurveTempRange => L("Temperatures go from 0 to 110 °C.", "As temperaturas vão de 0 a 110 °C.");
    public static string FanCurveTempOrder => L("Each point needs a higher temperature than the one before.", "Cada ponto precisa de uma temperatura maior que a do anterior.");
    public static string FanCurvePercentOrder => L("The fan speed can't go down as the temperature goes up.", "A velocidade da ventoinha não pode cair enquanto a temperatura sobe.");
    public static string FanCurveHysteresisRange => L("Hysteresis goes from 0 to 15 °C.", "A histerese vai de 0 a 15 °C.");
    public static string FanCurveEnterNumbers => L("Enter whole numbers for temperature and fan speed.", "Digite números inteiros para a temperatura e a velocidade da ventoinha.");
    public static string FanCurvePointCount(int max) => L($"Use from 2 to {max} points.", $"Use de 2 a {max} pontos.");
    public static string FanCurvePercentRange(uint min, uint max) => L($"Fan speeds go from {min} to {max} % on this card.", $"As velocidades da ventoinha vão de {min} a {max} % nesta placa.");
    public static string FanCurveUnsafe(int percent, int temp) => L($"For safety, the curve must reach at least {percent} % at or below {temp} °C.", $"Por segurança, a curva precisa chegar a pelo menos {percent} % em {temp} °C ou abaixo.");
}
