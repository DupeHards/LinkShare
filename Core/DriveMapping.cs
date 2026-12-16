using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace LinkShare.Core;

public record DriveRequest(string Path,string Letter,bool Persistent,bool Remove);
public record DriveSlot(string Letter,string? Path,bool Connected,bool Persistent);
public enum DriveStatus { Pending, Sending, Mapped, Removed, Conflict, Declined, Failed, Unknown, Canceled, Existing, Busy }
public record DriveResult(DriveStatus Status,string Letter="",int Error=0);

public static class DriveMapping
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Resource
    {
        public uint Scope, Type, DisplayType, Usage;
        public string Local, Remote;
        public IntPtr Comment,Provider;
    }

    [DllImport("mpr.dll",CharSet=CharSet.Unicode)]
    static extern int WNetAddConnection2(ref Resource resource,string? password,string? user,uint flags);
    [DllImport("mpr.dll",CharSet=CharSet.Unicode)]
    static extern int WNetCancelConnection2(string name,uint flags,bool force);
    [DllImport("mpr.dll",CharSet=CharSet.Unicode)]
    static extern int WNetGetConnection(string local,StringBuilder remote,ref int length);

    public static void Validate(DriveRequest r)
    {
        if (r.Letter == null || (r.Letter != "" &&
            (r.Letter.Length != 1 || r.Letter[0] is < 'D' or > 'Z')) || (r.Remove && r.Letter == ""))
            throw new ArgumentException(Ui.Pick("Indiquez une lettre de D à Z pour ce lecteur.","Choose a drive letter from D to Z."));
        string[] parts = r.Path?.Split('\\') ?? [];
        if (parts.Length != 4 || parts[0] != "" || parts[1] != "" ||
            Uri.CheckHostName(parts[2]) is not (UriHostNameType.Dns or UriHostNameType.IPv4)
            || parts[2].Length > 253 || parts[2].Any(c=>!(char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_'))
            || parts[3].Length is 0 or > 80 || parts[3] != parts[3].Trim() || parts[3].EndsWith('.')
            || parts[3].IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || parts[3].Any(c=>char.IsControl(c) || char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))
            throw new ArgumentException(Ui.Pick(@"Utilisez un chemin SMB de la forme \\serveur\partage.",
                @"Enter an SMB path such as \\server\share."));
    }

    public static List<DriveSlot> Scan()
    {
        var used = Environment.GetLogicalDrives().Select(d=>d[..1]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var slots = new List<DriveSlot>();
        for (char c='D';c<='Z';c++)
        {
            string letter = c.ToString();
            using var key = Registry.CurrentUser.OpenSubKey(@"Network\"+letter);
            string? saved = key?.GetValue("RemotePath") as string;
            int length = 4096;
            var buffer = new StringBuilder(length);
            int error = WNetGetConnection(letter+":",buffer,ref length);
            if (error == 0) slots.Add(new(letter,buffer.ToString(),true,Same(saved,buffer.ToString())));
            else if (saved != null && (error == 1201 || !used.Contains(letter)))
                slots.Add(new(letter,saved,false,true));
            else if (used.Contains(letter) || error is 1201 or 234 || saved != null)
                slots.Add(new(letter,null,false,false));
        }
        return slots;
    }

    static bool Same(string? a,string b) => string.Equals(a?.TrimEnd('\\'),b,StringComparison.OrdinalIgnoreCase);

    public static DriveResult Plan(DriveRequest r,IReadOnlyList<DriveSlot> slots)
    {
        Validate(r);
        string letter = r.Letter;
        if (letter.Length == 0)
            letter = slots.FirstOrDefault(x=>Same(x.Path,r.Path))?.Letter ??
                "ZYXWVUTSRQPONMLKJIHGFED".Select(c=>c.ToString()).FirstOrDefault(l=>slots.All(x=>x.Letter!=l)) ?? "";
        var slot = slots.FirstOrDefault(x=>x.Letter==letter);
        if (letter == "" || (slot != null && !Same(slot.Path,r.Path)) || (r.Remove && slot == null))
            return new(DriveStatus.Conflict,letter);
        if (!r.Remove && slot?.Connected == true)
            return new(slot.Persistent == r.Persistent ? DriveStatus.Existing : DriveStatus.Conflict,letter);
        if (!r.Remove && slot?.Persistent == true && !r.Persistent) return new(DriveStatus.Conflict,letter);
        return new(DriveStatus.Pending,letter);
    }

    static readonly object Gate = new();
    public static DriveResult Apply(DriveRequest request)
    {
        lock (Gate)
        {
            var plan = Plan(request,Scan());
            if (plan.Status != DriveStatus.Pending) return plan;
            var resource = new Resource { Type=1, Local=plan.Letter+":", Remote=request.Path };
            int code = request.Remove
                ? WNetCancelConnection2(resource.Local,1,false)
                : WNetAddConnection2(ref resource,null,null,request.Persistent ? 1u : 0u);
            return new(code switch {
                0 => request.Remove ? DriveStatus.Removed : DriveStatus.Mapped,
                85 or 1202 => DriveStatus.Conflict,
                _ => DriveStatus.Failed
            },plan.Letter,code);
        }
    }
}
