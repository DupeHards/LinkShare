using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using LinkShare.Core;

internal static class ShareTests
{
    static void Check(bool success,string label)
    {
        if (!success) throw new Exception(label);
        Console.WriteLine("OK  "+label);
    }

    public static void Run(bool live)
    {
        var temp = Directory.CreateTempSubdirectory("LinkShareTest-");
        try
        {
            using var user = WindowsIdentity.GetCurrent();
            SecurityIdentifier sid = user.User!;
            var everyone = new SecurityIdentifier(WellKnownSidType.WorldSid,null);
            foreach (var name in new[]{"","ADMIN$","C$","IPC$","a/b","a?b","..","abc."})
            {
                try { ShareAdmin.ValidateName(name); throw new Exception("Nom accepté : "+name); }
                catch (ArgumentException) {}
            }
            string original = $"D:(D;;0x2;;;{sid})(A;;FA;;;{sid})(A;;FR;;;WD)(A;ID;FR;;;{sid})";
            string changed = ShareAdmin.ChangeAcl(original,sid,Permission.Read,true,true);
            var acl = new RawSecurityDescriptor(changed).DiscretionaryAcl!.Cast<CommonAce>().ToArray();
            Check(acl.Length == 4 && acl.Any(x=>x.IsInherited) && acl.Any(x=>x.AceType==AceType.AccessDenied)
                && acl.Any(x=>x.SecurityIdentifier==everyone) && acl.Any(x=>x.InheritanceFlags== (InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit)),
                "Règles héritées, refus et groupes conservés");
            string removed = ShareAdmin.ChangeAcl(changed,sid,Permission.Remove,true,false);
            Check(new RawSecurityDescriptor(removed).DiscretionaryAcl!.Count==3,"Retrait ciblé");
            var snapshot = new ShareSnapshot(Environment.MachineName,"Test",temp.FullName,"Exemple",
                ShareAdmin.NewAcl(sid,Permission.Read),original,uint.MaxValue,DateTimeOffset.Now);
            var file = ShareAdmin.Backup(temp.FullName,[snapshot]);
            Check(JsonSerializer.Deserialize<ShareSnapshot[]>(File.ReadAllText(file))!.Single()==snapshot,"Sauvegarde JSON complète");
            if (!live) return;
            Check(ShareAdmin.Resolve(user.Name)==sid,"Résolution du compte Windows");
            var rights = EffectiveAccess.Evaluate(snapshot,sid);
            Check((rights.Combined & 1)!=0 && (rights.Combined & 2)==0,"Intersection SMB et NTFS avec Authz");
            string nameTest = "LinkShareTest"+Guid.NewGuid().ToString("N");
            ShareAdmin.Create(nameTest,temp.FullName,"Initial",sid,Permission.Read);
            try
            {
                var current = ShareAdmin.Read(nameTest);
                Check(current.Path==temp.FullName && current.Description=="Initial","Création et lecture SMB");
                DriveTests.Live(nameTest);
                ShareAdmin.Describe(current,"Changed");
                var modified = ShareAdmin.Read(nameTest);
                Check(modified.Description=="Changed","Modification de description SMB");
                try { ShareAdmin.Verify(current); throw new Exception("Configuration périmée acceptée"); }
                catch (IOException) {}
                ShareAdmin.ApplyAcl(modified,ShareAdmin.ChangeAcl(modified.Smb,sid,Permission.Change,false,false),false);
                modified = ShareAdmin.Read(nameTest);
                Check((EffectiveAccess.Evaluate(modified,sid).Smb & 2)!=0,"Modification des droits SMB");
                ShareAdmin.ApplyAcl(modified,ShareAdmin.ChangeAcl(modified.Ntfs,sid,Permission.Full,true,false),true);
                Check(new RawSecurityDescriptor(ShareAdmin.Read(nameTest).Ntfs).DiscretionaryAcl!.Cast<CommonAce>()
                    .Any(a=>a.SecurityIdentifier==sid && !a.IsInherited),"Modification NTFS du dossier temporaire");
            }
            finally { ShareAdmin.Remove(ShareAdmin.Read(nameTest)); }
            Check(File.Exists(file),"Suppression du partage avec conservation du dossier");
        }
        finally { temp.Delete(true); }
    }
}
