namespace SFXhome.Models;

public sealed class LibraryFolder
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? LastScannedAt { get; set; }
}
