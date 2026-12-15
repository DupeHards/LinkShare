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

public enum Presence { Checking, Online, Unpaired, Dns, Refused, Timeout, Unreachable, WrongIdentity, Expired, Credentials, Handshake, Protocol }

public sealed partial class PeerNetwork : IDisposable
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

    public Peer ValidatePair(string address, string code)
    {
        address = address.Trim();
        code = Normalize(code);
        if (address.Length > 253 || Uri.CheckHostName(address) == UriHostNameType.Unknown)
            throw new ArgumentException(Ui.Pick("Indiquez une adresse IP ou un nom DNS valide.", "Enter a valid IP address or DNS name."));
        if (code.Length != 32 || !code.All(Uri.IsHexDigit) || code == Code)
            throw new ArgumentException(Ui.Pick("Saisissez les 32 caractères du code de l’autre poste.", "Enter the 32 characters shown on the other computer."));
        return new(address,code);
    }

    public void Trust(string address, string code)
    {
        var peer=ValidatePair(address,code);
        address=peer.Address;
        code=peer.Code;
        lock (gate)
        {
            if (peers.Values.Any(p => p.Code != code && string.Equals(p.Address,address,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException(Ui.Pick("Adresse déjà associée. Révoquez d’abord l’ancienne identité.", "Address already paired. Revoke the previous identity first."));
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
            catch (SocketException)
            {
                try { await Task.Delay(500,token); }
                catch (OperationCanceledException) { return; }
            }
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
            if (!Valid(tls.RemoteCertificate,null)) return;
            if (buffer.AsSpan().SequenceEqual("LS6-MAP!"u8))
                await ReceiveDrive(tls,limit);
            else if (buffer.AsSpan().SequenceEqual("LS4-SEND"u8))
                await ReceiveParcel(tls,limit);
            else if (buffer.AsSpan().SequenceEqual("LS2-PING"u8))
                await tls.WriteAsync("LS2-PONG"u8.ToArray(),limit.Token);
        }
        catch (Exception e) when (e is IOException or SocketException or AuthenticationException
            or OperationCanceledException or ObjectDisposedException or System.ComponentModel.Win32Exception) { Console.Error.WriteLine(e.Message); }
        finally { slots.Release(); }
    }

    public Func<Peer,Parcel,Task<string?>>? RequestFolder { get; set; }
    public Action<string,bool>? Receiving { get; set; }
    public Action<Peer,Parcel,string>? Received { get; set; }
    public Flow Traffic { get; } = new();
    readonly SemaphoreSlim incoming = new(1);

    async Task ReceiveParcel(SslStream tls,CancellationTokenSource limit)
    {
        var token = limit.Token;
        if (RequestFolder == null || !incoming.Wait(0))
        {
            await tls.WriteAsync(new byte[]{2},token);
            return;
        }
        bool accepted = false;
        Peer? source = null;
        Parcel? offered = null;
        try
        {
            limit.CancelAfter(TimeSpan.FromSeconds(30));
            var parcel = await Parcel.ReadOffer(tls,token);
            if (!peers.TryGetValue(Id(tls.RemoteCertificate!),out var peer)) return;
            source = peer;
            offered = parcel;
            limit.CancelAfter(TimeSpan.FromMinutes(3));
            var folder = await RequestFolder(peer,parcel).WaitAsync(token);
            if (!Valid(tls.RemoteCertificate,null)) return;
            if (folder == null) { Received?.Invoke(peer,parcel,Ui.Pick("Refusé", "Declined")); await tls.WriteAsync(new byte[]{0},token); return; }
            accepted = true;
            Receiving?.Invoke(Ui.Pick("Réception de ", "Receiving from ") + peer.Address,true);
            limit.CancelAfter(TimeSpan.FromSeconds(60));
            await tls.WriteAsync(new byte[]{1},token);
            var cache = Path.Combine(Path.GetDirectoryName(file)!,"reprises",peer.Code+"-"+parcel.Key+".part");
            var path = await parcel.Download(tls,cache,folder,m => Receiving?.Invoke(peer.Address+" · "+m,true),
                limit,() => Valid(tls.RemoteCertificate,null));
            Receiving?.Invoke(Ui.Pick("Réception vérifiée · ", "Verified delivery · ")+path,false);
            accepted = false;
            Received?.Invoke(peer,parcel,Ui.Pick("Vérifié · ", "Verified · ")+path);
            await tls.WriteAsync(new byte[]{1},token);
        }
        catch (Exception ex)
        {
            if (accepted) Receiving?.Invoke(Ui.Pick("Réception interrompue · ", "Download interrupted · ")+ex.Message,false);
            if (accepted && source != null && offered != null) Received?.Invoke(source,offered,Ui.Pick("Interrompu · ", "Interrupted · ")+ex.Message);
        }
        finally { incoming.Release(); }
    }

    public async Task Send(Peer peer, Parcel parcel, Action<string> report, int port = Port)
    {
        for (int attempt=0;;attempt++)
        {
            bool retry = true;
            try
            {
                await SendOnce(peer,parcel,report,port,() => retry = false);
                return;
            }
            catch (Exception ex) when (retry && attempt < 2 && !stop.IsCancellationRequested &&
                ex is IOException or SocketException or OperationCanceledException)
            {
                report(Ui.Pick($"Connexion interrompue · nouvelle tentative {attempt+1}/2", $"Disconnected · retry {attempt+1}/2"));
                await Task.Delay(TimeSpan.FromSeconds(5*(attempt+1)),stop.Token);
            }
        }
    }

    async Task SendOnce(Peer peer, Parcel parcel, Action<string> report, int port, Action noRetry)
    {
        if (!peers.TryGetValue(peer.Code,out var saved) || saved != peer) throw new IOException(Ui.Pick("Poste non associé.", "Computer not paired."));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        using var client = new TcpClient();
        await client.ConnectAsync(peer.Address,port,limit.Token);
        using var tls = new SslStream(client.GetStream(),false,(_,c,_,_) => Valid(c,peer.Code),
            (_,_,_,_,_) => certificate);
        await tls.AuthenticateAsClientAsync(ClientOptions(peer),limit.Token);
        await tls.WriteAsync("LS4-SEND"u8.ToArray(),limit.Token);
        await parcel.Offer(tls,limit.Token);
        report(Ui.Pick("En attente d’accord", "Waiting for approval"));
        limit.CancelAfter(TimeSpan.FromSeconds(190));
        var reply = new byte[1];
        await tls.ReadExactlyAsync(reply,limit.Token);
        if (reply[0] == 0) { noRetry(); throw new IOException(Ui.Pick("Envoi refusé", "Transfer declined")); }
        if (reply[0] != 1) throw new IOException(Ui.Pick("Destinataire occupé", "Recipient busy"));
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        await parcel.Upload(tls,Traffic,report,limit,() => Valid(tls.RemoteCertificate,peer.Code));
        noRetry();
        limit.CancelAfter(TimeSpan.FromMinutes(30));
        await tls.ReadExactlyAsync(reply,limit.Token);
        if (reply[0] != 1) throw new IOException(Ui.Pick("Réception non confirmée.", "Delivery not confirmed."));
        report(Ui.Pick("Reçu et vérifié · SHA-256", "Received and verified · SHA-256"));
    }

    SslClientAuthenticationOptions ClientOptions(Peer peer) => new() {
        TargetHost = peer.Address, ClientCertificates = new() { certificate },
        EnabledSslProtocols = Protocols, AllowTlsResume = false, AllowRenegotiation = false
    };

    public async Task<bool> Online(Peer peer, int port = Port) =>
        await CheckPresence(peer,port)==Presence.Online;

    public async Task<Presence> CheckPresence(Peer peer,int port=Port)
    {
        bool Stored() => peers.TryGetValue(peer.Code,out var p) && p==peer;
        if (!Stored()) return Presence.Unpaired;
        if (certificate.NotBefore>DateTime.Now || certificate.NotAfter<=DateTime.Now) return Presence.Expired;
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        limit.CancelAfter(5000);
        bool connected=false;
        Presence? rejected=null;
        try
        {
            using var client=new TcpClient();
            await client.ConnectAsync(peer.Address,port,limit.Token);
            connected=true;
            using var tls=new SslStream(client.GetStream(),false,(_,c,_,_)=>{
                if (c is X509Certificate2 cert)
                {
                    if (Id(cert)!=peer.Code) rejected=Presence.WrongIdentity;
                    else if (cert.NotBefore>DateTime.Now || cert.NotAfter<=DateTime.Now) rejected=Presence.Expired;
                }
                return rejected==null && Stored() && Valid(c,peer.Code);
            },(_,_,_,_,_)=>certificate);
            await tls.AuthenticateAsClientAsync(ClientOptions(peer),limit.Token);
            await tls.WriteAsync("LS2-PING"u8.ToArray(),limit.Token);
            var reply=new byte[8];
            await tls.ReadExactlyAsync(reply,limit.Token);
            if (!Stored()) return Presence.Unpaired;
            if (!reply.AsSpan().SequenceEqual("LS2-PONG"u8)) return Presence.Protocol;
            return Valid(tls.RemoteCertificate,peer.Code) ? Presence.Online : Presence.Handshake;
        }
        catch (Exception e) when (e is IOException or SocketException or AuthenticationException
            or OperationCanceledException or ObjectDisposedException or System.ComponentModel.Win32Exception)
        {
            if (!Stored() || stop.IsCancellationRequested) return Presence.Unpaired;
            if (rejected.HasValue) return rejected.Value;
            if (limit.IsCancellationRequested) return Presence.Timeout;
            if (connected)
            {
                if (e.GetBaseException() is System.ComponentModel.Win32Exception win &&
                    win.NativeErrorCode==unchecked((int)0x8009030E)) return Presence.Credentials;
                return Presence.Handshake;
            }
            return (e as SocketException)?.SocketErrorCode switch {
                SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain => Presence.Dns,
                SocketError.ConnectionRefused => Presence.Refused,
                SocketError.TimedOut => Presence.Timeout,
                _ => Presence.Unreachable
            };
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        server.Stop();
        udp?.Dispose();
    }
}
