using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;

namespace SFXhome.Services;

public sealed class WaveformCacheService
{
    private readonly string _cacheFolder;

    public WaveformCacheService(string? cacheRootFolder)
    {
        _cacheFolder = Path.Combine(CachePathService.ResolveCacheRoot(cacheRootFolder), "waveforms");
        Directory.CreateDirectory(_cacheFolder);
    }

    public string CacheFolder => _cacheFolder;

    public Geometry GetOrCreate(string audioPath, int pointCount, int height)
    {
        var cachePath = GetCachePath(audioPath, pointCount);
        if (cachePath is null) return Geometry.Empty;
        var peaks = TryLoad(cachePath);
        if (peaks is null)
        {
            peaks = WaveformService.ReadPeaks(audioPath, pointCount);
            TrySave(cachePath, peaks);
        }

        return WaveformService.CreateGeometry(peaks, pointCount, height);
    }

    public int ClearCache()
    {
        try
        {
            if (!Directory.Exists(_cacheFolder)) return 0;
            var count = 0;
            foreach (var file in Directory.EnumerateFiles(_cacheFolder, "*.wave"))
            {
                File.Delete(file);
                count++;
            }

            return count;
        }
        catch
        {
            return 0;
        }
    }

    private string? GetCachePath(string audioPath, int pointCount)
    {
        var info = new FileInfo(audioPath);
        if (!info.Exists) return null;
        var key = $"peaks-v2|{audioPath}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{pointCount}";
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(_cacheFolder, $"{hash}.wave");
    }

    private static List<float>? TryLoad(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            return File.ReadAllText(path)
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(value => float.Parse(value, CultureInfo.InvariantCulture))
                .ToList();
        }
        catch
        {
            return null;
        }
    }

    private static void TrySave(string path, List<float> peaks)
    {
        try
        {
            var text = string.Join(",", peaks.Select(value => value.ToString("0.######", CultureInfo.InvariantCulture)));
            File.WriteAllText(path, text);
        }
        catch
        {
            // Waveform cache failures should not block normal app use.
        }
    }
}
