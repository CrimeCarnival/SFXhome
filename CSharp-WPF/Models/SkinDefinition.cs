namespace SFXhome.Models;

public sealed class SkinDefinition
{
    public string Name { get; set; } = "";
    public bool IsDark { get; set; }
    public string AppBackground { get; set; } = "";
    public string PanelBackground { get; set; } = "";
    public string InputBackground { get; set; } = "";
    public string Border { get; set; } = "";
    public string GridLine { get; set; } = "";
    public string PrimaryText { get; set; } = "";
    public string SecondaryText { get; set; } = "";
    public string Accent { get; set; } = "";
    public string SelectedBackground { get; set; } = "";
    public string AlternateRowBackground { get; set; } = "";
}
