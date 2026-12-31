using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using IconReplacer.AppModel;
using IconReplacer.Core;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace IconReplacer.App;

/// <summary>Pictures of the icons Windows shows today, for the item that is about to change.</summary>
internal static partial class ShellIcons
{
    private const int Size = 256;

    public static Task<ImageSource?> CurrentAsync(TargetItem target) =>
        LoadAsync(() => IconLocation.Current(target), target.FullPath);

    /// <summary>The icon the item had before its first recorded change.</summary>
    public static Task<ImageSource?> OriginalAsync(TargetItem target, RestoreRecord firstChange) =>
        LoadAsync(() => IconLocation.Before(firstChange), PlainItem(target));

    private static string PlainItem(TargetItem target)
    {
        // The Windows folder carries the standard folder icon. A shortcut without its own icon shows its target's.
        var link = target.Kind == TargetKind.Shortcut ? new ShellLinkClient().Read(target.FullPath).Value : null;
        return link is { TargetPath.Length: > 0 } && !FileSystemPathPolicy.IsRemoteOrUnsupported(link.TargetPath)
            ? link.TargetPath
            : Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    }

    private static async Task<ImageSource?> LoadAsync(Func<IconLocation?> locate, string item)
    {
        var pixels = await Task.Run(() =>
            (locate() is { } location ? FromLocation(location) : null) ?? FromShell(item));
        if (pixels is not { } picture)
        {
            return null;
        }

        var bitmap = new WriteableBitmap(picture.Width, picture.Height);
        picture.Bytes.AsBuffer().CopyTo(bitmap.PixelBuffer);
        bitmap.Invalidate();
        return bitmap;
    }

    private static Picture? FromLocation(IconLocation location)
    {
        if (FileSystemPathPolicy.IsRemoteOrUnsupported(location.Path) ||
            SHDefExtractIconW(location.Path, location.Index, 0, out var icon, 0, Size) != 0 || icon == 0)
        {
            return null;
        }

        try
        {
            if (!GetIconInfo(icon, out var info))
            {
                return null;
            }

            try
            {
                return Read(info.Color, straightAlpha: true);
            }
            finally
            {
                DeleteObject(info.Color);
                DeleteObject(info.Mask);
            }
        }
        finally
        {
            DestroyIcon(icon);
        }
    }

    private static Picture? FromShell(string path)
    {
        const int iconOnly = 0x4;
        const int allowLarger = 0x1;
        var id = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, 0, id, out var factory) != 0)
        {
            return null;
        }

        try
        {
            if (factory.GetImage(new Extent(Size, Size), iconOnly | allowLarger, out var bitmap) != 0)
            {
                return null;
            }

            try
            {
                return Read(bitmap, straightAlpha: false);
            }
            finally
            {
                DeleteObject(bitmap);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    private static Picture? Read(nint bitmap, bool straightAlpha)
    {
        if (bitmap == 0 || GetObjectW(bitmap, Marshal.SizeOf<BitmapDetails>(), out var details) == 0)
        {
            return null;
        }

        // A negative height asks for rows from top to bottom.
        var header = new BitmapHeader
        {
            Size = Marshal.SizeOf<BitmapHeader>(),
            Width = details.Width,
            Height = -details.Height,
            Planes = 1,
            BitCount = 32
        };
        var bytes = new byte[details.Width * details.Height * 4];
        var screen = GetDC(0);
        var rows = GetDIBits(screen, bitmap, 0, (uint)details.Height, bytes, ref header, 0);
        _ = ReleaseDC(0, screen);
        if (rows == 0)
        {
            return null;
        }

        if (straightAlpha)
        {
            for (var i = 0; i < bytes.Length; i += 4)
            {
                var alpha = bytes[i + 3];
                bytes[i] = (byte)(bytes[i] * alpha / 255);
                bytes[i + 1] = (byte)(bytes[i + 1] * alpha / 255);
                bytes[i + 2] = (byte)(bytes[i + 2] * alpha / 255);
            }
        }

        return new Picture(bytes, details.Width, details.Height);
    }

    private readonly record struct Picture(byte[] Bytes, int Width, int Height);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Extent(int Width, int Height);

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        public int IsIcon;
        public int HotspotX;
        public int HotspotY;
        public nint Mask;
        public nint Color;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapDetails
    {
        public int Type;
        public int Width;
        public int Height;
        public int WidthBytes;
        public ushort Planes;
        public ushort BitsPixel;
        public nint Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ColorsUsed;
        public int ColorsImportant;
    }

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(Extent size, int flags, out nint bitmap);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(
        string path, nint context, in Guid id, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHDefExtractIconW(string file, int index, uint flags, out nint large, nint small, uint size);

    [DllImport("user32.dll")]
    private static extern bool GetIconInfo(nint icon, out IconInfo info);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint icon);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint context);

    [DllImport("gdi32.dll")]
    private static extern int GetObjectW(nint handle, int size, out BitmapDetails details);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint handle);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(
        nint context, nint bitmap, uint first, uint count, byte[] bits, ref BitmapHeader header, uint usage);
}
