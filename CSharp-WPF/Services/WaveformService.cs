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
            if (peaks.Count == 0)
            {
                context.BeginFigure(new System.Windows.Point(0, mid), false, false);
                context.LineTo(new System.Windows.Point(targetPoints, mid), true, false);
            }
            else
            {
                for (var x = 0; x < peaks.Count; x++)
                {
                    var amp = Math.Max(1, peaks[x] * (height / 2.0 - 3));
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
        if (!File.Exists(path)) return [];

        try
        {
            using var reader = new AudioFileReader(path);
            var channels = Math.Max(1, reader.WaveFormat.Channels);
            var totalFrames = Math.Max(1, reader.Length / Math.Max(1, reader.WaveFormat.BlockAlign));
            var framesPerPeak = Math.Max(1, totalFrames / targetPoints);
            var bufferFrames = (int)Math.Min(framesPerPeak * channels, 8192);
            var buffer = new float[Math.Max(channels, bufferFrames)];
            var peaks = new List<float>(targetPoints);
            long framesInBucket = 0;
            float peak = 0;

            int read;
            while ((read = reader.Read(buffer, 0, buffer.Length)) > 0 && peaks.Count < targetPoints)
            {
                for (var i = 0; i < read; i += channels)
                {
                    float mixed = 0;
                    for (var channel = 0; channel < channels && i + channel < read; channel++)
                    {
                        mixed += Math.Abs(buffer[i + channel]);
                    }

                    peak = Math.Max(peak, mixed / channels);
                    framesInBucket++;

                    if (framesInBucket < framesPerPeak) continue;
                    peaks.Add(Math.Clamp(peak, 0, 1));
                    peak = 0;
                    framesInBucket = 0;
                }
            }

            if (framesInBucket > 0 && peaks.Count < targetPoints)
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
