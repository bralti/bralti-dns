using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Primitives
{
    public sealed class SegmentOption
    {
        public SegmentOption(string value, string label)
        {
            Value = value ?? string.Empty;
            Label = label ?? string.Empty;
        }

        public string Value { get; private set; }
        public string Label { get; private set; }
    }

    public sealed class SegmentedSwitch : UserControl
    {
        private readonly Border _track;
        private readonly UniformGrid _grid;
        private readonly string _groupName;
        private readonly Dictionary<string, RadioButton> _buttons =
            new Dictionary<string, RadioButton>(StringComparer.Ordinal);
        private string _selectedValue = string.Empty;
        private bool _suppressEvents;

        public SegmentedSwitch()
        {
            _groupName = "Seg_" + Guid.NewGuid().ToString("N");
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            IsTabStop = false;

            _grid = new UniformGrid();
            _grid.Rows = 1;

            _track = new Border();
            _track.Height = 32.0;
            _track.Padding = new Thickness(3.0);
            _track.CornerRadius = new CornerRadius(LightTheme.RadiusControl);
            _track.Background = LightTheme.SurfaceSubtleBrush;
            _track.BorderBrush = LightTheme.BorderSubtleBrush;
            _track.BorderThickness = new Thickness(1.0);
            _track.SnapsToDevicePixels = true;
            _track.Child = _grid;

            Content = _track;
        }

        public event EventHandler<string> SelectionChanged;

        public string SelectedValue
        {
            get { return _selectedValue; }
            set { SelectValue(value, false); }
        }

        public void SetOptions(IList<SegmentOption> options)
        {
            _grid.Children.Clear();
            _buttons.Clear();
            _selectedValue = string.Empty;

            if (options == null || options.Count == 0)
            {
                return;
            }

            for (int i = 0; i < options.Count; i++)
            {
                SegmentOption opt = options[i];
                RadioButton rb = CreateSegmentButton(opt.Value, opt.Label);
                _buttons[opt.Value] = rb;
                _grid.Children.Add(rb);
            }

            SelectValue(options[0].Value, false);
        }

        public void UpdateLabels(IDictionary<string, string> labelsByValue)
        {
            if (labelsByValue == null)
            {
                return;
            }

            foreach (KeyValuePair<string, string> pair in labelsByValue)
            {
                RadioButton rb;
                if (_buttons.TryGetValue(pair.Key, out rb))
                {
                    rb.Content = pair.Value ?? string.Empty;
                }
            }
        }

        public void SelectValue(string value, bool raiseEvent)
        {
            if (value == null)
            {
                return;
            }

            RadioButton target;
            if (!_buttons.TryGetValue(value, out target))
            {
                return;
            }

            bool changed = !string.Equals(_selectedValue, value, StringComparison.Ordinal);
            _selectedValue = value;

            _suppressEvents = true;
            try
            {
                target.IsChecked = true;
                RefreshAllButtonVisuals();
            }
            finally
            {
                _suppressEvents = false;
            }

            if (raiseEvent && changed)
            {
                EventHandler<string> handler = SelectionChanged;
                if (handler != null)
                {
                    handler(this, value);
                }
            }
        }

        private RadioButton CreateSegmentButton(string value, string label)
        {
            RadioButton rb = new RadioButton();
            rb.GroupName = _groupName;
            rb.Tag = value;
            rb.Content = label;
            rb.MinWidth = 76.0;
            rb.FontFamily = LightTheme.UiFontFamily;
            rb.FontSize = LightTheme.TypeBodyRegularSize;
            rb.Cursor = Cursors.Hand;
            rb.SnapsToDevicePixels = true;
            rb.UseLayoutRounding = true;
            rb.FocusVisualStyle = LightTheme.CreateFocusVisualStyle(LightTheme.RadiusSegmentInner + 1.0, 1.0);
            rb.Template = BuildSegmentTemplate();

            rb.Checked += OnSegmentChecked;
            rb.Unchecked += OnSegmentStateChanged;
            rb.MouseEnter += OnSegmentMouseChanged;
            rb.MouseLeave += OnSegmentMouseChanged;
            rb.Loaded += OnSegmentLoaded;

            return rb;
        }

        private void OnSegmentLoaded(object sender, RoutedEventArgs e)
        {
            RadioButton rb = sender as RadioButton;
            if (rb != null)
            {
                ApplySegmentVisual(rb);
            }
        }

        private void OnSegmentMouseChanged(object sender, MouseEventArgs e)
        {
            RadioButton rb = sender as RadioButton;
            if (rb != null)
            {
                ApplySegmentVisual(rb);
            }
        }

        private void OnSegmentStateChanged(object sender, RoutedEventArgs e)
        {
            RadioButton rb = sender as RadioButton;
            if (rb != null)
            {
                ApplySegmentVisual(rb);
            }
        }

        private void OnSegmentChecked(object sender, RoutedEventArgs e)
        {
            RadioButton rb = sender as RadioButton;
            if (rb == null)
            {
                return;
            }

            string value = rb.Tag as string;
            RefreshAllButtonVisuals();

            if (_suppressEvents)
            {
                return;
            }

            if (value != null && !string.Equals(_selectedValue, value, StringComparison.Ordinal))
            {
                _selectedValue = value;
                EventHandler<string> handler = SelectionChanged;
                if (handler != null)
                {
                    handler(this, value);
                }
            }
        }

        private void RefreshAllButtonVisuals()
        {
            foreach (RadioButton rb in _buttons.Values)
            {
                ApplySegmentVisual(rb);
            }
        }

        private static void ApplySegmentVisual(RadioButton rb)
        {
            if (rb.Template == null)
            {
                return;
            }

            Border pill = rb.Template.FindName("PART_Pill", rb) as Border;
            bool isSelected = rb.IsChecked == true;

            rb.FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Medium;
            rb.Foreground = isSelected ? LightTheme.TextPrimaryBrush : LightTheme.TextSecondaryBrush;

            if (pill != null)
            {
                if (isSelected)
                {
                    pill.Background = LightTheme.SurfaceCardBrush;
                    pill.BorderBrush = LightTheme.BorderSegmentActiveBrush;
                    pill.BorderThickness = new Thickness(1.0);
                }
                else if (rb.IsMouseOver)
                {
                    pill.Background = LightTheme.SurfaceCardPressedBrush;
                    pill.BorderBrush = Brushes.Transparent;
                    pill.BorderThickness = new Thickness(1.0);
                }
                else
                {
                    pill.Background = Brushes.Transparent;
                    pill.BorderBrush = Brushes.Transparent;
                    pill.BorderThickness = new Thickness(1.0);
                }
            }
        }

        private static ControlTemplate BuildSegmentTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(RadioButton));

            FrameworkElementFactory pill = new FrameworkElementFactory(typeof(Border));
            pill.Name = "PART_Pill";
            pill.SetValue(Border.CornerRadiusProperty, new CornerRadius(LightTheme.RadiusSegmentInner));
            pill.SetValue(Border.PaddingProperty, new Thickness(8.0, 0.0, 8.0, 0.0));
            pill.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            pill.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            pill.SetValue(Border.BorderThicknessProperty, new Thickness(1.0));
            pill.SetValue(Border.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            pill.AppendChild(presenter);
            template.VisualTree = pill;
            return template;
        }
    }
}
