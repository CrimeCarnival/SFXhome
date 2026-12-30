using System.IO;
using NAudio.Wave;
using SFXhome.Models;

namespace SFXhome.Services;

public sealed class PlaybackService : IDisposable
{
    private WaveOutEvent? _output;
    private AudioFileReader? _reader;

    public event EventHandler? MediaOpened;
    public event EventHandler? MediaEnded;
    public event EventHandler<Exception>? PlaybackFailed;

    public TimeSpan Position
    {
        get => _reader?.CurrentTime ?? TimeSpan.Zero;
        set
        {
            if (_reader is null) return;
            var duration = _reader.TotalTime;
            if (duration > TimeSpan.Zero && value > duration) value = duration;
            _reader.CurrentTime = value < TimeSpan.Zero ? TimeSpan.Zero : value;
        }
    }

    public TimeSpan? Duration => _reader?.TotalTime;

    public bool IsPlaying => _output?.PlaybackState == PlaybackState.Playing;
    public bool IsPaused => _output?.PlaybackState == PlaybackState.Paused;

    public float Volume
    {
        get => _output?.Volume ?? 1.0f;
        set
        {
            if (_output is null) return;
            _output.Volume = Math.Clamp(value, 0, 1);
        }
    }

    public void Play(AudioItem? item)
    {
        if (item is null) throw new InvalidOperationException("请先选择一个音频。");
        if (!File.Exists(item.Path)) throw new FileNotFoundException("找不到这个音频文件。", item.Path);

        try
        {
            CloseCurrent();
            _reader = new AudioFileReader(item.Path);
            _output = new WaveOutEvent
            {
                DesiredLatency = 120
            };
            _output.PlaybackStopped += (_, args) =>
            {
                if (args.Exception is not null)
                {
                    PlaybackFailed?.Invoke(this, args.Exception);
                    return;
                }

                if (_reader is not null && _reader.Position >= _reader.Length)
                {
                    MediaEnded?.Invoke(this, EventArgs.Empty);
                }
            };
            _output.Init(_reader);
            _output.Play();
            MediaOpened?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception)
        {
            CloseCurrent();
            PlaybackFailed?.Invoke(this, exception);
            throw;
        }
    }

    public void Pause()
    {
        _output?.Pause();
    }

    public void Resume()
    {
        _output?.Play();
    }

    public void Stop()
    {
        if (_output is null) return;
        _output.Stop();
        if (_reader is not null) _reader.CurrentTime = TimeSpan.Zero;
    }

    public void CheckEnded()
    {
        if (_reader is null || _output is null) return;
        if (_output.PlaybackState != PlaybackState.Stopped) return;
        if (_reader.Position >= _reader.Length) MediaEnded?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        CloseCurrent();
    }

    private void CloseCurrent()
    {
        _output?.Stop();
        _output?.Dispose();
        _reader?.Dispose();
        _output = null;
        _reader = null;
    }
}
