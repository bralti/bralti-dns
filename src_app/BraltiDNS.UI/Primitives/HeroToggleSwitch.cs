using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Primitives
{
    public enum HeroToggleVisualState
    {
        Off = 0,
        Transitioning = 1,
        On = 2
    }

    public sealed class HeroToggleSwitch : ToggleButton
    {
        private Border _track;
        private Border _thumb;
        private TranslateTransform _thumbTransform;
        private VectorIcon _thumbIcon;
        private HeroToggleVisualState _visualState;
        private bool _isHovered;

        public HeroToggleSwitch()
        {
            Width = 136.0;
            Height = 72.0;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            FocusVisualStyle = LightTheme.CreateFocusVisualStyle(39.0, 3.0);
            Template = BuildTemplate();
            AllowDirectToggle = false;
            _visualState = HeroToggleVisualState.Off;

            MouseEnter += OnMouseEnterTrack;
            MouseLeave += OnMouseLeaveTrack;
            Click += OnButtonClick;
        }

        public event EventHandler<bool> ToggleRequested;

        public bool AllowDirectToggle { get; set; }

        public HeroToggleVisualState VisualState
        {
            get { return _visualState; }
            set { SetVisualState(value, false); }
        }

        public void SetVisualState(HeroToggleVisualState state, bool animateOneShot)
        {
            HeroToggleVisualState previous = _visualState;
            _visualState = state;

            if (state == HeroToggleVisualState.On)
            {
                IsChecked = true;
                IsEnabled = true;
            }
            else if (state == HeroToggleVisualState.Transitioning)
            {
                IsEnabled = false;
            }
            else
            {
                IsChecked = false;
                IsEnabled = true;
            }

            ApplyVisuals(animateOneShot && previous != state);
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            _track = GetTemplateChild("PART_Track") as Border;
            _thumb = GetTemplateChild("PART_Thumb") as Border;
            _thumbIcon = GetTemplateChild("PART_ThumbIcon") as VectorIcon;
            if (_thumb != null)
            {
                _thumbTransform = new TranslateTransform();
                _thumb.RenderTransform = _thumbTransform;
            }
            else
            {
                _thumbTransform = null;
            }

            ApplyVisuals(false);
        }

        protected override void OnToggle()
        {
            if (AllowDirectToggle)
            {
                base.OnToggle();
                _visualState = IsChecked == true ? HeroToggleVisualState.On : HeroToggleVisualState.Off;
                ApplyVisuals(true);
            }
        }

        private void OnButtonClick(object sender, RoutedEventArgs e)
        {
            if (_visualState == HeroToggleVisualState.Transitioning)
            {
                return;
            }

            bool desiredTarget = _visualState != HeroToggleVisualState.On;
            EventHandler<bool> handler = ToggleRequested;
            if (handler != null)
            {
                handler(this, desiredTarget);
            }
        }

        private void OnMouseEnterTrack(object sender, MouseEventArgs e)
        {
            _isHovered = true;
            ApplyVisuals(false);
        }

        private void OnMouseLeaveTrack(object sender, MouseEventArgs e)
        {
            _isHovered = false;
            ApplyVisuals(false);
        }

        private void ApplyVisuals(bool animateOneShot)
        {
            if (_track == null || _thumb == null || _thumbIcon == null)
            {
                return;
            }

            Brush trackBrush;
            Brush iconBrush;
            HorizontalAlignment thumbAlign;
            double slideFromX = 0.0;

            switch (_visualState)
            {
                case HeroToggleVisualState.On:
                    trackBrush = _isHovered ? LightTheme.StatusProtectedHoverBrush : LightTheme.StatusProtectedFillBrush;
                    iconBrush = LightTheme.StatusProtectedFillBrush;
                    thumbAlign = HorizontalAlignment.Right;
                    slideFromX = -24.0;
                    break;
                case HeroToggleVisualState.Transitioning:
                    trackBrush = LightTheme.StatusTransitionFillBrush;
                    iconBrush = LightTheme.StatusTransitionFillBrush;
                    thumbAlign = HorizontalAlignment.Center;
                    slideFromX = 0.0;
                    break;
                default:
                    trackBrush = _isHovered ? LightTheme.BorderControlHoverBrush : LightTheme.StatusNeutralFillBrush;
                    iconBrush = LightTheme.StatusNeutralFillBrush;
                    thumbAlign = HorizontalAlignment.Left;
                    slideFromX = 24.0;
                    break;
            }

            _track.Background = trackBrush;
            _thumb.HorizontalAlignment = thumbAlign;
            _thumbIcon.Foreground = iconBrush;
            Cursor = _visualState == HeroToggleVisualState.Transitioning ? Cursors.Arrow : Cursors.Hand;

            if (_thumbTransform != null)
            {
                _thumbTransform.BeginAnimation(TranslateTransform.XProperty, null);
                _thumbTransform.X = 0.0;

                if (animateOneShot && slideFromX != 0.0)
                {
                    DoubleAnimation anim = new DoubleAnimation();
                    anim.From = slideFromX;
                    anim.To = 0.0;
                    anim.Duration = new Duration(TimeSpan.FromMilliseconds(140));
                    CubicEase ease = new CubicEase();
                    ease.EasingMode = EasingMode.EaseOut;
                    anim.EasingFunction = ease;
                    anim.Completed += delegate
                    {
                        if (_thumbTransform != null)
                        {
                            _thumbTransform.BeginAnimation(TranslateTransform.XProperty, null);
                            _thumbTransform.X = 0.0;
                        }
                    };
                    _thumbTransform.BeginAnimation(TranslateTransform.XProperty, anim);
                }
            }
        }

        private static ControlTemplate BuildTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(HeroToggleSwitch));

            FrameworkElementFactory track = new FrameworkElementFactory(typeof(Border));
            track.Name = "PART_Track";
            track.SetValue(Border.WidthProperty, 136.0);
            track.SetValue(Border.HeightProperty, 72.0);
            track.SetValue(Border.CornerRadiusProperty, new CornerRadius(36.0));
            track.SetValue(Border.BackgroundProperty, LightTheme.StatusNeutralFillBrush);
            track.SetValue(Border.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory grid = new FrameworkElementFactory(typeof(Grid));

            FrameworkElementFactory thumb = new FrameworkElementFactory(typeof(Border));
            thumb.Name = "PART_Thumb";
            thumb.SetValue(Border.WidthProperty, 60.0);
            thumb.SetValue(Border.HeightProperty, 60.0);
            thumb.SetValue(Border.MarginProperty, new Thickness(6.0));
            thumb.SetValue(Border.CornerRadiusProperty, new CornerRadius(30.0));
            thumb.SetValue(Border.BackgroundProperty, LightTheme.SurfaceCardBrush);
            thumb.SetValue(Border.BorderBrushProperty, LightTheme.BorderThumbEdgeBrush);
            thumb.SetValue(Border.BorderThicknessProperty, new Thickness(1.0));
            thumb.SetValue(Border.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            thumb.SetValue(Border.VerticalAlignmentProperty, VerticalAlignment.Center);
            thumb.SetValue(Border.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory icon = new FrameworkElementFactory(typeof(VectorIcon));
            icon.Name = "PART_ThumbIcon";
            icon.SetValue(VectorIcon.KindProperty, VectorIconKind.Power);
            icon.SetValue(VectorIcon.IconSizeProperty, 24.0);
            icon.SetValue(VectorIcon.ForegroundProperty, LightTheme.StatusNeutralFillBrush);
            icon.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            icon.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            thumb.AppendChild(icon);
            grid.AppendChild(thumb);
            track.AppendChild(grid);
            template.VisualTree = track;

            return template;
        }
    }
}
