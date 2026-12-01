using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using BraltiDNS.Core.Models;
using BraltiDNS.UI.Localization;
using BraltiDNS.UI.Services;

namespace BraltiDNS.UI.Tray
{
    public sealed class TrayController : IDisposable
    {
        private const int MaxNotifyIconTooltipLength = 63;
        private const int QunsAcceptsNotifications = 5;

        private readonly AppStateController _controller;
        private readonly LocalizationService _localization;
        private readonly Action _openHomeAction;
        private readonly Action _openSettingsAction;
        private readonly Action _exitApplicationAction;
        private readonly TrayIconRenderer _iconRenderer;

        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _openItem;
        private readonly ToolStripMenuItem _toggleItem;
        private readonly ToolStripMenuItem _serviceStatusItem;
        private readonly ToolStripMenuItem _settingsItem;
        private readonly ToolStripMenuItem _exitItem;

        private Font _boldFont;
        private AppUiState _lastState;
        private bool _disposed;

        public TrayController(
            AppStateController controller,
            Action openHomeAction,
            Action openSettingsAction,
            Action exitApplicationAction)
        {
            if (controller == null)
            {
                throw new ArgumentNullException("controller");
            }

            _controller = controller;
            _localization = controller.Localization;
            _openHomeAction = openHomeAction;
            _openSettingsAction = openSettingsAction;
            _exitApplicationAction = exitApplicationAction;
            _iconRenderer = new TrayIconRenderer();

            _menu = new ContextMenuStrip();
            _openItem = new ToolStripMenuItem();
            _boldFont = new Font(_menu.Font, FontStyle.Bold);
            _openItem.Font = _boldFont;
            _openItem.Click += OnOpenClicked;

            _toggleItem = new ToolStripMenuItem();
            _toggleItem.Click += OnToggleClicked;

            _serviceStatusItem = new ToolStripMenuItem();
            _serviceStatusItem.Enabled = false;

            _settingsItem = new ToolStripMenuItem();
            _settingsItem.Click += OnSettingsClicked;

            _exitItem = new ToolStripMenuItem();
            _exitItem.Click += OnExitClicked;

            _menu.Items.Add(_openItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_toggleItem);
            _menu.Items.Add(_serviceStatusItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_settingsItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_exitItem);

            _notifyIcon = new NotifyIcon();
            _notifyIcon.ContextMenuStrip = _menu;
            _notifyIcon.MouseClick += OnTrayMouseClick;
            _notifyIcon.DoubleClick += OnTrayDoubleClick;

            _controller.StateChanged += OnStateChanged;
            _localization.LanguageChanged += OnLanguageChanged;

            _lastState = _controller.CurrentState;
            ApplyState(_lastState);
            _notifyIcon.Visible = true;
        }

        public void ShowFirstMinimizedNoticeIfAllowed()
        {
            if (_disposed)
            {
                return;
            }

            AppUiState state = _controller.CurrentState;
            if (state.HasShownTrayNotice)
            {
                return;
            }

            _controller.MarkTrayNoticeShown();

            // FR-22: Strictly suppress tray balloons during full-screen D3D games / Focus Assist.
            if (!CanShowNotificationSafely())
            {
                return;
            }

            try
            {
                string title = _localization.Get("Tray.Notice.MinimizedTitle");
                string body = _localization.Get("Tray.Notice.MinimizedBody");
                _notifyIcon.ShowBalloonTip(3000, title, body, ToolTipIcon.Info);
            }
            catch
            {
            }
        }

        public static bool CanShowNotificationSafely()
        {
            try
            {
                int quns;
                int hr = SHQueryUserNotificationState(out quns);
                return hr == 0 && quns == QunsAcceptsNotifications;
            }
            catch
            {
                return false;
            }
        }

        private void OnStateChanged(object sender, AppUiState state)
        {
            if (_disposed || state == null)
            {
                return;
            }

            _lastState = state;
            ApplyState(state);
        }

        private void OnLanguageChanged(object sender, EventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            ApplyState(_lastState ?? _controller.CurrentState);
        }

