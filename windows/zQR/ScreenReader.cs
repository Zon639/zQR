using System.Diagnostics;
using System.Text;
using ZXingCpp;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace ZQR;

/// <summary>Một mã đang thấy trên màn hình. Bounds tính bằng điểm ảnh thật, toạ độ toàn màn hình.</summary>
public record FoundCode(string Text, string FormatName, Rectangle Bounds, CodeContent Content, bool IsLinear = false)
{
    /// <summary>
    /// Vùng bấm rộng hơn mã một chút. Mã vạch đọc theo dòng nên chiều cao đo được có thể rất mỏng, vì vậy nới thêm theo chiều dọc.
    /// </summary>
    public bool IsHitBy(Point at)
    {
        const int margin = 10;
        var area = Bounds;
        area.Inflate(margin, IsLinear ? Math.Max(margin, Bounds.Width / 4) : margin);
        return area.Contains(at);
    }
}

/// <summary>Đọc mã trong một ảnh BGRA.</summary>
sealed class CodeReader : IDisposable
{
    static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);
    static readonly BarcodeFormat[] ProductFormats = [BarcodeFormat.EAN13, BarcodeFormat.EAN8, BarcodeFormat.UPCA, BarcodeFormat.UPCE];

    static readonly BarcodeFormat[] LinearFormats = [BarcodeFormat.Code128, BarcodeFormat.Code93, BarcodeFormat.Code39, .. ProductFormats];

    // Bỏ ITF và Codabar: không có mã kiểm tra bắt buộc nên chữ trên màn hình dễ bị nhận nhầm thành mã.
    readonly ReaderOptions _options = new()
    {
        Formats = new BarcodeFormats(
        [
            BarcodeFormat.QRCode, BarcodeFormat.MicroQRCode, BarcodeFormat.RMQRCode,
            BarcodeFormat.DataMatrix, BarcodeFormat.Aztec, BarcodeFormat.PDF417,
            BarcodeFormat.Code128, BarcodeFormat.Code93, BarcodeFormat.Code39,
            .. ProductFormats,
        ]),
        MinLineCount = 4,
        TextMode = TextMode.Plain,
    };

    public unsafe List<FoundCode> Read(IntPtr pixels, int width, int height, int originX, int originY)
    {
        var result = new List<FoundCode>();
        var image = new ReadOnlySpan<byte>((void*)pixels, width * height * 4);
        foreach (var barcode in BarcodeReader.Read(image, width, height, ImageFormat.BGRA, width * 4, 4, _options))
        {
            using (barcode)
            {
                var text = TextOf(barcode);
                if (!barcode.IsValid || string.IsNullOrWhiteSpace(text)) continue;
                if (barcode.Symbology == BarcodeFormat.Code39 && text.Length < 4) continue;

                var isProduct = ProductFormats.Contains(barcode.Format);
                result.Add(new FoundCode(text, barcode.Format.ToString(),
                    BoundsOf(barcode.Position, originX, originY), CodeContent.Parse(text, isProduct),
                    LinearFormats.Contains(barcode.Format) || LinearFormats.Contains(barcode.Symbology)));
            }
        }
        return result;
    }

    static string TextOf(Barcode barcode)
    {
        if (barcode.ContentType == ContentType.Binary)
        {
            // Một số phần mềm tạo mã gắn nhãn nhị phân cho chữ UTF-8 bình thường.
            try { return StrictUtf8.GetString(barcode.Bytes); }
            catch (DecoderFallbackException) { }
        }
        return barcode.Text;
    }

    static Rectangle BoundsOf(Position p, int originX, int originY)
    {
        PointI[] corners = [p.TopLeft, p.TopRight, p.BottomRight, p.BottomLeft];
        var bounds = Rectangle.FromLTRB(
            corners.Min(c => c.X), corners.Min(c => c.Y), corners.Max(c => c.X) + 1, corners.Max(c => c.Y) + 1);
        bounds.Offset(originX, originY);
        return bounds;
    }

    public void Dispose() => _options.Dispose();
}

/// <summary>Vùng nhớ chứa ảnh chụp một màn hình.</summary>
sealed class ScreenGrabber : IDisposable
{
    public Rectangle Area { get; }
    public IntPtr Pixels { get; }
    readonly IntPtr _dc, _bitmap, _oldBitmap;

    public ScreenGrabber(Rectangle area)
    {
        Area = area;
        var info = new Native.BITMAPINFOHEADER { Size = 40, Width = area.Width, Height = -area.Height, Planes = 1, BitCount = 32 };
        _dc = Native.CreateCompatibleDC(IntPtr.Zero);
        _bitmap = Native.CreateDIBSection(_dc, info, 0, out var bits, IntPtr.Zero, 0);
        if (_bitmap == IntPtr.Zero)
        {
            Native.DeleteDC(_dc);
            throw new InvalidOperationException("Không tạo được vùng nhớ để chụp màn hình.");
        }
        Pixels = bits;
        _oldBitmap = Native.SelectObject(_dc, _bitmap);
    }

    /// <summary>Chụp màn hình. Trả về false nếu Windows không cho chụp.</summary>
    public bool Grab()
    {
        var screen = Native.GetDC(IntPtr.Zero);
        try { return Native.BitBlt(_dc, 0, 0, Area.Width, Area.Height, screen, Area.X, Area.Y, Native.SRCCOPY); }
        finally
        {
            Native.ReleaseDC(IntPtr.Zero, screen);
            Native.GdiFlush();
        }
    }

    public void Dispose()
    {
        Native.SelectObject(_dc, _oldBitmap);
        Native.DeleteObject(_bitmap);
        Native.DeleteDC(_dc);
    }
}

/// <summary>Chụp và đọc màn hình đúng một lần khi được gọi. Ảnh chỉ nằm trong bộ nhớ và được bỏ ngay sau khi đọc.</summary>
static class ScreenReader
{
    /// <summary>Tìm mã nằm dưới một điểm; null nếu ở đó không có mã.</summary>
    public static FoundCode? FindAt(Point at)
    {
        try
        {
            using var grabber = new ScreenGrabber(Screen.FromPoint(at).Bounds);
            if (!grabber.Grab()) return null;
            using var reader = new CodeReader();
            return reader.Read(grabber.Pixels, grabber.Area.Width, grabber.Area.Height, grabber.Area.X, grabber.Area.Y)
                .Where(c => c.IsHitBy(at))
                .MinBy(c => Math.Abs(c.Bounds.X + c.Bounds.Width / 2 - at.X) + Math.Abs(c.Bounds.Y + c.Bounds.Height / 2 - at.Y));
        }
        catch (Exception e)
        {
            // Đổi độ phân giải hay khoá máy giữa chừng: coi như không có mã.
            Trace.WriteLine("zQR scan: " + e);
            return null;
        }
    }

    /// <summary>Nạp sẵn thư viện giải mã bằng một ảnh trống (không chụp màn hình), để lần bấm đầu tiên không bị chậm.</summary>
    public static unsafe void WarmUp()
    {
        const int size = 64;
        var blank = new byte[size * size * 4];
        using var reader = new CodeReader();
        fixed (byte* p = blank) reader.Read((IntPtr)p, size, size, 0, 0);
    }
}
