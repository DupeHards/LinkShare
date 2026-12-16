global using LinkShare.Central;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace LinkShare.Central;

internal record Endpoint(string Url,string ServerPin,string ClientPin,string Client);
internal record Health(string Version,long UptimeMinutes,long FreeGiB,string Smb);
internal record Node(string Label, DateTimeOffset Seen, DateTimeOffset Expiry, Health Data);
internal record Grant(string Role,string Label,DateTimeOffset? Expiry=null);
internal record Audit(DateTimeOffset Time,string Actor,string Action,string Subject);
internal record Command(string Client,string Action,string Target="",string Label="",Health? Data=null);
internal record Overview(string Role,Node[] Nodes,Dictionary<string,Grant>? Grants=null,
    Audit[]? Events=null,string[]? Backups=null);

internal static class CentralLink
{
    internal static string Pin(X509Certificate2 certificate) =>
        certificate.GetCertHashString(HashAlgorithmName.SHA256);

    internal static bool ValidPin(string? pin) => pin is {Length:64} && pin.All(char.IsAsciiHexDigit);

    internal static bool Valid(X509Certificate2 cert,string purpose)
    {
        var now=DateTime.UtcNow;
        return cert.NotBefore.ToUniversalTime()<=now && cert.NotAfter.ToUniversalTime()>now &&
            cert.Extensions.OfType<X509EnhancedKeyUsageExtension>().Any(e=>
                e.EnhancedKeyUsages.Cast<Oid>().Any(o=>o.Value=="1.3.6.1.5.5.7.3."+purpose));
    }

    internal static X509Certificate2 Find(string pin,StoreLocation location,string purpose)
    {
        using var store=new X509Store(StoreName.My,location);
        store.Open(OpenFlags.ReadOnly);
        return store.Certificates.FirstOrDefault(c=>c.HasPrivateKey && Valid(c,purpose) &&
            Pin(c).Equals(pin,StringComparison.OrdinalIgnoreCase)) ??
            throw new InvalidOperationException("Certificat absent, expiré ou sans clé privée / Missing, expired or keyless certificate");
    }

    internal static async Task<Overview> Send(Endpoint endpoint,Command command,StoreLocation store,
        X509Certificate2? testIdentity=null)
    {
        if (!Uri.TryCreate(endpoint.Url,UriKind.Absolute,out var url) || url.Scheme!="https" ||
            url.UserInfo!="" || url.AbsolutePath!="/" || url.Query!="" || url.Fragment!="" ||
            !ValidPin(endpoint.ServerPin) || endpoint.Client!=command.Client)
            throw new InvalidDataException("URL HTTPS ou empreinte incorrecte / Invalid HTTPS URL or fingerprint");
        using var own=testIdentity==null ? Find(endpoint.ClientPin,store,"2") : null;
        using var handler=new HttpClientHandler {AllowAutoRedirect=false,UseProxy=false};
        handler.ClientCertificates.Add(testIdentity ?? own!);
        handler.ServerCertificateCustomValidationCallback=(_,cert,_,_)=>cert!=null &&
            Valid(cert,"1") && Pin(cert).Equals(endpoint.ServerPin,StringComparison.OrdinalIgnoreCase);
        using var http=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(10),MaxResponseContentBufferSize=8388608};
        using var result=await http.PostAsJsonAsync(new Uri(url,"/v1"),command);
        result.EnsureSuccessStatusCode();
        return await result.Content.ReadFromJsonAsync<Overview>() ?? throw new InvalidDataException();
    }
}
