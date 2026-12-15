using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;

namespace LinkShare.Core;

public sealed class Flow
{
    public volatile bool Paused;
    public volatile int KiB;
    readonly SemaphoreSlim throttle = new(1);

    internal async Task Wait(int bytes, Func<Task> heartbeat,CancellationToken token)
    {
        while (Paused)
        {
            await heartbeat();
            await Task.Delay(500,token);
        }
        if (KiB <= 0) return;
        await throttle.WaitAsync(token);
        try
        {
            double left = bytes;
            while (left > 0 && KiB > 0)
            {
                int speed = Math.Max(1,KiB);
                double seconds = Math.Min(.5,left/(1024d*speed));
                await Task.Delay(TimeSpan.FromSeconds(seconds),token);
                left -= seconds * 1024 * speed;
                if (left < .001) break;
                await heartbeat();
            }
        }
        finally { throttle.Release(); }
    }
}

public sealed partial class Parcel
{
    internal string Key => Convert.ToHexString(SHA256.HashData(header));
    const int Chunk = 65536;

    static byte[] Frame(long value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(bytes,value);
        return bytes;
    }

    static async Task<long> ReadNumber(Stream stream,CancellationToken token)
    {
        byte[] bytes = new byte[8];
        await stream.ReadExactlyAsync(bytes,token);
        return BinaryPrimitives.ReadInt64BigEndian(bytes);
    }

    internal async Task Upload(Stream stream,Flow flow,Action<string> report,
        CancellationTokenSource timeout,Func<bool> trusted)
    {
        var token = timeout.Token;
        long start = await ReadNumber(stream,token);
        if (start < 0 || start > Total) throw new InvalidDataException(Ui.Pick("Position de reprise invalide.", "Invalid resume position."));
        long skip = start, sent = start, last = -300;
        if (start > 0) report(Ui.Pick($"Reprise à {start:N0} octets", $"Resuming at {start:N0} bytes"));
        var watch = Stopwatch.StartNew();
        byte[] buffer = new byte[Chunk];
        async Task Pulse()
        {
            timeout.CancelAfter(60000);
            await stream.WriteAsync(Frame(0),token);
        }
        for (int i=0;i<Items.Count;i++)
        {
            var entry = Items[i];
            if (skip >= entry.Size) { skip -= entry.Size; continue; }
            using var input = File.OpenRead(sources[i]);
            if (input.Length != entry.Size) throw new InvalidDataException(Ui.Pick("Fichier modifié.", "File changed."));
            input.Position = skip;
            skip = 0;
            while (input.Position < entry.Size)
            {
                timeout.CancelAfter(60000);
                int max = flow.KiB > 0 ? Math.Clamp(flow.KiB * 128,128,Chunk) : Chunk;
                int n = await input.ReadAsync(buffer.AsMemory(0,max),token);
                if (n == 0) throw new EndOfStreamException();
                await flow.Wait(n,Pulse,token);
                if (!trusted()) throw new InvalidOperationException(Ui.Pick("Association révoquée.", "Pairing revoked."));
                await stream.WriteAsync(Frame(n),token);
                await stream.WriteAsync(buffer.AsMemory(0,n),token);
                sent += n;
                if (watch.ElapsedMilliseconds - last >= 250)
                {
                    last = watch.ElapsedMilliseconds;
                    report(new Meter(sent,Total,(sent-start)/Math.Max(.001,watch.Elapsed.TotalSeconds)).ToString());
                }
            }
        }
        report(Ui.Pick("Vérification à destination", "Verifying at destination"));
    }

    internal async Task<string> Download(Stream stream,string cache,string folder,
        Action<string> report,CancellationTokenSource timeout,Func<bool> trusted)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
        bool discard = false;
        try
        {
            using var partial = new FileStream(cache,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            if (partial.Length > Total) partial.SetLength(0);
            long start = partial.Position = partial.Length;
            var token = timeout.Token;
            await stream.WriteAsync(Frame(start),token);
            var watch = Stopwatch.StartNew();
            long last = -300;
            var buffer = new byte[Chunk];
            while (partial.Position < Total)
            {
                if (!trusted()) throw new InvalidOperationException(Ui.Pick("Association révoquée.", "Pairing revoked."));
                timeout.CancelAfter(60000);
                long count = await ReadNumber(stream,token);
                if (count < 0 || count > Chunk || count > Total-partial.Position)
                    throw new InvalidDataException(Ui.Pick("Bloc invalide.", "Invalid block."));
                if (count != 0)
                {
                    await stream.ReadExactlyAsync(buffer.AsMemory(0,(int)count),token);
                    await partial.WriteAsync(buffer.AsMemory(0,(int)count),token);
                }
                if (watch.ElapsedMilliseconds-last >= 250)
                {
                    last = watch.ElapsedMilliseconds;
                    report(count == 0 ? Ui.Pick("En pause", "Paused") : new Meter(partial.Position,Total,
                        (partial.Position-start)/Math.Max(.001,watch.Elapsed.TotalSeconds)).ToString());
                }
            }
            report(Ui.Pick("Vérification SHA-256", "Checking SHA-256"));
            partial.Position = 0;
            string result = (await MoveData(partial,folder,null,timeout,trusted))!;
            discard = true;
            return result;
        }
        catch (InvalidDataException) { discard = true; throw; }
        finally { if (discard) File.Delete(cache); }
    }
}
