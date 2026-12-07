using System;
using System.Threading;
using System.Windows;

namespace SakuraIsComing
{
    public partial class App : System.Windows.Application
    {
        private Mutex? _mutex;
        private TrayIcon? _tray;

        protected override void OnStartup(StartupEventArgs e)
        {
            bool createdNew;
            _mutex = new Mutex(true, "SakuraIsComing.SingleInstance", out createdNew);
            if (!createdNew)
            {
                Shutdown();
                return;
            }

            base.OnStartup(e);

            var settings = AppSettings.Load();
            _tray = new TrayIcon();

            var window = new MainWindow
            {
                Settings = settings
            };
            MainWindow = window;
            _tray.Attach(window);
            window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _tray?.Dispose();

            try
            {
                _mutex?.ReleaseMutex();
            }
            catch
            {
                // 不是持有锁的线程，忽略即可，进程退出时系统会自动释放
            }

            _mutex?.Dispose();
            base.OnExit(e);
        }
    }
}