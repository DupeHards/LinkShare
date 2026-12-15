using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

sealed record Journal(Dictionary<string,Grant> Grants,Dictionary<string,Node> Nodes,List<Audit> Events);
sealed class Space
{
    readonly string folder, file, owner;
    readonly byte[] key, context;
    readonly object gate=new();
    Journal state;

    internal Space(string root,string name,string admin,byte[] secret)
    {
        if (string.IsNullOrWhiteSpace(name) || !CentralLink.ValidPin(admin) || secret.Length!=32)
            throw new InvalidDataException("Configuration");
        owner=admin.ToUpperInvariant();
        context=Encoding.UTF8.GetBytes(name);
        key=secret;
        folder=Directory.CreateDirectory(Path.Combine(root,Convert.ToHexString(SHA256.HashData(context)))).FullName;
        file=Path.Combine(folder,"state.json");
        state=File.Exists(file) ? JsonSerializer.Deserialize<Journal>(File.ReadAllBytes(file))! :
            new(new(),new(),new());
        if (state.Grants.ContainsKey(owner)) throw new InvalidDataException("Duplicate owner");
    }

    internal bool Accepts(string pin)
    {
        lock(gate) return pin==owner || state.Grants.ContainsKey(pin);
    }

    string[] List() => Directory.GetFiles(folder,"*.lsb").Select(p=>Path.GetFileName(p))
        .OrderDescending(StringComparer.Ordinal).ToArray();

    static void Atomic(string path,byte[] bytes)
    {
        File.WriteAllBytes(path+".tmp",bytes);
        File.Move(path+".tmp",path,true);
    }

    string Backup()
    {
        var id=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff",System.Globalization.CultureInfo.InvariantCulture)+".lsb";
        var data=JsonSerializer.SerializeToUtf8Bytes(state);
        var bytes=new byte[data.Length+28];
        RandomNumberGenerator.Fill(bytes.AsSpan(0,12));
        using var cipher=new AesGcm(key,16);
        cipher.Encrypt(bytes.AsSpan(0,12),data,bytes.AsSpan(28),bytes.AsSpan(12,16),context);
        Atomic(Path.Combine(folder,id),bytes);
        foreach (var old in List().Skip(60)) File.Delete(Path.Combine(folder,old));
        return id;
    }

    Journal Restore(string id)
    {
        if (!List().Contains(id)) throw new InvalidDataException();
        var path=Path.Combine(folder,id);
        if (new FileInfo(path).Length>16*1024*1024) throw new InvalidDataException();
        var bytes=File.ReadAllBytes(path);
        if (bytes.Length<28) throw new InvalidDataException();
        var data=new byte[bytes.Length-28];
        using var cipher=new AesGcm(key,16);
        cipher.Decrypt(bytes.AsSpan(0,12),bytes.AsSpan(28),bytes.AsSpan(12,16),data,context);
        return JsonSerializer.Deserialize<Journal>(data) ?? throw new InvalidDataException();
    }

    internal Overview? Execute(string pin,DateTimeOffset expiry,Command cmd)
    {
        lock(gate)
        {
            var now=DateTimeOffset.UtcNow;
            var actor=pin==owner ? new Grant("admin","Owner") : state.Grants.GetValueOrDefault(pin);
            if (actor==null || expiry<=now) return null;
            var next=new Journal(new(state.Grants),new(state.Nodes),new(state.Events));
            if (pin!=owner) next.Grants[pin]=actor with {Expiry=expiry};
            var target=cmd.Target?.ToUpperInvariant() ?? "";
            var admin=actor.Role=="admin";
            var subject="";
            void Log(string action,string detail) => next.Events.Add(new(now,pin,action,detail));
            void Commit()
            {
                if (next.Events.Count>2000) next.Events.RemoveRange(0,next.Events.Count-2000);
                Atomic(file,JsonSerializer.SerializeToUtf8Bytes(next));
                state=next;
            }
            switch(cmd.Action)
            {
                case "report" when actor.Role=="agent":
                    if (cmd.Data is not {FreeGiB:>=0,UptimeMinutes:>=0,Version.Length:>0 and <=32,Smb.Length:>0 and <=32}
                        || cmd.Data.Version.Any(char.IsControl) || cmd.Data.Smb.Any(char.IsControl))
                        throw new InvalidDataException();
                    next.Nodes[pin]=new(actor.Label,now,expiry,cmd.Data);
                    break;
                case "view" when actor.Role!="agent": break;
                case "admin" or "reader" or "agent" or "revoke" when admin:
                    if (!CentralLink.ValidPin(target) || target==owner || target==pin) throw new InvalidDataException();
                    subject=target;
                    if (cmd.Action=="revoke") next.Grants.Remove(target);
                    else
                    {
                        if (string.IsNullOrWhiteSpace(cmd.Label) || cmd.Label.Length>80 || cmd.Label.Any(char.IsControl)
                            || (!next.Grants.ContainsKey(target) && next.Grants.Count>=1000)) throw new InvalidDataException();
                        next.Grants[target]=new(cmd.Action,cmd.Label.Trim());
                    }
                    if (cmd.Action=="agent" && next.Nodes.TryGetValue(target,out var oldNode))
                        next.Nodes[target]=oldNode with {Label=cmd.Label.Trim()};
                    else next.Nodes.Remove(target);
                    break;
                case "backup" when admin: subject=Backup(); break;
                case "restore" when admin:
                    var saved=Restore(cmd.Target!);
                    Log("before-restore",Backup());
                    var combined=saved.Events.Concat(next.Events).Distinct().OrderBy(a=>a.Time).ToArray();
                    next.Events.Clear();
                    next.Events.AddRange(combined);
                    next.Nodes.Clear();
                    foreach(var (id,node) in saved.Nodes)
                        if (next.Grants.GetValueOrDefault(id) is {Role:"agent"} current)
                            next.Nodes[id]=node with { Label=current.Label };
                    subject=cmd.Target!;
                    break;
                default:
                    Log("denied",actor.Role);
                    Commit();
                    return null;
            }
            Log(cmd.Action,subject);
            Commit();
            return actor.Role=="agent" ? new("agent",[]) :
                new(actor.Role,state.Nodes.Values.OrderByDescending(n=>n.Seen).ToArray(),
                    admin ? state.Grants : null,admin ? state.Events.AsEnumerable().Reverse().Take(250).ToArray() : null,
                    admin ? List() : null);
        }
    }

    internal void Daily()
    {
        lock(gate)
        {
            if (!File.Exists(file)) return;
            var day=DateTime.UtcNow.ToString("yyyyMMdd",System.Globalization.CultureInfo.InvariantCulture);
            if (!List().Any(id=>id.StartsWith(day,StringComparison.Ordinal))) Backup();
            foreach(var old in List().Skip(60)) File.Delete(Path.Combine(folder,old));
        }
    }
}
