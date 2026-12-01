using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BraltiDNS.UI.Theme
{
    public static class LightTheme
    {
        // Surface & Border hex tokens (UI_DESIGN_SPEC.md Section 1.1)
        public const string SurfaceCanvasHex = "#F6F6F8";
        public const string SurfaceCardHex = "#FFFFFF";
        public const string SurfaceCardHoverHex = "#F8F8FA";
        public const string SurfaceCardPressedHex = "#EAEAEE";
        public const string SurfaceSubtleHex = "#EFEFF4";
        public const string BorderSubtleHex = "#E2E2E7";
        public const string BorderDividerHex = "#EBEBF0";
        public const string BorderControlHex = "#85858E";
        public const string BorderControlHoverHex = "#71717A";
        public const string BorderSegmentActiveHex = "#D8D8DF";
        public const string BorderThumbEdgeHex = "#1A000000";

        // Text hex tokens
        public const string TextPrimaryHex = "#1D1D1F";
        public const string TextSecondaryHex = "#52525B";
        public const string TextTertiaryHex = "#63636B";
        public const string TextDisabledHex = "#8E8E93";
        public const string TextInverseHex = "#FFFFFF";

        // Primary Accent hex tokens
        public const string AccentPrimaryHex = "#0062CC";
        public const string AccentPrimaryHoverHex = "#0052AD";
        public const string AccentPrimaryPressedHex = "#004491";
        public const string AccentSoftSurfaceHex = "#EAF3FF";
        public const string AccentSoftBorderHex = "#B8D7FF";

        // Semantic Status hex tokens
        public const string StatusProtectedFillHex = "#15803D";
        public const string StatusProtectedHoverHex = "#126E34";
        public const string StatusProtectedTextHex = "#116B32";
        public const string StatusProtectedSoftHex = "#E8F8EE";
        public const string StatusProtectedBorderHex = "#B2E2C4";

        public const string StatusTransitionFillHex = "#C2510A";
        public const string StatusTransitionTextHex = "#9A3D06";
        public const string StatusTransitionSoftHex = "#FFF4E8";
        public const string StatusTransitionBorderHex = "#F7CEA8";

        public const string StatusErrorFillHex = "#C81E1E";
        public const string StatusErrorTextHex = "#9B1C1C";
        public const string StatusErrorSoftHex = "#FEF2F2";
        public const string StatusErrorBorderHex = "#F8B4B4";

        public const string StatusNeutralFillHex = "#85858E";
        public const string StatusNeutralTextHex = "#4B4B53";
        public const string StatusNeutralBorderHex = "#D8D8DF";

        public const string FocusRingHex = "#0062CC";

        // Colors
        public static readonly Color SurfaceCanvasColor = ParseHex(SurfaceCanvasHex);
        public static readonly Color SurfaceCardColor = ParseHex(SurfaceCardHex);
        public static readonly Color SurfaceCardHoverColor = ParseHex(SurfaceCardHoverHex);
        public static readonly Color SurfaceCardPressedColor = ParseHex(SurfaceCardPressedHex);
        public static readonly Color SurfaceSubtleColor = ParseHex(SurfaceSubtleHex);
        public static readonly Color BorderSubtleColor = ParseHex(BorderSubtleHex);
        public static readonly Color BorderDividerColor = ParseHex(BorderDividerHex);
        public static readonly Color BorderControlColor = ParseHex(BorderControlHex);
        public static readonly Color BorderControlHoverColor = ParseHex(BorderControlHoverHex);
        public static readonly Color BorderSegmentActiveColor = ParseHex(BorderSegmentActiveHex);
        public static readonly Color BorderThumbEdgeColor = ParseHex(BorderThumbEdgeHex);

        public static readonly Color TextPrimaryColor = ParseHex(TextPrimaryHex);
        public static readonly Color TextSecondaryColor = ParseHex(TextSecondaryHex);
        public static readonly Color TextTertiaryColor = ParseHex(TextTertiaryHex);
        public static readonly Color TextDisabledColor = ParseHex(TextDisabledHex);
        public static readonly Color TextInverseColor = ParseHex(TextInverseHex);

        public static readonly Color AccentPrimaryColor = ParseHex(AccentPrimaryHex);
        public static readonly Color AccentPrimaryHoverColor = ParseHex(AccentPrimaryHoverHex);
        public static readonly Color AccentPrimaryPressedColor = ParseHex(AccentPrimaryPressedHex);
        public static readonly Color AccentSoftSurfaceColor = ParseHex(AccentSoftSurfaceHex);
        public static readonly Color AccentSoftBorderColor = ParseHex(AccentSoftBorderHex);

        public static readonly Color StatusProtectedFillColor = ParseHex(StatusProtectedFillHex);
        public static readonly Color StatusProtectedHoverColor = ParseHex(StatusProtectedHoverHex);
        public static readonly Color StatusProtectedTextColor = ParseHex(StatusProtectedTextHex);
        public static readonly Color StatusProtectedSoftColor = ParseHex(StatusProtectedSoftHex);
        public static readonly Color StatusProtectedBorderColor = ParseHex(StatusProtectedBorderHex);

        public static readonly Color StatusTransitionFillColor = ParseHex(StatusTransitionFillHex);
        public static readonly Color StatusTransitionTextColor = ParseHex(StatusTransitionTextHex);
        public static readonly Color StatusTransitionSoftColor = ParseHex(StatusTransitionSoftHex);
        public static readonly Color StatusTransitionBorderColor = ParseHex(StatusTransitionBorderHex);

        public static readonly Color StatusErrorFillColor = ParseHex(StatusErrorFillHex);
        public static readonly Color StatusErrorTextColor = ParseHex(StatusErrorTextHex);
        public static readonly Color StatusErrorSoftColor = ParseHex(StatusErrorSoftHex);
        public static readonly Color StatusErrorBorderColor = ParseHex(StatusErrorBorderHex);

        public static readonly Color StatusNeutralFillColor = ParseHex(StatusNeutralFillHex);
        public static readonly Color StatusNeutralTextColor = ParseHex(StatusNeutralTextHex);
        public static readonly Color StatusNeutralBorderColor = ParseHex(StatusNeutralBorderHex);

        public static readonly Color FocusRingColor = ParseHex(FocusRingHex);

        // Frozen SolidColorBrushes (instantiated once for zero GC/CPU under SoftwareOnly)
        public static readonly SolidColorBrush SurfaceCanvasBrush = CreateFrozenBrush(SurfaceCanvasColor);
        public static readonly SolidColorBrush SurfaceCardBrush = CreateFrozenBrush(SurfaceCardColor);
        public static readonly SolidColorBrush SurfaceCardHoverBrush = CreateFrozenBrush(SurfaceCardHoverColor);
        public static readonly SolidColorBrush SurfaceCardPressedBrush = CreateFrozenBrush(SurfaceCardPressedColor);
        public static readonly SolidColorBrush SurfaceSubtleBrush = CreateFrozenBrush(SurfaceSubtleColor);
        public static readonly SolidColorBrush BorderSubtleBrush = CreateFrozenBrush(BorderSubtleColor);
        public static readonly SolidColorBrush BorderDividerBrush = CreateFrozenBrush(BorderDividerColor);
        public static readonly SolidColorBrush BorderControlBrush = CreateFrozenBrush(BorderControlColor);
        public static readonly SolidColorBrush BorderControlHoverBrush = CreateFrozenBrush(BorderControlHoverColor);
        public static readonly SolidColorBrush BorderSegmentActiveBrush = CreateFrozenBrush(BorderSegmentActiveColor);
        public static readonly SolidColorBrush BorderThumbEdgeBrush = CreateFrozenBrush(BorderThumbEdgeColor);

        public static readonly SolidColorBrush TextPrimaryBrush = CreateFrozenBrush(TextPrimaryColor);
        public static readonly SolidColorBrush TextSecondaryBrush = CreateFrozenBrush(TextSecondaryColor);
        public static readonly SolidColorBrush TextTertiaryBrush = CreateFrozenBrush(TextTertiaryColor);
        public static readonly SolidColorBrush TextDisabledBrush = CreateFrozenBrush(TextDisabledColor);
        public static readonly SolidColorBrush TextInverseBrush = CreateFrozenBrush(TextInverseColor);

        public static readonly SolidColorBrush AccentPrimaryBrush = CreateFrozenBrush(AccentPrimaryColor);
        public static readonly SolidColorBrush AccentPrimaryHoverBrush = CreateFrozenBrush(AccentPrimaryHoverColor);
        public static readonly SolidColorBrush AccentPrimaryPressedBrush = CreateFrozenBrush(AccentPrimaryPressedColor);
        public static readonly SolidColorBrush AccentSoftSurfaceBrush = CreateFrozenBrush(AccentSoftSurfaceColor);
        public static readonly SolidColorBrush AccentSoftBorderBrush = CreateFrozenBrush(AccentSoftBorderColor);

        public static readonly SolidColorBrush StatusProtectedFillBrush = CreateFrozenBrush(StatusProtectedFillColor);
        public static readonly SolidColorBrush StatusProtectedHoverBrush = CreateFrozenBrush(StatusProtectedHoverColor);
        public static readonly SolidColorBrush StatusProtectedTextBrush = CreateFrozenBrush(StatusProtectedTextColor);
        public static readonly SolidColorBrush StatusProtectedSoftBrush = CreateFrozenBrush(StatusProtectedSoftColor);
        public static readonly SolidColorBrush StatusProtectedBorderBrush = CreateFrozenBrush(StatusProtectedBorderColor);

        public static readonly SolidColorBrush StatusTransitionFillBrush = CreateFrozenBrush(StatusTransitionFillColor);
        public static readonly SolidColorBrush StatusTransitionTextBrush = CreateFrozenBrush(StatusTransitionTextColor);
        public static readonly SolidColorBrush StatusTransitionSoftBrush = CreateFrozenBrush(StatusTransitionSoftColor);
        public static readonly SolidColorBrush StatusTransitionBorderBrush = CreateFrozenBrush(StatusTransitionBorderColor);

        public static readonly SolidColorBrush StatusErrorFillBrush = CreateFrozenBrush(StatusErrorFillColor);
        public static readonly SolidColorBrush StatusErrorTextBrush = CreateFrozenBrush(StatusErrorTextColor);
        public static readonly SolidColorBrush StatusErrorSoftBrush = CreateFrozenBrush(StatusErrorSoftColor);
        public static readonly SolidColorBrush StatusErrorBorderBrush = CreateFrozenBrush(StatusErrorBorderColor);

        public static readonly SolidColorBrush StatusNeutralFillBrush = CreateFrozenBrush(StatusNeutralFillColor);
        public static readonly SolidColorBrush StatusNeutralTextBrush = CreateFrozenBrush(StatusNeutralTextColor);
        public static readonly SolidColorBrush StatusNeutralBorderBrush = CreateFrozenBrush(StatusNeutralBorderColor);

        public static readonly SolidColorBrush FocusRingBrush = CreateFrozenBrush(FocusRingColor);

        // Typography (UI_DESIGN_SPEC.md Section 1.2)
        public const string UiFontStackName = "Segoe UI Variable Text, Segoe UI, Tahoma";
        public const string MonoFontStackName = "Cascadia Mono, Consolas, Courier New";

        public static readonly FontFamily UiFontFamily = new FontFamily(UiFontStackName);
        public static readonly FontFamily MonoFontFamily = new FontFamily(MonoFontStackName);

        public const double TypeHeroStatusSize = 22.0;
        public const double TypeHeroStatusLineHeight = 30.0;
        public const double TypeNavTitleSize = 16.0;
        public const double TypeNavTitleLineHeight = 22.0;
        public const double TypeSectionLabelSize = 11.5;
        public const double TypeSectionLabelLineHeight = 16.0;
        public const double TypeBodyPrimarySize = 13.5;
        public const double TypeBodyPrimaryLineHeight = 20.0;
        public const double TypeBodyRegularSize = 13.0;
        public const double TypeBodyRegularLineHeight = 19.0;
        public const double TypeSettingSubSize = 12.0;
        public const double TypeSettingSubLineHeight = 17.5;
        public const double TypePillSize = 12.0;
        public const double TypePillLineHeight = 16.0;
        public const double TypeCaptionSize = 11.5;
        public const double TypeCaptionLineHeight = 16.0;
        public const double TypeMonoSize = 12.0;
        public const double TypeMonoLineHeight = 18.0;

        // Spacing & Corner Radii (4 / 8 DIP grid, Section 1.3)
        public const double SpaceXS = 4.0;
        public const double SpaceSM = 8.0;
        public const double SpaceMD = 12.0;
        public const double SpaceLG = 16.0;
        public const double SpaceXL = 20.0;
        public const double Space2XL = 24.0;
        public const double Space3XL = 32.0;

        public const double RadiusCard = 14.0;
        public const double RadiusBanner = 12.0;
        public const double RadiusControl = 8.0;
        public const double RadiusSegmentInner = 6.0;
        public const double RadiusPill = 999.0;

        public const double WindowDefaultWidth = 400.0;
        public const double WindowDefaultHeight = 560.0;
        public const double WindowMinWidth = 380.0;
        public const double WindowMinHeight = 460.0;

        public static Color ParseHex(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex))
            {
                throw new ArgumentNullException("hex");
            }

            string clean = hex.Trim();
            if (clean[0] == '#')
            {
                clean = clean.Substring(1);
            }

            if (clean.Length == 6)
            {
                byte r = byte.Parse(clean.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte g = byte.Parse(clean.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte b = byte.Parse(clean.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                return Color.FromRgb(r, g, b);
            }

            if (clean.Length == 8)
            {
                byte a = byte.Parse(clean.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte r = byte.Parse(clean.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte g = byte.Parse(clean.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte b = byte.Parse(clean.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                return Color.FromArgb(a, r, g, b);
            }

            throw new FormatException("Unsupported hex color format: " + hex);
        }

        public static SolidColorBrush CreateFrozenBrush(Color color)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            if (brush.CanFreeze)
            {
                brush.Freeze();
            }

            return brush;
        }

        public static double GetRelativeLuminance(Color color)
        {
            double r = LinearizeChannel(color.R / 255.0);
            double g = LinearizeChannel(color.G / 255.0);
            double b = LinearizeChannel(color.B / 255.0);
            return (0.2126 * r) + (0.7152 * g) + (0.0722 * b);
        }

        public static double GetContrastRatio(Color foreground, Color background)
        {
            double l1 = GetRelativeLuminance(foreground);
            double l2 = GetRelativeLuminance(background);
            double lighter = l1 >= l2 ? l1 : l2;
            double darker = l1 >= l2 ? l2 : l1;
            return (lighter + 0.05) / (darker + 0.05);
        }

        public static Style CreateFocusVisualStyle(double cornerRadius, double offset)
        {
            Style style = new Style();
            ControlTemplate template = new ControlTemplate(typeof(Control));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.MarginProperty, new Thickness(-offset));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
            border.SetValue(Border.BorderBrushProperty, FocusRingBrush);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(2.0));
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.SnapsToDevicePixelsProperty, true);
            template.VisualTree = border;
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static double LinearizeChannel(double sRgb)
        {
            if (sRgb <= 0.04045)
            {
                return sRgb / 12.92;
            }

            return Math.Pow((sRgb + 0.055) / 1.055, 2.4);
        }
    }
}
