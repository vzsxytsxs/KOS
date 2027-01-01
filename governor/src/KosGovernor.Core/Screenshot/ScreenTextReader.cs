using System.Buffers.Binary;
using System.Globalization;
using System.IO.Pipes;
using System.Text;

namespace KosGovernor.Core;

/// <summary>
/// Reads the text in a picture with KosOcr.exe (shell\ocr, in the ocr folder beside the engine), which runs for that picture only: as the
/// logged-in user without administrator rights, in a job that ends it (<see cref="PhoneTerminalProcess.StartInJob"/>), the picture and the
/// text over two pipes only that user (and SYSTEM and Administrators) may open, checked to be that process. Nothing of the picture or the text is saved or logged.
/// </summary>
internal static class ScreenTextReader
{
    /// <summary>Two 4K monitors and more; KosOcr.cpp has the same limits.</summary>
    internal const int MaxPixels = 40_000_000, MaxSide = 65_535;
    internal const int MaxTextBytes = 1 << 20;
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(90);
    internal static string ExePath => Path.Combine(AppContext.BaseDirectory, "ocr", "KosOcr.exe");

    /// <summary>
    /// The text, a line of the picture per line, or "" when there is none. Blocks: call it off the screenshot thread. <paramref name="pixels"/>
    /// are 0x00RRGGBB, the top row first. Cancelled: <see cref="OperationCanceledException"/>; over <see cref="Limit"/>:
    /// <see cref="TimeoutException"/>; anything else that fails: <see cref="InvalidOperationException"/>. The process is gone when this returns.
    /// The text is only for the clipboard and for showing: what is on a screen, and a process of the user's, decide it. Never a path, a link to
    /// open, a command or a log line.
    /// </summary>
    public static string Read(int[] pixels, int width, int height, CancellationToken cancel)
    {
        // The engine is elevated: only a file SYSTEM or Administrators own (KOS\engine in Program Files).
        if (!File.Exists(ExePath)) throw new InvalidOperationException("KosOcr.exe isn't beside the engine.");
        if (KosToolbox.Core.Tools.ToolDiscovery.OwnerProblem(ExePath) is { } owner) throw new InvalidOperationException(owner);
        return Read(ExePath, pixels, width, height, Limit, cancel);
    }

    internal static bool TooLarge(int width, int height) => width > MaxSide || height > MaxSide || (long)width * height > MaxPixels;

    internal static string Read(string exe, int[] pixels, int width, int height, TimeSpan limit, CancellationToken cancel)
    {
        if (width < 1 || height < 1 || TooLarge(width, height) || pixels.Length != width * height)
            throw new InvalidOperationException($"A picture of {width} x {height} can't be read.");
        cancel.ThrowIfCancellationRequested();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        stop.CancelAfter(limit);
        var name = "KOS-ocr-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        try
        {
            using var input = PhoneTerminalProcess.Pipe(name + "-in", PipeDirection.Out, user);
            using var output = PhoneTerminalProcess.Pipe(name + "-out", PipeDirection.In, user);
            var (job, pid) = PhoneTerminalProcess.StartInJob(exe, $"\"{exe}\" --in {name}-in --out {name}-out", Path.GetDirectoryName(exe)!, "KOS OCR");
            using (job)
            using (stop.Token.Register(job.Dispose)) // ends the process, and so every wait below
            {
                PhoneTerminalProcess.Accept(input, pid);
                PhoneTerminalProcess.Accept(output, pid);
                return Talk(input, output, pixels, width, height, stop.Token).GetAwaiter().GetResult();
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Whatever broke because the process was ended is the cancel's or the limit's doing.
            cancel.ThrowIfCancellationRequested();
            if (stop.IsCancellationRequested) throw new TimeoutException($"Reading the text took more than {limit.TotalSeconds:0} s.");
            if (ex is InvalidOperationException) throw;
            throw new InvalidOperationException("Reading the text failed: " + ex.Message, ex);
        }
    }

    /// <summary>Without control characters but for the line breaks, nor invisible ones (zero width, text direction, other line breaks): what
    /// is pasted is what shows.</summary>
    internal static string Clean(string text) => string.Concat(text.Where(c => c == '\n' || char.GetUnicodeCategory(c) is not
        (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)));

    internal static async Task<string> Talk(Stream input, Stream output, int[] pixels, int width, int height, CancellationToken stop)
    {
        var buffer = new byte[1 << 20];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, width);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(4), height);
        await input.WriteAsync(buffer.AsMemory(0, 8), stop).ConfigureAwait(false);
        for (long at = 0, all = pixels.LongLength * 4; at < all;)
        {
            var n = (int)Math.Min(buffer.Length, all - at);
            Buffer.BlockCopy(pixels, (int)at, buffer, 0, n);
            await input.WriteAsync(buffer.AsMemory(0, n), stop).ConfigureAwait(false);
            at += n;
        }
        await output.ReadExactlyAsync(buffer.AsMemory(0, 4), stop).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(buffer);
        if (length < 0) throw new InvalidOperationException("KosOcr.exe couldn't read the picture.");
        if (length > MaxTextBytes) throw new InvalidOperationException("KosOcr.exe answered with too much text.");
        await output.ReadExactlyAsync(buffer.AsMemory(0, length), stop).ConfigureAwait(false);
        return Clean(Encoding.UTF8.GetString(buffer, 0, length));
    }
}
