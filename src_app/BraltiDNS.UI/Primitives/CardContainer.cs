using System.Windows;
using System.Windows.Controls;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Primitives
{
    public sealed class CardContainer : Border
    {
        public CardContainer()
        {
            Background = LightTheme.SurfaceCardBrush;
            BorderBrush = LightTheme.BorderSubtleBrush;
            BorderThickness = new Thickness(1.0);
            CornerRadius = new CornerRadius(LightTheme.RadiusCard);
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
        }

        public static Border CreateDivider()
        {
            Border divider = new Border();
            divider.Height = 1.0;
            divider.Background = LightTheme.BorderDividerBrush;
            divider.Margin = new Thickness(LightTheme.SpaceLG, 0.0, LightTheme.SpaceLG, 0.0);
            divider.SnapsToDevicePixels = true;
            return divider;
        }
    }
}
