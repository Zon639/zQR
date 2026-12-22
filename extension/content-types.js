// Nhận dạng nội dung mã. Bản C# tương đương: windows/zQR/CodeContent.cs.
// Cả hai được kiểm tra bằng chung tests/vectors.json, nên sửa bên này thì sửa cả bên kia.
var zqrParse = (() => {
  const BANKS = {
    970400: "Saigonbank", 970403: "Sacombank", 970405: "Agribank", 970407: "Techcombank", 970409: "Bac A Bank",
    970412: "PVcomBank", 970415: "VietinBank", 970416: "ACB", 970418: "BIDV", 970419: "NCB", 970422: "MB Bank",
    970423: "TPBank", 970424: "Shinhan Bank", 970425: "ABBANK", 970426: "MSB", 970427: "VietABank",
    970428: "Nam A Bank", 970429: "SCB", 970430: "PGBank", 970431: "Eximbank", 970432: "VPBank", 970433: "VietBank",
    970436: "Vietcombank", 970437: "HDBank", 970438: "BaoViet Bank", 970440: "SeABank", 970441: "VIB", 970443: "SHB",
    970448: "OCB", 970449: "LPBank", 970452: "Kienlongbank", 970454: "BVBank", 546034: "Cake by VPBank", 963388: "Timo",
  };

  const shorten = (s) => {
    s = s.replace(/\s+/g, " ").trim();
    return s.length <= 40 ? s : s.slice(0, 39) + "…";
  };
  const hasPrefix = (s, prefix) => s.slice(0, prefix.length).toLowerCase() === prefix.toLowerCase();
  const unescape = (s) => { try { return decodeURIComponent(s); } catch { return s; } };
  /** [[nhãn, giá trị]] → danh sách trường, bỏ giá trị trống. */
  const fieldList = (pairs) => pairs
    .filter(([, value]) => value && value.trim())
    .map(([label, value]) => ({ label, value: value.trim() }));
  const result = (kind, title, summary, fields, openUrl = null, warning = null) =>
    ({ kind, title, summary, fields, openUrl, warning, opensDirectly: kind === "url" && !!openUrl && !warning });

  function splitQuery(s) {
    const at = s.indexOf("?");
    const query = {};
    if (at >= 0)
      for (const pair of s.slice(at + 1).split("&")) {
        const eq = pair.indexOf("=");
        if (eq >= 0) query[pair.slice(0, eq).toLowerCase()] ??= unescape(pair.slice(eq + 1));
      }
    return [unescape(at < 0 ? s : s.slice(0, at)), query];
  }

  function semicolonPairs(s) {
    const pairs = {};
    let key = null, current = "";
    for (let i = 0; i <= s.length; i++) {
      if (i === s.length || s[i] === ";") {
        if (key !== null) pairs[key] ??= current;
        key = null;
        current = "";
      } else if (s[i] === "\\" && i + 1 < s.length) current += s[++i];
      else if (s[i] === ":" && key === null) {
        key = current.trim().toUpperCase();
        current = "";
      } else current += s[i];
    }
    return pairs;
  }

  function propertyLines(text) {
    const lines = [];
    for (const line of text.replace(/\r?\n[ \t]/g, "").split(/\r?\n/)) {
      const colon = line.indexOf(":");
      if (colon <= 0) continue;
      const key = line.slice(0, colon).split(";")[0].split(".").pop().trim().toUpperCase();
      const value = line.slice(colon + 1).replace(/\\(.)/g, (_, c) => (c === "n" || c === "N" ? "\n" : c));
      lines.push([key, value.trim()]);
    }
    return {
      all: (key) => lines.filter((l) => l[0] === key).map((l) => l[1]),
      first: (key) => lines.find((l) => l[0] === key && l[1])?.[1],
    };
  }

  function tlv(s) {
    const blocks = {};
    for (let i = 0; i < s.length;) {
      if (!/^\d{4}$/.test(s.slice(i, i + 4))) return null;
      const length = Number(s.slice(i + 2, i + 4));
      if (i + 4 + length > s.length) return null;
      blocks[s.slice(i, i + 2)] ??= s.slice(i + 4, i + 4 + length);
      i += 4 + length;
    }
    return blocks;
  }

  function crcIsValid(text) {
    const at = text.lastIndexOf("6304");
    if (at < 0 || at + 8 !== text.length) return false;
    let crc = 0xffff;
    for (const b of new TextEncoder().encode(text.slice(0, at + 4))) {
      crc ^= b << 8;
      for (let i = 0; i < 8; i++) crc = crc & 0x8000 ? (crc << 1) ^ 0x1021 : crc << 1;
      crc &= 0xffff;
    }
    return crc.toString(16).padStart(4, "0") === text.slice(at + 4).toLowerCase();
  }

  function formatAmount(amount, currency) {
    if (!amount) return "";
    const grouped = /^\d+$/.test(amount) ? amount.replace(/\B(?=(\d{3})+$)/g, ".") : amount;
    return currency === "704" ? grouped + " đ" : grouped;
  }

  const parsers = [
    function url(text) {
      const full = hasPrefix(text, "www.") ? "https://" + text : text;
      if (!/^https?:\/\/\S+$/i.test(full)) return null;
      let parsed;
      try { parsed = new URL(full); } catch { return null; }
      const host = parsed.hostname;
      let warning = null;
      if (parsed.username || parsed.password)
        warning = "Link có phần đăng nhập trước tên miền, thường dùng để giả mạo. Trang thật sẽ mở là " + host;
      else if (host.split(".").some((p) => p.startsWith("xn--")))
        warning = "Tên miền chứa ký tự đặc biệt, có thể giả mạo một trang quen thuộc.";
      else if (/^[\d.]+$/.test(host) || host.startsWith("["))
        warning = "Link trỏ tới một địa chỉ IP thay vì tên miền.";
      return result("url", "Liên kết", host, fieldList([["Địa chỉ", full]]), full, warning);
    },

    function wifi(text) {
      if (!hasPrefix(text, "WIFI:")) return null;
      const p = semicolonPairs(text.slice(5));
      if (!p.S) return null;
      const open = !p.T || p.T.toLowerCase() === "nopass";
      return result("wifi", "Wi-Fi", "Wi-Fi: " + shorten(p.S), fieldList([
        ["Tên mạng", p.S], ["Mật khẩu", p.P], ["Bảo mật", open ? "Không mật khẩu" : p.T],
        ["Mạng ẩn", p.H?.toLowerCase() === "true" ? "Có" : ""],
      ]));
    },

    // Chuẩn EMVCo; VietQR nằm ở khối 38 với định danh A000000727.
    function vietQr(text) {
      if (!text.startsWith("000201")) return null;
      const root = tlv(text);
      if (!root) return null;
      let kind = "payment", title = "Mã thanh toán", summary = title;
      const pairs = [];
      const transfer = tlv(root[38] ?? "");
      const account = transfer?.["00"] === "A000000727" ? tlv(transfer["01"] ?? "") : null;
      if (account && account["00"] !== undefined && account["01"] !== undefined) {
        const bank = BANKS[account["00"]] ?? "Ngân hàng " + account["00"];
        kind = "vietqr";
        title = "VietQR chuyển khoản";
        summary = `${bank} · ${account["01"]}`;
        pairs.push(["Ngân hàng", bank], [transfer["02"] === "QRIBFTTC" ? "Số thẻ" : "Số tài khoản", account["01"]]);
      }
      const extra = tlv(root[62] ?? "");
      pairs.push(["Tên người nhận", root[59]], ["Số tiền", formatAmount(root[54], root[53])],
        ["Nội dung", extra?.["08"]], ["Số hoá đơn", extra?.["01"]]);
      let fields = fieldList(pairs);
      if (kind === "payment" && fields.length) summary = "Thanh toán: " + shorten(fields[0].value);
      if (!fields.length) fields = fieldList([["Nội dung", text]]);
      return result(kind, title, summary, fields, null,
        crcIsValid(text) ? null : "Mã kiểm tra không khớp: nội dung có thể đã bị sửa hoặc đọc sai.");
    },

    // QR trên căn cước công dân. Nhãn trên trang không để lộ thông tin cá nhân.
    function citizenId(text) {
      const p = text.split("|");
      if (p.length < 7 || !/^\d{12}$/.test(p[0]) || !/^\d{8}$/.test(p[3])) return null;
      const day = (d) => (/^\d{8}$/.test(d) ? `${d.slice(0, 2)}/${d.slice(2, 4)}/${d.slice(4)}` : d);
      return result("cccd", "Căn cước công dân", "Căn cước công dân", fieldList([
        ["Số căn cước", p[0]], ["Số CMND cũ", p[1]], ["Họ tên", p[2]], ["Ngày sinh", day(p[3])],
        ["Giới tính", p[4]], ["Địa chỉ", p[5]], ["Ngày cấp", day(p[6])],
      ]));
    },

    function contact(text) {
      let name, pairs;
      if (hasPrefix(text, "BEGIN:VCARD")) {
        const { all, first } = propertyLines(text);
        name = first("FN") ?? (first("N") ?? "").split(";").filter(Boolean).reverse().join(" ");
        pairs = [
          ["Họ tên", name], ["Chức danh", first("TITLE")],
          ["Tổ chức", first("ORG")?.replace(/^;+|;+$/g, "").replaceAll(";", ", ")],
          ...all("TEL").map((v) => ["Điện thoại", v]), ...all("EMAIL").map((v) => ["Email", v]),
          ...all("URL").map((v) => ["Trang web", v]),
          ...all("ADR").map((v) => ["Địa chỉ", v.split(";").filter(Boolean).join(", ")]),
        ];
      } else if (hasPrefix(text, "MECARD:")) {
        const p = semicolonPairs(text.slice(7));
        name = (p.N ?? "").split(",").filter(Boolean).reverse().join(" ");
        pairs = [["Họ tên", name], ["Tổ chức", p.ORG], ["Điện thoại", p.TEL], ["Email", p.EMAIL],
          ["Trang web", p.URL], ["Địa chỉ", p.ADR]];
      } else return null;
      const fields = fieldList(pairs);
      return fields.length ? result("contact", "Danh thiếp", "Danh thiếp: " + shorten(name || fields[0].value), fields) : null;
    },

    function email(text) {
      let to, subject = "", body = "";
      if (hasPrefix(text, "mailto:")) {
        const [path, query] = splitQuery(text.slice(7));
        [to, subject, body] = [path, query.subject ?? "", query.body ?? ""];
      } else if (hasPrefix(text, "MATMSG:")) {
        const p = semicolonPairs(text.slice(7));
        [to, subject, body] = [p.TO ?? "", p.SUB ?? "", p.BODY ?? ""];
      } else return null;
      if (!to) return null;
      const url = `mailto:${encodeURIComponent(to).replaceAll("%40", "@")}?subject=${encodeURIComponent(subject)}&body=${encodeURIComponent(body)}`;
      return result("email", "Email", "Email: " + shorten(to),
        fieldList([["Người nhận", to], ["Tiêu đề", subject], ["Nội dung", body]]), url);
    },

    function sms(text) {
      let number, body;
      if (hasPrefix(text, "SMSTO:")) {
        const rest = text.slice(6), colon = rest.indexOf(":");
        [number, body] = colon < 0 ? [rest, ""] : [rest.slice(0, colon), rest.slice(colon + 1)];
      } else if (hasPrefix(text, "sms:")) {
        const [path, query] = splitQuery(text.slice(4));
        [number, body] = [path, query.body ?? ""];
      } else return null;
      return number ? result("sms", "Tin nhắn SMS", "SMS: " + shorten(number), fieldList([["Số nhận", number], ["Nội dung", body]])) : null;
    },

    function phone(text) {
      if (!hasPrefix(text, "tel:") || text.length <= 4) return null;
      return result("phone", "Số điện thoại", "Gọi: " + shorten(text.slice(4)), fieldList([["Số điện thoại", text.slice(4)]]));
    },

    function geo(text) {
      const m = /^geo:(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)/i.exec(text);
      if (!m) return null;
      const at = `${m[1]},${m[2]}`;
      return result("geo", "Vị trí", "Vị trí: " + at, fieldList([["Toạ độ", at]]),
        "https://www.google.com/maps/search/?api=1&query=" + at);
    },

    function event(text) {
      if (!hasPrefix(text, "BEGIN:VEVENT") && !hasPrefix(text, "BEGIN:VCALENDAR")) return null;
      const { first } = propertyLines(text);
      const when = (v) => {
        const m = /^(\d{4})(\d{2})(\d{2})(?:T(\d{2})(\d{2})\d{2}(Z)?)?$/.exec(v ?? "");
        if (!m) return v;
        const day = `${m[3]}/${m[2]}/${m[1]}`;
        return m[4] === undefined ? day : `${day} ${m[4]}:${m[5]}${m[6] ? " (giờ UTC)" : ""}`;
      };
      const fields = fieldList([["Sự kiện", first("SUMMARY")], ["Bắt đầu", when(first("DTSTART"))],
        ["Kết thúc", when(first("DTEND"))], ["Địa điểm", first("LOCATION")], ["Mô tả", first("DESCRIPTION")]]);
      return fields.length ? result("event", "Sự kiện", "Sự kiện: " + shorten(fields[0].value), fields) : null;
    },

    function otp(text) {
      const m = /^otpauth:\/\/[^/]+\/([^?]*)(\?.*)?$/i.exec(text);
      if (!m) return null;
      const [, query] = splitQuery(m[2] ?? "");
      return result("otp", "Mã xác thực 2 lớp", "Mã xác thực 2 lớp", fieldList([
        ["Tài khoản", unescape(m[1])], ["Dịch vụ", query.issuer], ["Khoá bí mật", query.secret],
      ]));
    },
  ];

  return (raw, isProductCode = false) => {
    const text = raw.trim();
    if (isProductCode)
      return result("product", "Mã sản phẩm", text, fieldList([
        ["Mã số", text], ["Nơi đăng ký mã", text.length === 13 && text.startsWith("893") ? "Việt Nam" : ""],
      ]));
    for (const parse of parsers) {
      const found = parse(text);
      if (found) return found;
    }
    return result("text", "Văn bản", shorten(text), fieldList([["Nội dung", text]]));
  };
})();

if (typeof module !== "undefined") module.exports = zqrParse;
