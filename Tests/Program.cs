using LinkShare.Core;

static void Check(bool success, string name)
{
    if (!success) throw new Exception(name);
    Console.WriteLine("OK  " + name);
}

try {
Check(!Ui.UseEnglish("auto","fr-CA") && !Ui.UseEnglish("auto","fr-FR") &&
    Ui.UseEnglish("auto","en-GB") && Ui.UseEnglish("auto","de-DE") &&
    Ui.UseEnglish("en","fr-FR") && !Ui.UseEnglish("fr","en-US"), "Langue Windows et choix manuel");
if (args.Contains("--smb-lab")) { ShareTests.Run(true); return; }
ShareTests.Run(false);
DriveTests.Run();
ClientTests.Run();
var dir = Directory.CreateTempSubdirectory();
try
{
    var xml = Path.Combine(dir.FullName, "inventaire.xml");
    const string first = "<poste client='École' site='Paris' hote='PC1'/>";
    File.WriteAllText(xml, $"<inventaire>{first}<poste/></inventaire>");
    try { new Inventory(dir.FullName); throw new Exception("XML invalide accepté"); }
    catch (ArgumentException) { Console.WriteLine("OK  Import invalide refusé"); }
    var original = $"<inventaire>{first}<poste client='B' site='Paris' hote='PC1'/></inventaire>";
    File.WriteAllText(xml, original);
    var db = new Inventory(dir.FullName);
    Check(db.All().Count == 2 && File.ReadAllText(xml) == original, "Reprise de migration sans doublon et XML intact");
    try { db.Add(new("école","PARIS","pc1")); throw new Exception("Doublon accepté"); }
    catch (InvalidOperationException) { Console.WriteLine("OK  Doublon refusé"); }
    db.Add(new("B","Lyon","PC1"));
    db.Remove(new("B","Paris","PC1"));
    var rows = new Inventory(dir.FullName).All();
    Check(rows.SequenceEqual(new Station[]{ new("École","Paris","PC1"), new("B","Lyon","PC1") }),
        "Séparation des sites et clients, persistance sans réimport");
    var target = dir.CreateSubdirectory("copie").FullName;
    var file = Path.Combine(target,"inventaire.xml");
    await Transfer.CopyAsync(xml, target);
    Check(File.ReadAllText(file) == original, "Copie fidèle");
    File.WriteAllText(xml, "nouveau");
    try { await Transfer.CopyAsync(xml,target); throw new Exception("Écrasement accepté"); }
    catch (IOException) { Check(File.ReadAllText(file) == original, "Destination préservée"); }
    File.Delete(file);
    var results = await Task.WhenAll(Enumerable.Range(0,2).Select(_ => Task.Run(async () =>
    {
        try { await Transfer.CopyAsync(xml,target); return 1; }
        catch (IOException) { return 0; }
    })));
    Check(results.Sum() == 1 && Directory.GetFiles(target).Length == 1 && File.ReadAllText(file) == "nouveau",
        "Copies concurrentes sans résidu");
}
finally { dir.Delete(true); }

await ReleaseTests.Run();
await DirectTests.Run();
await ResumeTests.Run();
if (args.Contains("--files-only")) return;
var left = Directory.CreateTempSubdirectory();
var right = Directory.CreateTempSubdirectory();
try
{
    using var a = PeerNetwork.Generate();
    using var b = PeerNetwork.Generate();
    using var one = new PeerNetwork(a,left.FullName,true);
    using var two = new PeerNetwork(b,right.FullName,true);
    using var beacon = new System.Net.Sockets.UdpClient();
    var endpoint = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback,one.LocalPort);
    foreach (string message in new[] { "LS2:invalid", "LS2:"+one.Code, "LS2:"+two.Code })
        await beacon.SendAsync(System.Text.Encoding.ASCII.GetBytes(message),endpoint);
    for (int i=0; i<40 && one.Discovered().Length==0; i++) await Task.Delay(50);
    Check(one.Discovered().Single().Code == two.Code && one.Peers.Length == 0,
        "Découverte UDP sans confiance implicite");
    one.Trust("127.0.0.1",two.Code);
    var peer = one.Peers.Single();
    var unused=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);
    unused.Start();
    var freePort=((System.Net.IPEndPoint)unused.LocalEndpoint).Port;
    unused.Stop();
    Check(await one.CheckPresence(peer,freePort)==Presence.Refused,"Connexion TCP refusée identifiée");
    var unconfirmed=await one.CheckPresence(peer,two.LocalPort);
    if (args.Contains("--diagnostic-only") && unconfirmed==Presence.Credentials)
    {
        Check(true,"Windows TLS 0x8009030E signalé séparément");
        return;
    }
    Check(unconfirmed==Presence.Handshake,"Association unilatérale signalée · "+unconfirmed);
    Check(await one.CheckPresence(peer with {Address="localhost"},two.LocalPort)==Presence.Unpaired,"Adresse modifiée non validée");
    two.Trust("localhost",one.Code);
    Check(await one.Online(peer,two.LocalPort),"Présence TLS mutuelle");
    Check(await two.Online(two.Peers.Single(),one.LocalPort),"Présence par DNS");
    var drive = new DriveRequest(@"\\server\team","T",true,false);
    two.DriveApproval = (from,request,_) => Task.FromResult(new DriveResult(
        from.Code == one.Code && request == drive ? DriveStatus.Declined : DriveStatus.Failed));
    Check((await one.Deploy(peer,drive,two.LocalPort)).Status == DriveStatus.Declined,"Refus distant TLS transmis");
    two.DriveApproval = (_,request,_) => Task.FromResult(new DriveResult(DriveStatus.Mapped,request.Letter));
    Check(await one.Deploy(peer,drive,two.LocalPort) == new DriveResult(DriveStatus.Mapped,"T"),
        "Résultat de déploiement via TLS");
    string sample = Path.Combine(left.FullName,"Exemple.txt");
    File.WriteAllText(sample,"LinkShare v0.3");
    var offer = await Parcel.Prepare([sample]);
    var destination = right.CreateSubdirectory("inbox").FullName;
    two.RequestFolder = (_,_) => Task.FromResult<string?>(null);
    try { await one.Send(peer,offer,_=>{},two.LocalPort); throw new Exception("Refus ignoré"); }
    catch (IOException e) when (e.Message == "Envoi refusé") { Check(!Directory.EnumerateFileSystemEntries(destination).Any(),"Offre refusée"); }
    two.RequestFolder = (_,_) => Task.FromResult<string?>(destination);
    string resumePath = Path.Combine(right.FullName,"reprises",one.Code+"-"+offer.Key+".part");
    Directory.CreateDirectory(Path.GetDirectoryName(resumePath)!);
    File.WriteAllBytes(resumePath,File.ReadAllBytes(sample)[..4]);
    bool resumed = false;
    using var thirdIdentity = PeerNetwork.Generate();
    var thirdFolder = left.CreateSubdirectory("third").FullName;
    using var third = new PeerNetwork(thirdIdentity,thirdFolder,true);
    third.Trust("127.0.0.1",one.Code);
    one.Trust("localhost",third.Code);
    third.RequestFolder = (_,_) => Task.FromResult<string?>(thirdFolder);
    await Task.WhenAll(one.Send(peer,offer,message=>resumed |= message.StartsWith("Reprise à 4 "),two.LocalPort),
        one.Send(one.Peers.Single(p=>p.Code==third.Code),offer,_=>{},third.LocalPort));
    Check(resumed && !File.Exists(resumePath),"Reprise TLS sur un seul des deux destinataires");
    Check(File.ReadAllText(Directory.GetFiles(thirdFolder,"Exemple.txt",SearchOption.AllDirectories).Single()) == "LinkShare v0.3","Deux destinataires simultanés");
    Check(File.ReadAllText(Directory.GetFiles(destination,"Exemple.txt",SearchOption.AllDirectories).Single()) == "LinkShare v0.3","Envoi direct TLS et accusé de réception");
    using var other = PeerNetwork.Generate();
    using var impostor = new PeerNetwork(other,right.FullName,true);
    Check(await one.CheckPresence(peer,impostor.LocalPort)==Presence.WrongIdentity,"Certificat remplacé signalé");
    two.Forget(one.Code);
    Check(!await one.Online(peer,two.LocalPort),"Révocation effective");
}
finally { left.Delete(true); right.Delete(true); }
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    Environment.ExitCode = 1;
}
