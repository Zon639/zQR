using System.ComponentModel;
using System.Runtime.InteropServices;
using Point = System.Drawing.Point;

namespace ZQR;

/// <summary>
/// Nghe chuột toàn hệ thống. Chỉ khi có Ctrl+click mới tìm mã dưới con trỏ: trúng mã thì zQR nhận cú bấm đó và
/// ứng dụng bên dưới không thấy; mọi cú bấm khác đi qua bình thường.
/// Hook chạy trên luồng riêng để giao diện có bận cũng không làm chuột bị giật.
/// </summary>
sealed class MouseHook : IDisposable
{
    // Cú bấm phải chờ tìm mã xong mới biết giữ lại hay cho qua. Windows bỏ qua hook nếu chờ quá 300 ms.
    const int MaxWaitMs = 200;

    readonly Native.HookProc _proc; // giữ tham chiếu để delegate không bị thu hồi
    readonly Thread _thread;
    readonly TaskCompletionSource _installed = new();
    System.Windows.Forms.ApplicationContext? _loop;
    IntPtr _hook;
    bool _swallowNextUp;

    readonly Func<Point, FoundCode?> _find;
    volatile bool _paused;

    public bool Paused { get => _paused; set => _paused = value; }

    public event Action<FoundCode>? CodeClicked;
    /// <summary>Có cú bấm chuột không trúng mã nào.</summary>
    public event Action<Point>? OtherClick;

    /// <param name="find">Tìm mã tại một điểm; được gọi trên luồng nền.</param>
    public MouseHook(Func<Point, FoundCode?> find)
    {
        _find = find;
        _proc = OnMouse;
        _thread = new Thread(Run) { IsBackground = true, Name = "zQR mouse", Priority = ThreadPriority.AboveNormal };
    }

    /// <summary>Cài hook; ném lỗi nếu Windows từ chối.</summary>
    public void Start()
    {
        _thread.Start();
        _installed.Task.GetAwaiter().GetResult();
    }

    void Run()
    {
        _hook = Native.SetWindowsHookExW(Native.WH_MOUSE_LL, _proc, Native.GetModuleHandleW(null), 0);
        if (_hook == IntPtr.Zero)
        {
            _installed.SetException(new Win32Exception(Marshal.GetLastWin32Error()));
            return;
        }
        _loop = new System.Windows.Forms.ApplicationContext();
        _installed.SetResult();
        System.Windows.Forms.Application.Run(_loop);
        Native.UnhookWindowsHookEx(_hook);
    }

    IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            switch ((int)wParam)
            {
                case Native.WM_LBUTTONDOWN:
                    var p = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam).Point;
                    var at = new Point(p.X, p.Y);
                    if (!_paused && OnlyCtrlIsDown() && !IsOwnWindow(p) && ClickedCode(at))
                    {
                        _swallowNextUp = true;
                        return 1;
                    }
                    OtherClick?.Invoke(at);
                    break;
                case Native.WM_RBUTTONDOWN:
                    var r = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam).Point;
                    OtherClick?.Invoke(new Point(r.X, r.Y));
                    break;
                case Native.WM_LBUTTONUP:
                    if (_swallowNextUp)
                    {
                        _swallowNextUp = false;
                        return 1;
                    }
                    break;
            }
        }
        return Native.CallNextHookEx(_hook, code, wParam, lParam);
    }

    /// <summary>Tìm mã dưới con trỏ và báo nếu có. Trả về true nếu tìm thấy kịp lúc để giữ lại cú bấm.</summary>
    bool ClickedCode(Point at)
    {
        var search = Task.Run(() => _find(at));
        if (search.Wait(MaxWaitMs))
        {
            if (search.Result is not { } code) return false;
            CodeClicked?.Invoke(code);
            return true;
        }
        // Máy quá bận: cho cú bấm đi qua để chuột không bị giật, tìm xong vẫn mở mã.
        search.ContinueWith(t => { if (t.Result is { } late) CodeClicked?.Invoke(late); }, TaskContinuationOptions.OnlyOnRanToCompletion);
        return false;
    }

    /// <summary>Bấm trên thẻ kết quả của zQR thì không tìm mã bên dưới thẻ.</summary>
    static bool IsOwnWindow(Native.POINT at)
    {
        Native.GetWindowThreadProcessId(Native.WindowFromPoint(at), out var processId);
        return processId == Environment.ProcessId;
    }

    static bool OnlyCtrlIsDown() =>
        IsDown(Native.VK_CONTROL) && !IsDown(Native.VK_SHIFT) && !IsDown(Native.VK_MENU);

    static bool IsDown(int key) => (Native.GetAsyncKeyState(key) & 0x8000) != 0;

    public void Dispose()
    {
        _loop?.ExitThread();
        if (_thread.IsAlive) _thread.Join(1000);
    }
}
