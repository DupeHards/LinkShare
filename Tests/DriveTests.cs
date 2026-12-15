using LinkShare.Core;

internal static class DriveTests
{
    static void Check(bool success,string label)
    {
        if (!success) throw new Exception(label);
        Console.WriteLine("OK  "+label);
    }

    public static void Run()
    {
        var request = new DriveRequest(@"\\server\team","",true,false);
        DriveSlot[] slots = [new("Z",null,true,false),new("Y",@"\\nas\data",false,true)];
        Check(DriveMapping.Plan(request,slots).Letter=="X","Lettre automatique hors disques locaux et déconnectés");
        Check(DriveMapping.Plan(request with {Letter="Z"},slots).Status==DriveStatus.Conflict &&
              DriveMapping.Plan(request with {Letter="Y",Remove=true},slots).Status==DriveStatus.Conflict,
              "Pas de remplacement ni retrait d'un lecteur différent");
        Check(DriveMapping.Plan(request,[new("J",request.Path,true,true)]).Status==DriveStatus.Existing,
            "Montage identique reconnu");
        Check(DriveMapping.Plan(request,"DEFGHIJKLMNOPQRSTUVWXYZ".Select(c=>new DriveSlot(c.ToString(),null,true,false)).ToArray()).Status==DriveStatus.Conflict,
            "Aucune lettre libre");
        foreach (var bad in new[]{@"C:\share",@"\\server\..\path",@"\\server\share\file",@"\\?\C:",@"\\host@8080\DavWWWRoot",@"\\server\.."})
        {
            try { DriveMapping.Validate(request with {Path=bad}); throw new Exception("Invalid path accepted"); }
            catch (ArgumentException) {}
        }
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var a = new Peer("a","A");
            var b = new Peer("b","B");
            var queue = new DriveQueue(dir.FullName);
            queue.Add([a,b],request);
            queue.Add([a],request with {Path=@"\\nas\other"});
            var first = queue.Ready(new HashSet<string>{"A"}).Single();
            Check(first.Target==a && first.Request==request,"Déploiement groupé, poste hors ligne différé");
            queue.Set(first.Id,new(DriveStatus.Sending));
            Check(!queue.Ready(new HashSet<string>{"A"}).Any(),"Une opération à la fois sur un poste");
            queue = new DriveQueue(dir.FullName);
            Check(queue.Jobs.First().Result.Status==DriveStatus.Unknown &&
                queue.Ready(new HashSet<string>{"B"}).Single().Target==b,"Reprise de la file sans rejouer une action incertaine");
            queue.Set(queue.Jobs[1].Id,new(DriveStatus.Canceled));
            Check(!new DriveQueue(dir.FullName).Ready(new HashSet<string>{"B"}).Any(),"Annulation persistante");
        }
        finally { dir.Delete(true); }
    }

    public static void Live(string share)
    {
        var request = new DriveRequest(@"\\localhost\"+share,"",false,false);
        var plan = DriveMapping.Plan(request,DriveMapping.Scan());
        Check(plan.Status==DriveStatus.Pending,"Lettre de test disponible");
        request = request with { Letter=plan.Letter };
        var result = DriveMapping.Apply(request);
        Check(result.Status==DriveStatus.Mapped,"Montage SMB temporaire · "+result.Error);
        try
        {
            Check(DriveMapping.Plan(request,DriveMapping.Scan()).Status==DriveStatus.Existing,
                "Lecteur réseau détecté par Windows");
        }
        finally
        {
            Check(DriveMapping.Apply(request with {Remove=true}).Status==DriveStatus.Removed,
                "Déconnexion du lecteur temporaire");
        }
    }
}
