using System.Xml.Linq;
using Microsoft.Data.Sqlite;

namespace LinkShare.Core;

public record Station(string Client, string Site, string Host);

public sealed class Inventory
{
    static Inventory() => SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
    private readonly string connectionString;

    public Inventory(string folder)
    {
        Directory.CreateDirectory(folder);
        connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(folder, "inventaire.db"), Pooling = false
        }.ToString();
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "PRAGMA user_version";
        var version = Convert.ToInt32(cmd.ExecuteScalar());
        if (version == 1) return;
        if (version != 0) throw new InvalidDataException(Ui.Pick("Version de base inconnue.", "Unknown database version."));
        cmd.CommandText = """
            CREATE TABLE stations (
                client TEXT NOT NULL COLLATE ORDINAL_CI,
                site TEXT NOT NULL COLLATE ORDINAL_CI,
                host TEXT NOT NULL COLLATE ORDINAL_CI,
                UNIQUE(client,site,host)
            );
            """;
        cmd.ExecuteNonQuery();
        string xml = Path.Combine(folder, "inventaire.xml");
        if (File.Exists(xml))
        {
            var root = XElement.Load(xml);
            if (root.Name != "inventaire") throw new InvalidDataException(Ui.Pick("Inventaire XML invalide.", "Invalid inventory XML."));
            foreach (var node in root.Elements())
            {
                if (node.Name != "poste") throw new InvalidDataException(Ui.Pick("Élément XML inconnu.", "Unknown XML element."));
                Insert(db, tx, new((string?)node.Attribute("client") ?? "",
                    (string?)node.Attribute("site") ?? "", (string?)node.Attribute("hote") ?? ""));
            }
        }
        cmd.CommandText = "PRAGMA user_version=1";
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        db.Open();
        db.CreateCollation("ORDINAL_CI", StringComparer.OrdinalIgnoreCase.Compare);
        return db;
    }

    public List<Station> All()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT client,site,host FROM stations ORDER BY rowid";
        using var rows = cmd.ExecuteReader();
        var result = new List<Station>();
        while (rows.Read()) result.Add(new(rows.GetString(0), rows.GetString(1), rows.GetString(2)));
        return result;
    }

    public void Add(Station s)
    {
        using var db = Open();
        Insert(db, null, s);
    }

    private static void Insert(SqliteConnection db, SqliteTransaction? tx, Station s)
    {
        if (string.IsNullOrWhiteSpace(s.Client) || string.IsNullOrWhiteSpace(s.Site)
            || Uri.CheckHostName(s.Host.Trim()) == UriHostNameType.Unknown)
            throw new ArgumentException(Ui.Pick("Indiquez un client, un site et un nom DNS ou une IP valide.", "Enter a client, a site and a valid DNS name or IP address."));
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO stations VALUES ($c,$s,$h)";
        Bind(cmd, s);
        try { cmd.ExecuteNonQuery(); }
        catch (SqliteException e) when (e.SqliteExtendedErrorCode == 2067)
        { throw new InvalidOperationException(Ui.Pick("Ce poste existe déjà sur ce site.", "This computer is already registered at this site."), e); }
    }

    private static void Bind(SqliteCommand cmd, Station s)
    {
        cmd.Parameters.AddWithValue("$c", s.Client.Trim());
        cmd.Parameters.AddWithValue("$s", s.Site.Trim());
        cmd.Parameters.AddWithValue("$h", s.Host.Trim());
    }

    public void Remove(Station s)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "DELETE FROM stations WHERE client=$c AND site=$s AND host=$h";
        Bind(cmd, s);
        cmd.ExecuteNonQuery();
    }
}
