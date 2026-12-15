using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace LinkShare.Core;

public static class EffectiveAccess
{
    [StructLayout(LayoutKind.Sequential)]
    struct Request
    {
        public uint Desired;
        public IntPtr Principal,ObjectTypes;
        public uint Count;
        public IntPtr Arguments;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Reply
    {
        public uint Count;
        public IntPtr Granted,Sacl,Error;
    }

    [DllImport("authz",SetLastError=true,CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool AuthzInitializeResourceManager(uint flags,IntPtr access,IntPtr groups,
        IntPtr free,string name,out IntPtr manager);
    [DllImport("authz",SetLastError=true)]
    static extern bool AuthzInitializeContextFromSid(uint flags,byte[] sid,IntPtr manager,
        IntPtr expiration,long identifier,IntPtr args,out IntPtr context);
    [DllImport("authz",SetLastError=true)]
    static extern bool AuthzAccessCheck(uint flags,IntPtr context,ref Request request,
        IntPtr audit,byte[] descriptor,IntPtr optional,uint count,ref Reply reply,IntPtr results);
    [DllImport("authz")] static extern bool AuthzFreeContext(IntPtr context);
    [DllImport("authz")] static extern bool AuthzFreeResourceManager(IntPtr manager);
    [DllImport("advapi32",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool LookupAccountSid(string? system,byte[] sid,StringBuilder name,ref int length,
        StringBuilder domain,ref int domainLength,out int type);

    public static string Describe(int mask)
    {
        if ((mask & 0x1f01ff) == 0x1f01ff) return Ui.Pick("Contrôle total", "Full control");
        var rights = new List<string>();
        foreach (var (bit,label) in new[]{ (1,Ui.Pick("Lister", "List folder")),(2,Ui.Pick("Créer fichier", "Create file")),(4,Ui.Pick("Créer dossier", "Create folder")),
            (32,Ui.Pick("Traverser", "Traverse")),(64,Ui.Pick("Supprimer enfants", "Delete children")),(65536,Ui.Pick("Supprimer", "Delete")),(262144,Ui.Pick("Modifier droits", "Change permissions")),(524288,Ui.Pick("Propriétaire", "Take ownership")) })
            if ((mask & bit) != 0) rights.Add(label);
        return (rights.Count == 0 ? Ui.Pick("Aucun droit principal", "No primary rights") : string.Join(", ",rights)) + $" (0x{mask:X})";
    }

    static int ReadMask(IntPtr context,string sddl)
    {
        var sd = new RawSecurityDescriptor(sddl);
        sd.Owner ??= new SecurityIdentifier(WellKnownSidType.NullSid,null);
        sd.Group ??= new SecurityIdentifier(WellKnownSidType.NullSid,null);
        if (sd.DiscretionaryAcl != null)
            foreach (GenericAce ace in sd.DiscretionaryAcl)
            {
                if (ace is not CommonAce a || a.IsCallback)
                    throw new InvalidOperationException(Ui.Pick("Règle avancée. Contrôlez les droits dans Windows.", "Advanced rule. Check permissions in Windows."));
                int mask = a.AccessMask & 0x0fffffff;
                if ((a.AccessMask & int.MinValue) != 0) mask |= 0x120089;
                if ((a.AccessMask & 0x40000000) != 0) mask |= 0x120116;
                if ((a.AccessMask & 0x20000000) != 0) mask |= 0x1200a0;
                if ((a.AccessMask & 0x10000000) != 0) mask |= 0x1f01ff;
                a.AccessMask = mask;
            }
        byte[] bytes = new byte[sd.BinaryLength];
        sd.GetBinaryForm(bytes,0);
        var request = new Request { Desired=0x02000000 };
        IntPtr memory = Marshal.AllocHGlobal(8);
        var reply = new Reply { Count=1, Granted=memory, Error=memory+4 };
        try
        {
            if (!AuthzAccessCheck(0,context,ref request,IntPtr.Zero,bytes,IntPtr.Zero,0,ref reply,IntPtr.Zero))
                throw new Win32Exception();
            int error = Marshal.ReadInt32(reply.Error);
            if (error == 5) return 0;
            if (error != 0) throw new Win32Exception(error);
            return Marshal.ReadInt32(reply.Granted);
        }
        finally { Marshal.FreeHGlobal(memory); }
    }

    public static (int Smb,int Ntfs,int Combined) Evaluate(ShareSnapshot share,SecurityIdentifier account)
    {
        var sid = new byte[account.BinaryLength];
        account.GetBinaryForm(sid,0);
        int n=512,d=512;
        if (!LookupAccountSid(null,sid,new StringBuilder(n),ref n,new StringBuilder(d),ref d,out var type))
            throw new Win32Exception();
        if (type != 1) throw new ArgumentException(Ui.Pick("Utilisez un compte utilisateur pour le calcul, pas un groupe.", "Choose a user account for this calculation, not a group."));
        if (!AuthzInitializeResourceManager(1,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,"LinkShare",out var manager))
            throw new Win32Exception();
        try
        {
            if (!AuthzInitializeContextFromSid(0,sid,manager,IntPtr.Zero,0,IntPtr.Zero,out var context))
                throw new Win32Exception();
            try
            {
                int smb = ReadMask(context,share.Smb);
                int ntfs = ReadMask(context,share.Ntfs);
                return (smb,ntfs,smb & ntfs);
            }
            finally { AuthzFreeContext(context); }
        }
        finally { AuthzFreeResourceManager(manager); }
    }
}
