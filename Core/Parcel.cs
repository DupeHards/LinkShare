using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace LinkShare.Core;

public record Entry(string Name, long Size, string? Hash);
public record Meter(long Bytes, long Total, double Rate)
{
    public double Percent => Total == 0 ? 100 : Bytes * 100d / Total;
    public override string ToString() =>
        Ui.Pick($"{Percent:F0} % · {Rate / 1048576:F2} Mio/s · ", $"{Percent:F0}% · {Rate / 1048576:F2} MiB/s · ") +
        (Rate > 0 ? Ui.Pick($"{Math.Ceiling((Total - Bytes) / Rate):N0} s restantes", $"{Math.Ceiling((Total - Bytes) / Rate):N0} s remaining") : Ui.Pick("calcul en cours", "calculating"));
}

public sealed partial class Parcel
{
    const int MaxBytes = 4 * 1024 * 1024;
    readonly string[] sources;
    readonly byte[] header;
    public IReadOnlyList<Entry> Items { get; }
    public long Total { get; }

    Parcel(Entry[] items, string[] paths)
    {
        if (items.Length is 0 or > 10000) throw new InvalidDataException(Ui.Pick("Sélection attendue de 1 à 10 000 éléments.", "Select between 1 and 10,000 items."));
        var known = new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (item == null || string.IsNullOrEmpty(item.Name) || item.Name.Length > 1024 ||
                item.Size < 0 || (item.Hash == null ? item.Size != 0 : item.Hash.Length != 64 || !item.Hash.All(Uri.IsHexDigit)))
                throw new InvalidDataException(Ui.Pick("Description invalide.", "Invalid description."));
            var parts = item.Name.Split('/');
            if (parts.Length > 64 || parts.Any(Invalid) ||
                (parts.Length > 1 && !known.GetValueOrDefault(item.Name[..item.Name.LastIndexOf('/')])) ||
                !known.TryAdd(item.Name,item.Hash == null))
                throw new InvalidDataException(Ui.Pick("Chemin invalide ou en double. Vérifiez les noms sélectionnés.", "Invalid or duplicate path. Check the selected names."));
            if (item.Size>long.MaxValue-Total) throw new InvalidDataException(Ui.Pick("Taille totale invalide.","Invalid total size."));
            Total += item.Size;
        }
        Items = Array.AsReadOnly(items);
        sources = paths;
        header = JsonSerializer.SerializeToUtf8Bytes(items);
        if (header.Length > MaxBytes) throw new InvalidDataException(Ui.Pick("Liste de fichiers trop longue.", "The file list is too long."));
    }

    static bool Invalid(string part)
    {
        if (part.Length is 0 or > 255 || part.EndsWith('.') || part.EndsWith(' ') ||
            part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || part.Any(c=>char.IsControl(c) || c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069')) return true;
        var stem = part.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is "CON" or "NUL" or "PRN" or "AUX" or "CONIN$" or "CONOUT$" ||
            (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && "0123456789¹²³".Contains(stem[3]));
    }

    public static async Task<Parcel> Prepare(IEnumerable<string> roots, CancellationToken token = default)
    {
        List<Entry> items = [];
        List<string> paths = [];
        async Task Visit(string path,string name,int depth)
        {
            token.ThrowIfCancellationRequested();
            if (items.Count >= 10000 || depth > 64 || name.Length > 1024)
                throw new IOException(Ui.Pick("Sélection trop grande ou trop profonde.", "Too many items or levels."));
            var attrs = File.GetAttributes(path);
            if (attrs.HasFlag(FileAttributes.ReparsePoint)) throw new IOException(Ui.Pick("Lien ou jonction non pris en charge : ", "Unsupported link or junction: ") + name);
            paths.Add(path);
            if (attrs.HasFlag(FileAttributes.Directory))
            {
                items.Add(new(name,0,null));
                foreach (string child in Directory.EnumerateFileSystemEntries(path))
                    await Visit(child,name+"/"+Path.GetFileName(child),depth+1);
            }
            else
            {
                using var input = File.OpenRead(path);
                items.Add(new(name,input.Length,Convert.ToHexString(await SHA256.HashDataAsync(input,token))));
            }
        }
        foreach (string root in roots)
        {
            string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            if (Path.GetFileName(path).Length == 0) throw new IOException(Ui.Pick("Sélectionnez un dossier dans le lecteur.", "Select a folder on the drive."));
            await Visit(path,Path.GetFileName(path),1);
        }
        return new(items.ToArray(),paths.ToArray());
    }

    internal async Task Offer(Stream stream,CancellationToken token)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length,header.Length);
        await stream.WriteAsync(length,token);
        await stream.WriteAsync(header,token);
    }

    internal static async Task<Parcel> ReadOffer(Stream stream,CancellationToken token)
    {
        var length = new byte[4];
        await stream.ReadExactlyAsync(length,token);
        int size = BinaryPrimitives.ReadInt32BigEndian(length);
        if (size is <= 0 or > MaxBytes) throw new InvalidDataException();
        var data = new byte[size];
        await stream.ReadExactlyAsync(data,token);
        return new(JsonSerializer.Deserialize<Entry[]>(data) ?? throw new InvalidDataException(),[]);
    }

    internal async Task<string?> MoveData(Stream stream,string? folder,Action<Meter>? report,
        CancellationTokenSource timeout,Func<bool> trusted)
    {
        var token = timeout.Token;
        string? stage = null;
        var clock = Stopwatch.StartNew();
        long bytes = 0, last = -300;
        var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(128 * 1024);
        void Check()
        {
            token.ThrowIfCancellationRequested();
            if (!trusted()) throw new IOException(Ui.Pick("Association révoquée.", "Pairing revoked."));
        }
        try
        {
            Check();
            if (folder != null)
            {
                if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder)) throw new DirectoryNotFoundException();
                string path = Path.Combine(folder,".linkshare-"+Guid.NewGuid().ToString("N")+".partial");
                Directory.CreateDirectory(path);
                stage = path;
            }
            for (int i=0;i<Items.Count;i++)
            {
                Check();
                var item = Items[i];
                string file = stage == null ? sources[i] : Path.Combine(stage,item.Name);
                if (item.Hash == null)
                {
                    if (stage != null) Directory.CreateDirectory(file);
                    continue;
                }
                using var local = stage == null ? File.OpenRead(file) : new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                if (stage == null && local.Length != item.Size) throw new IOException(Ui.Pick("Taille modifiée : ", "Size changed: ")+item.Name);
                Stream input = stage == null ? local : stream;
                Stream output = stage == null ? stream : local;
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long remaining = item.Size;
                while (remaining > 0)
                {
                    Check();
                    timeout.CancelAfter(TimeSpan.FromSeconds(60));
                    int count = await input.ReadAsync(buffer.AsMemory(0,(int)Math.Min(remaining,buffer.Length)),token);
                    if (count == 0) throw new EndOfStreamException(Ui.Pick("Transfert interrompu.", "Transfer interrupted."));
                    hash.AppendData(buffer,0,count);
                    await output.WriteAsync(buffer.AsMemory(0,count),token);
                    remaining -= count;
                    bytes += count;
                    if (clock.ElapsedMilliseconds - last >= 250)
                    {
                        last = clock.ElapsedMilliseconds;
                        report?.Invoke(new(bytes,Total,bytes/Math.Max(.001,clock.Elapsed.TotalSeconds)));
                    }
                }
                if (Convert.ToHexString(hash.GetHashAndReset()) != item.Hash)
                    throw new InvalidDataException(Ui.Pick("Échec SHA-256 : ", "SHA-256 mismatch: ")+item.Name);
            }
            Check();
            report?.Invoke(new(bytes,Total,bytes/Math.Max(.001,clock.Elapsed.TotalSeconds)));
            if (stage == null) return null;
            string final = Path.Combine(folder!,"LinkShare-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..8]);
            Directory.Move(stage,final);
            stage = null;
            return final;
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(buffer,clearArray:true);
            if (stage != null) Directory.Delete(stage,true);
        }
    }
}
