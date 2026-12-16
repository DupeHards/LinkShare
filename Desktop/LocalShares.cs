using System.ComponentModel;
using System.Runtime.InteropServices;

namespace LinkShare;

internal static class LocalShares
{
    public record Share(string Network, string Path);
    [StructLayout(LayoutKind.Sequential)]
    struct Entry
    {
        public IntPtr Name;
        public uint Type;
        public IntPtr Remark;
        public uint Permissions, MaxUses, CurrentUses;
        public IntPtr Path, Password;
    }

    [DllImport("Netapi32.dll", CharSet = CharSet.Unicode)]
    static extern int NetShareEnum(string? server, int level, out IntPtr buffer,
        int max, out int count, out int total, ref uint resume);

    [DllImport("Netapi32.dll")]
    static extern int NetApiBufferFree(IntPtr buffer);

    public static List<Share> Read()
    {
        var shares = new List<Share>();
        uint resume = 0;
        int status;
        do
        {
            status = NetShareEnum(null, 2, out var buffer, -1, out int count, out _, ref resume);
            try
            {
                if (status is not (0 or 234)) throw new Win32Exception(status);
                for (int i = 0; i < count; i++)
                {
                    var item = Marshal.PtrToStructure<Entry>(buffer + i * Marshal.SizeOf<Entry>());
                    if (item.Type != 0) continue;
                    shares.Add(new($@"\\{Environment.MachineName}\{Marshal.PtrToStringUni(item.Name)}",
                        Marshal.PtrToStringUni(item.Path) ?? ""));
                }
            }
            finally { if (buffer != IntPtr.Zero) NetApiBufferFree(buffer); }
        } while (status == 234);
        return shares;
    }
}
