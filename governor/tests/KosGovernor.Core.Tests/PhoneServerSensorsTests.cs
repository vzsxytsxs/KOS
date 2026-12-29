using System.Diagnostics;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>The sensors' cycle: opened for the first phone, closed after the last, never opened, read or closed by two threads at once.</summary>
public sealed partial class PhoneServerTests
{
    /// <summary>The phone connects again; what the server sends is left to the test (a reading may come before the hello).</summary>
    Client Back((string Id, string Token) phone)
    {
        var c = new Client(_server.Port);
        c.Send($$"""{"t":"auth","n":1,"id":"{{phone.Id}}","token":"{{phone.Token}}"}""");
        return c;
    }

    /// <summary>The CPU temperature in the first readings a phone gets (-1: the sensors are closed).</summary>
    static int FirstCpuTemp(Client c) => Skip(c, "state").GetProperty("cpuTemp").GetInt32();

    /// <summary>The next line of type <paramref name="t"/>, whatever comes before it.</summary>
    static System.Text.Json.JsonElement Skip(Client c, string t)
    {
        while (c.Next() is { } m) if (m.GetProperty("t").GetString() == t) return m;
        throw new Xunit.Sdk.XunitException($"no {t}: the connection closed");
    }

    /// <summary>Returns once the server has done the phone's whole sign-in: it takes one request at a time.</summary>
    static void SignInDone(Client c)
    {
        c.Send("""{"t":"ping","n":2}""");
        Skip(c, "pong");
    }

    [Fact]
    public void A_phone_that_comes_back_while_the_sensors_close_gets_them_open_again()
    {
        using var closing = new SemaphoreSlim(0);
        using var closeNow = new SemaphoreSlim(0);
        using var opened = new SemaphoreSlim(0);
        _host.OnSampling = on =>
        {
            if (on) { opened.Release(); return; }
            closing.Release();
            closeNow.Wait(10_000);
        };
        var c = new Client(_server.Port);
        var phone = Pair(c, OpenPairing());
        try
        {
            Assert.True(opened.Wait(10_000));
            for (var i = 0; i < 5; i++)
            {
                c.Dispose();
                Assert.True(closing.Wait(10_000));             // the last phone left: its sensors are being closed
                c = Back(phone);
                SignInDone(c);
                var tooSoon = opened.Wait(300);                // a second thread opens right here; with the fix nothing does
                closeNow.Release();
                Assert.False(tooSoon, $"round {i}: opened while the old sensors were still closing");
                Assert.True(opened.Wait(10_000), $"round {i}: never opened again");
                Assert.Equal(55, FirstCpuTemp(c));
                Assert.True(_host.SensorsOpen);
            }
            Assert.Equal((6, 0), (_host.SamplingOn, _host.Overlaps));
        }
        finally { closeNow.Release(100); _host.OnSampling = null; c.Dispose(); }
    }

    [Fact]
    public void A_phone_back_during_the_close_gets_one_reading_then_the_usual_pace_of_the_sensors()
    {
        using var closing = new ManualResetEventSlim();
        using var closeNow = new ManualResetEventSlim();
        _host.OnSampling = on => { if (!on) { closing.Set(); closeNow.Wait(10_000); } };
        try
        {
            var c = new Client(_server.Port);
            var phone = Pair(c, OpenPairing());
            c.Expect("state");
            c.Dispose();
            Assert.True(closing.Wait(10_000));
            PhoneServer.SampleMs = 60_000;                         // the next reading on its own is far away
            using var back = Back(phone);
            SignInDone(back);
            var before = _host.Reads;
            closeNow.Set();
            Assert.Equal(55, FirstCpuTemp(back));
            Thread.Sleep(300);
            Assert.Equal(before + 1, _host.Reads);
        }
        finally { closeNow.Set(); _host.OnSampling = null; }
    }

    [Fact]
    public void Two_phones_share_the_sensors_and_they_close_only_after_the_last()
    {
        using var first = SignedIn();
        Assert.Equal(55, FirstCpuTemp(first));
        using var second = SignedIn();
        first.Dispose();
        Until(() => _server.Clients == 1, "the first phone left");
        _host.Now = _host.Now with { CpuTemp = 60 };
        while (Skip(second, "state").GetProperty("cpuTemp").GetInt32() != 60) { } // its first reading may still be on the way; none at all times out
        Assert.Equal(1, _host.SamplingOn);
        second.Dispose();
        Until(() => !_host.SensorsOpen, "closed with no phone");
        var reads = _host.Reads;
        Thread.Sleep(300);
        Assert.Equal((reads, 1, 0), (_host.Reads, _host.SamplingOn, _host.Overlaps));
    }

    [Fact]
    public void Stopping_while_a_phone_waits_for_the_close_opens_nothing()
    {
        using var closing = new ManualResetEventSlim();
        using var closeNow = new ManualResetEventSlim();
        _host.OnSampling = on => { if (!on) { closing.Set(); closeNow.Wait(10_000); } };
        var c = new Client(_server.Port);
        var phone = Pair(c, OpenPairing());
        c.Expect("state");
        c.Dispose();
        Assert.True(closing.Wait(10_000));
        using var back = Back(phone);
        SignInDone(back);
        var stop = Task.Run(_server.Dispose);
        Assert.True(back.Closed());                            // the server is stopping
        Assert.False(stop.Wait(300), "stopped without waiting for the close");
        closeNow.Set();
        Assert.True(stop.Wait(10_000));
        Assert.Equal((1, false, 0), (_host.SamplingOn, _host.SensorsOpen, _host.Overlaps));
    }

