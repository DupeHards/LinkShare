using LinkShare.Core;
using System.Buffers.Binary;
using System.Diagnostics;

internal static class ResumeTests
{
    internal static async Task Run()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var data = new byte[200000];
            new Random(11).NextBytes(data);
            string file = Path.Combine(temp.FullName,"test.bin");
            File.WriteAllBytes(file,data);
            var parcel = await Parcel.Prepare([file]);
            var cache = Path.Combine(temp.FullName,parcel.Key+".part");
            using var timeout = new CancellationTokenSource(10000);
            using var first = new MemoryStream();
            first.Write(new byte[8]);
            first.Position = 0;
            var flow = new Flow { Paused = true, KiB = 256 };
            var send = parcel.Upload(first,flow,_=>{},timeout,()=>true);
            await Task.Delay(150);
            if (send.IsCompleted || first.Length != 16) throw new Exception("Données pendant la pause");
            var timer = Stopwatch.StartNew();
            flow.Paused = false;
            await send;
            if (timer.ElapsedMilliseconds < 700) throw new Exception("Débit non limité");
            Console.WriteLine("OK  Pause, maintien de session et limitation de débit");
            first.SetLength(102000);
            first.Position = 0;
            try
            {
                await parcel.Download(first,cache,temp.FullName,_=>{},timeout,()=>true);
                throw new Exception("Coupure ignorée");
            }
            catch (EndOfStreamException) {}
            long saved = new FileInfo(cache).Length;
            if (saved != 98304) throw new Exception("Position incorrecte "+saved);
            var restart = await Parcel.Prepare([file]);
            if (parcel.Key != restart.Key) throw new Exception("Lot non reconnu");
            using var second = new MemoryStream();
            byte[] offset = new byte[8];
            BinaryPrimitives.WriteInt64BigEndian(offset,saved);
            second.Write(offset);
            second.Position = 0;
            await restart.Upload(second,new Flow(),_=>{},timeout,()=>true);
            if (second.Length != 8 + 16 + data.Length-saved) throw new Exception("Octets retransmis");
            second.Position = 0;
            var folder = await restart.Download(second,cache,temp.FullName,_=>{},timeout,()=>true);
            if (File.Exists(cache) || !File.ReadAllBytes(Path.Combine(folder,"test.bin")).SequenceEqual(data))
                throw new Exception("Reprise incorrecte");
            Console.WriteLine("OK  Reprise après coupure à 98 304 octets, SHA-256 et nettoyage");
            var journal = new History(temp.FullName);
            journal.Add("Envoi",new Peer("localhost","A"),parcel,"OK");
            journal.Add("Réception",new Peer("localhost","B"),parcel,"Refusé");
            var rows = new History(temp.FullName).Recent();
            if (rows.Count != 2 || rows[0].Status != "Refusé" || rows[1].Bytes != data.Length)
                throw new Exception("Historique incohérent");
            Console.WriteLine("OK  Historique SQLite après réouverture");
        }
        finally { temp.Delete(true); }
    }
}
