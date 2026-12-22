// Chạy: dotnet run --project windows/zQR.Tests
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using ZQR;
using ZXingCpp;

Console.OutputEncoding = Encoding.UTF8;
var failures = 0;

// 1. Nhận dạng nội dung: dùng chung dữ liệu với tiện ích trình duyệt.
var vectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "vectors.json"))).RootElement;
foreach (var v in vectors.EnumerateArray())
{
    var text = v.GetProperty("text").GetString()!;
    var actual = CodeContent.Parse(text, v.TryGetProperty("product", out var p) && p.GetBoolean());
    foreach (var want in v.EnumerateObject())
        switch (want.Name)
        {
            case "kind": Check(text, want.Value.GetString(), actual.Kind); break;
            case "summary": Check(text, want.Value.GetString(), actual.Summary); break;
            case "openUrl": Check(text, want.Value.GetString(), actual.OpenUrl); break;
            case "warning": Check(text, want.Value.GetBoolean(), actual.Warning != null); break;
            case "fields":
                Check(text, string.Join(" | ", want.Value.EnumerateObject().Select(f => $"{f.Name}={f.Value}")),
                    string.Join(" | ", actual.Fields.Select(f => $"{f.Label}={f.Value}")));
                break;
        }
}
Console.WriteLine($"Nội dung: {vectors.GetArrayLength()} mẫu");

// 2. Đọc nhiều mã cùng lúc trên một "màn hình" 2560x1600.
var canvas = new Canvas(2560, 1600);
(BarcodeFormat Format, string Text, int Scale, int X, int Y, bool Dark)[] placed =
[
    (BarcodeFormat.QRCode, "https://example.com/mot", 4, 60, 60, false),
    (BarcodeFormat.QRCode, "Tiếng Việt có dấu", 2, 500, 80, false),
    (BarcodeFormat.QRCode, "https://example.com/nen-toi", 5, 900, 60, true),
    (BarcodeFormat.DataMatrix, "DM-12345", 5, 1500, 80, false),
    (BarcodeFormat.Aztec, "AZTEC-1", 5, 1900, 80, false),
    (BarcodeFormat.EAN13, "8938505970028", 2, 60, 700, false),
    (BarcodeFormat.Code128, "ZQR-000123", 2, 600, 700, false),
    (BarcodeFormat.PDF417, "PDF417 test", 3, 1200, 700, false),
    (BarcodeFormat.QRCode, "https://example.com/lon", 22, 1800, 800, false),
];
foreach (var c in placed) canvas.Draw(c.Format, c.Text, c.Scale, c.X, c.Y, c.Dark);

using var reader = new CodeReader();
reader.ReadCanvas(canvas); // lượt đầu gồm cả thời gian nạp thư viện
var watch = Stopwatch.StartNew();
var found = reader.ReadCanvas(canvas);
Console.WriteLine($"Đọc 2560x1600 với {placed.Length} mã: {watch.ElapsedMilliseconds} ms");
foreach (var c in placed)
{
    var hit = found.FirstOrDefault(f => f.Text == c.Text);
    Check(c.Text + " đọc được", true, hit != null);
    if (hit != null) Check(c.Text + " đúng vị trí", true, Math.Abs(hit.Bounds.X - c.X) < 120 && Math.Abs(hit.Bounds.Y - c.Y) < 120);
}
Check("không có mã thừa", placed.Length, found.Count);

// Bấm lệch khỏi dải đo được của mã vạch vẫn trúng; bấm ra xa thì không.
var linear = found.First(f => f.Text == "8938505970028").Bounds;
var middle = new System.Drawing.Point(linear.X + linear.Width / 2, linear.Y + linear.Height / 2);
FoundCode? At(int x, int y) => found.FirstOrDefault(f => f.IsHitBy(new System.Drawing.Point(x, y)));
Check("bấm giữa mã vạch", "8938505970028", At(middle.X, middle.Y)?.Text);
Check("bấm sát dưới mã vạch", "8938505970028", At(middle.X, linear.Bottom + 15)?.Text);
Check("bấm chỗ trống", null, At(2500, 20)?.Text);
var qr = found.First(f => f.Text == "https://example.com/mot").Bounds;
Check("bấm giữa mã QR", "https://example.com/mot", At(qr.X + qr.Width / 2, qr.Y + qr.Height / 2)?.Text);
Check("bấm ngoài mã QR", null, At(qr.Right + 30, qr.Y)?.Text);

// 3. Tuỳ chọn: đo trên chính màn hình đang dùng. Chỉ in số lượng, không in nội dung.
if (args.Contains("--screen"))
{
    using var grabber = new ScreenGrabber(System.Windows.Forms.Screen.PrimaryScreen!.Bounds);
    watch.Restart();
    var grabbed = grabber.Grab();
    var grabMs = watch.ElapsedMilliseconds;
    watch.Restart();
    var codes = reader.Read(grabber.Pixels, grabber.Area.Width, grabber.Area.Height, 0, 0);
    Console.WriteLine($"Màn hình {grabber.Area.Size}: chụp={grabbed} {grabMs} ms, đọc {watch.ElapsedMilliseconds} ms, thấy: "
        + (codes.Count == 0 ? "không có mã" : string.Join(", ", codes.Select(c => c.FormatName))));
}

Console.WriteLine(failures == 0 ? "ĐẠT" : $"{failures} LỖI");
return failures == 0 ? 0 : 1;

void Check<T>(string what, T want, T got, [CallerLineNumber] int line = 0)
{
    if (EqualityComparer<T>.Default.Equals(want, got)) return;
    failures++;
    Console.WriteLine($"SAI (dòng {line}) {what}\n   cần:  {want}\n   được: {got}");
}

sealed class Canvas
{
    public readonly int Width, Height;
    public readonly byte[] Pixels;

    public Canvas(int width, int height)
    {
        (Width, Height) = (width, height);
        Pixels = new byte[width * height * 4];
        Array.Fill(Pixels, (byte)255);
    }

    public void Draw(BarcodeFormat format, string text, int scale, int x, int y, bool dark)
    {
        // Hàm tạo nhận chuỗi của ZXingCpp 0.5.6 báo lỗi với chữ có dấu, nên khi đó truyền byte UTF-8.
        using var barcode = Ascii.IsValid(text) ? new Barcode(text, format) : new Barcode(Encoding.UTF8.GetBytes(text), format);
        using var options = new WriterOptions { Scale = scale, AddQuietZones = true };
        using var image = barcode.ToImage(options);
        var data = image.ToArray();
        for (var row = 0; row < image.Height; row++)
            for (var col = 0; col < image.Width; col++)
            {
                var value = data[row * image.Width + col];
                if (dark) value = (byte)(255 - value);
                var at = ((y + row) * Width + x + col) * 4;
                Pixels[at] = Pixels[at + 1] = Pixels[at + 2] = value;
            }
    }
}

static class ReaderExtensions
{
    public static unsafe List<FoundCode> ReadCanvas(this CodeReader reader, Canvas canvas)
    {
        fixed (byte* p = canvas.Pixels) return reader.Read((IntPtr)p, canvas.Width, canvas.Height, 0, 0);
    }
}
