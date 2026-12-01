using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Primitives
{
    public enum HeaderBarMode
    {
        Main = 0,
        Settings = 1
    }

    public sealed class HeaderBar : Grid
    {
        private readonly StackPanel _mainLeadingPanel;
        private readonly TextBlock _brandText;
        private readonly AppButton _settingsButton;

        private readonly StackPanel _settingsLeadingPanel;
        private readonly AppButton _backButton;
        private readonly TextBlock _settingsTitleText;

        private HeaderBarMode _mode;

        public HeaderBar()
        {
            Height = 56.0;
            Margin = new Thickness(LightTheme.SpaceLG, 0.0, LightTheme.SpaceLG, 0.0);
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            ColumnDefinition colLeading = new ColumnDefinition();
            colLeading.Width = new GridLength(1.0, GridUnitType.Star);
            ColumnDefinition colTrailing = new ColumnDefinition();
            colTrailing.Width = GridLength.Auto;
            ColumnDefinitions.Add(colLeading);
            ColumnDefinitions.Add(colTrailing);

            // Main mode leading: 24x24 brand shield + BraltiDNS wordmark
            _mainLeadingPanel = new StackPanel();
            _mainLeadingPanel.Orientation = Orientation.Horizontal;
            _mainLeadingPanel.VerticalAlignment = VerticalAlignment.Center;

            VectorIcon brandMark = new VectorIcon(VectorIconKind.ShieldCheck, 24.0, LightTheme.AccentPrimaryBrush);
            brandMark.VerticalAlignment = VerticalAlignment.Center;

            _brandText = new TextBlock();
            _brandText.Text = "BraltiDNS";
            _brandText.FontFamily = LightTheme.UiFontFamily;
            _brandText.FontSize = LightTheme.TypeNavTitleSize;
            _brandText.FontWeight = FontWeights.SemiBold;
            _brandText.Foreground = LightTheme.TextPrimaryBrush;
            _brandText.VerticalAlignment = VerticalAlignment.Center;
            _brandText.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);

            _mainLeadingPanel.Children.Add(brandMark);
            _mainLeadingPanel.Children.Add(_brandText);
            Grid.SetColumn(_mainLeadingPanel, 0);

            // Main mode trailing: Settings GhostIcon button (36x36)
            _settingsButton = new AppButton(AppButtonVariant.GhostIcon);
            _settingsButton.IconKind = VectorIconKind.SettingsGear;
            _settingsButton.VerticalAlignment = VerticalAlignment.Center;
            _settingsButton.TabIndex = 0;
            _settingsButton.Click += OnSettingsButtonClick;
            Grid.SetColumn(_settingsButton, 1);

            // Settings mode leading: Back GhostIcon button (RTL mirrored automatically) + Settings title
            _settingsLeadingPanel = new StackPanel();
            _settingsLeadingPanel.Orientation = Orientation.Horizontal;
            _settingsLeadingPanel.VerticalAlignment = VerticalAlignment.Center;
            _settingsLeadingPanel.Visibility = Visibility.Collapsed;

            _backButton = new AppButton(AppButtonVariant.GhostIcon);
            _backButton.IconKind = VectorIconKind.ChevronBack;
            _backButton.VerticalAlignment = VerticalAlignment.Center;
            _backButton.TabIndex = 0;
            _backButton.Click += OnBackButtonClick;

            _settingsTitleText = new TextBlock();
            _settingsTitleText.Text = "Settings";
            _settingsTitleText.FontFamily = LightTheme.UiFontFamily;
            _settingsTitleText.FontSize = LightTheme.TypeNavTitleSize;
            _settingsTitleText.FontWeight = FontWeights.SemiBold;
            _settingsTitleText.Foreground = LightTheme.TextPrimaryBrush;
            _settingsTitleText.VerticalAlignment = VerticalAlignment.Center;
            _settingsTitleText.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);

            _settingsLeadingPanel.Children.Add(_backButton);
            _settingsLeadingPanel.Children.Add(_settingsTitleText);
            Grid.SetColumn(_settingsLeadingPanel, 0);

            Children.Add(_mainLeadingPanel);
            Children.Add(_settingsButton);
            Children.Add(_settingsLeadingPanel);

            SetMode(HeaderBarMode.Main);
            UpdateLocalization("BraltiDNS", "Settings", "Open Settings", "Back to Home");
        }

        public event EventHandler SettingsClicked;
        public event EventHandler BackClicked;

        public HeaderBarMode Mode
        {
            get { return _mode; }
            set { SetMode(value); }
        }

        public void SetMode(HeaderBarMode mode)
        {
            _mode = mode;
            bool isMain = mode == HeaderBarMode.Main;
            _mainLeadingPanel.Visibility = isMain ? Visibility.Visible : Visibility.Collapsed;
            _settingsButton.Visibility = isMain ? Visibility.Visible : Visibility.Collapsed;
            _settingsLeadingPanel.Visibility = isMain ? Visibility.Collapsed : Visibility.Visible;
        }

        public void UpdateLocalization(
            string brandName,
            string settingsTitle,
            string settingsTooltip,
            string backTooltip)
        {
            _brandText.Text = brandName ?? "BraltiDNS";
            _settingsTitleText.Text = settingsTitle ?? "Settings";

            string safeSettingsTip = settingsTooltip ?? "Open Settings";
            _settingsButton.ToolTip = safeSettingsTip;
            AutomationProperties.SetName(_settingsButton, safeSettingsTip);

            string safeBackTip = backTooltip ?? "Back to Home";
            _backButton.ToolTip = safeBackTip;
            AutomationProperties.SetName(_backButton, safeBackTip);
        }

        private void OnSettingsButtonClick(object sender, RoutedEventArgs e)
        {
            EventHandler handler = SettingsClicked;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void OnBackButtonClick(object sender, RoutedEventArgs e)
        {
            EventHandler handler = BackClicked;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }
}
