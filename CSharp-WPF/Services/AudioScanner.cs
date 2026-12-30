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
        var byPath = new Dictionary<string, AudioItem>(StringComparer.OrdinalIgnoreCase);
        // Earlier versions could index the same path twice through overlapping libraries.
        foreach (var item in currentItems)
        {
            if (byPath.TryAdd(item.Path, item)) continue;
            var first = byPath[item.Path];
            first.IsFavorite |= item.IsFavorite;
            foreach (var tag in item.Tags)
            {
                if (!first.Tags.Any(t => t.Name.Equals(tag.Name, StringComparison.OrdinalIgnoreCase)))
                    first.Tags.Add(tag);
            }
        }
        if (byPath.Count != currentItems.Count)
        {
            currentItems.Clear();
            currentItems.AddRange(byPath.Values);
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var scannedRoots = new List<string>();
        var unavailableRoots = new List<string>();
        var excluded = excludedDirectories?.ToList() ?? [];
        var formats = CreateSupportedFormatSet(supportedFormats);

        foreach (var library in libraries)
        {
            var root = DirectoryPrefix(library.Path);
            scannedRoots.Add(root);
            if (!Directory.Exists(library.Path))
            {
                unavailableRoots.Add(root);
                result.Errors++;
                continue;
            }

            foreach (var file in EnumerateAudioFiles(library.Path, excluded, formats, unavailableRoots, result))
            {
                if (!seen.Add(file)) continue;
                progress?.Report(file);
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
                        existing.WaveformGeometry = null;
                        existing.LargeWaveformGeometry = null;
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

            if (!unavailableRoots.Contains(root, StringComparer.OrdinalIgnoreCase))
                library.LastScannedAt = DateTime.Now;
        }

        result.Removed = currentItems.RemoveAll(item =>
        {
            if (seen.Contains(item.Path) ||
                !scannedRoots.Any(root => item.Path.StartsWith(root, StringComparison.OrdinalIgnoreCase))) return false;

            // Keep disconnected libraries and any user annotations for a future rescan.
            var unavailable = unavailableRoots.Any(root => item.Path.StartsWith(root, StringComparison.OrdinalIgnoreCase));
            if (!unavailable && !item.IsFavorite && item.Tags.Count == 0) return true;
            item.Status = "missing";
            result.Missing++;
            return false;
        });

        return result;
    }

    private static IEnumerable<string> EnumerateAudioFiles(
        string root,
        IReadOnlyCollection<string> excludedDirectories,
        IReadOnlySet<string> supportedFormats,
        List<string> unavailableRoots,
        ScanResult result)
    {
        var pending = new Stack<string>();
        if (!IsExcluded(root, excludedDirectories)) pending.Push(root);

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            string[] dirs;
            string[] files;
            try
            {
                // Enumerate inside the try block, including deferred filesystem errors.
                dirs = Directory.GetDirectories(current);
                files = Directory.GetFiles(current);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                unavailableRoots.Add(DirectoryPrefix(current));
                result.Errors++;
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

    private static string DirectoryPrefix(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        + Path.DirectorySeparatorChar;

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
