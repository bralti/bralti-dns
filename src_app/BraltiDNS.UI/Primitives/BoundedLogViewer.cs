using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using BraltiDNS.UI.Theme;

namespace BraltiDNS.UI.Primitives
{
    public sealed class BoundedLogViewer : Grid
    {
        private readonly TextBlock _lineCountText;
        private readonly AppButton _copyButton;
        private readonly AppButton _clearButton;
        private readonly TextBox _logBox;
        private readonly TextBlock _emptyPlaceholder;

        private string _lineCountFormat = "{0} / 1,000 lines";
        private string _copyLabel = "Copy Logs";
        private string _copiedLabel = "Copied";
        private string _clearLabel = "Clear";
        private int _totalCount;
        private DispatcherTimer _copiedResetTimer;

        public BoundedLogViewer()
        {
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            RowDefinition rowToolbar = new RowDefinition();
            rowToolbar.Height = GridLength.Auto;
            RowDefinition rowViewer = new RowDefinition();
            rowViewer.Height = new GridLength(156.0);
            RowDefinitions.Add(rowToolbar);
            RowDefinitions.Add(rowViewer);

            // Toolbar
            Grid toolbar = new Grid();
            toolbar.MinHeight = 32.0;
            toolbar.Margin = new Thickness(0.0, 0.0, 0.0, LightTheme.SpaceSM);

            ColumnDefinition colCount = new ColumnDefinition();
            colCount.Width = new GridLength(1.0, GridUnitType.Star);
            ColumnDefinition colActions = new ColumnDefinition();
            colActions.Width = GridLength.Auto;
            toolbar.ColumnDefinitions.Add(colCount);
            toolbar.ColumnDefinitions.Add(colActions);

            _lineCountText = new TextBlock();
            _lineCountText.FontFamily = LightTheme.UiFontFamily;
            _lineCountText.FontSize = LightTheme.TypeCaptionSize;
            _lineCountText.Foreground = LightTheme.TextTertiaryBrush;
            _lineCountText.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_lineCountText, 0);

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.VerticalAlignment = VerticalAlignment.Center;

            _copyButton = new AppButton(AppButtonVariant.Secondary);
            _copyButton.IconKind = VectorIconKind.Copy;
            _copyButton.Height = 28.0;
            _copyButton.Padding = new Thickness(10.0, 0.0, 10.0, 0.0);
            _copyButton.FontSize = LightTheme.TypeSettingSubSize;
            _copyButton.SetText(_copyLabel);
            _copyButton.Click += OnCopyClicked;

            _clearButton = new AppButton(AppButtonVariant.Secondary);
            _clearButton.IconKind = VectorIconKind.Trash;
            _clearButton.Height = 28.0;
            _clearButton.Padding = new Thickness(10.0, 0.0, 10.0, 0.0);
            _clearButton.FontSize = LightTheme.TypeSettingSubSize;
            _clearButton.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
            _clearButton.SetText(_clearLabel);
            _clearButton.Click += OnClearClicked;

            buttons.Children.Add(_copyButton);
            buttons.Children.Add(_clearButton);
            Grid.SetColumn(buttons, 1);

            toolbar.Children.Add(_lineCountText);
            toolbar.Children.Add(buttons);
            Grid.SetRow(toolbar, 0);

            // Log well (forced LTR for monospace technical output)
            Border well = new Border();
            well.Background = LightTheme.SurfaceSubtleBrush;
            well.BorderBrush = LightTheme.BorderSubtleBrush;
            well.BorderThickness = new Thickness(1.0);
            well.CornerRadius = new CornerRadius(LightTheme.RadiusControl);
            well.SnapsToDevicePixels = true;

            Grid wellGrid = new Grid();

            _logBox = new TextBox();
            _logBox.IsReadOnly = true;
            _logBox.BorderThickness = new Thickness(0.0);
            _logBox.Background = Brushes.Transparent;
            _logBox.Foreground = LightTheme.TextPrimaryBrush;
            _logBox.FontFamily = LightTheme.MonoFontFamily;
            _logBox.FontSize = LightTheme.TypeMonoSize;
            _logBox.Padding = new Thickness(10.0, 8.0, 10.0, 8.0);
            _logBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _logBox.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _logBox.TextWrapping = TextWrapping.Wrap;
            _logBox.FlowDirection = FlowDirection.LeftToRight;
            _logBox.TextAlignment = TextAlignment.Left;
            _logBox.FocusVisualStyle = LightTheme.CreateFocusVisualStyle(LightTheme.RadiusControl, 1.0);
            AutomationProperties.SetName(_logBox, "Diagnostic log output");

