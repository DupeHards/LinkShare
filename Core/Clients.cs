using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace LinkShare.Core;

public record Customer(Guid Id,string Name);
public record Asset(string Site,string Address,string Type,string Label);
public record ClientFile(int Version,string Client,string[] Sites,Asset[] Equipment);
public record Match(Customer Client,Asset Asset);

public sealed class Clients
{
    readonly string root;
    string Index => Path.Combine(root,"clients.json");
    record DirectoryState(Guid Active,Customer[] Clients);
    DirectoryState state;
    static readonly StringComparer Ignore = StringComparer.OrdinalIgnoreCase;
    public Customer Active => state.Clients.Single(c=>c.Id==state.Active);
    public IReadOnlyList<Customer> All => state.Clients;
    public string Folder(Customer c) => c.Id==Guid.Empty ? root : Path.Combine(root,"clients",c.Id.ToString("N"));

    public Clients(string folder, Inventory legacy)
    {
        root = folder;
        if (File.Exists(Index))
        {
            state = JsonSerializer.Deserialize<DirectoryState>(File.ReadAllText(Index)) ?? throw new InvalidDataException();
            _ = Active;
            return;
        }
        var previous = legacy.All();
        string local = "Local";
        while (previous.Any(s=>Ignore.Equals(s.Client,local))) local += " (0.6)";
        state = new(Guid.Empty,[new(Guid.Empty,local)]);
        using (Open(Active)) {}
        foreach (var group in previous.GroupBy(x=>x.Client,Ignore))
        {
            var c = new Customer(Guid.NewGuid(),group.Key);
            var assets = group.Select(x=>new Asset(x.Site,x.Host,"PC","")).ToArray();
            Write(c,new(1,c.Name,assets.Select(x=>x.Site).Distinct(Ignore).ToArray(),assets));
            state = state with { Clients=[..state.Clients,c] };
        }
        Save(state);
    }

    void Save(DirectoryState next)
    {
        File.WriteAllText(Index+".tmp",JsonSerializer.Serialize(next));
        File.Move(Index+".tmp",Index,true);
        state = next;
    }

    public void Activate(Customer c)
    {
        if (!All.Contains(c)) throw new InvalidOperationException();
        Save(state with { Active=c.Id });
    }

    public Customer Create(string name, bool rename=false)
    {
        name = Clean(name);
        if (All.Any(x=>Ignore.Equals(x.Name,name) && (!rename || x.Id!=Active.Id)))
            throw new InvalidOperationException(Ui.Pick("Ce client existe déjà.","This client already exists."));
        var c = new Customer(rename ? Active.Id : Guid.NewGuid(),name);
        using (Open(c)) {}
        Save(state with {Clients=rename ? All.Select(x=>x.Id==c.Id ? c : x).ToArray() : [..All,c]});
        return c;
    }

