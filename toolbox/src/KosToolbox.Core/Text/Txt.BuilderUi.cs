namespace KosToolbox.Core.Text;

/// <summary>KOS Builder texts that were written in place (window and build log), moved here in Phase 16 so they follow the language.</summary>
public static partial class Txt
{
    public static string BuilderBuildExited(int code) => L($"KOS Builder: build.ps1 exited with code {code}.", $"KOS Builder: o build.ps1 terminou com o código {code}.");
}
