// Chạy ở trang ngoài cùng: chọn mã nằm dưới cú Ctrl+click, rồi mở link hoặc hiện thẻ kết quả.
(() => {
  const HIT_MARGIN = 8;
  const STYLE = `
    :host { all: initial !important; position: fixed !important; inset: 0 !important; width: 100vw !important; height: 100vh !important;
      margin: 0 !important; padding: 0 !important; border: 0 !important; background: transparent !important; overflow: visible !important;
      pointer-events: none !important; z-index: 2147483647 !important; display: block !important; }
    * { box-sizing: border-box; }
    div, button, h2, p { font-family: "Segoe UI Variable Text", "Segoe UI", system-ui, sans-serif; }
    .frame { position: fixed; border: 3px solid #1b6ef3; border-radius: 8px; }
    .label { position: fixed; transform: translateX(-50%); height: 24px; max-width: 340px; padding: 0 9px; border: 0; border-radius: 6px;
      background: #1b6ef3; color: #fff; font-size: 12.5px; font-weight: 600; line-height: 23px; white-space: nowrap; overflow: hidden;
      text-overflow: ellipsis; }
    .card { position: fixed; width: 380px; max-width: calc(100vw - 16px); max-height: calc(100vh - 16px); overflow: auto; padding: 14px 16px 16px;
      background: #fff; color: #17202e; border: 1px solid #d5dce7; border-radius: 12px; box-shadow: 0 4px 20px rgb(0 0 0 / .25);
      font-size: 14px; line-height: 1.4; pointer-events: auto; }
    header { display: flex; justify-content: space-between; align-items: flex-start; margin-bottom: 8px; }
    h2 { margin: 0; font-size: 16px; font-weight: 600; }
    .muted { color: #5b677a; font-size: 12px; }
    .warning { margin: 0 0 8px; padding: 7px 10px; border-radius: 6px; background: #fff3d6; color: #6b4600; font-size: 13px; }
    .row { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 5px 0; }
    .value { overflow-wrap: anywhere; white-space: pre-wrap; user-select: text; }
    .actions { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 10px; }
    .card button { flex: none; padding: 5px 11px 6px; border: 1px solid transparent; border-radius: 6px; background: #f1f4f9; color: #17202e;
      font-size: 13px; line-height: 1.3; cursor: pointer; }
    .card button:hover { background: #e2e8f2; }
    .card button.primary { background: #1b6ef3; color: #fff; }
    .card button.primary:hover { background: #145acc; }
    .card button.close { background: transparent; color: #5b677a; }
    button:focus-visible { outline: 2px solid #17202e; outline-offset: 1px; }`;

  const host = document.createElement("zqr-overlay");
  const root = host.attachShadow({ mode: "closed" });
  const style = document.createElement("style");
  style.textContent = STYLE;
  const layer = document.createElement("div");
  root.append(style, layer);

  let shown = null; // mã đang được khoanh
  let hideTimer = 0;
  let card = null;

  // ---- Từ cú bấm tới mã ----

  const clicks = new Map(); // id -> vị trí cú bấm, chờ background đọc xong

  /** click.js báo vị trí một cú Ctrl+click trong trang này hoặc trong khung nhúng. */
  globalThis.zqrClickAt = (id, x, y) => {
    clicks.set(id, { x, y, view: viewKey() });
    setTimeout(() => clicks.delete(id), 10000);
  };

  chrome.runtime.onMessage.addListener((message, sender, reply) => {
    if (message.type !== "found") return;
    const click = clicks.get(message.id);
    clicks.delete(message.id);
    // Trang đã cuộn hay đổi cỡ thì vị trí trong ảnh không còn khớp.
    const code = click?.view === viewKey() && codeAt(message, click);
    reply(!!code);
    if (code) activate(code);
  });

  const viewKey = () => [scrollX, scrollY, innerWidth, innerHeight].join();

  function codeAt({ codes, width }, { x, y }) {
    const scale = innerWidth / width;
    const distance = (c) => Math.abs((c.left + c.right) / 2 - x) + Math.abs((c.top + c.bottom) / 2 - y);
    const [code] = codes
      .map((c) => ({ ...c, left: c.left * scale, top: c.top * scale, right: c.right * scale, bottom: c.bottom * scale }))
      .filter((c) => {
        // Mã vạch đọc theo dòng nên chiều cao đo được có thể rất mỏng; nới thêm theo chiều dọc.
        const marginY = c.isLinear ? Math.max(HIT_MARGIN, (c.right - c.left) / 4) : HIT_MARGIN;
        return x >= c.left - HIT_MARGIN && x <= c.right + HIT_MARGIN && y >= c.top - marginY && y <= c.bottom + marginY;
      })
      .sort((a, b) => distance(a) - distance(b));
    return code && { ...code, content: zqrParse(code.text, code.isProduct) };
  }

  addEventListener("pointerdown", (e) => { if (e.isTrusted && e.target !== host) dismiss(); }, true);
  addEventListener("keydown", (e) => {
    if (e.key === "Escape" && card) {
      e.preventDefault(); // để Esc không đóng luôn hộp thoại của trang
      e.stopImmediatePropagation();
      dismiss();
    }
  }, true);
  for (const type of ["scroll", "resize"]) addEventListener(type, () => { if (shown) flash(null); }, true);

  // ---- Khung và nhãn ----

  /** Khoanh mã vừa đọc trong chốc lát; null để bỏ khung ngay. */
  function flash(code) {
    clearTimeout(hideTimer);
    shown = code;
    layer.replaceChildren();
    if (code) {
      const frame = element("div", "frame");
      const pad = 9;
      Object.assign(frame.style, {
        left: code.left - pad + "px", top: code.top - pad + "px",
        width: code.right - code.left + pad * 2 + "px", height: code.bottom - code.top + pad * 2 + "px",
      });
      const label = element("div", "label", (code.content.warning ? "⚠ " : "") + code.content.summary);
      const below = code.bottom + pad + 30 <= innerHeight;
      label.style.left = (code.left + code.right) / 2 + "px";
      label.style.top = (below ? code.bottom + pad + 4 : code.top - pad - 28) + "px";
      layer.append(frame, label);
      hideTimer = setTimeout(() => flash(null), 1500);
    }
    raise();
  }

  /** Đưa lớp phủ lên trên cùng, kể cả trên hộp thoại dialog của trang. */
  function raise() {
    if (!shown && !card) { host.remove(); return; }
    if (!host.isConnected) document.documentElement.append(host);
    host.popover = "manual";
    if (host.matches(":popover-open")) host.hidePopover();
    host.showPopover();
  }

  // ---- Mở mã ----

  function activate(code) {
    closeCard();
    flash(code);
    if (code.content.opensDirectly) open(code.content.openUrl);
    else openCard(code);
  }

  function open(url) {
    if (/^mailto:/i.test(url)) location.href = url;
    else chrome.runtime.sendMessage({ type: "open", url });
  }

  // ---- Thẻ kết quả ----

  function openCard(code) {
    const { content } = code;
    card = element("div", "card");
    card.setAttribute("role", "dialog");
    card.setAttribute("aria-label", content.title);

    const titles = element("div");
    titles.append(element("h2", "", content.title), element("div", "muted", code.format));
    const close = button("✕", "close", closeCard);
    close.title = "Đóng (Esc)";
    const header = element("header");
    header.append(titles, close);
    card.append(header);
    if (content.warning) card.append(element("p", "warning", "⚠ " + content.warning));

    for (const field of content.fields) {
      const texts = element("div");
      texts.append(element("div", "muted", field.label), element("div", "value", field.value));
      const row = element("div", "row");
      row.append(texts, copyButton("Sao chép", field.value));
      card.append(row);
    }

    const actions = element("div", "actions");
    if (content.openUrl) {
      const label = { email: "Soạn email", geo: "Mở bản đồ" }[content.kind] ?? (content.warning ? "Vẫn mở link" : "Mở link");
      actions.append(button(label, "primary", () => { open(content.openUrl); closeCard(); }));
    }
    if (content.fields.length > 1 || content.fields[0].value !== code.text) actions.append(copyButton("Sao chép toàn bộ mã", code.text));
    if (actions.childElementCount) card.append(actions);

    root.append(card);
    raise();
    const { width, height } = card.getBoundingClientRect();
    const gap = 16;
    const left = code.right + gap + width <= innerWidth || code.left - gap - width < 0 ? code.right + gap : code.left - gap - width;
    card.style.left = Math.max(8, Math.min(left, innerWidth - width - 8)) + "px";
    card.style.top = Math.max(8, Math.min(code.top - 8, innerHeight - height - 8)) + "px";
  }

  function dismiss() {
    closeCard();
    if (shown) flash(null);
  }

  function closeCard() {
    if (!card) return;
    card.remove();
    card = null;
    raise();
  }

  function copyButton(label, value) {
    const b = button(label, "", async () => {
      b.textContent = (await copy(value)) ? "Đã chép ✓" : "Chưa chép được";
      setTimeout(() => { b.textContent = label; }, 1400);
    });
    return b;
  }

  async function copy(value) {
    try {
      await navigator.clipboard.writeText(value);
      return true;
    } catch {
      // Trang http không có navigator.clipboard.
      const area = element("textarea");
      area.value = value;
      root.append(area);
      area.select();
      const ok = document.execCommand("copy");
      area.remove();
      return ok;
    }
  }

  function element(tag, className = "", text = "") {
    const el = document.createElement(tag);
    if (className) el.className = className;
    if (text) el.textContent = text;
    return el;
  }
  function button(label, className, onClick) {
    const b = element("button", className, label);
    b.type = "button";
    b.addEventListener("click", (e) => { if (e.isTrusted) onClick(); });
    return b;
  }

  chrome.storage.onChanged.addListener((changes) => { if (changes.enabled?.newValue === false) dismiss(); });
})();
