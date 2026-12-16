using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// HidHandle.Transfer, the overlapped read every HID driver uses, on a named pipe that never answers (a stand-in for a silent device):
/// a timeout that a caller computed as negative must end the read at once, never wait forever (-1) or throw with the read still pending
/// (below -1), which would free memory Windows still writes to.
/// </summary>
public class HidTransferTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(-7)]
    [InlineData(0)]
    [InlineData(50)]
    public void ASilentReadEndsWithinItsTimeoutEvenANegativeOne(int timeoutMs)
    {
        var name = "kos-hid-transfer-" + Guid.NewGuid().ToString("N");
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        // opened as HidHandle opens a device: overlapped, not bound to .NET's I/O completion port (File.OpenHandle would be)
        using var client = CreateFileW(@"\\.\pipe\" + name, 0xC0000000, 0, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
        Assert.False(client.IsInvalid);
        server.WaitForConnection();
        // a thread of its own, not the pool's: with the whole suite running, the pool can take seconds to start a task
        object? result = null;
        var read = new Thread(() => { try { result = HidHandle.Transfer(client, new byte[16], write: false, timeoutMs); } catch (Exception ex) { result = ex; } }) { IsBackground = true };
        read.Start();
        Assert.True(read.Join(5000), "the read never ended");
        Assert.Equal(-1, result); // timed out and cancelled, nothing read
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
}
