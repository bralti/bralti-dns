using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using BraltiDNS.Core;
using BraltiDNS.Core.Models;
using BraltiDNS.Core.Presets;
using BraltiDNS.Core.SystemIntegration;
using BraltiDNS.Core.Validation;
using BraltiDNS.UI.Localization;
using BraltiDNS.UI.Primitives;
using BraltiDNS.UI.Services;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Views
{
    public sealed class SettingsView : UserControl
    {
        private sealed class PresetComboItem
        {
            public PresetComboItem(int index, string label)
            {
                Index = index;
                Label = label ?? string.Empty;
            }

            public int Index { get; private set; }
            public string Label { get; private set; }
        }

        private readonly AppStateController _controller;
        private readonly LocalizationService _localization;
        private readonly ScrollViewer _scroller;

        private readonly TextBlock _generalSectionLabel;
        private readonly SettingRow _languageRow;
        private readonly SegmentedSwitch _languageSwitch;
        private readonly SettingRow _startupRow;
        private readonly CompactToggleSwitch _startupToggle;
        private readonly SettingRow _serviceRow;
        private readonly CompactToggleSwitch _serviceToggle;
        private readonly InlineErrorBanner _settingsErrorBanner;

        private readonly AccordionSection _advancedAccordion;
        private readonly TextBlock _presetTitleText;
        private readonly ComboBox _presetCombo;
        private readonly TextBlock _presetDescText;

        private readonly StackPanel _dnsSectionPanel;
        private readonly TextBlock _dnsTitleText;
        private readonly SegmentedSwitch _dnsSwitch;
        private readonly TextBlock _dnsHintText;

        private readonly StackPanel _customArgsSectionPanel;
        private readonly TextBlock _customArgsLabel;
        private readonly Border _customArgsBoxBorder;
        private readonly TextBox _customArgsBox;
        private readonly TextBlock _customArgsPlaceholder;
        private readonly TextBlock _customArgsFeedbackText;
        private readonly AppButton _resetArgsButton;
        private readonly AppButton _saveArgsButton;

        private readonly AccordionSection _diagAccordion;
        private readonly BoundedLogViewer _logViewer;

        private readonly TextBlock _footerVersionText;
        private readonly AppButton _footerWebsiteLink;
        private readonly TextBlock _footerLicenseText;

        private AppUiState _lastState;
        private bool _suppressUiEvents;
        private bool _customArgsDirty;
        private string _activeValidationKey = string.Empty;
        private bool _showSavedFeedback;
        private bool _disposed;

        public SettingsView(AppStateController controller)
        {
            if (controller == null)
            {
                throw new ArgumentNullException("controller");
            }

            _controller = controller;
            _localization = controller.Localization;

            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            _scroller = new ScrollViewer();
            _scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _scroller.PanningMode = PanningMode.VerticalOnly;

            StackPanel outer = new StackPanel();
            outer.Margin = new Thickness(LightTheme.SpaceLG, LightTheme.SpaceSM, LightTheme.SpaceLG, LightTheme.SpaceLG);

            // GENERAL section header
            _generalSectionLabel = new TextBlock();
            _generalSectionLabel.FontFamily = LightTheme.UiFontFamily;
            _generalSectionLabel.FontSize = LightTheme.TypeSectionLabelSize;
            _generalSectionLabel.FontWeight = FontWeights.SemiBold;
            _generalSectionLabel.Foreground = LightTheme.TextTertiaryBrush;
            _generalSectionLabel.Margin = new Thickness(4.0, 0.0, 4.0, 6.0);

            // Grouped Apple-style Card
            CardContainer generalCard = new CardContainer();
            StackPanel generalStack = new StackPanel();

            _languageSwitch = new SegmentedSwitch();
            _languageSwitch.TabIndex = 1;
            _languageSwitch.SelectionChanged += OnLanguageSelectionChanged;

            _languageRow = new SettingRow();
            _languageRow.TrailingControl = _languageSwitch;

            _startupToggle = new CompactToggleSwitch();
            _startupToggle.Tone = CompactToggleTone.AccentBlue;
            _startupToggle.TabIndex = 2;
            _startupToggle.ToggleRequested += OnStartupToggleRequested;

            _startupRow = new SettingRow();
            _startupRow.TrailingControl = _startupToggle;

            _serviceToggle = new CompactToggleSwitch();
            _serviceToggle.Tone = CompactToggleTone.AccentBlue;
            _serviceToggle.TabIndex = 3;
            _serviceToggle.ToggleRequested += OnServiceToggleRequested;

            _serviceRow = new SettingRow();
            _serviceRow.TrailingControl = _serviceToggle;

            generalStack.Children.Add(_languageRow);
            generalStack.Children.Add(CardContainer.CreateDivider());
            generalStack.Children.Add(_startupRow);
            generalStack.Children.Add(CardContainer.CreateDivider());
            generalStack.Children.Add(_serviceRow);
            generalCard.Child = generalStack;

            // Inline Settings ErrorBanner (hidden unless service/startup/config recovery notice occurs)
            _settingsErrorBanner = new InlineErrorBanner();
            _settingsErrorBanner.Margin = new Thickness(0.0, LightTheme.SpaceMD, 0.0, 0.0);
            KeyboardNavigation.SetTabIndex(_settingsErrorBanner, 4);
            _settingsErrorBanner.Visibility = Visibility.Collapsed;
            _settingsErrorBanner.PrimaryActionClicked += OnSettingsErrorPrimaryClicked;
            _settingsErrorBanner.DismissClicked += OnSettingsErrorDismissClicked;

            // Advanced Accordion (collapsed by default on first run)
            _advancedAccordion = new AccordionSection();
            _advancedAccordion.LeadingIcon = VectorIconKind.Sliders;
            _advancedAccordion.Margin = new Thickness(0.0, LightTheme.SpaceMD, 0.0, 0.0);
            _advancedAccordion.ExpandedChanged += OnAdvancedExpandedChanged;

            StackPanel advancedBody = new StackPanel();
            advancedBody.Margin = new Thickness(LightTheme.SpaceLG, LightTheme.SpaceMD, LightTheme.SpaceLG, LightTheme.SpaceLG);

            // ISP Profile Preset Selector
            _presetTitleText = CreateBodyPrimaryLabel();

            _presetCombo = new ComboBox();
            _presetCombo.Height = 36.0;
            _presetCombo.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
            _presetCombo.FontFamily = LightTheme.UiFontFamily;
            _presetCombo.FontSize = LightTheme.TypeBodyPrimarySize;
            _presetCombo.Foreground = LightTheme.TextPrimaryBrush;
            _presetCombo.DisplayMemberPath = "Label";
            _presetCombo.FocusVisualStyle = LightTheme.CreateFocusVisualStyle(LightTheme.RadiusControl + 2.0, 2.0);
            _presetCombo.Template = BuildLightComboBoxTemplate();
            _presetCombo.ItemContainerStyle = BuildComboBoxItemStyle();
            _presetCombo.SelectionChanged += OnPresetSelectionChanged;

            _presetDescText = CreateSubLabel();
            _presetDescText.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);

            // DNS Resolver Segmented Switch (hidden when Custom preset is selected)
            _dnsSectionPanel = new StackPanel();
            _dnsSectionPanel.Margin = new Thickness(0.0, 14.0, 0.0, 0.0);

            _dnsTitleText = CreateBodyPrimaryLabel();

            _dnsSwitch = new SegmentedSwitch();
            _dnsSwitch.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
            _dnsSwitch.SelectionChanged += OnDnsSelectionChanged;

            _dnsHintText = CreateSubLabel();
            _dnsHintText.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);

            _dnsSectionPanel.Children.Add(_dnsTitleText);
            _dnsSectionPanel.Children.Add(_dnsSwitch);
            _dnsSectionPanel.Children.Add(_dnsHintText);

            // Custom Arguments Editor (visible ONLY when Custom preset == 5)
            _customArgsSectionPanel = new StackPanel();
            _customArgsSectionPanel.Margin = new Thickness(0.0, 14.0, 0.0, 0.0);
            _customArgsSectionPanel.Visibility = Visibility.Collapsed;

            _customArgsLabel = CreateBodyPrimaryLabel();

            _customArgsBoxBorder = new Border();
            _customArgsBoxBorder.Background = LightTheme.SurfaceCardBrush;
            _customArgsBoxBorder.BorderBrush = LightTheme.BorderControlBrush;
            _customArgsBoxBorder.BorderThickness = new Thickness(1.0);
            _customArgsBoxBorder.CornerRadius = new CornerRadius(LightTheme.RadiusControl);
            _customArgsBoxBorder.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
            _customArgsBoxBorder.SnapsToDevicePixels = true;

            Grid customBoxGrid = new Grid();

            _customArgsBox = new TextBox();
            _customArgsBox.BorderThickness = new Thickness(0.0);
            _customArgsBox.Background = Brushes.Transparent;
            _customArgsBox.Foreground = LightTheme.TextPrimaryBrush;
            _customArgsBox.FontFamily = LightTheme.MonoFontFamily;
            _customArgsBox.FontSize = LightTheme.TypeMonoSize;
            _customArgsBox.Padding = new Thickness(10.0, 8.0, 10.0, 8.0);
            _customArgsBox.MinHeight = 58.0;
            _customArgsBox.TextWrapping = TextWrapping.Wrap;
            _customArgsBox.AcceptsReturn = false;
            _customArgsBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _customArgsBox.FlowDirection = FlowDirection.LeftToRight;
            _customArgsBox.TextAlignment = TextAlignment.Left;
            _customArgsBox.FocusVisualStyle = LightTheme.CreateFocusVisualStyle(LightTheme.RadiusControl, 1.0);
            _customArgsBox.TextChanged += OnCustomArgsTextChanged;
            _customArgsBox.GotKeyboardFocus += OnCustomArgsFocusChanged;
            _customArgsBox.LostKeyboardFocus += OnCustomArgsFocusChanged;

            _customArgsPlaceholder = new TextBlock();
            _customArgsPlaceholder.FontFamily = LightTheme.MonoFontFamily;
            _customArgsPlaceholder.FontSize = LightTheme.TypeMonoSize;
            _customArgsPlaceholder.Foreground = LightTheme.TextTertiaryBrush;
            _customArgsPlaceholder.Padding = new Thickness(12.0, 9.0, 12.0, 9.0);
            _customArgsPlaceholder.TextWrapping = TextWrapping.Wrap;
            _customArgsPlaceholder.FlowDirection = FlowDirection.LeftToRight;
            _customArgsPlaceholder.TextAlignment = TextAlignment.Left;
            _customArgsPlaceholder.IsHitTestVisible = false;

            customBoxGrid.Children.Add(_customArgsPlaceholder);
            customBoxGrid.Children.Add(_customArgsBox);
            _customArgsBoxBorder.Child = customBoxGrid;

            _customArgsFeedbackText = CreateSubLabel();
            _customArgsFeedbackText.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
            _customArgsFeedbackText.Visibility = Visibility.Collapsed;

            StackPanel customArgsActions = new StackPanel();
            customArgsActions.Orientation = Orientation.Horizontal;
            customArgsActions.HorizontalAlignment = HorizontalAlignment.Right;
            customArgsActions.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);

            _resetArgsButton = new AppButton(AppButtonVariant.Secondary);
            _resetArgsButton.Height = 32.0;
            _resetArgsButton.FontSize = LightTheme.TypeSettingSubSize;
            _resetArgsButton.Click += OnResetCustomArgsClicked;

            _saveArgsButton = new AppButton(AppButtonVariant.Primary);
            _saveArgsButton.Height = 32.0;
            _saveArgsButton.FontSize = LightTheme.TypeSettingSubSize;
            _saveArgsButton.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
            _saveArgsButton.Click += OnSaveCustomArgsClicked;

            customArgsActions.Children.Add(_resetArgsButton);
            customArgsActions.Children.Add(_saveArgsButton);

            _customArgsSectionPanel.Children.Add(_customArgsLabel);
            _customArgsSectionPanel.Children.Add(_customArgsBoxBorder);
            _customArgsSectionPanel.Children.Add(_customArgsFeedbackText);
            _customArgsSectionPanel.Children.Add(customArgsActions);

            // Nested Diagnostics Accordion (collapsed by default)
            _diagAccordion = new AccordionSection();
            _diagAccordion.IsNested = true;
            _diagAccordion.Margin = new Thickness(0.0, 16.0, 0.0, 0.0);
            _diagAccordion.ExpandedChanged += OnDiagnosticsExpandedChanged;

            _logViewer = new BoundedLogViewer();
            _logViewer.Margin = new Thickness(LightTheme.SpaceMD, LightTheme.SpaceSM, LightTheme.SpaceMD, LightTheme.SpaceMD);
            _logViewer.ClearRequested += OnClearLogsRequested;
            _diagAccordion.BodyContent = _logViewer;

            advancedBody.Children.Add(_presetTitleText);
            advancedBody.Children.Add(_presetCombo);
            advancedBody.Children.Add(_presetDescText);
            advancedBody.Children.Add(_dnsSectionPanel);
            advancedBody.Children.Add(_customArgsSectionPanel);
            advancedBody.Children.Add(_diagAccordion);
            _advancedAccordion.BodyContent = advancedBody;

            // Quiet Footer
            StackPanel footer = new StackPanel();
            footer.Margin = new Thickness(0.0, LightTheme.SpaceLG, 0.0, 4.0);
            footer.HorizontalAlignment = HorizontalAlignment.Center;

            StackPanel footerTopRow = new StackPanel();
            footerTopRow.Orientation = Orientation.Horizontal;
            footerTopRow.HorizontalAlignment = HorizontalAlignment.Center;

            _footerVersionText = new TextBlock();
            _footerVersionText.FontFamily = LightTheme.UiFontFamily;
            _footerVersionText.FontSize = LightTheme.TypeCaptionSize;
            _footerVersionText.Foreground = LightTheme.TextTertiaryBrush;
            _footerVersionText.VerticalAlignment = VerticalAlignment.Center;

            TextBlock dotSep = new TextBlock();
            dotSep.Text = "\u2022";
            dotSep.FontFamily = LightTheme.UiFontFamily;
            dotSep.FontSize = LightTheme.TypeCaptionSize;
            dotSep.Foreground = LightTheme.TextTertiaryBrush;
            dotSep.Margin = new Thickness(6.0, 0.0, 6.0, 0.0);
            dotSep.VerticalAlignment = VerticalAlignment.Center;

            _footerWebsiteLink = new AppButton(AppButtonVariant.TextLink);
            _footerWebsiteLink.FontSize = LightTheme.TypeCaptionSize;
            _footerWebsiteLink.MinHeight = 20.0;
            _footerWebsiteLink.Padding = new Thickness(2.0, 0.0, 2.0, 0.0);
            _footerWebsiteLink.VerticalAlignment = VerticalAlignment.Center;
            _footerWebsiteLink.ToolTip = BraltiConstants.WebsiteUrl;
            _footerWebsiteLink.Click += OnWebsiteClicked;

            footerTopRow.Children.Add(_footerVersionText);
            footerTopRow.Children.Add(dotSep);
            footerTopRow.Children.Add(_footerWebsiteLink);

            _footerLicenseText = new TextBlock();
            _footerLicenseText.FontFamily = LightTheme.UiFontFamily;
            _footerLicenseText.FontSize = LightTheme.TypeCaptionSize;
            _footerLicenseText.Foreground = LightTheme.TextTertiaryBrush;
            _footerLicenseText.HorizontalAlignment = HorizontalAlignment.Center;
            _footerLicenseText.Margin = new Thickness(0.0, 2.0, 0.0, 0.0);

            footer.Children.Add(footerTopRow);
            footer.Children.Add(_footerLicenseText);

            outer.Children.Add(_generalSectionLabel);
            outer.Children.Add(generalCard);
            outer.Children.Add(_settingsErrorBanner);
            outer.Children.Add(_advancedAccordion);
            outer.Children.Add(footer);

            _scroller.Content = outer;
            Content = _scroller;

            InitializeOptionControls();
            ApplyLocalization();
            ApplyState(_controller.CurrentState);
            ApplyLogs(_controller.CurrentLogs);
        }

        public void ExpandDiagnostics()
        {
            if (_disposed)
            {
                return;
            }

            _advancedAccordion.SetExpanded(true, false);
            _controller.SetAdvancedExpanded(true);
            _diagAccordion.SetExpanded(true, false);
            Task unused = _controller.RefreshLogsAsync();
            _scroller.ScrollToBottom();
        }

        public void ApplyState(AppUiState state)
        {
            if (_disposed || state == null)
            {
                return;
            }

            _lastState = state;
            _suppressUiEvents = true;
            try
            {
                _languageSwitch.SelectValue(state.Language, false);

                _startupToggle.SetCheckedState(state.StartWithWindowsEnabled);
                _startupToggle.IsBusy = state.IsStartupBusy;

                _serviceToggle.SetCheckedState(state.PermanentServiceEnabled);
                _serviceToggle.IsBusy = state.IsServiceBusy;
                _serviceRow.Subtitle = _localization.Get(
                    state.PermanentServiceEnabled
                        ? "Settings.Service.SubtitleOn"
                        : "Settings.Service.SubtitleOff");

                _advancedAccordion.SetExpanded(state.AdvancedExpanded, false);

                int presetIndex = PresetCatalog.IsValidPresetIndex(state.ActivePresetIndex)
                    ? state.ActivePresetIndex
                    : 0;
                _presetCombo.SelectedIndex = presetIndex;
                UpdatePresetVisibilityAndDesc(presetIndex);

                string dnsValue = state.DnsResolver == DnsResolverChoice.Quad9
                    ? ServiceConfig.DnsQuad9Name
                    : ServiceConfig.DnsYandexName;
                _dnsSwitch.SelectValue(dnsValue, false);

                if (!_customArgsDirty)
                {
                    _customArgsBox.Text = state.CustomArgs ?? string.Empty;
                    UpdateCustomArgsPlaceholder();
                }

                UpdateSaveButtonLabel(state);
                ShowSettingsErrorBanner(state);
                UpdateFooterVersion(state.Version);
            }
            finally
            {
                _suppressUiEvents = false;
            }
        }

        public void ApplyLogs(LogViewSnapshot snapshot)
        {
            if (_disposed || snapshot == null)
            {
                return;
            }

            _logViewer.SetLogs(snapshot.Lines, snapshot.TotalCount);
        }

        public void ApplyLocalization()
        {
            if (_disposed)
            {
                return;
            }

            _suppressUiEvents = true;
            try
            {
                _generalSectionLabel.Text = _localization.Get("Settings.Section.General");

                _languageRow.Title = _localization.Get("Settings.Language.Title");
                AutomationProperties.SetName(_languageSwitch, _languageRow.Title);
                Dictionary<string, string> langLabels = new Dictionary<string, string>();
                langLabels[UiPreferences.LanguageEnglish] = _localization.Get("Settings.Language.English");
                langLabels[UiPreferences.LanguageArabic] = _localization.Get("Settings.Language.Arabic");
                _languageSwitch.UpdateLabels(langLabels);

                _startupRow.Title = _localization.Get("Settings.Startup.Title");
                _startupRow.Subtitle = _localization.Get("Settings.Startup.Subtitle");

                _serviceRow.Title = _localization.Get("Settings.Service.Title");
                bool permOn = _lastState != null && _lastState.PermanentServiceEnabled;
                _serviceRow.Subtitle = _localization.Get(
                    permOn ? "Settings.Service.SubtitleOn" : "Settings.Service.SubtitleOff");

                _advancedAccordion.Title = _localization.Get("Settings.Advanced.Title");
                _advancedAccordion.Subtitle = _localization.Get("Settings.Advanced.Subtitle");

                _presetTitleText.Text = _localization.Get("Settings.Preset.Title");
                AutomationProperties.SetName(_presetCombo, _presetTitleText.Text);
                int currentPreset = _presetCombo.SelectedIndex >= 0
                    ? _presetCombo.SelectedIndex
                    : (_lastState != null ? _lastState.ActivePresetIndex : 0);
                RefreshPresetComboItems(currentPreset);
                UpdatePresetVisibilityAndDesc(currentPreset);

                _dnsTitleText.Text = _localization.Get("Settings.Dns.Title");
                AutomationProperties.SetName(_dnsSwitch, _dnsTitleText.Text);
                Dictionary<string, string> dnsLabels = new Dictionary<string, string>();
                dnsLabels[ServiceConfig.DnsYandexName] = _localization.Get("Settings.Dns.Yandex");
                dnsLabels[ServiceConfig.DnsQuad9Name] = _localization.Get("Settings.Dns.Quad9");
                _dnsSwitch.UpdateLabels(dnsLabels);
                _dnsHintText.Text = _localization.Get("Settings.Dns.Hint");

                _customArgsLabel.Text = _localization.Get("Settings.CustomArgs.Label");
                AutomationProperties.SetName(_customArgsBox, _customArgsLabel.Text);
                _customArgsPlaceholder.Text = _localization.Get("Settings.CustomArgs.Placeholder");
                _resetArgsButton.SetText(_localization.Get("Settings.CustomArgs.Reset"));
                UpdateSaveButtonLabel(_lastState ?? _controller.CurrentState);
                RefreshCustomArgsFeedbackVisuals();

                _diagAccordion.Title = _localization.Get("Settings.Diag.Title");
                _logViewer.UpdateLocalization(
                    _localization.Get("Settings.Diag.LineCount"),
                    _localization.Get("Settings.Diag.Copy"),
                    _localization.Get("Settings.Diag.Copied"),
                    _localization.Get("Settings.Diag.Clear"),
                    _localization.Get("Settings.Diag.Empty"),
                    _localization.Get("Settings.Diag.Title"));

                UpdateFooterVersion(_lastState != null ? _lastState.Version : BraltiConstants.AppVersion);
                _footerWebsiteLink.SetText(LocalizationService.IsolateLtr(_localization.Get("Settings.Footer.Website")));
                _footerLicenseText.Text = _localization.Get("Settings.Footer.License");

                if (_lastState != null)
                {
                    ShowSettingsErrorBanner(_lastState);
                }
            }
            finally
            {
                _suppressUiEvents = false;
            }
        }

        public void Cleanup()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _languageSwitch.SelectionChanged -= OnLanguageSelectionChanged;
            _startupToggle.ToggleRequested -= OnStartupToggleRequested;
            _serviceToggle.ToggleRequested -= OnServiceToggleRequested;
            _settingsErrorBanner.PrimaryActionClicked -= OnSettingsErrorPrimaryClicked;
            _settingsErrorBanner.DismissClicked -= OnSettingsErrorDismissClicked;
            _advancedAccordion.ExpandedChanged -= OnAdvancedExpandedChanged;
            _presetCombo.SelectionChanged -= OnPresetSelectionChanged;
            _dnsSwitch.SelectionChanged -= OnDnsSelectionChanged;
            _customArgsBox.TextChanged -= OnCustomArgsTextChanged;
            _customArgsBox.GotKeyboardFocus -= OnCustomArgsFocusChanged;
            _customArgsBox.LostKeyboardFocus -= OnCustomArgsFocusChanged;
            _resetArgsButton.Click -= OnResetCustomArgsClicked;
            _saveArgsButton.Click -= OnSaveCustomArgsClicked;
            _diagAccordion.ExpandedChanged -= OnDiagnosticsExpandedChanged;
            _logViewer.ClearRequested -= OnClearLogsRequested;
            _footerWebsiteLink.Click -= OnWebsiteClicked;
        }

        private void InitializeOptionControls()
        {
            _suppressUiEvents = true;
            try
            {
                _languageSwitch.SetOptions(new SegmentOption[]
                {
                    new SegmentOption(UiPreferences.LanguageEnglish, _localization.Get("Settings.Language.English")),
                    new SegmentOption(UiPreferences.LanguageArabic, _localization.Get("Settings.Language.Arabic"))
                });

                _dnsSwitch.SetOptions(new SegmentOption[]
                {
                    new SegmentOption(ServiceConfig.DnsYandexName, _localization.Get("Settings.Dns.Yandex")),
                    new SegmentOption(ServiceConfig.DnsQuad9Name, _localization.Get("Settings.Dns.Quad9"))
                });

                RefreshPresetComboItems(0);
            }
            finally
            {
                _suppressUiEvents = false;
            }
        }

        private void RefreshPresetComboItems(int selectedIndex)
        {
            IList<PresetDefinition> presets = PresetCatalog.All;
            List<PresetComboItem> items = new List<PresetComboItem>(presets.Count);
            for (int i = 0; i < presets.Count; i++)
            {
                PresetDefinition def = presets[i];
                items.Add(new PresetComboItem(def.Index, _localization.Get(def.NameResourceKey)));
            }

            _presetCombo.ItemsSource = items;
            if (selectedIndex >= 0 && selectedIndex < items.Count)
            {
                _presetCombo.SelectedIndex = selectedIndex;
            }
            else
            {
                _presetCombo.SelectedIndex = 0;
            }
        }

        private void UpdatePresetVisibilityAndDesc(int presetIndex)
        {
            PresetDefinition def = PresetCatalog.GetByIndex(presetIndex);
            _presetDescText.Text = _localization.Get(def.DescResourceKey);

            bool isCustom = presetIndex == PresetCatalog.CustomPresetIndex;
            // SPK-3: Hide DNS Resolver when Custom preset is selected.
            _dnsSectionPanel.Visibility = isCustom ? Visibility.Collapsed : Visibility.Visible;
            _customArgsSectionPanel.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateSaveButtonLabel(AppUiState state)
        {
            bool active = state != null &&
                (state.ProtectionState == ProtectionState.Protected ||
                 state.ProtectionState == ProtectionState.Connecting ||
                 state.ProtectionState == ProtectionState.Reconnecting);

            _saveArgsButton.SetText(_localization.Get(
                active ? "Settings.CustomArgs.SaveAndApply" : "Settings.CustomArgs.Save"));
        }

        private void UpdateFooterVersion(string version)
        {
            string ver = string.IsNullOrEmpty(version) ? BraltiConstants.AppVersion : version;
            _footerVersionText.Text = LocalizationService.IsolateLtr(
                _localization.Format("Settings.Footer.Version", ver));
        }

        private void ShowSettingsErrorBanner(AppUiState state)
        {
            if (state == null || state.SettingsErrorCode == BraltiErrorCode.None)
            {
                _settingsErrorBanner.Hide();
                return;
            }

            ErrorDescriptor desc = ErrorCodeMapper.GetDescriptor(state.SettingsErrorCode);
            string title = _localization.Get(desc.TitleKey);
            string body = state.SettingsErrorCode == BraltiErrorCode.ERR_UNKNOWN
                ? _localization.Format(desc.BodyKey, state.SettingsNativeErrorCode)
                : _localization.Get(desc.BodyKey);
            string tag = desc.UseNumericCodeTag
                ? _localization.Format(desc.TagKey, state.SettingsNativeErrorCode)
                : _localization.Get(desc.TagKey);

            string primaryLabel = null;
            if (!desc.IsInfoOnly)
            {
                switch (desc.PrimaryAction)
                {
                    case ErrorPrimaryAction.TryAgain:
                        primaryLabel = _localization.Get("Error.Action.TryAgain");
                        break;
                    case ErrorPrimaryAction.ViewDiagnostics:
                        primaryLabel = _localization.Get("Error.Action.ViewDiagnostics");
                        break;
                }
            }

            _settingsErrorBanner.Show(
                title,
                body,
                tag,
                primaryLabel,
                _localization.Get("Error.Action.Dismiss"),
                desc.IsInfoOnly);
        }

        private void UpdateCustomArgsPlaceholder()
        {
            _customArgsPlaceholder.Visibility = string.IsNullOrEmpty(_customArgsBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void RefreshCustomArgsFeedbackVisuals()
        {
            if (!string.IsNullOrEmpty(_activeValidationKey))
            {
                _customArgsBoxBorder.BorderBrush = LightTheme.StatusErrorFillBrush;
                _customArgsFeedbackText.Foreground = LightTheme.StatusErrorTextBrush;
                _customArgsFeedbackText.Text = _localization.Get(_activeValidationKey);
                _customArgsFeedbackText.Visibility = Visibility.Visible;
            }
            else if (_showSavedFeedback)
            {
                _customArgsBoxBorder.BorderBrush = _customArgsBox.IsKeyboardFocused
                    ? LightTheme.AccentPrimaryBrush
                    : LightTheme.BorderControlBrush;
                _customArgsFeedbackText.Foreground = LightTheme.StatusProtectedTextBrush;
                _customArgsFeedbackText.Text = _localization.Get("Settings.CustomArgs.Saved");
                _customArgsFeedbackText.Visibility = Visibility.Visible;
            }
            else
            {
                _customArgsBoxBorder.BorderBrush = _customArgsBox.IsKeyboardFocused
                    ? LightTheme.AccentPrimaryBrush
                    : LightTheme.BorderControlBrush;
                _customArgsFeedbackText.Visibility = Visibility.Collapsed;
            }
        }

        private void OnLanguageSelectionChanged(object sender, string languageCode)
        {
            if (_suppressUiEvents || _disposed)
            {
                return;
            }

            _controller.SetLanguage(languageCode);
        }

        private void OnStartupToggleRequested(object sender, bool targetEnabled)
        {
            if (_suppressUiEvents || _disposed)
            {
                return;
            }

            Task unused = _controller.SetStartWithWindowsAsync(targetEnabled);
        }

        private void OnServiceToggleRequested(object sender, bool targetEnabled)
        {
            if (_suppressUiEvents || _disposed)
            {
                return;
            }

            Task unused = _controller.SetPermanentServiceAsync(targetEnabled);
        }

        private void OnAdvancedExpandedChanged(object sender, bool expanded)
        {
            if (_suppressUiEvents || _disposed)
            {
                return;
            }

            _controller.SetAdvancedExpanded(expanded);
        }

        private void OnDiagnosticsExpandedChanged(object sender, bool expanded)
        {
            if (_suppressUiEvents || _disposed)
            {
                return;
            }

            if (expanded)
            {
                Task unused = _controller.RefreshLogsAsync();
            }
        }

        private void OnPresetSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressUiEvents || _disposed)
            {
                return;
            }

            int idx = _presetCombo.SelectedIndex;
            if (!PresetCatalog.IsValidPresetIndex(idx))
            {
                return;
            }

            UpdatePresetVisibilityAndDesc(idx);
            _activeValidationKey = string.Empty;
            _showSavedFeedback = false;
            RefreshCustomArgsFeedbackVisuals();

            if (idx == PresetCatalog.CustomPresetIndex)
            {
                // Never start/restart protection or discard unsaved custom edits on preset selection alone.
                bool isDisconnected = _lastState == null || _lastState.ProtectionState == ProtectionState.Disconnected;
                if (isDisconnected && !_customArgsDirty && !string.IsNullOrWhiteSpace(_customArgsBox.Text))
                {
                    ArgumentValidationResult check = ArgumentValidator.Validate(_customArgsBox.Text);
                    if (check.IsValid)
                    {
                        DnsResolverChoice dns = GetSelectedDnsChoice();
                        Task unused = _controller.SavePresetOrDnsAsync(idx, dns);
                    }
                }

                return;
            }

            _customArgsDirty = false;
            DnsResolverChoice currentDns = GetSelectedDnsChoice();
            Task unusedTask = _controller.SavePresetOrDnsAsync(idx, currentDns);
        }

        private void OnDnsSelectionChanged(object sender, string resolverName)
        {
            if (_suppressUiEvents || _disposed)
            {
                return;
            }

            int presetIdx = _presetCombo.SelectedIndex;
            if (!PresetCatalog.IsValidPresetIndex(presetIdx) || presetIdx == PresetCatalog.CustomPresetIndex)
            {
                return;
            }

            DnsResolverChoice choice = PresetCatalog.ParseDnsResolver(resolverName);
            Task unused = _controller.SavePresetOrDnsAsync(presetIdx, choice);
        }

        private void OnCustomArgsTextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateCustomArgsPlaceholder();
            if (_suppressUiEvents || _disposed)
            {
                return;
            }

            _customArgsDirty = true;
            _activeValidationKey = string.Empty;
            _showSavedFeedback = false;
            RefreshCustomArgsFeedbackVisuals();
        }

        private void OnCustomArgsFocusChanged(object sender, KeyboardFocusChangedEventArgs e)
        {
            RefreshCustomArgsFeedbackVisuals();
        }

        private void OnResetCustomArgsClicked(object sender, RoutedEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            _customArgsDirty = true;
            _activeValidationKey = string.Empty;
            _showSavedFeedback = false;
            _customArgsBox.Text = PresetCatalog.DefaultCustomArgsPlaceholder;
            _customArgsBox.CaretIndex = _customArgsBox.Text.Length;
            RefreshCustomArgsFeedbackVisuals();
        }

        private async void OnSaveCustomArgsClicked(object sender, RoutedEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            string raw = _customArgsBox.Text ?? string.Empty;
            ArgumentValidationResult localCheck = ArgumentValidator.Validate(raw);
            if (!localCheck.IsValid)
            {
                _activeValidationKey = localCheck.ValidationKey;
                _showSavedFeedback = false;
                RefreshCustomArgsFeedbackVisuals();
                return;
            }

            _saveArgsButton.IsEnabled = false;
            try
            {
                string errKey = await _controller.SaveCustomArgsAsync(raw);
                if (_disposed)
                {
                    return;
                }

                if (!string.IsNullOrEmpty(errKey))
                {
                    _activeValidationKey = errKey;
                    _showSavedFeedback = false;
                }
                else
                {
                    _customArgsDirty = false;
                    _activeValidationKey = string.Empty;
                    _showSavedFeedback = true;
                }

                RefreshCustomArgsFeedbackVisuals();
            }
            finally
            {
                if (!_disposed)
                {
                    _saveArgsButton.IsEnabled = true;
                }
            }
        }

        private void OnClearLogsRequested(object sender, EventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            Task unused = _controller.ClearLogsAsync();
        }

        public bool TryCloseOpenDropDown()
        {
            if (_presetCombo != null && _presetCombo.IsDropDownOpen)
            {
                _presetCombo.IsDropDownOpen = false;
                return true;
            }

            return false;
        }

        private void OnSettingsErrorPrimaryClicked(object sender, EventArgs e)
        {
            if (_disposed || _lastState == null)
            {
                return;
            }

            ErrorDescriptor desc = ErrorCodeMapper.GetDescriptor(_lastState.SettingsErrorCode);
            if (desc.PrimaryAction == ErrorPrimaryAction.ViewDiagnostics)
            {
                ExpandDiagnostics();
            }
            else if (desc.PrimaryAction == ErrorPrimaryAction.TryAgain)
            {
                Task unused = _controller.RetryLastSettingsOperationAsync();
            }
        }

        private void OnSettingsErrorDismissClicked(object sender, EventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            _controller.DismissSettingsError();
        }

        private void OnWebsiteClicked(object sender, RoutedEventArgs e)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(BraltiConstants.WebsiteUrl);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
            }
        }

        private DnsResolverChoice GetSelectedDnsChoice()
        {
            return PresetCatalog.ParseDnsResolver(_dnsSwitch.SelectedValue);
        }

        private static TextBlock CreateBodyPrimaryLabel()
        {
            TextBlock tb = new TextBlock();
            tb.FontFamily = LightTheme.UiFontFamily;
            tb.FontSize = LightTheme.TypeBodyPrimarySize;
            tb.FontWeight = FontWeights.Medium;
            tb.Foreground = LightTheme.TextPrimaryBrush;
            tb.TextWrapping = TextWrapping.Wrap;
            return tb;
        }

        private static TextBlock CreateSubLabel()
        {
            TextBlock tb = new TextBlock();
            tb.FontFamily = LightTheme.UiFontFamily;
            tb.FontSize = LightTheme.TypeSettingSubSize;
            tb.FontWeight = FontWeights.Regular;
            tb.Foreground = LightTheme.TextSecondaryBrush;
            tb.LineHeight = LightTheme.TypeSettingSubLineHeight;
            tb.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            tb.TextWrapping = TextWrapping.Wrap;
            return tb;
        }

        private static Style BuildComboBoxItemStyle()
        {
            Style style = new Style(typeof(ComboBoxItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, LightTheme.TextPrimaryBrush));
            style.Setters.Add(new Setter(Control.BackgroundProperty, LightTheme.SurfaceCardBrush));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10.0, 8.0, 10.0, 8.0)));
            style.Setters.Add(new Setter(Control.FontFamilyProperty, LightTheme.UiFontFamily));
            style.Setters.Add(new Setter(Control.FontSizeProperty, LightTheme.TypeBodyPrimarySize));
            style.Setters.Add(new Setter(Control.CursorProperty, Cursors.Hand));

            ControlTemplate itemTemplate = new ControlTemplate(typeof(ComboBoxItem));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "PART_ItemBorder";
            bd.SetValue(Border.BackgroundProperty, LightTheme.SurfaceCardBrush);
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6.0));
            bd.SetValue(Border.MarginProperty, new Thickness(2.0, 1.0, 2.0, 1.0));
            bd.SetBinding(Border.PaddingProperty, new Binding("Padding")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            itemTemplate.VisualTree = bd;

            Trigger hoverTrigger = new Trigger();
            hoverTrigger.Property = ComboBoxItem.IsHighlightedProperty;
            hoverTrigger.Value = true;
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, LightTheme.SurfaceSubtleBrush, "PART_ItemBorder"));
            itemTemplate.Triggers.Add(hoverTrigger);

            Trigger selectedTrigger = new Trigger();
            selectedTrigger.Property = ComboBoxItem.IsSelectedProperty;
            selectedTrigger.Value = true;
            selectedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, LightTheme.AccentSoftSurfaceBrush, "PART_ItemBorder"));
            selectedTrigger.Setters.Add(new Setter(Control.ForegroundProperty, LightTheme.AccentPrimaryBrush));
            itemTemplate.Triggers.Add(selectedTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, itemTemplate));
            return style;
        }

        private static ControlTemplate BuildLightComboBoxTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(ComboBox));

            FrameworkElementFactory root = new FrameworkElementFactory(typeof(Grid));

            // ToggleButton covering entire box
            FrameworkElementFactory toggle = new FrameworkElementFactory(typeof(ToggleButton));
            toggle.Name = "PART_Toggle";
            toggle.SetValue(FrameworkElement.FocusableProperty, false);
            toggle.SetValue(Control.IsTabStopProperty, false);
            toggle.SetValue(ToggleButton.ClickModeProperty, ClickMode.Press);
            toggle.SetValue(FrameworkElement.CursorProperty, Cursors.Hand);
            toggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsDropDownOpen")
            {
                Mode = BindingMode.TwoWay,
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });

            ControlTemplate toggleTemplate = new ControlTemplate(typeof(ToggleButton));
            FrameworkElementFactory outerBorder = new FrameworkElementFactory(typeof(Border));
            outerBorder.Name = "PART_ComboBorder";
            outerBorder.SetValue(Border.BackgroundProperty, LightTheme.SurfaceCardBrush);
            outerBorder.SetValue(Border.BorderBrushProperty, LightTheme.BorderControlBrush);
            outerBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1.0));
            outerBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(LightTheme.RadiusControl));
            outerBorder.SetValue(Border.PaddingProperty, new Thickness(12.0, 0.0, 10.0, 0.0));
            outerBorder.SetValue(Border.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory grid = new FrameworkElementFactory(typeof(Grid));
            FrameworkElementFactory col1 = new FrameworkElementFactory(typeof(ColumnDefinition));
            col1.SetValue(ColumnDefinition.WidthProperty, new GridLength(1.0, GridUnitType.Star));
            FrameworkElementFactory col2 = new FrameworkElementFactory(typeof(ColumnDefinition));
            col2.SetValue(ColumnDefinition.WidthProperty, GridLength.Auto);
            grid.AppendChild(col1);
            grid.AppendChild(col2);

            FrameworkElementFactory chevron = new FrameworkElementFactory(typeof(VectorIcon));
            chevron.SetValue(VectorIcon.KindProperty, VectorIconKind.ChevronDown);
            chevron.SetValue(VectorIcon.IconSizeProperty, 16.0);
            chevron.SetValue(VectorIcon.ForegroundProperty, LightTheme.TextSecondaryBrush);
            chevron.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            chevron.SetValue(FrameworkElement.MarginProperty, new Thickness(8.0, 0.0, 0.0, 0.0));
            chevron.SetValue(Grid.ColumnProperty, 1);
            grid.AppendChild(chevron);

            outerBorder.AppendChild(grid);
            toggleTemplate.VisualTree = outerBorder;

            Trigger mouseOverTrigger = new Trigger();
            mouseOverTrigger.Property = UIElement.IsMouseOverProperty;
            mouseOverTrigger.Value = true;
            mouseOverTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, LightTheme.BorderControlHoverBrush, "PART_ComboBorder"));
            mouseOverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, LightTheme.SurfaceCardHoverBrush, "PART_ComboBorder"));
            toggleTemplate.Triggers.Add(mouseOverTrigger);

            toggle.SetValue(Control.TemplateProperty, toggleTemplate);

            // Selected item presenter
            FrameworkElementFactory contentSite = new FrameworkElementFactory(typeof(ContentPresenter));
            contentSite.Name = "ContentSite";
            contentSite.SetValue(UIElement.IsHitTestVisibleProperty, false);
            contentSite.SetValue(FrameworkElement.MarginProperty, new Thickness(12.0, 0.0, 34.0, 0.0));
            contentSite.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            contentSite.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            contentSite.SetBinding(ContentPresenter.ContentProperty, new Binding("SelectionBoxItem")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            contentSite.SetBinding(ContentPresenter.ContentTemplateProperty, new Binding("SelectionBoxItemTemplate")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });

            // Light dropdown popup (flat 1px hairline border, zero GPU shader effects)
            FrameworkElementFactory popup = new FrameworkElementFactory(typeof(Popup));
            popup.Name = "PART_Popup";
            popup.SetValue(Popup.PlacementProperty, PlacementMode.Bottom);
            popup.SetValue(Popup.AllowsTransparencyProperty, false);
            popup.SetValue(FrameworkElement.FocusableProperty, false);
            popup.SetValue(Popup.PopupAnimationProperty, PopupAnimation.None);
            popup.SetBinding(Popup.IsOpenProperty, new Binding("IsDropDownOpen")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });

            FrameworkElementFactory popupBorder = new FrameworkElementFactory(typeof(Border));
            popupBorder.SetValue(Border.BackgroundProperty, LightTheme.SurfaceCardBrush);
            popupBorder.SetValue(Border.BorderBrushProperty, LightTheme.BorderSubtleBrush);
            popupBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1.0));
            popupBorder.SetValue(Border.PaddingProperty, new Thickness(3.0));
            popupBorder.SetValue(Border.SnapsToDevicePixelsProperty, true);
            popupBorder.SetBinding(FrameworkElement.MinWidthProperty, new Binding("ActualWidth")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });

            FrameworkElementFactory itemsScroll = new FrameworkElementFactory(typeof(ScrollViewer));
            itemsScroll.SetValue(ScrollViewer.MaxHeightProperty, 240.0);
            itemsScroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);

            FrameworkElementFactory itemsHost = new FrameworkElementFactory(typeof(ItemsPresenter));
            itemsScroll.AppendChild(itemsHost);
            popupBorder.AppendChild(itemsScroll);
            popup.AppendChild(popupBorder);

            root.AppendChild(toggle);
            root.AppendChild(contentSite);
            root.AppendChild(popup);
            template.VisualTree = root;

            return template;
        }
    }
}
