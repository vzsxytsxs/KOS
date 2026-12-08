using KosToolbox.Core.Latency;

namespace KosToolbox.Core.Text;

/// <summary>Texts for Latency › Controller (sticks, triggers, buttons and report rate of a game controller).</summary>
public static partial class Txt
{
    public static string PadNote => L("Tests a game controller, reading only: nothing is sent to it. Rest measures the sticks left alone for 3 seconds (drift, and the dead zone that hides it). Test records until you stop it: turn each stick slowly round its edge a few times, press each trigger all the way and let it go, press every button, and keep a stick moving for the report rate (Xbox and most other pads only send a report when something changes). Xbox controllers are read through XInput, which keeps one processor core busy while it records.",
        "Testa um controle, só lendo: nada é enviado a ele. Repouso mede os analógicos soltos por 3 segundos (o drift e a zona morta que o esconde). Testar grava até você parar: gire cada analógico devagar pela borda algumas vezes, aperte cada gatilho até o fim e solte, aperte todos os botões e mantenha um analógico em movimento para a taxa de relatórios (o controle do Xbox e a maioria dos outros só enviam um relatório quando algo muda). Controles do Xbox são lidos pelo XInput, que deixa um núcleo do processador ocupado enquanto grava.");
    public static string PadDeviceLabel => L("Controller", "Controle");
    public static string PadRefresh => L("Refresh", "Atualizar");
    public static string PadRest => L("Rest (3 s)", "Repouso (3 s)");
    public static string PadTest => L("Test", "Testar");
    public static string PadStop => L("Stop", "Parar");
    public static string PadRestTitle => L("Sticks at rest", "Analógicos em repouso");
    public static string PadTestTitle => L("Results", "Resultados");
    public static string PadPathTitle => L("Stick paths (left and right)", "Trajetos dos analógicos (esquerdo e direito)");
    public static string PadNone => L("No controller found. Connect one (USB or Bluetooth) and press Refresh.", "Nenhum controle encontrado. Conecte um (USB ou Bluetooth) e clique em Atualizar.");
    public static string PadIdle => L("Choose Rest or Test.", "Escolha Repouso ou Testar.");
    public static string PadResting => L("Leave the controller alone: measuring the sticks at rest…", "Não mexa no controle: medindo os analógicos em repouso…");
    public static string PadTesting => L("Recording: turn both sticks round their edge, press the triggers all the way and every button, then press Stop.", "Gravando: gire os dois analógicos pela borda, aperte os gatilhos até o fim e todos os botões, depois clique em Parar.");
    public static string PadNothing => L("Nothing arrived from the controller. Is it still connected? Some Bluetooth pads only report after a button is pressed.", "Nada chegou do controle. Ele ainda está conectado? Alguns controles Bluetooth só enviam relatórios depois que um botão é apertado.");
    public static string PadLeftStick => L("Left stick", "Analógico esquerdo");
    public static string PadRightStick => L("Right stick", "Analógico direito");
    public static string PadLeftTrigger => L("Left trigger", "Gatilho esquerdo");
    public static string PadRightTrigger => L("Right trigger", "Gatilho direito");
    public static string PadButtonsLabel => L("Buttons pressed", "Botões apertados");
    public static string PadNoButtons => L("None", "Nenhum");
    public static string PadRate => L("Report rate", "Taxa de relatórios");
    public static string PadStable => L("Stable intervals", "Intervalos estáveis");
    public static string PadWorst => L("Shortest / longest interval", "Menor / maior intervalo");
    public static string PadNoRate => L("Too few reports: keep a stick moving while it records.", "Poucos relatórios: mantenha um analógico em movimento enquanto grava.");
    public static string PadFailed(string error) => L($"The controller stopped answering: {error}", $"O controle parou de responder: {error}");
    public static string PadLive(PadSample s) => L($"Left {s.Lx,6:+0.00;-0.00} {s.Ly,6:+0.00;-0.00} · Right {s.Rx,6:+0.00;-0.00} {s.Ry,6:+0.00;-0.00} · Triggers {s.L2 * 100,3:0} % {s.R2 * 100,3:0} %",
        $"Esq. {s.Lx,6:+0.00;-0.00} {s.Ly,6:+0.00;-0.00} · Dir. {s.Rx,6:+0.00;-0.00} {s.Ry,6:+0.00;-0.00} · Gatilhos {s.L2 * 100,3:0} % {s.R2 * 100,3:0} %");
    public static string PadRestValue(StickRest r) => r.Drifts
        ? L($"Drifts: up to {r.MaxRadius * 100:0.0} % off centre (average {r.MeanX * 100:+0.0;-0.0} / {r.MeanY * 100:+0.0;-0.0} %). A dead zone of {r.SuggestedDeadZone * 100:0} % hides it.",
            $"Tem drift: até {r.MaxRadius * 100:0.0} % fora do centro (média {r.MeanX * 100:+0.0;-0.0} / {r.MeanY * 100:+0.0;-0.0} %). Uma zona morta de {r.SuggestedDeadZone * 100:0} % o esconde.")
        : L($"Steady: up to {r.MaxRadius * 100:0.0} % off centre. A dead zone of {r.SuggestedDeadZone * 100:0} % is enough.",
            $"Estável: até {r.MaxRadius * 100:0.0} % fora do centro. Uma zona morta de {r.SuggestedDeadZone * 100:0} % basta.");
    public static string PadCircleValue(StickCircle c) => c.SectorsReached == 0 ? L("Not turned round its edge.", "Não foi girado pela borda.")
        : c.Complete ? L($"{c.AverageErrorPercent:0.0} % off a circle on average (edge {c.MinEdge * 100:0}–{c.MaxEdge * 100:0} %).", $"{c.AverageErrorPercent:0.0} % fora de um círculo em média (borda {c.MinEdge * 100:0}–{c.MaxEdge * 100:0} %).")
        : L($"Only {c.CoveragePercent:0} % of the directions reached: turn it all the way round, slowly.", $"Só {c.CoveragePercent:0} % das direções alcançadas: gire a volta inteira, devagar.");
    public static string PadTriggerValue(TriggerRange? t) => t is null ? "–"
        : t.FullTravel ? L($"Full travel ({t.Min * 100:0}–{t.Max * 100:0} %).", $"Curso completo ({t.Min * 100:0}–{t.Max * 100:0} %).")
        : L($"{t.Min * 100:0}–{t.Max * 100:0} %: {(t.Max < 0.98 ? "never reached the end" : "never came back to 0")}.", $"{t.Min * 100:0}–{t.Max * 100:0} %: {(t.Max < 0.98 ? "nunca chegou ao fim" : "nunca voltou a 0")}.");
    public static string PadRateValue(double hz, double medianMs) => L($"{hz:N0} Hz (a report every {medianMs:0.000} ms)", $"{hz:N0} Hz (um relatório a cada {medianMs:0.000} ms)");
    public static string PadStableValue(double percent) => L($"{percent:0.0} % within 10 % of the typical interval", $"{percent:0.0} % a até 10 % do intervalo típico");
    public static string PadDone(int count) => L($"{count:N0} reports recorded.", $"{count:N0} relatórios gravados.");

