using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Primitives
{
    public enum CompactToggleTone
    {
        AccentBlue = 0,
        ProtectionEmerald = 1
    }

    public sealed class CompactToggleSwitch : ToggleButton
    {
        private Border _track;
        private Border _thumb;
        private CompactToggleTone _tone;
        private bool _isBusy;
        private bool _isHovered;

        public CompactToggleSwitch()
        {
            Width = 44.0;
            Height = 24.0;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            FocusVisualStyle = LightTheme.CreateFocusVisualStyle(14.0, 2.0);
            Template = BuildTemplate();
            AllowDirectToggle = false;
            _tone = CompactToggleTone.AccentBlue;

            MouseEnter += OnMouseEnterSwitch;
            MouseLeave += OnMouseLeaveSwitch;
            Checked += OnCheckStateChanged;
            Unchecked += OnCheckStateChanged;
            Click += OnButtonClick;
        }

        public event EventHandler<bool> ToggleRequested;

        public bool AllowDirectToggle { get; set; }

        public CompactToggleTone Tone
        {
            get { return _tone; }
            set
            {
                _tone = value;
                ApplyVisuals();
            }
        }

        public bool IsBusy
        {
            get { return _isBusy; }
            set
            {
                _isBusy = value;
                IsEnabled = !value;
                Opacity = value ? 0.55 : 1.0;
                Cursor = value ? Cursors.Arrow : Cursors.Hand;
                ApplyVisuals();
            }
        }

        public void SetCheckedState(bool isChecked)
        {
            IsChecked = isChecked;
            ApplyVisuals();
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            _track = GetTemplateChild("PART_Track") as Border;
            _thumb = GetTemplateChild("PART_Thumb") as Border;
            ApplyVisuals();
        }

        protected override void OnToggle()
        {
            if (AllowDirectToggle)
            {
                base.OnToggle();
                ApplyVisuals();
            }
        }

        private void OnButtonClick(object sender, RoutedEventArgs e)
        {
            if (_isBusy)
            {
                return;
            }

            bool targetState = AllowDirectToggle ? (IsChecked == true) : (IsChecked != true);
            EventHandler<bool> handler = ToggleRequested;
            if (handler != null)
            {
                handler(this, targetState);
            }
        }

        private void OnCheckStateChanged(object sender, RoutedEventArgs e)
        {
            ApplyVisuals();
        }

        private void OnMouseEnterSwitch(object sender, MouseEventArgs e)
        {
            _isHovered = true;
            ApplyVisuals();
        }

        private void OnMouseLeaveSwitch(object sender, MouseEventArgs e)
        {
            _isHovered = false;
            ApplyVisuals();
        }

        private void ApplyVisuals()
        {
            if (_track == null || _thumb == null)
            {
                return;
            }

            bool isOn = IsChecked == true;
            Brush trackBrush;
            if (isOn)
            {
                if (_tone == CompactToggleTone.ProtectionEmerald)
                {
                    trackBrush = _isHovered ? LightTheme.StatusProtectedHoverBrush : LightTheme.StatusProtectedFillBrush;
                }
                else
                {
                    trackBrush = _isHovered ? LightTheme.AccentPrimaryHoverBrush : LightTheme.AccentPrimaryBrush;
                }
            }
            else
            {
                trackBrush = _isHovered ? LightTheme.BorderControlHoverBrush : LightTheme.StatusNeutralFillBrush;
            }

            _track.Background = trackBrush;
            _thumb.HorizontalAlignment = isOn ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        }

        private static ControlTemplate BuildTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(CompactToggleSwitch));

            FrameworkElementFactory track = new FrameworkElementFactory(typeof(Border));
            track.Name = "PART_Track";
            track.SetValue(Border.WidthProperty, 44.0);
            track.SetValue(Border.HeightProperty, 24.0);
            track.SetValue(Border.CornerRadiusProperty, new CornerRadius(12.0));
            track.SetValue(Border.BackgroundProperty, LightTheme.StatusNeutralFillBrush);
            track.SetValue(Border.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory grid = new FrameworkElementFactory(typeof(Grid));

            FrameworkElementFactory thumb = new FrameworkElementFactory(typeof(Border));
            thumb.Name = "PART_Thumb";
            thumb.SetValue(Border.WidthProperty, 18.0);
            thumb.SetValue(Border.HeightProperty, 18.0);
            thumb.SetValue(Border.MarginProperty, new Thickness(3.0));
            thumb.SetValue(Border.CornerRadiusProperty, new CornerRadius(9.0));
            thumb.SetValue(Border.BackgroundProperty, LightTheme.SurfaceCardBrush);
            thumb.SetValue(Border.BorderBrushProperty, LightTheme.BorderThumbEdgeBrush);
            thumb.SetValue(Border.BorderThicknessProperty, new Thickness(1.0));
            thumb.SetValue(Border.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            thumb.SetValue(Border.VerticalAlignmentProperty, VerticalAlignment.Center);
            thumb.SetValue(Border.SnapsToDevicePixelsProperty, true);

            grid.AppendChild(thumb);
            track.AppendChild(grid);
            template.VisualTree = track;

            return template;
        }
    }
}
