using System;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Primitives
{
    public sealed class VectorIcon : Viewbox
    {
        public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
            "Kind",
            typeof(VectorIconKind),
            typeof(VectorIcon),
            new FrameworkPropertyMetadata(VectorIconKind.ShieldCheck, OnVisualPropertyChanged));

        public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(
            "IconSize",
            typeof(double),
            typeof(VectorIcon),
            new FrameworkPropertyMetadata(20.0, OnSizePropertyChanged));

        public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(
            "Foreground",
            typeof(Brush),
            typeof(VectorIcon),
            new FrameworkPropertyMetadata(LightTheme.TextPrimaryBrush, OnVisualPropertyChanged));

        public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
            "StrokeThickness",
            typeof(double),
            typeof(VectorIcon),
            new FrameworkPropertyMetadata(1.75, OnVisualPropertyChanged));

        private readonly Canvas _canvas;
        private readonly Path _path;

        public VectorIcon()
            : this(VectorIconKind.ShieldCheck, 20.0, LightTheme.TextPrimaryBrush)
        {
        }

        public VectorIcon(VectorIconKind kind, double iconSize, Brush foreground)
        {
            Stretch = Stretch.Uniform;
            IsHitTestVisible = false;
            Focusable = false;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            _path = new Path();
            _path.StrokeStartLineCap = PenLineCap.Round;
            _path.StrokeEndLineCap = PenLineCap.Round;
            _path.StrokeLineJoin = PenLineJoin.Round;
            _path.Fill = Brushes.Transparent;

            _canvas = new Canvas();
            _canvas.Width = 24.0;
            _canvas.Height = 24.0;
            _canvas.Children.Add(_path);
            Child = _canvas;

            Kind = kind;
            IconSize = iconSize;
            Foreground = foreground ?? LightTheme.TextPrimaryBrush;
            ApplySize();
            ApplyVisuals();
        }

        public VectorIconKind Kind
        {
            get { return (VectorIconKind)GetValue(KindProperty); }
            set { SetValue(KindProperty, value); }
        }

        public double IconSize
        {
            get { return (double)GetValue(IconSizeProperty); }
            set { SetValue(IconSizeProperty, value); }
        }

        public Brush Foreground
        {
            get { return (Brush)GetValue(ForegroundProperty); }
            set { SetValue(ForegroundProperty, value); }
        }

        public double StrokeThickness
        {
            get { return (double)GetValue(StrokeThicknessProperty); }
            set { SetValue(StrokeThicknessProperty, value); }
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            // Decorative icon: omit from UI Automation Control View.
            return null;
        }

        private static void OnVisualPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            VectorIcon icon = d as VectorIcon;
            if (icon != null)
            {
                icon.ApplyVisuals();
            }
        }

        private static void OnSizePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            VectorIcon icon = d as VectorIcon;
            if (icon != null)
            {
                icon.ApplySize();
            }
        }

        private void ApplySize()
        {
            double size = IconSize > 0 ? IconSize : 20.0;
            Width = size;
            Height = size;
        }

        private void ApplyVisuals()
        {
            VectorIconSpec spec = VectorIcons.Get(Kind);
            _path.Data = spec.Geometry;
            _path.Stroke = Foreground ?? LightTheme.TextPrimaryBrush;
            _path.StrokeThickness = StrokeThickness;

            if (spec.IsDirectional)
            {
                _path.ClearValue(FlowDirectionProperty);
                _canvas.ClearValue(FlowDirectionProperty);
            }
            else
            {
                // Universal icon (checkmark, gear, shield, trash, etc.): never mirror in RTL.
                _canvas.FlowDirection = FlowDirection.LeftToRight;
                _path.FlowDirection = FlowDirection.LeftToRight;
            }
        }
    }
}
