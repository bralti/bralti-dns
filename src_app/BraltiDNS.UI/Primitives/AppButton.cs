using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Primitives
{
    public enum AppButtonVariant
    {
        Primary = 0,
        Secondary = 1,
        GhostIcon = 2,
        TextLink = 3
    }

    public sealed class AppButton : Button
    {
        private Border _chrome;
        private TextBlock _linkText;
        private VectorIcon _icon;
        private AppButtonVariant _variant;
        private VectorIconKind? _iconKind;
        private bool _isHovered;
        private bool _isPressedState;

        public AppButton()
            : this(AppButtonVariant.Secondary)
        {
        }

        public AppButton(AppButtonVariant variant)
        {
            FontFamily = LightTheme.UiFontFamily;
            FontSize = LightTheme.TypeBodyPrimarySize;
            FontWeight = FontWeights.Medium;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            FocusVisualStyle = LightTheme.CreateFocusVisualStyle(LightTheme.RadiusControl + 2.0, 2.0);
            Template = BuildTemplate();

            _variant = variant;
            ApplyVariantGeometry();

            MouseEnter += OnMouseEnterButton;
            MouseLeave += OnMouseLeaveButton;
            PreviewMouseLeftButtonDown += OnMouseDownButton;
            PreviewMouseLeftButtonUp += OnMouseUpButton;
            IsEnabledChanged += OnEnabledChanged;
            GotKeyboardFocus += OnFocusChanged;
            LostKeyboardFocus += OnFocusChanged;
        }

        public AppButtonVariant Variant
        {
            get { return _variant; }
            set
            {
                _variant = value;
                ApplyVariantGeometry();
                ApplyVisualState();
            }
        }

        public VectorIconKind? IconKind
        {
            get { return _iconKind; }
            set
            {
                _iconKind = value;
                UpdateIconContent();
            }
        }

        public void SetText(string text)
        {
            if (_variant == AppButtonVariant.TextLink)
            {
                if (_linkText == null)
                {
                    _linkText = new TextBlock();
                    _linkText.FontFamily = LightTheme.UiFontFamily;
                    _linkText.FontSize = LightTheme.TypeBodyRegularSize;
                    _linkText.FontWeight = FontWeights.Medium;
                }

                _linkText.Text = text ?? string.Empty;
                Content = _linkText;
                ApplyVisualState();
            }
            else if (_iconKind.HasValue && _variant != AppButtonVariant.GhostIcon)
            {
                StackPanel panel = new StackPanel();
                panel.Orientation = Orientation.Horizontal;
                panel.VerticalAlignment = VerticalAlignment.Center;

                _icon = new VectorIcon(_iconKind.Value, 14.0, Foreground);
                _icon.VerticalAlignment = VerticalAlignment.Center;
                _icon.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);

                TextBlock tb = new TextBlock();
                tb.Text = text ?? string.Empty;
                tb.VerticalAlignment = VerticalAlignment.Center;

                panel.Children.Add(_icon);
                panel.Children.Add(tb);
                Content = panel;
                ApplyVisualState();
            }
            else
            {
                Content = text ?? string.Empty;
            }
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            _chrome = GetTemplateChild("PART_Border") as Border;
            ApplyVisualState();
        }

        private void UpdateIconContent()
        {
            if (_variant == AppButtonVariant.GhostIcon && _iconKind.HasValue)
            {
                _icon = new VectorIcon(_iconKind.Value, 20.0, LightTheme.TextPrimaryBrush);
                _icon.HorizontalAlignment = HorizontalAlignment.Center;
                _icon.VerticalAlignment = VerticalAlignment.Center;
                Content = _icon;
                ApplyVisualState();
            }
        }

        private void ApplyVariantGeometry()
        {
            if (_variant == AppButtonVariant.GhostIcon)
            {
                Width = 36.0;
                Height = 36.0;
                Padding = new Thickness(0.0);
                UpdateIconContent();
            }
            else if (_variant == AppButtonVariant.TextLink)
            {
                Width = double.NaN;
                Height = double.NaN;
                MinHeight = 28.0;
                Padding = new Thickness(4.0, 2.0, 4.0, 2.0);
            }
            else
            {
                Width = double.NaN;
                Height = 34.0;
                Padding = new Thickness(14.0, 0.0, 14.0, 0.0);
            }
        }

        private void OnMouseEnterButton(object sender, MouseEventArgs e)
        {
            _isHovered = true;
            ApplyVisualState();
        }

        private void OnMouseLeaveButton(object sender, MouseEventArgs e)
        {
            _isHovered = false;
            _isPressedState = false;
            ApplyVisualState();
        }

        private void OnMouseDownButton(object sender, MouseButtonEventArgs e)
        {
            _isPressedState = true;
            ApplyVisualState();
        }

        private void OnMouseUpButton(object sender, MouseButtonEventArgs e)
        {
            _isPressedState = false;
            ApplyVisualState();
        }

        private void OnEnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            Opacity = IsEnabled ? 1.0 : 0.55;
            Cursor = IsEnabled ? Cursors.Hand : Cursors.Arrow;
            ApplyVisualState();
        }

        private void OnFocusChanged(object sender, KeyboardFocusChangedEventArgs e)
        {
            ApplyVisualState();
        }

        private void ApplyVisualState()
        {
            if (_chrome == null)
            {
                return;
            }

            switch (_variant)
            {
                case AppButtonVariant.Primary:
                    _chrome.BorderThickness = new Thickness(0.0);
                    _chrome.BorderBrush = Brushes.Transparent;
                    Foreground = LightTheme.TextInverseBrush;
                    if (_isPressedState)
                    {
                        _chrome.Background = LightTheme.AccentPrimaryPressedBrush;
                    }
                    else if (_isHovered)
                    {
                        _chrome.Background = LightTheme.AccentPrimaryHoverBrush;
                    }
                    else
                    {
                        _chrome.Background = LightTheme.AccentPrimaryBrush;
                    }

                    break;

                case AppButtonVariant.GhostIcon:
                    _chrome.BorderThickness = new Thickness(0.0);
                    _chrome.BorderBrush = Brushes.Transparent;
                    Foreground = LightTheme.TextPrimaryBrush;
                    if (_isPressedState)
                    {
                        _chrome.Background = LightTheme.BorderSubtleBrush;
                    }
                    else if (_isHovered)
                    {
                        _chrome.Background = LightTheme.SurfaceCardPressedBrush;
                    }
                    else
                    {
                        _chrome.Background = Brushes.Transparent;
                    }

                    break;

                case AppButtonVariant.TextLink:
                    _chrome.BorderThickness = new Thickness(0.0);
                    _chrome.BorderBrush = Brushes.Transparent;
                    _chrome.Background = Brushes.Transparent;
                    Foreground = _isPressedState
                        ? LightTheme.AccentPrimaryPressedBrush
                        : (_isHovered ? LightTheme.AccentPrimaryHoverBrush : LightTheme.AccentPrimaryBrush);

                    if (_linkText != null)
                    {
                        _linkText.Foreground = Foreground;
                        _linkText.TextDecorations = (_isHovered || IsKeyboardFocused)
                            ? TextDecorations.Underline
                            : null;
                    }

                    break;

                default:
                    _chrome.BorderThickness = new Thickness(1.0);
                    Foreground = LightTheme.TextPrimaryBrush;
                    if (_isPressedState)
                    {
                        _chrome.Background = LightTheme.SurfaceCardPressedBrush;
                        _chrome.BorderBrush = LightTheme.BorderControlHoverBrush;
                    }
                    else if (_isHovered)
                    {
                        _chrome.Background = LightTheme.SurfaceCardHoverBrush;
                        _chrome.BorderBrush = LightTheme.BorderControlHoverBrush;
                    }
                    else
                    {
                        _chrome.Background = LightTheme.SurfaceCardBrush;
                        _chrome.BorderBrush = LightTheme.BorderControlBrush;
                    }

                    break;
            }

            if (_icon != null)
            {
                _icon.Foreground = Foreground;
            }
        }

        private static ControlTemplate BuildTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(AppButton));

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "PART_Border";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(LightTheme.RadiusControl));
            border.SetValue(Border.SnapsToDevicePixelsProperty, true);
            border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
            });

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            presenter.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);

            border.AppendChild(presenter);
            template.VisualTree = border;

            return template;
        }
    }
}
