using System.IO;
using System.Windows.Media;
using NAudio.Wave;

namespace SFXhome.Services;

public static class WaveformService
{
    public static AudioMetadata ReadWaveMetadata(string path)
    {
        try
        {
            using var reader = new AudioFileReader(path);
            return new AudioMetadata(
                reader.TotalTime.TotalSeconds,
                reader.WaveFormat.SampleRate,
                reader.WaveFormat.Channels);
        }
        catch
        {
            return new AudioMetadata();
        }
    }

    public static Geometry CreateSmallWaveform(string path)
    {
        return CreateGeometry(ReadPeaks(path, 300), 300, 42);
    }

    public static Geometry CreateLargeWaveform(string path)
    {
        return CreateGeometry(ReadPeaks(path, 900), 900, 150);
    }

    public static Geometry CreateGeometry(IReadOnlyList<float> peaks, int targetPoints, int height)
    {
        var geometry = new StreamGeometry();
        var mid = height / 2.0;

        using (var context = geometry.Open())
        {
            // Keep the amplitude scale fixed when the Path stretches, even for silence.
            context.BeginFigure(new System.Windows.Point(0, 0), false, false);
            context.LineTo(new System.Windows.Point(targetPoints, height), false, false);
            if (peaks.Count == 0)
            {
                context.BeginFigure(new System.Windows.Point(0, mid), false, false);
                context.LineTo(new System.Windows.Point(targetPoints, mid), true, false);
            }
            else
            {
                for (var x = 0; x < targetPoints; x++)
                {
                    var index = x * peaks.Count / targetPoints;
                    var amp = Math.Max(1, peaks[index] * (height / 2.0 - 3));
                    context.BeginFigure(new System.Windows.Point(x, mid - amp), false, false);
                    context.LineTo(new System.Windows.Point(x, mid + amp), true, false);
                }
            }
        }

        geometry.Freeze();
        return geometry;
    }

    public static List<float> ReadPeaks(string path, int targetPoints)
    {
        if (targetPoints <= 0 || !File.Exists(path)) return [];

        try
        {
            using var reader = new AudioFileReader(path);
            var channels = Math.Max(1, reader.WaveFormat.Channels);
            var totalFrames = Math.Max(1, reader.Length / Math.Max(1, reader.WaveFormat.BlockAlign));
            targetPoints = (int)Math.Min(totalFrames, targetPoints);
            var buffer = new float[channels * Math.Max(1, 8192 / channels)];
            var peaks = new List<float>(targetPoints);
            long frame = 0;
            long nextBoundary = totalFrames / targetPoints;
            float peak = 0;

            int read;
            while (peaks.Count < targetPoints && (read = reader.Read(buffer, 0, buffer.Length)) > 0)
            {
                for (var i = 0; i < read; i += channels)
                {
                    float mixed = 0;
                    for (var channel = 0; channel < channels && i + channel < read; channel++)
                    {
                        mixed += Math.Abs(buffer[i + channel]);
                    }

                    peak = Math.Max(peak, mixed / channels);
                    if (++frame < nextBoundary) continue;
                    peaks.Add(Math.Clamp(peak, 0, 1));
                    peak = 0;
                    if (peaks.Count == targetPoints) break;
                    // Use absolute frame boundaries so rounding never drops the tail.
                    nextBoundary = totalFrames * (peaks.Count + 1) / targetPoints;
                }
            }

            if (frame > totalFrames * peaks.Count / targetPoints && peaks.Count < targetPoints)
            {
                peaks.Add(Math.Clamp(peak, 0, 1));
            }

            return peaks;
        }
        catch
        {
            return [];
        }
    }
}

public readonly record struct AudioMetadata(double? DurationSeconds = null, int? SampleRate = null, int? Channels = null);