    /// <summary>A button's name as printed on that kind of pad.</summary>
    public static string PadButtonName(PadButtons b, bool playStation) => b switch
    {
        PadButtons.Up => L("Up", "Cima"), PadButtons.Down => L("Down", "Baixo"), PadButtons.Left => L("Left", "Esquerda"), PadButtons.Right => L("Right", "Direita"),
        PadButtons.A => playStation ? L("Cross", "Xis") : "A", PadButtons.B => playStation ? L("Circle", "Bola") : "B",
        PadButtons.X => playStation ? L("Square", "Quadrado") : "X", PadButtons.Y => playStation ? L("Triangle", "Triângulo") : "Y",
        PadButtons.LeftShoulder => playStation ? "L1" : "LB", PadButtons.RightShoulder => playStation ? "R1" : "RB",
        PadButtons.View => playStation ? "Share" : "View", PadButtons.Menu => playStation ? "Options" : "Menu",
        PadButtons.LeftStick => playStation ? "L3" : L("Left stick", "Analógico esquerdo"), PadButtons.RightStick => playStation ? "R3" : L("Right stick", "Analógico direito"),
        PadButtons.Home => playStation ? "PS" : "Home", PadButtons.Touchpad => "Touchpad", PadButtons.Mute => "Mute",
        _ when (uint)b >= (uint)PadButtons.Extra => L("Button ", "Botão ") + $"{System.Numerics.BitOperations.Log2((uint)b) - System.Numerics.BitOperations.Log2((uint)PadButtons.Extra) + 1}",
        _ => b.ToString(),
    };
}
