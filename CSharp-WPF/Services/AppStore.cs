using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using SFXhome.Models;

namespace SFXhome.Services;

public sealed class AppStore
{
    private readonly string _dataPath;
    private bool _loadFailed;
    public string DataFolder { get; }
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public AppStore() : this(ResolveDataFolder()) { }

    internal AppStore(string folder)
    {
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
        _loadFailed = true;
        try
        {
            var json = File.ReadAllText(_dataPath);
            var data = JsonSerializer.Deserialize<AppData>(json, _jsonOptions);
            if (data?.Libraries is null || data.AudioFiles is null || data.Tags is null)
                throw new JsonException("索引缺少音频库、文件或标签数据。");
            _loadFailed = false;
            return data;
        }
        catch (FileNotFoundException)
        {
            _loadFailed = false;
            return new AppData();
        }
        catch (JsonException exception)
        {
            BackupCorruptDataFile(exception);
            throw new InvalidDataException("索引格式异常，已停止写入。请检查索引或从备份恢复。", exception);
        }
    }

    public void Save(AppData data)
    {
        if (_loadFailed) throw new InvalidOperationException("索引尚未成功读取，无法保存。");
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
