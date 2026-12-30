using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SFXhomeInstaller;

internal static class Program
{
    private const string AppName = "SFXhome";
    private const string PayloadResourceName = "SFXhome-app.zip";

    [STAThread]
    private static int Main()
    {
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        try
        {
            var installDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                AppName);

            Directory.CreateDirectory(installDir);
            ExtractPayload(installDir);

            var exePath = Path.Combine(installDir, "SFXhome.exe");
            if (!File.Exists(exePath))
            {
                throw new FileNotFoundException("SFXhome.exe was not found after installation.", exePath);
            }

            CreateShortcuts(exePath, installDir);

            MessageBox.Show(
                $"SFXhome 已安装到：\n{installDir}",
                "SFXhome 安装完成",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                ex.Message,
                "SFXhome 安装失败",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);

            return 1;
        }
    }

    private static void ExtractPayload(string installDir)
    {
        using var payloadStream = Assembly
            .GetExecutingAssembly()
            .GetManifestResourceStream(PayloadResourceName);

        if (payloadStream is null)
        {
            throw new InvalidOperationException("安装包缺少程序文件资源。");
        }

        var tempZip = Path.Combine(Path.GetTempPath(), $"sfxhome-{Guid.NewGuid():N}.zip");

        try
        {
            using (var file = File.Create(tempZip))
            {
                payloadStream.CopyTo(file);
            }

            ZipFile.ExtractToDirectory(tempZip, installDir, overwriteFiles: true);
        }
        finally
        {
            if (File.Exists(tempZip))
            {
                File.Delete(tempZip);
            }
        }
    }

    private static void CreateShortcuts(string exePath, string installDir)
    {
        var startMenuDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            "Programs",
            AppName);
        Directory.CreateDirectory(startMenuDir);

        CreateShortcut(Path.Combine(startMenuDir, "SFXhome.lnk"), exePath, installDir);

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        CreateShortcut(Path.Combine(desktop, "SFXhome.lnk"), exePath, installDir);
    }

    private static void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("无法创建快捷方式：WScript.Shell 不可用。");

        object? shell = null;
        object? shortcut = null;

        try
        {
            shell = Activator.CreateInstance(shellType);
            if (shell is null)
            {
                throw new InvalidOperationException("无法创建快捷方式。");
            }

            shortcut = shellType.InvokeMember(
                "CreateShortcut",
                BindingFlags.InvokeMethod,
                null,
                shell,
                new object[] { shortcutPath });

            if (shortcut is null)
            {
                throw new InvalidOperationException("无法创建快捷方式。");
            }

            var shortcutType = shortcut.GetType();
            shortcutType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
            shortcutType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDirectory });
            shortcutType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
            shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, Array.Empty<object>());
        }
        finally
        {
            if (shortcut is not null && Marshal.IsComObject(shortcut))
            {
                Marshal.FinalReleaseComObject(shortcut);
            }

            if (shell is not null && Marshal.IsComObject(shell))
            {
                Marshal.FinalReleaseComObject(shell);
            }
        }
    }
}
