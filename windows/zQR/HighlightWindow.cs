using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace ZQR;

/// <summary>
/// Khung hiện trong chốc lát quanh mã vừa đọc, kèm nhãn nội dung. Chuột bấm xuyên qua khung, và khung không
/// xuất hiện trong ảnh chụp màn hình nên không cản việc đọc lại mã đó.
/// </summary>
sealed class HighlightWindow : Window
{
    const double Gap = 6, Stroke = 3, LabelHeight = 28, MinLabelWidth = 150, MaxLabelWidth = 340;

    readonly TextBlock _text;
    readonly Border _label, _frame;
    readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromSeconds(1.5) };
    IntPtr _handle;

    public HighlightWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        IsHitTestVisible = false;
        Title = "zQR khung";
        // Tạo ngoài màn hình rồi mới đặt đúng chỗ, tránh nháy ở góc.
        Left = Top = -32000;
        Width = Height = 10;

        _frame = new Border
        {
            BorderBrush = Theme.Accent,
            BorderThickness = new Thickness(Stroke),
            CornerRadius = new CornerRadius(8),
        };
        _text = new TextBlock
        {
            Foreground = Brushes.White,
            FontFamily = Theme.Font,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _label = new Border
        {
            Background = Theme.Accent,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(9, 0, 9, 1),
            Height = LabelHeight - 4,
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = _text,
        };
        var root = new DockPanel();
        root.Children.Add(_label);
        root.Children.Add(_frame);
        Content = root;
        _hide.Tick += (_, _) => { _hide.Stop(); Hide(); };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        var style = Native.GetWindowLongPtr(_handle, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(_handle, Native.GWL_EXSTYLE,
            style | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
#if DEBUG
        // Cho phép chụp ảnh khung khi phát triển.
        if (Environment.GetEnvironmentVariable("ZQR_CAPTURABLE") == "1") return;
#endif
        Native.SetWindowDisplayAffinity(_handle, Native.WDA_EXCLUDEFROMCAPTURE);
    }

    public void Flash(FoundCode code)
    {
        var b = code.Bounds;
        var screen = System.Windows.Forms.Screen.FromRectangle(b).Bounds;
        var scale = Native.ScaleAt(b.X + b.Width / 2, b.Y + b.Height / 2);

        _text.Text = (code.Content.Warning != null ? "⚠ " : "") + code.Content.Summary;
        _text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var labelWidth = Math.Clamp(_text.DesiredSize.Width + 20, 0, MaxLabelWidth);
        _label.MaxWidth = labelWidth;

        // Tính bằng đơn vị WPF rồi đổi sang điểm ảnh thật của màn hình đang chứa mã.
        var pad = Gap + Stroke;
        var frameWidth = b.Width / scale + pad * 2;
        var frameHeight = b.Height / scale + pad * 2;
        var width = Math.Max(frameWidth, Math.Max(labelWidth, MinLabelWidth));
        var height = frameHeight + LabelHeight;
        _frame.Width = frameWidth;

        var x = b.X + b.Width / 2.0 - width * scale / 2;
        var labelBelow = b.Bottom + (pad + LabelHeight) * scale <= screen.Bottom;
        var y = b.Y - pad * scale - (labelBelow ? 0 : LabelHeight * scale);
        DockPanel.SetDock(_label, labelBelow ? Dock.Bottom : Dock.Top);
        _label.VerticalAlignment = VerticalAlignment.Center;
        _label.Margin = labelBelow ? new Thickness(0, 4, 0, 0) : new Thickness(0, 0, 0, 4);

        if (!IsVisible) Show();
        Native.SetWindowPos(_handle, Native.HWND_TOPMOST, (int)Math.Round(x), (int)Math.Round(y),
            (int)Math.Round(width * scale), (int)Math.Round(height * scale), Native.SWP_NOACTIVATE);
        _hide.Stop();
        _hide.Start();
    }
}
