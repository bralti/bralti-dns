using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Primitives
{
    public sealed class AccordionSection : Border
    {
        private readonly ToggleButton _headerButton;
        private readonly Border _headerSurface;
        private readonly VectorIcon _leadingIcon;
        private readonly TextBlock _titleBlock;
        private readonly TextBlock _subtitleBlock;
        private readonly VectorIcon _chevronIcon;
        private readonly Border _divider;
        private readonly Border _bodyContainer;
        private bool _isNested;
        private bool _suppressEvent;

        public AccordionSection()
        {
            Background = LightTheme.SurfaceCardBrush;
            BorderBrush = LightTheme.BorderSubtleBrush;
            BorderThickness = new Thickness(1.0);
            CornerRadius = new CornerRadius(LightTheme.RadiusCard);
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            StackPanel root = new StackPanel();

            // Header layout
            Grid headerGrid = new Grid();
            ColumnDefinition colLead = new ColumnDefinition();
            colLead.Width = GridLength.Auto;
            ColumnDefinition colText = new ColumnDefinition();
            colText.Width = new GridLength(1.0, GridUnitType.Star);
            ColumnDefinition colChev = new ColumnDefinition();
            colChev.Width = GridLength.Auto;
            headerGrid.ColumnDefinitions.Add(colLead);
            headerGrid.ColumnDefinitions.Add(colText);
            headerGrid.ColumnDefinitions.Add(colChev);

            _leadingIcon = new VectorIcon(VectorIconKind.Sliders, 18.0, LightTheme.TextSecondaryBrush);
            _leadingIcon.VerticalAlignment = VerticalAlignment.Center;
            _leadingIcon.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
            _leadingIcon.Visibility = Visibility.Collapsed;
            Grid.SetColumn(_leadingIcon, 0);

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
            _subtitleBlock.TextWrapping = TextWrapping.Wrap;
            _subtitleBlock.Margin = new Thickness(0.0, 2.0, 0.0, 0.0);
            _subtitleBlock.Visibility = Visibility.Collapsed;

            textStack.Children.Add(_titleBlock);
            textStack.Children.Add(_subtitleBlock);
            Grid.SetColumn(textStack, 1);

            _chevronIcon = new VectorIcon(VectorIconKind.ChevronDown, 16.0, LightTheme.TextSecondaryBrush);
            _chevronIcon.VerticalAlignment = VerticalAlignment.Center;
            _chevronIcon.Margin = new Thickness(12.0, 0.0, 0.0, 0.0);
            Grid.SetColumn(_chevronIcon, 2);

            headerGrid.Children.Add(_leadingIcon);
            headerGrid.Children.Add(textStack);
            headerGrid.Children.Add(_chevronIcon);

            _headerSurface = new Border();
            _headerSurface.Background = Brushes.Transparent;
            _headerSurface.Padding = new Thickness(LightTheme.SpaceLG, LightTheme.SpaceMD, LightTheme.SpaceLG, LightTheme.SpaceMD);
            _headerSurface.MinHeight = 54.0;
            _headerSurface.CornerRadius = new CornerRadius(LightTheme.RadiusCard - 1.0);
            _headerSurface.Child = headerGrid;

            _headerButton = new ToggleButton();
            _headerButton.Content = _headerSurface;
            _headerButton.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            _headerButton.Cursor = Cursors.Hand;
            _headerButton.FocusVisualStyle = LightTheme.CreateFocusVisualStyle(LightTheme.RadiusCard, 1.0);
            _headerButton.Template = BuildHeaderTemplate();
            _headerButton.Checked += OnHeaderToggled;
            _headerButton.Unchecked += OnHeaderToggled;
            _headerButton.MouseEnter += OnHeaderPointerChanged;
            _headerButton.MouseLeave += OnHeaderPointerChanged;
            _headerButton.PreviewMouseLeftButtonDown += OnHeaderMouseDown;
            _headerButton.PreviewMouseLeftButtonUp += OnHeaderMouseUp;

            _divider = new Border();
            _divider.Height = 1.0;
            _divider.Background = LightTheme.BorderDividerBrush;
            _divider.Visibility = Visibility.Collapsed;

            _bodyContainer = new Border();
            _bodyContainer.Visibility = Visibility.Collapsed;

            root.Children.Add(_headerButton);
            root.Children.Add(_divider);
            root.Children.Add(_bodyContainer);

            Child = root;
        }

        public event EventHandler<bool> ExpandedChanged;

        public string Title
        {
            get { return _titleBlock.Text; }
            set
            {
                string safe = value ?? string.Empty;
                _titleBlock.Text = safe;
                AutomationProperties.SetName(_headerButton, safe);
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
                AutomationProperties.SetHelpText(_headerButton, safe);
            }
        }

        public VectorIconKind? LeadingIcon
        {
            get { return _leadingIcon.Visibility == Visibility.Visible ? (VectorIconKind?)_leadingIcon.Kind : null; }
            set
            {
                if (value.HasValue)
                {
                    _leadingIcon.Kind = value.Value;
                    _leadingIcon.Visibility = Visibility.Visible;
                }
                else
                {
                    _leadingIcon.Visibility = Visibility.Collapsed;
                }
            }
        }

        public UIElement BodyContent
        {
            get { return _bodyContainer.Child; }
            set { _bodyContainer.Child = value; }
        }

        public bool IsExpanded
        {
            get { return _headerButton.IsChecked == true; }
            set { SetExpanded(value, false); }
        }

        public bool IsNested
        {
            get { return _isNested; }
            set
            {
                _isNested = value;
                if (value)
                {
                    Background = LightTheme.SurfaceCardHoverBrush;
                    BorderBrush = LightTheme.BorderSubtleBrush;
                    CornerRadius = new CornerRadius(LightTheme.RadiusControl);
                    _headerSurface.MinHeight = 42.0;
                    _headerSurface.Padding = new Thickness(LightTheme.SpaceMD, LightTheme.SpaceSM, LightTheme.SpaceMD, LightTheme.SpaceSM);
                    _headerSurface.CornerRadius = new CornerRadius(LightTheme.RadiusControl - 1.0);
                    _titleBlock.FontSize = LightTheme.TypeBodyRegularSize;
                }
                else
                {
                    Background = LightTheme.SurfaceCardBrush;
                    BorderBrush = LightTheme.BorderSubtleBrush;
                    CornerRadius = new CornerRadius(LightTheme.RadiusCard);
                    _headerSurface.MinHeight = 54.0;
                    _headerSurface.Padding = new Thickness(LightTheme.SpaceLG, LightTheme.SpaceMD, LightTheme.SpaceLG, LightTheme.SpaceMD);
                    _headerSurface.CornerRadius = new CornerRadius(LightTheme.RadiusCard - 1.0);
                    _titleBlock.FontSize = LightTheme.TypeBodyPrimarySize;
                }
            }
        }

        public void SetExpanded(bool expanded, bool raiseEvent)
        {
            _suppressEvent = !raiseEvent;
            try
            {
                _headerButton.IsChecked = expanded;
                UpdateExpandedVisuals(expanded);
            }
            finally
            {
                _suppressEvent = false;
            }
        }

        private void OnHeaderToggled(object sender, RoutedEventArgs e)
        {
            bool expanded = _headerButton.IsChecked == true;
            UpdateExpandedVisuals(expanded);

            if (!_suppressEvent)
            {
                EventHandler<bool> handler = ExpandedChanged;
                if (handler != null)
                {
                    handler(this, expanded);
                }
            }
        }

        private void UpdateExpandedVisuals(bool expanded)
        {
            _chevronIcon.Kind = expanded ? VectorIconKind.ChevronUp : VectorIconKind.ChevronDown;
            _divider.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            _bodyContainer.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            double r = _isNested ? LightTheme.RadiusControl - 1.0 : LightTheme.RadiusCard - 1.0;
            _headerSurface.CornerRadius = expanded
                ? new CornerRadius(r, r, 0.0, 0.0)
                : new CornerRadius(r);
        }

        private void OnHeaderPointerChanged(object sender, MouseEventArgs e)
        {
            _headerSurface.Background = _headerButton.IsMouseOver
                ? LightTheme.SurfaceCardHoverBrush
                : Brushes.Transparent;
        }

        private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
        {
            _headerSurface.Background = LightTheme.SurfaceCardPressedBrush;
        }

        private void OnHeaderMouseUp(object sender, MouseButtonEventArgs e)
        {
            _headerSurface.Background = _headerButton.IsMouseOver
                ? LightTheme.SurfaceCardHoverBrush
                : Brushes.Transparent;
        }

        private static ControlTemplate BuildHeaderTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(ToggleButton));
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Stretch);
            template.VisualTree = presenter;
            return template;
        }
    }
}
