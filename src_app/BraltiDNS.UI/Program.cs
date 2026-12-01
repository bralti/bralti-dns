using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using BraltiDNS.Core.SystemIntegration;
using BraltiDNS.UI.Services;
using BraltiDNS.UI.Tray;
using BraltiDNS.UI.Views;

namespace BraltiDNS.UI
{
    public static class Program
    {
        private static Application _app;
        private static AppStateController _controller;
        private static TrayController _trayController;
        private static SingleInstanceGuard _instanceGuard;
        private static MainWindow _mainWindow;
        private static bool _shuttingDown;

        [STAThread]
        public static int Main(string[] args)
        {
            // ADR-001 / FF-1: MUST be set before creating WPF Application or any Window (0.0% GPU).
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

            bool isMinimizedLaunch = HasMinimizedFlag(args);

            using (SingleInstanceGuard guard = new SingleInstanceGuard())
            {
                if (!guard.TryAcquireOrSignal(isMinimizedLaunch))
                {
                    return 0;
                }

                _instanceGuard = guard;

                try
                {
                    System.Windows.Forms.Application.EnableVisualStyles();
                }
                catch
                {
                }

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                _app = app;

                using (AppStateController controller = new AppStateController(app.Dispatcher))
                {
                    _controller = controller;

                    using (TrayController tray = new TrayController(
                        controller,
                        OpenOrRestoreHomeWindow,
                        OpenOrRestoreSettingsWindow,
                        ExitApplication))
                    {
                        _trayController = tray;
                        guard.RestoreRequested += OnExternalRestoreRequested;

                        Task unusedInit = controller.InitializeAsync();

                        if (!isMinimizedLaunch)
                        {
                            ShowWindow(false, true);
                        }
                        else
                        {
                            MemoryTrimmer.TrimCurrentProcessWorkingSet(false);
                        }

                        app.Run();
                    }

                    guard.RestoreRequested -= OnExternalRestoreRequested;
                    _trayController = null;
                    _controller = null;
                }

                _instanceGuard = null;
                _app = null;
            }

            return 0;
        }

        private static bool HasMinimizedFlag(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.IsNullOrWhiteSpace(arg))
                {
                    continue;
                }

                string clean = arg.Trim();
                if (string.Equals(clean, "--minimized", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(clean, "/min", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(clean, "-m", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static void OnExternalRestoreRequested(object sender, EventArgs e)
        {
            if (_shuttingDown || _app == null)
            {
                return;
            }

            try
            {
                _app.Dispatcher.BeginInvoke(new Action(OpenOrRestoreHomeWindow));
            }
            catch
            {
            }
        }

        private static void OpenOrRestoreHomeWindow()
        {
            ShowWindow(false, true);
        }

        private static void OpenOrRestoreSettingsWindow()
        {
            ShowWindow(true, true);
        }

        private static void ShowWindow(bool openToSettings, bool activateFromUserAction)
        {
            if (_shuttingDown || _controller == null)
            {
                return;
            }

            if (_mainWindow == null)
            {
                _mainWindow = new MainWindow(_controller, openToSettings, OnMainWindowClosed);
                _mainWindow.Show();
            }
            else
            {
                if (_mainWindow.WindowState == WindowState.Minimized)
                {
                    _mainWindow.WindowState = WindowState.Normal;
                }

                if (openToSettings)
                {
                    _mainWindow.NavigateToSettings(false);
                }
                else
                {
                    _mainWindow.NavigateToHome();
                }
            }

            if (activateFromUserAction)
            {
                try
                {
                    _mainWindow.Activate();
                    _mainWindow.Focus();
                }
                catch
                {
                }
            }
        }

        private static void OnMainWindowClosed(bool showTrayNotice)
        {
            _mainWindow = null;

            if (showTrayNotice && !_shuttingDown && _trayController != null)
            {
                _trayController.ShowFirstMinimizedNoticeIfAllowed();
            }
        }

        private static void ExitApplication()
        {
            if (_shuttingDown)
            {
                return;
            }

            _shuttingDown = true;

            if (_mainWindow != null)
            {
                try
                {
                    _mainWindow.CloseForAppShutdown();
                }
                catch
                {
                }

                _mainWindow = null;
            }

            if (_app != null)
            {
                try
                {
                    _app.Shutdown(0);
                }
                catch
                {
                }
            }
        }
    }
}
