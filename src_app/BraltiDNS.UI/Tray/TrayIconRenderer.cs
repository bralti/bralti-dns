using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BraltiDNS.UI.Tray
{
    public enum TrayVisualState
    {
        Disconnected = 0,
        Protected = 1,
        Transitioning = 2,
        Error = 3
    }

    public sealed class TrayIconRenderer : IDisposable
    {
        private readonly Dictionary<TrayVisualState, Icon> _cache =
            new Dictionary<TrayVisualState, Icon>();
        private int _cachedSize;
        private bool _disposed;

        public static int GetSystemTrayIconSize()
        {
            try
            {
                int width = SystemInformation.SmallIconSize.Width;
                if (width < 16)
                {
                    return 16;
                }

                if (width > 64)
                {
                    return 64;
                }

                return width;
            }
            catch
            {
                return 16;
            }
        }

        public Icon GetIcon(TrayVisualState state)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("TrayIconRenderer");
            }

            int size = GetSystemTrayIconSize();
            if (_cachedSize != size)
            {
                ClearCache();
                _cachedSize = size;
            }

            Icon existing;
            if (_cache.TryGetValue(state, out existing))
            {
                return existing;
            }

            Icon rendered = RenderShieldIcon(state, size);
            _cache[state] = rendered;
            return rendered;
        }

        public static Icon RenderShieldIcon(TrayVisualState state, int size)
        {
            int px = size >= 16 ? size : 16;
            using (Bitmap bmp = new Bitmap(px, px, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.Clear(Color.Transparent);

                    float scale = px / 24.0f;
                    Color fillColor = GetStateColor(state);

                    using (GraphicsPath shieldPath = CreateShieldPath(scale))
                    {
                        float haloWidth = Math.Max(1.0f, 1.4f * scale);
                        using (Pen haloPen = new Pen(Color.FromArgb(240, 255, 255, 255), haloWidth))
                        {
                            haloPen.LineJoin = LineJoin.Round;
                            g.DrawPath(haloPen, shieldPath);
                        }

                        using (SolidBrush fillBrush = new SolidBrush(fillColor))
                        {
                            g.FillPath(fillBrush, shieldPath);
                        }
                    }

                    DrawStateGlyph(g, state, scale);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        private static Color GetStateColor(TrayVisualState state)
        {
            switch (state)
            {
                case TrayVisualState.Protected:
                    return Color.FromArgb(0x15, 0x80, 0x3D);
                case TrayVisualState.Transitioning:
                    return Color.FromArgb(0xC2, 0x51, 0x0A);
                case TrayVisualState.Error:
                    return Color.FromArgb(0xC8, 0x1E, 0x1E);
                default:
                    return Color.FromArgb(0x71, 0x71, 0x7A);
            }
        }

        private static GraphicsPath CreateShieldPath(float s)
        {
            GraphicsPath path = new GraphicsPath();
            PointF top = new PointF(12.0f * s, 2.4f * s);
            PointF topLeft = new PointF(4.2f * s, 5.4f * s);
            PointF midLeft = new PointF(4.2f * s, 11.4f * s);
            PointF ctrlLeft1 = new PointF(4.2f * s, 16.4f * s);
            PointF ctrlLeft2 = new PointF(7.6f * s, 20.3f * s);
            PointF bottom = new PointF(12.0f * s, 21.6f * s);
            PointF ctrlRight1 = new PointF(16.4f * s, 20.3f * s);
            PointF ctrlRight2 = new PointF(19.8f * s, 16.4f * s);
            PointF midRight = new PointF(19.8f * s, 11.4f * s);
            PointF topRight = new PointF(19.8f * s, 5.4f * s);

            path.AddLine(top, topLeft);
            path.AddLine(topLeft, midLeft);
            path.AddBezier(midLeft, ctrlLeft1, ctrlLeft2, bottom);
            path.AddBezier(bottom, ctrlRight1, ctrlRight2, midRight);
            path.AddLine(midRight, topRight);
            path.CloseFigure();
            return path;
        }

        private static void DrawStateGlyph(Graphics g, TrayVisualState state, float s)
        {
            float stroke = Math.Max(1.6f, 2.2f * s);
            using (Pen whitePen = new Pen(Color.White, stroke))
            using (SolidBrush whiteBrush = new SolidBrush(Color.White))
            {
                whitePen.StartCap = LineCap.Round;
                whitePen.EndCap = LineCap.Round;
                whitePen.LineJoin = LineJoin.Round;

                switch (state)
                {
                    case TrayVisualState.Protected:
                        PointF[] checkPts = new PointF[]
                        {
                            new PointF(8.3f * s, 12.1f * s),
                            new PointF(11.0f * s, 14.8f * s),
                            new PointF(15.9f * s, 9.6f * s)
                        };
                        g.DrawLines(whitePen, checkPts);
                        break;

                    case TrayVisualState.Transitioning:
                        float r = Math.Max(1.1f, 1.35f * s);
                        float y = 12.0f * s - r;
                        g.FillEllipse(whiteBrush, 7.6f * s - r, y, r * 2.0f, r * 2.0f);
                        g.FillEllipse(whiteBrush, 12.0f * s - r, y, r * 2.0f, r * 2.0f);
                        g.FillEllipse(whiteBrush, 16.4f * s - r, y, r * 2.0f, r * 2.0f);
                        break;

                    case TrayVisualState.Error:
                        g.DrawLine(whitePen, new PointF(12.0f * s, 7.8f * s), new PointF(12.0f * s, 12.9f * s));
                        float dotR = Math.Max(1.15f, 1.35f * s);
                        g.FillEllipse(whiteBrush, 12.0f * s - dotR, 15.8f * s - dotR, dotR * 2.0f, dotR * 2.0f);
                        break;

                    default:
                        g.DrawLine(whitePen, new PointF(8.2f * s, 12.0f * s), new PointF(15.8f * s, 12.0f * s));
                        break;
                }
            }
        }

        private void ClearCache()
        {
            foreach (Icon icon in _cache.Values)
            {
                if (icon != null)
                {
                    icon.Dispose();
                }
            }

            _cache.Clear();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            ClearCache();
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);
    }
}
