using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Point = System.Drawing.Point;

namespace ZQR;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        using var single = new Mutex(true, @"Local\zQR.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("zQR đang chạy rồi. Tìm biểu tượng của nó ở khay hệ thống, cạnh đồng hồ.", "zQR");
            return;
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        using var controller = new Controller(app, quiet: args.Contains(Autostart.Argument));
        // Trình cài đặt báo qua sự kiện này để app tự thoát trước khi nâng cấp hoặc gỡ.
        using var exit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\zQR.Exit");
        ThreadPool.RegisterWaitForSingleObject(exit, (_, _) => app.Dispatcher.BeginInvoke(() => app.Shutdown()), null, Timeout.Infinite, executeOnlyOnce: true);
        app.Run();
    }
}

/// <summary>Nối bộ đọc mã, chuột, khung và menu khay với nhau. Mọi việc giao diện chạy trên luồng của app.</summary>
sealed class Controller : IDisposable
{
    readonly Application _app;
    readonly MouseHook _mouse = new(ScreenReader.FindAt);
    readonly Forms.NotifyIcon _tray;
    readonly HighlightWindow _frame = new();
    ResultCard? _card;

    public Controller(Application app, bool quiet)
    {
        _app = app;
        _tray = MakeTray();

        _mouse.CodeClicked += code => OnUi(() => Activate(code));
        _mouse.OtherClick += at => OnUi(() => { if (_card is { } c && !c.ScreenBounds.Contains(at)) c.Close(); });
        try
        {
            _mouse.Start();
        }
        catch (Win32Exception e)
        {
            MessageBox.Show("Windows không cho zQR nghe chuột nên Ctrl+click sẽ không hoạt động.\n\n" + e.Message, "zQR");
        }
        Task.Run(ScreenReader.WarmUp);

        if (!quiet)
            _tray.ShowBalloonTip(5000, "zQR đang chạy", "Giữ Ctrl và bấm vào mã QR bất kỳ trên màn hình để đọc.", Forms.ToolTipIcon.None);
    }

    void OnUi(Action action) => _app.Dispatcher.BeginInvoke(action);

    void Activate(FoundCode code)
    {
        _card?.Close();
        _frame.Flash(code);
        if (code.Content.OpensDirectly)
        {
            Open(code.Content.OpenUrl!);
            return;
        }
        var card = _card = new ResultCard(code, Open);
        card.Closed += (_, _) => { if (_card == card) _card = null; };
        card.Show();
    }

    static void Open(string url)
    {
        try
        {
            // OpenUrl luôn là http(s) hoặc mailto do CodeContent dựng, không bao giờ là đường dẫn file hay lệnh.
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception e)
        {
            MessageBox.Show("Không mở được:\n" + url + "\n\n" + e.Message, "zQR");
        }
    }

    Forms.NotifyIcon MakeTray()
    {
        using var stream = typeof(Controller).Assembly.GetManifestResourceStream("zQR.ico")!;
        var tray = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize),
            Text = "zQR",
            ContextMenuStrip = new Forms.ContextMenuStrip(),
        };

        var reading = new Forms.ToolStripMenuItem("Đọc mã khi Ctrl+click") { Checked = true, CheckOnClick = true };
        reading.CheckedChanged += (_, _) =>
        {
            _mouse.Paused = !reading.Checked;
            tray.Text = _mouse.Paused ? "zQR (đang tạm dừng)" : "zQR";
        };
        var autostart = new Forms.ToolStripMenuItem("Khởi động cùng Windows");
        autostart.Click += (_, _) =>
        {
            try { Autostart.Enabled = !Autostart.Enabled; }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                MessageBox.Show("Không đổi được cài đặt khởi động cùng Windows.\n\n" + e.Message, "zQR");
            }
        };
        var exit = new Forms.ToolStripMenuItem("Thoát zQR");
        exit.Click += (_, _) => _app.Shutdown();

        tray.ContextMenuStrip.Items.AddRange([reading, autostart, new Forms.ToolStripSeparator(), exit]);
        tray.ContextMenuStrip.Opening += (_, _) => autostart.Checked = Autostart.Enabled;
        tray.Visible = true;
        return tray;
    }

    public void Dispose()
    {
        _mouse.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
    }
}

/// <summary>Bật/tắt tự chạy khi đăng nhập, chỉ cho người dùng hiện tại nên không cần quyền quản trị.</summary>
static class Autostart
{
    public const string Argument = "--autostart";
    const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run", ValueName = "zQR";
    static string Command => $"\"{Environment.ProcessPath}\" {Argument}";

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue(ValueName) as string == Command;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
            if (value) key.SetValue(ValueName, Command);
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
