using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;

namespace ZQR;

/// <summary>Thẻ hiện nội dung một mã, có nút sao chép từng dòng. Đóng bằng Esc, nút ✕ hoặc bấm ra ngoài.</summary>
sealed class ResultCard : Window
{
    const double ShadowMargin = 16;
    readonly Rectangle _code;
    readonly Action<string> _open;
    IntPtr _handle;

    public ResultCard(FoundCode code, Action<string> open)
    {
        _code = code.Bounds;
        _open = open;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = Theme.Font;
        FontSize = 13;
        Foreground = Theme.Text;
        UseLayoutRounding = true;
        Title = "zQR: " + code.Content.Title;
        Left = Top = -32000;
        Content = Build(code);
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    UIElement Build(FoundCode code)
    {
        var content = code.Content;
        var panel = new StackPanel { Margin = new Thickness(16, 12, 16, 16) };

        var close = MakeButton("✕", Brushes.Transparent, Theme.SubtleHover, Theme.Muted, Close);
        close.ToolTip = "Đóng (Esc)";
        DockPanel.SetDock(close, Dock.Right);
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = content.Title, FontSize = 16, FontWeight = FontWeights.SemiBold });
        titles.Children.Add(new TextBlock { Text = code.FormatName, Foreground = Theme.Muted, FontSize = 12 });
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        header.Children.Add(close);
        header.Children.Add(titles);
        panel.Children.Add(header);

        if (content.Warning != null)
            panel.Children.Add(new Border
            {
                Background = Theme.WarningSurface,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 7, 10, 8),
                Margin = new Thickness(0, 0, 0, 8),
                Child = new TextBlock { Text = "⚠ " + content.Warning, Foreground = Theme.WarningText, TextWrapping = TextWrapping.Wrap },
            });

        var rows = new StackPanel();
        foreach (var field in content.Fields) rows.Children.Add(MakeRow(field));
        panel.Children.Add(new ScrollViewer
        {
            Content = rows, MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        });

        var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        if (content.OpenUrl is { } url)
        {
            var label = content.Kind switch
            {
                "email" => "Soạn email",
                "geo" => "Mở bản đồ",
                _ => content.Warning != null ? "Vẫn mở link" : "Mở link",
            };
            actions.Children.Add(MakeButton(label, Theme.Accent, Theme.AccentHover, Brushes.White, () => { _open(url); Close(); }));
        }
        if (content.Fields.Count > 1 || content.Fields[0].Value != code.Text)
            actions.Children.Add(MakeCopyButton("Sao chép toàn bộ mã", code.Text));
        if (actions.Children.Count > 0) panel.Children.Add(actions);

        return new Border
        {
            Width = 380,
            Margin = new Thickness(ShadowMargin),
            Background = Theme.Surface,
            BorderBrush = Theme.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Direction = 270, Opacity = 0.25 },
            Child = panel,
        };
    }

    static UIElement MakeRow(Field field)
    {
        var copy = MakeCopyButton("Sao chép", field.Value);
        copy.Margin = new Thickness(8, 0, 0, 0);
        copy.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(copy, Dock.Right);

        var texts = new StackPanel();
        texts.Children.Add(new TextBlock { Text = field.Label, Foreground = Theme.Muted, FontSize = 12 });
        // TextBox chỉ đọc để bôi đen chọn một phần nội dung được.
        texts.Children.Add(new TextBox
        {
            Text = field.Value,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = Theme.Text,
            Padding = new Thickness(0),
            Margin = new Thickness(-2, 0, 0, 0),
            FontSize = 14,
        });
        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
        row.Children.Add(copy);
        row.Children.Add(texts);
        return row;
    }

    static Button MakeCopyButton(string label, string value)
    {
        Button button = null!;
        button = MakeButton(label, Theme.Subtle, Theme.SubtleHover, Theme.Text, async () =>
        {
            button.Content = TryCopy(value) ? "Đã chép ✓" : "Chưa chép được";
            await Task.Delay(1400);
            button.Content = label;
        });
        return button;
    }

    static bool TryCopy(string value)
    {
        // Ứng dụng khác có thể đang giữ clipboard trong tích tắc.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(value, true);
                return true;
            }
            catch (COMException) { Thread.Sleep(40); }
        }
        return false;
    }

    static Button MakeButton(string label, Brush background, Brush hover, Brush foreground, Action onClick)
    {
        var border = new FrameworkElementFactory(typeof(Border), "border");
        border.SetValue(Border.BackgroundProperty, background);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        border.SetValue(Border.PaddingProperty, new Thickness(11, 5, 11, 6));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        border.AppendChild(presenter);

        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        template.Triggers.Add(new Trigger
        {
            Property = IsMouseOverProperty, Value = true,
            Setters = { new Setter(Border.BackgroundProperty, hover, "border") },
        });
        template.Triggers.Add(new Trigger
        {
            Property = IsKeyboardFocusedProperty, Value = true,
            Setters = { new Setter(Border.BorderBrushProperty, Theme.Text, "border") },
        });

        var button = new Button
        {
            Content = label, Template = template, Foreground = foreground, Cursor = Cursors.Hand,
            Margin = new Thickness(0, 0, 8, 0), FocusVisualStyle = null,
        };
        button.Click += (_, _) => onClick();
        return button;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        var style = Native.GetWindowLongPtr(_handle, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(_handle, Native.GWL_EXSTYLE, style | Native.WS_EX_TOOLWINDOW);
        // Đưa sang đúng màn hình trước, để WPF tính kích thước theo tỉ lệ phóng của màn hình đó.
        Native.SetWindowPos(_handle, Native.HWND_TOPMOST, _code.X, _code.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        Place();
        Activate();
    }

    /// <summary>Đặt bên phải mã, hết chỗ thì bên trái, và luôn giữ trọn trong vùng làm việc của màn hình.</summary>
    void Place()
    {
        Native.GetWindowRect(_handle, out var r);
        var (w, h) = (r.Right - r.Left, r.Bottom - r.Top);
        var area = System.Windows.Forms.Screen.FromRectangle(_code).WorkingArea;
        var fitsRight = _code.Right + w <= area.Right;
        var fitsLeft = _code.Left - w >= area.Left;
        var x = fitsRight || !fitsLeft ? _code.Right : _code.Left - w;
        x = Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - w));
        var y = Math.Clamp(_code.Top - ShadowPixels, area.Top, Math.Max(area.Top, area.Bottom - h));
        Native.SetWindowPos(_handle, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    int ShadowPixels => (int)(ShadowMargin * Native.ScaleAt(_code.X, _code.Y));

    /// <summary>Phần nhìn thấy của thẻ (không kể bóng đổ), tính bằng điểm ảnh thật.</summary>
    public Rectangle ScreenBounds
    {
        get
        {
            Native.GetWindowRect(_handle, out var r);
            var bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            bounds.Inflate(-ShadowPixels, -ShadowPixels);
            return bounds;
        }
    }
}
