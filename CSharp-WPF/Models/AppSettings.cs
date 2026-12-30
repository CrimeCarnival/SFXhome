namespace SFXhome.Models;

public sealed class AppSettings
{
    public string Language { get; set; } = "中文";
    public bool IsLoopEnabled { get; set; }
    public string Theme { get; set; } = "默认皮肤";
    public string ListDisplayStyle { get; set; } = "标准列表";
    public string CacheFolderPath { get; set; } = "";
    public bool ShowIndex { get; set; } = true;
    public bool ShowTitle { get; set; } = true;
    public bool ShowDuration { get; set; } = true;
    public bool ShowFormat { get; set; } = true;
    public bool ShowWaveform { get; set; } = true;
    public bool ShowFileSize { get; set; }
    public bool ShowStatus { get; set; } = true;
    public bool ShowListSeparators { get; set; } = true;
    public List<string> SupportedFormats { get; set; } = [".wav", ".mp3", ".flac", ".aiff", ".aif"];
}
