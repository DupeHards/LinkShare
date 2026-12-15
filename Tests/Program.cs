using LinkShare.Core;

static void Check(bool success, string name)
{
    if (!success) throw new Exception(name);
    Console.WriteLine("OK  " + name);
}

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