        private void ApplyState(AppUiState state)
        {
            RightToLeft rtl = _localization.IsRtl ? RightToLeft.Yes : RightToLeft.No;
            _menu.RightToLeft = rtl;
            for (int i = 0; i < _menu.Items.Count; i++)
            {
                _menu.Items[i].RightToLeft = rtl;
            }

            TrayVisualState iconState = MapVisualState(state.ProtectionState);
            _notifyIcon.Icon = _iconRenderer.GetIcon(iconState);

            string tooltipKey = ResolveTooltipKey(state);
            string tooltip = _localization.Get(tooltipKey);
            if (tooltip.Length > MaxNotifyIconTooltipLength)
            {
                tooltip = tooltip.Substring(0, MaxNotifyIconTooltipLength);
            }

            _notifyIcon.Text = tooltip;

            _openItem.Text = _localization.Get("Tray.Menu.Open");

            switch (state.ProtectionState)
            {
                case ProtectionState.Protected:
                    _toggleItem.Text = _localization.Get("Tray.Menu.Disconnect");
                    _toggleItem.Enabled = true;
                    break;
                case ProtectionState.Connecting:
                case ProtectionState.Reconnecting:
                    _toggleItem.Text = _localization.Get("Tray.Menu.Connecting");
                    _toggleItem.Enabled = false;
                    break;
                case ProtectionState.Disconnecting:
                    _toggleItem.Text = _localization.Get("Tray.Menu.Disconnecting");
                    _toggleItem.Enabled = false;
                    break;
                default:
                    _toggleItem.Text = _localization.Get("Tray.Menu.Connect");
                    _toggleItem.Enabled = true;
                    break;
            }

            if (!state.PermanentServiceEnabled)
            {
                _serviceStatusItem.Text = _localization.Get("Tray.Menu.ServiceOff");
            }
            else if (state.ProtectionState == ProtectionState.Protected)
            {
                _serviceStatusItem.Text = _localization.Get("Tray.Menu.ServiceActive");
            }
            else
            {
                _serviceStatusItem.Text = _localization.Get("Tray.Menu.ServicePaused");
            }

            _settingsItem.Text = _localization.Get("Tray.Menu.Settings");
            _exitItem.Text = state.PermanentServiceEnabled
                ? _localization.Get("Tray.Menu.ExitKeepService")
                : _localization.Get("Tray.Menu.ExitStop");
        }

        private static TrayVisualState MapVisualState(ProtectionState state)
        {
            switch (state)
            {
                case ProtectionState.Protected:
                    return TrayVisualState.Protected;
                case ProtectionState.Connecting:
                case ProtectionState.Disconnecting:
                case ProtectionState.Reconnecting:
                    return TrayVisualState.Transitioning;
                case ProtectionState.Error:
                    return TrayVisualState.Error;
                default:
                    return TrayVisualState.Disconnected;
            }
        }

        private static string ResolveTooltipKey(AppUiState state)
        {
            switch (state.ProtectionState)
            {
                case ProtectionState.Protected:
                    return state.PermanentServiceEnabled
                        ? "Tray.Tooltip.ProtectedService"
                        : "Tray.Tooltip.Protected";
                case ProtectionState.Connecting:
                    return "Tray.Tooltip.Connecting";
                case ProtectionState.Disconnecting:
                    return "Tray.Tooltip.Disconnecting";
                case ProtectionState.Reconnecting:
                    return "Tray.Tooltip.Reconnecting";
                case ProtectionState.Error:
                    return "Tray.Tooltip.Error";
                default:
                    return "Tray.Tooltip.Disconnected";
            }
        }

        private void OnTrayMouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _openHomeAction != null)
            {
                _openHomeAction();
            }
        }

        private void OnTrayDoubleClick(object sender, EventArgs e)
        {
            if (_openHomeAction != null)
            {
                _openHomeAction();
            }
        }

        private void OnOpenClicked(object sender, EventArgs e)
        {
            if (_openHomeAction != null)
            {
                _openHomeAction();
            }
        }

        private void OnSettingsClicked(object sender, EventArgs e)
        {
            if (_openSettingsAction != null)
            {
                _openSettingsAction();
            }
        }

        private void OnToggleClicked(object sender, EventArgs e)
        {
            AppUiState state = _controller.CurrentState;
            if (state.ProtectionState == ProtectionState.Protected)
            {
                Task unused = _controller.DisconnectAsync();
            }
            else if (state.ProtectionState == ProtectionState.Disconnected ||
                     state.ProtectionState == ProtectionState.Error)
            {
                Task unused = _controller.ConnectAsync();
            }
        }

        private async void OnExitClicked(object sender, EventArgs e)
        {
            _toggleItem.Enabled = false;
            _exitItem.Enabled = false;

            AppUiState state = _controller.CurrentState;
            if (!state.PermanentServiceEnabled)
            {
                try
                {
                    Task shutdownTask = _controller.ShutdownForAppExitAsync();
                    await Task.WhenAny(shutdownTask, Task.Delay(3000));
                }
                catch
                {
                }
            }

            if (_exitApplicationAction != null)
            {
                _exitApplicationAction();
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            _controller.StateChanged -= OnStateChanged;
            _localization.LanguageChanged -= OnLanguageChanged;

            _notifyIcon.MouseClick -= OnTrayMouseClick;
            _notifyIcon.DoubleClick -= OnTrayDoubleClick;
            _openItem.Click -= OnOpenClicked;
            _toggleItem.Click -= OnToggleClicked;
            _settingsItem.Click -= OnSettingsClicked;
            _exitItem.Click -= OnExitClicked;

            try
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
            catch
            {
            }

            try
            {
                _menu.Dispose();
            }
            catch
            {
            }

            if (_boldFont != null)
            {
                _boldFont.Dispose();
                _boldFont = null;
            }

            _iconRenderer.Dispose();
        }

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int pquns);
    }
}