            _emptyPlaceholder = new TextBlock();
            _emptyPlaceholder.FontFamily = LightTheme.UiFontFamily;
            _emptyPlaceholder.FontSize = LightTheme.TypeSettingSubSize;
            _emptyPlaceholder.Foreground = LightTheme.TextTertiaryBrush;
            _emptyPlaceholder.Margin = new Thickness(10.0, 8.0, 10.0, 8.0);
            _emptyPlaceholder.TextWrapping = TextWrapping.Wrap;
            _emptyPlaceholder.IsHitTestVisible = false;
            _emptyPlaceholder.Text = "No diagnostic events recorded yet.";

            wellGrid.Children.Add(_logBox);
            wellGrid.Children.Add(_emptyPlaceholder);
            well.Child = wellGrid;
            Grid.SetRow(well, 1);

            Children.Add(toolbar);
            Children.Add(well);

            Unloaded += OnUnloaded;
            UpdateLineCountLabel();
        }

        public event EventHandler ClearRequested;

        public string LogText
        {
            get { return _logBox.Text; }
        }

        public void SetLogs(IList<string> lines, int totalCount)
        {
            _totalCount = totalCount >= 0 ? totalCount : 0;

            if (lines == null || lines.Count == 0)
            {
                _logBox.Text = string.Empty;
                _emptyPlaceholder.Visibility = Visibility.Visible;
            }
            else
            {
                string[] arr = new string[lines.Count];
                for (int i = 0; i < lines.Count; i++)
                {
                    arr[i] = lines[i] ?? string.Empty;
                }

                _logBox.Text = string.Join(Environment.NewLine, arr);
                _emptyPlaceholder.Visibility = Visibility.Collapsed;
                _logBox.ScrollToEnd();
            }

            UpdateLineCountLabel();
        }

        public void UpdateLocalization(
            string lineCountFormat,
            string copyLabel,
            string copiedLabel,
            string clearLabel,
            string emptyPlaceholder,
            string logBoxA11yName)
        {
            _lineCountFormat = string.IsNullOrEmpty(lineCountFormat) ? "{0} / 1,000 lines" : lineCountFormat;
            _copyLabel = string.IsNullOrEmpty(copyLabel) ? "Copy Logs" : copyLabel;
            _copiedLabel = string.IsNullOrEmpty(copiedLabel) ? "Copied" : copiedLabel;
            _clearLabel = string.IsNullOrEmpty(clearLabel) ? "Clear" : clearLabel;
            _emptyPlaceholder.Text = emptyPlaceholder ?? string.Empty;

            if (!string.IsNullOrEmpty(logBoxA11yName))
            {
                AutomationProperties.SetName(_logBox, logBoxA11yName);
            }

            if (_copiedResetTimer == null)
            {
                _copyButton.SetText(_copyLabel);
            }
            else
            {
                _copyButton.SetText(_copiedLabel);
            }

            _clearButton.SetText(_clearLabel);
            UpdateLineCountLabel();
        }

        private void UpdateLineCountLabel()
        {
            try
            {
                _lineCountText.Text = string.Format(CultureInfo.InvariantCulture, _lineCountFormat, _totalCount);
            }
            catch (FormatException)
            {
                _lineCountText.Text = _totalCount.ToString(CultureInfo.InvariantCulture) + " / 1,000";
            }
        }

        private void OnCopyClicked(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(_logBox.Text ?? string.Empty);
                ShowCopiedFeedback();
            }
            catch
            {
                // Clipboard may be temporarily locked by another app.
            }
        }

        private void OnClearClicked(object sender, RoutedEventArgs e)
        {
            EventHandler handler = ClearRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void ShowCopiedFeedback()
        {
            StopCopiedTimer();
            _copyButton.SetText(_copiedLabel);

            _copiedResetTimer = new DispatcherTimer();
            _copiedResetTimer.Interval = TimeSpan.FromMilliseconds(1500);
            _copiedResetTimer.Tick += OnCopiedTimerTick;
            _copiedResetTimer.Start();
        }

        private void OnCopiedTimerTick(object sender, EventArgs e)
        {
            StopCopiedTimer();
            _copyButton.SetText(_copyLabel);
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            StopCopiedTimer();
        }

        private void StopCopiedTimer()
        {
            if (_copiedResetTimer != null)
            {
                _copiedResetTimer.Stop();
                _copiedResetTimer.Tick -= OnCopiedTimerTick;
                _copiedResetTimer = null;
            }
        }
    }
}
