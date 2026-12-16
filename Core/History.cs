using Microsoft.Data.Sqlite;

namespace LinkShare.Core;

public record Receipt(string Date,string Direction,string Address,string Names,long Bytes,string Status);

public sealed class History
{
    readonly string connection;
    public History(string folder)
    {
        connection = new SqliteConnectionStringBuilder {
            DataSource = Path.Combine(folder,"historique.db"), Pooling = false
        }.ToString();
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "CREATE TABLE IF NOT EXISTS transfers (stamp TEXT, direction TEXT, address TEXT, names TEXT, bytes INTEGER, status TEXT)";
        cmd.ExecuteNonQuery();
    }

    SqliteConnection Open()
    {
        var db = new SqliteConnection(connection);
        db.Open();
        return db;
    }

    public void Add(string direction,Peer peer,Parcel parcel,string status)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT INTO transfers VALUES ($date,$direction,$peer,$names,$size,$status)";
        cmd.Parameters.AddWithValue("$date",DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        cmd.Parameters.AddWithValue("$direction",direction);
        cmd.Parameters.AddWithValue("$peer",peer.Address);
        cmd.Parameters.AddWithValue("$names",string.Join(", ",parcel.Items.Where(x => !x.Name.Contains('/')).Select(x=>x.Name)));
        cmd.Parameters.AddWithValue("$size",parcel.Total);
        cmd.Parameters.AddWithValue("$status",status);
        cmd.ExecuteNonQuery();
    }

    public List<Receipt> Recent()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT * FROM transfers ORDER BY rowid DESC LIMIT 500";
        using var rows = cmd.ExecuteReader();
        List<Receipt> result = [];
        while (rows.Read()) result.Add(new(rows.GetString(0),rows.GetString(1),rows.GetString(2),
            rows.GetString(3),rows.GetInt64(4),rows.GetString(5)));
        return result;
    }
}
