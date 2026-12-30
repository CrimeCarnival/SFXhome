using System.IO;
using NAudio.Wave;

namespace SFXhome.Services;

public sealed class AudioSegmentExporter
{
    private readonly string _segmentFolder;

    public AudioSegmentExporter(string? cacheRootFolder)
    {
        _segmentFolder = Path.Combine(CachePathService.ResolveCacheRoot(cacheRootFolder), "segments", "SFXhome");
        Directory.CreateDirectory(_segmentFolder);
    }

    public string SegmentFolder => _segmentFolder;

    public string ExportSelection(string audioPath, double startSeconds, double endSeconds, string? savePath = null)
    {
        if (!File.Exists(audioPath)) throw new FileNotFoundException("找不到音频文件。", audioPath);
        if (savePath is not null && !Path.GetExtension(savePath).Equals(".wav", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请使用 .wav 文件名。", nameof(savePath));
        if (endSeconds <= startSeconds) throw new InvalidOperationException("请先设置有效的入点和出点。");

        using var reader = new AudioFileReader(audioPath);
        var start = TimeSpan.FromSeconds(Math.Max(0, startSeconds));
        var end = TimeSpan.FromSeconds(Math.Min(endSeconds, reader.TotalTime.TotalSeconds));
        if (end <= start) throw new InvalidOperationException("请先设置有效的入点和出点。");

        var fileName = $"{Path.GetFileNameWithoutExtension(audioPath)}_{FormatSeconds(start.TotalSeconds)}-{FormatSeconds(end.TotalSeconds)}_sfx-{Guid.NewGuid():N}.wav";
        var outputPath = savePath ?? Path.Combine(_segmentFolder, SanitizeFileName(fileName));
        reader.CurrentTime = start;

        using var stream = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write);
        using var writer = new WaveFileWriter(stream, reader.WaveFormat);
        var buffer = new float[reader.WaveFormat.SampleRate * reader.WaveFormat.Channels / 5];
        var remaining = end - start;
        while (remaining > TimeSpan.Zero)
        {
            var maxSamples = (int)Math.Min(buffer.Length, remaining.TotalSeconds * reader.WaveFormat.SampleRate * reader.WaveFormat.Channels);
            if (maxSamples <= 0) break;

            var read = reader.Read(buffer, 0, maxSamples);
            if (read == 0) break;

            writer.WriteSamples(buffer, 0, read);
            remaining -= TimeSpan.FromSeconds((double)read / reader.WaveFormat.SampleRate / reader.WaveFormat.Channels);
        }

        return outputPath;
    }

    public int ClearCache()
    {
        try
        {
            if (!Directory.Exists(_segmentFolder)) return 0;

            var count = 0;
            foreach (var file in Directory.EnumerateFiles(_segmentFolder, "*_sfx-*.wav"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var marker = name.LastIndexOf("_sfx-", StringComparison.Ordinal);
                if (marker < 0 || !Guid.TryParseExact(name[(marker + 5)..], "N", out _)) continue;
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

    private static string FormatSeconds(double seconds)
    {
        return TimeSpan.FromSeconds(seconds).ToString(@"hhmmssfff");
    }

    private static string SanitizeFileName(string fileName)
    {
        foreach (var character in Path.GetInvalidFileNameChars())
        {
            fileName = fileName.Replace(character, '_');
        }

        return fileName;
    }
}
