using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using BraltiDNS.Core.Models;
using BraltiDNS.Core.SystemIntegration;
using BraltiDNS.UI.Localization;
using BraltiDNS.UI.Primitives;
using BraltiDNS.UI.Services;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Views
{
    public sealed class MainView : UserControl
    {
        private readonly AppStateController _controller;
        private readonly LocalizationService _localization;
        private readonly Action<bool> _openSettingsAction;

        private readonly StatusPill _statusPill;
        private readonly HeroToggleSwitch _heroToggle;
        private readonly TextBlock _headlineText;
        private readonly TextBlock _subtitleText;
        private readonly AppButton _stopTryingButton;
        private readonly StatusPill _serviceBadge;
        private readonly InlineErrorBanner _errorBanner;

        private AppUiState _lastState;
        private bool _animateNextTransition;
        private bool _disposed;

        public MainView(AppStateController controller, Action<bool> openSettingsAction)
        {
            if (controller == null)
            {
                throw new ArgumentNullException("controller");
            }

            _controller = controller;
            _localization = controller.Localization;
            _openSettingsAction = openSettingsAction;

            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            ScrollViewer scroller = new ScrollViewer();
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroller.PanningMode = PanningMode.VerticalOnly;

            StackPanel outer = new StackPanel();
            outer.Margin = new Thickness(LightTheme.SpaceLG, LightTheme.SpaceMD, LightTheme.SpaceLG, LightTheme.SpaceLG);

            // Hero Connection Card
            CardContainer heroCard = new CardContainer();
            heroCard.Padding = new Thickness(LightTheme.SpaceXL, LightTheme.Space2XL, LightTheme.SpaceXL, LightTheme.Space2XL);

            StackPanel heroContent = new StackPanel();
            heroContent.HorizontalAlignment = HorizontalAlignment.Stretch;

            _statusPill = new StatusPill();
            _statusPill.HorizontalAlignment = HorizontalAlignment.Center;

            _heroToggle = new HeroToggleSwitch();
            _heroToggle.HorizontalAlignment = HorizontalAlignment.Center;
            _heroToggle.Margin = new Thickness(0.0, LightTheme.SpaceXL, 0.0, LightTheme.SpaceXL);
            _heroToggle.TabIndex = 1;
            _heroToggle.ToggleRequested += OnHeroToggleRequested;

            _headlineText = new TextBlock();
            _headlineText.FontFamily = LightTheme.UiFontFamily;
            _headlineText.FontSize = LightTheme.TypeHeroStatusSize;
            _headlineText.FontWeight = FontWeights.SemiBold;
            _headlineText.Foreground = LightTheme.TextPrimaryBrush;
            _headlineText.LineHeight = LightTheme.TypeHeroStatusLineHeight;
            _headlineText.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            _headlineText.TextAlignment = TextAlignment.Center;
            _headlineText.TextWrapping = TextWrapping.Wrap;

            _subtitleText = new TextBlock();
            _subtitleText.FontFamily = LightTheme.UiFontFamily;
            _subtitleText.FontSize = LightTheme.TypeBodyRegularSize;
            _subtitleText.FontWeight = FontWeights.Regular;
            _subtitleText.Foreground = LightTheme.TextSecondaryBrush;
            _subtitleText.LineHeight = LightTheme.TypeBodyRegularLineHeight;
            _subtitleText.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            _subtitleText.TextAlignment = TextAlignment.Center;
            _subtitleText.TextWrapping = TextWrapping.Wrap;
            _subtitleText.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);

            _stopTryingButton = new AppButton(AppButtonVariant.TextLink);
            _stopTryingButton.HorizontalAlignment = HorizontalAlignment.Center;
            _stopTryingButton.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
            _stopTryingButton.TabIndex = 2;
            _stopTryingButton.Visibility = Visibility.Collapsed;
            _stopTryingButton.Click += OnStopTryingClicked;

            _serviceBadge = new StatusPill();
            _serviceBadge.HorizontalAlignment = HorizontalAlignment.Center;
            _serviceBadge.Margin = new Thickness(0.0, 14.0, 0.0, 0.0);
            _serviceBadge.Visibility = Visibility.Collapsed;

            heroContent.Children.Add(_statusPill);
            heroContent.Children.Add(_heroToggle);
            heroContent.Children.Add(_headlineText);
            heroContent.Children.Add(_subtitleText);
            heroContent.Children.Add(_stopTryingButton);
            heroContent.Children.Add(_serviceBadge);

            heroCard.Child = heroContent;

            // Inline Error Banner (strictly collapsed unless in Error state)
            _errorBanner = new InlineErrorBanner();
            _errorBanner.Margin = new Thickness(0.0, LightTheme.SpaceMD, 0.0, 0.0);
            KeyboardNavigation.SetTabIndex(_errorBanner, 3);
            _errorBanner.Visibility = Visibility.Collapsed;
            _errorBanner.PrimaryActionClicked += OnErrorPrimaryClicked;
            _errorBanner.DismissClicked += OnErrorDismissClicked;

            outer.Children.Add(heroCard);
            outer.Children.Add(_errorBanner);

            scroller.Content = outer;
            Content = scroller;

            ApplyState(_controller.CurrentState);
        }

        public void ApplyState(AppUiState state)
        {
            if (_disposed || state == null)
            {
                return;
            }

            _lastState = state;
            bool animate = _animateNextTransition;
            _animateNextTransition = false;

            switch (state.ProtectionState)
            {
                case ProtectionState.Protected:
                    _statusPill.SetState(StatusPillVariant.Protected, _localization.Get("Status.Pill.Protected"));
                    _heroToggle.SetVisualState(HeroToggleVisualState.On, animate);
                    _headlineText.Text = _localization.Get("Home.Headline.Protected");
                    _subtitleText.Text = _localization.Get("Home.Subtitle.Protected");
                    _stopTryingButton.Visibility = Visibility.Collapsed;
                    _errorBanner.Hide();
                    UpdateServiceBadge(state, true);
                    break;

                case ProtectionState.Connecting:
                    _statusPill.SetState(StatusPillVariant.Transitioning, _localization.Get("Status.Pill.Connecting"));
                    _heroToggle.SetVisualState(HeroToggleVisualState.Transitioning, animate);
                    _headlineText.Text = _localization.Get("Home.Headline.Connecting");
                    _subtitleText.Text = _localization.Get("Home.Subtitle.Connecting");
                    _stopTryingButton.Visibility = Visibility.Collapsed;
                    _serviceBadge.Visibility = Visibility.Collapsed;
                    _errorBanner.Hide();
                    break;

                case ProtectionState.Disconnecting:
                    _statusPill.SetState(StatusPillVariant.Transitioning, _localization.Get("Status.Pill.Disconnecting"));
                    _heroToggle.SetVisualState(HeroToggleVisualState.Transitioning, animate);
                    _headlineText.Text = _localization.Get("Home.Headline.Disconnecting");
                    _subtitleText.Text = _localization.Get("Home.Subtitle.Disconnecting");
                    _stopTryingButton.Visibility = Visibility.Collapsed;
                    _serviceBadge.Visibility = Visibility.Collapsed;
                    _errorBanner.Hide();
                    break;

                case ProtectionState.Reconnecting:
                    _statusPill.SetState(StatusPillVariant.Transitioning, _localization.Get("Status.Pill.Reconnecting"));
                    _heroToggle.SetVisualState(HeroToggleVisualState.Transitioning, false);
                    _headlineText.Text = _localization.Get("Home.Headline.Reconnecting");
                    int attempt = state.RetryAttempt > 0 ? state.RetryAttempt : 1;
                    int maxRetries = state.RetryMax > 0 ? state.RetryMax : 3;
                    _subtitleText.Text = _localization.Format("Home.Subtitle.Reconnecting", attempt, maxRetries);
                    _stopTryingButton.SetText(_localization.Get("Home.Action.StopRetrying"));
                    _stopTryingButton.Visibility = Visibility.Visible;
                    _serviceBadge.Visibility = Visibility.Collapsed;
                    _errorBanner.Hide();
                    break;

                case ProtectionState.Error:
                    _statusPill.SetState(StatusPillVariant.Error, _localization.Get("Status.Pill.Error"));
                    _heroToggle.SetVisualState(HeroToggleVisualState.Off, false);
                    _headlineText.Text = _localization.Get(
                        state.StoppedMidSession ? "Home.Headline.ErrorStopped" : "Home.Headline.ErrorStart");
                    _subtitleText.Text = _localization.Get("Home.Subtitle.Error");
                    _stopTryingButton.Visibility = Visibility.Collapsed;
                    _serviceBadge.Visibility = Visibility.Collapsed;
                    ShowHomeErrorBanner(state);
                    break;

                default:
                    _statusPill.SetState(StatusPillVariant.Disconnected, _localization.Get("Status.Pill.Disconnected"));
                    _heroToggle.SetVisualState(HeroToggleVisualState.Off, animate);
                    _headlineText.Text = _localization.Get("Home.Headline.Disconnected");
                    _subtitleText.Text = _localization.Get(
                        state.PermanentServiceEnabled
                            ? "Home.Subtitle.DisconnectedServicePaused"
                            : "Home.Subtitle.Disconnected");
                    _stopTryingButton.Visibility = Visibility.Collapsed;
                    _errorBanner.Hide();
                    UpdateServiceBadge(state, false);
                    break;
            }

            AutomationProperties.SetName(_heroToggle, _localization.Get("Home.A11y.ToggleSwitch"));
            AutomationProperties.SetHelpText(
                _heroToggle,
                _localization.Get(
                    state.ProtectionState == ProtectionState.Protected
                        ? "Home.A11y.ToggleHelpOn"
                        : "Home.A11y.ToggleHelpOff"));
        }

        public void ApplyLocalization()
        {
            ApplyState(_lastState ?? _controller.CurrentState);
        }

        public void Cleanup()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _heroToggle.ToggleRequested -= OnHeroToggleRequested;
            _stopTryingButton.Click -= OnStopTryingClicked;
            _errorBanner.PrimaryActionClicked -= OnErrorPrimaryClicked;
            _errorBanner.DismissClicked -= OnErrorDismissClicked;
        }

        private void UpdateServiceBadge(AppUiState state, bool isProtected)
        {
            if (!state.PermanentServiceEnabled)
            {
                _serviceBadge.Visibility = Visibility.Collapsed;
                return;
            }

            string badgeText = _localization.Get(
                isProtected ? "Home.Badge.ServiceActive" : "Home.Badge.ServicePaused");
            _serviceBadge.SetState(StatusPillVariant.ServiceBadge, badgeText);
            _serviceBadge.Visibility = Visibility.Visible;
        }

        private void ShowHomeErrorBanner(AppUiState state)
        {
            BraltiErrorCode errCode = state.ActiveErrorCode != BraltiErrorCode.None
                ? state.ActiveErrorCode
                : BraltiErrorCode.ERR_UNKNOWN;

            ErrorDescriptor desc = ErrorCodeMapper.GetDescriptor(errCode);
            string title = _localization.Get(desc.TitleKey);
            string body = errCode == BraltiErrorCode.ERR_UNKNOWN
                ? _localization.Format(desc.BodyKey, state.NativeErrorCode)
                : _localization.Get(desc.BodyKey);
            string tag = desc.UseNumericCodeTag
                ? _localization.Format(desc.TagKey, state.NativeErrorCode)
                : _localization.Get(desc.TagKey);

            string primaryActionLabel = ResolveActionLabel(desc.PrimaryAction);
            string dismissLabel = _localization.Get("Error.Action.Dismiss");

            _errorBanner.Show(title, body, tag, primaryActionLabel, dismissLabel, desc.IsInfoOnly);
        }

        private string ResolveActionLabel(ErrorPrimaryAction action)
        {
            switch (action)
            {
                case ErrorPrimaryAction.TryAgain:
                    return _localization.Get("Error.Action.TryAgain");
                case ErrorPrimaryAction.OpenSettings:
                    return _localization.Get("Error.Action.OpenSettings");
                case ErrorPrimaryAction.ViewDiagnostics:
                    return _localization.Get("Error.Action.ViewDiagnostics");
                default:
                    return null;
            }
        }

        private void OnHeroToggleRequested(object sender, bool targetOn)
        {
            if (_disposed)
            {
                return;
            }

            _animateNextTransition = true;
            if (targetOn)
            {
                Task unused = _controller.ConnectAsync();
            }
            else
            {
                Task unused = _controller.DisconnectAsync();
            }
        }

        private void OnStopTryingClicked(object sender, RoutedEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            Task unused = _controller.CancelRecoveryAsync();
        }

        private void OnErrorPrimaryClicked(object sender, EventArgs e)
        {
            if (_disposed || _lastState == null)
            {
                return;
            }

            ErrorDescriptor desc = ErrorCodeMapper.GetDescriptor(_lastState.ActiveErrorCode);
            switch (desc.PrimaryAction)
            {
                case ErrorPrimaryAction.TryAgain:
                    _animateNextTransition = true;
                    Task unused = _controller.ConnectAsync();
                    break;
                case ErrorPrimaryAction.OpenSettings:
                    if (_openSettingsAction != null)
                    {
                        _openSettingsAction(false);
                    }

                    break;
                case ErrorPrimaryAction.ViewDiagnostics:
                    if (_openSettingsAction != null)
                    {
                        _openSettingsAction(true);
                    }

                    break;
            }
        }

        private void OnErrorDismissClicked(object sender, EventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            _controller.DismissHomeError();
        }
    }
}
