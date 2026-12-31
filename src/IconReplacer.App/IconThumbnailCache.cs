using IconReplacer.Core;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;

namespace IconReplacer.App;

internal sealed class IconThumbnailCache
{
    private const int MaxEntries = 256;

    private readonly Dictionary<CacheKey, CachedThumbnail> _images = new(CacheKeyComparer.Instance);
    private readonly Dictionary<CacheKey, PendingThumbnail> _loading = new(CacheKeyComparer.Instance);
    private readonly Queue<CacheIdentity> _insertionOrder = new();

    public async Task<BitmapImage?> GetAsync(string path, int requestedDecodePixelWidth)
    {
        var key = new CacheKey(path, Math.Clamp(requestedDecodePixelWidth, 1, 256));
        if (!TryGetFileVersion(path, out var version))
        {
            Remove(path);
            return null;
        }

        if (_images.TryGetValue(key, out var cached) && cached.Version == version)
        {
            return cached.Bitmap;
        }

        _images.Remove(key);
        if (_loading.TryGetValue(key, out var pending) && pending.Version == version)
        {
            return await pending.Task;
        }

        var loading = LoadAsync(key, version);
        _loading[key] = new PendingThumbnail(version, loading);
        try
        {
            return await loading;
        }
        finally
        {
            if (_loading.TryGetValue(key, out var current) &&
                ReferenceEquals(current.Task, loading))
            {
                _loading.Remove(key);
            }
        }
    }

    private async Task<BitmapImage?> LoadAsync(CacheKey key, FileVersion version)
    {
        try
        {
            var bitmap = new BitmapImage
            {
                DecodePixelWidth = key.DecodePixelWidth
            };

            using var stream = await Task.Run(() => ReadFrame(key));
            if (stream is null)
            {
                return null;
            }

            using var randomAccessStream = stream.AsRandomAccessStream();
            await bitmap.SetSourceAsync(randomAccessStream);

            if (!TryGetFileVersion(key.Path, out var currentVersion) || currentVersion != version)
            {
                return null;
            }

            Add(key, version, bitmap);
            return bitmap;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool TryGetFileVersion(string path, out FileVersion version)
    {
        version = default;
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return false;
            }

            version = new FileVersion(file.Length, file.LastWriteTimeUtc.Ticks);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    // BitmapImage otherwise picks the first frame, often 16 px. Keep a single-entry
    // ICO so the Windows decoder handles both PNG and DIB frames, including masks.
    private static MemoryStream? ReadFrame(CacheKey key)
    {
        var icon = IconValidator.Validate(key.Path).Value;
        if (icon is null)
        {
            return null;
        }

        var frame = icon.Images
            .OrderBy(image => image.Width < key.DecodePixelWidth)
            .ThenBy(image => Math.Abs(image.Width - key.DecodePixelWidth))
            .ThenByDescending(image => image.BitCount)
            .First();
        const int dataOffset = 6 + 16;
        var bytes = new byte[checked(dataOffset + (int)frame.BytesInResource)];
        using var source = File.OpenRead(key.Path);
        source.Position = frame.ImageOffset;
        source.ReadExactly(bytes.AsSpan(dataOffset));
        using (var writer = new BinaryWriter(new MemoryStream(bytes)))
        {
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)1);
            writer.Write(frame.Width == 256 ? (byte)0 : (byte)frame.Width);
            writer.Write(frame.Height == 256 ? (byte)0 : (byte)frame.Height);
            writer.Write(frame.ColorCount);
            writer.Write((byte)0);
            writer.Write(frame.Planes);
            writer.Write(frame.BitCount);
            writer.Write(frame.BytesInResource);
            writer.Write(dataOffset);
        }

        return new MemoryStream(bytes, writable: false);
    }

    private void Remove(string path)
    {
        foreach (var key in _images.Keys
                     .Where(candidate => string.Equals(
                         candidate.Path,
                         path,
                         StringComparison.OrdinalIgnoreCase))
                     .ToArray())
        {
            _images.Remove(key);
        }
    }

    private void Add(CacheKey key, FileVersion version, BitmapImage bitmap)
    {
        while (_images.Count >= MaxEntries && _insertionOrder.TryDequeue(out var oldest))
        {
            if (_images.TryGetValue(oldest.Key, out var cached) &&
                cached.Version == oldest.Version)
            {
                _images.Remove(oldest.Key);
            }
        }

        _images[key] = new CachedThumbnail(version, bitmap);
        _insertionOrder.Enqueue(new CacheIdentity(key, version));
    }

    private readonly record struct FileVersion(long Length, long LastWriteTimeUtcTicks);

    private readonly record struct CacheKey(string Path, int DecodePixelWidth);

    private readonly record struct CacheIdentity(CacheKey Key, FileVersion Version);

    private sealed record CachedThumbnail(FileVersion Version, BitmapImage Bitmap);

    private sealed record PendingThumbnail(FileVersion Version, Task<BitmapImage?> Task);

    private sealed class CacheKeyComparer : IEqualityComparer<CacheKey>
    {
        public static CacheKeyComparer Instance { get; } = new();

        public bool Equals(CacheKey left, CacheKey right) =>
            left.DecodePixelWidth == right.DecodePixelWidth &&
            string.Equals(left.Path, right.Path, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode(CacheKey key) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(key.Path),
                key.DecodePixelWidth);
    }
}
