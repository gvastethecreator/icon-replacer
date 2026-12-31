using System.Runtime.InteropServices;

namespace IconReplacer.AppModel;

internal static class RecycleBin
{
    /// <summary>Sends one file or folder to the Recycle Bin without any window.</summary>
    public static void Send(string path)
    {
        const uint delete = 3;
        const ushort allowUndo = 0x40;
        const ushort silent = 0x4 | 0x10 | 0x400;
        var operation = new FileOperation
        {
            Function = delete,
            // The list of paths ends with an extra null.
            From = Path.GetFullPath(path) + '\0',
            Flags = allowUndo | silent
        };
        var result = SHFileOperationW(ref operation);
        if (result != 0 || operation.Aborted != 0)
        {
            throw new IOException($"Windows could not move the file to the Recycle Bin (0x{result:X}): {path}");
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileOperation
    {
        public nint Window;
        public uint Function;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string From;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? To;
        public ushort Flags;
        public int Aborted;
        public nint NameMappings;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? Title;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref FileOperation operation);
}
