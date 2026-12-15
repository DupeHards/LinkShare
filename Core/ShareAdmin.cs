using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;

namespace LinkShare.Core;

public record ShareSnapshot(string Host,string Name,string Path,string Description,
    string Smb,string Ntfs,uint MaxUsers,DateTimeOffset Captured);
public enum Permission { Read, Change, Full, Remove }

public static class ShareAdmin
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Info
    {
        public string Name;
        public uint Type;
        public string? Remark;
        public uint Permissions,MaxUses,CurrentUses;
        public string Path;
        public IntPtr Password;
        public uint Reserved;
        public IntPtr Descriptor;
    }

    [DllImport("netapi32",CharSet=CharSet.Unicode)]
    static extern int NetShareGetInfo(string? server,string name,int level,out IntPtr buffer);
    [DllImport("netapi32",CharSet=CharSet.Unicode)]
    static extern int NetShareAdd(string? server,int level,ref Info info,out int error);
    [DllImport("netapi32",CharSet=CharSet.Unicode)]
    static extern int NetShareSetInfo(string? server,string name,int level,ref IntPtr value,out int error);
    [StructLayout(LayoutKind.Sequential)]
    struct SecurityInfo { public uint Reserved; public IntPtr Descriptor; }
    [DllImport("netapi32",CharSet=CharSet.Unicode)]
    static extern int NetShareSetInfo(string? server,string name,int level,ref SecurityInfo value,out int error);
    [DllImport("netapi32",CharSet=CharSet.Unicode)]
    static extern int NetShareDel(string? server,string name,int reserved);
    [DllImport("netapi32")]
    static extern int NetApiBufferFree(IntPtr buffer);
    [DllImport("advapi32")]
    static extern uint GetSecurityDescriptorLength(IntPtr descriptor);

    const AccessControlSections Sections = AccessControlSections.Access | AccessControlSections.Owner | AccessControlSections.Group;
    static void Check(int status)
    {
        if (status != 0) throw new Win32Exception(status);
    }

    public static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || name != name.Trim() ||
            name is "." or ".." || name.EndsWith('$') || name.EndsWith('.') ||
            name.IndexOfAny("\"/\\[]:|<>+=;,?*".ToCharArray()) >= 0 || name.Any(char.IsControl))
            throw new ArgumentException(Ui.Pick("Nom de partage invalide ou réservé.", "Invalid or reserved share name."));
    }

    public static string LocalFolder(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.Length < 4 || path[1] != ':' || !Directory.Exists(path))
            throw new ArgumentException(Ui.Pick("Sélectionnez un dossier local existant, hors racine.", "Select an existing local folder below the drive root."));
        var dir = new DirectoryInfo(path);
        if (dir.Parent == null || new DriveInfo(dir.Root.FullName).DriveType != DriveType.Fixed)
            throw new ArgumentException(Ui.Pick("Un dossier de disque local fixe est requis.", "A folder on a fixed local drive is required."));
        for (var p = dir; p != null; p = p.Parent)
            if (p.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException(Ui.Pick("Les liens et jonctions ne sont pas pris en charge.", "Links and junctions are not supported."));
        return Path.TrimEndingDirectorySeparator(dir.FullName);
    }

    public static SecurityIdentifier Resolve(string account)
    {
        var name = account.Trim();
        if (name.Length == 0) throw new ArgumentException(Ui.Pick(@"Indiquez DOMAINE\compte ou POSTE\compte.", @"Enter DOMAIN\account or COMPUTER\account."));
        return (SecurityIdentifier)new NTAccount(name).Translate(typeof(SecurityIdentifier));
    }

    public static string Display(SecurityIdentifier sid)
    {
        try { return sid.Translate(typeof(NTAccount)).Value; }
        catch (IdentityNotMappedException) { return sid.Value; }
    }

    public static ShareSnapshot Read(string name)
    {
        Check(NetShareGetInfo(null,name,502,out var ptr));
        try
        {
            var info = Marshal.PtrToStructure<Info>(ptr);
            if (info.Type != 0 || info.Descriptor == IntPtr.Zero)
                throw new InvalidOperationException(Ui.Pick("Partage spécial ou descripteur non disponible.", "Special share or security descriptor unavailable."));
            var bytes = new byte[GetSecurityDescriptorLength(info.Descriptor)];
            Marshal.Copy(info.Descriptor,bytes,0,bytes.Length);
            var sd = new RawSecurityDescriptor(bytes,0);
            var ntfs = new DirectoryInfo(info.Path).GetAccessControl(Sections);
            return new(Environment.MachineName,info.Name,info.Path,info.Remark ?? "",
                sd.GetSddlForm(Sections),ntfs.GetSecurityDescriptorSddlForm(Sections),info.MaxUses,DateTimeOffset.Now);
        }
        finally { NetApiBufferFree(ptr); }
    }

    public static int Mask(Permission level) => level switch {
        Permission.Read => 0x1200a9, Permission.Change => 0x1301bf,
        Permission.Full => 0x1f01ff, _ => throw new ArgumentOutOfRangeException(nameof(level))
    };

    public static string NewAcl(SecurityIdentifier sid,Permission level) =>
        $"D:(A;;0x{Mask(level):X};;;{sid.Value})";

    public static string ChangeAcl(string sddl,SecurityIdentifier sid,Permission level,bool folder,bool propagate)
    {
        var raw = new RawSecurityDescriptor(sddl);
        if (raw.DiscretionaryAcl == null) throw new InvalidOperationException(Ui.Pick("DACL absente. Modification non prise en charge.", "Missing DACL. Editing is not supported."));
        var sd = new CommonSecurityDescriptor(folder,false,raw);
        var acl = sd.DiscretionaryAcl ?? throw new InvalidOperationException(Ui.Pick("DACL absente.", "Missing DACL."));
        if (!acl.IsCanonical) throw new InvalidOperationException(Ui.Pick("Ordre des règles non standard.", "Nonstandard rule order."));
        foreach (GenericAce ace in acl)
            if (ace is QualifiedAce q && q.SecurityIdentifier == sid && !q.IsInherited &&
                q.AceQualifier == AceQualifier.AccessAllowed && q.AceType != AceType.AccessAllowed)
                throw new InvalidOperationException(Ui.Pick("Règle avancée à gérer dans Windows.", "Manage this advanced rule in Windows."));
        var existing = acl.Cast<GenericAce>().OfType<CommonAce>().Where(a =>
            a.SecurityIdentifier == sid && a.AceType == AceType.AccessAllowed && !a.IsInherited).ToList();
        if (existing.Count == 0 && level == Permission.Remove)
            throw new InvalidOperationException(Ui.Pick("Aucune autorisation explicite à retirer.", "No explicit allow entries to remove."));
        foreach (var a in existing)
            acl.RemoveAccessSpecific(AccessControlType.Allow,sid,a.AccessMask,a.InheritanceFlags,a.PropagationFlags);
        if (level != Permission.Remove)
        {
            var flags = folder && propagate ? InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit : InheritanceFlags.None;
            acl.AddAccess(AccessControlType.Allow,sid,Mask(level),flags,PropagationFlags.None);
        }
        return sd.GetSddlForm(Sections);
    }

    static IntPtr Allocate(string sddl)
    {
        var sd = new RawSecurityDescriptor(sddl);
        var bytes = new byte[sd.BinaryLength];
        sd.GetBinaryForm(bytes,0);
        var ptr = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes,0,ptr,bytes.Length);
        return ptr;
    }

    public static void Create(string name,string path,string description,SecurityIdentifier sid,Permission level)
    {
        ValidateName(name);
        path = LocalFolder(path);
        var info = new Info { Name=name, Path=path, Remark=description, MaxUses=uint.MaxValue,
            Descriptor=Allocate(NewAcl(sid,level)) };
        try { Check(NetShareAdd(null,502,ref info,out _)); }
        finally { Marshal.FreeHGlobal(info.Descriptor); }
    }

    public static void Verify(ShareSnapshot before)
    {
        ValidateName(before.Name);
        var current = Read(before.Name);
        if (before != (current with { Captured=before.Captured }))
            throw new IOException(Ui.Pick("Configuration modifiée depuis la lecture. Actualisez le partage.", "Configuration changed since loading. Refresh the share."));
    }

    public static void Describe(ShareSnapshot before,string text)
    {
        Verify(before);
        var ptr = Marshal.StringToHGlobalUni(text);
        try { Check(NetShareSetInfo(null,before.Name,1004,ref ptr,out _)); }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    public static void ApplyAcl(ShareSnapshot before,string updated,bool folder)
    {
        Verify(before);
        if (folder)
        {
            var dir = new DirectoryInfo(LocalFolder(before.Path));
            var acl = dir.GetAccessControl(Sections);
            acl.SetSecurityDescriptorSddlForm(updated,AccessControlSections.Access);
            dir.SetAccessControl(acl);
            return;
        }
        var ptr = new SecurityInfo { Descriptor = Allocate(updated) };
        try { Check(NetShareSetInfo(null,before.Name,1501,ref ptr,out _)); }
        finally { Marshal.FreeHGlobal(ptr.Descriptor); }
    }

    public static void Remove(ShareSnapshot before)
    {
        Verify(before);
        Check(NetShareDel(null,before.Name,0));
    }

    public static string Backup(string folder,IEnumerable<ShareSnapshot> entries)
    {
        Directory.CreateDirectory(folder);
        string file = System.IO.Path.Combine(folder,$"SMB-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
        using var output = new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        JsonSerializer.Serialize(output,entries,new JsonSerializerOptions { WriteIndented=true });
        return file;
    }
}
