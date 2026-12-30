using System.IO;
using SFXhome.Models;

namespace SFXhome.Services;

public sealed class AudioScanner
{
    public ScanResult Scan(
        IEnumerable<LibraryFolder> libraries,
        List<AudioItem> currentItems,
        IProgress<string>? progress = null,
        IEnumerable<string>? excludedDirectories = null,
        IEnumerable<string>? supportedFormats = null)
    {
        var result = new ScanResult();
        var byPath = currentItems.ToDictionary(item => item.Path, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var scannedRoots = new List<string>();
        var excluded = excludedDirectories?.ToList() ?? [];
        var formats = CreateSupportedFormatSet(supportedFormats);

        foreach (var library in libraries)
        {
            scannedRoots.Add(library.Path);
            if (!Directory.Exists(library.Path))
            {
                MarkLibraryMissing(currentItems, library.Path, result);
                continue;
            }

            foreach (var file in EnumerateAudioFiles(library.Path, excluded, formats))
            {
                progress?.Report(file);
                seen.Add(file);
                try
                {
                    var info = new FileInfo(file);
                    var name = info.Name;
                    var format = info.Extension.TrimStart('.').ToLowerInvariant();
                    if (byPath.TryGetValue(file, out var existing))
                    {
                        if (existing.SizeBytes == info.Length
                            && existing.ModifiedAt == info.LastWriteTime
                            && existing.Status == "available")
                        {
                            continue;
                        }

                        var metadata = WaveformService.ReadWaveMetadata(file);
                        existing.Name = name;
                        existing.Format = format;
                        existing.SizeBytes = info.Length;
                        existing.ModifiedAt = info.LastWriteTime;
                        existing.DurationSeconds = metadata.DurationSeconds;
                        existing.SampleRate = metadata.SampleRate;
                        existing.Channels = metadata.Channels;
                        existing.Status = "available";
                        result.Updated++;
                    }
                    else
                    {
                        var metadata = WaveformService.ReadWaveMetadata(file);
                        var item = new AudioItem
                        {
                            Path = file,
                            Name = name,
                            Format = format,
                            SizeBytes = info.Length,
                            ModifiedAt = info.LastWriteTime,
                            DurationSeconds = metadata.DurationSeconds,
                            SampleRate = metadata.SampleRate,
                            Channels = metadata.Channels,
                            Status = "available"
                        };
                        currentItems.Add(item);
                        result.Added++;
                    }
                }
                catch
                {
                    result.Errors++;
                }
            }

            library.LastScannedAt = DateTime.Now;
        }

        foreach (var item in currentItems)
        {
            if (!scannedRoots.Any(root => item.Path.StartsWith(root, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (IsExcluded(item.Path, excluded)
                || !File.Exists(item.Path)
                || (!seen.Contains(item.Path) && item.Status == "available"))
            {
                item.Status = "missing";
                result.Missing++;
            }
        }

        var removed = currentItems.RemoveAll(item =>
            scannedRoots.Any(root => item.Path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            && item.Status == "missing");
        result.Removed = removed;

        return result;
    }

    private static IEnumerable<string> EnumerateAudioFiles(
        string root,
        IReadOnlyCollection<string> excludedDirectories,
        IReadOnlySet<string> supportedFormats)
    {
        var pending = new Stack<string>();
        if (!IsExcluded(root, excludedDirectories)) pending.Push(root);

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            IEnumerable<string> dirs = [];
            IEnumerable<string> files = [];
            try
            {
                dirs = Directory.EnumerateDirectories(current);
                files = Directory.EnumerateFiles(current);
            }
            catch
            {
                continue;
            }

            foreach (var dir in dirs)
            {
                if (!IsExcluded(dir, excludedDirectories)) pending.Push(dir);
            }
            foreach (var file in files)
            {
                if (supportedFormats.Contains(Path.GetExtension(file))) yield return file;
            }
        }
    }

    private static HashSet<string> CreateSupportedFormatSet(IEnumerable<string>? supportedFormats)
    {
        var formats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var format in supportedFormats ?? [".wav", ".mp3", ".flac", ".aiff", ".aif"])
        {
            var value = format.Trim().ToLowerInvariant();
            if (value.Length == 0) continue;
            if (!value.StartsWith('.')) value = "." + value;
            formats.Add(value);
        }

        if (formats.Count == 0)
        {
            formats.UnionWith([".wav", ".mp3", ".flac", ".aiff", ".aif"]);
        }

        return formats;
    }

    private static void MarkLibraryMissing(IEnumerable<AudioItem> items, string libraryPath, ScanResult result)
    {
        foreach (var item in items.Where(item => item.Path.StartsWith(libraryPath, StringComparison.OrdinalIgnoreCase)))
        {
            if (item.Status == "missing") continue;
            item.Status = "missing";
            item.NotifyChanged();
            result.Missing++;
        }
    }

    private static bool IsExcluded(string path, IEnumerable<string> excludedDirectories)
    {
        var normalizedPath = Path.GetFullPath(path)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var excluded in excludedDirectories)
        {
            var normalizedExcluded = Path.GetFullPath(excluded)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (normalizedPath.Equals(normalizedExcluded, StringComparison.OrdinalIgnoreCase)
                || normalizedPath.StartsWith(normalizedExcluded + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}

public sealed class ScanResult
{
    public int Added { get; set; }
    public int Updated { get; set; }
    public int Missing { get; set; }
    public int Removed { get; set; }
    public int Errors { get; set; }
}
