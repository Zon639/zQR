// Trình cài đặt và gỡ cài đặt zQR.
//
// Biên dịch bằng csc.exe có sẵn trong Windows (.NET Framework 4, C# 5), xem tools/build-installer.ps1.
// Cùng một mã nguồn cho hai file: có gói "payload.zip" bên trong thì là bộ cài, không có thì là Uninstall.exe.
// Cài riêng cho người dùng hiện tại nên không cần quyền quản trị.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ZQR.Setup
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var silent = args.Contains("/S", StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!Installer.HasPayload) return Uninstall(args, silent);
                if (silent)
                {
                    Installer.Install(Installer.DefaultFolder, false, Installer.AutostartIsOn, null);
                    return 0;
                }
                Application.Run(new SetupForm());
                return 0;
            }
            catch (Exception e)
            {
                if (!silent) MessageBox.Show(e.Message, "zQR", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        static int Uninstall(string[] args, bool silent)
        {
            var from = Array.IndexOf(args, "/from");
            var self = Application.ExecutablePath;
            if (from < 0)
            {
                if (!silent && MessageBox.Show("Gỡ zQR khỏi máy này?", "Gỡ cài đặt zQR", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return 2;
                // File đang chạy không tự xoá được, nên chạy tiếp từ một bản sao ở thư mục tạm.
                var copy = Path.Combine(Path.GetTempPath(), "zQR-uninstall-" + Guid.NewGuid().ToString("N") + ".exe");
                File.Copy(self, copy);
                Process.Start(new ProcessStartInfo(copy, "/from \"" + Path.GetDirectoryName(self) + "\"" + (silent ? " /S" : ""))
                {
                    UseShellExecute = false, WorkingDirectory = Path.GetTempPath(),
                });
                return 0;
            }

            try
            {
                Installer.Uninstall(args[from + 1]);
                if (!silent) MessageBox.Show("Đã gỡ zQR.", "zQR", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally
            {
                // Dọn bản sao tạm sau khi tiến trình này thoát.
                Process.Start(new ProcessStartInfo("cmd.exe", "/d /c ping -n 3 127.0.0.1 >nul & del \"" + self + "\"")
                {
                    UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath(),
                });
            }
            return 0;
        }
    }

    public static class Installer
    {
        const string AppExe = "zQR.exe", UninstallExe = "Uninstall.exe", FileList = "files.txt";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\zQR";
        // Phải khớp với lớp Autostart trong app.
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunValue = "zQR";

        public static string Version { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); } }
        public static string DefaultFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "zQR"); }
        }
        public static bool HasPayload { get { return Assembly.GetExecutingAssembly().GetManifestResourceNames().Contains("payload.zip"); } }
        public static bool IsInstalled(string folder) { return File.Exists(Path.Combine(folder, FileList)); }
        public static string AppPath(string folder) { return Path.Combine(folder, AppExe); }

        static string StartMenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "zQR.lnk"); } }
        static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "zQR.lnk"); } }
        public static bool HasDesktopLink { get { return File.Exists(DesktopLink); } }

        public static bool AutostartIsOn
        {
            get { using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) return key != null && key.GetValue(RunValue) != null; }
        }

        public static void Install(string folder, bool desktopLink, bool autostart, Action<int> progress)
        {
            // Giải nén ra chỗ riêng trước; lỗi giữa chừng thì bản đang cài vẫn nguyên.
            var staging = folder + ".new";
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            List<string> files;
            try
            {
                files = Extract(staging, progress);
                CloseApp(folder);
                if (IsInstalled(folder)) DeleteFiles(folder);
                Directory.CreateDirectory(folder);
                File.WriteAllLines(Path.Combine(folder, FileList), files, Encoding.UTF8);
                foreach (var file in files)
                {
                    var target = Path.Combine(folder, file);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Delete(target);
                    File.Move(Path.Combine(staging, file), target);
                }
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }

            var app = AppPath(folder);
            Shortcut.Create(StartMenuLink, app, "Đọc mã QR trên màn hình bằng Ctrl+click");
            if (desktopLink) Shortcut.Create(DesktopLink, app, "Đọc mã QR trên màn hình bằng Ctrl+click");
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (autostart) key.SetValue(RunValue, "\"" + app + "\" --autostart");
                else key.DeleteValue(RunValue, false);
            }
            using (var key = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                var uninstall = "\"" + Path.Combine(folder, UninstallExe) + "\"";
                key.SetValue("DisplayName", "zQR");
                key.SetValue("DisplayVersion", Version);
                key.SetValue("Publisher", "zQR");
                key.SetValue("DisplayIcon", app);
                key.SetValue("InstallLocation", folder);
                key.SetValue("UninstallString", uninstall);
                key.SetValue("QuietUninstallString", uninstall + " /S");
                key.SetValue("EstimatedSize", (int)(files.Sum(f => new FileInfo(Path.Combine(folder, f)).Length) / 1024), RegistryValueKind.DWord);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        public static void Uninstall(string folder)
        {
            if (!IsInstalled(folder)) throw new InvalidOperationException("Không tìm thấy bản cài zQR ở:\n" + folder);
            CloseApp(folder);
            DeleteFiles(folder);

            var app = AppPath(folder);
            foreach (var link in new[] { StartMenuLink, DesktopLink })
                if (File.Exists(link) && SamePath(Shortcut.TargetOf(link), app)) File.Delete(link);
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                // Bản zQR ở chỗ khác có thể đang dùng mục này; chỉ xoá mục của bản vừa gỡ.
                var command = key == null ? null : key.GetValue(RunValue) as string;
                if (command != null && command.StartsWith("\"" + app + "\"", StringComparison.OrdinalIgnoreCase)) key.DeleteValue(RunValue, false);
            }
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        }

        static List<string> Extract(string folder, Action<int> progress)
        {
            var files = new List<string>();
            var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                long total = zip.Entries.Sum(e => e.Length), done = 0;
                foreach (var entry in zip.Entries.Where(e => e.Name != ""))
                {
                    var target = Path.GetFullPath(Path.Combine(folder, entry.FullName));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Bộ cài bị hỏng.");
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    entry.ExtractToFile(target, true);
                    files.Add(target.Substring(root.Length));
                    done += entry.Length;
                    if (progress != null) progress((int)(done * 100 / Math.Max(1, total)));
                }
            }
            return files;
        }

        /// <summary>Chỉ xoá những file do bộ cài đặt vào, không đụng tới file khác nếu có.</summary>
        static void DeleteFiles(string folder)
        {
            var root = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
            var list = Path.Combine(folder, FileList);
            foreach (var file in File.ReadAllLines(list, Encoding.UTF8).Where(l => l.Trim() != ""))
            {
                var path = Path.GetFullPath(Path.Combine(folder, file));
                if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) DeleteWithRetry(path);
            }
            File.Delete(list);
            if (!Directory.Exists(folder)) return;
            foreach (var dir in Directory.GetDirectories(folder, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length).Concat(new[] { folder }))
                if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        }

        static void DeleteWithRetry(string path)
        {
            // Tiến trình vừa đóng (hoặc phần mềm diệt virus) có thể còn giữ file trong chốc lát.
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    if (File.Exists(path)) File.Delete(path);
                    return;
                }
                catch (Exception e)
                {
                    if (!(e is IOException || e is UnauthorizedAccessException) || attempt == 20) throw;
                    Thread.Sleep(250);
                }
            }
        }

        /// <summary>Nhờ zQR đang chạy tự thoát; bản cài trong thư mục này mà không chịu thoát thì buộc dừng.</summary>
        static void CloseApp(string folder)
        {
            EventWaitHandle exit;
            if (EventWaitHandle.TryOpenExisting(@"Local\zQR.Exit", out exit))
                using (exit) exit.Set();

            var app = AppPath(folder);
            for (var waited = 0; ; waited += 100)
            {
                var running = Process.GetProcessesByName("zQR").Where(p => SamePath(PathOf(p), app)).ToList();
                Mutex instance = null;
                var anyRunning = Mutex.TryOpenExisting(@"Local\zQR.SingleInstance", out instance);
                if (instance != null) instance.Dispose();
                if (running.Count == 0 && (!anyRunning || waited >= 5000)) return;
                if (waited >= 5000)
                {
                    foreach (var p in running) { p.Kill(); p.WaitForExit(5000); }
                    return;
                }
                Thread.Sleep(100);
            }
        }

        static string PathOf(Process process)
        {
            try { return process.MainModule.FileName; }
            catch (Win32Exception) { return ""; }
            catch (InvalidOperationException) { return ""; } // vừa thoát
        }

        static bool SamePath(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }

    /// <summary>Lối tắt .lnk qua IShellLinkW, dùng được với đường dẫn có dấu.</summary>
    static class Shortcut
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, IntPtr findData, uint flags);
            void GetIDList(out IntPtr idList);
            void SetIDList(IntPtr idList);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int size);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int size);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int size);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short hotkey);
            void SetHotkey(short hotkey);
            void GetShowCmd(out int show);
            void SetShowCmd(int show);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr hwnd, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        public static void Create(string link, string target, string description)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(link));
            var shell = (IShellLinkW)new ShellLink();
            shell.SetPath(target);
            shell.SetWorkingDirectory(Path.GetDirectoryName(target));
            shell.SetDescription(description);
            ((IPersistFile)shell).Save(link, true);
        }

        public static string TargetOf(string link)
        {
            var shell = (IShellLinkW)new ShellLink();
            ((IPersistFile)shell).Load(link, 0);
            var path = new StringBuilder(1024);
            shell.GetPath(path, path.Capacity, IntPtr.Zero, 0);
            return path.ToString();
        }
    }

    public sealed class SetupForm : Form
    {
        static readonly Color Accent = Color.FromArgb(0x1b, 0x6e, 0xf3), Muted = Color.FromArgb(0x5b, 0x67, 0x7a);

        readonly string _folder = Installer.DefaultFolder;
        readonly Label _title, _text;
        readonly CheckBox _desktop, _autostart, _run;
        readonly ProgressBar _progress;
        readonly Button _main, _cancel;
        bool _busy, _done;

        public SetupForm()
        {
            var upgrade = Installer.IsInstalled(_folder);
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Cài đặt zQR";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = new Font("Segoe UI", 9.75f);
            BackColor = Color.White;
            ClientSize = new Size(460, 300);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;

            _title = Add(new Label { Text = (upgrade ? "Cập nhật zQR lên " : "Cài đặt zQR ") + Installer.Version, Font = new Font("Segoe UI Semibold", 15f), Bounds = new Rectangle(24, 20, 412, 34) });
            _text = Add(new Label
            {
                Text = "Đọc mã QR và mã vạch trên màn hình bằng Ctrl+click.\n\nCài vào: " + _folder
                    + (upgrade ? "\nzQR đang chạy sẽ được đóng lại." : ""),
                ForeColor = Muted, Bounds = new Rectangle(26, 60, 410, 88),
            });
            _desktop = Add(new CheckBox { Text = "Tạo lối tắt ngoài &Desktop", Checked = !upgrade || Installer.HasDesktopLink, Bounds = new Rectangle(28, 154, 400, 26) });
            _autostart = Add(new CheckBox { Text = "&Khởi động cùng Windows", Checked = !upgrade || Installer.AutostartIsOn, Bounds = new Rectangle(28, 184, 400, 26) });
            _run = Add(new CheckBox { Text = "&Chạy zQR ngay", Checked = true, Visible = false, Bounds = new Rectangle(28, 154, 400, 26) });
            _progress = Add(new ProgressBar { Visible = false, Bounds = new Rectangle(28, 218, 404, 10) });
            _cancel = Add(new Button { Text = "Huỷ", FlatStyle = FlatStyle.System, Bounds = new Rectangle(238, 248, 90, 34) });
            _main = Add(new Button { Text = upgrade ? "Cập nhật" : "Cài đặt", FlatStyle = FlatStyle.Flat, BackColor = Accent, ForeColor = Color.White, Bounds = new Rectangle(338, 248, 96, 34) });
            _main.FlatAppearance.BorderSize = 0;
            _cancel.Click += delegate { Close(); };
            _main.Click += delegate { if (_done) Finish(); else Begin(); };
            AcceptButton = _main;
            CancelButton = _cancel;
            ResumeLayout(false);
            ActiveControl = _main;
        }

        T Add<T>(T control) where T : Control { Controls.Add(control); return control; }

        void Begin()
        {
            _busy = true;
            _main.Enabled = _cancel.Enabled = _desktop.Enabled = _autostart.Enabled = false;
            _progress.Visible = true;
            bool desktop = _desktop.Checked, autostart = _autostart.Checked;
            var worker = new BackgroundWorker { WorkerReportsProgress = true };
            worker.DoWork += delegate { Installer.Install(_folder, desktop, autostart, worker.ReportProgress); };
            worker.ProgressChanged += (s, e) => _progress.Value = Math.Min(100, e.ProgressPercentage);
            worker.RunWorkerCompleted += (s, e) =>
            {
                _busy = false;
                if (e.Error == null) { ShowDone(); return; }
                _main.Enabled = _cancel.Enabled = _desktop.Enabled = _autostart.Enabled = true;
                _progress.Visible = false;
                MessageBox.Show(this, "Chưa cài được zQR.\n\n" + e.Error.Message, "zQR", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            worker.RunWorkerAsync();
        }

        public void ShowDone()
        {
            _done = true;
            _title.Text = "Đã cài xong zQR";
            _text.Text = "Giữ Ctrl và bấm vào mã QR bất kỳ trên màn hình để đọc.\n\nzQR nằm ở khay hệ thống cạnh đồng hồ. Muốn gỡ, mở Settings > Apps > Installed apps.";
            _desktop.Visible = _autostart.Visible = _progress.Visible = _cancel.Visible = false;
            _run.Visible = true;
            _main.Text = "Xong";
            _main.Enabled = true;
            _main.Focus();
        }

        void Finish()
        {
            if (_run.Checked) Process.Start(new ProcessStartInfo(Installer.AppPath(_folder)) { WorkingDirectory = _folder });
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Đang chép file thì không cho đóng giữa chừng.
            if (_busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }
    }
}
