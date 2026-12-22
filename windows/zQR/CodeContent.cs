using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ZQR;

public record Field(string Label, string Value);

/// <summary>
/// Nội dung một mã sau khi nhận dạng. Bản JavaScript tương đương nằm ở extension/content-types.js;
/// cả hai được kiểm tra bằng chung một bộ dữ liệu tests/vectors.json.
/// </summary>
public record CodeContent(
    string Kind,
    string Title,
    string Summary,
    IReadOnlyList<Field> Fields,
    string? OpenUrl = null,
    string? Warning = null)
{
    /// <summary>Ctrl+click mở thẳng, không cần hiện thẻ kết quả.</summary>
    public bool OpensDirectly => Kind == "url" && OpenUrl != null && Warning == null;

    public static CodeContent Parse(string raw, bool isProductCode = false)
    {
        var text = raw.Trim();
        if (isProductCode) return Product(text);

        return Url(text)
            ?? Wifi(text)
            ?? VietQr(text)
            ?? CitizenId(text)
            ?? VCard(text)
            ?? MeCard(text)
            ?? Email(text)
            ?? Sms(text)
            ?? Phone(text)
            ?? Geo(text)
            ?? Event(text)
            ?? Otp(text)
            ?? new CodeContent("text", "Văn bản", Shorten(text), [new("Nội dung", text)]);
    }

    static CodeContent? Url(string text)
    {
        var url = text.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + text : text;
        if (!Regex.IsMatch(url, @"^https?://\S+$", RegexOptions.IgnoreCase)) return null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Host.Length == 0) return null;

        var host = uri.IdnHost.ToLowerInvariant();
        string? warning = null;
        if (uri.UserInfo.Length > 0)
            warning = "Link có phần đăng nhập trước tên miền, thường dùng để giả mạo. Trang thật sẽ mở là " + host;
        else if (host.Split('.').Any(p => p.StartsWith("xn--")))
            warning = "Tên miền chứa ký tự đặc biệt, có thể giả mạo một trang quen thuộc.";
        else if (uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6)
            warning = "Link trỏ tới một địa chỉ IP thay vì tên miền.";

        return new CodeContent("url", "Liên kết", host, [new("Địa chỉ", url)], url, warning);
    }

    static CodeContent? Wifi(string text)
    {
        if (!HasPrefix(text, "WIFI:")) return null;
        var p = SemicolonPairs(text[5..]);
        var ssid = p.GetValueOrDefault("S", "");
        if (ssid.Length == 0) return null;
        var type = p.GetValueOrDefault("T", "");
        var open = type.Length == 0 || type.Equals("nopass", StringComparison.OrdinalIgnoreCase);

        var fields = new FieldList { { "Tên mạng", ssid }, { "Mật khẩu", p.GetValueOrDefault("P") } };
        fields.Add("Bảo mật", open ? "Không mật khẩu" : type);
        if (p.GetValueOrDefault("H", "").Equals("true", StringComparison.OrdinalIgnoreCase))
            fields.Add("Mạng ẩn", "Có");
        return new CodeContent("wifi", "Wi-Fi", "Wi-Fi: " + Shorten(ssid), fields);
    }

    // Chuẩn EMVCo: chuỗi các khối [mã 2 số][độ dài 2 số][giá trị]. VietQR nằm ở khối 38, định danh A000000727.
    static CodeContent? VietQr(string text)
    {
        if (!text.StartsWith("000201")) return null;
        var root = Tlv(text);
        if (root == null) return null;

        var fields = new FieldList();
        string title = "Mã thanh toán", summary = "Mã thanh toán";
        var kind = "payment";

        var transfer = Tlv(root.GetValueOrDefault("38", ""));
        if (transfer?.GetValueOrDefault("00") == "A000000727"
            && Tlv(transfer.GetValueOrDefault("01", "")) is { } account
            && account.TryGetValue("00", out var bin) && account.TryGetValue("01", out var number))
        {
            var bank = VietnamBanks.Names.GetValueOrDefault(bin, "Ngân hàng " + bin);
            kind = "vietqr";
            title = "VietQR chuyển khoản";
            summary = $"{bank} · {number}";
            fields.Add("Ngân hàng", bank);
            fields.Add(transfer.GetValueOrDefault("02") == "QRIBFTTC" ? "Số thẻ" : "Số tài khoản", number);
        }

        fields.Add("Tên người nhận", root.GetValueOrDefault("59"));
        if (root.TryGetValue("54", out var amount))
            fields.Add("Số tiền", FormatAmount(amount, root.GetValueOrDefault("53")));
        var extra = Tlv(root.GetValueOrDefault("62", ""));
        fields.Add("Nội dung", extra?.GetValueOrDefault("08"));
        fields.Add("Số hoá đơn", extra?.GetValueOrDefault("01"));
        if (kind == "payment" && fields.Count > 0) summary = "Thanh toán: " + Shorten(fields[0].Value);
        if (fields.Count == 0) fields.Add("Nội dung", text);

        return new CodeContent(kind, title, summary, fields,
            Warning: CrcIsValid(text) ? null : "Mã kiểm tra không khớp: nội dung có thể đã bị sửa hoặc đọc sai.");
    }

    // QR trên căn cước công dân: số|số cũ|họ tên|ngày sinh|giới tính|địa chỉ|ngày cấp
    static CodeContent? CitizenId(string text)
    {
        var p = text.Split('|');
        if (p.Length < 7 || !Regex.IsMatch(p[0], @"^\d{12}$") || !Regex.IsMatch(p[3], @"^\d{8}$")) return null;
        var fields = new FieldList
        {
            { "Số căn cước", p[0] }, { "Số CMND cũ", p[1] }, { "Họ tên", p[2] }, { "Ngày sinh", Day(p[3]) },
            { "Giới tính", p[4] }, { "Địa chỉ", p[5] }, { "Ngày cấp", Day(p[6]) },
        };
        // Nhãn trên màn hình không để lộ thông tin cá nhân.
        return new CodeContent("cccd", "Căn cước công dân", "Căn cước công dân", fields);

        static string Day(string d) => Regex.IsMatch(d, @"^\d{8}$") ? $"{d[..2]}/{d[2..4]}/{d[4..]}" : d;
    }

    static CodeContent? VCard(string text)
    {
        if (!HasPrefix(text, "BEGIN:VCARD")) return null;
        var lines = PropertyLines(text);
        var name = First("FN") ?? string.Join(" ", (First("N") ?? "").Split(';').Where(s => s.Length > 0).Reverse());
        var fields = new FieldList { { "Họ tên", name } };
        fields.Add("Chức danh", First("TITLE"));
        fields.Add("Tổ chức", First("ORG")?.Trim(';').Replace(";", ", "));
        foreach (var v in All("TEL")) fields.Add("Điện thoại", v);
        foreach (var v in All("EMAIL")) fields.Add("Email", v);
        foreach (var v in All("URL")) fields.Add("Trang web", v);
        foreach (var v in All("ADR"))
            fields.Add("Địa chỉ", string.Join(", ", v.Split(';').Where(s => s.Length > 0)));
        return Contact(name, fields);

        IEnumerable<string> All(string key) => lines.Where(l => l.Key == key).Select(l => l.Value);
        string? First(string key) => All(key).FirstOrDefault(v => v.Length > 0);
    }

    static CodeContent? MeCard(string text)
    {
        if (!HasPrefix(text, "MECARD:")) return null;
        var p = SemicolonPairs(text[7..]);
        var name = string.Join(" ", p.GetValueOrDefault("N", "").Split(',').Where(s => s.Length > 0).Reverse());
        var fields = new FieldList
        {
            { "Họ tên", name }, { "Tổ chức", p.GetValueOrDefault("ORG") }, { "Điện thoại", p.GetValueOrDefault("TEL") },
            { "Email", p.GetValueOrDefault("EMAIL") }, { "Trang web", p.GetValueOrDefault("URL") },
            { "Địa chỉ", p.GetValueOrDefault("ADR") },
        };
        return Contact(name, fields);
    }

    static CodeContent? Contact(string name, FieldList fields) => fields.Count == 0
        ? null
        : new CodeContent("contact", "Danh thiếp", "Danh thiếp: " + Shorten(name.Length > 0 ? name : fields[0].Value), fields);

    static CodeContent? Email(string text)
    {
        string to, subject = "", body = "";
        if (HasPrefix(text, "mailto:"))
        {
            (to, var query) = SplitQuery(text[7..]);
            subject = query.GetValueOrDefault("subject", "");
            body = query.GetValueOrDefault("body", "");
        }
        else if (HasPrefix(text, "MATMSG:"))
        {
            var p = SemicolonPairs(text[7..]);
            to = p.GetValueOrDefault("TO", "");
            subject = p.GetValueOrDefault("SUB", "");
            body = p.GetValueOrDefault("BODY", "");
        }
        else return null;
        if (to.Length == 0) return null;

        var url = "mailto:" + Uri.EscapeDataString(to).Replace("%40", "@")
            + "?subject=" + Uri.EscapeDataString(subject) + "&body=" + Uri.EscapeDataString(body);
        return new CodeContent("email", "Email", "Email: " + Shorten(to),
            new FieldList { { "Người nhận", to }, { "Tiêu đề", subject }, { "Nội dung", body } }, url);
    }

    static CodeContent? Sms(string text)
    {
        string number, body;
        if (HasPrefix(text, "SMSTO:"))
        {
            var p = text[6..].Split(':', 2);
            (number, body) = (p[0], p.Length > 1 ? p[1] : "");
        }
        else if (HasPrefix(text, "sms:"))
        {
            (number, var query) = SplitQuery(text[4..]);
            body = query.GetValueOrDefault("body", "");
        }
        else return null;
        return number.Length == 0 ? null : new CodeContent("sms", "Tin nhắn SMS", "SMS: " + Shorten(number),
            new FieldList { { "Số nhận", number }, { "Nội dung", body } });
    }

    static CodeContent? Phone(string text) => HasPrefix(text, "tel:") && text.Length > 4
        ? new CodeContent("phone", "Số điện thoại", "Gọi: " + Shorten(text[4..]), [new("Số điện thoại", text[4..])])
        : null;

    static CodeContent? Geo(string text)
    {
        var m = Regex.Match(text, @"^geo:(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        var at = $"{m.Groups[1].Value},{m.Groups[2].Value}";
        return new CodeContent("geo", "Vị trí", "Vị trí: " + at, [new("Toạ độ", at)],
            "https://www.google.com/maps/search/?api=1&query=" + at);
    }

    static CodeContent? Event(string text)
    {
        if (!HasPrefix(text, "BEGIN:VEVENT") && !HasPrefix(text, "BEGIN:VCALENDAR")) return null;
        var lines = PropertyLines(text);
        var name = First("SUMMARY") ?? "";
        var fields = new FieldList
        {
            { "Sự kiện", name }, { "Bắt đầu", When(First("DTSTART")) }, { "Kết thúc", When(First("DTEND")) },
            { "Địa điểm", First("LOCATION") }, { "Mô tả", First("DESCRIPTION") },
        };
        return fields.Count == 0 ? null
            : new CodeContent("event", "Sự kiện", "Sự kiện: " + Shorten(fields[0].Value), fields);

        string? First(string key) => lines.FirstOrDefault(l => l.Key == key && l.Value.Length > 0).Value;
        static string? When(string? v)
        {
            if (v == null) return null;
            var m = Regex.Match(v, @"^(\d{4})(\d{2})(\d{2})(?:T(\d{2})(\d{2})\d{2}(Z)?)?$");
            if (!m.Success) return v;
            var g = m.Groups;
            var day = $"{g[3].Value}/{g[2].Value}/{g[1].Value}";
            return !g[4].Success ? day : $"{day} {g[4].Value}:{g[5].Value}" + (g[6].Success ? " (giờ UTC)" : "");
        }
    }

    static CodeContent? Otp(string text)
    {
        var m = Regex.Match(text, @"^otpauth://[^/]+/([^?]*)(\?.*)?$", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        var (_, query) = SplitQuery(m.Groups[2].Value);
        return new CodeContent("otp", "Mã xác thực 2 lớp", "Mã xác thực 2 lớp", new FieldList
        {
            { "Tài khoản", Unescape(m.Groups[1].Value) }, { "Dịch vụ", query.GetValueOrDefault("issuer") },
            { "Khoá bí mật", query.GetValueOrDefault("secret") },
        });
    }

    static CodeContent Product(string text)
    {
        var fields = new FieldList { { "Mã số", text } };
        if (text.Length == 13 && text.StartsWith("893")) fields.Add("Nơi đăng ký mã", "Việt Nam");
        return new CodeContent("product", "Mã sản phẩm", text, fields);
    }

    // ---- Hàm phụ ----

    static bool HasPrefix(string s, string prefix) => s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

    static string Shorten(string s)
    {
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s.Length <= 40 ? s : s[..39] + "…";
    }

    static string Unescape(string s)
    {
        try { return Uri.UnescapeDataString(s); } catch (UriFormatException) { return s; }
    }

    static (string Path, Dictionary<string, string> Query) SplitQuery(string s)
    {
        var parts = s.Split('?', 2);
        var query = new Dictionary<string, string>();
        if (parts.Length > 1)
            foreach (var pair in parts[1].Split('&'))
            {
                var kv = pair.Split('=', 2);
                if (kv.Length == 2) query.TryAdd(kv[0].ToLowerInvariant(), Unescape(kv[1]));
            }
        return (Unescape(parts[0]), query);
    }

    /// <summary>Đọc "K:giá trị;K:giá trị;;" với ký tự thoát là dấu gạch chéo ngược.</summary>
    static Dictionary<string, string> SemicolonPairs(string s)
    {
        var result = new Dictionary<string, string>();
        var current = new StringBuilder();
        string? key = null;
        for (var i = 0; i <= s.Length; i++)
        {
            if (i == s.Length || s[i] == ';')
            {
                if (key != null) result.TryAdd(key, current.ToString());
                key = null;
                current.Clear();
            }
            else if (s[i] == '\\' && i + 1 < s.Length) current.Append(s[++i]);
            else if (s[i] == ':' && key == null)
            {
                key = current.ToString().Trim().ToUpperInvariant();
                current.Clear();
            }
            else current.Append(s[i]);
        }
        return result;
    }

    /// <summary>Đọc các dòng "TÊN;THAM SỐ:giá trị" của vCard và iCalendar.</summary>
    static List<(string Key, string Value)> PropertyLines(string text)
    {
        var unfolded = Regex.Replace(text, @"\r?\n[ \t]", "");
        var result = new List<(string, string)>();
        foreach (var line in Regex.Split(unfolded, @"\r?\n"))
        {
            var colon = line.IndexOf(':');
            if (colon <= 0) continue;
            var key = line[..colon].Split(';')[0].Split('.')[^1].Trim().ToUpperInvariant();
            var value = Regex.Replace(line[(colon + 1)..], @"\\(.)", m => m.Groups[1].Value is "n" or "N" ? "\n" : m.Groups[1].Value);
            result.Add((key, value.Trim()));
        }
        return result;
    }

    static Dictionary<string, string>? Tlv(string s)
    {
        var result = new Dictionary<string, string>();
        for (var i = 0; i < s.Length;)
        {
            if (i + 4 > s.Length || !s.AsSpan(i, 4).ToString().All(char.IsAsciiDigit)) return null;
            var length = int.Parse(s.AsSpan(i + 2, 2), CultureInfo.InvariantCulture);
            if (i + 4 + length > s.Length) return null;
            result.TryAdd(s.Substring(i, 2), s.Substring(i + 4, length));
            i += 4 + length;
        }
        return result;
    }

    static bool CrcIsValid(string text)
    {
        var at = text.LastIndexOf("6304", StringComparison.Ordinal);
        if (at < 0 || at + 8 != text.Length) return false;
        var crc = 0xFFFF;
        foreach (var b in Encoding.UTF8.GetBytes(text[..(at + 4)]))
        {
            crc ^= b << 8;
            for (var i = 0; i < 8; i++) crc = (crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1;
            crc &= 0xFFFF;
        }
        return crc.ToString("X4").Equals(text[(at + 4)..], StringComparison.OrdinalIgnoreCase);
    }

    static string FormatAmount(string amount, string? currency)
    {
        var grouped = Regex.IsMatch(amount, @"^\d+$") ? Regex.Replace(amount, @"\B(?=(\d{3})+$)", ".") : amount;
        return currency == "704" ? grouped + " đ" : grouped;
    }

    /// <summary>Danh sách trường, tự bỏ qua giá trị trống.</summary>
    sealed class FieldList : List<Field>
    {
        public void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) Add(new Field(label, value.Trim()));
        }
    }
}
