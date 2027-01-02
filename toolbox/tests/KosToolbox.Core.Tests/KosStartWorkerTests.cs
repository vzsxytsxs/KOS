using System.Runtime.InteropServices;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>KOS Start's background threads (shell\start\Worker.h) through KosStartCore.dll: there only while they have work.</summary>
public class KosStartWorkerTests
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosStartCore.dll");

    static KosStartWorkerTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    [DllImport("KosStartCore.dll")] static extern void KosWorkerRun(int idleMs, int pauseMs, int[] output);

    [Theory]
    [InlineData(100, 1500, 0)] // left alone longer than it waits: its thread is gone
    [InlineData(30_000, 300, 1)] // and not before
    public void TheThreadEndsWithoutWorkAndComesBackForTheNextJob(int idle, int pause, int thereAfterThePause)
    {
        var o = new int[6];
        KosWorkerRun(idle, pause, o);
        Assert.Equal((5, 1), (o[0], o[1])); // in order, and one that throws doesn't stop the next ones
        Assert.Equal(1, o[2]);
        Assert.Equal(thereAfterThePause, o[3]);
        Assert.Equal((1, 1), (o[4], o[5]));
    }
}
