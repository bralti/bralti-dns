using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Primitives
{
    public sealed class InlineErrorBanner : Border
    {
        private readonly VectorIcon _icon;
        private readonly TextBlock _titleBlock;
        private readonly Border _codeTagBorder;
        private readonly TextBlock _codeTagText;
        private readonly TextBlock _bodyBlock;
        private readonly AppButton _dismissButton;
        private readonly AppButton _primaryButton;

        public InlineErrorBanner()
        {
            CornerRadius = new CornerRadius(LightTheme.RadiusBanner);
            BorderThickness = new Thickness(1.0);
            Padding = new Thickness(14.0, 12.0, 14.0, 12.0);
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            Visibility = Visibility.Collapsed;

            AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Assertive);
            AutomationProperties.SetName(this, "Error notice");

            StackPanel root = new StackPanel();

            // Header row: icon + title + trailing code pill
            Grid headerRow = new Grid();
            ColumnDefinition colIcon = new ColumnDefinition();
            colIcon.Width = GridLength.Auto;
            ColumnDefinition colTitle = new ColumnDefinition();
            colTitle.Width = new GridLength(1.0, GridUnitType.Star);
            ColumnDefinition colTag = new ColumnDefinition();
            colTag.Width = GridLength.Auto;
            headerRow.ColumnDefinitions.Add(colIcon);
            headerRow.ColumnDefinitions.Add(colTitle);
            headerRow.ColumnDefinitions.Add(colTag);

            _icon = new VectorIcon(VectorIconKind.ShieldAlert, 16.0, LightTheme.StatusErrorFillBrush);
            _icon.VerticalAlignment = VerticalAlignment.Center;
            _icon.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
            Grid.SetColumn(_icon, 0);

            _titleBlock = new TextBlock();
            _titleBlock.FontFamily = LightTheme.UiFontFamily;
            _titleBlock.FontSize = LightTheme.TypeBodyRegularSize;
            _titleBlock.FontWeight = FontWeights.SemiBold;
            _titleBlock.VerticalAlignment = VerticalAlignment.Center;
            _titleBlock.TextWrapping = TextWrapping.Wrap;
            Grid.SetColumn(_titleBlock, 1);

            _codeTagText = new TextBlock();
            _codeTagText.FontFamily = LightTheme.UiFontFamily;
            _codeTagText.FontSize = 11.0;
            _codeTagText.FontWeight = FontWeights.SemiBold;
            _codeTagText.VerticalAlignment = VerticalAlignment.Center;

            _codeTagBorder = new Border();
            _codeTagBorder.Background = LightTheme.SurfaceCardBrush;
            _codeTagBorder.BorderThickness = new Thickness(1.0);
            _codeTagBorder.CornerRadius = new CornerRadius(LightTheme.RadiusPill);
            _codeTagBorder.Padding = new Thickness(8.0, 2.0, 8.0, 2.0);
            _codeTagBorder.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
            _codeTagBorder.VerticalAlignment = VerticalAlignment.Center;
            _codeTagBorder.SnapsToDevicePixels = true;
            _codeTagBorder.Child = _codeTagText;
            Grid.SetColumn(_codeTagBorder, 2);

            headerRow.Children.Add(_icon);
            headerRow.Children.Add(_titleBlock);
            headerRow.Children.Add(_codeTagBorder);

            // Body
            _bodyBlock = new TextBlock();
            _bodyBlock.FontFamily = LightTheme.UiFontFamily;
            _bodyBlock.FontSize = 12.5;
            _bodyBlock.FontWeight = FontWeights.Regular;
            _bodyBlock.Foreground = LightTheme.TextPrimaryBrush;
            _bodyBlock.LineHeight = 18.0;
            _bodyBlock.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            _bodyBlock.TextWrapping = TextWrapping.Wrap;
            _bodyBlock.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);

            // Actions
            StackPanel actionRow = new StackPanel();
            actionRow.Orientation = Orientation.Horizontal;
            actionRow.HorizontalAlignment = HorizontalAlignment.Right;
            actionRow.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);

            _dismissButton = new AppButton(AppButtonVariant.Secondary);
            _dismissButton.Height = 30.0;
            _dismissButton.Padding = new Thickness(12.0, 0.0, 12.0, 0.0);
            _dismissButton.FontSize = LightTheme.TypeSettingSubSize;
            _dismissButton.Click += OnDismissButtonClick;

            _primaryButton = new AppButton(AppButtonVariant.Primary);
            _primaryButton.Height = 30.0;
            _primaryButton.Padding = new Thickness(12.0, 0.0, 12.0, 0.0);
            _primaryButton.FontSize = LightTheme.TypeSettingSubSize;
            _primaryButton.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
            _primaryButton.Click += OnPrimaryButtonClick;

            actionRow.Children.Add(_dismissButton);
            actionRow.Children.Add(_primaryButton);

            root.Children.Add(headerRow);
            root.Children.Add(_bodyBlock);
            root.Children.Add(actionRow);
            Child = root;

            ApplyPalette(false);
        }

        public event EventHandler PrimaryActionClicked;
        public event EventHandler DismissClicked;

        public void Show(
            string title,
            string body,
            string codeTag,
            string primaryActionLabel,
            string dismissLabel,
            bool isInfoOnly)
        {
            ApplyPalette(isInfoOnly);

            _titleBlock.Text = title ?? string.Empty;
            _bodyBlock.Text = body ?? string.Empty;

            if (string.IsNullOrEmpty(codeTag))
            {
                _codeTagBorder.Visibility = Visibility.Collapsed;
            }
            else
            {
                _codeTagText.Text = codeTag;
                _codeTagBorder.Visibility = Visibility.Visible;
            }

            if (string.IsNullOrEmpty(dismissLabel))
            {
                _dismissButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                _dismissButton.SetText(dismissLabel);
                _dismissButton.Visibility = Visibility.Visible;
            }

            if (isInfoOnly || string.IsNullOrEmpty(primaryActionLabel))
            {
                _primaryButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                _primaryButton.SetText(primaryActionLabel);
                _primaryButton.Visibility = Visibility.Visible;
            }

            AutomationProperties.SetName(this, _titleBlock.Text + ". " + _bodyBlock.Text);
            Visibility = Visibility.Visible;
        }

        public void Hide()
        {
            Visibility = Visibility.Collapsed;
        }

        private void ApplyPalette(bool isInfoOnly)
        {
            if (isInfoOnly)
            {
                Background = LightTheme.AccentSoftSurfaceBrush;
                BorderBrush = LightTheme.AccentSoftBorderBrush;
                _icon.Foreground = LightTheme.AccentPrimaryBrush;
                _titleBlock.Foreground = LightTheme.AccentPrimaryBrush;
                _codeTagBorder.BorderBrush = LightTheme.AccentSoftBorderBrush;
                _codeTagText.Foreground = LightTheme.AccentPrimaryBrush;
            }
            else
            {
                Background = LightTheme.StatusErrorSoftBrush;
                BorderBrush = LightTheme.StatusErrorBorderBrush;
                _icon.Foreground = LightTheme.StatusErrorFillBrush;
                _titleBlock.Foreground = LightTheme.StatusErrorTextBrush;
                _codeTagBorder.BorderBrush = LightTheme.StatusErrorBorderBrush;
                _codeTagText.Foreground = LightTheme.StatusErrorTextBrush;
            }
        }

        private void OnPrimaryButtonClick(object sender, RoutedEventArgs e)
        {
            EventHandler handler = PrimaryActionClicked;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void OnDismissButtonClick(object sender, RoutedEventArgs e)
        {
            EventHandler handler = DismissClicked;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }
}
