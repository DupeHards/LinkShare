using LinkShare.Core;
using System.Diagnostics;
using System.Security.Cryptography;

static class ReleaseTests
{
    internal static async Task Run()
    {
        var temp=Directory.CreateTempSubdirectory();
        try
        {
            var data=new byte[1024*1024];
            new Random(91).NextBytes(data);
            string source=Path.Combine(temp.FullName,"sample.bin");
            await using(var stream=File.Create(source))
                for (int i=0;i<64;i++) await stream.WriteAsync(data);
            var target=temp.CreateSubdirectory("out").FullName;
            try
            {
                await Transfer.CopyAsync(source,target,new CancellationToken(true));
                throw new Exception("Cancellation failed");
            }
            catch(OperationCanceledException) {}
            if (Directory.EnumerateFiles(target).Any()) throw new Exception("Partial file");
            using (var stop=new CancellationTokenSource())
            {
                var copy=Transfer.CopyAsync(source,target,stop.Token);
                stop.Cancel();
                try { await copy; }
                catch (OperationCanceledException) {}
                if (Directory.EnumerateFiles(target,"*.partial").Any()) throw new Exception("Abandoned temporary copy");
                // A cached copy can finish before cancellation is requested.
                File.Delete(Path.Combine(target,"sample.bin"));
            }
            var watch=Stopwatch.StartNew();
            await Transfer.CopyAsync(source,target);
            watch.Stop();
            string output=Path.Combine(target,"sample.bin");
            using var input=File.OpenRead(source);
            var hash=Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();
            if (!await Transfer.VerifyAsync(output,hash) || await Transfer.VerifyAsync(output,"invalid"))
                throw new Exception("SHA-256");
            File.AppendAllText(output,"x");
            if (await Transfer.VerifyAsync(output,hash)) throw new Exception("Corruption");
            Console.WriteLine($"OK  Cancellation, integrity and local copy 64 MiB in {watch.Elapsed.TotalMilliseconds:F1} ms");
        }
        finally { temp.Delete(true); }
    }
}
