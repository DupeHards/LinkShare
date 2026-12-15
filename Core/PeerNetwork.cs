using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace LinkShare.Core;

public record Peer(string Address, string Code);

public sealed class PeerNetwork : IDisposable
{
    public const int Port = 47826;
    readonly X509Certificate2 certificate;
    readonly string file;
    readonly CancellationTokenSource stop = new();
    readonly TcpListener server;
    readonly SemaphoreSlim slots = new(12);
    readonly ConcurrentDictionary<string, Peer> peers = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string, (string Address, long Seen)> seen = new();
    readonly object gate = new();
    UdpClient? udp;
    public string Code { get; }
    public string? DiscoveryError { get; private set; }
    public Peer[] Peers => peers.Values.ToArray();
    public int LocalPort => ((IPEndPoint)server.LocalEndpoint).Port;

    public static X509Certificate2 Generate()
    {
        using var key = RSA.Create(3072);
        var request = new CertificateRequest("CN=LinkShare", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment,true));
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddYears(5));
        return X509CertificateLoader.LoadPkcs12(cert.Export(X509ContentType.Pfx), "", X509KeyStorageFlags.Exportable);
    }

    static string Id(X509Certificate cert) => cert.GetCertHashString(HashAlgorithmName.SHA256)[..32];

    public PeerNetwork(X509Certificate2 identity, string folder, bool localTest = false)
    {
        certificate = identity;
        Code = Id(identity);
        file = Path.Combine(folder,"peers.json");
        if (File.Exists(file))
            foreach (var p in JsonSerializer.Deserialize<Peer[]>(File.ReadAllText(file)) ?? [])
                peers.TryAdd(p.Code,p);
        server = new TcpListener(localTest ? IPAddress.Loopback : IPAddress.IPv6Any, localTest ? 0 : Port);
        if (!localTest) server.Server.DualMode = true;
        server.Start(16);
        _ = Accept(stop.Token);
        if (localTest)
        {
            udp = new UdpClient(new IPEndPoint(IPAddress.Loopback,LocalPort));
            _ = Receive(udp,stop.Token);
            return;
        }
        try
        {
            udp = new UdpClient(Port) { EnableBroadcast = true };
            _ = Receive(udp,stop.Token);
            _ = Announce(udp,stop.Token);
        }
        catch (SocketException e) { DiscoveryError = e.Message; }
    }

    public static string Normalize(string code) =>
        code.Replace("-", "").Replace(" ", "").Trim().ToUpperInvariant();

    public void Trust(string address, string code)
    {
        address = address.Trim();
        code = Normalize(code);
        if (address.Length > 253 || Uri.CheckHostName(address) == UriHostNameType.Unknown)
            throw new ArgumentException("Indiquez une adresse IP ou un nom DNS valide.");
        if (code.Length != 32 || !code.All(Uri.IsHexDigit) || code == Code)
            throw new ArgumentException("Saisissez les 32 caractères du code de l’autre poste.");
        lock (gate)
        {
            if (peers.Values.Any(p => p.Code != code && string.Equals(p.Address,address,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Adresse déjà associée. Révoquez d’abord l’ancienne identité.");
            Save(peers.Values.Where(p => p.Code != code).Append(new Peer(address,code)).ToArray());
            peers[code] = new(address,code);
        }
    }

    public void Forget(string code)
    {
        lock (gate)
        {
            Save(peers.Values.Where(p => p.Code != code).ToArray());
            peers.TryRemove(code,out _);
        }
    }

    void Save(Peer[] entries)
    {
        File.WriteAllText(file+".tmp",JsonSerializer.Serialize(entries));
        File.Move(file+".tmp",file,true);
    }

    public Peer[] Discovered()
    {
        foreach (var item in seen)
            if (Environment.TickCount64 - item.Value.Seen > 16000) seen.TryRemove(item.Key,out _);
        return seen.Where(x => !peers.ContainsKey(x.Key)).Select(x => new Peer(x.Value.Address,x.Key)).ToArray();
    }

    internal void Observe(string message, IPAddress address)
    {
        if (message.Length != 36 || !message.StartsWith("LS2:",StringComparison.Ordinal)) return;
        string code = message[4..];
        if (code == Code || !code.All(Uri.IsHexDigit) || (seen.Count >= 128 && !seen.ContainsKey(code))) return;
        seen[code] = (address.ToString(),Environment.TickCount64);
    }

    async Task Receive(UdpClient socket, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var packet = await socket.ReceiveAsync(token);
                if (packet.Buffer.Length == 36) Observe(Encoding.ASCII.GetString(packet.Buffer),packet.RemoteEndPoint.Address);
            }
            catch (Exception e) when (token.IsCancellationRequested || e is SocketException)
            { if (!token.IsCancellationRequested) DiscoveryError = e.Message; return; }
        }
    }

    async Task Announce(UdpClient socket, CancellationToken token)
    {
        var bytes = Encoding.ASCII.GetBytes("LS2:"+Code);
        while (!token.IsCancellationRequested)
        {
            try { await socket.SendAsync(bytes,new IPEndPoint(IPAddress.Broadcast,Port),token); }
            catch (Exception e) when (token.IsCancellationRequested || e is SocketException)
            { if (!token.IsCancellationRequested) DiscoveryError = e.Message; }
            await Task.Delay(5000,token);
        }
    }

    bool Valid(X509Certificate? remote, string? expected)
    {
        if (remote is not X509Certificate2 cert || cert.NotBefore > DateTime.Now || cert.NotAfter < DateTime.Now) return false;
        string id = Id(cert);
        return (expected == null || expected == id) && peers.ContainsKey(id);
    }

    const SslProtocols Protocols = SslProtocols.Tls12 | SslProtocols.Tls13;

    async Task Accept(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var client = await server.AcceptTcpClientAsync(token);
                if (!slots.Wait(0)) { client.Dispose(); continue; }
                _ = Serve(client,token);
            }
            catch (Exception) when (token.IsCancellationRequested) { return; }
        }
    }

    async Task Serve(TcpClient client, CancellationToken token)
    {
        using (client)
        using (var limit = CancellationTokenSource.CreateLinkedTokenSource(token))
        try
        {
            limit.CancelAfter(5000);
            using var tls = new SslStream(client.GetStream(),false,(_,c,_,_) => Valid(c,null));
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions {
                ServerCertificate = certificate, ClientCertificateRequired = true,
                EnabledSslProtocols = Protocols, AllowTlsResume = false, AllowRenegotiation = false
            },limit.Token);
            var buffer = new byte[8];
            await tls.ReadExactlyAsync(buffer,limit.Token);
            if (buffer.AsSpan().SequenceEqual("LS2-PING"u8) && Valid(tls.RemoteCertificate,null))
                await tls.WriteAsync("LS2-PONG"u8.ToArray(),limit.Token);
        }
        catch (Exception e) when (e is IOException or SocketException or AuthenticationException
            or OperationCanceledException or ObjectDisposedException or System.ComponentModel.Win32Exception) { Console.Error.WriteLine(e.Message); }
        finally { slots.Release(); }
    }

    public async Task<bool> Online(Peer peer, int port = Port)
    {
        if (!peers.TryGetValue(peer.Code,out var saved) || saved != peer) return false;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        limit.CancelAfter(5000);
        using var client = new TcpClient();
        try
        {
            await client.ConnectAsync(peer.Address,port,limit.Token);
            using var tls = new SslStream(client.GetStream(),false,(_,c,_,_) => Valid(c,peer.Code),
                (_,_,_,_,_) => certificate);
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions {
                TargetHost = peer.Address, ClientCertificates = new() { certificate },
                EnabledSslProtocols = Protocols, AllowTlsResume = false, AllowRenegotiation = false
            },limit.Token);
            await tls.WriteAsync("LS2-PING"u8.ToArray(),limit.Token);
            var reply = new byte[8];
            await tls.ReadExactlyAsync(reply,limit.Token);
            return reply.AsSpan().SequenceEqual("LS2-PONG"u8) && Valid(tls.RemoteCertificate,peer.Code);
        }
        catch (Exception e) when (e is IOException or SocketException or AuthenticationException
            or OperationCanceledException or ObjectDisposedException or System.ComponentModel.Win32Exception) { Console.Error.WriteLine(e.Message); return false; }
    }

    public void Dispose()
    {
        stop.Cancel();
        server.Stop();
        udp?.Dispose();
    }
}
