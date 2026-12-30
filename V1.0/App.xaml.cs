namespace SFXhome;

public partial class App : System.Windows.Application
{
    private static readonly string LogPath = System.IO.Path.Combine(
        AppContext.BaseDirectory,
        "sfxhome-error.log");

    private void Application_Startup(object sender, System.Windows.StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
            {
                WriteError(exception);
            }
        };

        try
        {
            var window = new MainWindow();
            MainWindow = window;
            window.WindowState = System.Windows.WindowState.Normal;
            window.Topmost = true;
            window.Show();
            window.Activate();
            window.Topmost = false;
        }
        catch (Exception exception)
        {
            WriteError(exception);
            System.Windows.MessageBox.Show(
                $"SFXhome 启动失败，错误已写入：{LogPath}\n\n{exception.Message}",
                "SFXhome");
            Shutdown(1);
        }
    }

    private void Application_DispatcherUnhandledException(
        object sender,
        System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        WriteError(e.Exception);
        System.Windows.MessageBox.Show(
            $"SFXhome 遇到错误，错误已写入：{LogPath}\n\n{e.Exception.Message}",
            "SFXhome");
        e.Handled = true;
    }

    private static void WriteError(Exception exception)
    {
        var text = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}]\n{exception}\n\n";
        System.IO.File.AppendAllText(LogPath, text);
    }
}
