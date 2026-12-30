using System.Collections.ObjectModel;

namespace SFXhome.Models;

public sealed class DirectoryNode
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public int AudioCount { get; set; }
    public bool IsExpanded { get; set; }
    public string CountText => AudioCount.ToString("N0");
    public ObservableCollection<DirectoryNode> Children { get; } = [];
}
