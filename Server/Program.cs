using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Server.Kestrel.Https;

internal record Settings(string Listen,int Port,string ServerPin,string BackupKey,Dictionary<string,string> Clients);

internal static class Program
{
    internal static WebApplication Build(IPAddress ip,int port,X509Certificate2 certificate,Dictionary<string,Space> spaces)
    {
        var builder=WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.Services.AddRouting();
        builder.Logging.AddSimpleConsole();
        builder.WebHost.UseKestrelCore().UseKestrelHttpsConfiguration().ConfigureKestrel(k=>{
            k.Limits.MaxRequestBodySize=8192;
            k.Limits.MaxConcurrentConnections=128;
            k.Limits.RequestHeadersTimeout=TimeSpan.FromSeconds(15);
            k.Limits.KeepAliveTimeout=TimeSpan.FromSeconds(30);
            k.Listen(ip,port,l=>l.UseHttps(h=>{
                h.ServerCertificate=certificate;
                h.ClientCertificateMode=ClientCertificateMode.RequireCertificate;
                h.ClientCertificateValidation=(cert,_,_)=>CentralLink.Valid(cert,"2") &&
                    spaces.Values.Any(s=>s.Accepts(CentralLink.Pin(cert)));
            }));
        });
        var app=builder.Build();
        app.MapPost("/v1",(HttpContext ctx,Command cmd)=>{
            var peer=ctx.Connection.ClientCertificate;
            if (peer==null || !CentralLink.Valid(peer,"2") || cmd.Client==null ||
                !spaces.TryGetValue(cmd.Client,out var space)) return Results.StatusCode(403);
            try
            {
                var response=space.Execute(CentralLink.Pin(peer),peer.NotAfter.ToUniversalTime(),cmd);
                return response==null ? Results.StatusCode(403) : Results.Json(response);
            }
            catch(Exception e) when (e is InvalidDataException or CryptographicException or JsonException)
            { return Results.BadRequest(); }
        });
        return app;
    }

    static async Task<int> Main(string[] args)
    {
        try { await Run(args); return 0; }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Échec du serveur / Server failure · "+ex.GetBaseException().Message);
            return 1;
        }
    }

    static async Task Run(string[] args)
    {
        if (args is ["--test"] or ["--test-tls"]) { await Checks.Run(args[0]=="--test-tls"); return; }
        if (args is ["--key"]) { Console.WriteLine(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))); return; }
        if (args.Length!=1) { Console.WriteLine("Usage: LinkShare.Server.exe server.json"); return; }
        var config=Path.GetFullPath(args[0]);
        var settings=JsonSerializer.Deserialize<Settings>(File.ReadAllBytes(config))!;
        var root=Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(config)!,"data")).FullName;
        using var exclusive=new FileStream(Path.Combine(root,"lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        using var cert=CentralLink.Find(settings.ServerPin,StoreLocation.LocalMachine,"1");
        var key=Convert.FromBase64String(settings.BackupKey);
        var spaces=settings.Clients.ToDictionary(p=>p.Key,p=>new Space(root,p.Key,p.Value,key));
        if (spaces.Count==0 || settings.Port is <1 or >65535) throw new InvalidDataException();
        await using var app=Build(IPAddress.Parse(settings.Listen),settings.Port,cert,spaces);
        using var timer=new Timer(_=>{
            foreach(var space in spaces.Values)
                try { space.Daily(); } catch(Exception ex) { Console.Error.WriteLine(ex.Message); }
        },null,TimeSpan.Zero,TimeSpan.FromHours(1));
        await app.RunAsync();
    }
}
