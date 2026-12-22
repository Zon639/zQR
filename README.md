# zQR

Đọc mã QR và mã vạch đang hiện trên màn hình. **Giữ Ctrl và bấm vào mã** để mở.

zQR chỉ quét đúng lúc bạn Ctrl+click, thời gian còn lại không chụp màn hình.

Có hai bản, dùng độc lập:

- **App Windows** (`windows/`): đọc mọi thứ trên màn hình, gồm web, ảnh, video, PDF, ứng dụng chat.
- **Tiện ích Chrome/Edge** (`extension/`): chỉ đọc trong trang web, hợp với máy không cài được app.

App Windows đã đọc được cả trang web, nên trên cùng một máy chỉ cần một bản.

## App Windows

**Cài bằng một lệnh.** Dán vào PowerShell, CMD hoặc ô Win+R. Chạy lại lệnh này để cập nhật:

```powershell
powershell -c "irm https://raw.githubusercontent.com/Zon639/zQR/main/install.ps1 | iex"
```

**Hoặc tải bộ cài** [zQR-Setup.exe](https://github.com/Zon639/zQR/releases/latest/download/zQR-Setup.exe), mở lên rồi bấm **Cài đặt**.

Cần Windows 10/11 64-bit; không cần quyền quản trị hay cài thêm .NET.
Bộ cài có sẵn lựa chọn tạo lối tắt và **Khởi động cùng Windows**. Cài đè bản mới lên bản cũ được.
Muốn gỡ, mở Settings > Apps > Installed apps.

Bộ cài chưa có chữ ký số, nên khi tải về máy khác Windows có thể hiện "Windows protected your PC":
bấm **More info**, rồi **Run anyway**.

App nằm ở khay hệ thống cạnh đồng hồ; bấm chuột phải vào biểu tượng để tạm dừng, đổi **Khởi động cùng Windows** hoặc thoát.

Cài im lặng: `zQR-Setup.exe /S`. Bản chạy ngay không cần cài (tự tạo ở phần Phát triển): `dist\zQR.exe`, cần
[.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

## Tiện ích Chrome/Edge

1. Mở `chrome://extensions` hoặc `edge://extensions`, bật **Developer mode** (Chế độ dành cho nhà phát triển).
2. Bấm **Load unpacked** (Tải tiện ích đã giải nén), chọn thư mục `extension`.
3. Tải lại các trang đang mở.

Bấm biểu tượng zQR trên thanh công cụ để tạm dừng hoặc bật lại. Các trang riêng của trình duyệt (`chrome://`, cửa hàng tiện ích) không cho tiện ích nào đọc.

## Khi Ctrl+click

Mã vừa đọc được khoanh xanh trong 1,5 giây, kèm nhãn nội dung.

- **Link** mở ngay trong trình duyệt.
- **Link đáng ngờ** (giả tên miền, địa chỉ IP) hiện cảnh báo ⚠ và hỏi lại trước khi mở.
- **Loại khác** hiện thẻ có nút sao chép từng dòng: Wi-Fi, VietQR, danh thiếp, căn cước, email, SMS, số điện thoại,
  vị trí, sự kiện, mã xác thực 2 lớp, mã sản phẩm, văn bản.

Đọc được: QR, Micro QR, rMQR, Data Matrix, Aztec, PDF417, EAN-13/8, UPC-A/E, Code 128/93/39.

## Riêng tư

Ảnh màn hình chỉ được xử lý trong bộ nhớ trên máy, không lưu và không gửi đi đâu. zQR không lưu lịch sử.

## Giới hạn

- Ctrl+click vào chỗ không có mã vẫn hoạt động như thường, nhưng đến ứng dụng bên dưới chậm khoảng 0,1 giây vì phải quét xong.
- App chạy với quyền thường nên Windows không cho nhận Ctrl+click trên cửa sổ đang chạy quyền quản trị.
- Video có bảo vệ bản quyền (DRM) hiện màu đen trong ảnh chụp nên không đọc được mã.

## Phát triển

```powershell
powershell -ExecutionPolicy Bypass -File tools/build-installer.ps1   # tạo bộ cài
powershell -ExecutionPolicy Bypass -File tools/publish-release.ps1   # tạo bộ cài và đưa lên GitHub Releases
dotnet publish windows/zQR -c Release -p:PublishSingleFile=true -o dist   # bản chạy ngay
dotnet run --project windows/zQR.Tests -c Release
node tests/content-types.test.cjs
```

Số phiên bản lấy từ `windows/zQR/zQR.csproj`. Trình cài nằm trong `installer/`, biên dịch bằng `csc.exe` có sẵn trong Windows.

`CodeContent.cs` và `extension/content-types.js` là cùng một bộ nhận dạng viết bằng hai ngôn ngữ, kiểm tra chung bằng
`tests/vectors.json`. Biểu tượng tạo bằng `tools/make-icons.ps1`.

Giải mã bằng [zxing-cpp](https://github.com/zxing-cpp/zxing-cpp) (Apache-2.0) và
[zxing-wasm](https://github.com/Sec-ant/zxing-wasm) (MIT).
