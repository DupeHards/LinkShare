using LinkShare.Core;
using System.Buffers.Binary;
using System.Text.Json;

internal static class DirectTests
{
    internal static async Task Run()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var root = temp.CreateSubdirectory("Été");
            root.CreateSubdirectory("vide");
            var file = Path.Combine(root.FullName,"données.bin");
            var data = new byte[320000];
            new Random(7).NextBytes(data);
            File.WriteAllBytes(file,data);
            File.WriteAllBytes(Path.Combine(root.FullName,"zéro"),[]);
            var sender = await Parcel.Prepare([root.FullName]);
            using var timeout = new CancellationTokenSource();
            using var wire = new MemoryStream();
            await sender.Offer(wire,default);
            Meter? last = null;
            await sender.MoveData(wire,null,m=>last=m,timeout,()=>true);
            if (last?.Percent != 100 || last.Bytes != data.Length) throw new Exception("Progression incorrecte");
            wire.Position = 0;
            var receiver = await Parcel.ReadOffer(wire,default);
            long start = wire.Position;
            var parent = temp.CreateSubdirectory("destination").FullName;
            string dest = (await receiver.MoveData(wire,parent,null,timeout,()=>true))!;
            if (!File.ReadAllBytes(Path.Combine(dest,"Été","données.bin")).SequenceEqual(data)
                || !Directory.Exists(Path.Combine(dest,"Été","vide"))
                || new FileInfo(Path.Combine(dest,"Été","zéro")).Length != 0)
                throw new Exception("Arborescence incorrecte");
            Console.WriteLine("OK  Arborescence, fichiers vides, Unicode et progression");
            foreach (bool cut in new[]{false,true})
            {
                wire.Position = start;
                wire.GetBuffer()[start] ^= 1;
                if (cut) wire.SetLength(wire.Length-1);
                try { await receiver.MoveData(wire,parent,null,timeout,()=>true); throw new Exception("Transfert invalide accepté"); }
                catch (InvalidDataException) when (!cut) {}
                catch (EndOfStreamException) when (cut) {}
                if (Directory.GetFileSystemEntries(parent).Single() != dest) throw new Exception("Réception partielle conservée");
            }
            Console.WriteLine("OK  Altération SHA-256 et interruption sans résidu");
            foreach (var name in new[]{"../secret","C:/secret","NUL","fichier:flux",@"..\secret","/secret","inconnu/test","abc\u202E.exe","COM¹.txt","test.","test "})
            {
                byte[] json = JsonSerializer.SerializeToUtf8Bytes(new[]{new Entry(name,0,null)});
                using var bad = new MemoryStream();
                byte[] length = new byte[4];
                BinaryPrimitives.WriteInt32BigEndian(length,json.Length);
                bad.Write(length);
                bad.Write(json);
                bad.Position = 0;
                try { await Parcel.ReadOffer(bad,default); throw new Exception("Chemin accepté : "+name); }
                catch (InvalidDataException) {}
            }
            Console.WriteLine("OK  Chemins hors destination, noms réservés et flux alternatifs refusés");
        }
        finally { temp.Delete(true); }
    }
}