    SqliteConnection Open(Customer c)
    {
        Directory.CreateDirectory(Folder(c));
        var db = new SqliteConnection(new SqliteConnectionStringBuilder {
            DataSource=Path.Combine(Folder(c),"assets.db"), Pooling=false }.ToString());
        db.Open();
        db.CreateCollation("CI",Ignore.Compare);
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS sites(name TEXT COLLATE CI PRIMARY KEY);
            CREATE TABLE IF NOT EXISTS assets(site TEXT COLLATE CI, address TEXT COLLATE CI,
                kind TEXT NOT NULL, label TEXT NOT NULL, PRIMARY KEY(site,address),
                FOREIGN KEY(site) REFERENCES sites(name));
            """;
        cmd.ExecuteNonQuery();
        return db;
    }

    public ClientFile Read(Customer c)
    {
        using var db = Open(c);
        using var cmd = db.CreateCommand();
        cmd.CommandText="SELECT name FROM sites ORDER BY name";
        List<string> sites=[];
        using (var rows=cmd.ExecuteReader()) while (rows.Read()) sites.Add(rows.GetString(0));
        cmd.CommandText="SELECT site,address,kind,label FROM assets ORDER BY site,address";
        List<Asset> equipment=[];
        using (var rows=cmd.ExecuteReader()) while (rows.Read())
            equipment.Add(new(rows.GetString(0),rows.GetString(1),rows.GetString(2),rows.GetString(3)));
        return new(1,c.Name,sites.ToArray(),equipment.ToArray());
    }

    static string Clean(string? text,int max=120,bool optional=false)
    {
        if (text==null || (!optional && string.IsNullOrWhiteSpace(text)) || text.Length>max ||
            text.Any(char.IsControl)) throw new InvalidDataException(Ui.Pick("Champ vide ou invalide.","Empty or invalid field."));
        return text.Trim();
    }

    static Asset Validate(Asset a)
    {
        string address = Clean(a.Address,340);
        if (address.StartsWith(@"\\",StringComparison.Ordinal))
            DriveMapping.Validate(new(address,"",false,false));
        else if (Uri.CheckHostName(address)==UriHostNameType.Unknown)
            throw new InvalidDataException(Ui.Pick("Utilisez un nom DNS, une IP ou un chemin de partage SMB.","Use a DNS name, an IP address or an SMB share path."));
        return new(Clean(a.Site),address,Clean(a.Type,60),Clean(a.Label,240,true));
    }

    void Write(Customer c,ClientFile data)
    {
        if (data.Version!=1 || !Ignore.Equals(c.Name,data.Client) || data.Sites==null || data.Equipment==null ||
            data.Sites.Length>10000 || data.Equipment.Length>50000)
            throw new InvalidDataException(Ui.Pick("Client, format ou taille incompatible.","Incompatible client, format or size."));
        var sites = data.Sites.Select(x=>Clean(x)).ToHashSet(Ignore);
        var assets = data.Equipment.Select(a=>Validate(a ?? throw new InvalidDataException())).ToArray();
        if (assets.Any(a=>!sites.Contains(a.Site)))
            throw new InvalidDataException(Ui.Pick("Site manquant.","Missing site."));
        using var db = Open(c);
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction=tx;
        cmd.CommandText="DELETE FROM assets; DELETE FROM sites;";
        cmd.ExecuteNonQuery();
        cmd.CommandText="INSERT INTO sites VALUES ($site)";
        var site = cmd.Parameters.Add("$site",SqliteType.Text);
        foreach (string value in sites) { site.Value=value; cmd.ExecuteNonQuery(); }
        cmd.CommandText="INSERT INTO assets VALUES ($site,$address,$kind,$label)";
        var address=cmd.Parameters.Add("$address",SqliteType.Text);
        var kind=cmd.Parameters.Add("$kind",SqliteType.Text);
        var label=cmd.Parameters.Add("$label",SqliteType.Text);
        foreach (var a in assets)
        {
            site.Value=a.Site;
            address.Value=a.Address;
            kind.Value=a.Type;
            label.Value=a.Label;
            try { cmd.ExecuteNonQuery(); }
            catch (SqliteException e) when (e.SqliteErrorCode==19)
            { throw new InvalidDataException(Ui.Pick("Adresse déjà enregistrée sur ce site.","Address already registered at this site."),e); }
        }
        tx.Commit();
    }

    public void Put(Asset asset,Asset? replace=null)
    {
        var data=Read(Active);
        asset=Validate(asset);
        if (replace!=null && !data.Equipment.Contains(replace)) throw new InvalidOperationException();
        Write(Active,data with {Sites=[..data.Sites,asset.Site],
            Equipment=[..data.Equipment.Where(x=>x!=replace),asset]});
    }

    public void Remove(Asset asset)
    {
        var data=Read(Active);
        Write(Active,data with { Equipment=data.Equipment.Where(x=>x!=asset).ToArray() });
    }

    public void Site(string? old,string? next)
    {
        var data=Read(Active);
        if (next!=null) next=Clean(next);
        if (next!=null && data.Sites.Any(x=>Ignore.Equals(x,next) && !Ignore.Equals(x,old)))
            throw new InvalidOperationException(Ui.Pick("Site déjà présent.","Site already exists."));
        if (next==null && data.Equipment.Any(a=>Ignore.Equals(a.Site,old)))
            throw new InvalidOperationException(Ui.Pick("Déplacez d’abord les équipements.","Move the equipment first."));
        var sites=data.Sites.Where(s=>!Ignore.Equals(s,old)).ToList();
        if (next!=null) sites.Add(next);
        Write(Active,data with {Sites=sites.ToArray(),Equipment=data.Equipment.Select(a=>
            Ignore.Equals(a.Site,old) ? a with {Site=next!} : a).ToArray()});
    }

    public IEnumerable<Match> Search(bool global,string query,string site,string type)
    {
        string[] words=query.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        foreach (var c in global ? All : new[]{Active})
        foreach (var a in Read(c).Equipment)
        {
            if (site!="" && !Ignore.Equals(a.Site,site)) continue;
            if (!a.Type.Contains(type,StringComparison.OrdinalIgnoreCase)) continue;
            var text=string.Join(" ",c.Name,a.Site,a.Address,a.Type,a.Label);
            if (words.All(word=>text.Contains(word,StringComparison.OrdinalIgnoreCase))) yield return new(c,a);
        }
    }

    public void Export(string file)
    {
        using var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        JsonSerializer.Serialize(output,Read(Active),new JsonSerializerOptions{WriteIndented=true});
    }

    public static ClientFile Parse(string file)
    {
        if (new FileInfo(file).Length>32*1024*1024) throw new InvalidDataException();
        var data=JsonSerializer.Deserialize<ClientFile>(File.ReadAllText(file));
        if (data==null || data.Version!=1 || data.Sites==null || data.Equipment==null)
            throw new InvalidDataException(Ui.Pick("Configuration incompatible.","Incompatible configuration."));
        return data;
    }

    public void Import(ClientFile incoming)
    {
        if (!Ignore.Equals(Active.Name,incoming.Client))
            throw new InvalidDataException(Ui.Pick("Sélectionnez ou créez le client du fichier avant import.","Select or create the client named in the file before importing."));
        var data=Read(Active);
        Write(Active,data with {Sites=[..data.Sites,..incoming.Sites],
            Equipment=data.Equipment.Concat(incoming.Equipment).Distinct().ToArray()});
    }
}
