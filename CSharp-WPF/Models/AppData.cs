namespace SFXhome.Models;

public sealed class AppData
{
    public AppSettings Settings { get; set; } = new();
    public List<LibraryFolder> Libraries { get; set; } = [];
    public List<TagItem> Tags { get; set; } = [];
    public List<AudioItem> AudioFiles { get; set; } = [];
    public List<string> RecentTagNames { get; set; } = [];
    public List<string> ExcludedDirectoryPaths { get; set; } = [];
}
