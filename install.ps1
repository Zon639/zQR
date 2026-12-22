# Cài zQR bằng một lệnh, dán vào PowerShell, CMD hoặc ô Win+R:
#   powershell -c "irm https://raw.githubusercontent.com/Zon639/zQR/main/install.ps1 | iex"
# Chạy lại lệnh này để cập nhật lên bản mới nhất.
& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue' # thanh tiến trình làm PowerShell 5.1 tải rất chậm
    $release = 'https://github.com/Zon639/zQR/releases/latest/download'

    if (-not [Environment]::Is64BitOperatingSystem) { throw 'zQR cần Windows 64-bit.' }
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    $folder = Join-Path ([IO.Path]::GetTempPath()) ('zQR-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory $folder | Out-Null
    try {
        Write-Host 'Đang tải zQR (khoảng 66 MB)...'
        $setup = Join-Path $folder 'zQR-Setup.exe'
        Invoke-WebRequest "$release/zQR-Setup.exe" -OutFile $setup -UseBasicParsing
        Invoke-WebRequest "$release/zQR-Setup.exe.sha256" -OutFile "$setup.sha256" -UseBasicParsing
        $expected = (Get-Content "$setup.sha256" -Raw).Trim()
        if ((Get-FileHash $setup -Algorithm SHA256).Hash -ne $expected) { throw 'File tải về bị lỗi. Hãy chạy lại lệnh cài.' }

        Write-Host 'Đang cài...'
        $process = Start-Process $setup '/S' -PassThru -Wait
        if ($process.ExitCode -ne 0) { throw "Chưa cài được zQR (mã lỗi $($process.ExitCode))." }
    }
    finally { Remove-Item $folder -Recurse -Force -ErrorAction SilentlyContinue }

    Start-Process (Join-Path $env:LOCALAPPDATA 'Programs\zQR\zQR.exe')
    Write-Host 'Đã cài xong zQR. Giữ Ctrl và bấm vào mã QR trên màn hình để đọc.' -ForegroundColor Green
}