    [Fact]
    public void Stopping_while_a_phone_is_still_signing_in_opens_nothing()
    {
        using var closing = new ManualResetEventSlim();
        using var closeNow = new ManualResetEventSlim();
        using var signingIn = new ManualResetEventSlim();
        using var signInNow = new ManualResetEventSlim();
        _host.OnSampling = on => { if (!on) { closing.Set(); closeNow.Wait(10_000); } };
        var c = new Client(_server.Port);
        var phone = Pair(c, OpenPairing());
        c.Expect("state");
        c.Dispose();
        Assert.True(closing.Wait(10_000));
        _host.OnMac = () => { signingIn.Set(); signInNow.Wait(10_000); };
        using var back = Back(phone);
        try
        {
            Assert.True(signingIn.Wait(10_000));               // held here: it stays in front for as long as the server stops
            var stop = Task.Run(_server.Dispose);
            Assert.True(back.Closed());
            closeNow.Set();
            Assert.True(stop.Wait(10_000));
            Assert.Equal((1, false, 0), (_host.SamplingOn, _host.SensorsOpen, _host.Overlaps));
        }
        finally { signInNow.Set(); }
    }

    [Fact]
    public void Stopping_while_a_sensor_opens_slowly_returns_and_the_sensor_is_closed()
    {
        using var opening = new ManualResetEventSlim();
        using var openNow = new ManualResetEventSlim();
        _host.OnSampling = on => { if (on) { opening.Set(); openNow.Wait(30_000); } };
        using var c = SignedIn();
        Assert.True(opening.Wait(10_000));
        var clock = Stopwatch.StartNew();
        _server.Dispose();                                     // the sensor is still opening
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(8), $"{clock.Elapsed}");
        using var closed = new ManualResetEventSlim();
        _host.OnSampling = on => { if (!on) closed.Set(); };
        openNow.Set();
        Assert.True(closed.Wait(10_000), "left open");
        Until(() => !_host.SensorsOpen, "closed");
        Assert.Equal(1, _host.SamplingOn);
    }

    [Fact]
    public void A_connection_taken_while_the_server_stops_is_closed()
    {
        using var asked = new ManualResetEventSlim();
        using var answer = new ManualResetEventSlim();
        var server = new PhoneServer(_host, _store, Cert, 0, _ => { asked.Set(); return answer.Wait(30_000); }, () => _now, System.Net.IPAddress.Loopback);
        using var tcp = new System.Net.Sockets.TcpClient();
        tcp.Connect(System.Net.IPAddress.Loopback, server.Port);
        Assert.True(asked.Wait(10_000));
        server.Dispose();                                      // gives up waiting for the thread that takes connections after 2 s
        answer.Set();
        tcp.ReceiveTimeout = 2000;                             // shorter than the handshake's limit: a connection kept open shows as a timeout
        try { Assert.Equal(0, tcp.GetStream().Read(new byte[1])); }
        catch (IOException ex) { Assert.NotEqual(System.Net.Sockets.SocketError.TimedOut, (ex.InnerException as System.Net.Sockets.SocketException)?.SocketErrorCode); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Sensors_that_fail_to_open_or_close_open_for_the_next_phone(bool open)
    {
        using var closing = new ManualResetEventSlim();
        var failed = false;                                    // only the readings' thread touches it
        _host.OnSampling = on =>
        {
            if (!on) closing.Set();
            if (on == open && !failed) { failed = true; throw new InvalidOperationException("no sensor"); }
        };
        var c = new Client(_server.Port);
        var phone = Pair(c, OpenPairing());
        Assert.Equal(open ? -1 : 55, FirstCpuTemp(c));         // the other readings still come
        c.Dispose();
        Assert.True(closing.Wait(10_000), "never closed");
        using var back = Back(phone);
        Assert.Equal(55, FirstCpuTemp(back));
        Assert.Equal((2, 0), (_host.SamplingOn, _host.Overlaps));
    }

    [Fact]
    public void Four_hundred_reconnections_around_the_close_never_lose_the_sensors()
    {
        PhoneServer.SampleMs = 1;
        using var closing = new SemaphoreSlim(0);
        var round = 0;
        _host.OnSampling = on => { if (!on) { closing.Release(); Thread.Sleep(Volatile.Read(ref round) % 15); } }; // the sign-in lands before, at and after its end
        var c = new Client(_server.Port);
        var phone = Pair(c, OpenPairing());
        Assert.Equal(55, FirstCpuTemp(c));
        var failures = new List<string>();
        for (; round < 400; round++)
        {
            c.Dispose();
            Assert.True(closing.Wait(10_000), $"round {round}: never closed");
            c = Back(phone);
            if (FirstCpuTemp(c) != 55) failures.Add($"round {round}: no temperature");
        }
        Assert.True(failures.Count == 0 && _host.Overlaps == 0, $"{failures.Count} without temperature, {_host.Overlaps} at once: {string.Join("; ", failures.Take(5))}");
        Assert.Equal(401, _host.SamplingOn);
        c.Dispose();
        Until(() => !_host.SensorsOpen, "closed");
    }
}
