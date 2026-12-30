using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using SFXhome.Models;

namespace SFXhome.Services;

public sealed class AppStore
{
    private readonly string _dataPath;
    public string DataFolder { get; }
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public AppStore()
    {
        var folder = ResolveDataFolder();
        Directory.CreateDirectory(folder);
        DataFolder = folder;
        _dataPath = Path.Combine(folder, "sfxhome-data.json");
    }

    private static string ResolveDataFolder()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var preferred = Path.Combine(appData, "SFXhome");
        try
        {
            Directory.CreateDirectory(preferred);
            return preferred;
        }
        catch
        {
            var fallback = Path.Combine(Environment.CurrentDirectory, "data");
            Directory.CreateDirectory(fallback);
            return fallback;
        }
    }

    public AppData Load()
    {
        if (!File.Exists(_dataPath)) return new AppData();
        try
        {
            var json = File.ReadAllText(_dataPath);
            return JsonSerializer.Deserialize<AppData>(json, _jsonOptions) ?? new AppData();
        }
        catch (JsonException exception)
        {
            BackupCorruptDataFile(exception);
            return new AppData();
        }
        catch (IOException exception)
        {
            BackupCorruptDataFile(exception);
            return new AppData();
        }
    }

    public void Save(AppData data)
    {
        var json = JsonSerializer.Serialize(data, _jsonOptions);
        var tempPath = Path.Combine(DataFolder, $"sfxhome-data-{Guid.NewGuid():N}.tmp");
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, _dataPath, overwrite: true);
    }

    private void BackupCorruptDataFile(Exception exception)
    {
        try
        {
            var backupPath = Path.Combine(
                DataFolder,
                $"sfxhome-data.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.Copy(_dataPath, backupPath, overwrite: false);
            var logPath = Path.Combine(DataFolder, "sfxhome-load-error.log");
            File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {exception}\nBackup: {backupPath}\n\n");
        }
        catch
        {
            // Loading must stay non-blocking even if writing a backup fails.
        }
    }

    public string ExportTags(AppData data, string exportPath)
    {
        var exportRows = data.AudioFiles
            .SelectMany(audio => audio.Tags.Select(tag => new
            {
                path = audio.Path,
                tag = tag.Name,
                color = tag.Color
            }))
            .OrderBy(row => row.path)
            .ThenBy(row => row.tag)
            .ToList();

        var folder = Path.GetDirectoryName(exportPath);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            Directory.CreateDirectory(folder);
        }

        File.WriteAllText(exportPath, JsonSerializer.Serialize(exportRows, _jsonOptions));
        return exportPath;
    }
}
