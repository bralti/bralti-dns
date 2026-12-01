using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using BraltiDNS.Core.SystemIntegration;
using BraltiDNS.UI.Localization;
using BraltiDNS.UI.Primitives;
using BraltiDNS.UI.Services;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Views
{
    public sealed class MainWindow : Window
    {
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaCaptionColor = 35;
        private const int DwmwaTextColor = 36;

        // COLORREF (0x00BBGGRR) matching LightTheme.SurfaceCanvas (#F6F6F8) and TextPrimary (#1D1D1F)
        private const int LightCaptionColorRef = 0x00F8F6F6;
        private const int LightCaptionTextRef = 0x001F1D1D;

        private readonly AppStateController _controller;
        private readonly LocalizationService _localization;
        private readonly Action<bool> _onWindowClosedCallback;

        private readonly HeaderBar _headerBar;
        private readonly ContentControl _viewHost;
        private readonly MainView _mainView;
        private readonly SettingsView _settingsView;

        private bool _isSettingsMode;
        private bool _closingTriggered;
        private bool _suppressNoticeOnClose;

        public MainWindow(AppStateController controller, bool openToSettings, Action<bool> onWindowClosedCallback)
        {
            if (controller == null)
            {
                throw new ArgumentNullException("controller");
            }

            _controller = controller;
            _localization = controller.Localization;
            _onWindowClosedCallback = onWindowClosedCallback;

            Width = LightTheme.WindowDefaultWidth;
            MinWidth = LightTheme.WindowMinWidth;
            double maxWorkHeight = Math.Max(320.0, SystemParameters.WorkArea.Height - 16.0);
            Height = Math.Min(LightTheme.WindowDefaultHeight, maxWorkHeight);
            MinHeight = Math.Min(LightTheme.WindowMinHeight, Height);

            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanMinimize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            Background = LightTheme.SurfaceCanvasBrush;
            FontFamily = LightTheme.UiFontFamily;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            Grid shell = new Grid();
            RowDefinition headerRow = new RowDefinition();
            headerRow.Height = GridLength.Auto;
            RowDefinition contentRow = new RowDefinition();
            contentRow.Height = new GridLength(1.0, GridUnitType.Star);
            shell.RowDefinitions.Add(headerRow);
            shell.RowDefinitions.Add(contentRow);

            _headerBar = new HeaderBar();
            _headerBar.SettingsClicked += OnHeaderSettingsClicked;
            _headerBar.BackClicked += OnHeaderBackClicked;
            Grid.SetRow(_headerBar, 0);

            _viewHost = new ContentControl();
            _viewHost.IsTabStop = false;
            _viewHost.Focusable = false;
            Grid.SetRow(_viewHost, 1);

            _mainView = new MainView(_controller, OpenSettingsView);
            _settingsView = new SettingsView(_controller);

            shell.Children.Add(_headerBar);
            shell.Children.Add(_viewHost);
            Content = shell;

            _controller.StateChanged += OnControllerStateChanged;
            _controller.LogsUpdated += OnControllerLogsUpdated;
            _localization.LanguageChanged += OnLanguageChanged;

            PreviewKeyDown += OnWindowPreviewKeyDown;
            StateChanged += OnWindowStateChanged;
            Closing += OnWindowClosing;
            Closed += OnWindowClosed;

            ApplyLocalization();
            if (openToSettings)
            {
                NavigateToSettings(false);
            }
            else
            {
                NavigateToHome();
            }
        }

        public bool IsSettingsViewActive
        {
            get { return _isSettingsMode; }
        }

        public void NavigateToHome()
        {
            _isSettingsMode = false;
            _headerBar.SetMode(HeaderBarMode.Main);
            _viewHost.Content = _mainView;
            _mainView.ApplyState(_controller.CurrentState);
        }

        public void NavigateToSettings(bool expandDiagnostics)
        {
            _isSettingsMode = true;
            _controller.RefreshStartupEnabledFlag();
            _headerBar.SetMode(HeaderBarMode.Settings);
            _viewHost.Content = _settingsView;
            _settingsView.ApplyState(_controller.CurrentState);
            _settingsView.ApplyLogs(_controller.CurrentLogs);
            if (expandDiagnostics)
            {
                _settingsView.ExpandDiagnostics();
            }
        }

        public void CloseForAppShutdown()
        {
            _suppressNoticeOnClose = true;
            if (!_closingTriggered)
            {
                _closingTriggered = true;
                Close();
            }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ApplyWindows11LightCaptionBar();
        }

        private void ApplyWindows11LightCaptionBar()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero)
                {
                    return;
                }

                int darkMode = 0;
                int captionColor = LightCaptionColorRef;
                int textColor = LightCaptionTextRef;

                DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(int));
                DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref captionColor, sizeof(int));
                DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref textColor, sizeof(int));
            }
            catch
            {
                // Safely ignored on Windows 10 or older builds without DWM caption color support.
            }
        }

        private void OpenSettingsView(bool expandDiagnostics)
        {
            NavigateToSettings(expandDiagnostics);
        }

        private void OnHeaderSettingsClicked(object sender, EventArgs e)
        {
            NavigateToSettings(false);
        }

        private void OnHeaderBackClicked(object sender, EventArgs e)
        {
            NavigateToHome();
        }

        private void OnControllerStateChanged(object sender, AppUiState state)
        {
            if (_closingTriggered || state == null)
            {
                return;
            }

            _mainView.ApplyState(state);
            _settingsView.ApplyState(state);
        }

        private void OnControllerLogsUpdated(object sender, LogViewSnapshot snapshot)
        {
            if (_closingTriggered || snapshot == null)
            {
                return;
            }

            _settingsView.ApplyLogs(snapshot);
        }

        private void OnLanguageChanged(object sender, EventArgs e)
        {
            if (_closingTriggered)
            {
                return;
            }

            ApplyLocalization();
        }

        private void ApplyLocalization()
        {
            Title = _localization.Get("App.WindowTitle");
            FlowDirection = _localization.FlowDirection;

            _headerBar.UpdateLocalization(
                _localization.Get("App.BrandName"),
                _localization.Get("Nav.Settings"),
                _localization.Get("Nav.SettingsTooltip"),
                _localization.Get("Nav.BackTooltip"));

            _mainView.ApplyLocalization();
            _settingsView.ApplyLocalization();
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            Key effectiveKey = e.Key == Key.System ? e.SystemKey : e.Key;

            if (effectiveKey == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (!_isSettingsMode)
                {
                    NavigateToSettings(false);
                }

                e.Handled = true;
                return;
            }

            if (_isSettingsMode)
            {
                if (effectiveKey == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
                {
                    if (_settingsView != null && _settingsView.TryCloseOpenDropDown())
                    {
                        e.Handled = true;
                        return;
                    }

                    NavigateToHome();
                    e.Handled = true;
                    return;
                }

                if (Keyboard.Modifiers == ModifierKeys.Alt)
                {
                    bool backKey = _localization.IsRtl
                        ? effectiveKey == Key.Right
                        : effectiveKey == Key.Left;
                    if (backKey)
                    {
                        NavigateToHome();
                        e.Handled = true;
                    }
                }
            }
        }

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            // NFR-1 / Non-Goal #5: Close and destroy window on minimize-to-tray instead of hiding it.
            if (WindowState == WindowState.Minimized && !_closingTriggered)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (WindowState == WindowState.Minimized && !_closingTriggered)
                    {
                        _closingTriggered = true;
                        try
                        {
                            Close();
                        }
                        catch
                        {
                        }
                    }
                }));
            }
        }

        private void OnWindowClosing(object sender, CancelEventArgs e)
        {
            _closingTriggered = true;
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _closingTriggered = true;

            _controller.StateChanged -= OnControllerStateChanged;
            _controller.LogsUpdated -= OnControllerLogsUpdated;
            _localization.LanguageChanged -= OnLanguageChanged;

            _headerBar.SettingsClicked -= OnHeaderSettingsClicked;
            _headerBar.BackClicked -= OnHeaderBackClicked;
            PreviewKeyDown -= OnWindowPreviewKeyDown;
            StateChanged -= OnWindowStateChanged;
            Closing -= OnWindowClosing;
            Closed -= OnWindowClosed;

            _mainView.Cleanup();
            _settingsView.Cleanup();
            _viewHost.Content = null;
            Content = null;

            bool showTrayNotice = !_suppressNoticeOnClose;
            if (_onWindowClosedCallback != null)
            {
                _onWindowClosedCallback(showTrayNotice);
            }

            MemoryTrimmer.TrimCurrentProcessWorkingSet(true);
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(
            IntPtr hwnd,
            int dwAttribute,
            ref int pvAttribute,
            int cbAttribute);
    }
}
