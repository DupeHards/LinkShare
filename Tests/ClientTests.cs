using LinkShare.Core;

static class ClientTests
{
    static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Invalid import accepted");
    }

    public static void Run()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var legacy = new Inventory(dir.FullName);
            legacy.Add(new("A","Paris","PC1"));
            legacy.Add(new("B","Paris","PC1"));
            var clients = new Clients(dir.FullName,legacy);
            var local = clients.Active;
            if (clients.Search(false,"","","").Any() || clients.Search(true,"","","").Count()!=2)
                throw new Exception("Client scope");
            clients.Activate(clients.All.Single(c=>c.Name=="A"));
            clients.Site(null,"Nice");
            clients.Put(new("Nice",@"\\nas\share","NAS","Archives"));
            clients.Site("Nice","Lyon");
            var hit = clients.Search(false,"nas archives","lyon","na").Single();
            clients.Put(hit.Asset with {Site="Paris"},hit.Asset);
            var file = Path.Combine(dir.FullName,"A.json");
            clients.Export(file);
            var data = Clients.Parse(file);
            clients.Import(data);
            Reject(()=>clients.Import(new(1,"A",["Other","Paris"],[new("Paris","PC1","Server","")])));
            if (clients.Read(clients.Active).Sites.Contains("Other") || data.Equipment.Length!=2 ||
                clients.Search(false,"","Paris","").Count()!=2) throw new Exception("Merge failed");
            clients.Activate(local);
            Reject(()=>clients.Import(data));
            var again = new Clients(dir.FullName,legacy);
            if (again.Active!=local || again.Search(true,"archives","","").Count()!=1 ||
                again.All.Select(again.Folder).Distinct().Count()!=3) throw new Exception("Persistence");
            Console.WriteLine("OK  Client migration, isolation, filters, site rename, JSON and rollback");
        }
        finally { dir.Delete(true); }
    }
}
