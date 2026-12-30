using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace SFXhome.Models;

public sealed class AudioItem : INotifyPropertyChanged
{
    private bool _isFavorite;

    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public string Format { get; set; } = "";
    public long SizeBytes { get; set; }
    public DateTime ModifiedAt { get; set; }
    public double? DurationSeconds { get; set; }
    public int? SampleRate { get; set; }
    public int? Channels { get; set; }
    public string Status { get; set; } = "available";
    public List<TagItem> Tags { get; set; } = [];

    [JsonIgnore]
    public int DisplayIndex { get; set; }

    [JsonIgnore]
    public string DisplayName => System.IO.Path.GetFileNameWithoutExtension(Name);

    [JsonIgnore]
    public Geometry? WaveformGeometry { get; set; }

    [JsonIgnore]
    public Geometry? LargeWaveformGeometry { get; set; }

    public bool IsFavorite
    {
        get => _isFavorite;
        set
        {
            if (_isFavorite == value) return;
            _isFavorite = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FavoriteMark));
        }
    }

    [JsonIgnore]
    public string FavoriteMark => IsFavorite ? "★" : "☆";

    [JsonIgnore]
    public string DurationText => DurationSeconds is null ? "-" : TimeSpan.FromSeconds(DurationSeconds.Value).ToString(@"m\:ss");

    [JsonIgnore]
    public string SampleRateText => SampleRate is null ? "采样率：-" : $"采样率：{SampleRate} Hz";

    [JsonIgnore]
    public string ChannelsText => Channels is null ? "声道：-" : $"声道：{Channels}";

    [JsonIgnore]
    public string SizeText => FormatBytes(SizeBytes);

    [JsonIgnore]
    public string StatusText => Status == "missing" ? "状态：丢失" : "状态：可用";

    public event PropertyChangedEventHandler? PropertyChanged;

    public void NotifyChanged()
    {
        OnPropertyChanged(nameof(Tags));
        OnPropertyChanged(nameof(DisplayIndex));
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(WaveformGeometry));
        OnPropertyChanged(nameof(LargeWaveformGeometry));
        OnPropertyChanged(nameof(DurationText));
        OnPropertyChanged(nameof(SampleRateText));
        OnPropertyChanged(nameof(ChannelsText));
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(StatusText));
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "-";
        string[] units = ["B", "KB", "MB", "GB"];
        double value = bytes;
        var index = 0;
        while (value >= 1024 && index < units.Length - 1)
        {
            value /= 1024;
            index++;
        }

        return $"{value:0.#} {units[index]}";
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
