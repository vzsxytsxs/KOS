using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace KosGovernor.Core;

/// <summary>
/// LoL's Live Client Data API: the game itself answers on https://127.0.0.1:2999 while a match runs. Only two reads, never a write. Its
/// certificate must come from Riot's own root, which is trusted for this connection alone (nothing is installed in Windows); the name in it
/// isn't checked, since the address is this PC itself. The game holds that certificate's key on this PC, so a local program could still pose
/// as it: an answer is untrusted all the same, and bounded.
/// </summary>
internal sealed class LolClient : IDisposable
{
    public const int MaxAnswer = 1024 * 1024;
    readonly HttpClient _http;

    public LolClient(string address = "https://127.0.0.1:2999", string? root = null)
    {
        var trusted = X509Certificate2.CreateFromPem(root ?? RiotRoot);
        _http = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false, UseCookies = false, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(1),
            SslOptions = new SslClientAuthenticationOptions { RemoteCertificateValidationCallback = (_, certificate, chain, _) => FromRoot(certificate, chain, trusted) },
        })
        { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(2), MaxResponseContentBufferSize = MaxAnswer };
    }

    internal static bool FromRoot(X509Certificate? certificate, X509Chain? sent, X509Certificate2 root)
    {
        if (certificate is null) return false;
        using var leaf = new X509Certificate2(certificate);
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(root);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck; // no list to ask, and never a call to the internet
        chain.ChainPolicy.DisableCertificateDownloads = true;
        if (sent is not null) foreach (var e in sent.ChainElements) chain.ChainPolicy.ExtraStore.Add(e.Certificate);
        return chain.Build(leaf);
    }

    /// <summary>The player's Riot ID; null while no match answers, or when watching one.</summary>
    public string? Player() => Get("/liveclientdata/activeplayername") is { } json ? Use(json, r => Cs2Events.String(r) is { Length: > 0 and <= 128 } s ? s : null) : null;

    /// <summary>The match's events so far; null while no match answers.</summary>
    public JsonDocument? Events() => Get("/liveclientdata/eventdata");

    static T Use<T>(JsonDocument json, Func<JsonElement, T> read) { using (json) return read(json.RootElement); }

    JsonDocument? Get(string path)
    {
        try
        {
            using var answer = _http.GetAsync(path).GetAwaiter().GetResult();
            return answer.IsSuccessStatusCode ? JsonDocument.Parse(answer.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult(), new() { MaxDepth = 16 }) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException) { return null; } // loading, between matches
    }

    public void Dispose() => _http.Dispose();

    /// <summary>Riot's public root, as published at static.developer.riotgames.com/docs/lol/riotgames.pem (SHA-256
    /// CA8C9D325B4CDC464C6C94A585C85E91EC23D40BA5BF3AE2822B951A4A504EA3, valid to 2043-11-27).</summary>
    internal const string RiotRoot = """
        -----BEGIN CERTIFICATE-----
        MIIEIDCCAwgCCQDJC+QAdVx4UDANBgkqhkiG9w0BAQUFADCB0TELMAkGA1UEBhMC
        VVMxEzARBgNVBAgTCkNhbGlmb3JuaWExFTATBgNVBAcTDFNhbnRhIE1vbmljYTET
        MBEGA1UEChMKUmlvdCBHYW1lczEdMBsGA1UECxMUTG9MIEdhbWUgRW5naW5lZXJp
        bmcxMzAxBgNVBAMTKkxvTCBHYW1lIEVuZ2luZWVyaW5nIENlcnRpZmljYXRlIEF1
        dGhvcml0eTEtMCsGCSqGSIb3DQEJARYeZ2FtZXRlY2hub2xvZ2llc0ByaW90Z2Ft
        ZXMuY29tMB4XDTEzMTIwNDAwNDgzOVoXDTQzMTEyNzAwNDgzOVowgdExCzAJBgNV
        BAYTAlVTMRMwEQYDVQQIEwpDYWxpZm9ybmlhMRUwEwYDVQQHEwxTYW50YSBNb25p
        Y2ExEzARBgNVBAoTClJpb3QgR2FtZXMxHTAbBgNVBAsTFExvTCBHYW1lIEVuZ2lu
        ZWVyaW5nMTMwMQYDVQQDEypMb0wgR2FtZSBFbmdpbmVlcmluZyBDZXJ0aWZpY2F0
        ZSBBdXRob3JpdHkxLTArBgkqhkiG9w0BCQEWHmdhbWV0ZWNobm9sb2dpZXNAcmlv
        dGdhbWVzLmNvbTCCASIwDQYJKoZIhvcNAQEBBQADggEPADCCAQoCggEBAKoJemF/
        6PNG3GRJGbjzImTdOo1OJRDI7noRwJgDqkaJFkwv0X8aPUGbZSUzUO23cQcCgpYj
        21ygzKu5dtCN2EcQVVpNtyPuM2V4eEGr1woodzALtufL3Nlyh6g5jKKuDIfeUBHv
        JNyQf2h3Uha16lnrXmz9o9wsX/jf+jUAljBJqsMeACOpXfuZy+YKUCxSPOZaYTLC
        y+0GQfiT431pJHBQlrXAUwzOmaJPQ7M6mLfsnpHibSkxUfMfHROaYCZ/sbWKl3lr
        ZA9DbwaKKfS1Iw0ucAeDudyuqb4JntGU/W0aboKA0c3YB02mxAM4oDnqseuKV/CX
        8SQAiaXnYotuNXMCAwEAATANBgkqhkiG9w0BAQUFAAOCAQEAf3KPmddqEqqC8iLs
        lcd0euC4F5+USp9YsrZ3WuOzHqVxTtX3hR1scdlDXNvrsebQZUqwGdZGMS16ln3k
        WObw7BbhU89tDNCN7Lt/IjT4MGRYRE+TmRc5EeIXxHkQ78bQqbmAI3GsW+7kJsoO
        q3DdeE+M+BUJrhWorsAQCgUyZO166SAtKXKLIcxa+ddC49NvMQPJyzm3V+2b1roP
        SvD2WV8gRYUnGmy/N0+u6ANq5EsbhZ548zZc+BI4upsWChTLyxt2RxR7+uGlS1+5
        EcGfKZ+g024k/J32XP4hdho7WYAS2xMiV83CfLR/MNi8oSMaVQTdKD8cpgiWJk3L
        XWehWA==
        -----END CERTIFICATE-----
        """;
}
