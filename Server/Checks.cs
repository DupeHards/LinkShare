using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

static class Checks
{
    static void Check(bool ok) { if (!ok) throw new Exception("Central test failed"); }

    static X509Certificate2 Certificate(string usage)
    {
        using var rsa=RSA.Create(2048);
        var request=new CertificateRequest("CN=localhost",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new Oid("1.3.6.1.5.5.7.3."+usage) },false));
        var san=new SubjectAlternativeNameBuilder();
        san.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(san.Build());
        using var cert=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddHours(1));
        return X509CertificateLoader.LoadPkcs12(cert.Export(X509ContentType.Pfx),null);
    }

    internal static async Task Run(bool tls)
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            string root=new('A',64), agent=new('B',64), reader=new('C',64);
            var secret=RandomNumberGenerator.GetBytes(32);
            var space=new Space(dir.FullName,"A",root,secret);
            var expiry=DateTimeOffset.UtcNow.AddDays(1);
            Overview? Go(string id,string action,string target="") =>
                space.Execute(id,expiry,new("A",action,target,"PC",new("0.9",10,8,"Running")));
            Check(Go(agent,"view")==null && space.Execute(root,DateTimeOffset.UtcNow.AddMinutes(-1),new("A","view"))==null);
            var other=new Space(dir.FullName,"B",reader,secret);
            Check(!other.Accepts(root) && other.Execute(root,expiry,new("B","view"))==null);
            Go(root,"agent",agent);
            Go(root,"reader",reader);
            Check(Go(agent,"report")!.Nodes.Length==0 && Go(agent,"view")==null);
            Check(Go(reader,"view") is {Nodes.Length:1,Grants:null} && Go(reader,"backup")==null);
            var backup=Go(root,"backup")!.Backups!.Single();
            Go(root,"revoke",agent);
            Check(Go(root,"restore",backup)!.Nodes.Length==0 && Go(agent,"report")==null);
            Go(root,"agent",agent);
            Check(Go(root,"restore",backup)!.Nodes.Length==1);
            var path=Directory.GetFiles(dir.FullName,backup,SearchOption.AllDirectories).Single();
            var bytes=File.ReadAllBytes(path);
            bytes[^1]^=1;
            File.WriteAllBytes(path,bytes);
            try { Go(root,"restore",backup); throw new Exception("Tampered backup"); }
            catch(CryptographicException) {}
            space=new Space(dir.FullName,"A",root,secret);
            Check(Go(root,"view")!.Nodes.Length==1);
            Console.WriteLine("OK  Roles, encrypted backup, restore, revocation and persistence");
            if (!tls) return;
            using var server=Certificate("1");
            using var identity=Certificate("2");
            var pin=CentralLink.Pin(identity);
            Go(root,"agent",pin);
            await using var app=Program.Build(IPAddress.Loopback,0,server,new(){{"A",space}});
            await app.StartAsync();
            try
            {
                var url=new LinkShare.Central.Endpoint(app.Urls.Single(),CentralLink.Pin(server),pin,"A");
                var cmd=new Command("A","report",Data:new("0.9",10,8,"Running"));
                Check((await CentralLink.Send(url,cmd,StoreLocation.CurrentUser,identity)).Role=="agent");
                try { await CentralLink.Send(url with {ServerPin=root},cmd,StoreLocation.CurrentUser,identity); throw new Exception("Pin"); }
                catch(HttpRequestException) {}
                Go(root,"revoke",pin);
                try { await CentralLink.Send(url,cmd,StoreLocation.CurrentUser,identity); throw new Exception("Revocation"); }
                catch(HttpRequestException) {}
                Console.WriteLine("OK  Mutual TLS and pinning");
            }
            finally { await app.StopAsync(); }
        }
        finally { dir.Delete(true); }
    }
}
