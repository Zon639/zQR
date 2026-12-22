// Chạy trong mọi khung của trang. Có Ctrl+click thì nhờ background tìm mã dưới con trỏ.
//
// Chụp và đọc mất một lúc nên không biết ngay cú bấm có trúng mã không. Bấm vào chỗ có hình thì giữ cú bấm lại:
// trúng mã thì bỏ, không trúng thì phát lại cho trang. Bấm vào chữ hay nút thường thì trang nhận ngay như bình thường.
(() => {
  const HELD_EVENTS = ["pointerdown", "mousedown", "pointerup", "mouseup", "click"];
  const PICTURES = "img, picture, canvas, video, svg, object, embed, input[type=image]";

  let enabled = true;
  let press = null; // cú Ctrl+click đang theo dõi: { found, held, events }

  for (const type of HELD_EVENTS)
    addEventListener(type, (e) => {
      if (!e.isTrusted) return; // gồm cả cú bấm do chính zQR phát lại
      if (type === "pointerdown") press = isCtrlClick(e) ? begin(e) : null;
      if (!press || e.button !== 0) return;
      const current = press;
      if (current.held) {
        // Chặn mặc định ở pointer event sẽ làm mất mousedown và mouseup, khi phát lại sẽ thiếu.
        if (!type.startsWith("pointer")) e.preventDefault();
        e.stopImmediatePropagation();
        current.events.push([e.composedPath()[0], new e.constructor(type, e)]);
      }
      if (type !== "click") return;
      press = null;
      if (current.held) current.found.then((hit) => { if (!hit) replay(current.events); });
    }, { capture: true, passive: false });

  const isCtrlClick = (e) => enabled && e.button === 0 && (e.ctrlKey || e.metaKey) && !e.shiftKey && !e.altKey
    && e.target.localName !== "zqr-overlay" && !!chrome.runtime?.id;

  function begin(e) {
    const id = crypto.randomUUID();
    // Đường đi của toạ độ: từ khung này lên dần tới trang ngoài cùng (xem phần nhận ở dưới).
    if (window === top) dispatchPosition(id, e.clientX, e.clientY);
    else parent.postMessage({ zqrClick: id, x: e.clientX, y: e.clientY }, "*");
    return {
      events: [],
      held: isOnPicture(e),
      found: chrome.runtime.sendMessage({ type: "find", id }).catch(() => false),
    };
  }

  function isOnPicture(e) {
    const origin = e.composedPath()[0].getRootNode();
    return (origin.elementsFromPoint ? origin : document).elementsFromPoint(e.clientX, e.clientY).some((el) =>
      el.closest(PICTURES) || (el !== document.body && el !== document.documentElement && getComputedStyle(el).backgroundImage.includes("url(")));
  }

  function replay(events) {
    for (const [target, event] of events) if (target.isConnected) target.dispatchEvent(event);
  }

  // Trang có thể giả tin nhắn này, nhưng chỉ đổi được vị trí: content.js chỉ làm gì khi background xác nhận
  // có cú bấm thật mang đúng id đó.
  addEventListener("message", (e) => {
    const { zqrClick: id, x, y } = e.data ?? {};
    if (typeof id !== "string" || typeof x !== "number" || typeof y !== "number") return;
    const frame = findFrame(document, e.source);
    if (!frame) return;
    e.stopImmediatePropagation();
    const box = frame.getBoundingClientRect();
    const zoom = box.width / frame.offsetWidth || 1;
    const outerX = box.left + (frame.clientLeft + parseFloat(getComputedStyle(frame).paddingLeft) + x) * zoom;
    const outerY = box.top + (frame.clientTop + parseFloat(getComputedStyle(frame).paddingTop) + y) * zoom;
    if (window === top) dispatchPosition(id, outerX, outerY);
    else parent.postMessage({ zqrClick: id, x: outerX, y: outerY }, "*");
  }, true);

  function findFrame(scope, source) {
    for (const el of scope.querySelectorAll("iframe, frame")) if (el.contentWindow === source) return el;
    return null;
  }

  // content.js ở trang ngoài cùng dùng chung phạm vi với file này.
  const dispatchPosition = (id, x, y) => globalThis.zqrClickAt?.(id, x, y);

  chrome.storage.onChanged.addListener((changes) => { if (changes.enabled) enabled = changes.enabled.newValue; });
  chrome.storage.local.get("enabled").then(({ enabled: saved = true }) => { enabled = saved; });
})();
