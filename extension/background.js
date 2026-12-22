// Khi có Ctrl+click: chụp phần trang đang hiện một lần và đọc mã ngay trong tiện ích. Ảnh không được lưu và không gửi đi đâu.
importScripts("vendor/zxing-reader.js");

ZXingWASM.prepareZXingModule({
  overrides: { locateFile: (path) => chrome.runtime.getURL("vendor/" + path) },
});

const PRODUCT_FORMATS = ["EAN13", "EAN8", "UPCA", "UPCE"];
const LINEAR_FORMATS = ["Code128", "Code93", "Code39", ...PRODUCT_FORMATS];
const READER_OPTIONS = {
  // Cùng danh sách với bản Windows: bỏ ITF và Codabar vì dễ nhận nhầm chữ thành mã.
  formats: ["QRCode", "MicroQRCode", "RMQRCode", "DataMatrix", "Aztec", "PDF417", ...LINEAR_FORMATS],
  minLineCount: 4,
  textMode: "Plain",
};
// Chrome chỉ cho chụp tối đa 2 lần mỗi giây.
const MIN_CAPTURE_GAP_MS = 550;

let queue = Promise.resolve();
let lastCapture = 0;

chrome.runtime.onMessage.addListener((message, sender, reply) => {
  if (message.type === "find") {
    // Xếp hàng để bấm liên tiếp không vượt giới hạn chụp.
    const result = queue.then(() => scan(sender.tab));
    queue = result.catch(() => {});
    // Trang ngoài cùng biết vị trí cú bấm và là nơi hiện kết quả, kể cả khi bấm trong khung nhúng.
    result.then((scanned) => scanned?.codes.length
      ? chrome.tabs.sendMessage(sender.tab.id, { type: "found", id: message.id, ...scanned }, { frameId: 0 })
      : false,
    ).then((hit) => reply(hit === true), (error) => {
      console.warn("zQR:", error);
      reply(false);
    });
    return true;
  }
  if (message.type === "open" && /^https?:\/\//i.test(message.url)) {
    chrome.tabs.create({ url: message.url, index: sender.tab.index + 1, openerTabId: sender.tab.id });
  }
});

/** Trả về danh sách mã và cỡ ảnh, hoặc null nếu lượt này không chụp được đúng tab. */
async function scan(tab) {
  const wait = lastCapture + MIN_CAPTURE_GAP_MS - Date.now();
  if (wait > 0) await new Promise((done) => setTimeout(done, wait));

  if (!(await isShowing(tab.id))) return null;
  lastCapture = Date.now();
  const dataUrl = await chrome.tabs.captureVisibleTab(tab.windowId, { format: "jpeg", quality: 92 });
  // Người dùng có thể vừa chuyển tab, khi đó ảnh là của trang khác.
  if (!(await isShowing(tab.id))) return null;

  const bitmap = await createImageBitmap(await (await fetch(dataUrl)).blob());
  const { width, height } = bitmap;
  const context = new OffscreenCanvas(width, height).getContext("2d", { willReadFrequently: true });
  context.drawImage(bitmap, 0, 0);
  bitmap.close();

  const found = await ZXingWASM.readBarcodes(context.getImageData(0, 0, width, height), READER_OPTIONS);
  const codes = found
    .map((r) => ({ text: textOf(r), format: r.format, isProduct: PRODUCT_FORMATS.includes(r.format),
      isLinear: LINEAR_FORMATS.some((f) => r.format.startsWith(f)), position: r.position, valid: r.isValid }))
    .filter((c) => c.valid && c.text.trim() && !(c.format.startsWith("Code39") && c.text.length < 4))
    .map(({ position: p, valid, ...code }) => {
      const xs = [p.topLeft.x, p.topRight.x, p.bottomRight.x, p.bottomLeft.x];
      const ys = [p.topLeft.y, p.topRight.y, p.bottomRight.y, p.bottomLeft.y];
      return { ...code, left: Math.min(...xs), top: Math.min(...ys), right: Math.max(...xs), bottom: Math.max(...ys) };
    });
  return { codes, width, height };
}

async function isShowing(tabId) {
  const { enabled = true } = await chrome.storage.local.get("enabled");
  return enabled && (await chrome.tabs.get(tabId)).active;
}

function textOf(result) {
  // Một số phần mềm tạo mã gắn nhãn nhị phân cho chữ UTF-8 bình thường.
  if (result.contentType === "Binary") {
    try { return new TextDecoder("utf-8", { fatal: true }).decode(result.bytes); } catch { /* đúng là nhị phân */ }
  }
  return result.text;
}

// Bấm biểu tượng tiện ích để tạm dừng hoặc bật lại.
chrome.action.onClicked.addListener(async () => {
  const { enabled = true } = await chrome.storage.local.get("enabled");
  await chrome.storage.local.set({ enabled: !enabled });
});
chrome.storage.onChanged.addListener(showState);
chrome.runtime.onStartup.addListener(showState);
chrome.runtime.onInstalled.addListener(showState);

async function showState() {
  const { enabled = true } = await chrome.storage.local.get("enabled");
  await chrome.action.setBadgeBackgroundColor({ color: "#5b677a" });
  await chrome.action.setBadgeText({ text: enabled ? "" : "Tắt" });
  await chrome.action.setTitle({ title: enabled ? "zQR đang bật. Bấm để tạm dừng." : "zQR đang tạm dừng. Bấm để bật lại." });
}
