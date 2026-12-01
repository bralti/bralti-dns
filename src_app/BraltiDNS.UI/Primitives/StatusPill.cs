using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Primitives
{
    public enum StatusPillVariant
    {
        Disconnected = 0,
        Protected = 1,
        Transitioning = 2,
        Error = 3,
        ServiceBadge = 4
    }

    public sealed class StatusPill : ContentControl
    {
        private readonly Border _border;
        private readonly VectorIcon _icon;
        private readonly TextBlock _label;
        private StatusPillVariant _variant;

        public StatusPill()
        {
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Center;
            IsTabStop = false;
            Focusable = false;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);

            _icon = new VectorIcon(VectorIconKind.ShieldOff, 12.0, LightTheme.StatusNeutralTextBrush);
            _icon.VerticalAlignment = VerticalAlignment.Center;

            _label = new TextBlock();
            _label.FontFamily = LightTheme.UiFontFamily;
            _label.FontSize = LightTheme.TypePillSize;
            _label.FontWeight = FontWeights.SemiBold;
            _label.VerticalAlignment = VerticalAlignment.Center;
            _label.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);

            StackPanel stack = new StackPanel();
            stack.Orientation = Orientation.Horizontal;
            stack.VerticalAlignment = VerticalAlignment.Center;
            stack.Children.Add(_icon);
            stack.Children.Add(_label);

            _border = new Border();
            _border.Height = 28.0;
            _border.Padding = new Thickness(12.0, 0.0, 12.0, 0.0);
            _border.CornerRadius = new CornerRadius(14.0);
            _border.BorderThickness = new Thickness(1.0);
            _border.SnapsToDevicePixels = true;
            _border.Child = stack;

            Content = _border;
            SetState(StatusPillVariant.Disconnected, string.Empty);
        }

        public StatusPillVariant Variant
        {
            get { return _variant; }
            set
            {
                _variant = value;
                ApplyVariant(value);
            }
        }

        public string Text
        {
            get { return _label.Text; }
            set
            {
                string safe = value ?? string.Empty;
                _label.Text = safe;
                AutomationProperties.SetName(this, safe);
            }
        }

        public void SetState(StatusPillVariant variant, string text)
        {
            _variant = variant;
            ApplyVariant(variant);
            Text = text;
        }

        private void ApplyVariant(StatusPillVariant variant)
        {
            Brush background;
            Brush borderBrush;
            Brush foreground;
            VectorIconKind iconKind;

            switch (variant)
            {
                case StatusPillVariant.Protected:
                    background = LightTheme.StatusProtectedSoftBrush;
                    borderBrush = LightTheme.StatusProtectedBorderBrush;
                    foreground = LightTheme.StatusProtectedTextBrush;
                    iconKind = VectorIconKind.ShieldCheck;
                    break;
                case StatusPillVariant.Transitioning:
                    background = LightTheme.StatusTransitionSoftBrush;
                    borderBrush = LightTheme.StatusTransitionBorderBrush;
                    foreground = LightTheme.StatusTransitionTextBrush;
                    iconKind = VectorIconKind.SyncHourglass;
                    break;
                case StatusPillVariant.Error:
                    background = LightTheme.StatusErrorSoftBrush;
                    borderBrush = LightTheme.StatusErrorBorderBrush;
                    foreground = LightTheme.StatusErrorTextBrush;
                    iconKind = VectorIconKind.ShieldAlert;
                    break;
                case StatusPillVariant.ServiceBadge:
                    background = LightTheme.AccentSoftSurfaceBrush;
                    borderBrush = LightTheme.AccentSoftBorderBrush;
                    foreground = LightTheme.AccentPrimaryBrush;
                    iconKind = VectorIconKind.ServiceBolt;
                    break;
                default:
                    background = LightTheme.SurfaceSubtleBrush;
                    borderBrush = LightTheme.StatusNeutralBorderBrush;
                    foreground = LightTheme.StatusNeutralTextBrush;
                    iconKind = VectorIconKind.ShieldOff;
                    break;
            }

            _border.Background = background;
            _border.BorderBrush = borderBrush;
            _label.Foreground = foreground;
            _icon.Kind = iconKind;
            _icon.Foreground = foreground;
        }
    }
}
