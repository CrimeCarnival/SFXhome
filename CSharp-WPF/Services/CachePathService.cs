using System.IO;

namespace SFXhome.Services;

public static class CachePathService
{
    public static string DefaultCacheRoot => Path.Combine(Path.GetTempPath(), "SFXhome");

    public static string ResolveCacheRoot(string? configuredPath)
    {
        var path = string.IsNullOrWhiteSpace(configuredPath)
            ? DefaultCacheRoot
            : Environment.ExpandEnvironmentVariables(configuredPath.Trim());

        Directory.CreateDirectory(path);
        return path;
    }
}
