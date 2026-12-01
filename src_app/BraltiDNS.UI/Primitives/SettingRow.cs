using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Primitives
{
    public sealed class SettingRow : Border
    {
        private readonly Grid _grid;
        private readonly TextBlock _titleBlock;
        private readonly TextBlock _subtitleBlock;
        private readonly ContentPresenter _trailingHost;
        private UIElement _trailingControl;

        public SettingRow()
        {
            MinHeight = 56.0;
            Padding = new Thickness(LightTheme.SpaceLG, LightTheme.SpaceMD, LightTheme.SpaceLG, LightTheme.SpaceMD);
            Background = Brushes.Transparent;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            _grid = new Grid();
            ColumnDefinition colText = new ColumnDefinition();
            colText.Width = new GridLength(1.0, GridUnitType.Star);
            ColumnDefinition colControl = new ColumnDefinition();
            colControl.Width = GridLength.Auto;
            _grid.ColumnDefinitions.Add(colText);
            _grid.ColumnDefinitions.Add(colControl);

            StackPanel textStack = new StackPanel();
            textStack.VerticalAlignment = VerticalAlignment.Center;

            _titleBlock = new TextBlock();
            _titleBlock.FontFamily = LightTheme.UiFontFamily;
            _titleBlock.FontSize = LightTheme.TypeBodyPrimarySize;
            _titleBlock.FontWeight = FontWeights.Medium;
            _titleBlock.Foreground = LightTheme.TextPrimaryBrush;
            _titleBlock.TextWrapping = TextWrapping.Wrap;

            _subtitleBlock = new TextBlock();
            _subtitleBlock.FontFamily = LightTheme.UiFontFamily;
            _subtitleBlock.FontSize = LightTheme.TypeSettingSubSize;
            _subtitleBlock.FontWeight = FontWeights.Regular;
            _subtitleBlock.Foreground = LightTheme.TextSecondaryBrush;
            _subtitleBlock.LineHeight = LightTheme.TypeSettingSubLineHeight;
            _subtitleBlock.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            _subtitleBlock.TextWrapping = TextWrapping.Wrap;
            _subtitleBlock.Margin = new Thickness(0.0, 2.0, 0.0, 0.0);
            _subtitleBlock.Visibility = Visibility.Collapsed;

            textStack.Children.Add(_titleBlock);
            textStack.Children.Add(_subtitleBlock);
            Grid.SetColumn(textStack, 0);

            _trailingHost = new ContentPresenter();
            _trailingHost.VerticalAlignment = VerticalAlignment.Center;
            _trailingHost.HorizontalAlignment = HorizontalAlignment.Right;
            _trailingHost.Margin = new Thickness(LightTheme.SpaceMD, 0.0, 0.0, 0.0);
            Grid.SetColumn(_trailingHost, 1);

            _grid.Children.Add(textStack);
            _grid.Children.Add(_trailingHost);

            Child = _grid;
        }

        public string Title
        {
            get { return _titleBlock.Text; }
            set
            {
                _titleBlock.Text = value ?? string.Empty;
                SyncAccessibility();
            }
        }

        public string Subtitle
        {
            get { return _subtitleBlock.Text; }
            set
            {
                string safe = value ?? string.Empty;
                _subtitleBlock.Text = safe;
                _subtitleBlock.Visibility = string.IsNullOrEmpty(safe)
                    ? Visibility.Collapsed
                    : Visibility.Visible;
                SyncAccessibility();
            }
        }

        public UIElement TrailingControl
        {
            get { return _trailingControl; }
            set
            {
                _trailingControl = value;
                _trailingHost.Content = value;
                SyncAccessibility();
            }
        }

        private void SyncAccessibility()
        {
            if (_trailingControl == null)
            {
                return;
            }

            AutomationProperties.SetLabeledBy(_trailingControl, _titleBlock);
            if (!string.IsNullOrEmpty(_titleBlock.Text))
            {
                AutomationProperties.SetName(_trailingControl, _titleBlock.Text);
            }

            AutomationProperties.SetHelpText(_trailingControl, _subtitleBlock.Text ?? string.Empty);
        }
    }
}
