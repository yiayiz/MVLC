using System.Windows;
using System.Windows.Threading;
using Mvlc.Services;

namespace Mvlc;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Error("未处理异常: " + args.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("未观察的任务异常", args.Exception);
            args.SetObserved();
        };

        try
        {
            NativeMethods.OleInitialize(IntPtr.Zero);
            Log.Init();
            Log.Info($"MVLC {AppInfo.Version} 启动, pid={Environment.ProcessId}");
            JobObject.Init();
            AppInfo.EnsureMpvInputConf();
            SettingsService.Load();
            ThemeService.Apply(SettingsService.Current.Theme);
            FavoritesService.Load();
            NetworkService.Load();
            PlayCountService.Load();
            GridPreviewService.CleanupOldTemp();
            var win = new MainWindow();
            MainWindow = win;
            win.Show();
        }
        catch (Exception ex)
        {
            Log.Error("启动失败", ex);
            MessageBox.Show("MVLC 启动失败：" + ex.Message, "MVLC", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("界面线程未处理异常", e.Exception);
        e.Handled = true;
        MessageBox.Show("发生错误：" + e.Exception.Message, "MVLC", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
